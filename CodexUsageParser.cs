using System;
using System.Linq;
using System.Text.Json;

namespace ChatGPT_Usage_Widget;

public sealed record ChatGptAccount(string? Email, string PlanType)
{
    public string PlanLabel => CodexUsageParser.FormatPlan(PlanType);
}

public static class CodexUsageParser
{
    public static ChatGptAccount? ParseAccount(JsonElement response)
    {
        if (!response.TryGetProperty("account", out var account) ||
            account.ValueKind != JsonValueKind.Object ||
            !account.TryGetProperty("type", out var type) ||
            !string.Equals(type.GetString(), "chatgpt", StringComparison.OrdinalIgnoreCase))
            return null;

        var email = account.TryGetProperty("email", out var emailElement) &&
                    emailElement.ValueKind == JsonValueKind.String
            ? emailElement.GetString()
            : null;
        var plan = account.TryGetProperty("planType", out var planElement) &&
                   planElement.ValueKind == JsonValueKind.String
            ? planElement.GetString() ?? "unknown"
            : "unknown";

        return new ChatGptAccount(string.IsNullOrWhiteSpace(email) ? null : email, plan);
    }

    public static UsageSnapshot ParseRateLimits(
        JsonElement response,
        string? accountPlanType = null,
        DateTimeOffset? now = null)
    {
        var bucket = FindCodexBucket(response);
        if (bucket is null)
            return new UsageSnapshot("ChatGPT · Codex", null, null, null);

        var plan = ReadString(bucket.Value, "planType") ?? accountPlanType ?? "unknown";
        var fiveHour = ReadWindow(bucket.Value, 300, now ?? DateTimeOffset.Now);
        var weekly = ReadWindow(bucket.Value, 10_080, now ?? DateTimeOffset.Now);
        var credits = ReadCredits(bucket.Value);

        return new UsageSnapshot(
            $"Your {FormatPlan(plan)} plan",
            fiveHour.Remaining,
            weekly.Remaining,
            credits)
        {
            FiveHourReset = fiveHour.Reset,
            WeeklyReset = weekly.Reset
        };
    }

    public static string FormatPlan(string? planType) => planType?.ToLowerInvariant() switch
    {
        "free" => "Free",
        "go" => "Go",
        "plus" => "Plus",
        "pro" or "prolite" => "Pro",
        "team" or "business" or "self_serve_business_prolite" or "self_serve_business_usage_based" => "Business",
        "enterprise" or "enterprise_cbp_automation" or "enterprise_cbp_usage_based" => "Enterprise",
        "edu" or "edu_plus" or "edu_pro" => "Education",
        _ => "ChatGPT"
    };

    private static JsonElement? FindCodexBucket(JsonElement response)
    {
        if (response.ValueKind != JsonValueKind.Object)
            return null;

        if (response.TryGetProperty("rateLimitsByLimitId", out var buckets) &&
            buckets.ValueKind == JsonValueKind.Object)
        {
            if (buckets.TryGetProperty("codex", out var codex) && codex.ValueKind == JsonValueKind.Object)
                return codex;

            return null;
        }

        return response.TryGetProperty("rateLimits", out var legacy) &&
               legacy.ValueKind == JsonValueKind.Object
            ? legacy
            : null;
    }

    private static (string? Remaining, string? Reset) ReadWindow(
        JsonElement bucket,
        long expectedDurationMinutes,
        DateTimeOffset now)
    {
        foreach (var propertyName in new[] { "primary", "secondary" })
        {
            if (!bucket.TryGetProperty(propertyName, out var window) ||
                window.ValueKind != JsonValueKind.Object ||
                !window.TryGetProperty("windowDurationMins", out var duration) ||
                !duration.TryGetInt64(out var minutes) ||
                minutes != expectedDurationMinutes)
                continue;

            string? remaining = null;
            if (window.TryGetProperty("usedPercent", out var used) && used.TryGetInt32(out var usedPercent))
                remaining = $"{100 - Math.Clamp(usedPercent, 0, 100)}% left";

            string? reset = null;
            if (window.TryGetProperty("resetsAt", out var resetsAt) &&
                resetsAt.ValueKind == JsonValueKind.Number &&
                resetsAt.TryGetInt64(out var unixSeconds))
                reset = FormatReset(unixSeconds, now);

            return (remaining, reset);
        }

        return (null, null);
    }

    private static string? ReadCredits(JsonElement bucket)
    {
        if (!bucket.TryGetProperty("credits", out var credits) ||
            credits.ValueKind != JsonValueKind.Object ||
            !credits.TryGetProperty("balance", out var balance) ||
            balance.ValueKind != JsonValueKind.String)
            return null;

        var value = balance.GetString()?.Trim();
        return string.IsNullOrEmpty(value) ? null : $"{value} credits";
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string FormatReset(long unixSeconds, DateTimeOffset now)
    {
        DateTimeOffset resetAt;
        try
        {
            resetAt = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime();
        }
        catch (ArgumentOutOfRangeException)
        {
            return "Reset time unavailable";
        }

        var remaining = resetAt - now.ToLocalTime();
        if (remaining <= TimeSpan.Zero)
            return "Resetting now";

        var totalMinutes = (long)Math.Ceiling(remaining.TotalMinutes);
        if (totalMinutes >= 24 * 60)
        {
            var days = totalMinutes / (24 * 60);
            var hours = (totalMinutes % (24 * 60)) / 60;
            return hours == 0 ? $"Resets in {days}d" : $"Resets in {days}d {hours}h";
        }

        if (totalMinutes >= 60)
        {
            var hours = totalMinutes / 60;
            var minutes = totalMinutes % 60;
            return minutes == 0 ? $"Resets in {hours}h" : $"Resets in {hours}h {minutes}m";
        }

        return totalMinutes == 0 ? "Resets in <1m" : $"Resets in {totalMinutes}m";
    }
}
