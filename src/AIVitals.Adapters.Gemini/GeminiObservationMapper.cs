using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AIVitals.Domain;

namespace AIVitals.Adapters.Gemini;

internal static class GeminiObservationMapper
{
    private static readonly TimeSpan DefaultWindowDuration = TimeSpan.FromDays(1);
    private static readonly IReadOnlyDictionary<string, string> KnownModelNames =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["gemini-3.1-pro"] = "3.1 Pro",
            ["gemini-3.1-flash"] = "3.1 Flash",
            ["gemini-3.1-flash-lite"] = "3.1 Flash Lite",
            ["gemini-3.0-pro"] = "3.0 Pro",
            ["gemini-3.0-flash"] = "3.0 Flash",
            ["gemini-2.5-pro"] = "Pro",
            ["gemini-2.5-flash"] = "Flash",
            ["gemini-2.5-flash-lite"] = "Flash Lite",
            ["gemini-2.0-pro"] = "2.0 Pro",
            ["gemini-2.0-flash"] = "2.0 Flash",
            ["gemini-2.0-flash-lite"] = "2.0 Flash Lite",
            ["gemini-1.5-pro"] = "1.5 Pro",
            ["gemini-1.5-flash"] = "1.5 Flash",
            ["gemini-exp"] = "Exp",
            ["gemini-experimental"] = "Exp"
        };

    public static IReadOnlyList<UsageObservation> MapQuotaResponse(JsonElement root, DateTimeOffset observedAtUtc)
    {
        JsonElement bucketsArray;
        if (root.ValueKind == JsonValueKind.Array)
        {
            bucketsArray = root;
        }
        else if (root.ValueKind == JsonValueKind.Object &&
                 root.TryGetProperty("buckets", out var nested) &&
                 nested.ValueKind == JsonValueKind.Array)
        {
            bucketsArray = nested;
        }
        else
        {
            return [];
        }

        var parsed = new List<ParsedBucket>();
        foreach (var entry in bucketsArray.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object) continue;
            if (!entry.TryGetProperty("remainingFraction", out var fractionElement) ||
                fractionElement.ValueKind != JsonValueKind.Number ||
                !fractionElement.TryGetDouble(out var remainingFraction) ||
                !double.IsFinite(remainingFraction))
                continue;

            var modelId = entry.TryGetProperty("modelId", out var modelElement) && modelElement.ValueKind == JsonValueKind.String
                ? modelElement.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(modelId)) continue;

            DateTimeOffset? resetsAtUtc = null;
            if (entry.TryGetProperty("resetTime", out var resetElement) &&
                resetElement.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(resetElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedReset))
            {
                var utc = parsedReset.ToUniversalTime();
                if (utc.ToUnixTimeMilliseconds() > 0) resetsAtUtc = utc;
            }

            var usedPercent = (decimal)Math.Clamp(Math.Round((1d - remainingFraction) * 100d, 1), 0d, 100d);
            var displayName = FormatModelDisplayName(modelId);
            parsed.Add(new ParsedBucket(
                modelId,
                displayName,
                KnownModelNames.ContainsKey(modelId),
                usedPercent,
                resetsAtUtc));
        }

        var deduplicated = DeduplicateBuckets(parsed);
        var observations = new List<UsageObservation>(deduplicated.Count);
        foreach (var bucket in deduplicated)
        {
            QuotaWindow? window = null;
            if (bucket.ResetsAtUtc is { } reset)
                window = new QuotaWindow(reset - DefaultWindowDuration, reset);

            var slug = Sanitize(bucket.DisplayName.ToLowerInvariant().Replace(' ', '-'));
            var source = $"gemini:oauth:rate-limit:model:{slug}";
            var resetKey = window?.ResetsAtUtc is { } resetForIdentity
                ? ((resetForIdentity.ToUnixTimeSeconds() + 30) / 60).ToString(CultureInfo.InvariantCulture)
                : "no-reset";
            var id = CreateObservationId(
                source,
                bucket.UsedPercent.ToString(CultureInfo.InvariantCulture),
                resetKey);

            observations.Add(new UsageObservation(
                id,
                "gemini",
                "gemini:default",
                UsageCapability.QuotaWindow,
                bucket.UsedPercent,
                "percent",
                observedAtUtc,
                source,
                DataQuality.Exact,
                window,
                model: bucket.ModelId));
        }

        return observations;
    }

    internal static string FormatModelDisplayName(string modelId)
    {
        if (KnownModelNames.TryGetValue(modelId, out var mapped))
            return mapped;

        var stripped = modelId.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase)
            ? modelId["gemini-".Length..]
            : modelId;
        var parts = stripped
            .Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]);
        return string.Join(' ', parts);
    }

    private static List<ParsedBucket> DeduplicateBuckets(IReadOnlyList<ParsedBucket> buckets)
    {
        var result = new List<ParsedBucket>();
        var indexByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var bucket in buckets)
        {
            var resetKey = bucket.ResetsAtUtc?.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) ?? "none";
            var key = $"{bucket.UsedPercent.ToString(CultureInfo.InvariantCulture)}-{resetKey}";
            if (!indexByKey.TryGetValue(key, out var existingIndex))
            {
                indexByKey[key] = result.Count;
                result.Add(bucket);
                continue;
            }

            var existing = result[existingIndex];
            if ((bucket.IsKnownModel && !existing.IsKnownModel) ||
                (bucket.IsKnownModel == existing.IsKnownModel && bucket.DisplayName.Length < existing.DisplayName.Length))
            {
                result[existingIndex] = bucket;
            }
        }

        return result;
    }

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

    private sealed record ParsedBucket(
        string ModelId,
        string DisplayName,
        bool IsKnownModel,
        decimal UsedPercent,
        DateTimeOffset? ResetsAtUtc);
}
