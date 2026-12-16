using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIVitals.Adapters.Gemini;

internal enum GeminiCredentialOrigin
{
    GeminiCli,
    OpenCode
}

internal sealed record GeminiStoredCredentials(
    GeminiCredentialOrigin Origin,
    string SourcePath,
    string RawContent,
    string AccessToken,
    string? RefreshToken,
    DateTimeOffset? ExpiresAtUtc,
    string? FallbackProjectId);

internal sealed class GeminiOAuthCredentialStore
{
    private readonly string _geminiCredentialsPath;
    private readonly IReadOnlyList<string> _openCodeAuthPaths;
    private readonly object _memoryCacheLock = new();
    private (string SourcePath, string RefreshToken, string AccessToken, DateTimeOffset ExpiresAtUtc)? _openCodeRefreshed;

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

    public async Task PersistRefreshedTokenAsync(
        GeminiStoredCredentials original,
        string newAccessToken,
        string? newRefreshToken,
        DateTimeOffset newExpiresAtUtc,
        CancellationToken cancellationToken)
    {
        if (original.Origin == GeminiCredentialOrigin.OpenCode)
        {
            lock (_memoryCacheLock)
            {
                _openCodeRefreshed = (
                    original.SourcePath,
                    newRefreshToken ?? original.RefreshToken ?? string.Empty,
                    newAccessToken,
                    newExpiresAtUtc);
            }
            return;
        }

        try
        {
            var currentRaw = await ReadUtf8WithoutBomAsync(original.SourcePath, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(currentRaw, original.RawContent, StringComparison.Ordinal))
                return;

            var node = JsonNode.Parse(currentRaw)?.AsObject();
            if (node is null) return;

            node["access_token"] = newAccessToken;
            if (!string.IsNullOrWhiteSpace(newRefreshToken))
                node["refresh_token"] = newRefreshToken;
            node["expiry_date"] = newExpiresAtUtc.ToUnixTimeMilliseconds();

            var directory = Path.GetDirectoryName(original.SourcePath);
            if (string.IsNullOrEmpty(directory)) return;

            var tempPath = Path.Combine(directory, $".oauth_creds.{Guid.NewGuid():N}.tmp");
            try
            {
                await File.WriteAllTextAsync(tempPath, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8, cancellationToken)
                    .ConfigureAwait(false);
                File.Move(tempPath, original.SourcePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch (IOException) { }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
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
                lock (_memoryCacheLock)
                {
                    if (_openCodeRefreshed is { } cached &&
                        string.Equals(cached.SourcePath, path, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(cached.RefreshToken, refreshToken ?? string.Empty, StringComparison.Ordinal) &&
                        (expiresAt is null || cached.ExpiresAtUtc > expiresAt))
                    {
                        access = cached.AccessToken;
                        expiresAt = cached.ExpiresAtUtc;
                    }
                }

                return new GeminiStoredCredentials(
                    GeminiCredentialOrigin.OpenCode,
                    path,
                    raw,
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

            return new GeminiStoredCredentials(
                GeminiCredentialOrigin.GeminiCli,
                _geminiCredentialsPath,
                raw,
                access ?? string.Empty,
                refresh,
                ReadEpochMilliseconds(root, "expiry_date"),
                FallbackProjectId: null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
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
