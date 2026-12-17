using AIVitals.Application;
using AIVitals.Domain;

namespace AIVitals.UnitTests;

public sealed class CompactQuotaFormatterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Formats_standard_provider_with_per_window_vertical_gauges_and_rounded_percentages()
    {
        var snapshots = QuotaBandProjection.Project(
        [
            Quota("claude-code", "claude-code:oauth:rate-limit:five-hour", 3.4m, TimeSpan.FromHours(5), Now.AddHours(2).AddMinutes(35)),
            Quota("claude-code", "claude-code:oauth:rate-limit:seven-day", 96.6m, TimeSpan.FromDays(7), Now.AddHours(11).AddMinutes(45))
        ], Now);

        var summary = CompactQuotaFormatter.Format("claude-code", snapshots, Now, "es");

        Assert.Equal(96.6, summary.PrimaryUsageValue);
        Assert.False(summary.IsStale);
        Assert.Equal("3% 2h 35m · 97% 11h 45m", summary.HorizontalText);
        var group = Assert.Single(summary.VerticalGroups);
        Assert.Null(group.Header);
        Assert.Equal(["5H", "W"], group.Gauges.Select(gauge => gauge.Label).ToArray());
        Assert.Equal(["3%", "97%"], group.Gauges.Select(gauge => gauge.UsageText).ToArray());
        Assert.Equal(["2h 35m", "11h 45m"], group.Gauges.Select(gauge => gauge.DetailText).ToArray());
    }

    [Fact]
    public void Formats_countdown_across_days_hours_minutes_and_subminute()
    {
        Assert.Equal("3d 13h", CompactQuotaFormatter.FormatCountdown(TimeSpan.FromDays(3) + TimeSpan.FromHours(13)));
        Assert.Equal("2d", CompactQuotaFormatter.FormatCountdown(TimeSpan.FromDays(2)));
        Assert.Equal("4h 55m", CompactQuotaFormatter.FormatCountdown(TimeSpan.FromHours(4) + TimeSpan.FromMinutes(55)));
        Assert.Equal("45m", CompactQuotaFormatter.FormatCountdown(TimeSpan.FromMinutes(45)));
        Assert.Equal("<1m", CompactQuotaFormatter.FormatCountdown(TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public void Formats_antigravity_dual_pools_with_labeled_vertical_groups_and_gauges()
    {
        var snapshots = QuotaBandProjection.Project(
        [
            QuotaWithoutReset("antigravity", "antigravity:cli:rate-limit:five-hour", 38.2m),
            QuotaWithoutReset("antigravity", "antigravity:cli:rate-limit:seven-day", 32.1m),
            QuotaWithoutReset("antigravity", "antigravity:cli:rate-limit:five-hour-3p", 99m),
            QuotaWithoutReset("antigravity", "antigravity:cli:rate-limit:seven-day-3p", 100m)
        ], Now);

        var spanish = CompactQuotaFormatter.Format("antigravity", snapshots, Now, "es");
        var english = CompactQuotaFormatter.Format("antigravity", snapshots, Now, "en");

        Assert.Equal(100, spanish.PrimaryUsageValue);
        Assert.Equal("Gemini 38% 5h · 32% sem | Claude/GPT 99% 5h · 100% sem", spanish.HorizontalText);
        Assert.Equal("Gemini 38% 5h · 32% wk | Claude/GPT 99% 5h · 100% wk", english.HorizontalText);
        Assert.Equal(2, spanish.VerticalGroups.Count);
        Assert.Equal("Gemini", spanish.VerticalGroups[0].Header);
        Assert.Equal(["5H", "W"], spanish.VerticalGroups[0].Gauges.Select(gauge => gauge.Label).ToArray());
        Assert.Equal(["38%", "32%"], spanish.VerticalGroups[0].Gauges.Select(gauge => gauge.UsageText).ToArray());
        Assert.Equal("Claude/GPT", spanish.VerticalGroups[1].Header);
        Assert.Equal(["5H", "W"], spanish.VerticalGroups[1].Gauges.Select(gauge => gauge.Label).ToArray());
        Assert.Equal(["99%", "100%"], spanish.VerticalGroups[1].Gauges.Select(gauge => gauge.UsageText).ToArray());
    }

    [Fact]
    public void Formats_gemini_per_model_quotas_with_short_model_labels()
    {
        var snapshots = QuotaBandProjection.Project(
        [
            Quota("gemini", "gemini:oauth:rate-limit:model:gemini-2.5-pro", 12m, TimeSpan.FromDays(1), Now.AddHours(18)),
            Quota("gemini", "gemini:oauth:rate-limit:model:gemini-2.5-flash", 4m, TimeSpan.FromDays(1), Now.AddHours(21))
        ], Now);

        var summary = CompactQuotaFormatter.Format("gemini", snapshots, Now, "en");

        Assert.Equal(12, summary.PrimaryUsageValue);
        Assert.Equal("2.5 Flash 4% 21h · 2.5 Pro 12% 18h", summary.HorizontalText);
        var group = Assert.Single(summary.VerticalGroups);
        Assert.Equal(["2.5 Fl", "2.5 Pro"], group.Gauges.Select(gauge => gauge.Label).ToArray());
        Assert.Equal(["4%", "12%"], group.Gauges.Select(gauge => gauge.UsageText).ToArray());
        Assert.Equal(["21h", "18h"], group.Gauges.Select(gauge => gauge.DetailText).ToArray());
    }

    [Fact]
    public void Marks_stale_tightest_band_without_emptying_usage_value()
    {
        var stale = new UsageObservation(
            Guid.NewGuid(),
            "codex",
            "local",
            UsageCapability.QuotaWindow,
            82m,
            "percent",
            Now.AddMinutes(-15),
            "codex:rpc:rate-limit:five-hour",
            DataQuality.Exact,
            new QuotaWindow(Now.AddHours(-2), Now.AddHours(3)));
        var snapshots = QuotaBandProjection.Project([stale], Now);

        var summary = CompactQuotaFormatter.Format("codex", snapshots, Now, "en");

        Assert.Equal(82, summary.PrimaryUsageValue);
        Assert.True(summary.IsStale);
        Assert.True(summary.VerticalGroups[0].Gauges[0].IsStale);
    }

    [Fact]
    public void Empty_snapshots_render_placeholder()
    {
        var summary = CompactQuotaFormatter.Format("codex", [], Now, "en");

        Assert.Equal(0, summary.PrimaryUsageValue);
        Assert.False(summary.IsStale);
        Assert.Equal("—", summary.HorizontalText);
        var gauge = Assert.Single(Assert.Single(summary.VerticalGroups).Gauges);
        Assert.Equal("—", gauge.UsageText);
    }

    [Fact]
    public void Format_countdown_or_empty_returns_empty_when_window_has_no_published_reset()
    {
        var withReset = Assert.Single(QuotaBandProjection.Project(
            [Quota("codex", "codex:rpc:rate-limit:five-hour", 25m, TimeSpan.FromHours(5), Now.AddHours(1).AddMinutes(20))],
            Now));
        var withoutReset = Assert.Single(QuotaBandProjection.Project(
            [QuotaWithoutReset("antigravity", "antigravity:cli:rate-limit:five-hour", 40m)],
            Now));

        Assert.Equal("1h 20m", CompactQuotaFormatter.FormatCountdownOrEmpty(withReset, Now));
        Assert.Equal(string.Empty, CompactQuotaFormatter.FormatCountdownOrEmpty(withoutReset, Now));
    }

    private static UsageObservation Quota(
        string providerId,
        string source,
        decimal used,
        TimeSpan duration,
        DateTimeOffset resetsAt) => new(
        Guid.NewGuid(),
        providerId,
        "local",
        UsageCapability.QuotaWindow,
        used,
        "percent",
        Now.AddSeconds(-30),
        source,
        DataQuality.Exact,
        new QuotaWindow(resetsAt - duration, resetsAt));

    private static UsageObservation QuotaWithoutReset(
        string providerId,
        string source,
        decimal used) => new(
        Guid.NewGuid(),
        providerId,
        "local",
        UsageCapability.QuotaWindow,
        used,
        "percent",
        Now.AddSeconds(-30),
        source,
        DataQuality.Exact);
}
