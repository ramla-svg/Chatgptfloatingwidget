using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json;

namespace ChatGPT_Usage_Widget;

public sealed record UsageSnapshot(
    string Source,
    string? FiveHourRemaining,
    string? WeeklyRemaining,
    string? Credits)
{
    public string? FiveHourReset { get; init; }
    public string? WeeklyReset { get; init; }
    public bool IsAvailable => FiveHourRemaining is not null || WeeklyRemaining is not null || Credits is not null;
}

public static class UsageTextParser
{
    private static readonly Regex LimitLabel = new(
        @"\b(?:5\s*[-–‑]?\s*hour|weekly)\s+limit\b|\bcredits\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RemainingValue = new(
        @"\b\d{1,3}\s*%\s*left\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ResetValue = new(
        @"\bResets?\s+in\s+[^\r\n]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CreditValue = new(
        @"\b([\d,]+)\s+credits?(?:\s+(?:remaining|left))?\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static UsageSnapshot Parse(string pageText)
    {
        ArgumentNullException.ThrowIfNull(pageText);

        var fiveHour = FindLimit(pageText, @"\b5\s*[-–‑]?\s*hour\s+limit\b");
        var weekly = FindLimit(pageText, @"\bweekly\s+limit\b");
        var creditMatch = CreditValue.Match(pageText);
        var credits = creditMatch.Success ? $"{creditMatch.Groups[1].Value} credits" : null;

        var planMatch = Regex.Match(pageText,
            @"\bChatGPT\s+(Plus|Pro|Business|Enterprise)\b",
            RegexOptions.IgnoreCase);
        var plan = planMatch.Success
            ? char.ToUpperInvariant(planMatch.Groups[1].Value[0]) + planMatch.Groups[1].Value[1..].ToLowerInvariant()
            : "ChatGPT";

        return new UsageSnapshot($"Your {plan} plan", fiveHour.Remaining, weekly.Remaining, credits)
        {
            FiveHourReset = fiveHour.Reset,
            WeeklyReset = weekly.Reset
        };
    }

    public static UsageSnapshot ParseAccessibilityJson(string axJson)
    {
        ArgumentNullException.ThrowIfNull(axJson);
        using var document = JsonDocument.Parse(axJson);
        if (!document.RootElement.TryGetProperty("nodes", out var nodes) ||
            nodes.ValueKind != JsonValueKind.Array)
            return Parse(string.Empty);

        var text = new StringBuilder();
        foreach (var node in nodes.EnumerateArray())
        {
            if (!node.TryGetProperty("name", out var name) ||
                name.ValueKind != JsonValueKind.Object ||
                !name.TryGetProperty("value", out var value) ||
                value.ValueKind != JsonValueKind.String)
                continue;

            var label = value.GetString();
            if (!string.IsNullOrWhiteSpace(label))
                text.AppendLine(label);
        }
        return Parse(text.ToString());
    }

    private static LimitReading FindLimit(string text, string labelPattern)
    {
        var label = Regex.Match(text, labelPattern, RegexOptions.IgnoreCase);
        if (!label.Success)
            return new LimitReading(null, null);

        var next = LimitLabel.Match(text, label.Index + label.Length);
        var sectionStart = label.Index + label.Length;
        var sectionEnd = next.Success ? next.Index : text.Length;
        var section = text.Substring(sectionStart, sectionEnd - sectionStart);
        var remaining = RemainingValue.Match(section);
        var reset = ResetValue.Match(section);
        return new LimitReading(
            remaining.Success ? Regex.Replace(remaining.Value, @"\s+", " ").Trim() : null,
            reset.Success ? Regex.Replace(reset.Value, @"\s+", " ").Trim() : null);
    }

    private sealed record LimitReading(string? Remaining, string? Reset);
}
