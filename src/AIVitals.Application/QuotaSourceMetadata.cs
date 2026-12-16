namespace AIVitals.Application;

public static class QuotaSourceMetadata
{
    private const string RateLimitMarker = "rate-limit:";

    public static string? Suffix(string source)
    {
        var markerIndex = source.IndexOf(RateLimitMarker, StringComparison.OrdinalIgnoreCase);
        return markerIndex >= 0 ? source[(markerIndex + RateLimitMarker.Length)..] : null;
    }

    public static TimeSpan? NominalDuration(string source) => Suffix(source) switch
    {
        null => null,
        var suffix when suffix.StartsWith("five-hour", StringComparison.OrdinalIgnoreCase) => TimeSpan.FromHours(5),
        var suffix when suffix.StartsWith("daily", StringComparison.OrdinalIgnoreCase) ||
                        suffix.Equals("24h", StringComparison.OrdinalIgnoreCase) => TimeSpan.FromDays(1),
        var suffix when suffix.StartsWith("seven-day", StringComparison.OrdinalIgnoreCase) => TimeSpan.FromDays(7),
        var suffix when suffix.StartsWith("monthly", StringComparison.OrdinalIgnoreCase) => TimeSpan.FromDays(30),
        _ => null
    };

    public static string? Variant(string source)
    {
        var suffix = Suffix(source);
        if (suffix is null) return null;
        if (suffix.Contains("oauth-apps", StringComparison.OrdinalIgnoreCase)) return "apps";
        if (suffix.Contains("sonnet", StringComparison.OrdinalIgnoreCase)) return "sonnet";
        if (suffix.Contains("opus", StringComparison.OrdinalIgnoreCase)) return "opus";
        if (suffix.EndsWith("-3p", StringComparison.OrdinalIgnoreCase) ||
            suffix.StartsWith("3p-", StringComparison.OrdinalIgnoreCase))
            return "3p";
        if (suffix.StartsWith("model:", StringComparison.OrdinalIgnoreCase))
            return suffix["model:".Length..];
        return null;
    }
}
