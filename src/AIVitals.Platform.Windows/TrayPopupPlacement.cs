using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AIVitals.Platform.Windows;

public static class TrayPopupPlacement
{
    public static Point Calculate(Rectangle anchor, Rectangle workArea, Size popupSize)
    {
        const int gap = 8;
        var left = anchor.Left + anchor.Width / 2 - popupSize.Width / 2;
        var top = anchor.Top - popupSize.Height - gap;
        if (top < workArea.Top) top = anchor.Bottom + gap;
        if (anchor.Right <= workArea.Left) left = workArea.Left + gap;
        else if (anchor.Left >= workArea.Right) left = workArea.Right - popupSize.Width - gap;

        return new Point(
            Math.Clamp(left, workArea.Left, Math.Max(workArea.Left, workArea.Right - popupSize.Width)),
            Math.Clamp(top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - popupSize.Height)));
    }

    // Shell bounds and window bounds are screen pixels, including negative monitor origins.
    public static void Position(IntPtr window, Rectangle anchor)
    {
        if (!GetWindowRect(window, out var rect)) return;
        var workArea = Screen.FromRectangle(anchor).WorkingArea;
        var position = Calculate(anchor, workArea, new Size(rect.Right - rect.Left, rect.Bottom - rect.Top));
        SetWindowPos(window, IntPtr.Zero, position.X, position.Y, 0, 0, 0x0001 | 0x0004 | 0x0010);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
