using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AIVitals.Adapters.Abstractions;
using AIVitals.Application;
using AIVitals.Domain;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;

namespace AIVitals.App;

public sealed record WidgetQuotaBandViewModel(
    string ShortLabel,
    string UsageText,
    double UsageValue,
    string ResetText,
    string CountdownText,
    double RingDiameter,
    MediaBrush SignalBrush);

public sealed record WidgetCompactVerticalGaugeViewModel(
    string Label,
    double UsageValue,
    string UsageText,
    string DetailText,
    MediaBrush SignalBrush);

public sealed record WidgetCompactVerticalGroupViewModel(
    string? Header,
    IReadOnlyList<WidgetCompactVerticalGaugeViewModel> Gauges)
{
    public Visibility HeaderVisibility => string.IsNullOrEmpty(Header) ? Visibility.Collapsed : Visibility.Visible;
    public int Columns => Math.Min(2, Math.Max(1, Gauges.Count));
    public int RowCount => Math.Max(1, (Gauges.Count + Columns - 1) / Columns);
}

public sealed class WidgetConnectionViewModel : INotifyPropertyChanged
{
    private string _stateText = "SIN DATOS";
    private string _detailText = "Esperando lectura";
    private string _primaryUsageText = "—";
    private double _compactUsageValue;
    private string _compactHorizontalText = "—";
    private MediaBrush _compactBarBrush;
    private Thickness _compactDividerThickness = new(0);

    public WidgetConnectionViewModel(string providerId)
    {
        ProviderId = providerId;
        DisplayName = ProviderCatalog.WidgetShortName(providerId);
        LogoSource = ProviderCatalog.LogoUri(providerId);
        AccentBrush = ProviderCatalog.ResolveAccentBrush(providerId);
        LogoBrush = ProviderCatalog.ResolveLogoBrush(providerId);
        _compactBarBrush = AccentBrush;
        CompactVerticalGroups.Add(new WidgetCompactVerticalGroupViewModel(
            null,
            [new WidgetCompactVerticalGaugeViewModel("—", 0, "—", string.Empty, AccentBrush)]));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string ProviderId { get; }
    public string DisplayName { get; }
    public Uri LogoSource { get; }
    public MediaBrush LogoBrush { get; }
    public MediaBrush AccentBrush { get; }
    public ObservableCollection<WidgetQuotaBandViewModel> Bands { get; } = [];
    public ObservableCollection<WidgetQuotaBandViewModel> RingBands { get; } = [];
    public ObservableCollection<WidgetCompactVerticalGroupViewModel> CompactVerticalGroups { get; } = [];
    public string StateText { get => _stateText; private set => Set(ref _stateText, value); }
    public string DetailText { get => _detailText; private set => Set(ref _detailText, value); }
    public string PrimaryUsageText { get => _primaryUsageText; private set => Set(ref _primaryUsageText, value); }
    public double CompactUsageValue { get => _compactUsageValue; private set => Set(ref _compactUsageValue, value); }
    public string CompactHorizontalText { get => _compactHorizontalText; private set => Set(ref _compactHorizontalText, value); }
    public MediaBrush CompactBarBrush { get => _compactBarBrush; private set => Set(ref _compactBarBrush, value); }
    public Thickness CompactDividerThickness { get => _compactDividerThickness; internal set => Set(ref _compactDividerThickness, value); }
    public int BandCount => Bands.Count;
    public bool UsesPairedBands => BandCount >= 4 && BandCount % 4 == 0;
    public int BandGridColumns => UsesPairedBands ? 2 : 1;
    public int VerticalGridColumns => UsesPairedBands ? 2 : Math.Max(1, BandCount);
    public int BandRowCount => UsesPairedBands ? BandCount / 2 : Math.Max(1, BandCount);
    public double VerticalBandHeight => UsesPairedBands ? Math.Floor(332.0 / (BandCount / 2)) : 338;
    public double VerticalWidth => Math.Max(42, 6 + VerticalGridColumns * VerticalBandColumnWidth);
    public const double VerticalBandColumnWidth = 36;
    public string AccessibleName => Bands.Count == 0
        ? $"{DisplayName}, {StateText}"
        : $"{DisplayName}, {string.Join(", ", Bands.Select(item => $"{item.ShortLabel} {item.UsageText}"))}, {StateText}";

    public void Apply(
        IReadOnlyList<UsageObservation> observations,
        AdapterHealth? health,
        string? healthDetail,
        DateTimeOffset now,
        string language)
    {
        var snapshots = QuotaBandProjection.Project(observations, now)
            .OrderBy(item => item.Duration ?? TimeSpan.MaxValue)
            .ThenBy(item => item.Observation.Source, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var bands = snapshots.Select((band, index) => CreateBand(
            band,
            language,
            now,
            BandBrush(AccentBrush, index, snapshots.Length),
            ringDiameter: 0)).ToArray();

        Replace(Bands, bands);
        Replace(RingBands, bands
            .Reverse()
            .Select((band, index) => band with { RingDiameter = Math.Max(29, 74 - index * 15) }));
        PrimaryUsageText = bands.FirstOrDefault()?.UsageText ?? "—";

        var compact = CompactQuotaFormatter.Format(ProviderId, snapshots, now, language);
        CompactUsageValue = compact.PrimaryUsageValue;
        CompactHorizontalText = compact.HorizontalText;
        CompactBarBrush = compact.IsStale ? Dim(AccentBrush) : AccentBrush;
        Replace(
            CompactVerticalGroups,
            compact.VerticalGroups.Select(group => new WidgetCompactVerticalGroupViewModel(
                group.Header,
                group.Gauges.Select((gauge, index) =>
                {
                    var brush = BandBrush(AccentBrush, index, group.Gauges.Count);
                    return new WidgetCompactVerticalGaugeViewModel(
                        gauge.Label,
                        gauge.UsageValue,
                        gauge.UsageText,
                        gauge.DetailText,
                        gauge.IsStale ? Dim(brush) : brush);
                }).ToArray())));

        var staleBand = snapshots.FirstOrDefault(band => band.IsActive && !band.IsCurrent);
        StateText = staleBand is not null
            ? UiLanguageCatalog.Get(language, "StatusStale")
            : health switch
            {
                AdapterHealth.Available => UiLanguageCatalog.Get(language, "StatusAvailable"),
                AdapterHealth.Degraded => UiLanguageCatalog.Get(language, "StatusDegraded"),
                AdapterHealth.Unavailable => UiLanguageCatalog.Get(language, "StatusWaiting"),
                _ => UiLanguageCatalog.Get(language, "StatusNoData")
            };
        var readings = snapshots.Length == 0
            ? UiLanguageCatalog.Get(language, "NoQuotaObserved")
            : string.Join(" · ", bands.Select(item => $"{item.ShortLabel} {item.UsageText}, {item.ResetText}"));
        var reason = UiLanguageCatalog.HealthDetail(language, healthDetail);
        DetailText = reason is null ? readings : $"{reason} · {readings}";
        if (ProviderCatalog.Find(ProviderId)?.HelpTextKey is { } helpKey)
            DetailText += $"\n\n{UiLanguageCatalog.Get(language, helpKey)}";
        OnPropertyChanged(nameof(BandCount));
        OnPropertyChanged(nameof(UsesPairedBands));
        OnPropertyChanged(nameof(BandGridColumns));
        OnPropertyChanged(nameof(VerticalGridColumns));
        OnPropertyChanged(nameof(BandRowCount));
        OnPropertyChanged(nameof(VerticalBandHeight));
        OnPropertyChanged(nameof(VerticalWidth));
        OnPropertyChanged(nameof(AccessibleName));
    }

    private static WidgetQuotaBandViewModel CreateBand(
        QuotaBandSnapshot band,
        string language,
        DateTimeOffset now,
        MediaBrush signalBrush,
        double ringDiameter) => new(
        ShortLabel(band),
        CompactQuotaFormatter.FormatRoundedPercentage(band),
        band.IsActive ? Math.Clamp((double)band.UsedPercentage, 0, 100) : 0,
        ResetLabel(band, language),
        CompactQuotaFormatter.FormatCountdownOrEmpty(band, now),
        ringDiameter,
        // A reading we cannot confirm as current is dimmed, never emptied. An empty bar
        // next to a high percentage reads as "no usage left to worry about", which is the
        // opposite of what the last known value says.
        band.IsCurrent ? signalBrush : Dim(signalBrush));

    private static MediaBrush Dim(MediaBrush brush)
    {
        if (brush is not SolidColorBrush solid) return brush;

        var color = solid.Color;
        var dimmed = new SolidColorBrush(MediaColor.FromArgb((byte)(color.A * 0.45), color.R, color.G, color.B));
        dimmed.Freeze();
        return dimmed;
    }

    private static string ShortLabel(QuotaBandSnapshot band) => ProviderCatalog.ShortQuotaLabel(band);

    private static string ResetLabel(QuotaBandSnapshot band, string language) => band switch
    {
        { IsActive: false } => UiLanguageCatalog.Get(language, "StartsOnUseShort"),
        { ResetsAtUtc: { } reset } => string.Format(
            UiLanguageCatalog.Get(language, "ResetShort"),
            reset.ToLocalTime().ToString(
                "ddd HH:mm",
                CultureInfo.GetCultureInfo(language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "es-ES"))),
        _ => UiLanguageCatalog.Get(language, "ResetNotPublished")
    };

    private static MediaBrush BandBrush(MediaBrush baseBrush, int index, int count)
    {
        if (baseBrush is not SolidColorBrush solid || count <= 1 || index == 0) return baseBrush;

        // Keep every band in the provider's hue, but make secondary windows
        // deliberately quieter so adjacent bars/rings never read as one metric.
        var fade = Math.Max(0.38, 0.66 - (index - 1) * 0.14);
        var lift = 0.12 + (index - 1) * 0.04;
        var color = solid.Color;
        byte Mix(byte channel) => (byte)Math.Clamp(channel + (255 - channel) * lift, 0, 255);
        var brush = new SolidColorBrush(MediaColor.FromArgb((byte)(255 * fade), Mix(color.R), Mix(color.G), Mix(color.B)));
        brush.Freeze();
        return brush;
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var item in source) target.Add(item);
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

public sealed class WidgetViewModel : INotifyPropertyChanged
{
    private readonly UsageMonitorService _monitor;
    private readonly DispatcherTimer _freshnessTimer;
    private WidgetVisualMode _mode;
    private string _interactionText = string.Empty;
    private string _interactionGlyph = "\uE785";
    private string _compactUsedLabel = "Used";
    private WidgetPreferences _preferences;

    public WidgetViewModel(UsageMonitorService monitor, WidgetPreferences preferences)
    {
        _monitor = monitor;
        _preferences = WidgetPreferenceRules.Normalize(preferences);
        _freshnessTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
        _freshnessTimer.Tick += OnFreshnessTick;
        _freshnessTimer.Start();
        Connections = new ObservableCollection<WidgetConnectionViewModel>(
            _preferences.PinnedProviderIds!.Select(provider => new WidgetConnectionViewModel(provider)));
        UpdateDividerThickness();
        ApplyPreferences(_preferences);
        _monitor.StateChanged += OnStateChanged;
        ApplyState(_monitor.State);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? LayoutChanged;

    public ObservableCollection<WidgetConnectionViewModel> Connections { get; }
    public WidgetVisualMode Mode { get => _mode; private set => Set(ref _mode, value); }
    public string InteractionText { get => _interactionText; private set => Set(ref _interactionText, value); }
    public string InteractionGlyph { get => _interactionGlyph; private set => Set(ref _interactionGlyph, value); }
    public string CompactUsedLabel { get => _compactUsedLabel; private set => Set(ref _compactUsedLabel, value); }
    public Visibility StandardModesVisibility => Mode is WidgetVisualMode.CompactHorizontal or WidgetVisualMode.CompactVertical
        ? Visibility.Collapsed
        : Visibility.Visible;
    public Visibility RingsVisibility => Mode == WidgetVisualMode.Rings ? Visibility.Visible : Visibility.Collapsed;
    public Visibility HorizontalVisibility => Mode == WidgetVisualMode.HorizontalBars ? Visibility.Visible : Visibility.Collapsed;
    public Visibility VerticalVisibility => Mode == WidgetVisualMode.VerticalBars ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CompactHorizontalVisibility => Mode == WidgetVisualMode.CompactHorizontal ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CompactVerticalVisibility => Mode == WidgetVisualMode.CompactVertical ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FullHeaderVisibility => Mode == WidgetVisualMode.VerticalBars ? Visibility.Collapsed : Visibility.Visible;
    public CornerRadius CardCornerRadius => Mode switch
    {
        WidgetVisualMode.CompactHorizontal => new CornerRadius(12),
        WidgetVisualMode.CompactVertical => new CornerRadius(12),
        _ => new CornerRadius(15)
    };
    public double PeekHandleWidth => Mode == WidgetVisualMode.CompactVertical ? 2 : 3;
    public double PeekHandleHeight => Mode switch
    {
        WidgetVisualMode.CompactHorizontal => 16,
        WidgetVisualMode.CompactVertical => 14,
        _ => 26
    };
    public Thickness LeftPeekMargin => Mode == WidgetVisualMode.CompactVertical ? new Thickness(1.5, 0, 0, 0) : new Thickness(3, 0, 0, 0);
    public Thickness RightPeekMargin => Mode == WidgetVisualMode.CompactVertical ? new Thickness(0, 0, 1.5, 0) : new Thickness(0, 0, 3, 0);
    public int TotalBandRowCount => Connections.Sum(item => item.BandRowCount);
    public bool HasPairedBands => Connections.Any(item => item.UsesPairedBands);
    public double VerticalContentWidth => Connections.Sum(item => item.VerticalWidth + 6);

    public void ApplyPreferences(WidgetPreferences preferences)
    {
        _preferences = WidgetPreferenceRules.Normalize(preferences);
        var providers = _preferences.PinnedProviderIds!;
        if (!Connections.Select(connection => connection.ProviderId).SequenceEqual(providers, StringComparer.OrdinalIgnoreCase))
        {
            Connections.Clear();
            foreach (var provider in providers) Connections.Add(new WidgetConnectionViewModel(provider));
            UpdateDividerThickness();
            ApplyState(_monitor.State);
        }

        Mode = _preferences.Mode;
        UpdateInteractionChrome(_monitor.State.Preferences.Language);
        OnPropertyChanged(nameof(StandardModesVisibility));
        OnPropertyChanged(nameof(RingsVisibility));
        OnPropertyChanged(nameof(HorizontalVisibility));
        OnPropertyChanged(nameof(VerticalVisibility));
        OnPropertyChanged(nameof(CompactHorizontalVisibility));
        OnPropertyChanged(nameof(CompactVerticalVisibility));
        OnPropertyChanged(nameof(FullHeaderVisibility));
        OnPropertyChanged(nameof(CardCornerRadius));
        OnPropertyChanged(nameof(PeekHandleWidth));
        OnPropertyChanged(nameof(PeekHandleHeight));
        OnPropertyChanged(nameof(LeftPeekMargin));
        OnPropertyChanged(nameof(RightPeekMargin));
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _freshnessTimer.Stop();
        _freshnessTimer.Tick -= OnFreshnessTick;
        _monitor.StateChanged -= OnStateChanged;
    }

    private void OnFreshnessTick(object? sender, EventArgs eventArgs) => ApplyState(_monitor.State);
    private void OnStateChanged(object? sender, UsageMonitorState state) =>
        System.Windows.Application.Current.Dispatcher.Invoke(() => ApplyState(state));

    private void ApplyState(UsageMonitorState state)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var connection in Connections)
        {
            var observations = state.LatestQuotaByProvider.TryGetValue(connection.ProviderId, out var latest) ? latest : [];
            state.AdapterHealth.TryGetValue(connection.ProviderId, out var health);
            state.AdapterHealthDetail.TryGetValue(connection.ProviderId, out var healthDetail);
            connection.Apply(
                observations,
                state.AdapterHealth.ContainsKey(connection.ProviderId) ? health : null,
                healthDetail,
                now,
                state.Preferences.Language);
        }
        UpdateInteractionChrome(state.Preferences.Language);
        OnPropertyChanged(nameof(TotalBandRowCount));
        OnPropertyChanged(nameof(HasPairedBands));
        OnPropertyChanged(nameof(VerticalContentWidth));
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateInteractionChrome(string language)
    {
        CompactUsedLabel = UiLanguageCatalog.Get(language, "CompactUsedLabel");
        InteractionText = _preferences.IsClickThrough
            ? UiLanguageCatalog.Get(language, "WidgetClickThrough")
            : _preferences.AutoHideAtEdge
                ? _preferences.IsLocked
                    ? $"{UiLanguageCatalog.Get(language, "WidgetAutoHide")} · {UiLanguageCatalog.Get(language, "WidgetLocked")}"
                    : UiLanguageCatalog.Get(language, "WidgetAutoHide")
                : UiLanguageCatalog.Get(language, _preferences.IsLocked ? "WidgetLocked" : "WidgetUnlocked");
        InteractionGlyph = _preferences.IsClickThrough
            ? "\uE718"
            : _preferences.AutoHideAtEdge
                ? "\uE90E"
                : _preferences.IsLocked ? "\uE72E" : "\uE785";
    }

    private void UpdateDividerThickness()
    {
        for (var index = 0; index < Connections.Count; index++)
            Connections[index].CompactDividerThickness = index == 0 ? new Thickness(0) : new Thickness(0, 1, 0, 0);
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
