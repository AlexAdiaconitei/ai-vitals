using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using AIVitals.Adapters.Abstractions;
using AIVitals.Application;
using AIVitals.Domain;
using MediaBrush = System.Windows.Media.Brush;
using Visibility = System.Windows.Visibility;

namespace AIVitals.App;

public sealed record HistoryRowViewModel(
    string Provider,
    string Capability,
    string Value,
    string Observed,
    string Context,
    string Source)
{
    public string Summary => $"{Capability} · {Value}";
}

public sealed record ActivityPointViewModel(string ProviderId, DateTimeOffset ObservedAt, double Value);

public sealed record ProviderMetricViewModel(
    string ProviderId,
    string Provider,
    double Average,
    double Latest,
    double Peak,
    double Volatility,
    double Share,
    int SnapshotCount);

public sealed record QuotaBandViewModel(
    QuotaBandKind Kind,
    QuotaPeriod Period,
    string RoleText,
    string PeriodText,
    string UsageText,
    double UsageValue,
    string ResetText,
    string FreshnessText,
    bool IsActive,
    bool IsCurrent,
    MediaBrush AccentBrush)
{
    public string AccessibleName => $"{RoleText}, {PeriodText}, {UsageText}. {ResetText}. {FreshnessText}.";
}

public sealed class ProviderCardViewModel : INotifyPropertyChanged
{
    private string _observedText = string.Empty;
    private string _healthText = string.Empty;
    private string _healthReason = string.Empty;
    private string _helpText = string.Empty;
    private MediaBrush _accentBrush;
    private MediaBrush _logoBrush;

    public ProviderCardViewModel(ProviderDefinition definition)
    {
        Definition = definition;
        ProviderId = definition.Id;
        DisplayName = definition.DisplayName;
        LogoSource = ProviderCatalog.LogoUri(definition.Id);
        _accentBrush = ProviderCatalog.ResolveAccentBrush(definition.Id);
        _logoBrush = ProviderCatalog.ResolveLogoBrush(definition.Id);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ProviderDefinition Definition { get; }
    public string ProviderId { get; }
    public string DisplayName { get; }
    public Uri LogoSource { get; }
    public MediaBrush AccentBrush { get => _accentBrush; private set => Set(ref _accentBrush, value); }
    public MediaBrush LogoBrush { get => _logoBrush; private set => Set(ref _logoBrush, value); }
    public ObservableCollection<QuotaBandViewModel> Bands { get; } = [];
    public string ObservedText { get => _observedText; private set => Set(ref _observedText, value); }
    public string HealthText { get => _healthText; private set => Set(ref _healthText, value); }
    public string HealthReason
    {
        get => _healthReason;
        private set
        {
            Set(ref _healthReason, value);
            OnPropertyChanged(nameof(HealthReasonVisibility));
        }
    }
    public Visibility HealthReasonVisibility =>
        string.IsNullOrEmpty(_healthReason) ? Visibility.Collapsed : Visibility.Visible;
    public string HelpText
    {
        get => _helpText;
        private set
        {
            Set(ref _helpText, value);
            OnPropertyChanged(nameof(HelpVisibility));
        }
    }
    public Visibility HelpVisibility =>
        string.IsNullOrEmpty(_helpText) ? Visibility.Collapsed : Visibility.Visible;

    public void Update(
        IReadOnlyList<QuotaBandViewModel> bands,
        string observedText,
        string healthText,
        string healthReason,
        string helpText)
    {
        AccentBrush = ProviderCatalog.ResolveAccentBrush(ProviderId);
        LogoBrush = ProviderCatalog.ResolveLogoBrush(ProviderId);
        Bands.Clear();
        foreach (var band in bands) Bands.Add(band);
        ObservedText = observedText;
        HealthText = healthText;
        HealthReason = healthReason;
        HelpText = helpText;
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly UsageMonitorService _monitor;
    private readonly TimeProvider _timeProvider;
    private readonly DispatcherTimer _freshnessTimer;
    private ObservationQuery _activeHistoryQuery = new(Limit: 10_000);
    private QuotaPeriod _historyPeriod = QuotaPeriod.FiveHours;
    private int _historyRefreshVersion;
    private string _historyStatus = string.Empty;
    private string _historyProviderCount = "0";
    private string _historySnapshotCount = string.Empty;
    private string _historyAverage = "0%";
    private string _historyPeakProvider = "—";
    private string _historyPeakValue = string.Empty;
    private string _historyCurrentProvider = "—";
    private string _historyCurrentValue = string.Empty;
    private string _historyVolatility = "0%";
    private string _historyTrendTitle = string.Empty;

    public MainViewModel(UsageMonitorService monitor, TimeProvider? timeProvider = null)
    {
        _monitor = monitor;
        _timeProvider = timeProvider ?? TimeProvider.System;
        foreach (var definition in ProviderCatalog.All)
            Providers.Add(new ProviderCardViewModel(definition));

        _monitor.StateChanged += OnStateChanged;
        _freshnessTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(30)
        };
        _freshnessTimer.Tick += OnFreshnessTick;
        _freshnessTimer.Start();
        Apply(_monitor.State);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<ProviderCardViewModel> Providers { get; } = [];
    public ObservableCollection<HistoryRowViewModel> History { get; } = [];
    public ObservableCollection<ActivityPointViewModel> Activity { get; } = [];
    public ObservableCollection<ProviderMetricViewModel> ProviderMetrics { get; } = [];
    public string HistoryStatus { get => _historyStatus; private set => Set(ref _historyStatus, value); }
    public string HistoryProviderCount { get => _historyProviderCount; private set => Set(ref _historyProviderCount, value); }
    public string HistorySnapshotCount { get => _historySnapshotCount; private set => Set(ref _historySnapshotCount, value); }
    public string HistoryAverage { get => _historyAverage; private set => Set(ref _historyAverage, value); }
    public string HistoryPeakProvider { get => _historyPeakProvider; private set => Set(ref _historyPeakProvider, value); }
    public string HistoryPeakValue { get => _historyPeakValue; private set => Set(ref _historyPeakValue, value); }
    public string HistoryCurrentProvider { get => _historyCurrentProvider; private set => Set(ref _historyCurrentProvider, value); }
    public string HistoryCurrentValue { get => _historyCurrentValue; private set => Set(ref _historyCurrentValue, value); }
    public string HistoryVolatility { get => _historyVolatility; private set => Set(ref _historyVolatility, value); }
    public string HistoryTrendTitle { get => _historyTrendTitle; private set => Set(ref _historyTrendTitle, value); }
    public WidgetPreferences WidgetPreferences => _monitor.State.Preferences.EffectiveWidget;
    public AppPreferences Preferences => _monitor.State.Preferences;

    public async Task RefreshHistoryAsync(string? providerId, int? lastDays, QuotaPeriod? period = null)
    {
        var refreshVersion = ++_historyRefreshVersion;
        if (period is { } selectedPeriod) _historyPeriod = selectedPeriod;
        Apply(_monitor.State);
        _activeHistoryQuery = new ObservationQuery(
            FromUtc: lastDays is > 0 ? DateTimeOffset.UtcNow.AddDays(-lastDays.Value) : null,
            ProviderId: providerId,
            Limit: 10_000);
        var observations = await _monitor.QueryObservationsAsync(_activeHistoryQuery);
        if (refreshVersion != _historyRefreshVersion) return;
        History.Clear();
        Activity.Clear();
        ProviderMetrics.Clear();
        foreach (var observation in observations)
            History.Add(ToHistoryRow(observation, _monitor.State.Preferences.Language));
        var language = _monitor.State.Preferences.Language;
        var bucket = BucketSize(lastDays);
        var analytics = HistoryAnalytics.Build(observations, bucket, _historyPeriod);
        foreach (var point in analytics.Points)
            Activity.Add(new ActivityPointViewModel(point.ProviderId, point.ObservedAtUtc, point.Value));
        foreach (var provider in analytics.Providers)
            ProviderMetrics.Add(new ProviderMetricViewModel(
                provider.ProviderId,
                ProviderCatalog.DisplayName(provider.ProviderId),
                provider.Average,
                provider.Latest,
                provider.Peak,
                provider.Volatility,
                provider.Share,
                provider.SnapshotCount));

        HistoryProviderCount = analytics.ProviderCount.ToString("N0", Culture(language));
        HistorySnapshotCount = string.Format(Culture(language), T(language, "HistorySnapshots"), analytics.SnapshotCount);
        HistoryAverage = analytics.SnapshotCount == 0 ? "—" : $"{analytics.AverageUsage:0.#}%";
        HistoryPeakProvider = ProviderCatalog.DisplayName(analytics.PeakProviderId);
        HistoryPeakValue = analytics.PeakProviderId is null
            ? T(language, "HistoryNoData")
            : string.Format(Culture(language), T(language, "HistoryPeakValue"), analytics.PeakUsage);
        HistoryCurrentProvider = ProviderCatalog.DisplayName(analytics.CurrentProviderId);
        HistoryCurrentValue = analytics.CurrentProviderId is null
            ? T(language, "HistoryNoData")
            : string.Format(Culture(language), T(language, "HistoryCurrentValue"), analytics.CurrentUsage);
        HistoryVolatility = analytics.SnapshotCount == 0 ? "—"
            : string.Format(Culture(language), T(language, "HistoryVolatilityValue"), analytics.AverageVolatility);
        var periodKey = _historyPeriod switch
        {
            QuotaPeriod.Weekly => "HistoryWeeklyQuota",
            QuotaPeriod.Daily => "HistoryDailyQuota",
            _ => "HistoryFiveHourQuota"
        };
        HistoryTrendTitle = string.Format(
            Culture(language),
            T(language, "HistoryTrendTitle"),
            RangeLabel(lastDays, language),
            BucketLabel(bucket),
            T(language, periodKey));
        HistoryStatus = observations.Count == 0
            ? T(language, "HistoryEmpty")
            : string.Format(Culture(language), T(language, "HistoryCount"), observations.Count);
    }

    public async Task<string> ExportCurrentAsync(bool json)
    {
        var observations = await _monitor.QueryObservationsAsync(_activeHistoryQuery);
        return json ? ObservationExporter.ToJson(observations) : ObservationExporter.ToCsv(observations);
    }

    public async Task<int> DeleteCurrentAsync(bool allData)
    {
        var query = allData ? new ObservationQuery(Limit: 10_000) : _activeHistoryQuery;
        var deleted = await _monitor.DeleteObservationsAsync(query);
        await RefreshHistoryAsync(_activeHistoryQuery.ProviderId, DaysFromQuery(_activeHistoryQuery));
        return deleted;
    }

    public Task SaveAppearanceAsync(string language, string theme) =>
        _monitor.UpdatePreferencesAsync(current => current with
        {
            Language = language,
            Theme = theme
        });

    public void Dispose()
    {
        _freshnessTimer.Stop();
        _freshnessTimer.Tick -= OnFreshnessTick;
        _monitor.StateChanged -= OnStateChanged;
    }

    private void OnFreshnessTick(object? sender, EventArgs eventArgs) => Apply(_monitor.State);

    private void OnStateChanged(object? sender, UsageMonitorState state) =>
        System.Windows.Application.Current.Dispatcher.Invoke(() => Apply(state));

    private void Apply(UsageMonitorState state)
    {
        var now = _timeProvider.GetUtcNow();
        var language = state.Preferences.Language;

        foreach (var card in Providers)
        {
            var accentBrush = ProviderCatalog.ResolveAccentBrush(card.ProviderId);
            var bands = ProjectBands(state, card.ProviderId, now, language, accentBrush);
            state.LatestByProvider.TryGetValue(card.ProviderId, out var latest);
            var primary = SelectPrimary(bands);
            var helpText = card.Definition.HelpTextKey is { } helpKey ? T(language, helpKey) : string.Empty;
            card.Update(
                bands,
                FormatObserved(primary, latest, T(language, "WaitingReading"), T(language, "WaitingReading"), language),
                FormatHealth(state.AdapterHealth, card.ProviderId, primary, T(language, card.Definition.DefaultStatusKey), language),
                HealthReason(state, card.ProviderId, language),
                helpText);
        }

        if (string.IsNullOrEmpty(HistoryStatus)) HistoryStatus = T(language, "HistoryPrompt");
        OnPropertyChanged(nameof(WidgetPreferences));
    }

    private static HistoryRowViewModel ToHistoryRow(UsageObservation observation, string language) => new(
        ProviderCatalog.DisplayName(observation.ProviderId),
        observation.Capability switch
        {
            UsageCapability.QuotaWindow => T(language, "CapabilityQuota"),
            UsageCapability.TokenActivity when observation.Unit.Equals("percent", StringComparison.OrdinalIgnoreCase) => T(language, "CapabilityContext"),
            UsageCapability.TokenActivity => T(language, "CapabilityTokens"),
            UsageCapability.SessionActivity => T(language, "CapabilitySession"),
            UsageCapability.Cost => T(language, "CapabilityCost"),
            _ => observation.Capability.ToString()
        },
        ObservationValueFormatter.Format(observation.Value, observation.Unit, language),
        observation.ObservedAtUtc.ToLocalTime().ToString("dd MMM yyyy · HH:mm:ss", Culture(language)),
        FormatContext(observation, language),
        observation.Source);

    private static string FormatContext(UsageObservation observation, string language)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(observation.Model)) parts.Add(FormatModel(observation.Model));
        if (observation.AnonymousSessionId is { Length: > 0 } session)
        {
            var suffix = session.StartsWith("session-", StringComparison.OrdinalIgnoreCase)
                ? session["session-".Length..]
                : session;
            parts.Add(string.Format(T(language, "HistorySession"), suffix[..Math.Min(8, suffix.Length)]));
        }
        else if (observation.Capability == UsageCapability.QuotaWindow)
        {
            parts.Add(T(language, "HistoryAccount"));
        }
        return parts.Count == 0 ? "—" : string.Join(" · ", parts);
    }

    private static string FormatModel(string model)
    {
        var parts = model.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', parts.Select(part => part.Equals("gpt", StringComparison.OrdinalIgnoreCase)
            ? "GPT"
            : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(part.ToLowerInvariant())));
    }

    private static int? DaysFromQuery(ObservationQuery query)
    {
        if (query.FromUtc is null) return null;
        return Math.Max(1, (int)Math.Round((DateTimeOffset.UtcNow - query.FromUtc.Value).TotalDays));
    }

    private static TimeSpan BucketSize(int? days) => days switch
    {
        <= 7 => TimeSpan.FromMinutes(5),
        <= 14 => TimeSpan.FromMinutes(10),
        <= 30 => TimeSpan.FromMinutes(15),
        <= 60 => TimeSpan.FromMinutes(20),
        <= 90 => TimeSpan.FromMinutes(30),
        _ => TimeSpan.FromHours(1)
    };

    private static string BucketLabel(TimeSpan bucket) => bucket.TotalHours >= 1
        ? $"{bucket.TotalHours:0}h"
        : $"{bucket.TotalMinutes:0}m";

    private static string RangeLabel(int? days, string language) => days switch
    {
        1 => T(language, "Last24Hours"),
        7 => T(language, "Last7Days"),
        30 => T(language, "Last30Days"),
        _ => T(language, "AllTime")
    };

    private static string FormatObserved(
        QuotaBandViewModel? band,
        UsageObservation? observation,
        string fallback,
        string? staleFallback,
        string language) =>
        band is { IsActive: false }
            ? T(language, "NextWindowOnUse")
            : band is { IsCurrent: false }
                ? staleFallback ?? fallback
            : observation?.ObservedAtUtc.ToLocalTime().ToString("dd MMM · HH:mm:ss", Culture(language)) ?? fallback;

    private static IReadOnlyList<QuotaBandViewModel> ProjectBands(
        UsageMonitorState state,
        string providerId,
        DateTimeOffset now,
        string language,
        MediaBrush accentBrush)
    {
        if (!state.LatestQuotaByProvider.TryGetValue(providerId, out var observations)) return [];
        return QuotaBandProjection.Project(observations, now)
            .Select(band => new QuotaBandViewModel(
                band.Kind,
                band.Period,
                band.Kind == QuotaBandKind.Immediate ? T(language, "RoleImmediate") : T(language, "RoleTotal"),
                PeriodText(band, language),
                band.IsActive ? $"{band.UsedPercentage:0.#}%" : "0%",
                band.IsActive ? Math.Clamp((double)band.UsedPercentage, 0, 100) : 0,
                ResetText(band, now, language),
                !band.IsActive
                    ? T(language, "InactiveWindow")
                    : band.IsCurrent
                    ? FreshnessText(band.Observation, now, language)
                    : string.Format(
                        T(language, "LastKnownUsage"),
                        band.UsedPercentage,
                        band.Observation.ObservedAtUtc.ToLocalTime().ToString("HH:mm")),
                band.IsActive,
                band.IsCurrent,
                accentBrush))
            .ToArray();
    }

    private static QuotaBandViewModel? SelectPrimary(IReadOnlyList<QuotaBandViewModel> bands) =>
        bands.FirstOrDefault(item => item.Kind == QuotaBandKind.Immediate) ?? bands.FirstOrDefault();

    private static string PeriodText(QuotaPeriod period, TimeSpan? duration, string language) => period switch
    {
        QuotaPeriod.FiveHours => T(language, "PeriodFiveHours"),
        QuotaPeriod.Daily => T(language, "PeriodDay"),
        QuotaPeriod.Weekly => T(language, "PeriodWeek"),
        QuotaPeriod.Monthly => T(language, "PeriodMonth"),
        QuotaPeriod.Custom when duration is { } value && value.TotalDays >= 1 => string.Format(Culture(language), T(language, "CustomDays"), value.TotalDays),
        QuotaPeriod.Custom when duration is { } value => string.Format(Culture(language), T(language, "CustomHours"), value.TotalHours),
        _ => T(language, "PeriodQuota")
    };

    private static string PeriodText(QuotaBandSnapshot band, string language)
    {
        var period = PeriodText(band.Period, band.Duration, language);
        var variantLabel = ProviderCatalog.FormatVariantLabel(QuotaSourceMetadata.Variant(band.Observation.Source));
        return string.IsNullOrEmpty(variantLabel) ? period : $"{period} · {variantLabel}";
    }

    private static string ResetText(QuotaBandSnapshot band, DateTimeOffset now, string language)
    {
        if (!band.IsActive || band.ResetsAtUtc is null) return T(language, "StartsOnNextUse");
        var localReset = band.ResetsAtUtc.Value.ToLocalTime();
        var localToday = now.ToLocalTime().Date;
        if (localReset.Date == localToday)
            return string.Format(T(language, "ResetToday"), localReset.ToString("HH:mm"));
        if (localReset.Date == localToday.AddDays(1))
            return string.Format(T(language, "ResetTomorrow"), localReset.ToString("HH:mm"));
        return string.Format(T(language, "ResetOn"), localReset.ToString("ddd d MMM", Culture(language)), localReset.ToString("HH:mm"));
    }

    private static string FreshnessText(UsageObservation observation, DateTimeOffset now, string language)
    {
        var age = now - observation.ObservedAtUtc;
        if (age <= TimeSpan.FromMinutes(2)) return T(language, "FreshNow");
        if (age <= TimeSpan.FromMinutes(5)) return string.Format(T(language, "MinutesAgo"), Math.Max(1, (int)age.TotalMinutes));
        return string.Format(T(language, "StaleData"), observation.ObservedAtUtc.ToLocalTime().ToString("dd MMM HH:mm", Culture(language)));
    }

    private static string FormatHealth(
        IReadOnlyDictionary<string, AdapterHealth> healthByAdapter,
        string adapterId,
        QuotaBandViewModel? primaryBand,
        string fallback,
        string language) =>
        primaryBand is { IsActive: true, IsCurrent: false }
            ? "◆ " + T(language, "StaleDataStatus")
            : healthByAdapter.TryGetValue(adapterId, out var health)
            ? health switch
            {
                AdapterHealth.Available => "● " + T(language, "StatusAvailable"),
                AdapterHealth.Degraded => "◆ " + T(language, "StatusDegraded"),
                _ => "○ " + T(language, "StatusWaiting")
            }
            : "● " + fallback;

    private static string HealthReason(UsageMonitorState state, string adapterId, string language) =>
        state.AdapterHealthDetail.TryGetValue(adapterId, out var code)
            ? UiLanguageCatalog.HealthDetail(language, code) ?? string.Empty
            : string.Empty;

    private static string T(string language, string key) => UiLanguageCatalog.Get(language, key);

    private static CultureInfo Culture(string language) =>
        CultureInfo.GetCultureInfo(language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "es-ES");

    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
