using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AIVitals.Adapters.Abstractions;
using AIVitals.Adapters.Gemini;
using AIVitals.Domain;

namespace AIVitals.AdapterContractTests;

public sealed class GeminiUsageAdapterTests : IDisposable
{
    private static readonly DateTimeOffset ObservedAt = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"ai-vitals-gemini-{Guid.NewGuid():N}");

    [Fact]
    public void Full_fixture_deduplicates_buckets_and_prefers_canonical_model_names()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Gemini", "quota.full.json"));
        using var document = JsonDocument.Parse(json);

        var observations = GeminiObservationMapper.MapQuotaResponse(document.RootElement, ObservedAt);

        Assert.Equal(3, observations.Count);
        var pro = Assert.Single(observations, item => item.Source == "gemini:oauth:rate-limit:model:pro");
        Assert.Equal(35m, pro.Value);
        Assert.Equal("gemini-2.5-pro", pro.Model);
        Assert.NotNull(pro.Window);

        var flash = Assert.Single(observations, item => item.Source == "gemini:oauth:rate-limit:model:flash");
        Assert.Equal(10m, flash.Value);

        var pro31 = Assert.Single(observations, item => item.Source == "gemini:oauth:rate-limit:model:3.1-pro");
        Assert.Equal(60m, pro31.Value);

        var repeated = GeminiObservationMapper.MapQuotaResponse(document.RootElement, ObservedAt.AddMinutes(1));
        Assert.Equal(observations.Select(item => item.Id), repeated.Select(item => item.Id));
    }

    [Fact]
    public void Raw_array_quota_payload_and_unknown_model_are_mapped()
    {
        using var document = JsonDocument.Parse("""
            [
              { "modelId": "gemini-4-ultra-preview", "remainingFraction": 0.25, "resetTime": "2026-12-18T00:00:00Z" }
            ]
            """);

        var observation = Assert.Single(GeminiObservationMapper.MapQuotaResponse(document.RootElement, ObservedAt));
        Assert.Equal(75m, observation.Value);
        Assert.Equal("gemini:oauth:rate-limit:model:4-ultra-preview", observation.Source);
    }

    [Fact]
    public void JavaScript_oauth_extractor_reads_client_id_and_secret()
    {
        const string script = """
            const OAUTH_CLIENT_ID = "123456.apps.googleusercontent.com";
            const OAUTH_CLIENT_SECRET = "GOCSPX-secret-value";
            """;

        var parsed = GeminiCliOAuthExtractor.TryParseJavaScript(script);

        Assert.NotNull(parsed);
        Assert.Equal("123456.apps.googleusercontent.com", parsed.ClientId);
        Assert.Equal("GOCSPX-secret-value", parsed.ClientSecret);
    }

    [Fact]
    public async Task Expired_token_refreshes_in_memory_without_modifying_credentials_file()
    {
        Directory.CreateDirectory(_root);
        var credsPath = Path.Combine(_root, "oauth_creds.json");
        var originalJson = $$"""
            {
              "access_token": "expired-token",
              "refresh_token": "refresh-token-1",
              "expiry_date": {{ObservedAt.AddMinutes(-10).ToUnixTimeMilliseconds()}},
              "id_token": "preserve-me"
            }
            """;
        await File.WriteAllTextAsync(credsPath, originalJson);

        var quotaJson = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Gemini", "quota.full.json"));
        var handler = new ScriptedGeminiHandler(quotaJson);
        var client = new GeminiUsageClient(
            new HttpClient(handler),
            new GeminiOAuthCredentialStore(credsPath),
            new StaticExtractor(new GeminiOAuthClientCredentials("client-id", "client-secret")));

        var first = await client.TryGetUsageAsync(ObservedAt, CancellationToken.None);
        var second = await client.TryGetUsageAsync(ObservedAt.AddMinutes(5), CancellationToken.None);

        Assert.Equal(GeminiUsageFetchStatus.Succeeded, first.Status);
        Assert.Equal(GeminiUsageFetchStatus.Succeeded, second.Status);
        Assert.Equal(3, first.Observations.Count);
        Assert.Equal(1, handler.RefreshCalls);
        Assert.Equal("fresh-token", handler.LastQuotaBearer);
        Assert.Equal(originalJson, await File.ReadAllTextAsync(credsPath));
    }

    [Fact]
    public async Task OpenCode_credentials_refresh_in_memory_without_modifying_file()
    {
        Directory.CreateDirectory(_root);
        var openCodePath = Path.Combine(_root, "auth.json");
        var originalJson = $$"""
            {
              "google": {
                "type": "oauth",
                "access": "old-opencode-token",
                "refresh": "refresh-opencode|fallback-project-123",
                "expires": {{ObservedAt.AddMinutes(-5).ToUnixTimeMilliseconds()}}
              }
            }
            """;
        await File.WriteAllTextAsync(openCodePath, originalJson);

        var quotaJson = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Gemini", "quota.full.json"));
        var handler = new ScriptedGeminiHandler(quotaJson, failLoadCodeAssist: true);
        var client = new GeminiUsageClient(
            new HttpClient(handler),
            new GeminiOAuthCredentialStore(Path.Combine(_root, "missing.json"), [openCodePath]),
            new StaticExtractor(new GeminiOAuthClientCredentials("client-id", "client-secret")));

        var result = await client.TryGetUsageAsync(ObservedAt, CancellationToken.None);

        Assert.Equal(GeminiUsageFetchStatus.Succeeded, result.Status);
        Assert.Equal(originalJson, await File.ReadAllTextAsync(openCodePath));
        Assert.Equal("fallback-project-123", handler.LastQuotaProject);
    }

    [Fact]
    public async Task Rate_limited_response_parses_retry_after_and_degrades_without_zero_observation()
    {
        Directory.CreateDirectory(_root);
        var credsPath = Path.Combine(_root, "oauth_creds.json");
        await File.WriteAllTextAsync(credsPath, $$"""
            {
              "access_token": "valid-token",
              "expiry_date": {{ObservedAt.AddHours(1).ToUnixTimeMilliseconds()}}
            }
            """);

        var handler = new ScriptedGeminiHandler("{}", quotaStatus: HttpStatusCode.TooManyRequests, retryAfterSeconds: 180);
        var adapter = new GeminiUsageAdapter(
            new GeminiUsageClient(
                new HttpClient(handler),
                new GeminiOAuthCredentialStore(credsPath),
                new StaticExtractor(null)),
            TimeSpan.FromHours(1),
            new FixedTimeProvider(ObservedAt));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var events = new ConcurrentQueue<AdapterEvent>();
        var watch = Task.Run(async () =>
        {
            await foreach (var item in adapter.WatchAsync(cancellation.Token))
                events.Enqueue(item);
        }, CancellationToken.None);

        await WaitUntilAsync(
            () => events.Any(item => item is AdapterHealthChanged { Health: AdapterHealth.Degraded, Detail: GeminiHealthDetail.RateLimited }),
            cancellation.Token);
        Assert.DoesNotContain(events, item => item is ObservationReceived);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watch);
    }

    [Fact]
    public async Task Missing_credentials_report_unavailable()
    {
        var adapter = new GeminiUsageAdapter(
            credentialsPath: Path.Combine(_root, "missing.json"),
            pollInterval: TimeSpan.FromHours(1));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var events = adapter.WatchAsync(cancellation.Token).GetAsyncEnumerator(cancellation.Token);

        Assert.True(await events.MoveNextAsync());
        var health = Assert.IsType<AdapterHealthChanged>(events.Current);
        Assert.Equal(AdapterHealth.Unavailable, health.Health);
        Assert.Equal(GeminiHealthDetail.CredentialsMissing, health.Detail);
        await cancellation.CancelAsync();
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (!condition()) await Task.Delay(10, cancellationToken);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StaticExtractor(GeminiOAuthClientCredentials? credentials) : IGeminiOAuthClientExtractor
    {
        public GeminiOAuthClientCredentials? TryExtract() => credentials;
    }

    private sealed class ScriptedGeminiHandler(
        string quotaJson,
        bool failLoadCodeAssist = false,
        HttpStatusCode quotaStatus = HttpStatusCode.OK,
        int? retryAfterSeconds = null) : HttpMessageHandler
    {
        public int RefreshCalls { get; private set; }
        public string? LastQuotaBearer { get; private set; }
        public string? LastQuotaProject { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!.AbsoluteUri;
            if (uri == GeminiUsageClient.TokenRefreshEndpoint)
            {
                RefreshCalls++;
                return JsonResponse(HttpStatusCode.OK, """{"access_token":"fresh-token","expires_in":3600}""");
            }

            if (uri == GeminiUsageClient.LoadCodeAssistEndpoint)
            {
                return failLoadCodeAssist
                    ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    : JsonResponse(HttpStatusCode.OK, """{"cloudaicompanionProject":"project-abc"}""");
            }

            if (uri == GeminiUsageClient.RetrieveUserQuotaEndpoint)
            {
                LastQuotaBearer = request.Headers.Authorization?.Parameter;
                var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
                if (!string.IsNullOrWhiteSpace(body))
                {
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("project", out var project))
                        LastQuotaProject = project.GetString();
                }

                var response = JsonResponse(quotaStatus, quotaJson);
                if (retryAfterSeconds is { } seconds)
                    response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
                return response;
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
