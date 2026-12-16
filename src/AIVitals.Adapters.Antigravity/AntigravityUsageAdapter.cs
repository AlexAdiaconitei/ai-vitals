using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using AIVitals.Adapters.Abstractions;
using AIVitals.Domain;

namespace AIVitals.Adapters.Antigravity;

internal sealed record AntigravityCommandResult(string Stdout, string Stderr, bool TimedOut);

internal interface IAntigravityCommandRunner
{
    string? ResolveExecutable();
    Task<AntigravityCommandResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken);
}

internal sealed class ProcessAntigravityCommandRunner(string? configuredExecutablePath = null) : IAntigravityCommandRunner
{
    private const int MaximumOutputBytes = 512 * 1024;

    public string? ResolveExecutable() => AntigravityExecutableLocator.ResolveExecutable(configuredExecutablePath);

    public async Task<AntigravityCommandResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        foreach (var existingKey in startInfo.Environment.Keys
                     .Where(key => key.Equals("AGY_CLI_DISABLE_AUTO_UPDATE", StringComparison.OrdinalIgnoreCase))
                     .ToArray())
        {
            startInfo.Environment.Remove(existingKey);
        }
        startInfo.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
            throw new InvalidOperationException("Antigravity CLI could not be started.");

        try { process.StandardInput.Close(); } catch (InvalidOperationException) { }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        var stdoutTask = ReadBoundedAsync(process.StandardOutput, MaximumOutputBytes, timeoutSource.Token);
        var stderrTask = ReadBoundedAsync(process.StandardError, MaximumOutputBytes, timeoutSource.Token);

        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            timedOut = true;
            TryKillTree(process);
        }
        catch (OperationCanceledException)
        {
            TryKillTree(process);
            throw;
        }

        var stdout = await SafeReadResultAsync(stdoutTask).ConfigureAwait(false);
        var stderr = await SafeReadResultAsync(stderrTask).ConfigureAwait(false);
        return new AntigravityCommandResult(stdout, stderr, timedOut);
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, int maxBytes, CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        var buffer = new char[4096];
        var totalBytes = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0) break;

            var remainingBytes = maxBytes - totalBytes;
            if (remainingBytes <= 0) continue;

            var slice = new string(buffer, 0, read);
            var byteCount = Encoding.UTF8.GetByteCount(slice);
            if (byteCount <= remainingBytes)
            {
                builder.Append(slice);
                totalBytes += byteCount;
            }
            else
            {
                var truncated = slice[..Math.Min(slice.Length, remainingBytes)];
                builder.Append(truncated);
                totalBytes = maxBytes;
            }
        }

        return builder.ToString();
    }

    private static async Task<string> SafeReadResultAsync(Task<string> readTask)
    {
        try
        {
            return await readTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return string.Empty;
        }
        catch (IOException)
        {
            return string.Empty;
        }
    }

    private static void TryKillTree(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }
}

public sealed class AntigravityUsageAdapter : IUsageAdapter
{
    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan UsageTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan BaseFailureBackoff = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxFailureBackoff = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan CredentialsSettleDelay = TimeSpan.FromSeconds(1);

    private readonly IAntigravityCommandRunner _runner;
    private readonly IAntigravityCredentialPreflight _preflight;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _pollInterval;
    private AdapterHealth? _lastHealth;
    private string? _lastDetail;
    private string? _cachedVersionFingerprint;
    private Version? _cachedVersion;
    private bool _billedTurnLatched;
    private int _failureStreak;

    public AntigravityUsageAdapter(
        string? executablePath = null,
        TimeSpan? pollInterval = null,
        TimeProvider? timeProvider = null)
        : this(
            new ProcessAntigravityCommandRunner(executablePath),
            new AntigravityCredentialPreflight(),
            pollInterval,
            timeProvider)
    {
    }

    internal AntigravityUsageAdapter(
        IAntigravityCommandRunner runner,
        IAntigravityCredentialPreflight preflight,
        TimeSpan? pollInterval = null,
        TimeProvider? timeProvider = null)
    {
        _runner = runner;
        _preflight = preflight;
        _pollInterval = pollInterval ?? DefaultPollInterval;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public AdapterDescriptor Descriptor { get; } = new(
        "antigravity",
        "Antigravity",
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
                if (_billedTurnLatched)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, _timeProvider, cancellationToken).ConfigureAwait(false);
                    break;
                }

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
        var executablePath = _runner.ResolveExecutable();
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            _failureStreak = 0;
            await WriteHealthAsync(output, AdapterHealth.Unavailable, AntigravityHealthDetail.CliMissing, cancellationToken)
                .ConfigureAwait(false);
            return _pollInterval;
        }

        if (_preflight.Check() == AntigravityCredentialPresence.Absent)
        {
            _failureStreak = 0;
            await WriteHealthAsync(output, AdapterHealth.Unavailable, AntigravityHealthDetail.CredentialsMissing, cancellationToken)
                .ConfigureAwait(false);
            return _pollInterval;
        }

        var version = await ResolveVersionAsync(executablePath, cancellationToken).ConfigureAwait(false);
        if (!AntigravityExecutableLocator.IsVersionSupported(version))
        {
            _failureStreak = 0;
            await WriteHealthAsync(output, AdapterHealth.Unavailable, AntigravityHealthDetail.CliUnsupported, cancellationToken)
                .ConfigureAwait(false);
            return _pollInterval;
        }

        AntigravityCommandResult commandResult;
        try
        {
            var arguments = AntigravityExecutableLocator.BuildUsageArguments(version!);
            commandResult = await _runner.RunAsync(executablePath, arguments, UsageTimeout, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            _failureStreak++;
            await WriteHealthAsync(output, AdapterHealth.Degraded, AntigravityHealthDetail.CommandFailed, cancellationToken)
                .ConfigureAwait(false);
            return ComputeBackoff(_failureStreak);
        }

        var observedAtUtc = _timeProvider.GetUtcNow();
        var parsed = AntigravityObservationMapper.ParseStdout(commandResult.Stdout, observedAtUtc);
        if (parsed.HasEnvelope)
        {
            _failureStreak = 0;
            if (parsed.HasEmptyGroups)
            {
                await WriteHealthAsync(output, AdapterHealth.Unavailable, AntigravityHealthDetail.NoQuotaSummary, cancellationToken)
                    .ConfigureAwait(false);
                return _pollInterval;
            }

            foreach (var observation in parsed.Observations)
                await output.WriteAsync(new ObservationReceived(observation), cancellationToken).ConfigureAwait(false);
            await WriteHealthAsync(output, AdapterHealth.Available, null, cancellationToken).ConfigureAwait(false);
            return _pollInterval;
        }

        if (AntigravityObservationMapper.StdoutShowsModelTurn(commandResult.Stdout))
        {
            _billedTurnLatched = true;
            await WriteHealthAsync(output, AdapterHealth.Degraded, AntigravityHealthDetail.BilledTurnBlocked, cancellationToken)
                .ConfigureAwait(false);
            return Timeout.InfiniteTimeSpan;
        }

        if (commandResult.TimedOut)
        {
            _failureStreak++;
            await WriteHealthAsync(output, AdapterHealth.Degraded, AntigravityHealthDetail.CommandFailed, cancellationToken)
                .ConfigureAwait(false);
            return ComputeBackoff(_failureStreak);
        }

        var detail = AntigravityObservationMapper.ClassifyFailure(commandResult.Stdout, commandResult.Stderr);
        if (detail is AntigravityHealthDetail.CredentialsMissing or AntigravityHealthDetail.NoQuotaSummary)
        {
            _failureStreak = 0;
            await WriteHealthAsync(output, AdapterHealth.Unavailable, detail, cancellationToken).ConfigureAwait(false);
            return _pollInterval;
        }

        if (detail is AntigravityHealthDetail.CredentialsExpired or AntigravityHealthDetail.NoSubscription)
        {
            _failureStreak = 0;
            await WriteHealthAsync(output, AdapterHealth.Degraded, detail, cancellationToken).ConfigureAwait(false);
            return _pollInterval;
        }

        _failureStreak++;
        await WriteHealthAsync(output, AdapterHealth.Degraded, detail, cancellationToken).ConfigureAwait(false);
        return ComputeBackoff(_failureStreak);
    }

    private async Task<Version?> ResolveVersionAsync(string executablePath, CancellationToken cancellationToken)
    {
        var fingerprint = BuildBinaryFingerprint(executablePath);
        if (_cachedVersion is not null && string.Equals(_cachedVersionFingerprint, fingerprint, StringComparison.Ordinal))
            return _cachedVersion;

        try
        {
            var result = await _runner.RunAsync(executablePath, ["--version"], VersionTimeout, cancellationToken)
                .ConfigureAwait(false);
            var version = AntigravityExecutableLocator.ParseVersion($"{result.Stdout}\n{result.Stderr}");
            if (version is not null)
            {
                _cachedVersionFingerprint = fingerprint;
                _cachedVersion = version;
            }
            return version;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string BuildBinaryFingerprint(string executablePath)
    {
        try
        {
            var info = new FileInfo(executablePath);
            return info.Exists
                ? $"{executablePath}|{info.Length}|{info.LastWriteTimeUtc.Ticks}"
                : executablePath;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return executablePath;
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
        var directory = _preflight.WatchDirectory;
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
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
            watcher = new FileSystemWatcher(directory)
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
