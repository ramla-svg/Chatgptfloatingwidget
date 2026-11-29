using ChatGPT_Usage_Widget;
using System.IO;
using System.Text.Json;

var checks = new (string Name, Action Run)[]
{
    ("Usage page stays on the official HTTPS ChatGPT domain", () =>
    {
        var uri = new Uri(WidgetSettings.UsageUrl);
        if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != "chatgpt.com")
            throw new Exception($"Unexpected usage URL: {uri}");
    }),
    ("Usage settings gear sits before refresh and opens the usage page in the default browser", () =>
    {
        var factory = typeof(WidgetSettings).GetMethod(
            "CreateUsagePageStartInfo",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?? throw new Exception("Usage settings must provide default-browser launch options");
        var startInfo = factory.Invoke(null, null)
            ?? throw new Exception("Usage page launch options were not created");
        var type = startInfo.GetType();
        var fileName = type.GetProperty("FileName")?.GetValue(startInfo) as string;
        var useShellExecute = type.GetProperty("UseShellExecute")?.GetValue(startInfo) as bool?;
        if (fileName != WidgetSettings.UsageUrl || useShellExecute != true)
            throw new Exception("Usage settings must open the configured ChatGPT URL through the default browser");

        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var optionsIndex = xaml.IndexOf("x:Name=\"MoreOptionsButton\"", StringComparison.Ordinal);
        var gearIndex = xaml.IndexOf("x:Name=\"UsageSettingsButton\"", StringComparison.Ordinal);
        var refreshIndex = xaml.IndexOf("x:Name=\"RefreshButton\"", StringComparison.Ordinal);
        var closeIndex = xaml.IndexOf("x:Name=\"ClosePanelButton\"", StringComparison.Ordinal);
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        if (optionsIndex < 0 || optionsIndex >= gearIndex || gearIndex >= refreshIndex || refreshIndex >= closeIndex ||
            !xaml.Contains("x:Name=\"MoreOptionsButton\" Grid.Column=\"1\" Width=\"25\" Height=\"22\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"UsageSettingsButton\" Grid.Column=\"2\" Width=\"25\" Height=\"22\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"RefreshButton\" Grid.Column=\"3\" Width=\"25\" Height=\"22\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"ClosePanelButton\" Grid.Column=\"4\" Width=\"25\" Height=\"22\"", StringComparison.Ordinal) ||
            xaml.Split("TranslateTransform Y=\"-1.5\"", StringSplitOptions.None).Length - 1 != 4 ||
            !xaml.Contains("AutomationProperties.Name=\"Open ChatGPT usage settings\"", StringComparison.Ordinal) ||
            !xaml.Contains("Click=\"UsageSettingsButton_Click\"", StringComparison.Ordinal) ||
            !source.Contains("private void UsageSettingsButton_Click", StringComparison.Ordinal) ||
            !source.Contains("Process.Start(WidgetSettings.CreateUsagePageStartInfo());", StringComparison.Ordinal))
            throw new Exception("The accessible options button must precede the gear, which stays before refresh and close");
    }),
    ("Options menu provides accessible checked Dark and Light themes without a taskbar option", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        if (!xaml.Contains("Text=\"⋯\"", StringComparison.Ordinal) ||
            !xaml.Contains("AutomationProperties.Name=\"More options\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"WidgetOptionsPopup\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"DarkThemeOption\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"LightThemeOption\"", StringComparison.Ordinal) ||
            xaml.Split("GroupName=\"WidgetTheme\"", StringSplitOptions.None).Length - 1 != 2 ||
            !xaml.Contains("AutomationProperties.Name=\"Dark theme\"", StringComparison.Ordinal) ||
            !xaml.Contains("AutomationProperties.Name=\"Light theme\"", StringComparison.Ordinal) ||
            !xaml.Contains("Text=\"✓\"", StringComparison.Ordinal) ||
            xaml.Contains("ShowInTaskbarCheckBox", StringComparison.Ordinal) ||
            xaml.Contains("Show in taskbar", StringComparison.Ordinal) ||
            !source.Contains("WidgetOptionsPopup.IsOpen = !WidgetOptionsPopup.IsOpen;", StringComparison.Ordinal) ||
            !source.Contains("WidgetSettings.LoadThemePreference()", StringComparison.Ordinal) ||
            !source.Contains("WidgetSettings.SaveThemePreference", StringComparison.Ordinal) ||
            !source.Contains("ApplyTheme(", StringComparison.Ordinal) ||
            !source.Contains("Resources[key] = brush", StringComparison.Ordinal) ||
            !source.Contains("new SolidColorBrush(color)", StringComparison.Ordinal))
            throw new Exception("The three-dot menu must provide accessible, checked, live Dark/Light choices and remove the taskbar option");
    }),
    ("Appearance preference defaults to Dark and round-trips", () =>
    {
        var load = typeof(WidgetSettings).GetMethod(
            "LoadThemePreference",
            new[] { typeof(string) })
            ?? throw new Exception("WidgetSettings must load the appearance preference");
        var save = typeof(WidgetSettings).GetMethod(
            "SaveThemePreference",
            new[] { typeof(string), typeof(string) })
            ?? throw new Exception("WidgetSettings must save the appearance preference");
        var folder = Path.Combine(Path.GetTempPath(), "ChatGPTUsageWidgetTests", Guid.NewGuid().ToString("N"));
        var file = Path.Combine(folder, "widget-settings.json");
        string Load() => (string)(load.Invoke(null, new object?[] { file }) ?? string.Empty);
        void Save(string value) => save.Invoke(null, new object?[] { value, file });
        try
        {
            if (Load() != "Dark")
                throw new Exception("A new settings file should default to the original dark appearance");
            Save("Light");
            if (Load() != "Light")
                throw new Exception("The light appearance did not persist");
            Save("Dark");
            if (Load() != "Dark")
                throw new Exception("The dark appearance did not persist");
            File.WriteAllText(file, "{\"ShowInTaskbar\":true}");
            if (Load() != "Dark")
                throw new Exception("Legacy taskbar-only settings should migrate to the default dark appearance");
            Save("not-a-theme");
            if (Load() != "Dark")
                throw new Exception("Invalid appearance values should safely fall back to Dark");
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }),
    ("Refresh interval is five minutes", () =>
    {
        if (WidgetSettings.RefreshInterval != TimeSpan.FromMinutes(5))
            throw new Exception($"Unexpected refresh interval: {WidgetSettings.RefreshInterval}");
    }),
    ("WebView data is stored in a dedicated local app folder", () =>
    {
        var path = WidgetSettings.GetUserDataFolder();
        if (!path.Contains("ChatGPTUsageWidget", StringComparison.OrdinalIgnoreCase))
            throw new Exception($"Unexpected WebView data path: {path}");
    }),
    ("Usage text maps limits and reset countdowns to the right rows", () =>
    {
        const string pageText = """
            Track your usage and check your limits
            Your plan
            ChatGPT Plus
            Plan limits
            5-hour limit
            Resets in 4h 26m
            97% left
            Weekly limit
            Resets in 6d 7h
            99% left
            Credits
            0 credits remaining
            """;
        var snapshot = UsageTextParser.Parse(pageText);
        if (!snapshot.IsAvailable || snapshot.Source != "Your Plus plan" ||
            snapshot.FiveHourRemaining != "97% left" || snapshot.WeeklyRemaining != "99% left" ||
            snapshot.Credits != "0 credits" || snapshot.FiveHourReset != "Resets in 4h 26m" ||
            snapshot.WeeklyReset != "Resets in 6d 7h")
            throw new Exception($"Parsed unexpected usage: {snapshot}");
    }),
    ("Signed-out or unavailable page never invents usage values", () =>
    {
        var snapshot = UsageTextParser.Parse("Log in to ChatGPT");
        if (snapshot.IsAvailable || snapshot.FiveHourRemaining is not null ||
            snapshot.WeeklyRemaining is not null || snapshot.Credits is not null ||
            snapshot.FiveHourReset is not null || snapshot.WeeklyReset is not null)
            throw new Exception($"Unexpected usage for unavailable page: {snapshot}");
    }),
    ("Accessibility labels can supply usage values when page text is split across frames", () =>
    {
        const string axJson = """
            {"nodes":[
              {"name":{"value":"ChatGPT Plus"}},
              {"name":{"value":"5-hour limit"}},
              {"name":{"value":"Resets in 4h 6m"}},
              {"name":{"value":"95% left"}},
              {"name":{"value":"Weekly limit"}},
              {"name":{"value":"Resets in 6d 7h"}},
              {"name":{"value":"98% left"}},
              {"name":{"value":"Credits"}},
              {"name":{"value":"0 credits remaining"}}
            ]}
            """;
        var snapshot = UsageTextParser.ParseAccessibilityJson(axJson);
        if (!snapshot.IsAvailable || snapshot.Source != "Your Plus plan" ||
            snapshot.FiveHourRemaining != "95% left" || snapshot.WeeklyRemaining != "98% left" ||
            snapshot.Credits != "0 credits" || snapshot.FiveHourReset != "Resets in 4h 6m" ||
            snapshot.WeeklyReset != "Resets in 6d 7h")
            throw new Exception($"Parsed unexpected accessibility usage: {snapshot}");
    }),
    ("Launcher uses the packaged OpenAI mark instead of a refresh glyph", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var start = xaml.IndexOf("<Button x:Name=\"ToggleButton\"", StringComparison.Ordinal);
        var end = start < 0 ? -1 : xaml.IndexOf("</Button>", start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
            throw new Exception("Could not locate the launcher button in MainWindow.xaml");

        var launcher = xaml[start..(end + "</Button>".Length)];
        const string asset = "Assets/OpenAI-white-monoblossom.png";
        if (!launcher.Contains("Source=\"/" + asset + "\"", StringComparison.Ordinal) ||
            !File.Exists(Path.Combine(projectRoot.FullName, asset)))
            throw new Exception("Launcher must display the packaged OpenAI monochrome mark");
    }),
    ("Launcher switches to a white circle with a black mark in Light mode", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        var project = File.ReadAllText(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj"));
        const string whiteLogo = "Assets/OpenAI-white-monoblossom.png";
        const string blackLogo = "Assets/OpenAI-black-monoblossom.png";
        if (!xaml.Contains("x:Name=\"LauncherLogoDark\"", StringComparison.Ordinal) ||
            !xaml.Contains("Source=\"/" + whiteLogo + "\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"LauncherLogoLight\"", StringComparison.Ordinal) ||
            !xaml.Contains("Source=\"/" + blackLogo + "\"", StringComparison.Ordinal) ||
            !xaml.Contains("Background=\"{DynamicResource LauncherBackgroundBrush}\"", StringComparison.Ordinal) ||
            !project.Contains("<Resource Include=\"Assets/OpenAI-black-monoblossom.png\" />", StringComparison.Ordinal) ||
            !source.Contains("[\"LauncherBackgroundBrush\"] = \"#FFFFFF\"", StringComparison.Ordinal) ||
            !source.Contains("LauncherLogoLight.Visibility = _theme == \"Light\" ? Visibility.Visible : Visibility.Collapsed;", StringComparison.Ordinal) ||
            !source.Contains("LauncherLogoDark.Visibility = _theme == \"Light\" ? Visibility.Collapsed : Visibility.Visible;", StringComparison.Ordinal))
            throw new Exception("The launcher must switch to a white circle and black logo in Light mode, and restore the white logo in Dark mode");
    }),
    ("Executable is branded with a recognizable multi-resolution widget icon", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var project = File.ReadAllText(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj"));
        const string iconRelativePath = "Assets\\ChatGPTUsageWidget.ico";
        var iconPath = Path.Combine(projectRoot.FullName, "Assets", "ChatGPTUsageWidget.ico");
        if (!project.Contains($"<ApplicationIcon>{iconRelativePath}</ApplicationIcon>", StringComparison.Ordinal) ||
            !project.Contains("<AssemblyTitle>ChatGPT Usage Widget</AssemblyTitle>", StringComparison.Ordinal) ||
            !project.Contains("<Product>ChatGPT Usage Widget Pilot</Product>", StringComparison.Ordinal) ||
            !project.Contains("<Company>Independent pilot</Company>", StringComparison.Ordinal) ||
            !File.Exists(iconPath))
            throw new Exception("The executable must embed its branded icon resource");

        var icon = File.ReadAllBytes(iconPath);
        if (icon.Length < 6 || icon[0] != 0 || icon[1] != 0 || icon[2] != 1 || icon[3] != 0 ||
            BitConverter.ToUInt16(icon, 4) < 6)
            throw new Exception("The executable icon must be a valid multi-resolution ICO file");
    }),
    ("Executable icon has independent chat-and-usage branding", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var svgPath = Path.Combine(projectRoot.FullName, "Assets", "WidgetUsageIcon.svg");
        if (!File.Exists(svgPath))
            throw new Exception("The independent chat-and-usage icon source must be present");

        var svg = File.ReadAllText(svgPath);
        if (!svg.Contains("<title>ChatGPT Usage Widget</title>", StringComparison.Ordinal) ||
            !svg.Contains("id=\"independent-usage-bubble\"", StringComparison.Ordinal) ||
            !svg.Contains("id=\"usage-bars\"", StringComparison.Ordinal) ||
            !svg.Contains("id=\"gpt-monogram\"", StringComparison.Ordinal) ||
            !svg.Contains(">GPT</text>", StringComparison.Ordinal) ||
            svg.Contains("OpenAI-white-monoblossom", StringComparison.Ordinal))
            throw new Exception("The executable icon must show a GPT monogram inside its independent usage-bubble mark");
    }),
    ("Usage panel keeps the compact limit rows and adds one meter per limit", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var progressBarCount = xaml.Split("<ProgressBar", StringSplitOptions.None).Length - 1;
        if (!xaml.Contains("Width=\"316\" Height=\"262\"", StringComparison.Ordinal) ||
            !xaml.Contains("HorizontalAlignment=\"Right\" VerticalAlignment=\"Bottom\" Margin=\"0,0,0,44\"", StringComparison.Ordinal) ||
            !xaml.Contains("CornerRadius=\"19,19,19,4\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"FiveHourRow\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"WeeklyRow\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"FiveHourProgress\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"WeeklyProgress\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"FiveHourResetPopup\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"WeeklyResetPopup\"", StringComparison.Ordinal) ||
            progressBarCount != 2)
            throw new Exception("Restore the compact rows and add green/gray meters to both limits");
    }),
    ("Background usage window hides without creating a minimized title bar", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "ManageUsageWindow.xaml.cs"));
        var start = source.IndexOf("public void StartInBackground()", StringComparison.Ordinal);
        var end = start < 0 ? -1 : source.IndexOf("public void ShowUsagePage()", start, StringComparison.Ordinal);
        var method = start < 0 || end < 0 ? string.Empty : source[start..end];
        if (!method.Contains("ShowInTaskbar = false", StringComparison.Ordinal) ||
            !method.Contains("Show();", StringComparison.Ordinal) ||
            !method.Contains("Hide();", StringComparison.Ordinal) ||
            method.Contains("WindowState = WindowState.Minimized", StringComparison.Ordinal))
            throw new Exception("Keep the background WebView hidden, not minimized");
    }),
    ("Usage refresh checks Windows accessibility before the DOM fallback", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "ManageUsageWindow.xaml.cs"));
        var start = source.IndexOf("private async Task<UsageSnapshot> ReadUsageSnapshotAsync()", StringComparison.Ordinal);
        var accessibilityRead = source.IndexOf("UsageAutomationReader.ReadWindowTextAsync", start, StringComparison.Ordinal);
        var domRead = source.IndexOf("ExecuteScriptAsync", start, StringComparison.Ordinal);
        if (start < 0 || accessibilityRead < 0 || domRead < 0 || accessibilityRead > domRead)
            throw new Exception("Try the live accessibility labels before the slower DOM fallback");
    }),
    ("Last reading is cached locally and can be loaded again", () =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"cache-test-{Guid.NewGuid():N}.json");
        var updatedAt = new DateTime(2026, 11, 26, 16, 0, 0, DateTimeKind.Local);
        var snapshot = new UsageSnapshot("Your Plus plan", "95% left", "98% left", "0 credits")
        {
            FiveHourReset = "Resets in 4h 6m",
            WeeklyReset = "Resets in 6d 7h"
        };
        try
        {
            UsageSnapshotCache.Save(snapshot, updatedAt, path);
            var loaded = UsageSnapshotCache.Load(path);
            if (loaded?.Snapshot != snapshot || loaded.UpdatedAt != updatedAt)
                throw new Exception($"Cache round-trip failed: {loaded}");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }),
    ("Codex account parser returns the connected email and plan", () =>
    {
        using var document = JsonDocument.Parse("""{"account":{"type":"chatgpt","email":"friend@gmail.com","planType":"plus"},"requiresOpenaiAuth":false}""");
        var account = CodexUsageParser.ParseAccount(document.RootElement);
        if (account?.Email != "friend@gmail.com" || account.PlanLabel != "Plus")
            throw new Exception($"Unexpected account parse: {account}");
    }),
    ("Codex rate windows map by duration and retain reset times", () =>
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var fiveHourReset = now.AddHours(4).AddMinutes(26).ToUnixTimeSeconds();
        var weeklyReset = now.AddDays(6).AddHours(7).ToUnixTimeSeconds();
        var payload = JsonSerializer.Serialize(new
        {
            rateLimits = new
            {
                planType = "plus",
                primary = new { usedPercent = 32, windowDurationMins = 10_080, resetsAt = weeklyReset },
                secondary = new { usedPercent = 18, windowDurationMins = 300, resetsAt = fiveHourReset },
                credits = new { hasCredits = false, unlimited = false, balance = "0" }
            }
        });
        using var document = JsonDocument.Parse(payload);
        var snapshot = CodexUsageParser.ParseRateLimits(document.RootElement, "plus", now);
        if (snapshot.Source != "Your Plus plan" || snapshot.FiveHourRemaining != "82% left" ||
            snapshot.WeeklyRemaining != "68% left" || snapshot.Credits != "0 credits" ||
            snapshot.FiveHourReset != "Resets in 4h 26m" || snapshot.WeeklyReset != "Resets in 6d 7h")
            throw new Exception($"Unexpected Codex usage parse: {snapshot}");
    }),
    ("Codex parser prefers the codex bucket and ignores a 15-minute window", () =>
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var payload = JsonSerializer.Serialize(new
        {
            rateLimits = new { planType = "plus", primary = new { usedPercent = 99, windowDurationMins = 15 } },
            rateLimitsByLimitId = new
            {
                codex = new
                {
                    planType = "plus",
                    primary = new { usedPercent = 20, windowDurationMins = 300 },
                    secondary = new { usedPercent = 44, windowDurationMins = 10_080 }
                },
                other = new { primary = new { usedPercent = 99, windowDurationMins = 300 } }
            }
        });
        using var document = JsonDocument.Parse(payload);
        var snapshot = CodexUsageParser.ParseRateLimits(document.RootElement, "plus", now);
        if (snapshot.FiveHourRemaining != "80% left" || snapshot.WeeklyRemaining != "56% left")
            throw new Exception($"Unexpected bucket selection: {snapshot}");
    }),
    ("Codex parser does not relabel unknown buckets as Codex", () =>
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var payload = JsonSerializer.Serialize(new
        {
            rateLimits = new
            {
                primary = new { usedPercent = 1, windowDurationMins = 300 },
                secondary = new { usedPercent = 2, windowDurationMins = 10_080 }
            },
            rateLimitsByLimitId = new
            {
                other = new
                {
                    primary = new { usedPercent = 3, windowDurationMins = 300 },
                    secondary = new { usedPercent = 4, windowDurationMins = 10_080 }
                }
            }
        });
        using var document = JsonDocument.Parse(payload);
        var snapshot = CodexUsageParser.ParseRateLimits(document.RootElement, "plus", now);
        if (snapshot.IsAvailable || snapshot.FiveHourRemaining is not null || snapshot.WeeklyRemaining is not null)
            throw new Exception($"A non-Codex rate bucket was shown: {snapshot}");
    }),
    ("Signout clears cached usage and caches do not cross accounts", () =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"cache-account-test-{Guid.NewGuid():N}.json");
        var snapshot = new UsageSnapshot("Your Plus plan", "82% left", "68% left", "0 credits");
        try
        {
            UsageSnapshotCache.Save(snapshot, DateTime.Now, path, "owner@gmail.com");
            if (UsageSnapshotCache.Load(path, "other@gmail.com") is not null ||
                UsageSnapshotCache.Load(path, "owner@gmail.com") is null ||
                UsageSnapshotCache.LoadForAccount(null, path) is not null)
                throw new Exception("Cached usage was not scoped to the signed-in account");
            UsageSnapshotCache.Clear(path);
            if (UsageSnapshotCache.Load(path) is not null || File.Exists(path))
                throw new Exception("Signout did not clear the cached usage");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }),
    ("Bundled Codex CLI is discovered beside the widget before any global install", () =>
    {
        var findExecutable = typeof(CodexCliLocator).GetMethod(
            "FindExecutable", new[] { typeof(string) })
            ?? throw new Exception("The widget must search for its bundled Codex CLI");
        var root = Path.Combine(Path.GetTempPath(), $"widget-codex-bundle-{Guid.NewGuid():N}");
        var expected = Path.Combine(root, "codex-cli", "bin", "codex.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(expected)!);
        File.WriteAllText(expected, "portable-test-placeholder");
        try
        {
            var actual = findExecutable.Invoke(null, new object?[] { root }) as string;
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new Exception($"Expected bundled CLI {expected}, got {actual ?? "<none>"}");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }),
    ("ChatGPT account-updated notification wakes the active sign-in", () =>
    {
        using var client = new CodexAppServerClient(
            "codex-not-started", Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        var waitersField = typeof(CodexAppServerClient).GetField(
            "_loginWaiters", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            ?? throw new Exception("Sign-in notification waiters are missing");
        var waiters = (System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource<bool>>)
            waitersField.GetValue(client)!;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiters.TryAdd("login-1", completion);
        var handleMessage = typeof(CodexAppServerClient).GetMethod(
            "HandleMessage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            ?? throw new Exception("App-server notification handler is missing");

        handleMessage.Invoke(client, new object[]
        {
            "{\"method\":\"account/updated\",\"params\":{\"authMode\":\"chatgpt\",\"planType\":\"plus\"}}"
        });

        if (!completion.Task.IsCompletedSuccessfully || !completion.Task.Result)
            throw new Exception("A persisted ChatGPT account update should wake the active browser sign-in");
    }),
    ("Sign-in reuses an existing widget-profile account without opening a browser", () =>
    {
        var resolver = typeof(CodexAppServerClient).GetMethod(
            "SignInWithExistingAccountCheckAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new Exception("Sign-in must check for an already-saved account first");
        var expected = new ChatGptAccount("test@example.com", "plus");
        var reads = 0;
        var loginStarts = 0;
        Func<Task<ChatGptAccount?>> readAccount = () =>
        {
            reads++;
            return Task.FromResult<ChatGptAccount?>(expected);
        };
        Func<Task<ChatGptAccount>> startSignIn = () =>
        {
            loginStarts++;
            return Task.FromResult(expected);
        };
        var task = (Task<ChatGptAccount>)resolver.Invoke(
            null, new object?[] { readAccount, startSignIn, CancellationToken.None })!;
        if (task.GetAwaiter().GetResult() != expected || reads != 1 || loginStarts != 0)
            throw new Exception("A saved account should reconcile without starting another browser login");
    }),
    ("Sign-in starts the browser flow when the widget profile is signed out", () =>
    {
        var resolver = typeof(CodexAppServerClient).GetMethod(
            "SignInWithExistingAccountCheckAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new Exception("Sign-in must provide a browser-login fallback");
        var expected = new ChatGptAccount("test@example.com", "plus");
        var reads = 0;
        var loginStarts = 0;
        Func<Task<ChatGptAccount?>> readAccount = () =>
        {
            reads++;
            return Task.FromResult<ChatGptAccount?>(null);
        };
        Func<Task<ChatGptAccount>> startSignIn = () =>
        {
            loginStarts++;
            return Task.FromResult(expected);
        };
        var task = (Task<ChatGptAccount>)resolver.Invoke(
            null, new object?[] { readAccount, startSignIn, CancellationToken.None })!;
        if (task.GetAwaiter().GetResult() != expected || reads != 2 || loginStarts != 1)
            throw new Exception("A signed-out profile should start one browser login after the bounded account check");
    }),
    ("Post-login reconciliation waits for the account to finish persisting", () =>
    {
        var resolver = typeof(CodexAppServerClient).GetMethod(
            "TryReadAccountAfterBrowserSignInAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new Exception("Post-login account reconciliation is missing");
        var expected = new ChatGptAccount("test@example.com", "plus");
        var reads = 0;
        Func<Task<ChatGptAccount?>> readAccount = () =>
        {
            reads++;
            return Task.FromResult<ChatGptAccount?>(reads < 4 ? null : expected);
        };
        var task = (Task<ChatGptAccount?>)resolver.Invoke(
            null, new object?[] { readAccount, CancellationToken.None })!;
        if (task.GetAwaiter().GetResult() != expected || reads != 4)
            throw new Exception("A delayed persisted account should be found without asking the user to click Sign in again");
    }),
    ("Persisted account is recovered after sign-in failure", () =>
    {
        var resolver = typeof(CodexAppServerClient).GetMethod(
            "TryReadAccountForRecoveryAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new Exception("Sign-in account reconciliation is missing");
        var expected = new ChatGptAccount("test@example.com", "plus");
        var reads = 0;
        Func<Task<ChatGptAccount?>> readAccount = () =>
        {
            reads++;
            return Task.FromResult<ChatGptAccount?>(expected);
        };
        var task = (Task<ChatGptAccount?>)resolver.Invoke(
            null, new object?[] { readAccount, CancellationToken.None })!;
        if (task.GetAwaiter().GetResult() != expected || reads != 1)
            throw new Exception("A saved account was not recovered after the failed completion event");
    }),
    ("Transient account-read failure is retried during sign-in recovery", () =>
    {
        var resolver = typeof(CodexAppServerClient).GetMethod(
            "TryReadAccountForRecoveryAsync",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new Exception("Sign-in account reconciliation is missing");
        var expected = new ChatGptAccount("test@example.com", "plus");
        var reads = 0;
        Func<Task<ChatGptAccount?>> readAccount = () =>
        {
            reads++;
            if (reads == 1)
                throw new IOException("simulated transient account read failure");
            return Task.FromResult<ChatGptAccount?>(expected);
        };
        var task = (Task<ChatGptAccount?>)resolver.Invoke(
            null, new object?[] { readAccount, CancellationToken.None })!;
        if (task.GetAwaiter().GetResult() != expected || reads != 2)
            throw new Exception("The post-login account read was not retried");
    }),
    ("ChatGPT sign-in avoids the hosted desktop-app handoff", () =>
    {
        var method = typeof(CodexAppServerClient).GetMethod(
            "CreateLoginStartParams",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (method is null)
            throw new Exception("Sign-in must use explicit local-callback options");
        var parameters = method.Invoke(null, null)
            ?? throw new Exception("Sign-in parameters were not created");
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(parameters));
        var root = document.RootElement;
        if (!root.TryGetProperty("type", out var type) || type.GetString() != "chatgpt" ||
            root.TryGetProperty("useHostedLoginSuccessPage", out _) ||
            root.TryGetProperty("appBrand", out _))
            throw new Exception("Sign-in must use the local success page, not launch a desktop app");
    }),
    ("Expanded widget has a draggable title and a close control after refresh", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        var refreshIndex = xaml.IndexOf("x:Name=\"RefreshButton\"", StringComparison.Ordinal);
        var closeIndex = xaml.IndexOf("x:Name=\"ClosePanelButton\"", StringComparison.Ordinal);
        var dragIndex = xaml.IndexOf("x:Name=\"SourceText\"", StringComparison.Ordinal);
        if (refreshIndex < 0 || closeIndex <= refreshIndex || dragIndex < 0 || dragIndex > refreshIndex ||
            !xaml.Contains("MouseLeftButtonDown=\"DragSurface_MouseLeftButtonDown\"", StringComparison.Ordinal) ||
            !xaml.Contains("Click=\"ClosePanelButton_Click\"", StringComparison.Ordinal) ||
            !source.Contains("private void DragSurface_MouseLeftButtonDown", StringComparison.Ordinal) ||
            !source.Contains("DragMove();", StringComparison.Ordinal) ||
            !source.Contains("private void ClosePanelButton_Click", StringComparison.Ordinal) ||
            !source.Contains("Top = bottom - Height;", StringComparison.Ordinal))
            throw new Exception("The expanded widget needs a draggable title, an adjacent close button, and stable positioning");
    }),
    ("Launcher can be dragged without treating the drag as a click", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        var start = xaml.IndexOf("<Button x:Name=\"ToggleButton\"", StringComparison.Ordinal);
        var end = start < 0 ? -1 : xaml.IndexOf("</Button>", start, StringComparison.Ordinal);
        var launcher = start < 0 || end < 0 ? string.Empty : xaml[start..(end + "</Button>".Length)];
        var dragStart = source.IndexOf("private void ToggleButton_PreviewMouseMove(", StringComparison.Ordinal);
        var dragEnd = dragStart < 0 ? -1 : source.IndexOf("private void ToggleButton_Click(", dragStart, StringComparison.Ordinal);
        var dragHandler = dragStart < 0 || dragEnd < 0 ? string.Empty : source[dragStart..dragEnd];
        if (!launcher.Contains("PreviewMouseLeftButtonDown=\"ToggleButton_PreviewMouseLeftButtonDown\"", StringComparison.Ordinal) ||
            !launcher.Contains("PreviewMouseMove=\"ToggleButton_PreviewMouseMove\"", StringComparison.Ordinal) ||
            !launcher.Contains("Cursor=\"SizeAll\"", StringComparison.Ordinal) ||
            !dragHandler.Contains("SystemParameters.MinimumHorizontalDragDistance", StringComparison.Ordinal) ||
            !dragHandler.Contains("SystemParameters.MinimumVerticalDragDistance", StringComparison.Ordinal) ||
            !dragHandler.Contains("ToggleButton.ReleaseMouseCapture();", StringComparison.Ordinal) ||
            !dragHandler.Contains("DragMove();", StringComparison.Ordinal) ||
            !source.Contains("_suppressLauncherClick", StringComparison.Ordinal))
            throw new Exception("The launcher needs a drag gesture that preserves normal click-to-open behavior");
    }),
    ("Close control offers both panel-close and program-exit actions", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        if (!xaml.Contains("x:Name=\"CloseOptionsPopup\"", StringComparison.Ordinal) ||
            !xaml.Contains("Content=\"Close panel\"", StringComparison.Ordinal) ||
            !xaml.Contains("Content=\"Exit program\"", StringComparison.Ordinal) ||
            !source.Contains("CloseOptionsPopup.IsOpen = !CloseOptionsPopup.IsOpen;", StringComparison.Ordinal) ||
            !source.Contains("private void ClosePanelChoice_Click", StringComparison.Ordinal) ||
            !source.Contains("private void ExitProgramChoice_Click", StringComparison.Ordinal) ||
            !source.Contains("Application.Current.Shutdown();", StringComparison.Ordinal))
            throw new Exception("The close control must offer a panel-only close and a full program exit");
    }),
    ("Widget reasserts its always-on-top position when another app activates", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");

        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        if (!xaml.Contains("Topmost=\"True\"", StringComparison.Ordinal) ||
            !source.Contains("Deactivated += Window_Deactivated;", StringComparison.Ordinal) ||
            !source.Contains("private void Window_Deactivated", StringComparison.Ordinal) ||
            !source.Contains("new WindowInteropHelper(this).Handle", StringComparison.Ordinal) ||
            !source.Contains("SetWindowPos(hwnd, HwndTopmost", StringComparison.Ordinal) ||
            !source.Contains("SwpNoActivate", StringComparison.Ordinal))
            throw new Exception("The floating widget must restore topmost z-order without taking focus");
    }),
    ("Widget exposes a single ChatGPT account sign-in row", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");
        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        if (!xaml.Contains("x:Name=\"AccountPlanText\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"AccountEmailText\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"AccountActionButton\"", StringComparison.Ordinal) ||
            !source.Contains("Sign in", StringComparison.Ordinal) ||
            !source.Contains("Sign out", StringComparison.Ordinal))
            throw new Exception("The compact widget needs one account row with email and Sign in/Sign out");
    }),
    ("Account email is masked by default and can be revealed explicitly", () =>
    {
        var formatterType = typeof(WidgetSettings).Assembly.GetType("ChatGPT_Usage_Widget.AccountEmailDisplay")
            ?? throw new Exception("The account email display formatter is missing");
        var format = formatterType.GetMethod("Format", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            ?? throw new Exception("The account email display formatter must expose Format");
        var masked = format.Invoke(null, new object?[] { "friend@gmail.com", false }) as string;
        var visible = format.Invoke(null, new object?[] { "friend@gmail.com", true }) as string;
        if (masked != "••••••••" || visible != "friend@gmail.com")
            throw new Exception($"Unexpected hidden/revealed email output: {masked} / {visible}");
    }),
    ("Account email visibility toggle is accessible and resets on sign-out", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");
        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        if (!xaml.Contains("x:Name=\"AccountEmailVisibilityButton\"", StringComparison.Ordinal) ||
            !xaml.Contains("Click=\"AccountEmailVisibilityButton_Click\"", StringComparison.Ordinal) ||
            !xaml.Contains("x:Name=\"AccountEmailEyeSlash\"", StringComparison.Ordinal) ||
            !source.Contains("private void AccountEmailVisibilityButton_Click", StringComparison.Ordinal) ||
            !source.Contains("_isEmailVisible = !_isEmailVisible;", StringComparison.Ordinal) ||
            !source.Contains("_isEmailVisible = false;", StringComparison.Ordinal) ||
            !source.Contains("AutomationProperties.SetName(AccountEmailVisibilityButton,", StringComparison.Ordinal) ||
            !source.Contains("AccountEmailVisibilityButton.Visibility", StringComparison.Ordinal))
            throw new Exception("The account email eye toggle must be accessible, account-scoped, and hidden when unavailable");
    }),
    ("Email visibility icon follows password-field conventions after the plan badge", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");
        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var source = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml.cs"));
        var badgeIndex = xaml.IndexOf("x:Name=\"AccountPlanBadge\"", StringComparison.Ordinal);
        var toggleIndex = xaml.IndexOf("x:Name=\"AccountEmailVisibilityButton\"", StringComparison.Ordinal);
        var planRowEnd = badgeIndex < 0 ? -1 : xaml.IndexOf("</StackPanel>", badgeIndex, StringComparison.Ordinal);
        var emailIndex = xaml.IndexOf("x:Name=\"AccountEmailText\"", StringComparison.Ordinal);
        if (badgeIndex < 0 || toggleIndex <= badgeIndex || planRowEnd <= toggleIndex || emailIndex <= planRowEnd ||
            !xaml.Contains("<Viewbox Width=\"16.1\" Height=\"16.1\"", StringComparison.Ordinal) ||
            !source.Contains("AccountEmailEyeSlash.Visibility = _isEmailVisible ? Visibility.Collapsed : Visibility.Visible;", StringComparison.Ordinal))
            throw new Exception("The larger eye-off/eye icon must follow the plan badge and indicate masked versus visible text");
    }),
    ("Paid-tier badge label is optically centered inside its pill", () =>
    {
        DirectoryInfo? projectRoot = new(AppContext.BaseDirectory);
        while (projectRoot is not null &&
               !File.Exists(Path.Combine(projectRoot.FullName, "ChatGPT Usage Widget.csproj")))
            projectRoot = projectRoot.Parent;
        if (projectRoot is null)
            throw new Exception("Could not locate the widget project root");
        var xaml = File.ReadAllText(Path.Combine(projectRoot.FullName, "MainWindow.xaml"));
        var start = xaml.IndexOf("x:Name=\"AccountPlanBadgeText\"", StringComparison.Ordinal);
        var end = start < 0 ? -1 : xaml.IndexOf("</TextBlock>", start, StringComparison.Ordinal);
        var badgeText = start < 0 || end < 0 ? string.Empty : xaml[start..end];
        if (!badgeText.Contains("VerticalAlignment=\"Center\"", StringComparison.Ordinal) ||
            !badgeText.Contains("HorizontalAlignment=\"Center\"", StringComparison.Ordinal) ||
            !badgeText.Contains("TextAlignment=\"Center\"", StringComparison.Ordinal) ||
            !badgeText.Contains("<TranslateTransform Y=\"1\" />", StringComparison.Ordinal))
            throw new Exception("The paid-tier label needs centered alignment with a small optical downward correction");
    })
};

foreach (var (name, run) in checks)
{
    run();
    Console.WriteLine($"PASS {name}");
}

if (Array.Exists(args, arg => string.Equals(arg, "--codex-smoke", StringComparison.Ordinal)))
{
    var executableArgument = Array.Find(args, arg =>
        arg.StartsWith("--codex-smoke-exe=", StringComparison.Ordinal));
    var executable = executableArgument is null
        ? CodexCliLocator.FindExecutable()
        : executableArgument["--codex-smoke-exe=".Length..];
    if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
        throw new Exception("Codex CLI is required for the app-server smoke test");
    var home = Path.Combine(AppContext.BaseDirectory, $"codex-smoke-{Guid.NewGuid():N}");
    Directory.CreateDirectory(home);
    File.WriteAllText(Path.Combine(home, "config.toml"), "cli_auth_credentials_store = \"file\"" + Environment.NewLine);
    try
    {
        var client = new CodexAppServerClient(executable, home);
        try
        {
            var account = client.ReadAccountAsync().GetAwaiter().GetResult();
            if (account is not null)
                throw new Exception("The isolated app-server profile should begin signed out");
            Console.WriteLine("PASS Codex app-server initializes and reads an isolated signed-out profile");
        }
        finally
        {
            client.Dispose();
        }

        string? authUrl = null;
        using (var loginClient = new CodexAppServerClient(executable, home, url =>
        {
            authUrl = url;
            throw new OperationCanceledException("Smoke test does not open a browser");
        }))
        {
            try { loginClient.SignInAsync().GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
        }

        if (authUrl is null || !Uri.TryCreate(authUrl, UriKind.Absolute, out var authUri) ||
            authUri.Host != "auth.openai.com")
            throw new Exception("Codex did not return the expected browser sign-in URL");
        var redirectParameter = authUri.Query.TrimStart('?').Split('&')
            .FirstOrDefault(part => part.StartsWith("redirect_uri=", StringComparison.Ordinal));
        var redirectText = redirectParameter is null
            ? string.Empty
            : Uri.UnescapeDataString(redirectParameter["redirect_uri=".Length..].Replace("+", " "));
        if (!Uri.TryCreate(redirectText, UriKind.Absolute, out var callbackUri) ||
            callbackUri.Host != "localhost" || callbackUri.Port != 1455)
            throw new Exception("ChatGPT sign-in did not return the expected localhost callback");
        Console.WriteLine("PASS ChatGPT sign-in URL uses the localhost callback without opening a browser");
    }
    finally
    {
        if (Directory.Exists(home)) Directory.Delete(home, recursive: true);
    }
}
