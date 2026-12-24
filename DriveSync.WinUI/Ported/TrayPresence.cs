// Ported from the WPF app's TrayPresence: the same icon beside the clock and the same menu. The
// menu is Windows' own, which needs no window on screen to open from.
using System.ComponentModel;
using System.Runtime.InteropServices;
using DriveSync.WPF.Localization;
using DriveSync.WPF.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Keeps DriveSync beside the clock while it is out of the way. While the icon is there,
    /// minimising puts the window away, closing it puts the application away rather than ending
    /// it, and the icon's menu is what ends it.
    /// </summary>
    public sealed class TrayPresence : IDisposable
    {
        private readonly MainViewModel _viewModel;
        private readonly ILogger? _logger;
        private readonly Window _window;

        private TrayIcon? _icon;
        private bool _closingForGood;

        public TrayPresence(Window window, MainViewModel viewModel, ILogger? logger)
        {
            _window = window;
            _viewModel = viewModel;
            _logger = logger;

            _window.AppWindow.Changed += OnWindowChanged;
            _viewModel.PropertyChanged += OnViewModelChanged;

            Apply(Wanted());
        }

        /// <summary>True while the icon is there to bring the window back through.</summary>
        public bool KeepsWindow => _icon?.IsShown == true && !_closingForGood;

        /// <summary>Set once the menu's Quit was chosen: the window is to close for good.</summary>
        public bool ClosingForGood => _closingForGood;

        private static bool Wanted()
        {
            try
            {
                return AppSettings.Load().MinimizeToTray;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Puts the icon there or takes it away to match the setting, at once.</summary>
        public void Reconsider() => Apply(Wanted());

        private void Apply(bool wanted)
        {
            if (wanted == (_icon != null))
            {
                return;
            }

            if (!wanted)
            {
                _icon?.Dispose();
                _icon = null;

                // Nothing would bring the window back with the icon gone.
                if (!_window.AppWindow.IsVisible)
                {
                    Show();
                }

                return;
            }

            try
            {
                _icon = new TrayIcon(Describe());
                _icon.Opened += Show;
                _icon.MenuRequested += ShowMenu;

                if (!_icon.IsShown)
                {
                    // Refused at sign-in before the notification area is ready, or while Explorer
                    // restarts; it appears once Windows says the area is there.
                    _logger?.LogWarning("Windows would not take the notification area icon yet");
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not put an icon in the notification area");
                _icon = null;
            }
        }

        /// <summary>What the icon says: what is happening now, or how the last run went.</summary>
        private string Describe()
        {
            var name = LocalizationManager.Instance["ApplicationTitle"];

            if (_viewModel.IsSyncing)
            {
                return $"{name} — {string.Format(LocalizationManager.Instance["TraySyncing"], _viewModel.ProgressPercentage)}";
            }

            if (_viewModel.IsPaused)
            {
                return $"{name} — {LocalizationManager.Instance["PauseSync"]}";
            }

            return string.IsNullOrWhiteSpace(_viewModel.LastSyncSummary)
                ? name
                : $"{name} — {_viewModel.LastSyncSummary}";
        }

        private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_icon == null)
            {
                return;
            }

            switch (e.PropertyName)
            {
                case nameof(MainViewModel.IsSyncing):
                case nameof(MainViewModel.IsPaused):
                case nameof(MainViewModel.ProgressPercentage):
                case nameof(MainViewModel.LastSyncSummary):
                    _icon.Tooltip = Describe();
                    break;
            }
        }

        private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
        {
            // Minimised: out of the task bar as well, which is what was asked for.
            if (args.DidPresenterChange || args.DidSizeChange)
            {
                if (_icon?.IsShown == true && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
                {
                    sender.Hide();
                }
            }
        }

        /// <summary>
        /// Asked by the window as it closes: true when it is only to be put away, which it then is.
        /// </summary>
        public bool PutAwayInsteadOfClosing()
        {
            if (!KeepsWindow)
            {
                return false;
            }

            _window.AppWindow.Hide();
            return true;
        }

        private void Show()
        {
            DriveSync.WinUI.Views.Ui.Dispatcher.BeginInvoke(() =>
            {
                _window.AppWindow.Show();

                if (_window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
                {
                    presenter.Restore();
                }

                _window.Activate();
                SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(_window));
            });
        }

        // ------------------------------------------------------------------ the menu

        private const uint MF_STRING = 0x0000;
        private const uint MF_GRAYED = 0x0001;
        private const uint MF_CHECKED = 0x0008;
        private const uint MF_POPUP = 0x0010;
        private const uint MF_SEPARATOR = 0x0800;
        private const uint MF_DEFAULT = 0x1000;
        private const uint TPM_RETURNCMD = 0x0100;
        private const uint TPM_RIGHTBUTTON = 0x0002;

        private const int CmdOpen = 1;
        private const int CmdSync = 2;
        private const int CmdQuit = 3;
        private const int CmdSpeed = 100;

        /// <summary>The icon's menu, written each time it opens so it says what is true now.</summary>
        private void ShowMenu()
        {
            DriveSync.WinUI.Views.Ui.Dispatcher.BeginInvoke(() =>
            {
                if (_icon == null)
                {
                    return;
                }

                var text = LocalizationManager.Instance;
                var menu = CreatePopupMenu();
                var speedMenu = IntPtr.Zero;

                try
                {
                    AppendMenu(menu, MF_STRING | MF_GRAYED, 0, Describe());
                    AppendMenu(menu, MF_SEPARATOR, 0, null);
                    AppendMenu(menu, MF_STRING | MF_DEFAULT, CmdOpen, text["TrayOpen"]);

                    var canSync = _viewModel.IsPaused || (!_viewModel.IsSyncing && _viewModel.IsValid);
                    AppendMenu(menu, MF_STRING | (canSync ? 0 : MF_GRAYED), CmdSync,
                        _viewModel.IsPaused ? text["ResumeSync"] : text["SyncNow"]);

                    // The speed of a sync running out of sight, changed without opening the window.
                    var speeds = _viewModel.SpeedChoices.ToList();
                    if (_viewModel.IsTransferring && speeds.Count > 0)
                    {
                        speedMenu = CreatePopupMenu();
                        for (var i = 0; i < speeds.Count; i++)
                        {
                            AppendMenu(speedMenu, MF_STRING | (ReferenceEquals(speeds[i], _viewModel.SelectedSpeed) ? MF_CHECKED : 0),
                                CmdSpeed + i, speeds[i].Label);
                        }

                        AppendMenu(menu, MF_POPUP, (int)speedMenu, text["TraySyncSpeed"]);
                    }

                    AppendMenu(menu, MF_SEPARATOR, 0, null);
                    AppendMenu(menu, MF_STRING, CmdQuit, text["TrayQuit"]);

                    // Windows' own rule for a notification area menu: its window in front first, or
                    // the menu does not close when clicked away from.
                    SetForegroundWindow(_icon.Handle);
                    GetCursorPos(out var at);
                    var chosen = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, at.X, at.Y, _icon.Handle, IntPtr.Zero);

                    switch (chosen)
                    {
                        case CmdOpen:
                            Show();
                            break;
                        case CmdSync:
                            Show();
                            if (_viewModel.IsPaused)
                            {
                                _viewModel.ResumeSyncCommand.Execute(null);
                            }
                            else
                            {
                                _viewModel.SyncCommand.Execute(null);
                            }

                            break;
                        case CmdQuit:
                            _ = QuitAsync();
                            break;
                        case >= CmdSpeed when chosen - CmdSpeed < speeds.Count:
                            _viewModel.SelectedSpeed = speeds[chosen - CmdSpeed];
                            break;
                    }
                }
                finally
                {
                    // The submenu goes with the menu it is in.
                    DestroyMenu(menu);
                }
            });
        }

        /// <summary>
        /// The only way out while the icon is there. A sync running out of sight is the usual
        /// reason for the icon, so quitting asks before it stops one.
        /// </summary>
        private async Task QuitAsync()
        {
            Show();
            if (!await _viewModel.ConfirmStopBeforeExit())
            {
                return;
            }

            _closingForGood = true;
            _window.Close();
        }

        public void Dispose()
        {
            _window.AppWindow.Changed -= OnWindowChanged;
            _viewModel.PropertyChanged -= OnViewModelChanged;

            _icon?.Dispose();
            _icon = null;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool AppendMenu(IntPtr menu, uint flags, int id, string? text);

        [DllImport("user32.dll")]
        private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr parameters);

        [DllImport("user32.dll")]
        private static extern bool DestroyMenu(IntPtr menu);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT point);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);
    }
}
