using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AIVitals.Domain;

namespace AIVitals.Adapters.Gemini;

internal enum GeminiUsageFetchStatus
{
    NotConfigured,
    Expired,
    RateLimited,
    Failed,
    Succeeded
}

internal sealed record GeminiUsageFetchResult(
    GeminiUsageFetchStatus Status,
    IReadOnlyList<UsageObservation> Observations,
    string? Detail,
    DateTimeOffset? RetryAtUtc = null);

internal sealed class GeminiUsageClient
{
    public const string TokenRefreshEndpoint = "https://oauth2.googleapis.com/token";
    public const string LoadCodeAssistEndpoint = "https://cloudcode-pa.googleapis.com/v1internal:loadCodeAssist";
    public const string RetrieveUserQuotaEndpoint = "https://cloudcode-pa.googleapis.com/v1internal:retrieveUserQuota";

    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaximumRetryAfter = TimeSpan.FromHours(24);

    private readonly HttpClient _httpClient;
    private readonly GeminiOAuthCredentialStore _credentialStore;
    private readonly IGeminiOAuthClientExtractor _clientExtractor;

    public GeminiUsageClient(
        HttpClient httpClient,
        GeminiOAuthCredentialStore credentialStore,
        IGeminiOAuthClientExtractor clientExtractor)
    {
        _httpClient = httpClient;
        _credentialStore = credentialStore;
        _clientExtractor = clientExtractor;
    }

    public string PrimaryCredentialsPath => _credentialStore.PrimaryCredentialsPath;

    public async Task<GeminiUsageFetchResult> TryGetUsageAsync(
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken)
    {
        var credentials = await _credentialStore.TryLoadAsync(cancellationToken).ConfigureAwait(false);
        if (credentials is null)
            return new GeminiUsageFetchResult(GeminiUsageFetchStatus.NotConfigured, [], GeminiHealthDetail.CredentialsMissing);

        var accessToken = credentials.AccessToken;
        var needsRefresh = string.IsNullOrWhiteSpace(accessToken) ||
                           (credentials.ExpiresAtUtc is { } expiry && expiry - ExpiryMargin <= observedAtUtc);
        if (needsRefresh)
        {
            var refreshed = await TryRefreshAccessTokenAsync(credentials, observedAtUtc, cancellationToken).ConfigureAwait(false);
            if (refreshed is null)
                return new GeminiUsageFetchResult(GeminiUsageFetchStatus.Expired, [], GeminiHealthDetail.CredentialsExpired);
            accessToken = refreshed;
        }

        try
        {
            var projectId = await TryLoadProjectIdAsync(accessToken, credentials.FallbackProjectId, cancellationToken)
                .ConfigureAwait(false);
            if (projectId is null && !needsRefresh && !string.IsNullOrWhiteSpace(credentials.RefreshToken))
            {
                var refreshed = await TryRefreshAccessTokenAsync(credentials, observedAtUtc, cancellationToken).ConfigureAwait(false);
                if (refreshed is not null)
                {
                    accessToken = refreshed;
                    needsRefresh = true;
                    projectId = await TryLoadProjectIdAsync(accessToken, credentials.FallbackProjectId, cancellationToken)
                        .ConfigureAwait(false);
                }
            }

            if (string.IsNullOrWhiteSpace(projectId))
                return new GeminiUsageFetchResult(GeminiUsageFetchStatus.Failed, [], GeminiHealthDetail.ProjectUnavailable);

            var quotaResult = await FetchQuotaOnceAsync(accessToken, projectId, observedAtUtc, cancellationToken).ConfigureAwait(false);
            if (quotaResult.Status == GeminiUsageFetchStatus.Expired && !needsRefresh && !string.IsNullOrWhiteSpace(credentials.RefreshToken))
            {
                var refreshed = await TryRefreshAccessTokenAsync(credentials, observedAtUtc, cancellationToken).ConfigureAwait(false);
                if (refreshed is not null)
                {
                    var refreshedProjectId = await TryLoadProjectIdAsync(refreshed, credentials.FallbackProjectId, cancellationToken)
                        .ConfigureAwait(false) ?? projectId;
                    return await FetchQuotaOnceAsync(refreshed, refreshedProjectId, observedAtUtc, cancellationToken).ConfigureAwait(false);
                }
            }

            return quotaResult;
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new GeminiUsageFetchResult(GeminiUsageFetchStatus.Failed, [], GeminiHealthDetail.AccountUnreachable);
        }
    }

    private async Task<string?> TryRefreshAccessTokenAsync(
        GeminiStoredCredentials credentials,
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(credentials.RefreshToken))
            return null;

        var oauthClient = _clientExtractor.TryExtract();
        if (oauthClient is null)
            return null;

        using var request = new HttpRequestMessage(HttpMethod.Post, TokenRefreshEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = oauthClient.ClientId,
                ["client_secret"] = oauthClient.ClientSecret,
                ["refresh_token"] = credentials.RefreshToken,
                ["grant_type"] = "refresh_token"
            })
        };

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            if (!root.TryGetProperty("access_token", out var accessProp) ||
                accessProp.ValueKind != JsonValueKind.String ||
                accessProp.GetString() is not { Length: > 0 } newAccessToken)
                return null;

            var newRefreshToken = root.TryGetProperty("refresh_token", out var refreshProp) &&
                                  refreshProp.ValueKind == JsonValueKind.String
                ? refreshProp.GetString()
                : null;
            var expiresInSeconds = root.TryGetProperty("expires_in", out var expiresProp) &&
                                   expiresProp.ValueKind == JsonValueKind.Number &&
                                   expiresProp.TryGetInt64(out var parsedSeconds) &&
                                   parsedSeconds > 0
                ? parsedSeconds
                : 3600L;
            var newExpiry = observedAtUtc.AddSeconds(expiresInSeconds);

            await _credentialStore.PersistRefreshedTokenAsync(
                credentials,
                newAccessToken,
                newRefreshToken,
                newExpiry,
                cancellationToken).ConfigureAwait(false);

            return newAccessToken;
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private async Task<string?> TryLoadProjectIdAsync(
        string accessToken,
        string? fallbackProjectId,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, LoadCodeAssistEndpoint)
        {
            Content = new StringContent(
                """{"metadata":{"ideType":"GEMINI_CLI","pluginType":"GEMINI"}}""",
                Encoding.UTF8,
                "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return fallbackProjectId;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("cloudaicompanionProject", out var projectProp) &&
                projectProp.ValueKind == JsonValueKind.String &&
                projectProp.GetString() is { Length: > 0 } projectId)
            {
                return projectId;
            }
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
        }

        return fallbackProjectId;
    }

    private async Task<GeminiUsageFetchResult> FetchQuotaOnceAsync(
        string accessToken,
        string projectId,
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, RetrieveUserQuotaEndpoint)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { project = projectId }),
                Encoding.UTF8,
                "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            return new GeminiUsageFetchResult(
                GeminiUsageFetchStatus.RateLimited,
                [],
                GeminiHealthDetail.RateLimited,
                ParseRetryAfter(response, observedAtUtc));
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return new GeminiUsageFetchResult(GeminiUsageFetchStatus.Expired, [], GeminiHealthDetail.CredentialsExpired);

        if (!response.IsSuccessStatusCode)
            return new GeminiUsageFetchResult(GeminiUsageFetchStatus.Failed, [], GeminiHealthDetail.AccountRejected);

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        var observations = GeminiObservationMapper.MapQuotaResponse(document.RootElement, observedAtUtc);
        return new GeminiUsageFetchResult(
            GeminiUsageFetchStatus.Succeeded,
            observations,
            observations.Count > 0 ? null : GeminiHealthDetail.AccountRejected);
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
}
