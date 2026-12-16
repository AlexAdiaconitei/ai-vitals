using System.Globalization;
using System.Windows;
using System.Windows.Media;
using AIVitals.Application;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaFlowDirection = System.Windows.FlowDirection;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace AIVitals.App;

internal static class WidgetGeometry
{
    private static readonly Typeface MonoSemiBold = new(
        new MediaFontFamily("Cascadia Mono, Consolas"),
        FontStyles.Normal,
        FontWeights.SemiBold,
        FontStretches.Normal);

    private static readonly Typeface UiRegular = new(
        new MediaFontFamily("Segoe UI Variable Text, Segoe UI"),
        FontStyles.Normal,
        FontWeights.Normal,
        FontStretches.Normal);

    public static (double Width, double Height) Calculate(WidgetViewModel viewModel, WidgetPreferences preferences)
    {
        var count = Math.Clamp(viewModel.Connections.Count, 1, 4);
        return preferences.Mode switch
        {
            WidgetVisualMode.Rings when count <= 1 => (146, 178),
            WidgetVisualMode.Rings when count <= 2 => (274, 178),
            WidgetVisualMode.Rings => (274, 294),
            WidgetVisualMode.HorizontalBars => (420, 58 + viewModel.TotalBandCount * 17 + count * 4),
            WidgetVisualMode.VerticalBars => (Math.Max(104, 34 + viewModel.VerticalContentWidth), 420),
            WidgetVisualMode.CompactHorizontal => CalculateCompactHorizontal(viewModel),
            WidgetVisualMode.CompactVertical => CalculateCompactVertical(viewModel),
            _ => (274, 178)
        };
    }

    private static (double Width, double Height) CalculateCompactHorizontal(WidgetViewModel viewModel)
    {
        var usedWidth = MeasureText(viewModel.CompactUsedLabel, UiRegular, 10);
        var itemsWidth = viewModel.Connections.Sum(connection =>
            72 + MeasureText(connection.CompactHorizontalText, MonoSemiBold, 10.5));
        var width = Math.Ceiling(86 + usedWidth + itemsWidth);
        return (Math.Max(220, width), 46);
    }

    private static (double Width, double Height) CalculateCompactVertical(WidgetViewModel viewModel)
    {
        var maxLineWidth = viewModel.Connections
            .SelectMany(connection => connection.CompactVerticalLines)
            .Select(line => MeasureText(line.Text, MonoSemiBold, line.IsSecondary ? 8.5 : 9.5))
            .DefaultIfEmpty(64)
            .Max();
        var width = Math.Ceiling(Math.Clamp(maxLineWidth + 40, 112, 168));
        var contentHeight = viewModel.Connections.Sum(connection =>
            28 + Math.Max(1, connection.CompactVerticalLines.Count) * 13);
        return (width, Math.Max(92, 56 + contentHeight));
    }

    private static double MeasureText(string text, Typeface typeface, double fontSize)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            MediaFlowDirection.LeftToRight,
            typeface,
            fontSize,
            MediaBrushes.White,
            1.0);
        return formatted.WidthIncludingTrailingWhitespace;
    }
}
