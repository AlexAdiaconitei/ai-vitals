using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AIVitals.Domain;

namespace AIVitals.Adapters.Codex;

internal static class CodexObservationMapper
{
    public static IReadOnlyList<UsageObservation> MapRateLimits(JsonElement result, DateTimeOffset observedAtUtc)
    {
        var observations = new List<UsageObservation>();
        if (result.TryGetProperty("rateLimitsByLimitId", out var byLimitId) && byLimitId.ValueKind == JsonValueKind.Object)
        {
            foreach (var bucket in byLimitId.EnumerateObject())
                MapSnapshot(bucket.Value, bucket.Name, observedAtUtc, observations);
            return observations;
        }

        if (result.TryGetProperty("rateLimits", out var rateLimits) && rateLimits.ValueKind == JsonValueKind.Object)
            MapSnapshot(rateLimits, "codex", observedAtUtc, observations);
        return observations;
    }

    public static IReadOnlyList<UsageObservation> MapRateLimitsNotification(
        JsonElement parameters,
        DateTimeOffset observedAtUtc)
    {
        var observations = new List<UsageObservation>();
        if (parameters.TryGetProperty("rateLimits", out var snapshot) && snapshot.ValueKind == JsonValueKind.Object)
            MapSnapshot(snapshot, "codex", observedAtUtc, observations);
        return observations;
    }

    public static IReadOnlyList<UsageObservation> MapBackendUsage(JsonElement result, DateTimeOffset observedAtUtc)
    {
        var observations = new List<UsageObservation>();
        if (result.ValueKind != JsonValueKind.Object) return observations;

        if (result.TryGetProperty("rate_limit", out var rateLimit) && rateLimit.ValueKind == JsonValueKind.Object)
        {
            MapBackendWindow(rateLimit, "secondary_window", "codex", "secondary", observedAtUtc, observations);
            MapBackendWindow(rateLimit, "primary_window", "codex", "primary", observedAtUtc, observations);
        }

        if (result.TryGetProperty("additional_rate_limits", out var additional) && additional.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in additional.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) continue;
                var limitId = entry.TryGetProperty("metered_feature", out var featureProp) && featureProp.ValueKind == JsonValueKind.String
                    ? featureProp.GetString()
                    : entry.TryGetProperty("limit_name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String
                        ? nameProp.GetString()
                        : null;
                if (string.IsNullOrWhiteSpace(limitId) ||
                    limitId.Equals("base_model_inference", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!entry.TryGetProperty("rate_limit", out var nested) || nested.ValueKind != JsonValueKind.Object)
                    continue;

                MapBackendWindow(nested, "secondary_window", limitId, "secondary", observedAtUtc, observations);
                MapBackendWindow(nested, "primary_window", limitId, "primary", observedAtUtc, observations);
            }
        }

        if (observations.Count == 0 &&
            result.TryGetProperty("spend_control", out var spendControl) &&
            spendControl.ValueKind == JsonValueKind.Object &&
            spendControl.TryGetProperty("individual_limit", out var individualLimit) &&
            individualLimit.ValueKind == JsonValueKind.Object)
        {
            MapIndividualSpendLimit(individualLimit, observedAtUtc, observations);
        }

        return observations;
    }

    public static IReadOnlyList<UsageObservation> MapTokenUsage(JsonElement result, DateTimeOffset observedAtUtc)
    {
        var observations = new List<UsageObservation>();
        if (result.TryGetProperty("summary", out var summary) &&
            summary.ValueKind == JsonValueKind.Object &&
            TryGetInt64(summary, "lifetimeTokens", out var lifetimeTokens))
        {
            observations.Add(CreateTokenObservation(
                lifetimeTokens,
                observedAtUtc,
                "codex:app-server:usage:lifetime"));
        }

        if (result.TryGetProperty("dailyUsageBuckets", out var buckets) && buckets.ValueKind == JsonValueKind.Array)
        {
            var latest = buckets.EnumerateArray()
                .Where(bucket => bucket.ValueKind == JsonValueKind.Object)
                .LastOrDefault();
            if (latest.ValueKind == JsonValueKind.Object &&
                latest.TryGetProperty("startDate", out var dateElement) &&
                dateElement.GetString() is { Length: > 0 } date &&
                TryGetInt64(latest, "tokens", out var dailyTokens))
            {
                observations.Add(CreateTokenObservation(
                    dailyTokens,
                    observedAtUtc,
                    $"codex:app-server:usage:daily:{Sanitize(date)}"));
            }
        }

        return observations;
    }

    public static bool HasAccount(JsonElement accountResult)
    {
        return accountResult.TryGetProperty("account", out var account) && account.ValueKind == JsonValueKind.Object;
    }

    private static void MapSnapshot(
        JsonElement snapshot,
        string fallbackLimitId,
        DateTimeOffset observedAtUtc,
        ICollection<UsageObservation> observations)
    {
        var limitId = snapshot.TryGetProperty("limitId", out var limitIdElement)
            ? limitIdElement.GetString() ?? fallbackLimitId
            : fallbackLimitId;
        if (limitId.Equals("base_model_inference", StringComparison.OrdinalIgnoreCase)) return;

        var initialCount = observations.Count;
        MapWindow(snapshot, "secondary", limitId, observedAtUtc, observations);
        MapWindow(snapshot, "primary", limitId, observedAtUtc, observations);

        if (observations.Count == initialCount &&
            snapshot.TryGetProperty("individualLimit", out var individualLimit) &&
            individualLimit.ValueKind == JsonValueKind.Object)
        {
            MapIndividualSpendLimit(individualLimit, observedAtUtc, observations);
        }
    }

    private static void MapWindow(
        JsonElement snapshot,
        string propertyName,
        string limitId,
        DateTimeOffset observedAtUtc,
        ICollection<UsageObservation> observations)
    {
        if (!snapshot.TryGetProperty(propertyName, out var windowElement) || windowElement.ValueKind != JsonValueKind.Object)
            return;
        if (!TryGetDecimal(windowElement, "usedPercent", out var usedPercent) || usedPercent is < 0 or > 100)
            return;

        QuotaWindow? window = null;
        if (TryGetInt64(windowElement, "resetsAt", out var resetsAt) &&
            TryGetInt64(windowElement, "windowDurationMins", out var durationMinutes) &&
            durationMinutes > 0)
        {
            try
            {
                var reset = DateTimeOffset.FromUnixTimeSeconds(resetsAt);
                window = new QuotaWindow(reset.AddMinutes(-durationMinutes), reset);
            }
            catch (ArgumentOutOfRangeException)
            {
                window = null;
            }
        }

        AddQuotaObservation(
            $"codex:app-server:rate-limit:{Sanitize(limitId)}:{propertyName}",
            usedPercent,
            observedAtUtc,
            window,
            observations);
    }

    private static void MapBackendWindow(
        JsonElement rateLimit,
        string propertyName,
        string limitId,
        string slotName,
        DateTimeOffset observedAtUtc,
        ICollection<UsageObservation> observations)
    {
        if (!rateLimit.TryGetProperty(propertyName, out var windowElement) || windowElement.ValueKind != JsonValueKind.Object)
            return;
        if (!TryGetDecimal(windowElement, "used_percent", out var usedPercent) || usedPercent is < 0 or > 100)
            return;

        QuotaWindow? window = null;
        if (TryGetInt64(windowElement, "reset_at", out var resetAt) &&
            TryGetInt64(windowElement, "limit_window_seconds", out var windowSeconds) &&
            windowSeconds > 0)
        {
            try
            {
                var reset = DateTimeOffset.FromUnixTimeSeconds(resetAt);
                window = new QuotaWindow(reset.AddSeconds(-windowSeconds), reset);
            }
            catch (ArgumentOutOfRangeException)
            {
                window = null;
            }
        }

        AddQuotaObservation(
            $"codex:backend:rate-limit:{Sanitize(limitId)}:{slotName}",
            usedPercent,
            observedAtUtc,
            window,
            observations);
    }

    private static void MapIndividualSpendLimit(
        JsonElement individualLimit,
        DateTimeOffset observedAtUtc,
        ICollection<UsageObservation> observations)
    {
        decimal? usedPercent = null;
        if (TryGetDecimal(individualLimit, "remainingPercent", out var remainingCamel) ||
            TryGetDecimal(individualLimit, "remaining_percent", out remainingCamel))
        {
            usedPercent = Math.Clamp(100m - remainingCamel, 0m, 100m);
        }
        else if (TryGetDecimal(individualLimit, "usedPercent", out var usedCamel) ||
                 TryGetDecimal(individualLimit, "used_percent", out usedCamel))
        {
            usedPercent = Math.Clamp(usedCamel, 0m, 100m);
        }

        if (usedPercent is null) return;

        QuotaWindow? window = null;
        if ((TryGetInt64(individualLimit, "resetsAt", out var resetAt) ||
             TryGetInt64(individualLimit, "reset_at", out resetAt)) &&
            resetAt > 0)
        {
            try
            {
                var reset = DateTimeOffset.FromUnixTimeSeconds(resetAt);
                window = new QuotaWindow(reset.AddDays(-30), reset);
            }
            catch (ArgumentOutOfRangeException)
            {
                window = null;
            }
        }

        AddQuotaObservation(
            "codex:app-server:rate-limit:monthly",
            usedPercent.Value,
            observedAtUtc,
            window,
            observations);
    }

    private static void AddQuotaObservation(
        string source,
        decimal usedPercent,
        DateTimeOffset observedAtUtc,
        QuotaWindow? window,
        ICollection<UsageObservation> observations)
    {
        var resetKey = window?.ResetsAtUtc is { } resetForIdentity
            ? ((resetForIdentity.ToUnixTimeSeconds() + 30) / 60).ToString(CultureInfo.InvariantCulture)
            : "no-reset";
        observations.Add(new UsageObservation(
            CreateObservationId(
                source,
                usedPercent.ToString(CultureInfo.InvariantCulture),
                resetKey),
            "codex",
            "codex:default",
            UsageCapability.QuotaWindow,
            usedPercent,
            "percent",
            observedAtUtc,
            source,
            DataQuality.Exact,
            window));
    }

    private static UsageObservation CreateTokenObservation(long tokens, DateTimeOffset observedAtUtc, string source) =>
        new(
            CreateObservationId(source, tokens.ToString(CultureInfo.InvariantCulture)),
            "codex",
            "codex:default",
            UsageCapability.TokenActivity,
            tokens,
            "tokens",
            observedAtUtc,
            source,
            DataQuality.Exact);

    private static Guid CreateObservationId(params string[] parts)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', parts)));
        return new Guid(hash.AsSpan(0, 16));
    }

    private static bool TryGetDecimal(JsonElement element, string name, out decimal value)
    {
        value = default;
        return element.TryGetProperty(name, out var property) &&
               property.ValueKind == JsonValueKind.Number &&
               property.TryGetDecimal(out value);
    }

    private static bool TryGetInt64(JsonElement element, string name, out long value)
    {
        value = default;
        return element.TryGetProperty(name, out var property) &&
               property.ValueKind == JsonValueKind.Number &&
               property.TryGetInt64(out value);
    }

    private static string Sanitize(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
            builder.Append(char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.' ? character : '_');
        return builder.ToString();
    }
}
