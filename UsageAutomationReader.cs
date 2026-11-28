using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace ChatGPT_Usage_Widget;

public static class UsageAutomationReader
{
    public static async Task<string> ReadWindowTextAsync(IntPtr windowHandle)
    {
        var handle = windowHandle.ToInt64().ToString(CultureInfo.InvariantCulture);
        var script = Script.Replace("__HWND__", handle, StringComparison.Ordinal);
        var powershell = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        var startInfo = new ProcessStartInfo
        {
            FileName = powershell,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add(script);

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
            throw new InvalidOperationException("Could not start the Windows accessibility reader.");

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("Reading the ChatGPT usage page timed out.");
        }

        var output = await outputTask;
        var error = await errorTask;
        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error)
                ? "Windows accessibility could not read the usage page."
                : error.Trim());
        return output;
    }

    private const string Script = """
        Add-Type -AssemblyName UIAutomationClient
        Add-Type -AssemblyName UIAutomationTypes
        $handle = [IntPtr]([Int64]__HWND__)
        $window = [System.Windows.Automation.AutomationElement]::FromHandle($handle)
        $text = ""
        $until = (Get-Date).AddSeconds(9)
        do {
          $items = $window.FindAll(
            [System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.Condition]::TrueCondition)
          $names = New-Object System.Collections.Generic.List[string]
          foreach ($item in $items) {
            try {
              $name = $item.Current.Name
              if (-not [string]::IsNullOrWhiteSpace($name)) { $names.Add($name) }
            } catch { }
          }
          $text = $names -join [Environment]::NewLine
          if ((($text -match '(?i)5-hour limit') -and ($text -match '(?i)weekly limit')) -or
              ($text -match '(?i)sign in|log in')) { break }
          Start-Sleep -Milliseconds 500
        } while ((Get-Date) -lt $until)
        [Console]::Out.Write($text)
        """;
}
