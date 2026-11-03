using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AIVitals.Platform.Windows;

// Own the notification identifier so its bounds can be queried through the public Shell API.
internal sealed class TrayNotificationIcon : NativeWindow, IDisposable
{
    private const int CallbackMessage = 0x8001;
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private Icon? _icon;
    private string _text = string.Empty;
    private bool _visible;
    private bool _suppressMouseUp;

    public TrayNotificationIcon() => CreateHandle(new CreateParams());

    public event MouseEventHandler? MouseClick;
    public event MouseEventHandler? MouseDoubleClick;
    public event EventHandler? BalloonTipClicked;

    public Icon? Icon
    {
        get => _icon;
        set { _icon = value; Update(); }
    }

    public string Text
    {
        get => _text;
        set { _text = value; Update(); }
    }

    public bool Visible
    {
        get => _visible;
        set
        {
            if (_visible == value) return;
            _visible = value;
            var data = CreateData();
            ShellNotifyIcon(value ? 0u : 2u, ref data);
        }
    }

    public Rectangle? GetBounds()
    {
        var identifier = new NotifyIconIdentifier
        {
            Size = (uint)Marshal.SizeOf<NotifyIconIdentifier>(),
            Window = Handle,
            Id = 1
        };
        return Shell_NotifyIconGetRect(ref identifier, out var rect) == 0
            ? Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom)
            : null;
    }

    public void ShowBalloonTip(int timeout, string title, string message, ToolTipIcon icon)
    {
        var data = CreateData();
        data.Flags = 0x10;
        data.InfoTitle = title.Length > 63 ? title[..63] : title;
        data.Info = message.Length > 255 ? message[..255] : message;
        data.TimeoutOrVersion = (uint)timeout;
        data.InfoFlags = (uint)icon;
        ShellNotifyIcon(1, ref data);
    }

    public void Dispose()
    {
        Visible = false;
        DestroyHandle();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == _taskbarCreated && _visible)
        {
            var data = CreateData();
            ShellNotifyIcon(0, ref data);
        }
        else if (message.Msg == CallbackMessage)
        {
            var notification = (int)message.LParam;
            switch (notification)
            {
                case 0x202: // WM_LBUTTONUP
                    if (_suppressMouseUp) _suppressMouseUp = false;
                    else OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
                    break;
                case 0x203: // WM_LBUTTONDBLCLK
                    _suppressMouseUp = true;
                    MouseDoubleClick?.Invoke(this, new MouseEventArgs(MouseButtons.Left, 2, 0, 0, 0));
                    break;
                case 0x205: // WM_RBUTTONUP
                    OnMouseClick(new MouseEventArgs(MouseButtons.Right, 1, 0, 0, 0));
                    break;
                case 0x405: // NIN_BALLOONUSERCLICK
                    BalloonTipClicked?.Invoke(this, EventArgs.Empty);
                    break;
            }
        }
        base.WndProc(ref message);
    }

    private void OnMouseClick(MouseEventArgs args) => MouseClick?.Invoke(this, args);

    private void Update()
    {
        if (!_visible) return;
        var data = CreateData();
        ShellNotifyIcon(1, ref data);
    }

    private NotifyIconData CreateData() => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(),
        Window = Handle,
        Id = 1,
        Flags = 1 | 2 | 4,
        Callback = CallbackMessage,
        Icon = _icon?.Handle ?? IntPtr.Zero,
        Tip = _text,
        Info = string.Empty,
        InfoTitle = string.Empty
    };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint Callback;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public IntPtr BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public Guid Guid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellNotifyIcon(uint operation, ref NotifyIconData data);

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out NativeRect rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string message);
}
