using System.Drawing;
using AIVitals.Platform.Windows;

namespace AIVitals.WindowsTests;

public sealed class TrayPopupPlacementTests
{
    [Theory]
    [InlineData(1800, 1040, 0, 0, 1920, 1040)]
    [InlineData(1800, 0, 0, 40, 1920, 1040)]
    [InlineData(0, 900, 40, 0, 1880, 1080)]
    [InlineData(1880, 900, 0, 0, 1880, 1080)]
    [InlineData(-130, 1040, -1920, 0, 1920, 1040)]
    [InlineData(1700, -40, 0, -1080, 1920, 1040)]
    public void Popup_stays_in_the_icon_monitors_work_area(int x, int y, int left, int top, int width, int height)
    {
        var workArea = new Rectangle(left, top, width, height);
        var size = new Size(440, 610);
        var position = TrayPopupPlacement.Calculate(new Rectangle(x, y, 24, 24), workArea, size);

        Assert.True(workArea.Contains(new Rectangle(position, size)));
        Assert.InRange(Math.Abs(position.X - x), 0, size.Width + 8);
        Assert.InRange(Math.Abs(position.Y - y), 0, size.Height + 32);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void Placement_uses_the_physical_size_at_each_dpi(double scale)
    {
        var anchor = new Rectangle(-150, 2100, 40, 40);
        var area = new Rectangle(-3840, 0, 3840, 2100);
        var size = new Size((int)(440 * scale), (int)(610 * scale));

        var position = TrayPopupPlacement.Calculate(anchor, area, size);

        Assert.Equal(anchor.Top - size.Height - 8, position.Y);
        Assert.True(area.Contains(new Rectangle(position, size)));
    }

    [Fact]
    public void A_work_area_smaller_than_the_popup_does_not_throw()
    {
        var position = TrayPopupPlacement.Calculate(new Rectangle(270, 200, 24, 24), new Rectangle(0, 0, 300, 200), new Size(440, 610));
        Assert.Equal(Point.Empty, position);
    }
}
