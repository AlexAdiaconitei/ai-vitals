using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using AIVitals.Platform.Windows;

namespace AIVitals.WindowsTests;

public sealed class TrayIconHostTests
{
    [Fact]
    public void Update_badge_remains_visible_at_the_selected_tray_icon_size()
    {
        var create = typeof(TrayIconHost).GetMethod("CreateTrayIcon", BindingFlags.Static | BindingFlags.NonPublic)!;
        using var plain = (System.Drawing.Icon)create.Invoke(null, [false])!;
        using var badged = (System.Drawing.Icon)create.Invoke(null, [true])!;
        using var plainImage = plain.ToBitmap();
        using var badgedImage = badged.ToBitmap();
        Assert.Equal(plainImage.Size, badgedImage.Size);
        var x = badgedImage.Width * 24 / 32;
        var y = badgedImage.Height * 24 / 32;
        Assert.Equal(System.Drawing.Color.FromArgb(49, 214, 198).ToArgb(), badgedImage.GetPixel(x, y).ToArgb());
        Assert.NotEqual(plainImage.GetPixel(x, y).ToArgb(), badgedImage.GetPixel(x, y).ToArgb());
    }

    [Fact]
    public void Left_click_opens_quick_view_without_waiting_for_double_click_timeout() => OnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        long? openedAt = null;
        var clock = Stopwatch.StartNew();
        using var host = new TrayIconHost(() => openedAt = clock.ElapsedMilliseconds, () => { }, () => { }, () => { });
        clock.Restart();
        Notify(host, 0x202);
        while (openedAt is null && clock.ElapsedMilliseconds < 2000)
        {
            System.Windows.Forms.Application.DoEvents();
            Thread.Sleep(1);
        }
        Assert.True(openedAt < 150, $"Quick view opened after {openedAt?.ToString() ?? "no callback"} ms; double-click interval is {SystemInformation.DoubleClickTime} ms.");
    });

    [Fact]
    public void Double_click_opens_dashboard_without_reopening_quick_view_on_second_mouse_up() => OnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var events = new List<string>();
        using var host = new TrayIconHost(() => events.Add("quick"), () => events.Add("dashboard"), () => events.Add("menu"), () => { });

        Notify(host, 0x202);
        Notify(host, 0x203);
        Notify(host, 0x202);
        System.Windows.Forms.Application.DoEvents();

        Assert.Equal(new[] { "quick", "dashboard" }, events);
    });

    [Fact]
    public void Right_click_opens_only_the_context_menu() => OnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var events = new List<string>();
        using var host = new TrayIconHost(() => events.Add("quick"), () => events.Add("dashboard"), () => events.Add("menu"), () => { });

        Notify(host, 0x205);
        System.Windows.Forms.Application.DoEvents();

        Assert.Equal(new[] { "menu" }, events);
    });

    private static void Notify(TrayIconHost host, int notification)
    {
        var icon = (NativeWindow)typeof(TrayIconHost).GetField("_notifyIcon", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
        SendMessage(icon.Handle, 0x8001, new IntPtr(1), new IntPtr(notification));
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private static void OnSta(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { test(); }
            catch (Exception exception) { failure = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "Tray test timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
