using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ChatGPT_Usage_Widget;

public partial class MainWindow : Window
{
    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int width, int height, uint flags);

    private readonly DispatcherTimer _refreshTimer;
    private CodexAppServerClient? _codexClient;
    private ChatGptAccount? _account;
    private bool _isExpanded;
    private bool _isBusy;
    private bool _isRefreshing;
    private bool _isEmailVisible;
    private string _theme = "Dark";

    private Point _launcherDragStart;
    private bool _launcherDragStarted;
    private bool _suppressLauncherClick;

    public MainWindow()
    {
        InitializeComponent();
        ApplyTheme(WidgetSettings.LoadThemePreference());
        Loaded += Window_Loaded;
        Deactivated += Window_Deactivated;
        _refreshTimer = new DispatcherTimer { Interval = WidgetSettings.RefreshInterval };
        _refreshTimer.Tick += RefreshTimer_Tick;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PositionAtBottomLeft();
        _codexClient = CodexAppServerClient.TryCreate();
        if (_codexClient is null)
        {
            ClearUsageRows();
            SetAccount(null);
            AccountEmailText.Text = "Codex CLI required to connect";
            AccountActionButton.IsEnabled = false;
            StatusText.Text = "Install Codex CLI to connect";
            return;
        }

        _isBusy = true;
        AccountActionButton.IsEnabled = false;
        SetAccount(null);
        StatusText.Text = "Connecting to ChatGPT…";
        try
        {
            _account = await _codexClient.ReadAccountAsync();
            SetAccount(_account);
            if (_account is null)
            {
                UsageSnapshotCache.Clear();
                ClearUsageRows();
                StatusText.Text = "Sign in with ChatGPT to view limits";
                return;
            }

            ApplyCachedUsage(_account.Email);
            await RefreshUsageAsync();
            _refreshTimer.Start();
        }
        catch
        {
            StatusText.Text = "Codex connection unavailable · try refresh";
        }
        finally
        {
            _isBusy = false;
            AccountActionButton.IsEnabled = true;
        }
    }

    private void ApplyCachedUsage(string? accountEmail)
    {
        var cached = UsageSnapshotCache.LoadForAccount(accountEmail);
        if (cached is null)
        {
            UsageSnapshotCache.Clear();
            ClearUsageRows();
            StatusText.Text = "Connected · loading usage limits…";
            return;
        }

        SetUsage(cached.Snapshot);
        StatusText.Text = $"Last checked {cached.UpdatedAt:t} · refreshing now";
    }

    private async Task RefreshUsageAsync()
    {
        if (_codexClient is null)
        {
            StatusText.Text = "Install Codex CLI to connect";
            return;
        }
        if (_account is null)
        {
            StatusText.Text = "Sign in with ChatGPT to view limits";
            return;
        }
        if (_isRefreshing)
            return;

        _isRefreshing = true;
        RefreshButton.IsEnabled = false;
        AccountActionButton.IsEnabled = false;
        StatusText.Text = "Refreshing usage now…";
        try
        {
            var snapshot = await _codexClient.ReadRateLimitsAsync(_account);
            if (!snapshot.IsAvailable)
            {
                SetUsage(snapshot);
                StatusText.Text = "ChatGPT did not return 5-hour or weekly limits";
                return;
            }

            SetUsage(snapshot);
            var updatedAt = DateTime.Now;
            UsageSnapshotCache.Save(snapshot, updatedAt, accountEmail: _account.Email);
            StatusText.Text = $"Updated {updatedAt:t} · auto-refreshes every 5 min";
        }
        catch (TimeoutException)
        {
            ShowCachedUsageAfterFailure("Usage refresh timed out");
        }
        catch
        {
            ShowCachedUsageAfterFailure("Usage refresh unavailable");
        }
        finally
        {
            _isRefreshing = false;
            RefreshButton.IsEnabled = true;
            AccountActionButton.IsEnabled = _codexClient is not null && !_isBusy && !_isRefreshing;
        }
    }

    private void ShowCachedUsageAfterFailure(string message)
    {
        var accountEmail = _account?.Email;
        var cached = UsageSnapshotCache.LoadForAccount(accountEmail);
        if (cached is not null)
        {
            SetUsage(cached.Snapshot);
            StatusText.Text = $"{message} · showing last saved reading";
        }
        else
        {
            ClearUsageRows();
            StatusText.Text = message;
        }
    }

    private void ClearUsageRows()
    {
        FiveHourValue.Text = "—";
        WeeklyValue.Text = "—";
        CreditsValue.Text = "—";
        FiveHourProgress.Value = 0;
        WeeklyProgress.Value = 0;
        FiveHourProgress.Visibility = Visibility.Collapsed;
        WeeklyProgress.Visibility = Visibility.Collapsed;
        SetResetTooltip(FiveHourResetText, null, false);
        SetResetTooltip(WeeklyResetText, null, false);
    }

    private void SetAccount(ChatGptAccount? account)
    {
        _isEmailVisible = false;
        AccountPlanText.Text = "ChatGPT · Codex";
        AccountPlanBadgeText.Text = account?.PlanLabel ?? string.Empty;
        AccountPlanBadge.Visibility = account is null ? Visibility.Collapsed : Visibility.Visible;
        AccountActionButton.Content = account is null ? "Sign in" : "Sign out";
        UpdateAccountEmailDisplay(account);
        AccountActionButton.IsEnabled = _codexClient is not null && !_isBusy && !_isRefreshing;
    }

    private void UpdateAccountEmailDisplay(ChatGptAccount? account)
    {
        AccountEmailText.Text = account is null
            ? "Sign in to connect"
            : AccountEmailDisplay.Format(account.Email, _isEmailVisible);
        var hasEmail = !string.IsNullOrWhiteSpace(account?.Email);
        AccountEmailVisibilityButton.Visibility = hasEmail ? Visibility.Visible : Visibility.Collapsed;
        AccountEmailEyeSlash.Visibility = _isEmailVisible ? Visibility.Collapsed : Visibility.Visible;

        var accessibleName = _isEmailVisible ? "Hide email" : "Show email";
        AutomationProperties.SetName(AccountEmailVisibilityButton, accessibleName);
        AccountEmailVisibilityButton.ToolTip = _isEmailVisible ? "Hide account email" : "Show account email";
    }

    private void AccountEmailVisibilityButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_account?.Email))
            return;

        _isEmailVisible = !_isEmailVisible;
        UpdateAccountEmailDisplay(_account);
    }

    private void SetUsage(UsageSnapshot snapshot)
    {
        SourceText.Text = $"Usage source: {snapshot.Source}";
        SetLimitRow(snapshot.FiveHourRemaining, FiveHourValue, FiveHourProgress);
        SetLimitRow(snapshot.WeeklyRemaining, WeeklyValue, WeeklyProgress);
        CreditsValue.Text = snapshot.Credits ?? "—";
        SetResetTooltip(FiveHourResetText, snapshot.FiveHourReset, snapshot.FiveHourRemaining is not null);
        SetResetTooltip(WeeklyResetText, snapshot.WeeklyReset, snapshot.WeeklyRemaining is not null);
    }

    private static void SetLimitRow(string? remaining, TextBlock valueText, ProgressBar progressBar)
    {
        valueText.Text = remaining ?? "—";
        var match = System.Text.RegularExpressions.Regex.Match(remaining ?? string.Empty,
            @"\b(?<percent>\d{1,3})\s*%\s*left\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!match.Success || !int.TryParse(match.Groups["percent"].Value, out var percent) || percent > 100)
        {
            progressBar.Value = 0;
            progressBar.Visibility = Visibility.Collapsed;
            return;
        }

        progressBar.Visibility = Visibility.Visible;
        progressBar.Value = percent;
    }

    private static void SetResetTooltip(TextBlock textBlock, string? resetText, bool hasLimit)
    {
        textBlock.Text = string.IsNullOrWhiteSpace(resetText)
            ? hasLimit ? "Refresh usage to load reset time" : "Reset time unavailable"
            : resetText;
    }

    private void FiveHourRow_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        => FiveHourResetPopup.IsOpen = true;

    private void FiveHourRow_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        => FiveHourResetPopup.IsOpen = false;

    private void WeeklyRow_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        => WeeklyResetPopup.IsOpen = true;

    private void WeeklyRow_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        => WeeklyResetPopup.IsOpen = false;

    private void ToggleButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _launcherDragStart = e.GetPosition(this);
        _launcherDragStarted = false;
        _suppressLauncherClick = false;
    }

    private void ToggleButton_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _launcherDragStarted)
            return;

        var current = e.GetPosition(this);
        if (Math.Abs(current.X - _launcherDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _launcherDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _launcherDragStarted = true;
        _suppressLauncherClick = true;
        ToggleButton.ReleaseMouseCapture();
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            _launcherDragStarted = false;
            _suppressLauncherClick = false;
        }
    }

    private void ToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressLauncherClick)
        {
            _suppressLauncherClick = false;
            _launcherDragStarted = false;
            return;
        }

        SetExpanded(!_isExpanded);
    }

    private void UsageSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(WidgetSettings.CreateUsagePageStartInfo());
        }
        catch
        {
            StatusText.Text = "Could not open ChatGPT usage settings · check your default browser";
        }
    }

    private void MoreOptionsButton_Click(object sender, RoutedEventArgs e)
        => WidgetOptionsPopup.IsOpen = !WidgetOptionsPopup.IsOpen;

    private void DarkThemeOption_Click(object sender, RoutedEventArgs e)
        => SelectTheme("Dark");

    private void LightThemeOption_Click(object sender, RoutedEventArgs e)
        => SelectTheme("Light");

    private void SelectTheme(string theme)
    {
        var previousTheme = _theme;
        ApplyTheme(theme);
        try
        {
            WidgetSettings.SaveThemePreference(_theme);
            WidgetOptionsPopup.IsOpen = false;
            StatusText.Text = $"Appearance: {_theme}";
        }
        catch
        {
            ApplyTheme(previousTheme);
            StatusText.Text = "Could not save appearance preference · try again";
        }
    }

    private void ApplyTheme(string theme)
    {
        _theme = string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";
        var palette = _theme == "Light"
            ? new Dictionary<string, string>
            {
                ["PrimaryTextBrush"] = "#1F2923",
                ["SecondaryTextBrush"] = "#506057",
                ["MutedTextBrush"] = "#68736C",
                ["DangerTextBrush"] = "#B42318",
                ["WidgetSurfaceBrush"] = "#F8FAF8",
                ["LauncherBackgroundBrush"] = "#FFFFFF",
                ["LauncherBorderBrush"] = "#D9E0DB",
                ["PopupSurfaceBrush"] = "#FFFFFF",
                ["CardSurfaceBrush"] = "#EEF2EF",
                ["BadgeBrush"] = "#DCE7DE",
                ["TrackBrush"] = "#D3DDD6",
                ["DividerBrush"] = "#DCE3DE",
                ["PopupBorderBrush"] = "#D1D9D3",
                ["HoverBrush"] = "#E8EFEA",
                ["AccentBrush"] = "#188A4E"
            }
            : new Dictionary<string, string>
            {
                ["PrimaryTextBrush"] = "#F3F3F3",
                ["SecondaryTextBrush"] = "#B8B8B8",
                ["MutedTextBrush"] = "#9B9B9B",
                ["DangerTextBrush"] = "#FFB4B4",
                ["WidgetSurfaceBrush"] = "#202020",
                ["LauncherBackgroundBrush"] = "#202020",
                ["LauncherBorderBrush"] = "#383838",
                ["PopupSurfaceBrush"] = "#252525",
                ["CardSurfaceBrush"] = "#292929",
                ["BadgeBrush"] = "#515151",
                ["TrackBrush"] = "#515151",
                ["DividerBrush"] = "#454545",
                ["PopupBorderBrush"] = "#3A3A3A",
                ["HoverBrush"] = "#383838",
                ["AccentBrush"] = "#42C875"
            };

        foreach (var (key, value) in palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(value)!;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            Resources[key] = brush;
        }

        DarkThemeOption.IsChecked = _theme == "Dark";
        LightThemeOption.IsChecked = _theme == "Light";
        LauncherLogoDark.Visibility = _theme == "Light" ? Visibility.Collapsed : Visibility.Visible;
        LauncherLogoLight.Visibility = _theme == "Light" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClosePanelButton_Click(object sender, RoutedEventArgs e)
        => CloseOptionsPopup.IsOpen = !CloseOptionsPopup.IsOpen;

    private void ClosePanelChoice_Click(object sender, RoutedEventArgs e)
    {
        CloseOptionsPopup.IsOpen = false;
        SetExpanded(false);
    }

    private void ExitProgramChoice_Click(object sender, RoutedEventArgs e)
    {
        CloseOptionsPopup.IsOpen = false;
        Application.Current.Shutdown();
    }

    private void SetExpanded(bool isExpanded)
    {
        if (_isExpanded == isExpanded)
            return;

        var bottom = Top + Height;
        _isExpanded = isExpanded;
        UsageCard.Visibility = _isExpanded ? Visibility.Visible : Visibility.Collapsed;
        Width = _isExpanded ? 360 : 56;
        Height = _isExpanded ? 306 : 56;
        Top = bottom - Height;
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (!IsVisible)
                return;

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
                SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }));
    }

    private void DragSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && e.ClickCount == 1)
            DragMove();
    }

    private void PositionAtBottomLeft()
    {
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + 12;
        Top = workArea.Bottom - Height - 12;
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await RefreshUsageAsync();

    private async void AccountActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy || _isRefreshing)
            return;
        if (_codexClient is null)
        {
            StatusText.Text = "Install Codex CLI to connect";
            return;
        }

        _isBusy = true;
        AccountActionButton.IsEnabled = false;
        try
        {
            if (_account is null)
            {
                StatusText.Text = "Opening ChatGPT sign-in in Chrome…";
                _account = await _codexClient.SignInAsync();
                SetAccount(_account);
                ApplyCachedUsage(_account.Email);
                await RefreshUsageAsync();
                _refreshTimer.Start();
            }
            else
            {
                StatusText.Text = "Signing out…";
                await _codexClient.SignOutAsync();
                UsageSnapshotCache.Clear();
                _account = null;
                _refreshTimer.Stop();
                SetAccount(null);
                ClearUsageRows();
                StatusText.Text = "Signed out";
            }
        }
        catch (TimeoutException)
        {
            StatusText.Text = "Sign-in timed out · try again";
        }
        catch
        {
            StatusText.Text = _account is null
                ? "Sign-in failed · check the browser and try again"
                : "Sign-out failed · try again";
        }
        finally
        {
            _isBusy = false;
            AccountActionButton.IsEnabled = _codexClient is not null;
        }
    }

    private async void RefreshTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isBusy && !_isRefreshing && _account is not null)
            await RefreshUsageAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        _refreshTimer.Stop();
        _codexClient?.Dispose();
        base.OnClosed(e);
    }
}
