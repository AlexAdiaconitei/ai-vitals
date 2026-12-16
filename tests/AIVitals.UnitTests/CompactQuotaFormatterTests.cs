using AIVitals.Application;
using AIVitals.Domain;

namespace AIVitals.UnitTests;

public sealed class CompactQuotaFormatterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Formats_standard_provider_with_short_bar_on_tightest_window_and_countdowns()
    {
        var snapshots = QuotaBandProjection.Project(
        [
            Quota("claude-code", "claude-code:oauth:rate-limit:five-hour", 3m, TimeSpan.FromHours(5), Now.AddHours(2).AddMinutes(35)),
            Quota("claude-code", "claude-code:oauth:rate-limit:seven-day", 97m, TimeSpan.FromDays(7), Now.AddHours(11).AddMinutes(45))
        ], Now);

        var summary = CompactQuotaFormatter.Format("claude-code", snapshots, Now, "es");

        Assert.Equal(97, summary.PrimaryUsageValue);
        Assert.False(summary.IsStale);
        Assert.Equal("3% 2h 35m · 97% 11h 45m", summary.HorizontalText);
        Assert.Equal(["3% 2h 35m", "97% 11h 45m"], summary.VerticalLines.Select(line => line.Text).ToArray());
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
    public void Formats_antigravity_dual_pools_with_localized_period_fallbacks()
    {
        var snapshots = QuotaBandProjection.Project(
        [
            QuotaWithoutReset("antigravity", "antigravity:cli:rate-limit:five-hour", 67m),
            QuotaWithoutReset("antigravity", "antigravity:cli:rate-limit:seven-day", 17m),
            QuotaWithoutReset("antigravity", "antigravity:cli:rate-limit:five-hour-3p", 0m),
            QuotaWithoutReset("antigravity", "antigravity:cli:rate-limit:seven-day-3p", 0m)
        ], Now);

        var spanish = CompactQuotaFormatter.Format("antigravity", snapshots, Now, "es");
        var english = CompactQuotaFormatter.Format("antigravity", snapshots, Now, "en");

        Assert.Equal(67, spanish.PrimaryUsageValue);
        Assert.Equal("Gemini 67% 5h · 17% sem | Claude/GPT 0% 5h · 0% sem", spanish.HorizontalText);
        Assert.Equal("Gemini 67% 5h · 17% wk | Claude/GPT 0% 5h · 0% wk", english.HorizontalText);
        Assert.Equal(
            ["Gemini", "67% 5h", "17% sem", "Claude/GPT", "0% 5h", "0% sem"],
            spanish.VerticalLines.Select(line => line.Text).ToArray());
        Assert.True(spanish.VerticalLines[0].IsSecondary);
        Assert.False(spanish.VerticalLines[1].IsSecondary);
        Assert.True(spanish.VerticalLines[3].IsSecondary);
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
        Assert.Equal(["2.5 Flash", "4% 21h", "2.5 Pro", "12% 18h"], summary.VerticalLines.Select(line => line.Text).ToArray());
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
    }

    [Fact]
    public void Empty_snapshots_render_placeholder()
    {
        var summary = CompactQuotaFormatter.Format("codex", [], Now, "en");

        Assert.Equal(0, summary.PrimaryUsageValue);
        Assert.False(summary.IsStale);
        Assert.Equal("—", summary.HorizontalText);
        Assert.Single(summary.VerticalLines);
        Assert.Equal("—", summary.VerticalLines[0].Text);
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
