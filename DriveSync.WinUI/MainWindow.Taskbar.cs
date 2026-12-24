// The WPF window's TaskbarItemInfo and OnSessionEnding, for the WinUI window: a run's progress
// on the taskbar button, and a run stopped cleanly when Windows signs out or shuts down.
using System.ComponentModel;
using System.Runtime.InteropServices;
using DriveSync.WPF.ViewModels;

namespace DriveSync.WinUI
{
    public sealed partial class MainWindow
    {
        private MainViewModel? _followed;
        private ITaskbarList3? _taskbar;
        private SubclassProc? _sessionProc;

        /// <summary>Follows the sync screen's runs on the taskbar button, and Windows' sign out.</summary>
        public void FollowRuns(MainViewModel model)
        {
            _followed = model;
            model.PropertyChanged += ModelChanged;
            Closed += (_, _) => model.PropertyChanged -= ModelChanged;

            try
            {
                _taskbar = (ITaskbarList3)new TaskbarList();
                _taskbar.HrInit();
            }
            catch (Exception ex)
            {
                Serilog.Log.Debug(ex, "No taskbar progress on this Windows");
                _taskbar = null;
            }

            // Signing out or shutting down: nobody is there to answer, and the run ends with the
            // session either way, so it is stopped now, cleanly, rather than cut off.
            _sessionProc = (hwnd, message, wParam, lParam, _, _) =>
            {
                // Which way a close arrives, for telling a person's click from a message sent from outside.
                if (message == 0x0010 /* WM_CLOSE */ ||
                    (message == 0x0112 /* WM_SYSCOMMAND */ && ((long)wParam & 0xFFF0) == 0xF060 /* SC_CLOSE */))
                {
                    Serilog.Log.Information("Close asked for by {Message}, lParam {LParam}", message == 0x0010 ? "WM_CLOSE" : "SC_CLOSE (title bar, Alt+F4 or the taskbar)", lParam);
                }

                if (message == WmQueryEndSession)
                {
                    try
                    {
                        _followed?.StopForExit();
                    }
                    catch (Exception ex)
                    {
                        Serilog.Log.Warning(ex, "Could not stop the run as Windows ends the session");
                    }
                }

                return DefSubclassProc(hwnd, message, wParam, lParam);
            };
            SetWindowSubclass(WinRT.Interop.WindowNative.GetWindowHandle(this), _sessionProc, (IntPtr)0x5345, IntPtr.Zero);

            ShowProgress();
        }

        private void ModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(MainViewModel.TaskbarState) or nameof(MainViewModel.TaskbarProgress))
            {
                ShowProgress();
            }
        }

        private void ShowProgress()
        {
            if (_taskbar == null || _followed == null)
            {
                return;
            }

            try
            {
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                var state = _followed.TaskbarState switch
                {
                    TaskbarItemProgressState.Indeterminate => 0x1,
                    TaskbarItemProgressState.Normal => 0x2,
                    TaskbarItemProgressState.Error => 0x4,
                    TaskbarItemProgressState.Paused => 0x8,
                    _ => 0x0
                };

                _taskbar.SetProgressState(hwnd, state);
                if (state is 0x2 or 0x4 or 0x8)
                {
                    var value = Math.Clamp(_followed.TaskbarProgress, 0, 1);
                    _taskbar.SetProgressValue(hwnd, (ulong)(value * 1000), 1000);
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Debug(ex, "Could not show the progress on the taskbar button");
            }
        }

        private const int WmQueryEndSession = 0x0011;

        private delegate IntPtr SubclassProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, IntPtr id, IntPtr data);

        [DllImport("comctl32.dll")]
        private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, IntPtr id, IntPtr data);

        [DllImport("comctl32.dll")]
        private static extern IntPtr DefSubclassProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
        private class TaskbarList
        {
        }

        [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarList3
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
            void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
            void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
            void SetProgressState(IntPtr hwnd, int flags);
        }
    }
}
