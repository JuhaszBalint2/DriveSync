using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// Every window of DriveSync's: Windows 11's Fluent window, with Mica behind it and the
    /// system's own title bar behaviour, as a WinUI 3 app has. See Themes/WindowChrome.xaml.
    /// </summary>
    public class ModernWindowBase : Wpf.Ui.Controls.FluentWindow
    {
        public static RoutedCommand DragMoveCommand { get; } = new RoutedCommand();
        public static RoutedCommand MinimizeCommand { get; } = new RoutedCommand();
        public static RoutedCommand MaximizeRestoreCommand { get; } = new RoutedCommand();
        public static RoutedCommand CloseCommand { get; } = new RoutedCommand();

        /// <summary>Returns to the application's main screen from anywhere.</summary>
        public static RoutedCommand HomeCommand { get; } = new RoutedCommand();

        public ModernWindowBase()
        {
            // Set the window style when creating new instance
            Style = (Style)FindResource("ModernWindowStyle");

            CommandBindings.Add(new CommandBinding(DragMoveCommand, OnDragMove));
            CommandBindings.Add(new CommandBinding(MinimizeCommand, OnMinimizeButtonClick));
            CommandBindings.Add(new CommandBinding(MaximizeRestoreCommand, OnMaximizeRestoreButtonClick));
            CommandBindings.Add(new CommandBinding(CloseCommand, OnCloseButtonClick));
            CommandBindings.Add(new CommandBinding(HomeCommand, OnHome));

            // Alt+Home is the familiar "go home" gesture and does not clash with typing.
            InputBindings.Add(new KeyBinding(HomeCommand, Key.Home, ModifierKeys.Alt));
        }

        /// <summary>
        /// The main screen itself has nowhere to go, so it hides the button by overriding this.
        /// </summary>
        protected virtual bool ShowsHomeButton => true;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            if (GetTemplateChild("HomeButton") is FrameworkElement home)
            {
                home.Visibility = ShowsHomeButton ? Visibility.Visible : Visibility.Collapsed;
                home.ToolTip = LocalizationManager.Instance["BackToMainScreen"];
            }

            if (GetTemplateChild("TitleDragArea") is FrameworkElement dragArea)
            {
                dragArea.MouseLeftButtonDown -= OnTitleMouseDown;
                dragArea.MouseLeftButtonDown += OnTitleMouseDown;
            }
        }

        /// <summary>
        /// Runs once the window's own size is known and before it is placed: a window, or a
        /// smallest size, taller or wider than the screen's working area is brought within it, so
        /// nothing opens with its title bar or its buttons off the screen. Matters on a small
        /// laptop screen with the text enlarged, where 700 pixels can be most of the height.
        /// </summary>
        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);

            var area = SystemParameters.WorkArea;
            if (area.Width <= 0 || area.Height <= 0)
            {
                return;
            }

            MinWidth = Math.Min(MinWidth, area.Width);
            MinHeight = Math.Min(MinHeight, area.Height);

            if (!double.IsNaN(Width) && Width > area.Width)
            {
                Width = area.Width;
            }

            if (!double.IsNaN(Height) && Height > area.Height)
            {
                Height = area.Height;
            }
        }

        /// <summary>Whether this window may be made larger or smaller at all.</summary>
        private bool CanResize =>
            ResizeMode == ResizeMode.CanResize || ResizeMode == ResizeMode.CanResizeWithGrip;

        /// <summary>
        /// A press on the title bar moves the window; a double click maximizes or restores it,
        /// on a window that can be resized, which is what the title bar of any other window does.
        /// </summary>
        private void OnTitleMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                if (CanResize)
                {
                    ToggleWindowState();
                }

                e.Handled = true;
                return;
            }

            OnDragMove(sender, null);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            // A window drawing its own frame, maximized, otherwise covers the whole screen,
            // the taskbar included. Windows asks every window how large "maximized" is; this
            // answers with the work area of the monitor the window is on.
            if (PresentationSource.FromVisual(this) is HwndSource source)
            {
                source.AddHook(WindowMessages);
            }
        }

        private const int WmGetMinMaxInfo = 0x0024;
        private const int MonitorDefaultToNearest = 0x00000002;

        private IntPtr WindowMessages(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == WmGetMinMaxInfo)
            {
                FitMaximizedToWorkArea(hwnd, lParam);
            }

            return IntPtr.Zero;
        }

        private static void FitMaximizedToWorkArea(IntPtr hwnd, IntPtr lParam)
        {
            var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor == IntPtr.Zero)
            {
                return;
            }

            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(monitor, ref info))
            {
                return;
            }

            var limits = Marshal.PtrToStructure<MinMaxInfo>(lParam);

            // Measured from the monitor's own corner, as Windows expects for this message.
            limits.MaxPosition.X = info.Work.Left - info.Monitor.Left;
            limits.MaxPosition.Y = info.Work.Top - info.Monitor.Top;
            limits.MaxSize.X = info.Work.Right - info.Work.Left;
            limits.MaxSize.Y = info.Work.Bottom - info.Work.Top;

            Marshal.StructureToPtr(limits, lParam, false);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MinMaxInfo
        {
            public NativePoint Reserved;
            public NativePoint MaxSize;
            public NativePoint MaxPosition;
            public NativePoint MinTrackSize;
            public NativePoint MaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public int Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        /// <summary>
        /// Unwinds the whole stack of dialogs rather than just this one: closing a single
        /// dialog only reveals the one underneath, which is not the same as getting home.
        /// Each window's Owner is captured before it closes, because closing clears it.
        /// DialogResult is deliberately left unset, so callers written as
        /// "if (dialog.ShowDialog() == true)" treat the trip home as a cancellation.
        /// </summary>
        private void OnHome(object sender, ExecutedRoutedEventArgs e)
        {
            var main = Application.Current?.MainWindow;
            if (main == null || ReferenceEquals(this, main))
            {
                return;
            }

            // Closing the innermost window each time, rather than walking Owner: not every
            // dialog in the app sets an Owner, and an owner chain that breaks halfway would
            // strand the user in a dialog. The guard stops a pathological loop.
            for (var guard = 0; guard < 32; guard++)
            {
                var innermost = Application.Current.Windows
                    .OfType<Window>()
                    .LastOrDefault(w => !ReferenceEquals(w, main) && w.IsVisible);

                if (innermost == null)
                {
                    break;
                }

                try
                {
                    innermost.Close();
                }
                catch
                {
                    // Already closing; stop rather than spin.
                    break;
                }
            }

            if (main.WindowState == WindowState.Minimized)
            {
                main.WindowState = WindowState.Normal;
            }
            main.Activate();
        }

        private void OnDragMove(object sender, ExecutedRoutedEventArgs? e)
        {
            if (Mouse.LeftButton != MouseButtonState.Pressed)
            {
                // DragMove throws unless the button is still down.
                return;
            }

            if (WindowState == WindowState.Maximized)
            {
                // Calculate restore position when dragging a maximized window
                var point = PointToScreen(Mouse.GetPosition(this));
                var width = RestoreBounds.Width;
                var height = RestoreBounds.Height;
                var left = point.X - (width * 0.5);
                var top = point.Y;
                WindowState = WindowState.Normal;
                Left = left;
                Top = top;
            }
            DragMove();
        }

        private void OnMinimizeButtonClick(object sender, ExecutedRoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void OnMaximizeRestoreButtonClick(object sender, ExecutedRoutedEventArgs e)
        {
            ToggleWindowState();
        }

        private void OnCloseButtonClick(object sender, ExecutedRoutedEventArgs e)
        {
            Close();
        }

        private void ToggleWindowState()
        {
            // Only a window that can be resized can be maximized. The button is not shown on the
            // others any more, and this refuses the command should it arrive some other way.
            if (!CanResize && WindowState != WindowState.Maximized)
            {
                return;
            }

            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }
}