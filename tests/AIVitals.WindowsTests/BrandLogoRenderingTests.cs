using System.Runtime.ExceptionServices;
using AIVitals.App;
using Media = System.Windows.Media;
using Imaging = System.Windows.Media.Imaging;

namespace AIVitals.WindowsTests;

public sealed class BrandLogoRenderingTests
{
    [Theory]
    [InlineData("AppIcon.svg", 110)]
    [InlineData("Brand/symbol-on-dark.svg", 26)]
    [InlineData("Brand/symbol-small.svg", 110)]
    [InlineData("Brand/symbol-small-on-dark.svg", 26)]
    public void Kit_symbols_render_all_three_colours_and_translucent_tracks(string asset, int trackAlpha) => OnSta(() =>
    {
        var logo = new SvgLogo { Width = 256, Height = 256 };
        logo.Source = Asset(asset);
        var pixels = Render(logo);
        Assert.True(CountColour(pixels, 37, 220, 205) > 100);
        Assert.True(CountColour(pixels, 61, 139, 255) > 100);
        Assert.True(CountColour(pixels, 255, 138, 76) > 100);
        Assert.Equal(0, pixels[(128 * 256 + 128) * 4 + 3]);
        Assert.InRange((int)pixels[(40 * 256 + 77) * 4 + 3], trackAlpha - 2, trackAlpha + 2);
    });

    [Fact]
    public void Tint_applies_to_every_layer_without_removing_track_opacity() => OnSta(() =>
    {
        var logo = new SvgLogo { Width = 256, Height = 256, Tint = Media.Brushes.Magenta };
        logo.Source = Asset("AppIcon.svg");
        var pixels = Render(logo);
        Assert.True(CountColour(pixels, 255, 0, 255) > 1000);
        Assert.Equal(0, CountColour(pixels, 37, 220, 205));
        Assert.Equal(0, CountColour(pixels, 61, 139, 255));
        Assert.Equal(0, CountColour(pixels, 255, 138, 76));
        Assert.InRange((int)pixels[(40 * 256 + 77) * 4 + 3], 108, 112);
    });

    [Theory]
    [InlineData("Providers/antigravity.svg")]
    [InlineData("Providers/gemini.svg")]
    public void New_provider_svgs_render_and_support_tinting(string asset) => OnSta(() =>
    {
        var logo = new SvgLogo { Width = 64, Height = 64, Tint = Media.Brushes.Magenta };
        logo.Source = Asset(asset);
        var pixels = Render(logo);
        Assert.True(CountColour(pixels, 255, 0, 255) > 500);
    });

    private static Uri Asset(string name) => new($"pack://application:,,,/AIVitals.App;component/Assets/{name}");

    private static byte[] Render(System.Windows.FrameworkElement logo)
    {
        logo.Measure(new System.Windows.Size(256, 256));
        logo.Arrange(new System.Windows.Rect(0, 0, 256, 256));
        var image = new Imaging.RenderTargetBitmap(256, 256, 96, 96, Media.PixelFormats.Pbgra32);
        image.Render(logo);
        var pixels = new byte[256 * 256 * 4];
        image.CopyPixels(pixels, 256 * 4, 0);
        return pixels;
    }

    private static int CountColour(byte[] pixels, int red, int green, int blue)
    {
        var count = 0;
        for (var index = 0; index < pixels.Length; index += 4)
            if (pixels[index] == blue && pixels[index + 1] == green && pixels[index + 2] == red && pixels[index + 3] == 255)
                count++;
        return count;
    }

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
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "SVG render timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
