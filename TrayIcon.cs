using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// The application's icon in the notification area, beside the clock.
    ///
    /// Written against Windows directly rather than through Windows Forms: bringing that in
    /// would put its own Application class into every file in the project alongside this one's,
    /// and this needs four calls. The icon shown is the application's own, taken from the
    /// running program, so there is nothing extra to ship or keep in step.
    /// </summary>
    public sealed class TrayIcon : IDisposable
    {
        private const int NIM_ADD = 0x00000000;
        private const int NIM_MODIFY = 0x00000001;
        private const int NIM_DELETE = 0x00000002;

        private const int NIF_MESSAGE = 0x00000001;
        private const int NIF_ICON = 0x00000002;
        private const int NIF_TIP = 0x00000004;

        private const int WM_APP = 0x8000;
        private const int CallbackMessage = WM_APP + 1;

        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_LBUTTONDBLCLK = 0x0203;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_CONTEXTMENU = 0x007B;

        private const int WS_POPUP = unchecked((int)0x80000000);
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const uint MSGFLT_ALLOW = 1;

        /// <summary>
        /// What Windows sends every window when the notification area is made again, after
        /// Explorer has restarted or when it first starts at sign-in: every icon that was in
        /// it is gone, and each program is expected to put its own back.
        /// </summary>
        private static readonly int TaskbarCreated = (int)RegisterWindowMessage("TaskbarCreated");

        private readonly HwndSource _window;
        private readonly uint _id;
        private IntPtr _icon;
        private bool _shown;
        private bool _disposed;
        private string _tooltip = string.Empty;

        /// <summary>The icon was clicked, which everywhere in Windows means "show me the window".</summary>
        public event Action? Opened;

        /// <summary>The icon was right clicked, and a menu belongs at the pointer.</summary>
        public event Action? MenuRequested;

        public TrayIcon(string tooltip)
        {
            // A window that is never shown and exists only to receive the icon's messages: a tool
            // window that is never made visible, so it can never appear on screen, in the task
            // bar or in Alt+Tab. It used to be a message-only window, but those hear nothing
            // Windows sends to every window, and so never learnt that the notification area had
            // been made again: after Explorer restarted the icon was simply gone, and with the
            // window put away there was nothing left to bring it back with.
            _window = new HwndSource(new HwndSourceParameters("DriveSyncTrayIcon")
            {
                Width = 0,
                Height = 0,
                WindowStyle = WS_POPUP,
                ExtendedWindowStyle = WS_EX_TOOLWINDOW
            });

            _window.AddHook(OnMessage);

            // DriveSync can be started as administrator, and Windows then keeps messages from
            // programs that are not, Explorer among them, away from its windows unless each one
            // is let through.
            try
            {
                ChangeWindowMessageFilterEx(_window.Handle, (uint)TaskbarCreated, MSGFLT_ALLOW, IntPtr.Zero);
            }
            catch (Exception)
            {
                // Without it the icon is still put there now, only not again after a restart.
            }

            _id = 1;
            _icon = CurrentProgramIcon();
            _tooltip = Shorten(tooltip);

            Add();
        }

        /// <summary>
        /// Whether Windows took the icon, when last asked to: at the start, and each time the
        /// notification area was made again since.
        /// </summary>
        public bool IsShown => _shown;

        private void Add()
        {
            var data = Describe(NIF_MESSAGE | NIF_ICON | NIF_TIP);
            var added = Shell_NotifyIcon(NIM_ADD, ref data);

            if (!added)
            {
                // Windows also says the notification area was made again when only the screen's
                // scale changed, and then the icon is still there and cannot be added twice.
                data = Describe(NIF_MESSAGE | NIF_ICON | NIF_TIP);
                added = Shell_NotifyIcon(NIM_MODIFY, ref data);
            }

            _shown = added;
        }

        /// <summary>
        /// What the icon says when the pointer rests on it. Windows allows 127 characters, and
        /// silently shows nothing at all when given more, so it is cut to fit.
        /// </summary>
        public string Tooltip
        {
            get => _tooltip;
            set
            {
                var text = Shorten(value);

                if (_disposed || text == _tooltip)
                {
                    return;
                }

                // Kept while the icon is away too, so it comes back saying what is true now.
                _tooltip = text;

                if (!_shown)
                {
                    return;
                }

                var data = Describe(NIF_TIP);
                Shell_NotifyIcon(NIM_MODIFY, ref data);
            }
        }

        private static string Shorten(string? text)
        {
            text = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            return text.Length <= 127 ? text : text.Substring(0, 124) + "...";
        }

        private NOTIFYICONDATA Describe(int flags) => new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA)),
            hWnd = _window.Handle,
            uID = _id,
            uFlags = flags,
            uCallbackMessage = CallbackMessage,
            hIcon = _icon,
            szTip = _tooltip
        };

        /// <summary>
        /// The icon of the running program, which is the one Windows already shows for it in the
        /// task bar and in Explorer. Zero is a valid answer: the notification area then draws its
        /// own blank icon, which is worse looking but still works.
        /// </summary>
        private static IntPtr CurrentProgramIcon()
        {
            try
            {
                var path = Environment.ProcessPath;

                if (string.IsNullOrEmpty(path))
                {
                    return IntPtr.Zero;
                }

                // One small icon, which is the size the notification area draws.
                if (ExtractIconEx(path, 0, null, out var small, 1) > 0)
                {
                    return small;
                }
            }
            catch (Exception)
            {
                // Nothing here is worth failing a start over.
            }

            return IntPtr.Zero;
        }

        private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == TaskbarCreated && TaskbarCreated != 0)
            {
                if (!_disposed)
                {
                    Add();
                }

                return IntPtr.Zero;
            }

            if (message != CallbackMessage)
            {
                return IntPtr.Zero;
            }

            // The low word of lParam carries which mouse message it was.
            switch ((int)(lParam.ToInt64() & 0xFFFF))
            {
                case WM_LBUTTONUP:
                case WM_LBUTTONDBLCLK:
                    handled = true;
                    Opened?.Invoke();
                    break;

                case WM_RBUTTONUP:
                case WM_CONTEXTMENU:
                    handled = true;
                    MenuRequested?.Invoke();
                    break;
            }

            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            // Without this the icon is left behind in the notification area until the pointer
            // happens to pass over it, which looks like the application is still running.
            if (_shown)
            {
                var data = Describe(0);
                Shell_NotifyIcon(NIM_DELETE, ref data);
                _shown = false;
            }

            if (_icon != IntPtr.Zero)
            {
                DestroyIcon(_icon);
                _icon = IntPtr.Zero;
            }

            _window.RemoveHook(OnMessage);
            _window.Dispose();
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NOTIFYICONDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uID;
            public int uFlags;
            public int uCallbackMessage;
            public IntPtr hIcon;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szTip;

            public int dwState;
            public int dwStateMask;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szInfo;

            public int uTimeoutOrVersion;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string szInfoTitle;

            public int dwInfoFlags;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Shell_NotifyIcon(int message, ref NOTIFYICONDATA data);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int ExtractIconEx(
            string file, int index, IntPtr[]? large, out IntPtr small, int count);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string name);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr changeInfo);
    }
}
