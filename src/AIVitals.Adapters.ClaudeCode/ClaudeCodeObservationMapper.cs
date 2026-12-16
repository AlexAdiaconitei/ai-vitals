using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AIVitals.Domain;

namespace AIVitals.Adapters.ClaudeCode;

public static class ClaudeCodeObservationMapper
{
    public static IReadOnlyList<UsageObservation> Map(
        JsonElement payload,
        DateTimeOffset observedAtUtc,
        ReadOnlySpan<byte> sessionPseudonymKey)
    {
        var observations = new List<UsageObservation>();
        var model = ReadString(payload, "model", "id");
        var anonymousSessionId = HashSessionId(ReadString(payload, "session_id"), sessionPseudonymKey);

        MapCost(payload, observedAtUtc, model, anonymousSessionId, observations);
        MapContext(payload, observedAtUtc, model, anonymousSessionId, observations);
        MapRateLimit(payload, "seven_day", TimeSpan.FromDays(7), observedAtUtc, model, anonymousSessionId, observations);
        MapRateLimit(payload, "five_hour", TimeSpan.FromHours(5), observedAtUtc, model, anonymousSessionId, observations);
        MapOAuthRateLimits(payload, observedAtUtc, observations);
        return observations;
    }

    private static void MapOAuthRateLimits(
        JsonElement payload,
        DateTimeOffset observedAtUtc,
        ICollection<UsageObservation> observations)
    {
        if (payload.ValueKind != JsonValueKind.Object) return;

        var mappedAnyStandardWindow = false;
        foreach (var property in payload.EnumerateObject())
        {
            var duration = property.Name switch
            {
                "five_hour" => TimeSpan.FromHours(5),
                _ when property.Name.StartsWith("seven_day", StringComparison.Ordinal) => TimeSpan.FromDays(7),
                _ => (TimeSpan?)null
            };
            if (duration is null ||
                property.Value.ValueKind != JsonValueKind.Object ||
                !TryGetDecimal(property.Value, "utilization", out var utilization) ||
                utilization is < 0 or > 100)
                continue;

            QuotaWindow? window = null;
            if (TryGetTimestamp(property.Value, "resets_at", out var reset))
                window = new QuotaWindow(reset - duration.Value, reset);

            observations.Add(CreateObservation(
                $"claude-code:oauth:rate-limit:{property.Name.Replace('_', '-')}",
                UsageCapability.QuotaWindow,
                utilization,
                "percent",
                DataQuality.Exact,
                observedAtUtc,
                model: null,
                anonymousSessionId: null,
                window));
            mappedAnyStandardWindow = true;
        }

        if (!mappedAnyStandardWindow)
            MapEnterpriseSpendQuota(payload, observedAtUtc, observations);
    }

    private static void MapEnterpriseSpendQuota(
        JsonElement payload,
        DateTimeOffset observedAtUtc,
        ICollection<UsageObservation> observations)
    {
        if (TryGetObject(payload, "spend", out var spend) &&
            TryGetBool(spend, "enabled", out var spendEnabled) &&
            spendEnabled &&
            TryGetDecimal(spend, "percent", out var spendPercent) &&
            spendPercent >= 0)
        {
            QuotaWindow? window = null;
            if (TryGetTimestamp(spend, "resets_at", out var reset))
                window = new QuotaWindow(reset - TimeSpan.FromDays(30), reset);

            observations.Add(CreateObservation(
                "claude-code:oauth:rate-limit:monthly",
                UsageCapability.QuotaWindow,
                Math.Clamp(spendPercent, 0m, 100m),
                "percent",
                DataQuality.Exact,
                observedAtUtc,
                model: null,
                anonymousSessionId: null,
                window));
            return;
        }

        if (TryGetObject(payload, "extra_usage", out var extra) &&
            TryGetBool(extra, "is_enabled", out var extraEnabled) &&
            extraEnabled &&
            TryGetDecimal(extra, "utilization", out var extraPercent) &&
            extraPercent >= 0)
        {
            observations.Add(CreateObservation(
                "claude-code:oauth:rate-limit:monthly",
                UsageCapability.QuotaWindow,
                Math.Clamp(extraPercent, 0m, 100m),
                "percent",
                DataQuality.Exact,
                observedAtUtc,
                model: null,
                anonymousSessionId: null));
        }
    }

    private static void MapCost(
        JsonElement payload,
        DateTimeOffset observedAtUtc,
        string? model,
        string? anonymousSessionId,
        ICollection<UsageObservation> observations)
    {
        if (!TryGetObject(payload, "cost", out var cost)) return;

        if (TryGetDecimal(cost, "total_cost_usd", out var totalCost) && totalCost >= 0)
        {
            observations.Add(CreateObservation(
                "claude-code:statusline:cost:session",
                UsageCapability.Cost,
                totalCost,
                "usd",
                DataQuality.Estimated,
                observedAtUtc,
                model,
                anonymousSessionId));
        }

        if (TryGetDecimal(cost, "total_duration_ms", out var duration) && duration >= 0)
        {
            observations.Add(CreateObservation(
                "claude-code:statusline:session:duration",
                UsageCapability.SessionActivity,
                duration,
                "milliseconds",
                DataQuality.Exact,
                observedAtUtc,
                model,
                anonymousSessionId));
        }
    }

    private static void MapContext(
        JsonElement payload,
        DateTimeOffset observedAtUtc,
        string? model,
        string? anonymousSessionId,
        ICollection<UsageObservation> observations)
    {
        if (!TryGetObject(payload, "context_window", out var context) ||
            !context.TryGetProperty("current_usage", out var currentUsage) ||
            currentUsage.ValueKind != JsonValueKind.Object)
            return;

        if (TryGetDecimal(context, "total_input_tokens", out var inputTokens) && inputTokens >= 0)
        {
            observations.Add(CreateObservation(
                "claude-code:statusline:context:input",
                UsageCapability.TokenActivity,
                inputTokens,
                "tokens",
                DataQuality.Exact,
                observedAtUtc,
                model,
                anonymousSessionId));
        }

        if (TryGetDecimal(context, "total_output_tokens", out var outputTokens) && outputTokens >= 0)
        {
            observations.Add(CreateObservation(
                "claude-code:statusline:context:output",
                UsageCapability.TokenActivity,
                outputTokens,
                "tokens",
                DataQuality.Exact,
                observedAtUtc,
                model,
                anonymousSessionId));
        }

        if (TryGetDecimal(context, "used_percentage", out var usedPercentage) && usedPercentage is >= 0 and <= 100)
        {
            observations.Add(CreateObservation(
                "claude-code:statusline:context:used",
                UsageCapability.TokenActivity,
                usedPercentage,
                "percent",
                DataQuality.Exact,
                observedAtUtc,
                model,
                anonymousSessionId));
        }
    }

    private static void MapRateLimit(
        JsonElement payload,
        string propertyName,
        TimeSpan duration,
        DateTimeOffset observedAtUtc,
        string? model,
        string? anonymousSessionId,
        ICollection<UsageObservation> observations)
    {
        if (!TryGetObject(payload, "rate_limits", out var rateLimits) ||
            !TryGetObject(rateLimits, propertyName, out var windowElement) ||
            !TryGetDecimal(windowElement, "used_percentage", out var usedPercentage) ||
            usedPercentage is < 0 or > 100)
            return;

        QuotaWindow? window = null;
        if (TryGetTimestamp(windowElement, "resets_at", out var reset))
            window = new QuotaWindow(reset - duration, reset);

        var label = propertyName.Replace('_', '-');
        observations.Add(CreateObservation(
            $"claude-code:statusline:rate-limit:{label}",
            UsageCapability.QuotaWindow,
            usedPercentage,
            "percent",
            DataQuality.Exact,
            observedAtUtc,
            model,
            anonymousSessionId,
            window));
    }

    private static UsageObservation CreateObservation(
        string source,
        UsageCapability capability,
        decimal value,
        string unit,
        DataQuality quality,
        DateTimeOffset observedAtUtc,
        string? model,
        string? anonymousSessionId,
        QuotaWindow? window = null)
    {
        // Anthropic publishes the same reset instant as either :59 or :00 of the same minute, so
        // truncating would give one reading two identities and store it twice.
        var resetMinute = window?.ResetsAtUtc is { } reset ? (reset.ToUnixTimeSeconds() + 30) / 60 : 0;
        var identity = string.Join('|', source, value, resetMinute, anonymousSessionId);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));

        return new UsageObservation(
            new Guid(hash.AsSpan(0, 16)),
            "claude-code",
            "claude-code:default",
            capability,
            value,
            unit,
            observedAtUtc,
            source,
            quality,
            window,
            model,
            anonymousSessionId);
    }

    private static string? HashSessionId(string? sessionId, ReadOnlySpan<byte> key)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return null;
        if (key.Length < 32) throw new ArgumentException("The session pseudonym key must contain at least 32 bytes.", nameof(key));
        var hash = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(sessionId));
        return "session-" + Convert.ToHexString(hash.AsSpan(0, 12)).ToLowerInvariant();
    }

    private static string? ReadString(JsonElement parent, string propertyName) =>
        parent.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? ReadString(JsonElement parent, string objectName, string propertyName) =>
        TryGetObject(parent, objectName, out var child) ? ReadString(child, propertyName) : null;

    private static bool TryGetObject(JsonElement parent, string propertyName, out JsonElement value)
    {
        value = default;
        return parent.ValueKind == JsonValueKind.Object &&
               parent.TryGetProperty(propertyName, out value) &&
               value.ValueKind == JsonValueKind.Object;
    }

    private static bool TryGetDecimal(JsonElement parent, string propertyName, out decimal value)
    {
        value = default;
        return parent.TryGetProperty(propertyName, out var property) &&
               property.ValueKind == JsonValueKind.Number &&
               property.TryGetDecimal(out value);
    }

    private static bool TryGetBool(JsonElement parent, string propertyName, out bool value)
    {
        value = default;
        if (!parent.TryGetProperty(propertyName, out var property)) return false;
        if (property.ValueKind == JsonValueKind.True) { value = true; return true; }
        if (property.ValueKind == JsonValueKind.False) { value = false; return true; }
        return false;
    }

    private static bool TryGetTimestamp(JsonElement parent, string propertyName, out DateTimeOffset value)
    {
        value = default;
        if (!parent.TryGetProperty(propertyName, out var property)) return false;

        if (property.ValueKind == JsonValueKind.String)
        {
            var text = property.GetString();
            if (string.IsNullOrWhiteSpace(text)) return false;
            if (long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var numericText))
                return TryFromUnixTimestamp(numericText, out value);
            return property.TryGetDateTimeOffset(out value);
        }

        if (property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out var numeric))
            return TryFromUnixTimestamp(numeric, out value);

        return false;
    }

    private static bool TryFromUnixTimestamp(long value, out DateTimeOffset timestamp)
    {
        timestamp = default;
        if (value <= 0) return false;
        try
        {
            timestamp = value > 10_000_000_000L
                ? DateTimeOffset.FromUnixTimeMilliseconds(value)
                : DateTimeOffset.FromUnixTimeSeconds(value);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
