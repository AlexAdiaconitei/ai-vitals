using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Size = System.Windows.Size;

namespace AIVitals.App;

public sealed class ActivityRingsIcon : FrameworkElement
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SvgLogoSource> Sources = new();

    public static readonly DependencyProperty OuterBrushProperty = BrushProperty(nameof(OuterBrush));
    public static readonly DependencyProperty MiddleBrushProperty = BrushProperty(nameof(MiddleBrush));
    public static readonly DependencyProperty InnerBrushProperty = BrushProperty(nameof(InnerBrush));
    public static readonly DependencyProperty TrackBrushProperty = BrushProperty(nameof(TrackBrush));

    public Brush OuterBrush { get => (Brush)GetValue(OuterBrushProperty); set => SetValue(OuterBrushProperty, value); }
    public Brush MiddleBrush { get => (Brush)GetValue(MiddleBrushProperty); set => SetValue(MiddleBrushProperty, value); }
    public Brush InnerBrush { get => (Brush)GetValue(InnerBrushProperty); set => SetValue(InnerBrushProperty, value); }
    public Brush TrackBrush { get => (Brush)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 32 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 32 : availableSize.Height);

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var small = Math.Min(ActualWidth, ActualHeight) < 32;
        var canvas = TryFindResource("CanvasBrush") as SolidColorBrush;
        var dark = canvas is null || canvas.Color.R + canvas.Color.G + canvas.Color.B < 384;
        var asset = (small, dark) switch
        {
            (true, true) => "Brand/symbol-small-on-dark.svg",
            (true, false) => "Brand/symbol-small.svg",
            (false, true) => "Brand/symbol-on-dark.svg",
            _ => "AppIcon.svg"
        };
        var source = Sources.GetOrAdd(asset, name =>
            SvgLogo.ReadSource(new Uri($"pack://application:,,,/AIVitals.App;component/Assets/{name}"))
                ?? throw new InvalidOperationException($"Brand asset '{name}' is missing."));
        SvgLogo.DrawSource(drawingContext, source, ActualWidth, ActualHeight,
            SystemParameters.HighContrast ? index => index switch
            {
                0 => TrackBrush,
                1 => OuterBrush,
                2 => MiddleBrush,
                _ => InnerBrush
            } : null);
    }

    private static DependencyProperty BrushProperty(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(ActivityRingsIcon),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
}
