using Microsoft.Web.WebView2.Core;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ChatGPT_Usage_Widget;

public partial class ManageUsageWindow : Window
{
    private readonly CoreWebView2Environment _environment;
    private readonly SemaphoreSlim _readLock = new(1, 1);
    private bool _navigationPending;
    private readonly DispatcherTimer _refreshTimer = new()
    {
        Interval = WidgetSettings.RefreshInterval
    };

    public event EventHandler<UsageSnapshot>? SnapshotUpdated;

    public ManageUsageWindow(CoreWebView2Environment environment)
    {
        _environment = environment;
        InitializeComponent();
        Loaded += Window_Loaded;
        Closed += (_, _) => _refreshTimer.Stop();
        _refreshTimer.Tick += (_, _) => RefreshPageNow();
    }

    public void StartInBackground()
    {
        ShowInTaskbar = false;
        WindowState = WindowState.Normal;
        Show();
        Hide();
    }

    public void ShowUsagePage()
    {
        ShowInTaskbar = true;
        Opacity = 1;
        WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await ManageBrowser.EnsureCoreWebView2Async(_environment);
            ManageBrowser.CoreWebView2.NavigationCompleted += async (_, args) =>
            {
                if (!args.IsSuccess || ManageBrowser.CoreWebView2 is null)
                {
                    _navigationPending = false;
                    SnapshotUpdated?.Invoke(this, UsageTextParser.Parse(string.Empty));
                    return;
                }
                try
                {
                    var snapshot = await ReadUsageSnapshotAsync();
                    SnapshotUpdated?.Invoke(this, snapshot);
                }
                catch
                {
                    SnapshotUpdated?.Invoke(this, UsageTextParser.Parse(string.Empty));
                }
                finally
                {
                    _navigationPending = false;
                }
            };
            _navigationPending = true;
            ManageBrowser.Source = new Uri(WidgetSettings.UsageUrl);
            _refreshTimer.Start();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not open ChatGPT Usage",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public void RefreshPageNow()
    {
        if (ManageBrowser.CoreWebView2 is null || _navigationPending)
            return;
        _navigationPending = true;
        ManageBrowser.CoreWebView2.Reload();
    }

    private async Task<UsageSnapshot> ReadUsageSnapshotAsync()
    {
        await _readLock.WaitAsync();
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            try
            {
                var accessibleText = await UsageAutomationReader.ReadWindowTextAsync(handle);
                var accessibleSnapshot = UsageTextParser.Parse(accessibleText);
                if (accessibleSnapshot.IsAvailable)
                    return accessibleSnapshot;
            }
            catch
            {
                // Try DOM text if the separate-process accessibility read is unavailable.
            }

            var browser = ManageBrowser.CoreWebView2;
            if (browser is null)
                return UsageTextParser.Parse(string.Empty);

            var deadline = DateTime.UtcNow.AddSeconds(8);
            var lastSnapshot = UsageTextParser.Parse(string.Empty);
            while (DateTime.UtcNow < deadline)
            {
                var json = await browser.ExecuteScriptAsync(WidgetSettings.PageTextScript);
                var bodyText = JsonSerializer.Deserialize<string>(json) ?? string.Empty;
                lastSnapshot = UsageTextParser.Parse(bodyText);
                if (lastSnapshot.IsAvailable ||
                    bodyText.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                    bodyText.Contains("log in", StringComparison.OrdinalIgnoreCase))
                    return lastSnapshot;
                await Task.Delay(250);
            }

            return lastSnapshot;
        }
        finally
        {
            _readLock.Release();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
