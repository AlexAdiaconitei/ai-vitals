using System.Runtime.ExceptionServices;
using System.Windows;
using AIVitals.Adapters.Abstractions;
using AIVitals.App;
using AIVitals.Domain;

namespace AIVitals.WindowsTests;

public sealed class WidgetLayoutTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Four_band_provider_pairs_bars_into_two_columns_and_two_rows() => OnSta(() =>
    {
        var connection = new WidgetConnectionViewModel("antigravity");
        connection.Apply(
        [
            Quota("antigravity", "antigravity:cli:rate-limit:five-hour", 67m, TimeSpan.FromHours(5), Now.AddHours(3)),
            Quota("antigravity", "antigravity:cli:rate-limit:seven-day", 17m, TimeSpan.FromDays(7), Now.AddDays(4)),
            Quota("antigravity", "antigravity:cli:rate-limit:five-hour-3p", 5m, TimeSpan.FromHours(5), Now.AddHours(2)),
            Quota("antigravity", "antigravity:cli:rate-limit:seven-day-3p", 2m, TimeSpan.FromDays(7), Now.AddDays(5))
        ], AdapterHealth.Available, null, Now, "es");

        Assert.Equal(4, connection.BandCount);
        Assert.True(connection.UsesPairedBands);
        Assert.Equal(2, connection.BandGridColumns);
        Assert.Equal(2, connection.VerticalGridColumns);
        Assert.Equal(2, connection.BandRowCount);
        Assert.Equal(78, connection.VerticalWidth);
    });

    [Fact]
    public void Two_band_provider_exposes_live_reset_countdowns_on_each_bar() => OnSta(() =>
    {
        var connection = new WidgetConnectionViewModel("claude-code");
        connection.Apply(
        [
            Quota("claude-code", "claude-code:oauth:rate-limit:five-hour", 3m, TimeSpan.FromHours(5), Now.AddHours(2).AddMinutes(35)),
            Quota("claude-code", "claude-code:oauth:rate-limit:seven-day", 97m, TimeSpan.FromDays(7), Now.AddDays(3).AddHours(13))
        ], AdapterHealth.Available, null, Now, "es");

        Assert.Equal(2, connection.BandCount);
        Assert.False(connection.UsesPairedBands);
        Assert.Equal(1, connection.BandGridColumns);
        Assert.Equal(2, connection.VerticalGridColumns);
        Assert.Equal("2h 35m", connection.Bands[0].CountdownText);
        Assert.Equal(Visibility.Visible, connection.Bands[0].CountdownVisibility);
        Assert.Equal("3d 13h", connection.Bands[1].CountdownText);
        Assert.Equal(Visibility.Visible, connection.Bands[1].CountdownVisibility);
    });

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
        Now.AddSeconds(-20),
        source,
        DataQuality.Exact,
        new QuotaWindow(resetsAt - duration, resetsAt));

    private static void OnSta(Action test)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { test(); }
            catch (Exception exception) { failure = ExceptionDispatchInfo.Capture(exception); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
