using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ChatGPT_Usage_Widget;

public sealed class CodexAppServerClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _executablePath;
    private readonly string _codexHome;
    private readonly Action<string> _authUrlOpener;
    private readonly SemaphoreSlim _startLock = new(1, 1);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<bool>> _loginWaiters = new(StringComparer.Ordinal);
    private Process? _process;
    private StreamWriter? _input;
    private long _nextRequestId;
    private bool _initialized;
    private bool _disposed;

    public CodexAppServerClient(
        string? executablePath = null,
        string? codexHome = null,
        Action<string>? authUrlOpener = null)
    {
        _executablePath = executablePath ?? CodexCliLocator.FindExecutable()
            ?? throw new FileNotFoundException("Codex CLI was not found.");
        _codexHome = codexHome ?? WidgetSettings.GetCodexHomeFolder();
        _authUrlOpener = authUrlOpener ?? OpenAuthUrl;
    }

    public static CodexAppServerClient? TryCreate()
    {
        var path = CodexCliLocator.FindExecutable();
        return path is null ? null : new CodexAppServerClient(path);
    }

    public async Task<ChatGptAccount?> ReadAccountAsync(CancellationToken cancellationToken = default)
    {
        var result = await RequestAsync("account/read", new { refreshToken = true }, cancellationToken);
        return CodexUsageParser.ParseAccount(result);
    }

    public async Task<UsageSnapshot> ReadRateLimitsAsync(ChatGptAccount account, CancellationToken cancellationToken = default)
    {
        var result = await RequestAsync("account/rateLimits/read", null, cancellationToken);
        return CodexUsageParser.ParseRateLimits(result, account.PlanType);
    }

    public async Task<ChatGptAccount> SignInAsync(CancellationToken cancellationToken = default)
    {
        await EnsureStartedAsync(cancellationToken);
        return await SignInWithExistingAccountCheckAsync(
            () => ReadAccountAsync(cancellationToken),
            () => StartBrowserSignInAsync(cancellationToken),
            cancellationToken);
    }

    private async Task<ChatGptAccount> StartBrowserSignInAsync(CancellationToken cancellationToken)
    {
        var result = await SendRequestAsync("account/login/start", CreateLoginStartParams(), cancellationToken);

        var loginId = ReadRequiredString(result, "loginId");
        var authUrl = ReadRequiredString(result, "authUrl");
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_loginWaiters.TryAdd(loginId, completion))
            throw new InvalidOperationException("A ChatGPT sign-in is already in progress.");

        try
        {
            ValidateAuthUrl(authUrl);
            _authUrlOpener(authUrl);
            bool succeeded;
            try
            {
                succeeded = await completion.Task.WaitAsync(TimeSpan.FromMinutes(10), cancellationToken);
            }
            catch (TimeoutException)
            {
                try { await SendRequestAsync("account/login/cancel", new { loginId }, CancellationToken.None); }
                catch { /* The app-server may already have ended the browser flow. */ }
                throw;
            }

            try
            {
                if (!succeeded)
                    throw new InvalidOperationException("ChatGPT sign-in was not completed.");

                return await ReadAccountAsync(cancellationToken)
                    ?? throw new InvalidOperationException("ChatGPT did not return a signed-in account.");
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                var recovered = await TryReadAccountAfterBrowserSignInAsync(
                    () => ReadAccountAsync(cancellationToken), cancellationToken);
                if (recovered is not null)
                    return recovered;
                throw;
            }
        }
        finally
        {
            _loginWaiters.TryRemove(loginId, out _);
        }
    }

    private static async Task<ChatGptAccount> SignInWithExistingAccountCheckAsync(
        Func<Task<ChatGptAccount?>> readAccount,
        Func<Task<ChatGptAccount>> startSignIn,
        CancellationToken cancellationToken)
    {
        var existing = await TryReadAccountForRecoveryAsync(readAccount, cancellationToken);
        return existing ?? await startSignIn();
    }

    private static object CreateLoginStartParams() => new { type = "chatgpt" };

    private static async Task<ChatGptAccount?> TryReadAccountForRecoveryAsync(
        Func<Task<ChatGptAccount?>> readAccount,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var account = await readAccount();
                if (account is not null)
                    return account;
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The login may have persisted just before the app-server response failed.
            }

            if (attempt == 0)
                await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }

        return null;
    }

    private static async Task<ChatGptAccount?> TryReadAccountAfterBrowserSignInAsync(
        Func<Task<ChatGptAccount?>> readAccount,
        CancellationToken cancellationToken)
    {
        const int maximumAttempts = 20;
        var retryDelay = TimeSpan.FromMilliseconds(500);
        for (var attempt = 0; attempt < maximumAttempts; attempt++)
        {
            try
            {
                var account = await readAccount();
                if (account is not null)
                    return account;
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // OAuth may finish before the account state becomes readable in this profile.
            }

            if (attempt < maximumAttempts - 1)
                await Task.Delay(retryDelay, cancellationToken);
        }

        return null;
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default) =>
        _ = await RequestAsync("account/logout", null, cancellationToken);

    private async Task<JsonElement> RequestAsync(string method, object? parameters, CancellationToken cancellationToken)
    {
        await EnsureStartedAsync(cancellationToken);
        return await SendRequestAsync(method, parameters, cancellationToken);
    }

    private async Task EnsureStartedAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_initialized && _process is { HasExited: false })
            return;

        await _startLock.WaitAsync(cancellationToken);
        try
        {
            if (_initialized && _process is { HasExited: false })
                return;

            if (_process is not null)
                StopProcess();

            WidgetSettings.EnsureCodexHome(_codexHome);
            var startInfo = new ProcessStartInfo(_executablePath)
            {
                WorkingDirectory = _codexHome,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add("app-server");
            startInfo.ArgumentList.Add("--stdio");
            startInfo.Environment["CODEX_HOME"] = _codexHome;

            _process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            if (!_process.Start())
                throw new InvalidOperationException("Codex CLI could not be started.");

            _input = _process.StandardInput;
            _ = ReadOutputAsync(_process);
            _ = DrainErrorsAsync(_process);

            await SendRequestAsync("initialize", new
            {
                clientInfo = new { name = "chatgpt-usage-widget", title = "ChatGPT Usage Widget", version = "1.0.0" },
                capabilities = new { experimentalApi = true }
            }, cancellationToken);
            await SendNotificationAsync("initialized", new { }, cancellationToken);
            _initialized = true;
        }
        catch
        {
            StopProcess();
            throw;
        }
        finally
        {
            _startLock.Release();
        }
    }

    private async Task<JsonElement> SendRequestAsync(string method, object? parameters, CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref _nextRequestId);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_pending.TryAdd(id, completion))
            throw new InvalidOperationException("Could not register the Codex request.");

        try
        {
            var request = new Dictionary<string, object?> { ["id"] = id, ["method"] = method };
            if (parameters is not null)
                request["params"] = parameters;
            await WriteMessageAsync(request, cancellationToken);
            return await completion.Task.WaitAsync(TimeSpan.FromSeconds(45), cancellationToken);
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private async Task SendNotificationAsync(string method, object? parameters, CancellationToken cancellationToken)
    {
        var notification = new Dictionary<string, object?> { ["method"] = method };
        if (parameters is not null)
            notification["params"] = parameters;
        await WriteMessageAsync(notification, cancellationToken);
    }

    private async Task WriteMessageAsync(object message, CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            var input = _input ?? throw new InvalidOperationException("Codex app-server is not running.");
            await input.WriteLineAsync(JsonSerializer.Serialize(message, JsonOptions));
            await input.FlushAsync();
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ReadOutputAsync(Process process)
    {
        try
        {
            while (!_disposed)
            {
                var line = await process.StandardOutput.ReadLineAsync();
                if (line is null)
                    break;
                if (!string.IsNullOrWhiteSpace(line))
                    HandleMessage(line);
            }
        }
        catch
        {
            // Pending calls are failed below; errors are surfaced as refresh failures.
        }
        finally
        {
            FailPending(new IOException("Codex app-server stopped."));
        }
    }

    private static async Task DrainErrorsAsync(Process process)
    {
        try
        {
            while (await process.StandardError.ReadLineAsync() is not null)
            {
                // Drain diagnostics so the helper cannot block on a full stderr pipe.
            }
        }
        catch
        {
            // The server may close stderr during shutdown.
        }
    }

    private void HandleMessage(string line)
    {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;

        if (root.TryGetProperty("id", out var idElement) && TryReadRequestId(idElement, out var id))
        {
            if (!_pending.TryGetValue(id, out var completion))
                return;

            if (root.TryGetProperty("error", out var error))
            {
                var message = error.TryGetProperty("message", out var errorMessage)
                    ? errorMessage.GetString() ?? "Codex request failed."
                    : "Codex request failed.";
                completion.TrySetException(new InvalidOperationException(message));
            }
            else if (root.TryGetProperty("result", out var result))
            {
                completion.TrySetResult(result.Clone());
            }
            else
            {
                completion.TrySetException(new InvalidDataException("Codex returned an invalid response."));
            }
            return;
        }

        if (!root.TryGetProperty("method", out var methodElement) ||
            !root.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
            return;

        var method = methodElement.GetString();
        if (string.Equals(method, "account/updated", StringComparison.Ordinal))
        {
            var isChatGptAccount = parameters.TryGetProperty("authMode", out var authModeElement) &&
                                  authModeElement.ValueKind == JsonValueKind.String &&
                                  string.Equals(authModeElement.GetString(), "chatgpt", StringComparison.OrdinalIgnoreCase);
            if (isChatGptAccount && _loginWaiters.Count == 1)
                _loginWaiters.Values.First().TrySetResult(true);
            return;
        }

        if (!string.Equals(method, "account/login/completed", StringComparison.Ordinal))
            return;

        var loginId = parameters.TryGetProperty("loginId", out var loginIdElement) &&
                      loginIdElement.ValueKind == JsonValueKind.String
            ? loginIdElement.GetString()
            : null;
        var success = parameters.TryGetProperty("success", out var successElement) &&
                      successElement.ValueKind == JsonValueKind.True;

        if (loginId is not null && _loginWaiters.TryGetValue(loginId, out var waiter))
            waiter.TrySetResult(success);
        else if (_loginWaiters.Count == 1)
            _loginWaiters.Values.First().TrySetResult(success);
    }

    private static bool TryReadRequestId(JsonElement element, out long id)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out id))
            return true;
        if (element.ValueKind == JsonValueKind.String && long.TryParse(element.GetString(), out id))
            return true;
        id = 0;
        return false;
    }

    private static string ReadRequiredString(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var value) &&
            value.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(value.GetString()))
            return value.GetString()!;
        throw new InvalidDataException($"Codex did not return {propertyName}.");
    }

    private static void OpenAuthUrl(string authUrl)
    {
        var chrome = FindChromeExecutable();
        if (chrome is not null)
        {
            var startInfo = new ProcessStartInfo(chrome) { UseShellExecute = false };
            startInfo.ArgumentList.Add(authUrl);
            Process.Start(startInfo);
            return;
        }

        Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });
    }

    private static void ValidateAuthUrl(string authUrl)
    {
        if (!Uri.TryCreate(authUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(uri.Host, "auth.openai.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Codex returned an unexpected sign-in URL.");
    }

    private static string? FindChromeExecutable()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe")
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private void FailPending(Exception exception)
    {
        foreach (var completion in _pending.Values)
            completion.TrySetException(exception);
        foreach (var completion in _loginWaiters.Values)
            completion.TrySetException(exception);
    }

    private void StopProcess()
    {
        var process = _process;
        _process = null;
        _input = null;
        _initialized = false;
        if (process is null)
            return;
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
            // The process may have exited between the check and the kill.
        }
        process.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        FailPending(new ObjectDisposedException(nameof(CodexAppServerClient)));
        StopProcess();
        _startLock.Dispose();
        _writeLock.Dispose();
    }
}
