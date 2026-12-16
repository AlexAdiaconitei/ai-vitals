using System.Globalization;
using System.Windows.Media;
using AIVitals.Application;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;

namespace AIVitals.App;

public sealed record ProviderDefinition(
    string Id,
    string DisplayName,
    string TrayName,
    string WidgetShortName,
    string LogoResourcePath,
    string AccentBrushKey,
    string LogoBrushKey,
    string FallbackHex,
    string DefaultStatusKey,
    string? HelpTextKey = null);

internal static class ProviderCatalog
{
    public static readonly IReadOnlyList<ProviderDefinition> All =
    [
        new("codex", "Codex", "Codex", "CODEX", "Assets/Providers/codex-dark.svg", "CodexBrush", "CodexBrush", "#3D8BFF", "StatusStarting"),
        new("claude-code", "Claude Code", "Claude", "CLAUDE", "Assets/Providers/claude-ai.svg", "WarmBrush", "ClaudeBrandBrush", "#FF9B2F", "StatusNoActivity", "ClaudeQuotaRefreshHelp"),
        new("antigravity", "Antigravity", "Antigravity", "ANTIGRAVITY", "Assets/Providers/antigravity.svg", "AntigravityBrush", "AntigravityBrush", "#A57BFF", "StatusWaiting", "AntigravityQuotaHelp"),
        new("gemini", "Gemini", "Gemini", "GEMINI", "Assets/Providers/gemini.svg", "GeminiBrush", "GeminiBrush", "#34D399", "StatusWaiting", "GeminiQuotaHelp")
    ];

    public static ProviderDefinition? Find(string? providerId) =>
        string.IsNullOrWhiteSpace(providerId)
            ? null
            : All.FirstOrDefault(item => item.Id.Equals(providerId, StringComparison.OrdinalIgnoreCase));

    public static string DisplayName(string? providerId) =>
        Find(providerId)?.DisplayName ?? (string.IsNullOrWhiteSpace(providerId) ? "—" : providerId);

    public static string TrayName(string providerId) =>
        Find(providerId)?.TrayName ?? providerId;

    public static string WidgetShortName(string providerId) =>
        Find(providerId)?.WidgetShortName ?? providerId.Replace('-', ' ').ToUpperInvariant();

    public static Uri LogoUri(string providerId)
    {
        var path = Find(providerId)?.LogoResourcePath ?? "Assets/Providers/codex-dark.svg";
        return new Uri($"pack://application:,,,/AIVitals.App;component/{path}", UriKind.Absolute);
    }

    public static MediaBrush ResolveAccentBrush(string providerId)
    {
        var definition = Find(providerId);
        var key = definition?.AccentBrushKey ?? "CodexBrush";
        var fallback = definition?.FallbackHex ?? "#3D8BFF";
        return System.Windows.Application.Current?.Resources[key] as MediaBrush
            ?? new SolidColorBrush((MediaColor)MediaColorConverter.ConvertFromString(fallback));
    }

    public static MediaBrush ResolveLogoBrush(string providerId)
    {
        var definition = Find(providerId);
        var key = definition?.LogoBrushKey ?? "CodexBrush";
        return System.Windows.Application.Current?.Resources[key] as MediaBrush
            ?? ResolveAccentBrush(providerId);
    }

    public static string ShortQuotaLabel(QuotaBandSnapshot band)
    {
        var variant = QuotaSourceMetadata.Variant(band.Observation.Source);
        switch (variant)
        {
            case "apps": return "W·A";
            case "sonnet": return "W·S";
            case "opus": return "W·O";
            case "3p":
                return band.Period == QuotaPeriod.FiveHours ? "5H·3P" : "W·3P";
        }

        if (variant is not null)
            return FormatShortVariant(variant);

        return band.Period switch
        {
            QuotaPeriod.FiveHours => "5H",
            QuotaPeriod.Daily => "D",
            QuotaPeriod.Weekly => "W",
            QuotaPeriod.Monthly => "M",
            QuotaPeriod.Custom when band.Duration is { TotalDays: >= 1 } duration => $"{duration.TotalDays:0}D",
            QuotaPeriod.Custom when band.Duration is { } duration => $"{duration.TotalHours:0}H",
            _ => "Q"
        };
    }

    public static string FormatVariantLabel(string? variant) => variant switch
    {
        null => string.Empty,
        "apps" => "Apps",
        "sonnet" => "Sonnet",
        "opus" => "Opus",
        "3p" => "Claude / GPT",
        _ => string.Join(' ', variant.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(part.ToLowerInvariant())))
    };

    private static string FormatShortVariant(string variant)
    {
        var label = FormatVariantLabel(variant);
        return label.Length <= 8 ? label : label[..8];
    }
}
