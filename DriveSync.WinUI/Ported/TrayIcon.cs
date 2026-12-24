// Ported from the WPF app's TrayIcon: the same icon, the same messages. WPF's HwndSource is
// replaced by a window made with Windows' own calls, never shown, that only hears the icon.
using System.Runtime.InteropServices;

namespace DriveSync.WPF.Services
{
    /// <summary>An icon in the notification area, with what a click and a right click on it ask for.</summary>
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

        private static readonly int TaskbarCreated = (int)RegisterWindowMessage("TaskbarCreated");
        private static readonly string ClassName = "DriveSyncTrayIcon." + Environment.ProcessId;

        // One window procedure for the whole program, kept for its whole life. The window class
        // is registered once per program, with the procedure it is first given, and every later
        // icon's window uses that one. It used to be the first icon's own, which was collected
        // once that icon was replaced (as when the language changes), and the next message to
        // a window of the class ended the program. Each message is handed to its own icon.
        private static readonly WndProc Procedure = Dispatch;
        private static readonly Dictionary<IntPtr, TrayIcon> Icons = new();
        private static bool _registered;

        private readonly IntPtr _window;
        private readonly uint _id;
        private IntPtr _icon;
        private bool _shown;
        private bool _disposed;
        private string _tooltip = string.Empty;

        public event Action? Opened;

        public event Action? MenuRequested;

        /// <summary>The window that hears the icon, for a menu that has to belong to a window.</summary>
        public IntPtr Handle => _window;

        public TrayIcon(string tooltip)
        {
            // A window that is never shown and exists only to receive the icon's messages: a tool
            // window never made visible, so it is never on screen, in the task bar or in Alt+Tab.
            // Not a message-only window: those do not hear that the notification area was made
            // again after Explorer restarted, and the icon would then be gone for good.
            var module = GetModuleHandle(null);
            if (!_registered)
            {
                var wc = new WNDCLASSEX
                {
                    cbSize = Marshal.SizeOf<WNDCLASSEX>(),
                    lpfnWndProc = Marshal.GetFunctionPointerForDelegate(Procedure),
                    hInstance = module,
                    lpszClassName = ClassName
                };
                _registered = RegisterClassEx(ref wc) != 0;
            }

            _window = CreateWindowEx(WS_EX_TOOLWINDOW, ClassName, "DriveSyncTrayIcon", WS_POPUP,
                0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero);

            if (_window != IntPtr.Zero)
            {
                lock (Icons)
                {
                    Icons[_window] = this;
                }
            }

            // Windows keeps messages from Explorer away from a program started as administrator
            // unless each one is let through.
            try
            {
                ChangeWindowMessageFilterEx(_window, (uint)TaskbarCreated, MSGFLT_ALLOW, IntPtr.Zero);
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

        public bool IsShown => _shown;

        private void Add()
        {
            var data = Describe(NIF_MESSAGE | NIF_ICON | NIF_TIP);
            var added = Shell_NotifyIcon(NIM_ADD, ref data);

            if (!added)
            {
                // Said to be made again when only the screen's scale changed: still there.
                data = Describe(NIF_MESSAGE | NIF_ICON | NIF_TIP);
                added = Shell_NotifyIcon(NIM_MODIFY, ref data);
            }

            _shown = added;
        }

        /// <summary>What the icon says when pointed at, kept to what Windows will show.</summary>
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
            hWnd = _window,
            uID = _id,
            uFlags = flags,
            uCallbackMessage = CallbackMessage,
            hIcon = _icon,
            szTip = _tooltip
        };

        private static IntPtr CurrentProgramIcon()
        {
            try
            {
                // The program's own icon; the WinUI app also carries it as a file beside itself.
                foreach (var path in new[] { Environment.ProcessPath, Path.Combine(AppContext.BaseDirectory, "DriveSync.ico") })
                {
                    if (!string.IsNullOrEmpty(path) && File.Exists(path) && ExtractIconEx(path, 0, null, out var small, 1) > 0 && small != IntPtr.Zero)
                    {
                        return small;
                    }
                }
            }
            catch (Exception)
            {
                // Nothing here is worth failing a start over.
            }

            return IntPtr.Zero;
        }

        private static IntPtr Dispatch(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam)
        {
            TrayIcon? icon;
            lock (Icons)
            {
                Icons.TryGetValue(hwnd, out icon);
            }

            // Messages that come while the window is being made, or after its icon has gone,
            // are Windows' own to answer.
            return icon != null
                ? icon.OnMessage(hwnd, message, wParam, lParam)
                : DefWindowProc(hwnd, message, wParam, lParam);
        }

        private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam)
        {
            if (message == TaskbarCreated && TaskbarCreated != 0)
            {
                if (!_disposed)
                {
                    Add();
                }

                return IntPtr.Zero;
            }

            if (message == CallbackMessage)
            {
                // The low word of lParam says which mouse message it was.
                switch ((int)(lParam.ToInt64() & 0xFFFF))
                {
                    case WM_LBUTTONUP:
                    case WM_LBUTTONDBLCLK:
                        Opened?.Invoke();
                        return IntPtr.Zero;

                    case WM_RBUTTONUP:
                    case WM_CONTEXTMENU:
                        MenuRequested?.Invoke();
                        return IntPtr.Zero;
                }
            }

            return DefWindowProc(hwnd, message, wParam, lParam);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            // Without this the icon stays until the pointer happens to pass over it.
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

            if (_window != IntPtr.Zero)
            {
                lock (Icons)
                {
                    Icons.Remove(_window);
                }

                DestroyWindow(_window);
            }
        }

        private delegate IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEX
        {
            public int cbSize;
            public int style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string? lpszMenuName;
            public string lpszClassName;
            public IntPtr hIconSm;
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
        private static extern int ExtractIconEx(string file, int index, IntPtr[]? large, out IntPtr small, int count);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string name);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr changeInfo);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern IntPtr DefWindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string? name);
    }
}
