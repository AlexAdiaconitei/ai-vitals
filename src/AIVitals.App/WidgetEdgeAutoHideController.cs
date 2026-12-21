using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using AIVitals.Application;
using Forms = System.Windows.Forms;
using WpfPoint = System.Windows.Point;

namespace AIVitals.App;

internal sealed class WidgetEdgeAutoHideController : IDisposable
{
    private const double ExpandedShadowOpacity = 0.32;
    private static readonly TimeSpan CollapseDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan PointerPollInterval = TimeSpan.FromMilliseconds(90);
    private static readonly Duration SlideDuration = new(TimeSpan.FromMilliseconds(190));

    private readonly Window _window;
    private readonly FrameworkElement _surface;
    private readonly TranslateTransform _slideTransform;
    private readonly DropShadowEffect _shadow;
    private readonly UIElement _leftPeekHandle;
    private readonly UIElement _rightPeekHandle;
    private readonly DispatcherTimer _pointerTimer;
    private WidgetEdgeDock _dock;
    private DateTime? _pointerLeftAtUtc;
    private bool _enabled;
    private bool _isCollapsed;
    private bool _isDragging;
    private int _animationToken;

    public WidgetEdgeAutoHideController(
        Window window,
        FrameworkElement surface,
        TranslateTransform slideTransform,
        DropShadowEffect shadow,
        UIElement leftPeekHandle,
        UIElement rightPeekHandle)
    {
        _window = window;
        _surface = surface;
        _slideTransform = slideTransform;
        _shadow = shadow;
        _leftPeekHandle = leftPeekHandle;
        _rightPeekHandle = rightPeekHandle;
        _pointerTimer = new DispatcherTimer(DispatcherPriority.Normal, window.Dispatcher) { Interval = PointerPollInterval };
        _pointerTimer.Tick += OnPointerTick;
        _surface.MouseEnter += OnSurfaceMouseEnter;
    }

    public void Update(bool enabled, WidgetEdgeDock dock, bool collapseIfIdle, bool animateCollapse = true)
    {
        _enabled = enabled;
        _dock = dock;

        if (!enabled)
        {
            _isDragging = false;
            ApplyExpanded(animate: false);
            return;
        }

        if (_isDragging)
        {
            ApplyExpanded(animate: false);
            return;
        }

        if (_isCollapsed)
        {
            ApplyCollapsed(animate: false);
            return;
        }

        if (IsPointerInsideWindow())
        {
            ApplyExpanded(animate: false);
            return;
        }

        if (collapseIfIdle)
            ApplyCollapsed(animate: animateCollapse);
        else
            ApplyExpanded(animate: false);
    }

    public void BeginDrag()
    {
        _isDragging = true;
        if (_enabled) ApplyExpanded(animate: false);
    }

    public void EndDrag(WidgetEdgeDock dock)
    {
        _isDragging = false;
        _dock = dock;
        _pointerLeftAtUtc = null;
    }

    public void Dispose()
    {
        _pointerTimer.Stop();
        _pointerTimer.Tick -= OnPointerTick;
        _surface.MouseEnter -= OnSurfaceMouseEnter;
    }

    private void OnSurfaceMouseEnter(object sender, System.Windows.Input.MouseEventArgs eventArgs)
    {
        if (_enabled && _isCollapsed) ApplyExpanded(animate: true);
    }

    private void OnPointerTick(object? sender, EventArgs eventArgs)
    {
        if (!_enabled || _isCollapsed || _isDragging || IsPointerInsideWindow())
        {
            _pointerLeftAtUtc = null;
            return;
        }

        var now = DateTime.UtcNow;
        _pointerLeftAtUtc ??= now;
        if (now - _pointerLeftAtUtc.Value >= CollapseDelay)
            ApplyCollapsed(animate: true);
    }

    private bool IsPointerInsideWindow()
    {
        if (!_window.IsVisible || PresentationSource.FromVisual(_window) is null) return false;
        var cursor = Forms.Cursor.Position;
        var local = _window.PointFromScreen(new WpfPoint(cursor.X, cursor.Y));
        return local.X >= -2 && local.Y >= -2 && local.X <= _window.ActualWidth + 2 && local.Y <= _window.ActualHeight + 2;
    }

    private void ApplyExpanded(bool animate)
    {
        _isCollapsed = false;
        _pointerLeftAtUtc = null;
        if (_enabled) _pointerTimer.Start();
        else _pointerTimer.Stop();

        var token = ++_animationToken;
        _shadow.Opacity = ExpandedShadowOpacity;
        UpdatePeekHandles(visible: false);

        if (animate && WindowsAppearance.MotionEnabled)
        {
            var animation = CreateSlideAnimation(0);
            animation.Completed += (_, _) =>
            {
                if (token != _animationToken) return;
                _slideTransform.BeginAnimation(TranslateTransform.XProperty, null);
                _slideTransform.X = 0;
            };
            _slideTransform.BeginAnimation(TranslateTransform.XProperty, animation);
            return;
        }

        _slideTransform.BeginAnimation(TranslateTransform.XProperty, null);
        _slideTransform.X = 0;
    }

    private void ApplyCollapsed(bool animate)
    {
        _isCollapsed = true;
        _pointerLeftAtUtc = null;
        _pointerTimer.Stop();
        var targetX = _dock.CollapsedOffsetX;
        var token = ++_animationToken;

        if (animate && WindowsAppearance.MotionEnabled)
        {
            var animation = CreateSlideAnimation(targetX);
            animation.Completed += (_, _) =>
            {
                if (token != _animationToken || !_isCollapsed || !_enabled) return;
                _slideTransform.BeginAnimation(TranslateTransform.XProperty, null);
                _slideTransform.X = targetX;
                _shadow.Opacity = 0;
                UpdatePeekHandles(visible: true);
            };
            _slideTransform.BeginAnimation(TranslateTransform.XProperty, animation);
            return;
        }

        _slideTransform.BeginAnimation(TranslateTransform.XProperty, null);
        _slideTransform.X = targetX;
        _shadow.Opacity = 0;
        UpdatePeekHandles(visible: true);
    }

    private void UpdatePeekHandles(bool visible)
    {
        if (!visible)
        {
            _leftPeekHandle.Visibility = Visibility.Collapsed;
            _rightPeekHandle.Visibility = Visibility.Collapsed;
            return;
        }

        _leftPeekHandle.Visibility = _dock.Edge == WidgetDockEdge.Right ? Visibility.Visible : Visibility.Collapsed;
        _rightPeekHandle.Visibility = _dock.Edge == WidgetDockEdge.Left ? Visibility.Visible : Visibility.Collapsed;
    }

    private static DoubleAnimation CreateSlideAnimation(double to) => new()
    {
        To = to,
        Duration = SlideDuration,
        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
    };
}
