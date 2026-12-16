using System.Collections.Concurrent;
using AIVitals.Adapters.Abstractions;
using AIVitals.Adapters.Antigravity;
using AIVitals.Domain;

namespace AIVitals.AdapterContractTests;

public sealed class AntigravityUsageAdapterTests
{
    private static readonly DateTimeOffset ObservedAt = new(2026, 12, 16, 21, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Full_fixture_maps_primary_third_party_and_custom_windows_while_skipping_disabled()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Antigravity", "usage.full.json"));
        var noisyStdout = $"info: starting agy\n{json.Replace("\r", string.Empty).Replace("\n", string.Empty)}\n";

        var parsed = AntigravityObservationMapper.ParseStdout(noisyStdout, ObservedAt);

        Assert.True(parsed.HasEnvelope);
        Assert.False(parsed.HasEmptyGroups);
        Assert.Equal(5, parsed.Observations.Count);
        Assert.DoesNotContain(parsed.Observations, item => item.Source.Contains("disabled", StringComparison.OrdinalIgnoreCase));

        var gemini5h = Assert.Single(parsed.Observations, item => item.Source == "antigravity:cli:rate-limit:five-hour");
        Assert.Equal(17m, gemini5h.Value);
        Assert.NotNull(gemini5h.Window);

        var geminiWeekly = Assert.Single(parsed.Observations, item => item.Source == "antigravity:cli:rate-limit:seven-day");
        Assert.Equal(4.5m, geminiWeekly.Value);
        Assert.NotNull(geminiWeekly.Window);

        var thirdPartyWeekly = Assert.Single(parsed.Observations, item => item.Source == "antigravity:cli:rate-limit:seven-day-3p");
        Assert.Equal(28m, thirdPartyWeekly.Value);
        Assert.Null(thirdPartyWeekly.Window);

        var thirdParty5h = Assert.Single(parsed.Observations, item => item.Source == "antigravity:cli:rate-limit:five-hour-3p");
        Assert.Equal(40m, thirdParty5h.Value);

        var futurePool = Assert.Single(parsed.Observations, item => item.Source == "antigravity:cli:rate-limit:future-special");
        Assert.Equal(75m, futurePool.Value);

        var repeated = AntigravityObservationMapper.ParseStdout(noisyStdout, ObservedAt.AddMinutes(1));
        Assert.Equal(parsed.Observations.Select(item => item.Id), repeated.Observations.Select(item => item.Id));
    }

    [Theory]
    [InlineData("agy version 1.1.10", false)]
    [InlineData("agy version 1.1.11", true)]
    [InlineData("agy 1.5.22 (abc123)", true)]
    public void Version_parsing_enforces_minimum_supported_version(string versionOutput, bool supported)
    {
        var version = AntigravityExecutableLocator.ParseVersion(versionOutput);
        Assert.Equal(supported, AntigravityExecutableLocator.IsVersionSupported(version));
    }

    [Fact]
    public void Usage_arguments_switch_at_1_5_22()
    {
        Assert.Equal(
            ["-p", "/usage", "--output-format", "json", "--print-timeout", "20s"],
            AntigravityExecutableLocator.BuildUsageArguments(new Version(1, 5, 21)));
        Assert.Equal(
            ["usage", "--output-format", "json"],
            AntigravityExecutableLocator.BuildUsageArguments(new Version(1, 5, 22)));
    }

    [Fact]
    public async Task Absent_credentials_report_unavailable_without_running_agy()
    {
        var runner = new FakeCommandRunner("agy.exe", (_, _) => throw new InvalidOperationException("Must not run agy"));
        var preflight = new FakePreflight(AntigravityCredentialPresence.Absent);
        var adapter = new AntigravityUsageAdapter(runner, preflight, TimeSpan.FromHours(1));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var events = adapter.WatchAsync(cancellation.Token).GetAsyncEnumerator(cancellation.Token);

        Assert.True(await events.MoveNextAsync());
        var health = Assert.IsType<AdapterHealthChanged>(events.Current);
        Assert.Equal(AdapterHealth.Unavailable, health.Health);
        Assert.Equal(AntigravityHealthDetail.CredentialsMissing, health.Detail);
        Assert.Equal(0, runner.Calls);
        await cancellation.CancelAsync();
    }

    [Fact]
    public async Task Billed_model_turn_latches_polling_and_degrades_adapter()
    {
        var runner = new FakeCommandRunner("agy.exe", (args, _) =>
        {
            if (args.Contains("--version"))
                return new AntigravityCommandResult("agy 1.5.22", string.Empty, false);
            return new AntigravityCommandResult("""{"status":"SUCCESS","conversation_id":"conv-1","num_turns":1}""", string.Empty, false);
        });
        var adapter = new AntigravityUsageAdapter(runner, new FakePreflight(AntigravityCredentialPresence.Present), TimeSpan.FromMilliseconds(50));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var events = new ConcurrentQueue<AdapterEvent>();
        var watch = Task.Run(async () =>
        {
            await foreach (var item in adapter.WatchAsync(cancellation.Token))
                events.Enqueue(item);
        }, CancellationToken.None);

        await WaitUntilAsync(
            () => events.Any(item => item is AdapterHealthChanged { Detail: AntigravityHealthDetail.BilledTurnBlocked }),
            cancellation.Token);
        await Task.Delay(150, cancellation.Token);
        Assert.Equal(2, runner.Calls);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watch);
    }

    [Theory]
    [InlineData("AGY_ERROR: {\"status\":\"UNAUTHENTICATED\",\"error_code\":401}", "", AntigravityHealthDetail.CredentialsExpired)]
    [InlineData("AGY_ERROR: {\"status\":\"PERMISSION_DENIED\",\"error_code\":403}", "", AntigravityHealthDetail.NoSubscription)]
    [InlineData("AGY_ERROR: {\"status\":\"RESOURCE_EXHAUSTED\",\"error_code\":429}", "", AntigravityHealthDetail.RateLimited)]
    [InlineData("", "Authentication required. Please visit the URL https://example.com", AntigravityHealthDetail.CredentialsMissing)]
    [InlineData("", "no quota summary is available for this account", AntigravityHealthDetail.NoQuotaSummary)]
    [InlineData("", "Not logged in. Please run agy login", AntigravityHealthDetail.CredentialsMissing)]
    public void Failure_classification_maps_agy_errors_to_stable_codes(string stdout, string stderr, string expectedDetail)
    {
        Assert.Equal(expectedDetail, AntigravityObservationMapper.ClassifyFailure(stdout, stderr));
    }

    [Fact]
    public async Task Successful_cli_run_emits_observations_and_available_health()
    {
        var payload = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Antigravity", "usage.full.json"))
            .Replace("\r", string.Empty).Replace("\n", string.Empty);
        var runner = new FakeCommandRunner("agy.exe", (args, _) =>
            args.Contains("--version")
                ? new AntigravityCommandResult("agy 1.6.0", string.Empty, false)
                : new AntigravityCommandResult(payload, string.Empty, false));
        var adapter = new AntigravityUsageAdapter(runner, new FakePreflight(AntigravityCredentialPresence.Present), TimeSpan.FromHours(1));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var events = new List<AdapterEvent>();

        await foreach (var item in adapter.WatchAsync(cancellation.Token))
        {
            events.Add(item);
            if (item is AdapterHealthChanged { Health: AdapterHealth.Available }) break;
        }

        Assert.Equal(5, events.OfType<ObservationReceived>().Count());
        Assert.Contains(events, item => item is AdapterHealthChanged { Health: AdapterHealth.Available, Detail: null });
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (!condition()) await Task.Delay(10, cancellationToken);
    }

    private sealed class FakePreflight(AntigravityCredentialPresence presence) : IAntigravityCredentialPreflight
    {
        public string? WatchDirectory => null;
        public AntigravityCredentialPresence Check() => presence;
    }

    private sealed class FakeCommandRunner(
        string? executablePath,
        Func<IReadOnlyList<string>, CancellationToken, AntigravityCommandResult> handler) : IAntigravityCommandRunner
    {
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);
        public string? ResolveExecutable() => executablePath;

        public Task<AntigravityCommandResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(handler(arguments, cancellationToken));
        }
    }
}
