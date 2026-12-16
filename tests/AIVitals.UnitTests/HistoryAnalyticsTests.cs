using AIVitals.Application;
using AIVitals.Domain;

namespace AIVitals.UnitTests;

public sealed class HistoryAnalyticsTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 5, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("codex", "codex:app-server:rate-limit:codex:secondary")]
    [InlineData("claude-code", "claude-code:oauth:rate-limit:seven-day")]
    public void Weekly_chart_uses_weekly_quota_instead_of_five_hour_quota(string provider, string source)
    {
        var observations = new[]
        {
            Observation(provider, 90, TimeSpan.FromHours(5), Now.AddHours(3), $"{provider}:rate-limit:five-hour", Now),
            Observation(provider, 37, TimeSpan.FromDays(7), Now.AddDays(3), source, Now)
        };

        var weekly = HistoryAnalytics.Build(observations, TimeSpan.FromMinutes(5), QuotaPeriod.Weekly);
        var fiveHour = HistoryAnalytics.Build(observations, TimeSpan.FromMinutes(5));

        Assert.Equal(37, Assert.Single(weekly.Points).Value);
        Assert.Equal(37, weekly.AverageUsage);
        Assert.Equal(37, weekly.PeakUsage);
        Assert.Equal(90, Assert.Single(fiveHour.Points).Value);
    }

    [Theory]
    [InlineData(QuotaPeriod.Weekly, 5)]
    [InlineData(QuotaPeriod.FiveHours, 168)]
    public void Missing_period_does_not_fall_back_to_another_quota(QuotaPeriod period, int hours)
    {
        var analytics = HistoryAnalytics.Build(
            [Observation("codex", 64, TimeSpan.FromHours(hours), Now.AddHours(2), "codex:rate-limit:test", Now)],
            TimeSpan.FromMinutes(5), period);

        Assert.Empty(analytics.Points);
        Assert.Empty(analytics.Providers);
    }

    [Fact]
    public void Weekly_model_and_app_quotas_do_not_replace_the_account_quota()
    {
        var analytics = HistoryAnalytics.Build(
            [
                Observation("claude-code", 31, TimeSpan.FromDays(7), Now.AddDays(3), "claude-code:oauth:rate-limit:seven-day", Now),
                Observation("claude-code", 89, TimeSpan.FromDays(7), Now.AddDays(3), "claude-code:oauth:rate-limit:seven-day-opus", Now.AddSeconds(1)),
                Observation("claude-code", 96, TimeSpan.FromDays(7), Now.AddDays(3), "claude-code:oauth:rate-limit:seven-day-oauth-apps", Now.AddSeconds(2))
            ], TimeSpan.FromMinutes(5), QuotaPeriod.Weekly);

        Assert.Equal(31, Assert.Single(analytics.Points).Value);
    }

    [Fact]
    public void Gemini_daily_model_quotas_project_most_constrained_value_into_daily_history()
    {
        var analytics = HistoryAnalytics.Build(
            [
                Observation("gemini", 25, TimeSpan.FromDays(1), Now.AddHours(12), "gemini:oauth:rate-limit:model:flash", Now),
                Observation("gemini", 62, TimeSpan.FromDays(1), Now.AddHours(12), "gemini:oauth:rate-limit:model:pro", Now.AddSeconds(1))
            ],
            TimeSpan.FromMinutes(5),
            QuotaPeriod.Daily);

        Assert.Equal(62, Assert.Single(analytics.Points).Value);
    }

    [Fact]
    public void Antigravity_third_party_weekly_quota_does_not_replace_primary_weekly_quota()
    {
        var analytics = HistoryAnalytics.Build(
            [
                Observation("antigravity", 14, TimeSpan.FromDays(7), Now.AddDays(5), "antigravity:cli:rate-limit:seven-day", Now),
                Observation("antigravity", 82, TimeSpan.FromDays(7), Now.AddDays(5), "antigravity:cli:rate-limit:seven-day-3p", Now.AddSeconds(1))
            ],
            TimeSpan.FromMinutes(5),
            QuotaPeriod.Weekly);

        Assert.Equal(14, Assert.Single(analytics.Points).Value);
    }

    [Fact]
    public void Weekly_reset_keeps_the_latest_reading_in_each_bucket_including_a_lower_value()
    {
        var analytics = HistoryAnalytics.Build(
            [
                Observation("codex", 98, TimeSpan.FromDays(7), Now, "codex:rate-limit:weekly", Now.AddMinutes(-5)),
                Observation("codex", 0, TimeSpan.FromDays(7), Now.AddDays(7), "codex:rate-limit:weekly", Now),
                Observation("codex", 3, TimeSpan.FromDays(7), Now.AddDays(7), "codex:rate-limit:weekly", Now.AddSeconds(10)),
                Observation("codex", 1, TimeSpan.FromDays(7), Now.AddDays(7), "codex:rate-limit:weekly", Now.AddSeconds(20))
            ], TimeSpan.FromMinutes(5), QuotaPeriod.Weekly);

        Assert.Equal(new double[] { 98, 1 }, analytics.Points.Select(point => point.Value));
        Assert.Equal(1, Assert.Single(analytics.Providers).Latest);
        Assert.Equal(Now.AddSeconds(20), analytics.Points[^1].ObservedAtUtc);
    }

    [Fact]
    public void Windowless_known_weekly_quota_is_classified_and_unavailable_values_are_ignored()
    {
        var analytics = HistoryAnalytics.Build(
            [
                new UsageObservation(Guid.NewGuid(), "claude-code", "claude-code:default", UsageCapability.QuotaWindow,
                    0, "percent", Now, "claude-code:oauth:rate-limit:seven-day", DataQuality.Exact),
                new UsageObservation(Guid.NewGuid(), "claude-code", "claude-code:default", UsageCapability.QuotaWindow,
                    null, "percent", Now.AddSeconds(1), "claude-code:oauth:rate-limit:seven-day", DataQuality.Unavailable)
            ],
            TimeSpan.FromMinutes(5), QuotaPeriod.Weekly);

        Assert.Equal(0, Assert.Single(analytics.Points).Value);
    }

    [Fact]
    public void Active_statusline_fills_an_expired_oauth_bucket_without_duplicate_points()
    {
        var analytics = HistoryAnalytics.Build(
            [
                Observation("claude-code", 36, TimeSpan.FromHours(5), Now.AddHours(3), "claude-code:statusline:rate-limit:five-hour", Now),
                Observation("claude-code", 0, TimeSpan.FromHours(5), Now.AddHours(-1), "claude-code:oauth:rate-limit:five-hour", Now.AddSeconds(1)),
                Observation("claude-code", 62, TimeSpan.FromDays(7), Now.AddDays(3), "claude-code:oauth:rate-limit:seven-day", Now.AddSeconds(1))
            ],
            TimeSpan.FromMinutes(5));

        var point = Assert.Single(analytics.Points);
        Assert.Equal(36, point.Value);
    }

    [Fact]
    public void Overview_reports_average_peak_current_pressure_and_volatility()
    {
        var analytics = HistoryAnalytics.Build(
            [
                Observation("codex", 20, TimeSpan.FromHours(5), Now.AddHours(3), "codex:app-server:rate-limit:five-hour", Now.AddMinutes(-10)),
                Observation("codex", 40, TimeSpan.FromHours(5), Now.AddHours(3), "codex:app-server:rate-limit:five-hour", Now),
                Observation("claude-code", 80, TimeSpan.FromHours(5), Now.AddHours(3), "claude-code:oauth:rate-limit:five-hour", Now)
            ],
            TimeSpan.FromMinutes(5));

        Assert.Equal(2, analytics.ProviderCount);
        Assert.Equal(3, analytics.SnapshotCount);
        Assert.Equal(46.7, analytics.AverageUsage, 1);
        Assert.Equal("claude-code", analytics.PeakProviderId);
        Assert.Equal(80, analytics.PeakUsage);
        Assert.Equal("claude-code", analytics.CurrentProviderId);
        Assert.Equal(80, analytics.CurrentUsage);
        Assert.Equal(10, analytics.AverageVolatility);
    }

    private static UsageObservation Observation(
        string providerId,
        decimal value,
        TimeSpan duration,
        DateTimeOffset reset,
        string source,
        DateTimeOffset observedAt) =>
        new(
            Guid.NewGuid(),
            providerId,
            $"{providerId}:default",
            UsageCapability.QuotaWindow,
            value,
            "percent",
            observedAt,
            source,
            DataQuality.Exact,
            new QuotaWindow(reset - duration, reset));
}
