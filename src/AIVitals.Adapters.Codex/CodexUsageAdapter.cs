using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using AIVitals.Adapters.Abstractions;
using AIVitals.Domain;

namespace AIVitals.Adapters.Codex;

public sealed class CodexUsageAdapter : IUsageAdapter
{
    private const int RpcAuthStrikeLimit = 3;
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan BaseFailureBackoff = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MaxFailureBackoff = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AuthSettleDelay = TimeSpan.FromSeconds(1);
    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly ICodexAppServerClientFactory _clientFactory;
    private readonly CodexBackendUsageClient? _backendClient;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _pollInterval;
    private AdapterHealth? _lastHealth;
    private string? _lastDetail;
    private int _rpcAuthStrikes;
    private int _failureStreak;

    public CodexUsageAdapter(
        string? executablePath = null,
        TimeSpan? pollInterval = null,
        TimeProvider? timeProvider = null,
        HttpClient? httpClient = null)
        : this(
            new CodexAppServerClientFactory(executablePath, ResolvePrimaryCodexHome(), readOnly: true),
            new CodexBackendUsageClient(httpClient ?? SharedHttpClient),
            pollInterval,
            timeProvider)
    {
    }

    internal CodexUsageAdapter(
        ICodexAppServerClientFactory clientFactory,
        TimeSpan? pollInterval = null,
        TimeProvider? timeProvider = null,
        CodexBackendUsageClient? backendClient = null)
        : this(clientFactory, backendClient, pollInterval, timeProvider)
    {
    }

    private CodexUsageAdapter(
        ICodexAppServerClientFactory clientFactory,
        CodexBackendUsageClient? backendClient,
        TimeSpan? pollInterval,
        TimeProvider? timeProvider)
    {
        _clientFactory = clientFactory;
        _backendClient = backendClient;
        _pollInterval = pollInterval ?? TimeSpan.FromMinutes(2);
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public AdapterDescriptor Descriptor { get; } = new(
        "codex",
        "Codex",
        new HashSet<UsageCapability>
        {
            UsageCapability.QuotaWindow,
            UsageCapability.TokenActivity,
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
            using var authChanged = new SemaphoreSlim(0, 1);
            using var authWatcher = TryWatchAuthFile(authChanged);
            _failureStreak = 0;

            while (!cancellationToken.IsCancellationRequested)
            {
                if (_backendClient is not null)
                {
                    var auth = _backendClient.InspectAuth();
                    if (auth.Kind == CodexAuthKind.ApiKey)
                    {
                        await WriteHealthAsync(output, AdapterHealth.Unavailable, CodexHealthDetail.ApiKeyBilling, cancellationToken)
                            .ConfigureAwait(false);
                        await WaitForNextAttemptAsync(_pollInterval, authChanged, cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                }

                try
                {
                    await using var client = _clientFactory.Create();
                    using (var startCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        startCancellation.CancelAfter(StartTimeout);
                        await client.StartAsync(startCancellation.Token).ConfigureAwait(false);
                    }

                    _failureStreak = 0;
                    await RunSessionAsync(client, output, authChanged, cancellationToken).ConfigureAwait(false);
                }
                catch (FileNotFoundException)
                {
                    var delay = await TryFallbackBackendAsync(output, CodexHealthDetail.CliMissing, cancellationToken)
                        .ConfigureAwait(false);
                    await WaitForNextAttemptAsync(delay, authChanged, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception)
                {
                    var delay = await TryFallbackBackendAsync(output, CodexHealthDetail.ServerUnreachable, cancellationToken)
                        .ConfigureAwait(false);
                    await WaitForNextAttemptAsync(delay, authChanged, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            output.TryComplete();
        }
    }

    private async Task<TimeSpan> TryFallbackBackendAsync(
        ChannelWriter<AdapterEvent> output,
        string fallbackDetail,
        CancellationToken cancellationToken)
    {
        if (_backendClient is null)
        {
            _failureStreak++;
            await WriteHealthAsync(
                    output,
                    fallbackDetail == CodexHealthDetail.CliMissing ? AdapterHealth.Unavailable : AdapterHealth.Degraded,
                    fallbackDetail,
                    cancellationToken)
                .ConfigureAwait(false);
            return fallbackDetail == CodexHealthDetail.CliMissing
                ? TimeSpan.FromMinutes(2)
                : ComputeBackoff(_failureStreak);
        }

        var result = await _backendClient.TryGetUsageAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        switch (result.Status)
        {
            case CodexBackendUsageStatus.Succeeded:
                _failureStreak = 0;
                await WriteObservationsAsync(output, result.Observations, cancellationToken).ConfigureAwait(false);
                await WriteHealthAsync(
                        output,
                        result.Observations.Count > 0 ? AdapterHealth.Available : AdapterHealth.Degraded,
                        result.Detail,
                        cancellationToken)
                    .ConfigureAwait(false);
                return _pollInterval;

            case CodexBackendUsageStatus.MissingCredentials:
                _failureStreak = 0;
                var detail = fallbackDetail == CodexHealthDetail.CliMissing
                    ? CodexHealthDetail.CliMissing
                    : CodexHealthDetail.NotSignedIn;
                await WriteHealthAsync(output, AdapterHealth.Unavailable, detail, cancellationToken).ConfigureAwait(false);
                return _pollInterval;

            case CodexBackendUsageStatus.ApiKeyBilling:
                _failureStreak = 0;
                await WriteHealthAsync(output, AdapterHealth.Unavailable, CodexHealthDetail.ApiKeyBilling, cancellationToken).ConfigureAwait(false);
                return _pollInterval;

            case CodexBackendUsageStatus.Expired:
                _failureStreak = 0;
                await WriteHealthAsync(output, AdapterHealth.Degraded, CodexHealthDetail.CredentialsExpired, cancellationToken).ConfigureAwait(false);
                return _pollInterval;

            case CodexBackendUsageStatus.RateLimited:
                _failureStreak++;
                await WriteHealthAsync(output, AdapterHealth.Degraded, CodexHealthDetail.RateLimited, cancellationToken).ConfigureAwait(false);
                if (result.RetryAtUtc is { } retryAt)
                {
                    var retryDelay = retryAt - _timeProvider.GetUtcNow();
                    if (retryDelay > _pollInterval) return retryDelay;
                }
                return ComputeBackoff(_failureStreak);

            default:
                _failureStreak++;
                await WriteHealthAsync(output, AdapterHealth.Degraded, fallbackDetail, cancellationToken).ConfigureAwait(false);
                return ComputeBackoff(_failureStreak);
        }
    }

    private async Task RunSessionAsync(
        ICodexAppServerClient client,
        ChannelWriter<AdapterEvent> output,
        SemaphoreSlim authChanged,
        CancellationToken cancellationToken)
    {
        var nextDelay = await RefreshAsync(client, output, cancellationToken).ConfigureAwait(false);
        await using var notifications = client.ReadNotificationsAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        var notificationTask = notifications.MoveNextAsync().AsTask();
        // A waiter left behind when this session ends would swallow the next auth change.
        using var authWaitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var releaseAuthWaiter = new CancelOnDispose(authWaitCancellation);
        var authChangeTask = authChanged.WaitAsync(authWaitCancellation.Token);

        while (!cancellationToken.IsCancellationRequested)
        {
            using var pollCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var pollTask = Task.Delay(nextDelay, _timeProvider, pollCancellation.Token);

            var completed = await Task.WhenAny(notificationTask, pollTask, authChangeTask).ConfigureAwait(false);
            if (completed == authChangeTask)
            {
                await pollCancellation.CancelAsync().ConfigureAwait(false);
                try { await pollTask.ConfigureAwait(false); } catch (OperationCanceledException) { }
                await authChangeTask.ConfigureAwait(false);
                await Task.Delay(AuthSettleDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
                while (authChanged.Wait(0, CancellationToken.None)) { }
                _rpcAuthStrikes = 0;
                _backendClient?.ResetAuthStrikes();
                _failureStreak = 0;
                authChangeTask = authChanged.WaitAsync(authWaitCancellation.Token);
                nextDelay = await RefreshAsync(client, output, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (completed == pollTask)
            {
                await pollTask.ConfigureAwait(false);
                nextDelay = await RefreshAsync(client, output, cancellationToken).ConfigureAwait(false);
                continue;
            }

            await pollCancellation.CancelAsync().ConfigureAwait(false);
            try { await pollTask.ConfigureAwait(false); } catch (OperationCanceledException) { }

            if (!await notificationTask.ConfigureAwait(false))
                throw new EndOfStreamException("Codex app-server notification stream ended.");

            var notification = notifications.Current;
            if (notification.Method == "account/rateLimits/updated")
            {
                await WriteObservationsAsync(
                    output,
                    CodexObservationMapper.MapRateLimitsNotification(notification.Params, _timeProvider.GetUtcNow()),
                    cancellationToken).ConfigureAwait(false);
            }
            else if (notification.Method == "account/updated")
            {
                _rpcAuthStrikes = 0;
                _backendClient?.ResetAuthStrikes();
                _failureStreak = 0;
                nextDelay = await RefreshAsync(client, output, cancellationToken).ConfigureAwait(false);
            }

            notificationTask = notifications.MoveNextAsync().AsTask();
        }
    }

    private async Task<TimeSpan> RefreshAsync(
        ICodexAppServerClient client,
        ChannelWriter<AdapterEvent> output,
        CancellationToken cancellationToken)
    {
        if (_rpcAuthStrikes >= RpcAuthStrikeLimit)
            return _pollInterval;

        var account = await RequestWithTimeoutAsync(
            client,
            "account/read",
            new { refreshToken = false },
            cancellationToken).ConfigureAwait(false);

        if (!CodexObservationMapper.HasAccount(account))
        {
            _failureStreak = 0;
            await WriteHealthAsync(output, AdapterHealth.Unavailable, CodexHealthDetail.NotSignedIn, cancellationToken)
                .ConfigureAwait(false);
            return _pollInterval;
        }

        JsonElement limits;
        try
        {
            limits = await RequestWithTimeoutAsync(client, "account/rateLimits/read", null, cancellationToken).ConfigureAwait(false);
        }
        catch (CodexRpcException rpc)
        {
            return await HandleRateLimitRpcErrorAsync(rpc, output, cancellationToken).ConfigureAwait(false);
        }

        _rpcAuthStrikes = 0;
        _failureStreak = 0;

        var now = _timeProvider.GetUtcNow();
        try
        {
            var usage = await RequestWithTimeoutAsync(client, "account/usage/read", null, cancellationToken).ConfigureAwait(false);
            await WriteObservationsAsync(output, CodexObservationMapper.MapTokenUsage(usage, now), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (CodexRpcException)
        {
        }

        var observations = CodexObservationMapper.MapRateLimits(limits, now);
        await WriteObservationsAsync(output, observations, cancellationToken).ConfigureAwait(false);
        await WriteHealthAsync(
            output,
            observations.Count > 0 ? AdapterHealth.Available : AdapterHealth.Degraded,
            observations.Count > 0 ? null : CodexHealthDetail.NoQuotaWindows,
            cancellationToken).ConfigureAwait(false);
        return _pollInterval;
    }

    private async Task<TimeSpan> HandleRateLimitRpcErrorAsync(
        CodexRpcException rpc,
        ChannelWriter<AdapterEvent> output,
        CancellationToken cancellationToken)
    {
        var message = rpc.Message ?? string.Empty;
        if (message.Contains("chatgpt authentication required", StringComparison.OrdinalIgnoreCase))
        {
            var auth = _backendClient?.InspectAuth();
            if (auth is { Kind: CodexAuthKind.ChatGptOAuth })
            {
                _rpcAuthStrikes++;
                await WriteHealthAsync(output, AdapterHealth.Degraded, CodexHealthDetail.CredentialsExpired, cancellationToken)
                    .ConfigureAwait(false);
                return _pollInterval;
            }

            _failureStreak = 0;
            await WriteHealthAsync(output, AdapterHealth.Unavailable, CodexHealthDetail.ApiKeyBilling, cancellationToken)
                .ConfigureAwait(false);
            return _pollInterval;
        }

        if (message.Contains("429", StringComparison.Ordinal) ||
            message.Contains("too many requests", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            _failureStreak++;
            await WriteHealthAsync(output, AdapterHealth.Degraded, CodexHealthDetail.RateLimited, cancellationToken)
                .ConfigureAwait(false);
            return ComputeBackoff(_failureStreak);
        }

        if (message.Contains("401", StringComparison.Ordinal) ||
            message.Contains("403", StringComparison.Ordinal) ||
            message.Contains("unauthorized", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("token expired", StringComparison.OrdinalIgnoreCase))
        {
            _rpcAuthStrikes++;
            await WriteHealthAsync(output, AdapterHealth.Degraded, CodexHealthDetail.CredentialsExpired, cancellationToken)
                .ConfigureAwait(false);
            return _pollInterval;
        }

        if (message.Contains("500", StringComparison.Ordinal) ||
            message.Contains("502", StringComparison.Ordinal) ||
            message.Contains("503", StringComparison.Ordinal) ||
            message.Contains("504", StringComparison.Ordinal) ||
            message.Contains("error sending request", StringComparison.OrdinalIgnoreCase))
        {
            _failureStreak++;
            await WriteHealthAsync(output, AdapterHealth.Degraded, CodexHealthDetail.ServerUnreachable, cancellationToken)
                .ConfigureAwait(false);
            return ComputeBackoff(_failureStreak);
        }

        _failureStreak = 0;
        await WriteHealthAsync(output, AdapterHealth.Unavailable, CodexHealthDetail.ApiKeyBilling, cancellationToken)
            .ConfigureAwait(false);
        return _pollInterval;
    }

    private async Task<JsonElement> RequestWithTimeoutAsync(
        ICodexAppServerClient client,
        string method,
        object? parameters,
        CancellationToken cancellationToken)
    {
        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCancellation.CancelAfter(RequestTimeout);
        return await client.RequestAsync(method, parameters, timeoutCancellation.Token).ConfigureAwait(false);
    }

    private TimeSpan ComputeBackoff(int failureStreak)
    {
        var baseDelay = _pollInterval < BaseFailureBackoff ? _pollInterval : BaseFailureBackoff;
        var exponent = Math.Min(Math.Max(0, failureStreak - 1), 6);
        var scaled = TimeSpan.FromTicks(baseDelay.Ticks * (1L << exponent));
        var cap = _pollInterval > MaxFailureBackoff ? _pollInterval : MaxFailureBackoff;
        return scaled > cap ? cap : scaled;
    }

    private async Task WaitForNextAttemptAsync(
        TimeSpan delay,
        SemaphoreSlim authChanged,
        CancellationToken cancellationToken)
    {
        using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var delayTask = Task.Delay(delay, _timeProvider, delayCancellation.Token);
        using var authCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var authTask = authChanged.WaitAsync(authCancellation.Token);
        var completed = await Task.WhenAny(delayTask, authTask).ConfigureAwait(false);
        if (completed == authTask)
        {
            await delayCancellation.CancelAsync().ConfigureAwait(false);
            try { await delayTask.ConfigureAwait(false); } catch (OperationCanceledException) { }
            await authTask.ConfigureAwait(false);
            await Task.Delay(AuthSettleDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
            while (authChanged.Wait(0, CancellationToken.None)) { }
            _rpcAuthStrikes = 0;
            _backendClient?.ResetAuthStrikes();
            return;
        }

        // An abandoned waiter stays queued and would swallow the next auth change.
        await authCancellation.CancelAsync().ConfigureAwait(false);
        await delayTask.ConfigureAwait(false);
    }

    private sealed class CancelOnDispose(CancellationTokenSource source) : IDisposable
    {
        public void Dispose() => source.Cancel();
    }

    private FileSystemWatcher? TryWatchAuthFile(SemaphoreSlim authChanged)
    {
        var authPath = _backendClient?.CurrentAuthPath;
        var directory = Path.GetDirectoryName(authPath);
        var fileName = Path.GetFileName(authPath);
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(fileName) || !Directory.Exists(directory))
            return null;

        void Signal(object? sender, FileSystemEventArgs eventArgs)
        {
            try
            {
                if (authChanged.CurrentCount == 0) authChanged.Release();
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

    private static string ResolvePrimaryCodexHome()
    {
        foreach (var home in CodexHome.ResumeDirectories())
        {
            if (File.Exists(Path.Combine(home, "auth.json")))
                return home;
        }

        return CodexHome.Directory;
    }

    private async Task WriteObservationsAsync(
        ChannelWriter<AdapterEvent> output,
        IReadOnlyList<UsageObservation> observations,
        CancellationToken cancellationToken)
    {
        foreach (var observation in observations)
            await output.WriteAsync(new ObservationReceived(observation), cancellationToken).ConfigureAwait(false);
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
