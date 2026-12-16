using AIVitals.Domain;

namespace AIVitals.Application;

public enum QuotaBandKind
{
    Immediate,
    Total
}

public enum QuotaPeriod
{
    Unknown,
    FiveHours,
    Daily,
    Weekly,
    Monthly,
    Custom
}

public sealed record QuotaBandSnapshot(
    QuotaBandKind Kind,
    QuotaPeriod Period,
    decimal UsedPercentage,
    bool IsActive,
    bool IsCurrent,
    DateTimeOffset? ResetsAtUtc,
    TimeSpan? Duration,
    UsageObservation Observation);

public static class QuotaBandProjection
{
    private static readonly TimeSpan CurrentFor = TimeSpan.FromMinutes(5);
    // Codex reports an unused window as starting at the server's "now". A local clock a few
    // seconds behind would otherwise see that window as not yet started.
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(2);

    public static IReadOnlyList<QuotaBandSnapshot> Project(
        IEnumerable<UsageObservation> observations,
        DateTimeOffset nowUtc)
    {
        nowUtc = nowUtc.ToUniversalTime();
        var candidates = observations
            .Where(item =>
                item.Capability == UsageCapability.QuotaWindow &&
                item.Value is >= 0 and <= 100 &&
                item.Unit.Equals("percent", StringComparison.OrdinalIgnoreCase))
            .Where(item => !IsHiddenCodexQuota(item))
            // Older builds persisted any OAuth object carrying `utilization` as a quota. Keep those
            // observations in history, but do not give an unclassified, windowless field a live band.
            .Where(item => !IsOAuth(item) || DurationOf(item) is not null)
            .GroupBy(QuotaIdentity, StringComparer.OrdinalIgnoreCase)
            .Select(group => group
                .OrderByDescending(item => IsActive(item, nowUtc))
                .ThenByDescending(ResetMinute)
                .ThenByDescending(item => item.Value)
                .ThenByDescending(IsOAuth)
                .ThenByDescending(item => IsCurrent(item, nowUtc))
                .ThenByDescending(item => item.ObservedAtUtc)
                .First())
            .OrderBy(item => DurationOf(item) ?? TimeSpan.MaxValue)
            .ThenBy(item => item.Source, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (candidates.Length == 0) return [];

        if (candidates.Length == 1)
            return [Create(ClassifySingle(candidates[0]), candidates[0], nowUtc)];

        return candidates
            .Select((observation, index) => Create(
                index == 0 ? QuotaBandKind.Immediate : QuotaBandKind.Total,
                observation,
                nowUtc))
            .ToArray();
    }

    private static QuotaBandSnapshot Create(
        QuotaBandKind kind,
        UsageObservation observation,
        DateTimeOffset nowUtc)
    {
        var duration = DurationOf(observation);
        var starts = observation.Window?.StartsAtUtc;
        var reset = observation.Window?.ResetsAtUtc;
        var isActive = (starts is null || starts <= nowUtc + ClockSkew) && (reset is null || reset > nowUtc);
        var age = nowUtc - observation.ObservedAtUtc.ToUniversalTime();
        var isCurrent = isActive && age <= CurrentFor;

        return new QuotaBandSnapshot(
            kind,
            ClassifyPeriod(duration),
            isActive ? observation.Value!.Value : 0m,
            isActive,
            isCurrent,
            isActive ? reset : null,
            duration,
            observation);
    }

    private static QuotaBandKind ClassifySingle(UsageObservation observation) =>
        DurationOf(observation) is { } duration && duration <= TimeSpan.FromDays(1)
            ? QuotaBandKind.Immediate
            : QuotaBandKind.Total;

    /// <summary>
    /// The observed window when the provider published one, and the duration its name implies when
    /// it did not. A window with no usage yet is reported without a reset instant, and a band that
    /// lost its duration would be sorted and labelled as an unknown quota.
    /// </summary>
    private static TimeSpan? DurationOf(UsageObservation observation) =>
        observation.Window?.ResetsAtUtc is { } reset
            ? reset - observation.Window.StartsAtUtc
            : QuotaSourceMetadata.NominalDuration(observation.Source);

    private static bool IsActive(UsageObservation observation, DateTimeOffset nowUtc) =>
        (observation.Window?.StartsAtUtc is null || observation.Window.StartsAtUtc <= nowUtc + ClockSkew) &&
        (observation.Window?.ResetsAtUtc is null || observation.Window.ResetsAtUtc > nowUtc);

    private static bool IsCurrent(UsageObservation observation, DateTimeOffset nowUtc) =>
        nowUtc - observation.ObservedAtUtc.ToUniversalTime() <= CurrentFor;

    private static long ResetMinute(UsageObservation observation) =>
        observation.Window?.ResetsAtUtc is { } reset ? (reset.ToUnixTimeSeconds() + 30) / 60 : 0;

    private static bool IsOAuth(UsageObservation observation) =>
        observation.Source.Contains(":oauth:rate-limit:", StringComparison.OrdinalIgnoreCase);

    private static bool IsHiddenCodexQuota(UsageObservation observation)
    {
        if (!observation.ProviderId.Equals("codex", StringComparison.OrdinalIgnoreCase)) return false;
        var suffix = QuotaSourceMetadata.Suffix(observation.Source);
        return suffix?.Equals("base_model_inference", StringComparison.OrdinalIgnoreCase) == true ||
               suffix?.StartsWith("base_model_inference:", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static string QuotaIdentity(UsageObservation observation) =>
        QuotaSourceMetadata.Suffix(observation.Source) is { } window
            ? $"{observation.ProviderId}:{window}"
            : $"{observation.ProviderId}:{observation.Source}";

    private static QuotaPeriod ClassifyPeriod(TimeSpan? duration)
    {
        if (duration is null) return QuotaPeriod.Unknown;
        if (Near(duration.Value, TimeSpan.FromHours(5), TimeSpan.FromMinutes(30))) return QuotaPeriod.FiveHours;
        if (Near(duration.Value, TimeSpan.FromDays(1), TimeSpan.FromHours(2))) return QuotaPeriod.Daily;
        if (Near(duration.Value, TimeSpan.FromDays(7), TimeSpan.FromHours(12))) return QuotaPeriod.Weekly;
        if (duration.Value >= TimeSpan.FromDays(27) && duration.Value <= TimeSpan.FromDays(32)) return QuotaPeriod.Monthly;
        return QuotaPeriod.Custom;
    }

    private static bool Near(TimeSpan value, TimeSpan target, TimeSpan tolerance) =>
        Math.Abs((value - target).Ticks) <= tolerance.Ticks;
}
