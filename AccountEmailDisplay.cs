namespace ChatGPT_Usage_Widget;

internal static class AccountEmailDisplay
{
    public const string HiddenValue = "••••••••";

    public static string Format(string? email, bool isVisible)
    {
        if (string.IsNullOrWhiteSpace(email))
            return "Email unavailable";

        return isVisible ? email : HiddenValue;
    }
}
