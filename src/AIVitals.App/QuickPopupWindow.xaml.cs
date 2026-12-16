using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using AIVitals.Application;
using AIVitals.Platform.Windows;
using InputKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfKey = System.Windows.Input.Key;

namespace AIVitals.App;

public partial class QuickPopupWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Action _showDashboard;
    private readonly Func<Task> _toggleWidget;
    private readonly Func<WidgetVisualMode, Task> _setWidgetMode;
    private readonly Func<Task> _toggleWidgetLock;
    private readonly Func<Task> _toggleAutoHide;
    private readonly Func<Task> _toggleClickThrough;
    private readonly Func<Task> _recoverWidget;
    private readonly Func<Task> _applyUpdate;
    private AppUpdateStatus? _pendingUpdate;
    private System.Drawing.Rectangle _anchor;

    public QuickPopupWindow(
        MainViewModel viewModel,
        Action showDashboard,
        Func<Task> toggleWidget,
        Func<WidgetVisualMode, Task> setWidgetMode,
        Func<Task> toggleWidgetLock,
        Func<Task> toggleAutoHide,
        Func<Task> toggleClickThrough,
        Func<Task> recoverWidget,
        Func<Task> applyUpdate)
    {
        _viewModel = viewModel;
        _showDashboard = showDashboard;
        _toggleWidget = toggleWidget;
        _setWidgetMode = setWidgetMode;
        _toggleWidgetLock = toggleWidgetLock;
        _toggleAutoHide = toggleAutoHide;
        _toggleClickThrough = toggleClickThrough;
        _recoverWidget = recoverWidget;
        _applyUpdate = applyUpdate;
        InitializeComponent();
        DataContext = viewModel;
        RefreshWidgetControls();
        Deactivated += (_, _) => Hide();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(() => PositionAtAnchor());
    }

    /// <summary>
    /// The quick view is the left-click surface, so it carries the same pending-update entry as the
    /// tray menu instead of making the user find the right-click menu or the dashboard.
    /// </summary>
    public void UpdatePendingUpdate(AppUpdateStatus? status)
    {
        _pendingUpdate = status;
        ApplyPendingUpdate();
    }

    private void ApplyPendingUpdate()
    {
        var pending = _pendingUpdate is { IsPending: true };
        UpdateBanner.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
        if (!pending) return;

        var format = System.Windows.Application.Current?.TryFindResource("UpdateReadyBanner") as string;
        UpdateBannerText.Text = string.Format(format ?? "{0}", _pendingUpdate!.AvailableVersion);
    }

    public void ShowAtAnchor(System.Drawing.Rectangle anchor)
    {
        _anchor = anchor;
        RefreshWidgetControls();
        ApplyPendingUpdate();
        new WindowInteropHelper(this).EnsureHandle();
        PositionAtAnchor();
        if (!IsVisible) Show();
        PositionAtAnchor();
        Activate();
        Focus();
    }

    private void PositionAtAnchor() =>
        TrayPopupPlacement.Position(new WindowInteropHelper(this).Handle, _anchor);

    private void OnClose(object sender, RoutedEventArgs eventArgs) => Hide();

    private void OnOpenDashboard(object sender, RoutedEventArgs eventArgs)
    {
        Hide();
        _showDashboard();
    }

    private async void OnToggleWidget(object sender, RoutedEventArgs eventArgs) { await _toggleWidget(); RefreshWidgetControls(); }
    private async void OnWidgetRings(object sender, RoutedEventArgs eventArgs) { await _setWidgetMode(WidgetVisualMode.Rings); RefreshWidgetControls(); }
    private async void OnWidgetHorizontal(object sender, RoutedEventArgs eventArgs) { await _setWidgetMode(WidgetVisualMode.HorizontalBars); RefreshWidgetControls(); }
    private async void OnWidgetVertical(object sender, RoutedEventArgs eventArgs) { await _setWidgetMode(WidgetVisualMode.VerticalBars); RefreshWidgetControls(); }
    private async void OnWidgetCompactHorizontal(object sender, RoutedEventArgs eventArgs) { await _setWidgetMode(WidgetVisualMode.CompactHorizontal); RefreshWidgetControls(); }
    private async void OnWidgetCompactVertical(object sender, RoutedEventArgs eventArgs) { await _setWidgetMode(WidgetVisualMode.CompactVertical); RefreshWidgetControls(); }
    private async void OnToggleWidgetLock(object sender, RoutedEventArgs eventArgs) { await _toggleWidgetLock(); RefreshWidgetControls(); }
    private async void OnToggleAutoHide(object sender, RoutedEventArgs eventArgs) { await _toggleAutoHide(); RefreshWidgetControls(); }
    private async void OnToggleClickThrough(object sender, RoutedEventArgs eventArgs) { await _toggleClickThrough(); RefreshWidgetControls(); }
    private async void OnRecoverWidget(object sender, RoutedEventArgs eventArgs) { await _recoverWidget(); RefreshWidgetControls(); }
    private async void OnApplyUpdate(object sender, RoutedEventArgs eventArgs) { Hide(); await _applyUpdate(); }

    private void RefreshWidgetControls()
    {
        var widget = _viewModel.WidgetPreferences;
        WidgetVisibilityGlyph.Kind = widget.IsVisible ? WidgetGlyphKind.Visible : WidgetGlyphKind.Hidden;
        WidgetLockGlyph.Kind = widget.IsLocked ? WidgetGlyphKind.Locked : WidgetGlyphKind.Unlocked;
        WidgetAutoHideGlyph.Kind = widget.AutoHideAtEdge ? WidgetGlyphKind.AutoHideOn : WidgetGlyphKind.AutoHideOff;
        WidgetClickThroughGlyph.Kind = widget.IsClickThrough ? WidgetGlyphKind.ClickThroughOn : WidgetGlyphKind.ClickThroughOff;
        Select(ToggleWidgetButton, widget.IsVisible);
        Select(LockWidgetButton, widget.IsLocked);
        Select(AutoHideWidgetButton, widget.AutoHideAtEdge);
        Select(ClickThroughButton, widget.IsClickThrough);
        Select(RingsButton, widget.Mode == WidgetVisualMode.Rings);
        Select(HorizontalButton, widget.Mode == WidgetVisualMode.HorizontalBars);
        Select(VerticalButton, widget.Mode == WidgetVisualMode.VerticalBars);
        Select(CompactHorizontalButton, widget.Mode == WidgetVisualMode.CompactHorizontal);
        Select(CompactVerticalButton, widget.Mode == WidgetVisualMode.CompactVertical);
    }

    private static void Select(System.Windows.Controls.Button button, bool selected)
    {
        button.SetResourceReference(BackgroundProperty, selected ? "SelectionBrush" : "WidgetSurfaceBrush");
        button.SetResourceReference(BorderBrushProperty, selected ? "CodexBrush" : "LineBrush");
    }

    private void OnPreviewKeyDown(object sender, InputKeyEventArgs eventArgs)
    {
        if (eventArgs.Key != WpfKey.Escape) return;
        Hide();
        eventArgs.Handled = true;
    }
}
