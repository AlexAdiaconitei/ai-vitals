using System.Runtime.CompilerServices;
using System.Threading.Channels;
using AIVitals.Adapters.Abstractions;
using AIVitals.Domain;

namespace AIVitals.Adapters.Gemini;

public sealed class GeminiUsageAdapter : IUsageAdapter
{
    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan BaseFailureBackoff = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxFailureBackoff = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan CredentialsSettleDelay = TimeSpan.FromSeconds(1);
    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly GeminiUsageClient _usageClient;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _pollInterval;
    private AdapterHealth? _lastHealth;
    private string? _lastDetail;
    private int _failureStreak;

    public GeminiUsageAdapter(
        TimeProvider? timeProvider = null,
        HttpClient? httpClient = null,
        string? credentialsPath = null,
        TimeSpan? pollInterval = null)
        : this(
            new GeminiUsageClient(
                httpClient ?? SharedHttpClient,
                new GeminiOAuthCredentialStore(credentialsPath),
                new GeminiCliOAuthExtractor(timeProvider)),
            pollInterval,
            timeProvider)
    {
    }

    internal GeminiUsageAdapter(
        GeminiUsageClient usageClient,
        TimeSpan? pollInterval = null,
        TimeProvider? timeProvider = null)
    {
        _usageClient = usageClient;
        _pollInterval = pollInterval ?? DefaultPollInterval;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public AdapterDescriptor Descriptor { get; } = new(
        "gemini",
        "Gemini",
        new HashSet<UsageCapability>
        {
            UsageCapability.QuotaWindow,
            UsageCapability.Health
        },
        new FreshnessPolicy(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5)));

    public async IAsyncEnumerable<AdapterEvent> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateUnbounded<AdapterEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true
        });
        var producer = RunAsync(channel.Writer, cancellationToken);

        await foreach (var adapterEvent in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            yield return adapterEvent;

        await producer.ConfigureAwait(false);
    }

    private async Task RunAsync(ChannelWriter<AdapterEvent> output, CancellationToken cancellationToken)
    {
        try
        {
            using var credentialsChanged = new SemaphoreSlim(0, 1);
            using var watcher = TryWatchCredentials(credentialsChanged);
            var nextChange = credentialsChanged.WaitAsync(cancellationToken);

            while (!cancellationToken.IsCancellationRequested)
            {
                var delay = await PollOnceAsync(output, cancellationToken).ConfigureAwait(false);
                using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var nextTick = Task.Delay(delay, _timeProvider, delayCancellation.Token);

                var completed = await Task.WhenAny(nextTick, nextChange).ConfigureAwait(false);
                if (completed == nextChange)
                {
                    await delayCancellation.CancelAsync().ConfigureAwait(false);
                    try { await nextTick.ConfigureAwait(false); } catch (OperationCanceledException) { }
                    await nextChange.ConfigureAwait(false);
                    await Task.Delay(CredentialsSettleDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
                    while (credentialsChanged.Wait(0, CancellationToken.None)) { }
                    _failureStreak = 0;
                    nextChange = credentialsChanged.WaitAsync(cancellationToken);
                    continue;
                }

                await nextTick.ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            output.TryComplete();
        }
    }

    private async Task<TimeSpan> PollOnceAsync(ChannelWriter<AdapterEvent> output, CancellationToken cancellationToken)
    {
        var result = await _usageClient.TryGetUsageAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        switch (result.Status)
        {
            case GeminiUsageFetchStatus.Succeeded:
                _failureStreak = 0;
                foreach (var observation in result.Observations)
                    await output.WriteAsync(new ObservationReceived(observation), cancellationToken).ConfigureAwait(false);
                await WriteHealthAsync(
                    output,
                    result.Observations.Count > 0 ? AdapterHealth.Available : AdapterHealth.Degraded,
                    result.Detail,
                    cancellationToken).ConfigureAwait(false);
                return _pollInterval;

            case GeminiUsageFetchStatus.NotConfigured:
                _failureStreak = 0;
                await WriteHealthAsync(output, AdapterHealth.Unavailable, result.Detail, cancellationToken).ConfigureAwait(false);
                return _pollInterval;

            case GeminiUsageFetchStatus.Expired:
                _failureStreak = 0;
                await WriteHealthAsync(output, AdapterHealth.Degraded, result.Detail, cancellationToken).ConfigureAwait(false);
                return _pollInterval;

            case GeminiUsageFetchStatus.RateLimited:
                _failureStreak++;
                await WriteHealthAsync(output, AdapterHealth.Degraded, result.Detail, cancellationToken).ConfigureAwait(false);
                if (result.RetryAtUtc is { } retryAt)
                {
                    var retryDelay = retryAt - _timeProvider.GetUtcNow();
                    if (retryDelay > _pollInterval) return retryDelay;
                }
                return ComputeBackoff(_failureStreak);

            default:
                _failureStreak++;
                await WriteHealthAsync(output, AdapterHealth.Degraded, result.Detail, cancellationToken).ConfigureAwait(false);
                return ComputeBackoff(_failureStreak);
        }
    }

    private TimeSpan ComputeBackoff(int failureStreak)
    {
        var baseDelay = _pollInterval < BaseFailureBackoff ? _pollInterval : BaseFailureBackoff;
        var exponent = Math.Min(Math.Max(0, failureStreak - 1), 6);
        var scaled = TimeSpan.FromTicks(baseDelay.Ticks * (1L << exponent));
        var cap = _pollInterval > MaxFailureBackoff ? _pollInterval : MaxFailureBackoff;
        return scaled > cap ? cap : scaled;
    }

    private FileSystemWatcher? TryWatchCredentials(SemaphoreSlim credentialsChanged)
    {
        var directory = Path.GetDirectoryName(_usageClient.PrimaryCredentialsPath);
        var fileName = Path.GetFileName(_usageClient.PrimaryCredentialsPath);
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(fileName) || !Directory.Exists(directory))
            return null;

        void Signal(object? sender, FileSystemEventArgs eventArgs)
        {
            try
            {
                if (credentialsChanged.CurrentCount == 0) credentialsChanged.Release();
            }
            catch (Exception exception) when (exception is SemaphoreFullException or ObjectDisposedException)
            {
            }
        }

        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(directory, fileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
            };
            watcher.Changed += Signal;
            watcher.Created += Signal;
            watcher.Renamed += Signal;
            watcher.Deleted += Signal;
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            watcher?.Dispose();
            return null;
        }
    }

    private async Task WriteHealthAsync(
        ChannelWriter<AdapterEvent> output,
        AdapterHealth health,
        string? detail,
        CancellationToken cancellationToken)
    {
        if (_lastHealth == health && _lastDetail == detail) return;
        _lastHealth = health;
        _lastDetail = detail;
        await output.WriteAsync(
            new AdapterHealthChanged(Descriptor.Id, health, _timeProvider.GetUtcNow(), detail),
            cancellationToken).ConfigureAwait(false);
    }
}
