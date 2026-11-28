
using System.IO;
using System.Text.Json;

namespace ChatGPT_Usage_Widget;

public sealed record CachedUsage(UsageSnapshot Snapshot, DateTime UpdatedAt, string? AccountEmail = null);

public static class UsageSnapshotCache
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static CachedUsage? Load(string? path = null, string? accountEmail = null)
    {
        path ??= WidgetSettings.GetCacheFilePath();
        try
        {
            if (!File.Exists(path))
                return null;
            var cached = JsonSerializer.Deserialize<CachedUsage>(File.ReadAllText(path));
            if (cached?.Snapshot.IsAvailable != true)
                return null;
            if (accountEmail is not null &&
                !string.Equals(cached.AccountEmail, accountEmail, StringComparison.OrdinalIgnoreCase))
                return null;
            return cached;
        }
        catch
        {
            return null;
        }
    }

    public static CachedUsage? LoadForAccount(string? accountEmail, string? path = null)
    {
        if (string.IsNullOrWhiteSpace(accountEmail))
            return null;
        return Load(path, accountEmail);
    }

    public static void Save(UsageSnapshot snapshot, DateTime updatedAt, string? path = null, string? accountEmail = null)
    {
        if (!snapshot.IsAvailable)
            return;

        path ??= WidgetSettings.GetCacheFilePath();
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllText(path, JsonSerializer.Serialize(new CachedUsage(snapshot, updatedAt, accountEmail), Options));
    }

    public static void Clear(string? path = null)
    {
        path ??= WidgetSettings.GetCacheFilePath();
        if (File.Exists(path))
            File.Delete(path);
    }
}
