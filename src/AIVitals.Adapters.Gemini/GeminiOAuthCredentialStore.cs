using System.Text;
using System.Text.Json;

namespace AIVitals.Adapters.Gemini;

internal sealed record GeminiStoredCredentials(
    string SourcePath,
    string AccessToken,
    string? RefreshToken,
    DateTimeOffset? ExpiresAtUtc,
    string? FallbackProjectId);

internal sealed class GeminiOAuthCredentialStore
{
    private readonly string _geminiCredentialsPath;
    private readonly IReadOnlyList<string> _openCodeAuthPaths;
    private readonly object _memoryCacheLock = new();
    private (string SourcePath, string RefreshToken, string AccessToken, DateTimeOffset ExpiresAtUtc)? _refreshedCache;

    public GeminiOAuthCredentialStore(
        string? geminiCredentialsPath = null,
        IReadOnlyList<string>? openCodeAuthPaths = null)
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _geminiCredentialsPath = geminiCredentialsPath ?? Path.Combine(userProfile, ".gemini", "oauth_creds.json");
        _openCodeAuthPaths = openCodeAuthPaths ?? (geminiCredentialsPath is null ? DefaultOpenCodeAuthPaths(userProfile) : []);
    }

    public string PrimaryCredentialsPath => _geminiCredentialsPath;

    public async Task<GeminiStoredCredentials?> TryLoadAsync(CancellationToken cancellationToken)
    {
        var openCode = await TryLoadOpenCodeAsync(cancellationToken).ConfigureAwait(false);
        if (openCode is not null) return openCode;

        return await TryLoadGeminiCliAsync(cancellationToken).ConfigureAwait(false);
    }

    public void CacheRefreshedToken(
        GeminiStoredCredentials original,
        string newAccessToken,
        string? newRefreshToken,
        DateTimeOffset newExpiresAtUtc)
    {
        lock (_memoryCacheLock)
        {
            _refreshedCache = (
                original.SourcePath,
                newRefreshToken ?? original.RefreshToken ?? string.Empty,
                newAccessToken,
                newExpiresAtUtc);
        }
    }

    private async Task<GeminiStoredCredentials?> TryLoadOpenCodeAsync(CancellationToken cancellationToken)
    {
        foreach (var path in _openCodeAuthPaths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
            try
            {
                var raw = await ReadUtf8WithoutBomAsync(path, cancellationToken).ConfigureAwait(false);
                using var document = JsonDocument.Parse(raw);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("google", out var google) ||
                    google.ValueKind != JsonValueKind.Object)
                    continue;

                var type = ReadString(google, "type");
                if (!string.Equals(type, "oauth", StringComparison.OrdinalIgnoreCase)) continue;

                var access = ReadString(google, "access");
                var rawRefresh = ReadString(google, "refresh");
                if (string.IsNullOrWhiteSpace(access) && string.IsNullOrWhiteSpace(rawRefresh))
                    continue;

                string? refreshToken = null;
                string? fallbackProjectId = null;
                if (!string.IsNullOrWhiteSpace(rawRefresh))
                {
                    var parts = rawRefresh.Split('|');
                    refreshToken = string.IsNullOrWhiteSpace(parts[0]) ? null : parts[0];
                    if (parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]))
                        fallbackProjectId = parts[1];
                    else if (parts.Length > 2 && !string.IsNullOrWhiteSpace(parts[2]))
                        fallbackProjectId = parts[2];
                }

                var expiresAt = ReadEpochMilliseconds(google, "expires");
                (access, expiresAt) = ApplyMemoryCache(path, refreshToken, access, expiresAt);

                return new GeminiStoredCredentials(
                    path,
                    access ?? string.Empty,
                    refreshToken,
                    expiresAt,
                    fallbackProjectId);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
            }
        }

        return null;
    }

    private async Task<GeminiStoredCredentials?> TryLoadGeminiCliAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_geminiCredentialsPath) || !File.Exists(_geminiCredentialsPath))
            return null;

        try
        {
            var raw = await ReadUtf8WithoutBomAsync(_geminiCredentialsPath, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var access = ReadString(root, "access_token");
            var refresh = ReadString(root, "refresh_token");
            if (string.IsNullOrWhiteSpace(access) && string.IsNullOrWhiteSpace(refresh))
                return null;

            var expiresAt = ReadEpochMilliseconds(root, "expiry_date");
            (access, expiresAt) = ApplyMemoryCache(_geminiCredentialsPath, refresh, access, expiresAt);

            return new GeminiStoredCredentials(
                _geminiCredentialsPath,
                access ?? string.Empty,
                refresh,
                expiresAt,
                FallbackProjectId: null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private (string? AccessToken, DateTimeOffset? ExpiresAtUtc) ApplyMemoryCache(
        string path,
        string? refreshToken,
        string? accessToken,
        DateTimeOffset? expiresAtUtc)
    {
        lock (_memoryCacheLock)
        {
            if (_refreshedCache is { } cached &&
                string.Equals(cached.SourcePath, path, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(cached.RefreshToken, refreshToken ?? string.Empty, StringComparison.Ordinal) &&
                (expiresAtUtc is null || cached.ExpiresAtUtc > expiresAtUtc))
            {
                return (cached.AccessToken, cached.ExpiresAtUtc);
            }
        }

        return (accessToken, expiresAtUtc);
    }

    private static IReadOnlyList<string> DefaultOpenCodeAuthPaths(string userProfile)
    {
        var paths = new List<string>();
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(appData))
            paths.Add(Path.Combine(appData, "opencode", "auth.json"));

        var xdgData = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(xdgData))
            paths.Add(Path.Combine(xdgData, "opencode", "auth.json"));

        if (!string.IsNullOrWhiteSpace(userProfile))
            paths.Add(Path.Combine(userProfile, ".local", "share", "opencode", "auth.json"));

        return paths;
    }

    private static async Task<string> ReadUtf8WithoutBomAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 4096,
            useAsync: true);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string? ReadString(JsonElement parent, string propertyName) =>
        parent.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static DateTimeOffset? ReadEpochMilliseconds(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var milliseconds))
        {
            if (milliseconds is >= -62135596800000 and <= 253402300799999)
                return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
        }
        else if (value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var parsed))
        {
            return parsed.ToUniversalTime();
        }

        return null;
    }
}
