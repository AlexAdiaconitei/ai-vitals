using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AIVitals.Domain;

namespace AIVitals.Adapters.Codex;

internal enum CodexBackendUsageStatus
{
    MissingCredentials,
    ApiKeyBilling,
    Expired,
    RateLimited,
    Failed,
    Succeeded
}

internal sealed record CodexBackendUsageResult(
    CodexBackendUsageStatus Status,
    IReadOnlyList<UsageObservation> Observations,
    string? Detail,
    DateTimeOffset? RetryAtUtc = null);

internal enum CodexAuthKind
{
    Missing,
    ChatGptOAuth,
    ApiKey
}

internal sealed record CodexAuthSnapshot(
    CodexAuthKind Kind,
    string? AccessToken,
    string? AccountId,
    DateTimeOffset? AccessTokenExpiresAtUtc);

internal sealed class CodexBackendUsageClient
{
    public const string UsageEndpoint = "https://chatgpt.com/backend-api/wham/usage";
    public const string OpenAiBetaHeader = "codex-1";
    private const int AuthStrikeLimit = 3;
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(6);
    private static readonly TimeSpan MaximumRetryAfter = TimeSpan.FromHours(24);
    private readonly HttpClient _httpClient;
    private readonly Func<string?> _resolveAuthPath;
    private readonly object _strikeLock = new();
    private string? _lastRejectedTokenHash;
    private int _authStrikes;

    public CodexBackendUsageClient(HttpClient httpClient, Func<string?>? resolveAuthPath = null)
    {
        _httpClient = httpClient;
        _resolveAuthPath = resolveAuthPath ?? ResolveDefaultAuthPath;
    }

    public string? CurrentAuthPath => _resolveAuthPath();

    public static string? ResolveDefaultAuthPath()
    {
        foreach (var home in CodexHome.ResumeDirectories())
        {
            var candidate = Path.Combine(home, "auth.json");
            if (File.Exists(candidate)) return candidate;
        }

        return Path.Combine(CodexHome.Directory, "auth.json");
    }

    public CodexAuthSnapshot InspectAuth()
    {
        var authPath = _resolveAuthPath();
        if (string.IsNullOrWhiteSpace(authPath) || !File.Exists(authPath))
            return new CodexAuthSnapshot(CodexAuthKind.Missing, null, null, null);

        try
        {
            var bytes = File.ReadAllBytes(authPath);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                bytes = bytes[3..];
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new CodexAuthSnapshot(CodexAuthKind.Missing, null, null, null);

            var authMode = root.TryGetProperty("auth_mode", out var modeProp) && modeProp.ValueKind == JsonValueKind.String
                ? modeProp.GetString()
                : null;

            string? accessToken = null;
            string? accountId = null;
            if (root.TryGetProperty("tokens", out var tokens) && tokens.ValueKind == JsonValueKind.Object)
            {
                if (tokens.TryGetProperty("access_token", out var tokenProp) && tokenProp.ValueKind == JsonValueKind.String)
                    accessToken = tokenProp.GetString();
                if (tokens.TryGetProperty("account_id", out var accountProp) && accountProp.ValueKind == JsonValueKind.String)
                    accountId = accountProp.GetString();
            }

            if (string.Equals(authMode, "apikey", StringComparison.OrdinalIgnoreCase) ||
                (string.IsNullOrWhiteSpace(accessToken) &&
                 root.TryGetProperty("OPENAI_API_KEY", out var apiKey) &&
                 apiKey.ValueKind == JsonValueKind.String &&
                 !string.IsNullOrWhiteSpace(apiKey.GetString())))
            {
                return new CodexAuthSnapshot(CodexAuthKind.ApiKey, null, null, null);
            }

            if (string.IsNullOrWhiteSpace(accessToken))
                return new CodexAuthSnapshot(CodexAuthKind.Missing, null, null, null);

            return new CodexAuthSnapshot(
                CodexAuthKind.ChatGptOAuth,
                accessToken,
                accountId,
                ReadJwtExpiry(accessToken));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new CodexAuthSnapshot(CodexAuthKind.Missing, null, null, null);
        }
    }

    public async Task<CodexBackendUsageResult> TryGetUsageAsync(
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken)
    {
        var auth = InspectAuth();
        if (auth.Kind == CodexAuthKind.Missing)
            return new CodexBackendUsageResult(CodexBackendUsageStatus.MissingCredentials, [], CodexHealthDetail.NotSignedIn);
        if (auth.Kind == CodexAuthKind.ApiKey)
            return new CodexBackendUsageResult(CodexBackendUsageStatus.ApiKeyBilling, [], CodexHealthDetail.ApiKeyBilling);

        var tokenHash = HashToken(auth.AccessToken!);
        if (IsHeldByStrikes(tokenHash))
            return new CodexBackendUsageResult(CodexBackendUsageStatus.Expired, [], CodexHealthDetail.CredentialsExpired);

        if (auth.AccessTokenExpiresAtUtc is { } expiry && expiry - ExpiryMargin <= observedAtUtc)
            return new CodexBackendUsageResult(CodexBackendUsageStatus.Expired, [], CodexHealthDetail.CredentialsExpired);

        using var request = new HttpRequestMessage(HttpMethod.Get, UsageEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        request.Headers.TryAddWithoutValidation("OpenAI-Beta", OpenAiBetaHeader);
        request.Headers.TryAddWithoutValidation("User-Agent", "AIVitals");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(auth.AccountId))
            request.Headers.TryAddWithoutValidation("ChatGPT-Account-Id", auth.AccountId);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new CodexBackendUsageResult(
                    CodexBackendUsageStatus.RateLimited,
                    [],
                    CodexHealthDetail.RateLimited,
                    ParseRetryAfter(response, observedAtUtc));
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                RecordAuthStrike(tokenHash);
                return new CodexBackendUsageResult(CodexBackendUsageStatus.Expired, [], CodexHealthDetail.CredentialsExpired);
            }

            if (!response.IsSuccessStatusCode)
                return new CodexBackendUsageResult(CodexBackendUsageStatus.Failed, [], CodexHealthDetail.ServerUnreachable);

            ClearAuthStrikes(tokenHash);
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            var observations = CodexObservationMapper.MapBackendUsage(document.RootElement, observedAtUtc);
            return new CodexBackendUsageResult(
                CodexBackendUsageStatus.Succeeded,
                observations,
                observations.Count > 0 ? null : CodexHealthDetail.NoQuotaWindows);
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new CodexBackendUsageResult(CodexBackendUsageStatus.Failed, [], CodexHealthDetail.ServerUnreachable);
        }
    }

    public void ResetAuthStrikes()
    {
        lock (_strikeLock)
        {
            _lastRejectedTokenHash = null;
            _authStrikes = 0;
        }
    }

    private bool IsHeldByStrikes(string tokenHash)
    {
        lock (_strikeLock)
        {
            return string.Equals(_lastRejectedTokenHash, tokenHash, StringComparison.Ordinal) &&
                   _authStrikes >= AuthStrikeLimit;
        }
    }

    private void RecordAuthStrike(string tokenHash)
    {
        lock (_strikeLock)
        {
            if (string.Equals(_lastRejectedTokenHash, tokenHash, StringComparison.Ordinal))
                _authStrikes++;
            else
            {
                _lastRejectedTokenHash = tokenHash;
                _authStrikes = 1;
            }
        }
    }

    private void ClearAuthStrikes(string tokenHash)
    {
        lock (_strikeLock)
        {
            if (string.Equals(_lastRejectedTokenHash, tokenHash, StringComparison.Ordinal))
            {
                _lastRejectedTokenHash = null;
                _authStrikes = 0;
            }
        }
    }

    private static DateTimeOffset? ReadJwtExpiry(string jwt)
    {
        var firstDot = jwt.IndexOf('.');
        if (firstDot < 0) return null;
        var secondDot = jwt.IndexOf('.', firstDot + 1);
        if (secondDot <= firstDot + 1) return null;

        var payloadSegment = jwt[(firstDot + 1)..secondDot].Replace('-', '+').Replace('_', '/');
        payloadSegment = (payloadSegment.Length % 4) switch
        {
            2 => payloadSegment + "==",
            3 => payloadSegment + "=",
            _ => payloadSegment
        };

        try
        {
            var payloadBytes = Convert.FromBase64String(payloadSegment);
            using var document = JsonDocument.Parse(payloadBytes);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("exp", out var exp) &&
                exp.ValueKind == JsonValueKind.Number &&
                exp.TryGetInt64(out var seconds) &&
                seconds > 0)
            {
                return DateTimeOffset.FromUnixTimeSeconds(seconds);
            }
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentOutOfRangeException)
        {
        }

        return null;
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

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
