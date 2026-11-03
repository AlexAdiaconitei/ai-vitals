using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Size = System.Windows.Size;

namespace AIVitals.App;

internal sealed record SvgLogoLayer(Geometry Geometry, Brush Fill, double Opacity);
internal sealed record SvgLogoSource(Rect ViewBox, IReadOnlyList<SvgLogoLayer> Layers);

public sealed class SvgLogo : FrameworkElement
{
    private SvgLogoSource? _source;

    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(Uri), typeof(SvgLogo),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnSourceChanged));

    public static readonly DependencyProperty TintProperty = DependencyProperty.Register(
        nameof(Tint), typeof(Brush), typeof(SvgLogo),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Uri? Source { get => (Uri?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public Brush? Tint { get => (Brush?)GetValue(TintProperty); set => SetValue(TintProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 24 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 24 : availableSize.Height);

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (_source is not null) DrawSource(drawingContext, _source, ActualWidth, ActualHeight, _ => Tint);
    }

    internal static void DrawSource(DrawingContext context, SvgLogoSource source, double width, double height,
        Func<int, Brush?>? overrideBrush = null)
    {
        if (width <= 0 || height <= 0) return;
        var box = source.ViewBox;
        var scale = Math.Min(width / box.Width, height / box.Height);
        var x = (width - box.Width * scale) / 2 - box.X * scale;
        var y = (height - box.Height * scale) / 2 - box.Y * scale;
        context.PushTransform(new MatrixTransform(new Matrix(scale, 0, 0, scale, x, y)));
        for (var index = 0; index < source.Layers.Count; index++)
        {
            var layer = source.Layers[index];
            context.PushOpacity(layer.Opacity);
            context.DrawGeometry(overrideBrush?.Invoke(index) ?? layer.Fill, null, layer.Geometry);
            context.Pop();
        }
        context.Pop();
    }

    private static void OnSourceChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs eventArgs)
    {
        var logo = (SvgLogo)dependencyObject;
        logo._source = logo.Source is { } source ? ReadSource(source) : null;
    }

    internal static SvgLogoSource? ReadSource(Uri source)
    {
        var resource = System.Windows.Application.GetResourceStream(source);
        if (resource is null) return null;
        using var stream = resource.Stream;
        var root = XDocument.Load(stream).Root;
        if (root is null) return null;

        var viewBox = Rect.Parse(root.Attribute("viewBox")?.Value ?? "0 0 24 24");
        var layers = new List<SvgLogoLayer>();
        foreach (var path in root.Descendants().Where(element => element.Name.LocalName == "path"))
        {
            var data = path.Attribute("d")?.Value;
            var fill = path.Attribute("fill")?.Value ?? root.Attribute("fill")?.Value ?? "black";
            if (string.IsNullOrWhiteSpace(data) || fill == "none") continue;
            var geometry = PathGeometry.CreateFromGeometry(Geometry.Parse(data));
            geometry.FillRule = (path.Attribute("fill-rule")?.Value ?? root.Attribute("fill-rule")?.Value) == "evenodd"
                ? FillRule.EvenOdd : FillRule.Nonzero;
            geometry.Freeze();
            Brush brush;
            try { brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fill)); }
            catch (FormatException) { brush = Brushes.Black; }
            if (brush.CanFreeze) brush.Freeze();
            var opacity = ReadOpacity(path, "fill-opacity") * ReadOpacity(path, "opacity") * ReadOpacity(root, "opacity");
            layers.Add(new SvgLogoLayer(geometry, brush, opacity));
        }
        return new SvgLogoSource(viewBox, layers);
    }

    private static double ReadOpacity(XElement element, string name) =>
        double.TryParse(element.Attribute(name)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var opacity)
            && double.IsFinite(opacity) ? Math.Clamp(opacity, 0, 1) : 1;
}
