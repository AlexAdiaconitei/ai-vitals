using System.Text.Json;
using AIVitals.Adapters.Abstractions;
using AIVitals.Adapters.Codex;

namespace AIVitals.AdapterContractTests;

public sealed class CodexUsageAdapterTests
{
    [Fact]
    public async Task Logged_out_account_reports_unavailable_without_an_observation()
    {
        var client = new ScriptedClient(new Dictionary<string, string>
        {
            ["account/read"] = """{ "account": null, "requiresOpenaiAuth": true }"""
        });
        var adapter = new CodexUsageAdapter(new ScriptedClientFactory(client), TimeSpan.FromHours(1));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var events = adapter.WatchAsync(cancellation.Token).GetAsyncEnumerator(cancellation.Token);

        Assert.True(await events.MoveNextAsync());
        var health = Assert.IsType<AdapterHealthChanged>(events.Current);
        Assert.Equal(AdapterHealth.Unavailable, health.Health);
        Assert.Equal(CodexHealthDetail.NotSignedIn, health.Detail);
        Assert.Equal(0, client.ObservationProducingRequestCount);
        await cancellation.CancelAsync();
    }

    [Fact]
    public async Task Missing_cli_falls_back_to_backend_usage_endpoint()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ai-vitals-codex-fallback-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var authPath = Path.Combine(root, "auth.json");
            await File.WriteAllTextAsync(authPath, """
                {
                  "auth_mode": "chatgpt",
                  "tokens": {
                    "access_token": "bearer-token",
                    "account_id": "acct-123"
                  }
                }
                """);
            var handler = new BackendUsageHandler("""
                {
                  "rate_limit": {
                    "primary_window": { "used_percent": 33.5, "limit_window_seconds": 18000, "reset_at": 1785931200 },
                    "secondary_window": { "used_percent": 12, "limit_window_seconds": 604800, "reset_at": 1786406400 }
                  }
                }
                """);
            var backend = new CodexBackendUsageClient(new HttpClient(handler), () => authPath);
            var adapter = new CodexUsageAdapter(
                new ThrowingClientFactory(() => new FileNotFoundException("codex missing")),
                TimeSpan.FromHours(1),
                backendClient: backend);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var events = new List<AdapterEvent>();

            await foreach (var item in adapter.WatchAsync(cancellation.Token))
            {
                events.Add(item);
                if (item is AdapterHealthChanged { Health: AdapterHealth.Available }) break;
            }

            Assert.Equal(2, events.OfType<ObservationReceived>().Count());
            Assert.Equal("bearer-token", handler.BearerToken);
            Assert.Equal("acct-123", handler.AccountId);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Api_key_auth_reports_api_key_billing_without_spawning_app_server()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ai-vitals-codex-apikey-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var authPath = Path.Combine(root, "auth.json");
            await File.WriteAllTextAsync(authPath, """{"auth_mode":"apikey","OPENAI_API_KEY":"sk-test"}""");
            var backend = new CodexBackendUsageClient(new HttpClient(new BackendUsageHandler("{}")), () => authPath);
            var factory = new ThrowingClientFactory(() => new InvalidOperationException("Must not spawn app-server"));
            var adapter = new CodexUsageAdapter(factory, TimeSpan.FromHours(1), backendClient: backend);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var events = adapter.WatchAsync(cancellation.Token).GetAsyncEnumerator(cancellation.Token);

            Assert.True(await events.MoveNextAsync());
            var health = Assert.IsType<AdapterHealthChanged>(events.Current);
            Assert.Equal(AdapterHealth.Unavailable, health.Health);
            Assert.Equal(CodexHealthDetail.ApiKeyBilling, health.Detail);
            Assert.Equal(0, factory.CreateCount);
            await cancellation.CancelAsync();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Rate_limit_rpc_429_reports_rate_limited_health()
    {
        var client = new ScriptedClient(
            new Dictionary<string, string> { ["account/read"] = """{ "account": { "id": "user-1" } }""" },
            new Dictionary<string, CodexRpcException> { ["account/rateLimits/read"] = new(-32000, "GET failed: 429 too many requests") });
        var adapter = new CodexUsageAdapter(new ScriptedClientFactory(client), TimeSpan.FromHours(1));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var events = adapter.WatchAsync(cancellation.Token).GetAsyncEnumerator(cancellation.Token);

        Assert.True(await events.MoveNextAsync());
        var health = Assert.IsType<AdapterHealthChanged>(events.Current);
        Assert.Equal(AdapterHealth.Degraded, health.Health);
        Assert.Equal(CodexHealthDetail.RateLimited, health.Detail);
        await cancellation.CancelAsync();
    }

    [Fact]
    public async Task Auth_change_wakes_a_long_wait_after_earlier_waits_timed_out()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ai-vitals-codex-authwake-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            const string auth = """{"auth_mode":"chatgpt","tokens":{"access_token":"token-1","account_id":"acct-123"}}""";
            var authPath = Path.Combine(root, "auth.json");
            await File.WriteAllTextAsync(authPath, auth);
            var handler = new RateLimitedAfterHandler(successes: 25);
            var backend = new CodexBackendUsageClient(new HttpClient(handler), () => authPath);
            var adapter = new CodexUsageAdapter(
                new ThrowingClientFactory(() => new FileNotFoundException("codex missing")),
                TimeSpan.FromMilliseconds(10),
                backendClient: backend);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var watching = Task.Run(async () =>
            {
                try
                {
                    await foreach (var _ in adapter.WatchAsync(cancellation.Token)) { }
                }
                catch (OperationCanceledException)
                {
                }
            });

            await handler.RateLimited.Task.WaitAsync(cancellation.Token);
            await Task.Delay(250, cancellation.Token);
            await File.WriteAllTextAsync(authPath, auth.Replace("token-1", "token-2"), cancellation.Token);

            await handler.AskedAgain.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellation.Token);
            await cancellation.CancelAsync();
            await watching;
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Answers normally, then asks for an hour of silence, then reports whether anyone called again.</summary>
    private sealed class RateLimitedAfterHandler(int successes) : HttpMessageHandler
    {
        private int _requests;
        public TaskCompletionSource RateLimited { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource AskedAgain { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var number = Interlocked.Increment(ref _requests);
            if (number <= successes)
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
                });

            var response = new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromHours(1));
            if (number == successes + 1) RateLimited.TrySetResult();
            else AskedAgain.TrySetResult();
            return Task.FromResult(response);
        }
    }

    private sealed class ThrowingClientFactory(Func<Exception> exceptionFactory) : ICodexAppServerClientFactory
    {
        public int CreateCount { get; private set; }
        public ICodexAppServerClient Create()
        {
            CreateCount++;
            throw exceptionFactory();
        }
    }

    private sealed class BackendUsageHandler(string responseBody) : HttpMessageHandler
    {
        public string? BearerToken { get; private set; }
        public string? AccountId { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            BearerToken = request.Headers.Authorization?.Parameter;
            AccountId = request.Headers.TryGetValues("ChatGPT-Account-Id", out var values) ? values.Single() : null;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class ScriptedClientFactory(ICodexAppServerClient client) : ICodexAppServerClientFactory
    {
        public ICodexAppServerClient Create() => client;
    }

    private sealed class ScriptedClient(
        IReadOnlyDictionary<string, string> responses,
        IReadOnlyDictionary<string, CodexRpcException>? errors = null) : ICodexAppServerClient
    {
        public int ObservationProducingRequestCount { get; private set; }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<JsonElement> RequestAsync(string method, object? parameters, CancellationToken cancellationToken)
        {
            if (method is "account/rateLimits/read" or "account/usage/read") ObservationProducingRequestCount++;
            if (errors is not null && errors.TryGetValue(method, out var error)) throw error;
            if (!responses.TryGetValue(method, out var json)) throw new CodexRpcException(-32601, "Unexpected method");
            using var document = JsonDocument.Parse(json);
            return Task.FromResult(document.RootElement.Clone());
        }

        public async IAsyncEnumerable<CodexServerNotification> ReadNotificationsAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            yield break;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
