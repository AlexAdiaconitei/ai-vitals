using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AIVitals.Domain;

namespace AIVitals.Adapters.ClaudeCode;

public enum ClaudeCodeOAuthUsageStatus
{
    NotConfigured,
    Failed,
    Expired,
    RateLimited,
    MissingScope,
    Succeeded
}

public sealed record ClaudeCodeOAuthUsageResult(
    ClaudeCodeOAuthUsageStatus Status,
    IReadOnlyList<UsageObservation> Observations,
    string? Detail,
    DateTimeOffset? RetryAtUtc = null)
{
    public static readonly ClaudeCodeOAuthUsageResult NotConfigured =
        new(ClaudeCodeOAuthUsageStatus.NotConfigured, [], ClaudeCodeHealthDetail.CredentialsMissing);

    public static ClaudeCodeOAuthUsageResult NotConfiguredWith(string detail) =>
        new(ClaudeCodeOAuthUsageStatus.NotConfigured, [], detail);

    public static ClaudeCodeOAuthUsageResult Failed(string detail) =>
        new(ClaudeCodeOAuthUsageStatus.Failed, [], detail);

    public static ClaudeCodeOAuthUsageResult Expired(string detail) =>
        new(ClaudeCodeOAuthUsageStatus.Expired, [], detail);

    public static ClaudeCodeOAuthUsageResult RateLimited(DateTimeOffset? retryAtUtc) =>
        new(ClaudeCodeOAuthUsageStatus.RateLimited, [], ClaudeCodeHealthDetail.RateLimited, retryAtUtc);

    public static ClaudeCodeOAuthUsageResult MissingScope() =>
        new(ClaudeCodeOAuthUsageStatus.MissingScope, [], ClaudeCodeHealthDetail.MissingScope);

    public static ClaudeCodeOAuthUsageResult Succeeded(IReadOnlyList<UsageObservation> observations) =>
        new(ClaudeCodeOAuthUsageStatus.Succeeded, observations, null);
}

public sealed class ClaudeCodeOAuthUsageClient
{
    public const string UsageEndpoint = "https://api.anthropic.com/api/oauth/usage";
    public const string OAuthBeta = "oauth-2025-04-20";
    public const string DefaultUserAgent = "claude-code/2.1.0";

    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RejectedTokenHoldDuration = TimeSpan.FromHours(1);
    private static readonly TimeSpan MaximumRetryAfter = TimeSpan.FromHours(24);
    private static readonly string[] NonSubscriptionEnvKeys =
    [
        "ANTHROPIC_API_KEY",
        "ANTHROPIC_AUTH_TOKEN",
        "CLAUDE_CODE_USE_BEDROCK",
        "CLAUDE_CODE_USE_VERTEX",
        "CLAUDE_CODE_USE_FOUNDRY"
    ];

    private readonly HttpClient _httpClient;
    private readonly string _credentialsPath;
    private readonly byte[] _sessionPseudonymKey;
    private readonly Func<string, string?> _getEnvironmentVariable;
    private readonly object _rejectedTokenLock = new();
    private string? _rejectedTokenHash;
    private DateTimeOffset _rejectedTokenUntilUtc;

    public ClaudeCodeOAuthUsageClient(
        HttpClient httpClient,
        string credentialsPath,
        byte[] sessionPseudonymKey,
        Func<string, string?>? getEnvironmentVariable = null)
    {
        _httpClient = httpClient;
        _credentialsPath = credentialsPath;
        _sessionPseudonymKey = sessionPseudonymKey;
        _getEnvironmentVariable = getEnvironmentVariable ?? (_ => null);
    }

    public string CredentialsPath => _credentialsPath;

    public static string DefaultCredentialsPath()
    {
        var configDirectory = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        var root = !string.IsNullOrWhiteSpace(configDirectory)
            ? configDirectory.Trim()
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        return Path.Combine(root, ".credentials.json");
    }

    public static HttpClient CreateDefaultHttpClient(string credentialsPath)
    {
        var handler = new HttpClientHandler();
        if (TryReadSettingsProxy(credentialsPath, out var proxy))
        {
            handler.UseProxy = true;
            handler.Proxy = proxy;
        }

        return new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(10) };
    }

    public async Task<ClaudeCodeOAuthUsageResult> TryGetUsageAsync(
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken)
    {
        var credentials = await TryReadCredentialsAsync(cancellationToken).ConfigureAwait(false);
        if (credentials is null)
        {
            if (HasMissingScopeEnvironmentToken())
                return ClaudeCodeOAuthUsageResult.MissingScope();
            if (await HasNonSubscriptionAuthAsync(cancellationToken).ConfigureAwait(false))
                return ClaudeCodeOAuthUsageResult.NotConfiguredWith(ClaudeCodeHealthDetail.NonSubscriptionAuth);
            return ClaudeCodeOAuthUsageResult.NotConfigured;
        }

        var tokenHash = HashToken(credentials.AccessToken);
        if (credentials.ExpiresAtUtc is { } expiry && expiry - ExpiryMargin <= observedAtUtc)
            return ClaudeCodeOAuthUsageResult.Expired(ClaudeCodeHealthDetail.CredentialsExpired);

        if (IsTokenHeld(tokenHash, observedAtUtc))
            return ClaudeCodeOAuthUsageResult.Expired(ClaudeCodeHealthDetail.CredentialsExpired);

        using var request = new HttpRequestMessage(HttpMethod.Get, UsageEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.AccessToken);
        request.Headers.TryAddWithoutValidation("anthropic-beta", OAuthBeta);
        request.Headers.TryAddWithoutValidation("User-Agent", DefaultUserAgent);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return ClaudeCodeOAuthUsageResult.RateLimited(ParseRetryAfter(response, observedAtUtc));

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                var errorMessage = await TryReadErrorMessageAsync(response, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.Forbidden &&
                    errorMessage?.Contains("user:profile", StringComparison.OrdinalIgnoreCase) == true)
                    return ClaudeCodeOAuthUsageResult.MissingScope();

                HoldRejectedToken(tokenHash, observedAtUtc);
                return ClaudeCodeOAuthUsageResult.Expired(ClaudeCodeHealthDetail.CredentialsExpired);
            }

            if (!response.IsSuccessStatusCode)
                return ClaudeCodeOAuthUsageResult.Failed(ClaudeCodeHealthDetail.AccountRejected);

            ClearRejectedToken(tokenHash);
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            var observations = ClaudeCodeObservationMapper.Map(
                document.RootElement,
                observedAtUtc,
                _sessionPseudonymKey);
            return ClaudeCodeOAuthUsageResult.Succeeded(
                observations.Where(item => item.Capability == UsageCapability.QuotaWindow).ToArray());
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return ClaudeCodeOAuthUsageResult.Failed(ClaudeCodeHealthDetail.AccountUnreachable);
        }
    }

    private bool IsTokenHeld(string tokenHash, DateTimeOffset nowUtc)
    {
        lock (_rejectedTokenLock)
        {
            return string.Equals(_rejectedTokenHash, tokenHash, StringComparison.Ordinal) &&
                   nowUtc < _rejectedTokenUntilUtc;
        }
    }

    private void HoldRejectedToken(string tokenHash, DateTimeOffset nowUtc)
    {
        lock (_rejectedTokenLock)
        {
            _rejectedTokenHash = tokenHash;
            _rejectedTokenUntilUtc = nowUtc + RejectedTokenHoldDuration;
        }
    }

    private void ClearRejectedToken(string tokenHash)
    {
        lock (_rejectedTokenLock)
        {
            if (string.Equals(_rejectedTokenHash, tokenHash, StringComparison.Ordinal))
            {
                _rejectedTokenHash = null;
                _rejectedTokenUntilUtc = default;
            }
        }
    }

    private bool HasMissingScopeEnvironmentToken() =>
        !string.IsNullOrWhiteSpace(_getEnvironmentVariable("CLAUDE_CODE_OAUTH_TOKEN"));

    private async Task<bool> HasNonSubscriptionAuthAsync(CancellationToken cancellationToken)
    {
        foreach (var key in NonSubscriptionEnvKeys)
        {
            if (!string.IsNullOrWhiteSpace(_getEnvironmentVariable(key)))
                return true;
        }

        var directory = Path.GetDirectoryName(_credentialsPath);
        if (string.IsNullOrEmpty(directory)) return false;

        var settingsPath = Path.Combine(directory, "settings.json");
        if (!File.Exists(settingsPath)) return false;

        try
        {
            var bytes = await ReadFileWithoutBomAsync(settingsPath, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;

            if (root.TryGetProperty("apiKeyHelper", out var helper) &&
                helper.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(helper.GetString()))
                return true;

            if (root.TryGetProperty("env", out var env) && env.ValueKind == JsonValueKind.Object)
            {
                foreach (var key in NonSubscriptionEnvKeys)
                {
                    if (env.TryGetProperty(key, out var value) &&
                        value.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrWhiteSpace(value.GetString()))
                        return true;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return false;
    }

    private async Task<ClaudeCodeCredentials?> TryReadCredentialsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await ReadFileWithoutBomAsync(_credentialsPath, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (!TryGetOAuthObject(root, out var oauth) ||
                !oauth.TryGetProperty("accessToken", out var token) ||
                token.ValueKind != JsonValueKind.String ||
                token.GetString() is not { Length: > 0 } accessToken)
                return null;
            return new ClaudeCodeCredentials(accessToken, ReadExpiry(oauth));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static async Task<byte[]> ReadFileWithoutBomAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 4096,
            useAsync: true);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var bytes = buffer.ToArray();
        return bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
            ? bytes[3..]
            : bytes;
    }

    private static DateTimeOffset? ParseRetryAfter(HttpResponseMessage response, DateTimeOffset nowUtc)
    {
        if (response.Headers.RetryAfter is { Delta: { } delta })
        {
            var clamped = delta < TimeSpan.Zero ? TimeSpan.Zero : delta > MaximumRetryAfter ? MaximumRetryAfter : delta;
            return nowUtc + clamped;
        }

        if (response.Headers.RetryAfter is { Date: { } date })
        {
            var delay = date.ToUniversalTime() - nowUtc;
            var clamped = delay < TimeSpan.Zero ? TimeSpan.Zero : delay > MaximumRetryAfter ? MaximumRetryAfter : delay;
            return nowUtc + clamped;
        }

        return null;
    }

    private static async Task<string?> TryReadErrorMessageAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(text)) return null;
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (document.RootElement.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.Object &&
                    error.TryGetProperty("message", out var nested) &&
                    nested.ValueKind == JsonValueKind.String)
                    return nested.GetString();
                if (error.ValueKind == JsonValueKind.String)
                    return error.GetString();
            }

            if (document.RootElement.TryGetProperty("message", out var message) &&
                message.ValueKind == JsonValueKind.String)
                return message.GetString();
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
        }

        return null;
    }

    private static bool TryReadSettingsProxy(string credentialsPath, out IWebProxy? proxy)
    {
        proxy = null;
        var directory = Path.GetDirectoryName(credentialsPath);
        if (string.IsNullOrEmpty(directory)) return false;

        var settingsPath = Path.Combine(directory, "settings.json");
        if (!File.Exists(settingsPath)) return false;

        try
        {
            var bytes = File.ReadAllBytes(settingsPath);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                bytes = bytes[3..];
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("env", out var env) ||
                env.ValueKind != JsonValueKind.Object)
                return false;

            string? proxyUrl = null;
            string? noProxy = null;
            foreach (var property in env.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String) continue;
                var value = property.Value.GetString()?.Trim();
                if (string.IsNullOrEmpty(value)) continue;
                if (property.Name.Equals("HTTPS_PROXY", StringComparison.OrdinalIgnoreCase))
                    proxyUrl = value;
                else if (proxyUrl is null && property.Name.Equals("HTTP_PROXY", StringComparison.OrdinalIgnoreCase))
                    proxyUrl = value;
                else if (property.Name.Equals("NO_PROXY", StringComparison.OrdinalIgnoreCase))
                    noProxy = value;
            }

            if (proxyUrl is null || !Uri.TryCreate(proxyUrl, UriKind.Absolute, out var proxyUri))
                return false;

            var webProxy = new WebProxy(proxyUri);
            if (!string.IsNullOrWhiteSpace(noProxy))
            {
                webProxy.BypassList = noProxy
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(host => host.TrimStart('.'))
                    .Where(host => host.Length > 0)
                    .Select(System.Text.RegularExpressions.Regex.Escape)
                    .ToArray();
            }

            proxy = webProxy;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or UriFormatException)
        {
            return false;
        }
    }

    private static DateTimeOffset? ReadExpiry(JsonElement oauth)
    {
        if (!oauth.TryGetProperty("expiresAt", out var expiresAt)) return null;

        switch (expiresAt.ValueKind)
        {
            case JsonValueKind.Number when expiresAt.TryGetInt64(out var milliseconds):
                return milliseconds is >= -62135596800000 and <= 253402300799999
                    ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
                    : null;
            case JsonValueKind.String when expiresAt.TryGetDateTimeOffset(out var moment):
                return moment;
            default:
                return null;
        }
    }

    private static bool TryGetOAuthObject(JsonElement root, out JsonElement oauth)
    {
        if (root.TryGetProperty("claudeAiOauth", out oauth) && oauth.ValueKind == JsonValueKind.Object)
            return true;
        return root.TryGetProperty("claude.ai_oauth", out oauth) && oauth.ValueKind == JsonValueKind.Object;
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private sealed record ClaudeCodeCredentials(string AccessToken, DateTimeOffset? ExpiresAtUtc);
}
