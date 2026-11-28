using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace ChatGPT_Usage_Widget;

public static class WidgetSettings
{
    public const string UsageUrl = "https://chatgpt.com/#settings/usage";
    public static ProcessStartInfo CreateUsagePageStartInfo() => new(UsageUrl) { UseShellExecute = true };
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);

    private sealed record WidgetUserSettings(string? Theme);

    private static string GetWidgetSettingsFilePath(string? settingsFilePathOverride) =>
        settingsFilePathOverride ?? Path.Combine(GetAppDataFolder(), "widget-settings.json");

    public static string LoadThemePreference(string? settingsFilePathOverride = null)
    {
        var path = GetWidgetSettingsFilePath(settingsFilePathOverride);
        try
        {
            if (!File.Exists(path))
                return "Dark";
            var theme = JsonSerializer.Deserialize<WidgetUserSettings>(File.ReadAllText(path))?.Theme;
            return NormalizeTheme(theme);
        }
        catch (IOException)
        {
            return "Dark";
        }
        catch (UnauthorizedAccessException)
        {
            return "Dark";
        }
        catch (JsonException)
        {
            return "Dark";
        }
    }

    public static void SaveThemePreference(string theme, string? settingsFilePathOverride = null)
    {
        var path = GetWidgetSettingsFilePath(settingsFilePathOverride);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var settings = new WidgetUserSettings(NormalizeTheme(theme));
        File.WriteAllText(path, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string NormalizeTheme(string? theme) =>
        string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";

    public const string PageTextScript = """
        (() => {
          const parts = [];
          const walk = root => {
            if (root instanceof Document && root.body?.innerText) parts.push(root.body.innerText);
            if (!root.querySelectorAll) return;
            for (const node of root.querySelectorAll('*')) {
              if (node.shadowRoot) walk(node.shadowRoot);
              if (node.children.length === 0 && node.innerText) parts.push(node.innerText);
            }
          };
          walk(document);
          return parts.join(String.fromCharCode(10));
        })()
        """;

    public static string GetCacheFilePath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChatGPTUsageWidget", "usage-cache.json");

    public static string GetUserDataFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChatGPTUsageWidget", "WebView2");

    public static string GetAppDataFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChatGPTUsageWidget");

    public static string GetCodexHomeFolder() =>
        Path.Combine(GetAppDataFolder(), "CodexHome");

    public static void EnsureCodexHome(string? homeOverride = null)
    {
        var home = homeOverride ?? GetCodexHomeFolder();
        Directory.CreateDirectory(home);
        var configPath = Path.Combine(home, "config.toml");
        if (!File.Exists(configPath))
            File.WriteAllText(configPath, "cli_auth_credentials_store = \"keyring\"" + Environment.NewLine);
    }
}
