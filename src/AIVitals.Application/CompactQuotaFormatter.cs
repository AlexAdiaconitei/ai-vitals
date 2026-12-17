using System.Globalization;

namespace AIVitals.Application;

public sealed record CompactVerticalGauge(
    string Label,
    double UsageValue,
    string UsageText,
    string DetailText,
    bool IsStale);

public sealed record CompactVerticalGroup(
    string? Header,
    IReadOnlyList<CompactVerticalGauge> Gauges);

public sealed record CompactProviderSummary(
    double PrimaryUsageValue,
    bool IsStale,
    string HorizontalText,
    IReadOnlyList<CompactVerticalGroup> VerticalGroups);

public static class CompactQuotaFormatter
{
    public static CompactProviderSummary Format(
        string providerId,
        IReadOnlyList<QuotaBandSnapshot> snapshots,
        DateTimeOffset nowUtc,
        string language)
    {
        if (snapshots.Count == 0)
        {
            return new CompactProviderSummary(
                0,
                false,
                "—",
                [new CompactVerticalGroup(null, [new CompactVerticalGauge("—", 0, "—", string.Empty, false)])]);
        }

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

    public static string FormatCountdownOrEmpty(QuotaBandSnapshot band, DateTimeOffset nowUtc) =>
        band.IsActive && band.ResetsAtUtc is { } reset
            ? FormatCountdown(reset.ToUniversalTime() - nowUtc.ToUniversalTime())
            : string.Empty;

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

    public static string FormatRoundedPercentage(QuotaBandSnapshot band) =>
        band.IsActive
            ? $"{Math.Round(band.UsedPercentage, MidpointRounding.AwayFromZero):0}%"
            : "0%";

    private static CompactProviderSummary FormatStandard(
        IReadOnlyList<QuotaBandSnapshot> snapshots,
        DateTimeOffset nowUtc,
        string language,
        double primaryUsage,
        bool isStale)
    {
        var horizontalParts = new List<string>(snapshots.Count);
        var gauges = new List<CompactVerticalGauge>(snapshots.Count);

        foreach (var band in snapshots)
        {
            var variant = QuotaSourceMetadata.Variant(band.Observation.Source);
            var variantPrefix = variant is null ? string.Empty : $"{FormatCompactVariant(variant)} ";
            horizontalParts.Add($"{variantPrefix}{FormatBandReading(band, nowUtc, language)}");
            gauges.Add(CreateGauge(StandardShortLabel(band, variant), band, nowUtc, language));
        }

        return new CompactProviderSummary(
            primaryUsage,
            isStale,
            string.Join(" · ", horizontalParts),
            [new CompactVerticalGroup(null, gauges)]);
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

        var pools = new List<(string Label, QuotaBandSnapshot[] Bands)>();
        if (geminiBands.Length > 0) pools.Add(("Gemini", geminiBands));
        if (thirdPartyBands.Length > 0) pools.Add(("Claude/GPT", thirdPartyBands));
        if (otherBands.Length > 0) pools.Add(("Other", otherBands));

        var horizontalPools = new List<string>(pools.Count);
        var groups = new List<CompactVerticalGroup>(pools.Count);

        foreach (var (label, bands) in pools)
        {
            var readings = bands.Select(band => FormatBandReading(band, nowUtc, language)).ToArray();
            horizontalPools.Add($"{label} {string.Join(" · ", readings)}");
            var gauges = bands.Select(band => CreateGauge(PeriodShortLabel(band), band, nowUtc, language)).ToArray();
            groups.Add(new CompactVerticalGroup(label, gauges));
        }

        return new CompactProviderSummary(
            primaryUsage,
            isStale,
            string.Join(" | ", horizontalPools),
            groups);
    }

    private static CompactProviderSummary FormatGemini(
        IReadOnlyList<QuotaBandSnapshot> snapshots,
        DateTimeOffset nowUtc,
        string language,
        double primaryUsage,
        bool isStale)
    {
        var horizontalParts = new List<string>(snapshots.Count);
        var gauges = new List<CompactVerticalGauge>(snapshots.Count);

        foreach (var band in snapshots)
        {
            var variant = QuotaSourceMetadata.Variant(band.Observation.Source);
            var modelLabel = FormatCompactGeminiModel(variant);
            var reading = FormatBandReading(band, nowUtc, language);
            horizontalParts.Add(string.IsNullOrEmpty(modelLabel) ? reading : $"{modelLabel} {reading}");
            var gaugeLabel = string.IsNullOrEmpty(modelLabel) ? PeriodShortLabel(band) : FormatVerticalGeminiModel(variant);
            gauges.Add(CreateGauge(gaugeLabel, band, nowUtc, language));
        }

        return new CompactProviderSummary(
            primaryUsage,
            isStale,
            string.Join(" · ", horizontalParts),
            [new CompactVerticalGroup(null, gauges)]);
    }

    private static CompactVerticalGauge CreateGauge(
        string label,
        QuotaBandSnapshot band,
        DateTimeOffset nowUtc,
        string language) => new(
        label,
        band.IsActive ? Math.Clamp((double)band.UsedPercentage, 0, 100) : 0,
        FormatRoundedPercentage(band),
        FormatResetOrPeriod(band, nowUtc, language),
        band.IsActive && !band.IsCurrent);

    private static string FormatBandReading(QuotaBandSnapshot band, DateTimeOffset nowUtc, string language)
    {
        var percentage = FormatRoundedPercentage(band);
        var suffix = FormatResetOrPeriod(band, nowUtc, language);
        return string.IsNullOrEmpty(suffix) ? percentage : $"{percentage} {suffix}";
    }

    private static string StandardShortLabel(QuotaBandSnapshot band, string? variant) => variant switch
    {
        "apps" => "W·A",
        "sonnet" => "W·S",
        "opus" => "W·O",
        "3p" => band.Period == QuotaPeriod.FiveHours ? "5H·3P" : "W·3P",
        not null => FormatCompactVariant(variant),
        _ => PeriodShortLabel(band)
    };

    private static string PeriodShortLabel(QuotaBandSnapshot band) => band.Period switch
    {
        QuotaPeriod.FiveHours => "5H",
        QuotaPeriod.Daily => "D",
        QuotaPeriod.Weekly => "W",
        QuotaPeriod.Monthly => "M",
        QuotaPeriod.Custom when band.Duration is { TotalDays: >= 1 } duration => $"{duration.TotalDays:0}D",
        QuotaPeriod.Custom when band.Duration is { } duration => $"{duration.TotalHours:0}H",
        _ => "Q"
    };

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
            .Replace("Flash", "Fl", StringComparison.OrdinalIgnoreCase);
        return label.Length <= 7 ? label : label[..7];
    }
}
