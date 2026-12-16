using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AIVitals.Domain;

namespace AIVitals.Adapters.Antigravity;

internal sealed record AntigravityUsageParseResult(
    bool HasEnvelope,
    bool HasEmptyGroups,
    IReadOnlyList<UsageObservation> Observations);

internal static class AntigravityObservationMapper
{
    public static AntigravityUsageParseResult ParseStdout(string stdout, DateTimeOffset observedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(stdout))
            return new AntigravityUsageParseResult(false, false, []);

        foreach (var line in stdout.Split('\n'))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith('{')) continue;

            try
            {
                using var document = JsonDocument.Parse(trimmed);
                if (TryMapEnvelope(document.RootElement, observedAtUtc, out var result))
                    return result;
            }
            catch (JsonException)
            {
            }
        }

        return new AntigravityUsageParseResult(false, false, []);
    }

    public static bool StdoutShowsModelTurn(string stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout)) return false;

        foreach (var line in stdout.Split('\n'))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith('{')) continue;

            try
            {
                using var document = JsonDocument.Parse(trimmed);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object) continue;

                if (root.TryGetProperty("num_turns", out var turns) &&
                    turns.ValueKind == JsonValueKind.Number &&
                    turns.TryGetInt32(out var turnCount) &&
                    turnCount > 0)
                    return true;

                if (root.TryGetProperty("denied_actions", out var denied) &&
                    denied.ValueKind == JsonValueKind.Array &&
                    denied.GetArrayLength() > 0)
                    return true;

                if (root.TryGetProperty("conversation_id", out var conversationId) &&
                    conversationId.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(conversationId.GetString()))
                    return true;
            }
            catch (JsonException)
            {
            }
        }

        return false;
    }

    public static string ClassifyFailure(string stdout, string stderr)
    {
        var combined = $"{stdout}\n{stderr}";
        if (combined.Contains("Authentication required. Please visit the URL", StringComparison.OrdinalIgnoreCase))
            return AntigravityHealthDetail.CredentialsMissing;

        foreach (var line in combined.Split('\n'))
        {
            var trimmed = line.Trim();
            var markerIndex = trimmed.IndexOf("AGY_ERROR:", StringComparison.Ordinal);
            if (markerIndex < 0) continue;

            var payload = trimmed[(markerIndex + "AGY_ERROR:".Length)..].Trim();
            if (!payload.StartsWith('{')) continue;

            try
            {
                using var document = JsonDocument.Parse(payload);
                var root = document.RootElement;
                var status = ReadString(root, "status");
                var code = root.TryGetProperty("error_code", out var codeElement) &&
                           codeElement.ValueKind == JsonValueKind.Number &&
                           codeElement.TryGetInt32(out var parsedCode)
                    ? parsedCode
                    : 0;

                if (string.Equals(status, "UNAUTHENTICATED", StringComparison.OrdinalIgnoreCase) || code == 401)
                    return AntigravityHealthDetail.CredentialsExpired;
                if (string.Equals(status, "PERMISSION_DENIED", StringComparison.OrdinalIgnoreCase) || code == 403)
                    return AntigravityHealthDetail.NoSubscription;
                if (string.Equals(status, "RESOURCE_EXHAUSTED", StringComparison.OrdinalIgnoreCase) || code == 429)
                    return AntigravityHealthDetail.RateLimited;
                if (code is >= 500 and < 600)
                    return AntigravityHealthDetail.CommandFailed;
            }
            catch (JsonException)
            {
            }
        }

        if (combined.Contains("no quota summary is available for this account", StringComparison.OrdinalIgnoreCase))
            return AntigravityHealthDetail.NoQuotaSummary;

        if (combined.Contains("please sign in to view account usage", StringComparison.OrdinalIgnoreCase))
            return AntigravityHealthDetail.NoQuotaSummary;

        if (ContainsSignedOutPhrase(combined))
            return AntigravityHealthDetail.CredentialsMissing;

        return AntigravityHealthDetail.CommandFailed;
    }

    private static bool TryMapEnvelope(
        JsonElement root,
        DateTimeOffset observedAtUtc,
        out AntigravityUsageParseResult result)
    {
        result = new AntigravityUsageParseResult(false, false, []);
        if (root.ValueKind != JsonValueKind.Object) return false;
        if (!string.Equals(ReadString(root, "status"), "SUCCESS", StringComparison.Ordinal)) return false;

        if (!root.TryGetProperty("command", out var command) || command.ValueKind != JsonValueKind.Object)
            return false;
        if (!string.Equals(ReadString(command, "name"), "usage", StringComparison.Ordinal))
            return false;

        if (!command.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            return false;
        if (!data.TryGetProperty("groups", out var groups) || groups.ValueKind != JsonValueKind.Array)
            return false;

        var groupCount = groups.GetArrayLength();
        if (groupCount == 0)
        {
            result = new AntigravityUsageParseResult(true, true, []);
            return true;
        }

        var observations = new List<UsageObservation>();
        foreach (var group in groups.EnumerateArray())
        {
            if (group.ValueKind != JsonValueKind.Object) continue;
            var groupName = ReadString(group, "name");
            if (string.IsNullOrWhiteSpace(groupName)) continue;
            if (!group.TryGetProperty("buckets", out var buckets) || buckets.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var bucket in buckets.EnumerateArray())
            {
                if (bucket.ValueKind != JsonValueKind.Object) continue;
                if (bucket.TryGetProperty("disabled", out var disabled) && disabled.ValueKind == JsonValueKind.True)
                    continue;

                var id = ReadString(bucket, "id");
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (!bucket.TryGetProperty("remaining_fraction", out var fractionElement) ||
                    fractionElement.ValueKind != JsonValueKind.Number ||
                    !fractionElement.TryGetDouble(out var remainingFraction) ||
                    !double.IsFinite(remainingFraction))
                    continue;

                var usedPercent = (decimal)Math.Clamp(Math.Round((1d - remainingFraction) * 100d, 1), 0d, 100d);
                var windowKind = ReadString(bucket, "window");
                var duration = ResolveWindowDuration(windowKind);
                QuotaWindow? window = null;
                if (duration is not null && TryParseResetTime(bucket, out var resetAtUtc))
                    window = new QuotaWindow(resetAtUtc - duration.Value, resetAtUtc);

                var source = ResolveSourceName(id, groupName, windowKind);
                var resetKey = window?.ResetsAtUtc is { } resetForIdentity
                    ? ((resetForIdentity.ToUnixTimeSeconds() + 30) / 60).ToString(CultureInfo.InvariantCulture)
                    : "no-reset";
                var observationId = CreateObservationId(
                    source,
                    usedPercent.ToString(CultureInfo.InvariantCulture),
                    resetKey);

                observations.Add(new UsageObservation(
                    observationId,
                    "antigravity",
                    "antigravity:default",
                    UsageCapability.QuotaWindow,
                    usedPercent,
                    "percent",
                    observedAtUtc,
                    source,
                    DataQuality.Exact,
                    window));
            }
        }

        if (observations.Count == 0)
            return false;

        result = new AntigravityUsageParseResult(true, false, observations);
        return true;
    }

    private static TimeSpan? ResolveWindowDuration(string? windowKind) => windowKind switch
    {
        "5h" => TimeSpan.FromHours(5),
        "weekly" => TimeSpan.FromDays(7),
        _ => null
    };

    private static string ResolveSourceName(string id, string groupName, string? windowKind)
    {
        var isGeminiGroup = id.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase) ||
                            id.Equals("gemini", StringComparison.OrdinalIgnoreCase) ||
                            groupName.StartsWith("Gemini", StringComparison.OrdinalIgnoreCase);
        var isThirdPartyGroup = id.StartsWith("3p-", StringComparison.OrdinalIgnoreCase) ||
                                groupName.Contains("Claude", StringComparison.OrdinalIgnoreCase) ||
                                groupName.Contains("GPT", StringComparison.OrdinalIgnoreCase);

        if (isGeminiGroup)
        {
            if (string.Equals(windowKind, "5h", StringComparison.OrdinalIgnoreCase))
                return "antigravity:cli:rate-limit:five-hour";
            if (string.Equals(windowKind, "weekly", StringComparison.OrdinalIgnoreCase))
                return "antigravity:cli:rate-limit:seven-day";
        }

        if (isThirdPartyGroup)
        {
            if (string.Equals(windowKind, "5h", StringComparison.OrdinalIgnoreCase))
                return "antigravity:cli:rate-limit:five-hour-3p";
            if (string.Equals(windowKind, "weekly", StringComparison.OrdinalIgnoreCase))
                return "antigravity:cli:rate-limit:seven-day-3p";
        }

        return $"antigravity:cli:rate-limit:{Sanitize(id)}";
    }

    private static bool TryParseResetTime(JsonElement bucket, out DateTimeOffset resetAtUtc)
    {
        resetAtUtc = default;
        var text = ReadString(bucket, "reset_time");
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            return false;

        var utc = parsed.ToUniversalTime();
        if (utc.ToUnixTimeMilliseconds() <= 0) return false;
        resetAtUtc = utc;
        return true;
    }

    private static bool ContainsSignedOutPhrase(string text)
    {
        string[] phrases =
        [
            "not logged into antigravity",
            "not logged in",
            "not signed in",
            "not authenticated",
            "not-authenticated",
            "unauthenticated",
            "run agy login",
            "please sign in",
            "please log in",
            "sign in to antigravity",
            "no credentials",
            "authentication required"
        ];

        foreach (var phrase in phrases)
        {
            if (text.Contains(phrase, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static Guid CreateObservationId(params string[] parts)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', parts)));
        return new Guid(hash.AsSpan(0, 16));
    }

    private static string Sanitize(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
            builder.Append(char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.' ? character : '_');
        return builder.ToString();
    }
}
