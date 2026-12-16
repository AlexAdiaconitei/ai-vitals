using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using AIVitals.Application;

namespace AIVitals.App;

internal sealed class WidgetEdgeAutoHideController : IDisposable
{
    private const double ExpandedShadowOpacity = 0.32;
    private static readonly TimeSpan CollapseDelay = TimeSpan.FromMilliseconds(280);
    private static readonly Duration SlideDuration = new(TimeSpan.FromMilliseconds(190));

    private readonly FrameworkElement _surface;
    private readonly TranslateTransform _slideTransform;
    private readonly DropShadowEffect _shadow;
    private readonly UIElement _leftPeekHandle;
    private readonly UIElement _rightPeekHandle;
    private readonly DispatcherTimer _collapseTimer;
    private WidgetEdgeDock _dock;
    private bool _enabled;
    private bool _isCollapsed;
    private bool _isDragging;
    private int _animationToken;

    public WidgetEdgeAutoHideController(
        FrameworkElement surface,
        TranslateTransform slideTransform,
        DropShadowEffect shadow,
        UIElement leftPeekHandle,
        UIElement rightPeekHandle,
        Dispatcher dispatcher)
    {
        _surface = surface;
        _slideTransform = slideTransform;
        _shadow = shadow;
        _leftPeekHandle = leftPeekHandle;
        _rightPeekHandle = rightPeekHandle;
        _collapseTimer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = CollapseDelay };
        _collapseTimer.Tick += OnCollapseTick;
        _surface.MouseEnter += OnSurfaceMouseEnter;
        _surface.MouseLeave += OnSurfaceMouseLeave;
    }

    public void Update(bool enabled, WidgetEdgeDock dock, bool collapseIfIdle, bool animateCollapse = true)
    {
        _enabled = enabled;
        _dock = dock;

        if (!enabled)
        {
            _collapseTimer.Stop();
            _isDragging = false;
            ApplyExpanded(animate: false);
            return;
        }

        if (_isDragging || _surface.IsMouseOver)
        {
            _collapseTimer.Stop();
            ApplyExpanded(animate: false);
            return;
        }

        if (_isCollapsed)
        {
            ApplyCollapsed(animate: false);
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
        _collapseTimer.Stop();
        if (_enabled) ApplyExpanded(animate: false);
    }

    public void EndDrag(WidgetEdgeDock dock)
    {
        _isDragging = false;
        _dock = dock;
        if (!_enabled) return;

        if (!_surface.IsMouseOver)
            _collapseTimer.Start();
    }

    public void Dispose()
    {
        _collapseTimer.Stop();
        _collapseTimer.Tick -= OnCollapseTick;
        _surface.MouseEnter -= OnSurfaceMouseEnter;
        _surface.MouseLeave -= OnSurfaceMouseLeave;
    }

    private void OnSurfaceMouseEnter(object sender, System.Windows.Input.MouseEventArgs eventArgs)
    {
        if (!_enabled) return;
        _collapseTimer.Stop();
        if (_isCollapsed) ApplyExpanded(animate: true);
    }

    private void OnSurfaceMouseLeave(object sender, System.Windows.Input.MouseEventArgs eventArgs)
    {
        if (!_enabled || _isDragging) return;
        _collapseTimer.Stop();
        _collapseTimer.Start();
    }

    private void OnCollapseTick(object? sender, EventArgs eventArgs)
    {
        _collapseTimer.Stop();
        if (!_enabled || _isDragging || _surface.IsMouseOver) return;
        ApplyCollapsed(animate: true);
    }

    private void ApplyExpanded(bool animate)
    {
        _isCollapsed = false;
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
