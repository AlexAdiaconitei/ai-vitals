using System.Windows;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using AIVitals.AgentActivity;
using AIVitals.Adapters.Abstractions;
using AIVitals.Adapters.Antigravity;
using AIVitals.Adapters.ClaudeCode;
using AIVitals.Adapters.Codex;
using AIVitals.Adapters.Gemini;
using AIVitals.Application;
using AIVitals.Infrastructure;
using AIVitals.Platform.Windows;
using Velopack;

namespace AIVitals.App;

public partial class App : System.Windows.Application
{
    private UsageMonitorService? _monitor;
    private IAppUpdateService? _updateService;
    private IStartupRegistration? _startupRegistration;
    private ClaudeCodeBridgeStaging? _bridgeStaging;
    private DispatcherTimer? _updateTimer;
    private TrayIconHost? _trayIcon;
    private TrayMenuWindow? _trayMenu;
    private MainWindow? _mainWindow;
    private MainViewModel? _mainViewModel;
    private QuickPopupWindow? _quickPopup;
    private WidgetWindow? _widgetWindow;
    private AgentActivityMonitor? _activityMonitor;
    private ActivityWidgetWindow? _activityWidgetWindow;
    private CodexResumeController? _codexResume;
    private AgentActivityHookInstaller? _claudeActivityInstaller;
    private AgentActivityHookInstaller? _codexActivityInstaller;
    private string? _activityHelperPath;
    private GlobalHotkeyHost? _widgetHotkey;
    private ClaudeCodeStatusLineInstaller? _claudeInstaller;
    private DispatcherTimer? _freshnessTimer;
    private string? _appliedAppearance;
    private string? _trayPreferenceSignature;
    private string? _announcedUpdateVersion;
    private string? _activityPreferenceSignature;
    private bool _isExiting;

    [STAThread]
    private static void Main(string[] args)
    {
        // Velopack has to run before anything else: it may take over the process to finish an
        // install, update or uninstall, and it is what makes the install locator available later.
        VelopackApp.Build()
            .SetArgs(args)
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ => RevertLocalIntegrations())
            .Run();

        using var instanceLease = AppInstanceLease.TryAcquire(AppDataPaths.ForCurrentUser().RootDirectory);
        if (instanceLease is null)
        {
            var preferences = new JsonPreferencesStore(AppDataPaths.ForCurrentUser().PreferencesPath)
                .LoadAsync().GetAwaiter().GetResult();
            System.Windows.MessageBox.Show(UiLanguageCatalog.Get(preferences.Language, "AppAlreadyRunning"), "AI Vitals");
            return;
        }
        var application = new App();
        application.InitializeComponent();
        application.Run();
    }

    /// <summary>
    /// Uninstall hook. Local usage data is deliberately preserved; what must go is everything this
    /// application wrote outside its own install directory, because those entries would otherwise
    /// point at an executable that no longer exists.
    /// </summary>
    private static void RevertLocalIntegrations()
    {
        var staging = new ClaudeCodeBridgeStaging(
            Path.Combine(AppContext.BaseDirectory, "statusline"),
            AppDataPaths.ForCurrentUser().BridgeDirectory);
        try
        {
            new ClaudeCodeStatusLineInstaller(staging.HelperPath).UninstallAsync().GetAwaiter().GetResult();
            new AgentActivityHookInstaller(
                    staging.ActivityHelperPath,
                    AgentActivityHookInstaller.DefaultSettingsPath(AgentActivityProvider.ClaudeCode),
                    AgentActivityProvider.ClaudeCode)
                .UninstallAsync().GetAwaiter().GetResult();
            new AgentActivityHookInstaller(
                    staging.ActivityHelperPath,
                    AgentActivityHookInstaller.DefaultSettingsPath(AgentActivityProvider.Codex),
                    AgentActivityProvider.Codex,
                    includeWindowsCommand: true)
                .UninstallAsync().GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // Uninstalling continues even when Claude Code's settings cannot be rewritten.
        }

        if (!SettingsReferenceHelper(staging.HelperPath) && !SettingsReferenceHelper(staging.ActivityHelperPath))
            staging.Remove();
        WindowsStartupRegistration.RemoveAny();
    }

    private static bool SettingsReferenceHelper(string helperPath)
    {
        foreach (var path in new[]
                 {
                     AgentActivityHookInstaller.DefaultSettingsPath(AgentActivityProvider.ClaudeCode),
                     AgentActivityHookInstaller.DefaultSettingsPath(AgentActivityProvider.Codex)
                 })
        {
            try
            {
                if (File.Exists(path)
                    && File.ReadAllText(path).Contains(helperPath.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }

        return false;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));

        try
        {
            var paths = AppDataPaths.ForCurrentUser();
            paths.EnsureCreated();

            _monitor = new UsageMonitorService(
                new IUsageAdapter[]
                {
                    new CodexUsageAdapter(),
                    new ClaudeCodeUsageAdapter(),
                    new AntigravityUsageAdapter(),
                    new GeminiUsageAdapter()
                },
                new SqliteObservationRepository(paths.DatabasePath),
                new JsonPreferencesStore(paths.PreferencesPath));

            _updateService = new VelopackUpdateService();
            _startupRegistration = new WindowsStartupRegistration(VelopackInstallation.LauncherPath);

            var bridgeSourceDirectory = Path.Combine(AppContext.BaseDirectory, "statusline");
            _bridgeStaging = new ClaudeCodeBridgeStaging(bridgeSourceDirectory, paths.BridgeDirectory);
            _bridgeStaging.TryStage(_updateService.Status.InstalledVersion);
            var helperPath = _bridgeStaging.IsStaged
                ? _bridgeStaging.HelperPath
                : Path.Combine(bridgeSourceDirectory, ClaudeCodeBridgeStaging.HelperFileName);
            _claudeInstaller = new ClaudeCodeStatusLineInstaller(helperPath);
            var skipClaudeInstaller = string.Equals(
                Environment.GetEnvironmentVariable("AI_VITALS_SKIP_CLAUDE_INSTALLER"),
                "1",
                StringComparison.Ordinal);
            if (!skipClaudeInstaller)
            {
                if (await _claudeInstaller.IsInstalledAsync())
                    await _claudeInstaller.InstallAsync();
                else
                    await MoveBridgeToStagedLocationAsync(bridgeSourceDirectory);
            }
            _monitor.StateChanged += OnMonitorStateChanged;
            await _monitor.StartAsync();
            _freshnessTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(30)
            };
            _freshnessTimer.Tick += (_, _) => OnMonitorStateChanged(_monitor, _monitor.State);
            _freshnessTimer.Start();
            WindowsAppearance.Apply(_monitor.State.Preferences);
            _appliedAppearance = AppearanceSignature(_monitor.State.Preferences);
            SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;

            var activityWidgetPreferences = _monitor.State.Preferences.EffectiveActivityWidget;
            var activityHelperPath = _bridgeStaging.IsActivityStaged
                ? _bridgeStaging.ActivityHelperPath
                : Path.Combine(bridgeSourceDirectory, ClaudeCodeBridgeStaging.ActivityHelperFileName);
            _activityHelperPath = activityHelperPath;
            ConfigureActivityInstallers(activityWidgetPreferences.ShowSessionLabels);
            _activityMonitor = new AgentActivityMonitor(ToActivityProviders(activityWidgetPreferences.IncludedProviderIds!));
            _activityMonitor.Start();
            // The same switch that spares the real statusLine spares the real hook files: a sandboxed
            // run must leave both agents' configuration exactly as it found it.
            if (!skipClaudeInstaller)
                await EnsureConfiguredActivityHooksAsync(_monitor.State.Preferences.EffectiveActivityIntegrations);

            ApplyStartupRegistration(_monitor.State.Preferences.StartWithWindows);
            _updateService.StatusChanged += OnUpdateStatusChanged;

            _mainViewModel = new MainViewModel(_monitor);
            _mainWindow = new MainWindow(
                _monitor,
                _mainViewModel,
                ApplyWidgetFromDashboardAsync,
                RecoverWidgetAsync,
                MoveWidgetToCurrentMonitorAsync,
                ApplyActivityWidgetFromDashboardAsync,
                RecoverActivityWidgetAsync,
                _updateService,
                CheckForUpdatesAsync,
                ApplyUpdateAsync,
                SaveUpdatePreferencesAsync);
            _mainWindow.Closing += (_, args) =>
            {
                if (_isExiting) return;
                args.Cancel = true;
                _mainWindow.Hide();
            };

            var widgetPreferences = _monitor.State.Preferences.EffectiveWidget;
            _quickPopup = new QuickPopupWindow(
                _mainViewModel,
                ShowDashboard,
                ToggleWidgetAsync,
                SetWidgetModeAsync,
                ToggleWidgetLockAsync,
                ToggleWidgetAutoHideAsync,
                ToggleWidgetClickThroughAsync,
                RecoverWidgetAsync,
                ApplyUpdateAsync);
            _widgetWindow = new WidgetWindow(
                _monitor,
                widgetPreferences,
                SaveWidgetPreferencesAsync,
                ShowQuickViewNearCursor,
                ShowDashboard);
            _widgetWindow.ApplyPreferences(widgetPreferences);
            _activityWidgetWindow = new ActivityWidgetWindow(
                _activityMonitor,
                activityWidgetPreferences,
                _monitor.State.Preferences.Language,
                SaveActivityWidgetPreferencesAsync,
                ShowDashboard);
            _activityWidgetWindow.ApplyPreferences(
                activityWidgetPreferences,
                _monitor.State.Preferences.Language);
            _activityPreferenceSignature = ActivityPreferenceSignature(_monitor.State.Preferences);
            try
            {
                _widgetHotkey = new GlobalHotkeyHost(
                    HotkeyModifiers.Control | HotkeyModifiers.Shift,
                    System.Windows.Forms.Keys.U,
                    () => _ = RecoverAllWidgetsAsync());
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // The tray recovery action remains available if another app owns the shortcut.
            }

            CreateTrayIcon(_monitor.State.Preferences.Language);
            _codexResume = new CodexResumeController(
                _monitor,
                (title, body) => _trayIcon?.ShowNotification(title, body, ShowPausedThreads),
                new CodexResumeDiagnosticLog(Path.Combine(AppDataPaths.ForCurrentUser().RootDirectory,
                    "codex-resume.jsonl")).Write);
            _mainWindow.AttachCodexResume(_codexResume);
            _codexResume.Start();
            if (string.Equals(
                    Environment.GetEnvironmentVariable("AI_VITALS_SHOW_TRAY_MENU"),
                    "1",
                    StringComparison.Ordinal))
                _ = Dispatcher.BeginInvoke(ShowTrayMenu);

            StartUpdateChecks();

            if (!_monitor.State.Preferences.OnboardingCompleted)
            {
                var onboarding = new OnboardingWindow(_mainViewModel, CompleteOnboardingAsync);
                onboarding.ShowDialog();
            }

            if (!_monitor.State.Preferences.StartMinimized) ShowDashboard();
        }
        catch (Exception exception)
        {
            var language = _monitor?.State.Preferences.Language ?? "en";
            System.Windows.MessageBox.Show(
                string.Format(UiLanguageCatalog.Get(language, "AppStartFailed"), exception.Message),
                UiLanguageCatalog.Get(language, "AppStartFailedTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void OnMonitorStateChanged(object? sender, UsageMonitorState state)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => OnMonitorStateChanged(sender, state));
            return;
        }

        var appearance = AppearanceSignature(state.Preferences);
        if (_appliedAppearance != appearance)
        {
            WindowsAppearance.Apply(state.Preferences);
            _appliedAppearance = appearance;
            // A language change swaps the string resources; formatted update copy has to be rebuilt.
            RefreshUpdateSurfaces();
            _codexResume?.RefreshLanguage();
        }
        var trayPreferences = TrayPreferenceSignature(state.Preferences);
        if (_trayPreferenceSignature != trayPreferences)
        {
            _trayMenu?.UpdateState(
                state.Preferences.EffectiveWidget,
                state.Preferences.Theme,
                state.Preferences.EffectiveActivityWidget,
                IsActivityWidgetAvailable(state.Preferences));
            _trayPreferenceSignature = trayPreferences;
        }
        var activityPreferences = ActivityPreferenceSignature(state.Preferences);
        if (_activityPreferenceSignature != activityPreferences)
        {
            var widget = state.Preferences.EffectiveActivityWidget;
            _activityMonitor?.SetIncludedProviders(ToActivityProviders(widget.IncludedProviderIds!));
            _activityWidgetWindow?.ApplyPreferences(widget, state.Preferences.Language);
            _activityPreferenceSignature = activityPreferences;
        }

        var now = DateTimeOffset.UtcNow;
        var statusParts = state.LatestQuotaByProvider
            .OrderBy(item => item.Key)
            .Select(item =>
            {
                var bands = QuotaBandProjection.Project(item.Value, now);
                var values = bands.Where(band => band.IsCurrent).Select(band =>
                    $"{QuotaLabel(band)} {band.UsedPercentage:0.#}%");
                var valueText = string.Join(" / ", values);
                return string.IsNullOrEmpty(valueText)
                    ? $"{ProviderLabel(item.Key)} {Text("StaleDataStatus").ToLowerInvariant()}"
                    : $"{ProviderLabel(item.Key)} {valueText}";
            })
            .Where(item => !item.EndsWith(' '))
            .ToArray();
        var status = statusParts.Length == 0
            ? $"AI Vitals · {Text("AppWaitingData")}"
            : "AI Vitals · " + string.Join(" · ", statusParts);
        _trayIcon?.SetStatus(status);
    }

    private void CreateTrayIcon(string language)
    {
        _ = language;
        var widget = _monitor?.State.Preferences.EffectiveWidget ?? new WidgetPreferences();
        var theme = _monitor?.State.Preferences.Theme ?? "System";
        var activityWidget = _monitor?.State.Preferences.EffectiveActivityWidget ?? new ActivityWidgetPreferences();
        var activityAvailable = _monitor is not null && IsActivityWidgetAvailable(_monitor.State.Preferences);
        _trayMenu ??= new TrayMenuWindow(
            ShowDashboard,
            OpenSettings,
            ToggleWidgetAsync,
            SetWidgetModeAsync,
            ToggleWidgetLockAsync,
            ToggleWidgetAutoHideAsync,
            ToggleWidgetClickThroughAsync,
            RecoverWidgetAsync,
            MoveWidgetToCurrentMonitorAsync,
            ToggleActivityWidgetAsync,
            ToggleActivityWidgetLockAsync,
            ToggleActivityWidgetAutoHideAsync,
            ToggleActivityWidgetClickThroughAsync,
            RecoverActivityWidgetAsync,
            () => _activityMonitor?.Current,
            SetThemeAsync,
            ApplyUpdateAsync,
            ExitAsync);
        _trayMenu.UpdateState(widget, theme, activityWidget, activityAvailable);
        _trayIcon ??= new TrayIconHost(ShowQuickView, ShowDashboard, ShowTrayMenu, ShowUpdateSection);
        RefreshUpdateSurfaces();
        if (_monitor is not null) _trayPreferenceSignature = TrayPreferenceSignature(_monitor.State.Preferences);
    }

    private void ShowPausedThreads()
    {
        ShowDashboard();
        _mainWindow?.ShowSection(2);
    }

    private void ShowUpdateSection()
    {
        ShowDashboard();
        _mainWindow?.ShowSection(6);
    }

    /// <summary>
    /// Repaints every place a waiting update is advertised: the tray badge, the left-click quick view
    /// and the right-click menu. The dashboard keeps its own subscription to the update service.
    /// </summary>
    private void RefreshUpdateSurfaces()
    {
        var status = _updateService?.Status;
        _trayMenu?.UpdatePendingUpdate(status);
        _quickPopup?.UpdatePendingUpdate(status);
        _trayIcon?.SetUpdateAvailable(status is { IsPending: true });
    }

    private void ShowTrayMenu()
    {
        if (_trayIcon is not null) _trayMenu?.ShowAtTrayIcon(_trayIcon.GetAnchorBounds());
    }

    private void StartUpdateChecks()
    {
        if (_updateService is null || _updateService.Status.State == AppUpdateState.Unsupported) return;

        _updateTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = UpdateCheckSchedule.Interval
        };
        _updateTimer.Tick += (_, _) => _ = CheckForUpdatesAutomaticallyAsync();
        _updateTimer.Start();
        _ = CheckForUpdatesAutomaticallyAsync();
    }

    private Task CheckForUpdatesAutomaticallyAsync() =>
        _monitor?.State.Preferences.AutomaticUpdateCheckEnabled == true && _updateService is not null
            ? _updateService.CheckAsync(userInitiated: false)
            : Task.CompletedTask;

    private Task CheckForUpdatesAsync() =>
        _updateService?.CheckAsync(userInitiated: true) ?? Task.CompletedTask;

    private async Task ApplyUpdateAsync()
    {
        if (_updateService is null || !_updateService.Status.IsPending) return;

        // Close everything down first: the updater replaces files this process still holds open.
        await ReleaseResourcesAsync();
        await _updateService.ApplyAndRestartAsync();
    }

    private async Task SaveUpdatePreferencesAsync(bool automaticCheckEnabled, bool startWithWindows)
    {
        if (_monitor is null) return;
        ApplyStartupRegistration(startWithWindows);
        await _monitor.UpdatePreferencesAsync(current => current with
        {
            AutomaticUpdateCheckEnabled = automaticCheckEnabled,
            StartWithWindows = startWithWindows
        });
    }

    private void ApplyStartupRegistration(bool enabled)
    {
        if (_startupRegistration is not { IsSupported: true }) return;
        try
        {
            if (_startupRegistration.IsEnabled() != enabled) _startupRegistration.SetEnabled(enabled);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // A locked-down Run key only means the preference cannot be honoured on this machine.
        }
    }

    private void OnUpdateStatusChanged(object? sender, AppUpdateStatus status)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => OnUpdateStatusChanged(sender, status));
            return;
        }

        RefreshUpdateSurfaces();
        AnnounceUpdate(status);
    }

    /// <summary>
    /// One balloon per version. The status event repeats on every check, and a notification the user
    /// already dismissed should not come back until there is genuinely something new.
    /// </summary>
    private void AnnounceUpdate(AppUpdateStatus status)
    {
        if (!status.IsPending || string.IsNullOrWhiteSpace(status.AvailableVersion)) return;
        if (_announcedUpdateVersion == status.AvailableVersion) return;

        _announcedUpdateVersion = status.AvailableVersion;
        _trayIcon?.ShowUpdateNotification(
            Text("UpdateNotificationTitle"),
            string.Format(Text("UpdateNotificationBody"), status.AvailableVersion));
    }

    /// <summary>
    /// Migrates an installation that still points at the helper inside the application directory.
    /// The round trip restores the user's own status line first, so nothing is silently rewritten.
    /// </summary>
    private async Task MoveBridgeToStagedLocationAsync(string bridgeSourceDirectory)
    {
        if (_claudeInstaller is null || _bridgeStaging is not { IsStaged: true }) return;

        var legacyInstaller = new ClaudeCodeStatusLineInstaller(
            Path.Combine(bridgeSourceDirectory, ClaudeCodeBridgeStaging.HelperFileName));
        if (!await legacyInstaller.IsInstalledAsync()) return;
        if (await legacyInstaller.UninstallAsync() != ClaudeCodeIntegrationResult.Restored) return;
        await _claudeInstaller.InstallAsync();
    }

    private async Task SetThemeAsync(string theme)
    {
        if (_monitor is null) return;
        await _monitor.UpdatePreferencesAsync(current => current with { Theme = theme });
    }

    private void OpenSettings()
    {
        ShowDashboard();
        _mainWindow?.ShowSection(5);
    }

    private void OnSystemParametersChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs eventArgs)
    {
        if (_monitor is null || eventArgs.PropertyName is not (nameof(SystemParameters.HighContrast) or nameof(SystemParameters.ClientAreaAnimation)))
            return;
        WindowsAppearance.Apply(_monitor.State.Preferences);
        _appliedAppearance = AppearanceSignature(_monitor.State.Preferences);
    }

    private void ShowDashboard()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized) _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void ShowQuickView()
    {
        if (_trayIcon is not null) _quickPopup?.ShowAtAnchor(_trayIcon.GetAnchorBounds());
    }

    private void ShowQuickViewNearCursor() => _quickPopup?.ShowAtAnchor(
        new System.Drawing.Rectangle(System.Windows.Forms.Cursor.Position, System.Drawing.Size.Empty));

    private async Task ToggleWidgetAsync()
    {
        if (_widgetWindow is null) return;
        var preferences = _widgetWindow.Preferences with { IsVisible = !_widgetWindow.Preferences.IsVisible };
        _widgetWindow.ApplyPreferences(preferences);
        await SaveWidgetPreferencesAsync(preferences);
    }

    private async Task SetWidgetModeAsync(WidgetVisualMode mode)
    {
        if (_widgetWindow is null) return;
        var preferences = _widgetWindow.Preferences with { Mode = mode, IsVisible = true };
        _widgetWindow.ApplyPreferences(preferences);
        await SaveWidgetPreferencesAsync(preferences);
    }

    private async Task ToggleWidgetLockAsync()
    {
        if (_widgetWindow is null) return;
        var unlock = _widgetWindow.Preferences.IsLocked;
        var preferences = _widgetWindow.Preferences with
        {
            IsLocked = !unlock,
            IsClickThrough = unlock ? false : _widgetWindow.Preferences.IsClickThrough
        };
        _widgetWindow.ApplyPreferences(preferences);
        await SaveWidgetPreferencesAsync(preferences);
    }

    private async Task ToggleWidgetAutoHideAsync()
    {
        if (_widgetWindow is null) return;
        var enabled = !_widgetWindow.Preferences.AutoHideAtEdge;
        var preferences = _widgetWindow.Preferences with
        {
            IsVisible = true,
            AutoHideAtEdge = enabled,
            IsClickThrough = enabled ? false : _widgetWindow.Preferences.IsClickThrough
        };
        _widgetWindow.ApplyPreferences(preferences);
        await SaveWidgetPreferencesAsync(preferences);
    }

    private async Task ToggleWidgetClickThroughAsync()
    {
        if (_widgetWindow is null) return;
        var enabled = !_widgetWindow.Preferences.IsClickThrough;
        var preferences = _widgetWindow.Preferences with
        {
            IsVisible = true,
            IsLocked = enabled || _widgetWindow.Preferences.IsLocked,
            AutoHideAtEdge = enabled ? false : _widgetWindow.Preferences.AutoHideAtEdge,
            IsClickThrough = enabled
        };
        _widgetWindow.ApplyPreferences(preferences);
        await SaveWidgetPreferencesAsync(preferences);
    }

    private Task RecoverWidgetAsync() => _widgetWindow?.RecoverAsync() ?? Task.CompletedTask;

    /// <summary>
    /// The traffic light earns its tray tab once a provider integration is switched on in settings.
    /// Gating on the widget's own visibility instead would hide the tab that turns it back on.
    /// </summary>
    private static bool IsActivityWidgetAvailable(AppPreferences preferences)
    {
        var integrations = preferences.EffectiveActivityIntegrations;
        return integrations.ClaudeCodeEnabled || integrations.CodexEnabled;
    }

    private async Task ToggleActivityWidgetAsync()
    {
        if (_activityWidgetWindow is null) return;
        var preferences = _activityWidgetWindow.Preferences with
        {
            IsVisible = !_activityWidgetWindow.Preferences.IsVisible
        };
        ApplyActivityWidgetPreferences(preferences);
        await SaveActivityWidgetPreferencesAsync(preferences);
    }

    private async Task ToggleActivityWidgetLockAsync()
    {
        if (_activityWidgetWindow is null) return;
        var unlock = _activityWidgetWindow.Preferences.IsLocked;
        var preferences = _activityWidgetWindow.Preferences with
        {
            IsLocked = !unlock,
            IsClickThrough = unlock ? false : _activityWidgetWindow.Preferences.IsClickThrough
        };
        ApplyActivityWidgetPreferences(preferences);
        await SaveActivityWidgetPreferencesAsync(preferences);
    }

    private async Task ToggleActivityWidgetAutoHideAsync()
    {
        if (_activityWidgetWindow is null) return;
        var enabled = !_activityWidgetWindow.Preferences.AutoHideAtEdge;
        var preferences = _activityWidgetWindow.Preferences with
        {
            IsVisible = true,
            AutoHideAtEdge = enabled,
            IsClickThrough = enabled ? false : _activityWidgetWindow.Preferences.IsClickThrough
        };
        ApplyActivityWidgetPreferences(preferences);
        await SaveActivityWidgetPreferencesAsync(preferences);
    }

    private async Task ToggleActivityWidgetClickThroughAsync()
    {
        if (_activityWidgetWindow is null) return;
        var enabled = !_activityWidgetWindow.Preferences.IsClickThrough;
        var preferences = _activityWidgetWindow.Preferences with
        {
            IsVisible = true,
            IsLocked = enabled || _activityWidgetWindow.Preferences.IsLocked,
            AutoHideAtEdge = enabled ? false : _activityWidgetWindow.Preferences.AutoHideAtEdge,
            IsClickThrough = enabled
        };
        ApplyActivityWidgetPreferences(preferences);
        await SaveActivityWidgetPreferencesAsync(preferences);
    }

    private void ApplyActivityWidgetPreferences(ActivityWidgetPreferences preferences) =>
        _activityWidgetWindow?.ApplyPreferences(
            preferences,
            _monitor?.State.Preferences.Language ?? "en");

    private Task RecoverActivityWidgetAsync() =>
        _activityWidgetWindow?.RecoverAsync() ?? Task.CompletedTask;

    private async Task RecoverAllWidgetsAsync()
    {
        await RecoverWidgetAsync();
        await RecoverActivityWidgetAsync();
    }

    private Task MoveWidgetToCurrentMonitorAsync() =>
        _widgetWindow?.MoveToCurrentMonitorAsync() ?? Task.CompletedTask;

    private async Task ApplyWidgetFromDashboardAsync(WidgetPreferences widgetPreferences)
    {
        if (_widgetWindow is null) return;
        _widgetWindow.ApplyPreferences(widgetPreferences);
        await SaveWidgetPreferencesAsync(widgetPreferences);
    }

    private async Task ApplyActivityWidgetFromDashboardAsync(
        ActivityWidgetPreferences widgetPreferences,
        AgentActivityIntegrationPreferences integrations)
    {
        if (_monitor is null || _activityWidgetWindow is null || _activityMonitor is null) return;
        var previous = _monitor.State.Preferences.EffectiveActivityIntegrations;
        var previousLabels = _monitor.State.Preferences.EffectiveActivityWidget.ShowSessionLabels;
        ConfigureActivityInstallers(widgetPreferences.ShowSessionLabels);
        try
        {
            await ReconcileActivityHooksAsync(integrations);
        }
        catch
        {
            try
            {
                ConfigureActivityInstallers(previousLabels);
                await ReconcileActivityHooksAsync(previous);
            }
            catch
            {
                // The original exception is more useful; the next app start reconciles stored preferences.
            }
            throw;
        }

        var normalized = ActivityWidgetPreferenceRules.Normalize(widgetPreferences);
        _activityMonitor.SetIncludedProviders(ToActivityProviders(normalized.IncludedProviderIds!));
        _activityWidgetWindow.ApplyPreferences(normalized, _monitor.State.Preferences.Language);
        await _monitor.UpdatePreferencesAsync(current => current with
        {
            ActivityWidget = normalized,
            ActivityIntegrations = integrations
        });
    }

    private async Task CompleteOnboardingAsync()
    {
        if (_monitor is null) return;
        await _monitor.UpdatePreferencesAsync(current => current with { OnboardingCompleted = true });
        ShowDashboard();
    }

    private async Task SaveWidgetPreferencesAsync(WidgetPreferences widgetPreferences)
    {
        if (_monitor is null) return;
        await _monitor.UpdatePreferencesAsync(current => current with
        {
            Widget = WidgetPreferenceRules.Normalize(widgetPreferences)
        });
    }

    private async Task SaveActivityWidgetPreferencesAsync(ActivityWidgetPreferences widgetPreferences)
    {
        if (_monitor is null) return;
        await _monitor.UpdatePreferencesAsync(current => current with
        {
            ActivityWidget = ActivityWidgetPreferenceRules.Normalize(widgetPreferences)
        });
    }

    /// <summary>
    /// The helper command line carries the session-label flag, so changing that preference has to
    /// rebuild the installers before hooks are reconciled.
    /// </summary>
    private void ConfigureActivityInstallers(bool includeWorkspaceLabels)
    {
        if (_activityHelperPath is null) return;
        _claudeActivityInstaller = new AgentActivityHookInstaller(
            _activityHelperPath,
            AgentActivityHookInstaller.DefaultSettingsPath(AgentActivityProvider.ClaudeCode),
            AgentActivityProvider.ClaudeCode,
            includeWorkspaceLabels: includeWorkspaceLabels);
        _codexActivityInstaller = new AgentActivityHookInstaller(
            _activityHelperPath,
            AgentActivityHookInstaller.DefaultSettingsPath(AgentActivityProvider.Codex),
            AgentActivityProvider.Codex,
            includeWindowsCommand: true,
            includeWorkspaceLabels: includeWorkspaceLabels);
    }

    private async Task EnsureConfiguredActivityHooksAsync(AgentActivityIntegrationPreferences integrations)
    {
        if (integrations.ClaudeCodeEnabled && _claudeActivityInstaller is not null)
            await _claudeActivityInstaller.InstallAsync();
        if (integrations.CodexEnabled && _codexActivityInstaller is not null)
            await _codexActivityInstaller.InstallAsync();
    }

    private async Task ReconcileActivityHooksAsync(AgentActivityIntegrationPreferences integrations)
    {
        if (_claudeActivityInstaller is not null)
        {
            if (integrations.ClaudeCodeEnabled)
                await _claudeActivityInstaller.InstallAsync();
            else
                await _claudeActivityInstaller.UninstallAsync();
        }

        if (_codexActivityInstaller is not null)
        {
            if (integrations.CodexEnabled)
                await _codexActivityInstaller.InstallAsync();
            else
                await _codexActivityInstaller.UninstallAsync();
        }
    }

    private async Task ExitAsync()
    {
        await ReleaseResourcesAsync();
        _mainWindow?.Close();
        Shutdown();
    }

    private async Task ReleaseResourcesAsync()
    {
        if (_isExiting) return;
        _isExiting = true;

        _updateTimer?.Stop();
        _updateTimer = null;
        _codexResume?.Dispose();
        _codexResume = null;
        if (_updateService is not null) _updateService.StatusChanged -= OnUpdateStatusChanged;
        _trayIcon?.Dispose();
        _trayIcon = null;
        _trayMenu?.Close();
        _trayMenu = null;
        _widgetHotkey?.Dispose();
        _widgetHotkey = null;
        _widgetWindow?.DisposeViewModel();
        _widgetWindow?.Close();
        _widgetWindow = null;
        _activityWidgetWindow?.DisposeViewModel();
        _activityWidgetWindow?.Close();
        _activityWidgetWindow = null;
        if (_activityMonitor is not null)
        {
            await _activityMonitor.DisposeAsync();
            _activityMonitor = null;
        }
        _quickPopup?.Close();
        _quickPopup = null;
        _mainViewModel?.Dispose();
        _mainViewModel = null;
        _freshnessTimer?.Stop();
        _freshnessTimer = null;
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        if (_monitor is not null)
        {
            _monitor.StateChanged -= OnMonitorStateChanged;
            await _monitor.DisposeAsync();
        }
    }

    private static string ProviderLabel(string providerId) => ProviderCatalog.TrayName(providerId);

    private static string QuotaLabel(QuotaBandSnapshot band) => ProviderCatalog.ShortQuotaLabel(band);

    private string Text(string key) => UiLanguageCatalog.Get(_monitor?.State.Preferences.Language, key);

    private static string AppearanceSignature(AppPreferences preferences) =>
        $"{preferences.Language}|{preferences.Theme}|{SystemParameters.HighContrast}|{SystemParameters.ClientAreaAnimation}";

    private static string TrayPreferenceSignature(AppPreferences preferences)
    {
        var widget = preferences.EffectiveWidget;
        var activity = preferences.EffectiveActivityWidget;
        var integrations = preferences.EffectiveActivityIntegrations;
        return $"{preferences.Language}|{preferences.Theme}|{widget.IsVisible}|{widget.Mode}|{widget.IsLocked}|{widget.AutoHideAtEdge}|{widget.IsClickThrough}"
               + $"|{activity.IsVisible}|{activity.IsLocked}|{activity.AutoHideAtEdge}|{activity.IsClickThrough}|{integrations.ClaudeCodeEnabled}|{integrations.CodexEnabled}";
    }

    private static string ActivityPreferenceSignature(AppPreferences preferences)
    {
        var widget = preferences.EffectiveActivityWidget;
        var integrations = preferences.EffectiveActivityIntegrations;
        return $"{preferences.Language}|{widget.IsVisible}|{widget.IsLocked}|{widget.AutoHideAtEdge}|{widget.IsClickThrough}|{widget.Left}|{widget.Top}|{string.Join(',', widget.IncludedProviderIds!)}|{widget.ShowSessionLabels}|{integrations.ClaudeCodeEnabled}|{integrations.CodexEnabled}";
    }

    private static IEnumerable<AgentActivityProvider> ToActivityProviders(IEnumerable<string> providerIds) =>
        providerIds.Select(providerId => providerId.Equals("claude-code", StringComparison.OrdinalIgnoreCase)
            ? AgentActivityProvider.ClaudeCode
            : AgentActivityProvider.Codex);

}
