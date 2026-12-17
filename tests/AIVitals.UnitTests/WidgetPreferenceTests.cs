using AIVitals.Application;

namespace AIVitals.UnitTests;

public sealed class WidgetPreferenceTests
{
    [Fact]
    public void Defaults_pin_both_current_providers()
    {
        var preferences = new AppPreferences().EffectiveWidget;

        Assert.Equal(["codex", "claude-code"], preferences.PinnedProviderIds!);
        Assert.True(preferences.IsVisible);
        Assert.Equal(WidgetVisualMode.Rings, preferences.Mode);
    }

    [Fact]
    public void Activity_widget_and_hooks_are_opt_in_and_start_without_a_false_green_state()
    {
        var preferences = new AppPreferences();

        Assert.False(preferences.EffectiveActivityWidget.IsVisible);
        Assert.Equal(["codex", "claude-code"], preferences.EffectiveActivityWidget.IncludedProviderIds!);
        Assert.False(preferences.EffectiveActivityIntegrations.ClaudeCodeEnabled);
        Assert.False(preferences.EffectiveActivityIntegrations.CodexEnabled);
    }

    [Fact]
    public void Activity_widget_normalization_rejects_unknown_providers_and_locks_click_through()
    {
        var normalized = ActivityWidgetPreferenceRules.Normalize(new ActivityWidgetPreferences(
            IsClickThrough: true,
            IncludedProviderIds: ["Claude-Code", "private-agent", "CODEX", "codex"]));

        Assert.True(normalized.IsLocked);
        Assert.Equal(["claude-code", "codex"], normalized.IncludedProviderIds!);
    }

    [Fact]
    public void Normalization_limits_connections_and_makes_click_through_recoverable()
    {
        var normalized = WidgetPreferenceRules.Normalize(new WidgetPreferences(
            IsLocked: false,
            IsClickThrough: true,
            PinnedProviderIds: ["codex", "CODEX", "claude-code", "third", "fourth", "fifth"]));

        Assert.True(normalized.IsLocked);
        Assert.Equal(["codex", "claude-code", "third", "fourth"], normalized.PinnedProviderIds!);
    }

    [Fact]
    public void Placement_snaps_to_edges_and_stays_inside_the_selected_monitor()
    {
        WidgetBounds[] monitors =
        [
            new(0, 0, 1920, 1040),
            new(1920, 0, 2560, 1400)
        ];

        var placement = WidgetPlacement.Normalize(4231, 1387, 240, 160, monitors);

        Assert.Equal(4240, placement.Left);
        Assert.Equal(1240, placement.Top);
    }

    [Fact]
    public void Placement_recovers_from_a_disconnected_monitor()
    {
        WidgetBounds[] remainingMonitor = [new(0, 0, 1920, 1040)];

        var placement = WidgetPlacement.Normalize(4000, 200, 240, 160, remainingMonitor);

        Assert.Equal(1680, placement.Left);
        Assert.Equal(200, placement.Top);
    }

    [Fact]
    public void Placement_can_move_to_the_monitor_containing_the_pointer()
    {
        WidgetBounds[] monitors =
        [
            new(-1920, 0, 1920, 1040),
            new(0, 0, 2560, 1400)
        ];

        var placement = WidgetPlacement.MoveToMonitor(
            pointerX: 800,
            pointerY: 500,
            width: 340,
            height: 230,
            monitors);

        Assert.Equal(2196, placement.Left);
        Assert.Equal(24, placement.Top);
    }

    [Fact]
    public void Auto_hide_at_edge_disables_click_through_for_both_widgets()
    {
        var quota = WidgetPreferenceRules.Normalize(new WidgetPreferences(
            IsClickThrough: true,
            AutoHideAtEdge: true));
        var activity = ActivityWidgetPreferenceRules.Normalize(new ActivityWidgetPreferences(
            IsClickThrough: true,
            AutoHideAtEdge: true));

        Assert.True(quota.AutoHideAtEdge);
        Assert.False(quota.IsClickThrough);
        Assert.True(activity.AutoHideAtEdge);
        Assert.False(activity.IsClickThrough);
    }

    [Fact]
    public void Edge_dock_chooses_left_or_right_edge_and_leaves_visible_peek_strip()
    {
        WidgetBounds[] monitors =
        [
            new(0, 0, 1920, 1040),
            new(1920, 0, 2560, 1400)
        ];

        var leftDock = WidgetPlacement.CalculateEdgeDock(120, 300, 300, 170, monitors);
        var rightDock = WidgetPlacement.CalculateEdgeDock(1500, 300, 300, 170, monitors);

        Assert.Equal(WidgetDockEdge.Left, leftDock.Edge);
        Assert.Equal(0, leftDock.DockedBounds.Left);
        Assert.Equal(300, leftDock.DockedBounds.Top);
        Assert.Equal(-283, leftDock.CollapsedOffsetX);

        Assert.Equal(WidgetDockEdge.Right, rightDock.Edge);
        Assert.Equal(1620, rightDock.DockedBounds.Left);
        Assert.Equal(300, rightDock.DockedBounds.Top);
        Assert.Equal(283, rightDock.CollapsedOffsetX);
    }

    [Fact]
    public void Edge_dock_keeps_window_inside_current_monitor_without_spilling_into_neighbor()
    {
        WidgetBounds[] monitors =
        [
            new(0, 0, 1920, 1040),
            new(1920, 0, 2560, 1400)
        ];

        var dock = WidgetPlacement.CalculateEdgeDock(1650, 960, 260, 160, monitors);

        Assert.Equal(WidgetDockEdge.Right, dock.Edge);
        Assert.Equal(1660, dock.DockedBounds.Left);
        Assert.Equal(1920, dock.DockedBounds.Right);
        Assert.Equal(880, dock.DockedBounds.Top);
    }

    [Fact]
    public void Edge_dock_supports_smaller_peek_notch_for_thin_vertical_strip()
    {
        WidgetBounds[] monitors = [new(0, 0, 1920, 1040)];

        var dock = WidgetPlacement.CalculateEdgeDock(1850, 200, 60, 280, monitors, peekWidth: 5);

        Assert.Equal(WidgetDockEdge.Right, dock.Edge);
        Assert.Equal(1860, dock.DockedBounds.Left);
        Assert.Equal(48, dock.CollapsedOffsetX);
    }
}
