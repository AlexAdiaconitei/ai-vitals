using System.Globalization;

namespace AIVitals.Application;

public enum CompactLineKind
{
    Label,
    Value,
    Detail
}

public sealed record CompactVerticalLine(string Text, CompactLineKind Kind = CompactLineKind.Value);

public sealed record CompactProviderSummary(
    double PrimaryUsageValue,
    bool IsStale,
    string HorizontalText,
    IReadOnlyList<CompactVerticalLine> VerticalLines);

public static class CompactQuotaFormatter
{
    public static CompactProviderSummary Format(
        string providerId,
        IReadOnlyList<QuotaBandSnapshot> snapshots,
        DateTimeOffset nowUtc,
        string language)
    {
        if (snapshots.Count == 0)
            return new CompactProviderSummary(0, false, "—", [new CompactVerticalLine("—")]);

        var tightest = snapshots
            .OrderByDescending(band => band.IsActive ? band.UsedPercentage : 0m)
            .ThenBy(band => band.Duration ?? TimeSpan.MaxValue)
            .First();
        var primaryUsage = tightest.IsActive ? Math.Clamp((double)tightest.UsedPercentage, 0, 100) : 0d;
        var isStale = tightest.IsActive && !tightest.IsCurrent;

        if (providerId.Equals("antigravity", StringComparison.OrdinalIgnoreCase))
            return FormatAntigravity(snapshots, nowUtc, language, primaryUsage, isStale);

        if (providerId.Equals("gemini", StringComparison.OrdinalIgnoreCase))
            return FormatGemini(snapshots, nowUtc, language, primaryUsage, isStale);

        return FormatStandard(snapshots, nowUtc, language, primaryUsage, isStale);
    }

    public static string FormatResetOrPeriod(QuotaBandSnapshot band, DateTimeOffset nowUtc, string language)
    {
        if (band.IsActive && band.ResetsAtUtc is { } reset)
            return FormatCountdown(reset.ToUniversalTime() - nowUtc.ToUniversalTime());

        var isEnglish = language.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        return band.Period switch
        {
            QuotaPeriod.FiveHours => "5h",
            QuotaPeriod.Daily => "24h",
            QuotaPeriod.Weekly => isEnglish ? "wk" : "sem",
            QuotaPeriod.Monthly => isEnglish ? "mo" : "mes",
            QuotaPeriod.Custom when band.Duration is { TotalDays: >= 1 } duration => $"{(int)Math.Round(duration.TotalDays)}d",
            QuotaPeriod.Custom when band.Duration is { TotalHours: >= 1 } duration => $"{(int)Math.Round(duration.TotalHours)}h",
            _ => string.Empty
        };
    }

    public static string FormatCountdown(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.FromSeconds(30)) return "<1m";
        if (remaining.TotalDays >= 1)
        {
            var days = (int)remaining.TotalDays;
            var hours = remaining.Hours;
            return hours > 0 ? $"{days}d {hours}h" : $"{days}d";
        }

        if (remaining.TotalHours >= 1)
        {
            var hours = (int)remaining.TotalHours;
            var minutes = remaining.Minutes;
            return minutes > 0 ? $"{hours}h {minutes}m" : $"{hours}h";
        }

        var totalMinutes = Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes));
        return $"{totalMinutes}m";
    }

    private static CompactProviderSummary FormatStandard(
        IReadOnlyList<QuotaBandSnapshot> snapshots,
        DateTimeOffset nowUtc,
        string language,
        double primaryUsage,
        bool isStale)
    {
        var horizontalParts = new List<string>(snapshots.Count);
        var verticalLines = new List<CompactVerticalLine>(snapshots.Count);

        foreach (var band in snapshots)
        {
            var variant = QuotaSourceMetadata.Variant(band.Observation.Source);
            var variantPrefix = variant is null ? string.Empty : $"{FormatCompactVariant(variant)} ";
            var reading = FormatBandReading(band, nowUtc, language);
            horizontalParts.Add($"{variantPrefix}{reading}");
            if (variant is not null)
                verticalLines.Add(new CompactVerticalLine(FormatCompactVariant(variant), CompactLineKind.Label));
            AddVerticalReading(verticalLines, band, nowUtc, language);
        }

        return new CompactProviderSummary(
            primaryUsage,
            isStale,
            string.Join(" · ", horizontalParts),
            verticalLines);
    }

    private static CompactProviderSummary FormatAntigravity(
        IReadOnlyList<QuotaBandSnapshot> snapshots,
        DateTimeOffset nowUtc,
        string language,
        double primaryUsage,
        bool isStale)
    {
        var geminiBands = snapshots.Where(band => QuotaSourceMetadata.Variant(band.Observation.Source) is null).ToArray();
        var thirdPartyBands = snapshots.Where(band => string.Equals(QuotaSourceMetadata.Variant(band.Observation.Source), "3p", StringComparison.OrdinalIgnoreCase)).ToArray();
        var otherBands = snapshots
            .Where(band =>
            {
                var variant = QuotaSourceMetadata.Variant(band.Observation.Source);
                return variant is not null && !variant.Equals("3p", StringComparison.OrdinalIgnoreCase);
            })
            .ToArray();

        var pools = new List<(string HorizontalLabel, string VerticalLabel, QuotaBandSnapshot[] Bands)>();
        if (geminiBands.Length > 0) pools.Add(("Gemini", "Gemini", geminiBands));
        if (thirdPartyBands.Length > 0) pools.Add(("Claude/GPT", "C/GPT", thirdPartyBands));
        if (otherBands.Length > 0) pools.Add(("Other", "Other", otherBands));

        var horizontalPools = new List<string>(pools.Count);
        var verticalLines = new List<CompactVerticalLine>();

        foreach (var (horizontalLabel, verticalLabel, bands) in pools)
        {
            var readings = bands.Select(band => FormatBandReading(band, nowUtc, language)).ToArray();
            horizontalPools.Add($"{horizontalLabel} {string.Join(" · ", readings)}");
            verticalLines.Add(new CompactVerticalLine(verticalLabel, CompactLineKind.Label));
            foreach (var band in bands)
                AddVerticalReading(verticalLines, band, nowUtc, language);
        }

        return new CompactProviderSummary(
            primaryUsage,
            isStale,
            string.Join(" | ", horizontalPools),
            verticalLines);
    }

    private static CompactProviderSummary FormatGemini(
        IReadOnlyList<QuotaBandSnapshot> snapshots,
        DateTimeOffset nowUtc,
        string language,
        double primaryUsage,
        bool isStale)
    {
        var horizontalParts = new List<string>(snapshots.Count);
        var verticalLines = new List<CompactVerticalLine>(snapshots.Count);

        foreach (var band in snapshots)
        {
            var variant = QuotaSourceMetadata.Variant(band.Observation.Source);
            var modelLabel = FormatCompactGeminiModel(variant);
            var reading = FormatBandReading(band, nowUtc, language);
            if (string.IsNullOrEmpty(modelLabel))
            {
                horizontalParts.Add(reading);
            }
            else
            {
                horizontalParts.Add($"{modelLabel} {reading}");
                verticalLines.Add(new CompactVerticalLine(FormatVerticalGeminiModel(variant), CompactLineKind.Label));
            }
            AddVerticalReading(verticalLines, band, nowUtc, language);
        }

        return new CompactProviderSummary(
            primaryUsage,
            isStale,
            string.Join(" · ", horizontalParts),
            verticalLines);
    }

    private static string FormatBandReading(QuotaBandSnapshot band, DateTimeOffset nowUtc, string language)
    {
        var percentage = FormatPercentage(band);
        var suffix = FormatResetOrPeriod(band, nowUtc, language);
        return string.IsNullOrEmpty(suffix) ? percentage : $"{percentage} {suffix}";
    }

    private static void AddVerticalReading(
        List<CompactVerticalLine> lines,
        QuotaBandSnapshot band,
        DateTimeOffset nowUtc,
        string language)
    {
        lines.Add(new CompactVerticalLine(FormatPercentage(band)));
        var suffix = FormatResetOrPeriod(band, nowUtc, language).Replace(" ", string.Empty, StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(suffix))
            lines.Add(new CompactVerticalLine(suffix, CompactLineKind.Detail));
    }

    private static string FormatPercentage(QuotaBandSnapshot band) =>
        band.IsActive ? $"{band.UsedPercentage:0.#}%" : "0%";

    public static string FormatCountdownOrEmpty(QuotaBandSnapshot band, DateTimeOffset nowUtc) =>
        band.IsActive && band.ResetsAtUtc is { } reset
            ? FormatCountdown(reset.ToUniversalTime() - nowUtc.ToUniversalTime())
            : string.Empty;

    private static string FormatCompactVariant(string variant) => variant switch
    {
        "apps" => "Apps",
        "sonnet" => "Sonnet",
        "opus" => "Opus",
        "3p" => "Claude/GPT",
        _ => string.Join(' ', variant.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(part.ToLowerInvariant())))
    };

    private static string FormatCompactGeminiModel(string? variant)
    {
        if (string.IsNullOrWhiteSpace(variant)) return string.Empty;
        var trimmed = variant.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase)
            ? variant["gemini-".Length..]
            : variant;
        return string.Join(' ', trimmed.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(part.ToLowerInvariant())));
    }

    private static string FormatVerticalGeminiModel(string? variant)
    {
        var label = FormatCompactGeminiModel(variant)
            .Replace("Flash", "Fl", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", string.Empty, StringComparison.Ordinal);
        return label.Length <= 7 ? label : label[..7];
    }
}
