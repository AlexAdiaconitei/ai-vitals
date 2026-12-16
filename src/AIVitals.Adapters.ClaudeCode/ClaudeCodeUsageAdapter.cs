using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using AIVitals.Adapters.Abstractions;
using AIVitals.Domain;

namespace AIVitals.Adapters.ClaudeCode;

public sealed class ClaudeCodeUsageAdapter : IUsageAdapter
{
    private const int ConcurrentBridgeListeners = 4;
    private const decimal SessionActivityResolutionMilliseconds = 60_000m;
    private static readonly TimeSpan CredentialsSettleDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BridgeRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DefaultOAuthPollInterval = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan MaxFailureBackoff = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan BaseFailureBackoff = TimeSpan.FromSeconds(30);
    private readonly TimeProvider _timeProvider;
    private readonly byte[] _sessionPseudonymKey;
    private readonly string _pipeName;
    private readonly ClaudeCodeOAuthUsageClient _oauthClient;
    private readonly HttpClient? _ownedHttpClient;
    private readonly TimeSpan _oauthPollInterval;
    private readonly object _healthLock = new();
    private readonly object _streamLock = new();
    private readonly Dictionary<string, Guid> _lastStatuslineQuotaByStream = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, decimal> _lastSessionActivityByStream = new(StringComparer.OrdinalIgnoreCase);
    private AdapterHealth? _bridgeHealth;
    private string? _bridgeDetail;
    private AdapterHealth? _oauthHealth;
    private string? _oauthDetail;
    private bool _oauthSoftFailure;
    private AdapterHealth? _publishedHealth;
    private string? _publishedDetail;

    public ClaudeCodeUsageAdapter(
        TimeProvider? timeProvider = null,
        byte[]? sessionPseudonymKey = null,
        string? pipeName = null,
        HttpClient? httpClient = null,
        string? credentialsPath = null,
        TimeSpan? oauthPollInterval = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _sessionPseudonymKey = sessionPseudonymKey ?? ClaudeCodeSessionKeyStore.LoadOrCreate();
        _pipeName = pipeName ?? ClaudeCodeBridgeProtocol.PipeName;
        if (_sessionPseudonymKey.Length < 32)
            throw new ArgumentException("The session pseudonym key must contain at least 32 bytes.", nameof(sessionPseudonymKey));

        var resolvedCredentialsPath = credentialsPath ?? ClaudeCodeOAuthUsageClient.DefaultCredentialsPath();
        var client = httpClient ?? (_ownedHttpClient = ClaudeCodeOAuthUsageClient.CreateDefaultHttpClient(resolvedCredentialsPath));
        _oauthClient = new ClaudeCodeOAuthUsageClient(
            client,
            resolvedCredentialsPath,
            _sessionPseudonymKey,
            credentialsPath is null ? Environment.GetEnvironmentVariable : null);
        _oauthPollInterval = oauthPollInterval ?? DefaultOAuthPollInterval;
    }

    public AdapterDescriptor Descriptor { get; } = new(
        "claude-code",
        "Claude Code",
        new HashSet<UsageCapability>
        {
            UsageCapability.QuotaWindow,
            UsageCapability.TokenActivity,
            UsageCapability.SessionActivity,
            UsageCapability.Cost,
            UsageCapability.Health
        },
        new FreshnessPolicy(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5)));

    public async IAsyncEnumerable<AdapterEvent> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateUnbounded<AdapterEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
        var producer = RunProducersAsync(channel.Writer, cancellationToken);

        await foreach (var adapterEvent in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            yield return adapterEvent;

        await producer.ConfigureAwait(false);
    }

    private async Task RunProducersAsync(ChannelWriter<AdapterEvent> output, CancellationToken cancellationToken)
    {
        try
        {
            await SetBridgeHealthAsync(
                output,
                AdapterHealth.Unavailable,
                ClaudeCodeHealthDetail.WaitingForActivity,
                cancellationToken).ConfigureAwait(false);

            var producers = Enumerable
                .Range(0, ConcurrentBridgeListeners)
                .Select(_ => RunServerAsync(output, cancellationToken))
                .Append(RunOAuthPollingAsync(output, cancellationToken));
            await Task.WhenAll(producers).ConfigureAwait(false);
        }
        finally
        {
            _ownedHttpClient?.Dispose();
            output.TryComplete();
        }
    }

    private async Task RunServerAsync(ChannelWriter<AdapterEvent> output, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await AcceptPayloadAsync(output, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    await SetBridgeHealthAsync(
                        output,
                        AdapterHealth.Degraded,
                        ClaudeCodeHealthDetail.BridgeUnreadable,
                        cancellationToken).ConfigureAwait(false);
                    await Task.Delay(BridgeRetryDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task AcceptPayloadAsync(ChannelWriter<AdapterEvent> output, CancellationToken cancellationToken)
    {
        await using var pipe = new NamedPipeServerStream(
            _pipeName,
            PipeDirection.In,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            using var document = await ReadPayloadAsync(pipe, cancellationToken).ConfigureAwait(false);
            var observations = ClaudeCodeObservationMapper.Map(
                document.RootElement,
                _timeProvider.GetUtcNow(),
                _sessionPseudonymKey);
            foreach (var observation in observations)
            {
                if (ShouldEmitStatuslineObservation(observation))
                    await output.WriteAsync(new ObservationReceived(observation), cancellationToken).ConfigureAwait(false);
            }

            await SetBridgeHealthAsync(
                output,
                observations.Count > 0 ? AdapterHealth.Available : AdapterHealth.Degraded,
                observations.Count > 0 ? null : ClaudeCodeHealthDetail.PayloadWithoutMetrics,
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or EndOfStreamException)
        {
            await SetBridgeHealthAsync(
                output,
                AdapterHealth.Degraded,
                ClaudeCodeHealthDetail.PayloadUnsupported,
                cancellationToken).ConfigureAwait(false);
        }
    }

    private bool ShouldEmitStatuslineObservation(UsageObservation observation)
    {
        var streamIdentity = $"{observation.Source}|{observation.AnonymousSessionId}";
        lock (_streamLock)
        {
            switch (observation.Capability)
            {
                case UsageCapability.QuotaWindow:
                    if (_lastStatuslineQuotaByStream.TryGetValue(streamIdentity, out var previousId) &&
                        previousId == observation.Id)
                        return false;
                    _lastStatuslineQuotaByStream[streamIdentity] = observation.Id;
                    return true;

                case UsageCapability.SessionActivity when observation.Value is { } value:
                    if (_lastSessionActivityByStream.TryGetValue(streamIdentity, out var previousValue) &&
                        Math.Abs(value - previousValue) < SessionActivityResolutionMilliseconds)
                        return false;
                    _lastSessionActivityByStream[streamIdentity] = value;
                    return true;

                default:
                    return true;
            }
        }
    }

    private async Task RunOAuthPollingAsync(ChannelWriter<AdapterEvent> output, CancellationToken cancellationToken)
    {
        try
        {
            using var credentialsChanged = new SemaphoreSlim(0, 1);
            using var watcher = TryWatchCredentials(credentialsChanged);
            var failureStreak = 0;

            var nextChange = credentialsChanged.WaitAsync(cancellationToken);
            while (!cancellationToken.IsCancellationRequested)
            {
                var outcome = await PollAccountUsageAsync(output, cancellationToken).ConfigureAwait(false);
                var delay = ComputeNextPollDelay(outcome, ref failureStreak);
                using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var nextTick = Task.Delay(delay, _timeProvider, delayCancellation.Token);

                var completed = await Task.WhenAny(nextTick, nextChange).ConfigureAwait(false);
                if (completed == nextChange)
                {
                    await delayCancellation.CancelAsync().ConfigureAwait(false);
                    try { await nextTick.ConfigureAwait(false); } catch (OperationCanceledException) { }
                    await nextChange.ConfigureAwait(false);
                    await Task.Delay(CredentialsSettleDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
                    while (credentialsChanged.Wait(0, CancellationToken.None))
                    {
                    }

                    failureStreak = 0;
                    nextChange = credentialsChanged.WaitAsync(cancellationToken);
                    continue;
                }

                await nextTick.ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private TimeSpan ComputeNextPollDelay(ClaudeCodeOAuthUsageResult result, ref int failureStreak)
    {
        switch (result.Status)
        {
            case ClaudeCodeOAuthUsageStatus.Succeeded:
            case ClaudeCodeOAuthUsageStatus.NotConfigured:
            case ClaudeCodeOAuthUsageStatus.Expired:
            case ClaudeCodeOAuthUsageStatus.MissingScope:
                failureStreak = 0;
                return _oauthPollInterval;

            case ClaudeCodeOAuthUsageStatus.RateLimited:
                failureStreak++;
                if (result.RetryAtUtc is { } retryAt)
                {
                    var retryDelay = retryAt - _timeProvider.GetUtcNow();
                    if (retryDelay > _oauthPollInterval) return retryDelay;
                }
                return ComputeBackoff(failureStreak);

            default:
                failureStreak++;
                return ComputeBackoff(failureStreak);
        }
    }

    private TimeSpan ComputeBackoff(int failureStreak)
    {
        var baseDelay = _oauthPollInterval < BaseFailureBackoff ? _oauthPollInterval : BaseFailureBackoff;
        var exponent = Math.Min(failureStreak - 1, 6);
        var multiplier = 1 << exponent;
        var scaled = TimeSpan.FromTicks(baseDelay.Ticks * multiplier);
        var cap = _oauthPollInterval > MaxFailureBackoff ? _oauthPollInterval : MaxFailureBackoff;
        return scaled > cap ? cap : scaled;
    }

    private async Task<ClaudeCodeOAuthUsageResult> PollAccountUsageAsync(
        ChannelWriter<AdapterEvent> output,
        CancellationToken cancellationToken)
    {
        var result = await _oauthClient.TryGetUsageAsync(
            _timeProvider.GetUtcNow(),
            cancellationToken).ConfigureAwait(false);
        switch (result.Status)
        {
            case ClaudeCodeOAuthUsageStatus.Succeeded:
                foreach (var observation in result.Observations)
                    await output.WriteAsync(new ObservationReceived(observation), cancellationToken).ConfigureAwait(false);
                await SetOAuthHealthAsync(output, AdapterHealth.Available, null, softFailure: false, cancellationToken).ConfigureAwait(false);
                break;

            case ClaudeCodeOAuthUsageStatus.RateLimited:
            case ClaudeCodeOAuthUsageStatus.MissingScope:
                await SetOAuthHealthAsync(output, AdapterHealth.Degraded, result.Detail, softFailure: true, cancellationToken).ConfigureAwait(false);
                break;

            case ClaudeCodeOAuthUsageStatus.Failed:
            case ClaudeCodeOAuthUsageStatus.Expired:
                await SetOAuthHealthAsync(output, AdapterHealth.Degraded, result.Detail, softFailure: false, cancellationToken).ConfigureAwait(false);
                break;

            case ClaudeCodeOAuthUsageStatus.NotConfigured:
                await SetOAuthHealthAsync(output, AdapterHealth.Unavailable, result.Detail, softFailure: false, cancellationToken).ConfigureAwait(false);
                break;
        }

        return result;
    }

    private FileSystemWatcher? TryWatchCredentials(SemaphoreSlim credentialsChanged)
    {
        var directory = Path.GetDirectoryName(_oauthClient.CredentialsPath);
        var fileName = Path.GetFileName(_oauthClient.CredentialsPath);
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

    private Task SetBridgeHealthAsync(
        ChannelWriter<AdapterEvent> output,
        AdapterHealth health,
        string? detail,
        CancellationToken cancellationToken)
    {
        lock (_healthLock)
        {
            _bridgeHealth = health;
            _bridgeDetail = detail;
        }
        return PublishHealthAsync(output, cancellationToken);
    }

    private Task SetOAuthHealthAsync(
        ChannelWriter<AdapterEvent> output,
        AdapterHealth health,
        string? detail,
        bool softFailure,
        CancellationToken cancellationToken)
    {
        lock (_healthLock)
        {
            _oauthHealth = health;
            _oauthDetail = detail;
            _oauthSoftFailure = softFailure;
        }
        return PublishHealthAsync(output, cancellationToken);
    }

    private async Task PublishHealthAsync(ChannelWriter<AdapterEvent> output, CancellationToken cancellationToken)
    {
        AdapterHealth health;
        string? detail;
        lock (_healthLock)
        {
            if (_bridgeHealth is null && _oauthHealth is null) return;

            var hardOAuthDegraded = _oauthHealth == AdapterHealth.Degraded &&
                                    !(_oauthSoftFailure && _bridgeHealth == AdapterHealth.Available);

            if (_bridgeHealth == AdapterHealth.Degraded || hardOAuthDegraded)
            {
                health = AdapterHealth.Degraded;
                detail = _bridgeHealth == AdapterHealth.Degraded ? _bridgeDetail : _oauthDetail;
            }
            else if (_bridgeHealth == AdapterHealth.Available || _oauthHealth == AdapterHealth.Available)
            {
                health = AdapterHealth.Available;
                detail = null;
            }
            else
            {
                health = AdapterHealth.Unavailable;
                detail = _oauthDetail ?? _bridgeDetail;
            }

            if (_publishedHealth == health && _publishedDetail == detail) return;
            _publishedHealth = health;
            _publishedDetail = detail;
        }

        await output.WriteAsync(
            new AdapterHealthChanged(Descriptor.Id, health, _timeProvider.GetUtcNow(), detail),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<JsonDocument> ReadPayloadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var lengthBytes = new byte[sizeof(int)];
        await ReadExactlyAsync(stream, lengthBytes, cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(lengthBytes);
        if (length is <= 0 or > ClaudeCodeBridgeProtocol.MaximumPayloadBytes)
            throw new InvalidDataException("Invalid Claude Code payload size.");

        var payload = new byte[length];
        await ReadExactlyAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        return JsonDocument.Parse(payload);
    }

    private static async Task ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset), cancellationToken).ConfigureAwait(false);
            if (read == 0) throw new EndOfStreamException();
            offset += read;
        }
    }
}
