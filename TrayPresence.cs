using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DriveSync.WPF.Localization;
using DriveSync.WPF.ViewModels;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Keeps DriveSync beside the clock while it is out of the way.
    ///
    /// "Minimize to tray" was a setting with nothing behind it: turning it on did nothing,
    /// because there was no icon to minimise to. It now means what it says, and answers from the
    /// notification area the question someone who put the window away still has, which is
    /// whether a sync is running and how the last one went.
    ///
    /// The window is hidden rather than closed, so putting it away and bringing it back costs
    /// nothing and loses nothing that was on screen. While the icon is there, closing the window
    /// puts the application away rather than ending it, and the icon's menu is what ends it.
    /// </summary>
    public sealed class TrayPresence : IDisposable
    {
        private readonly MainViewModel _viewModel;
        private readonly ILogger? _logger;
        private readonly Window _window;

        private TrayIcon? _icon;
        private ContextMenu? _menu;
        private bool _closingForGood;

        public TrayPresence(Window window, MainViewModel viewModel, ILogger? logger)
        {
            _window = window;
            _viewModel = viewModel;
            _logger = logger;

            _window.Closing += OnWindowClosing;
            _window.StateChanged += OnWindowStateChanged;
            _viewModel.PropertyChanged += OnViewModelChanged;

            Apply(Wanted());
        }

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

        /// <summary>
        /// Puts the icon there or takes it away to match the setting. Called again when the
        /// settings are saved, so turning the setting on or off takes effect at once rather than
        /// at the next start.
        /// </summary>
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
                if (!_window.IsVisible)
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
                    // Windows refused it, which happens at sign-in before the notification area
                    // is ready and while Explorer is restarting. It is kept, and appears once
                    // Windows says the notification area is there; until then the window acts
                    // as though the setting were off, so it is never closed to somewhere the
                    // user cannot get it back from.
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

        private void OnWindowStateChanged(object? sender, EventArgs e)
        {
            if (_icon?.IsShown == true && _window.WindowState == WindowState.Minimized)
            {
                // Out of the task bar as well, which is what was asked for: a window minimised
                // to the tray that is also still in the task bar is in two places at once.
                _window.Hide();
            }
        }

        private void OnWindowClosing(object? sender, CancelEventArgs e)
        {
            // Only while the icon is really there to come back through.
            if (_icon?.IsShown != true || _closingForGood)
            {
                return;
            }

            e.Cancel = true;
            _window.Hide();
        }

        private void Show()
        {
            _window.Dispatcher.Invoke(() =>
            {
                _window.Show();

                if (_window.WindowState == WindowState.Minimized)
                {
                    _window.WindowState = WindowState.Normal;
                }

                _window.Activate();
            });
        }

        /// <summary>
        /// The icon's menu. Built with the application's own menu, so it is themed and reads the
        /// same as every other menu here, rather than in Windows' own grey.
        /// </summary>
        private void ShowMenu()
        {
            _window.Dispatcher.Invoke(() =>
            {
                _menu ??= BuildMenu();

                // Told to place itself at the pointer: the menu has no control to hang off,
                // since the icon it belongs to is not part of any window.
                _menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                _menu.IsOpen = true;
            });
        }

        private ContextMenu BuildMenu()
        {
            var menu = new ContextMenu();

            var state = new MenuItem { IsEnabled = false };
            var open = new MenuItem();
            var sync = new MenuItem();
            var speed = new MenuItem();
            var quit = new MenuItem();

            open.Click += (_, _) => Show();
            sync.Click += (_, _) =>
            {
                Show();

                if (_viewModel.IsPaused)
                {
                    _viewModel.ResumeSyncCommand.Execute(null);
                }
                else
                {
                    _viewModel.SyncCommand.Execute(null);
                }
            };

            quit.Click += (_, _) =>
            {
                // A sync running out of sight is the usual reason for the icon to be there, so
                // quitting asks before it stops one; without asking it simply carried on with
                // no window left to show it or stop it.
                if (!_viewModel.ConfirmStopBeforeExit())
                {
                    return;
                }

                // The only way out while the icon is there, so it really does end the
                // application rather than putting the window away again.
                _closingForGood = true;
                Application.Current?.Shutdown();
            };

            menu.Items.Add(state);
            menu.Items.Add(new Separator());
            menu.Items.Add(open);
            menu.Items.Add(sync);
            menu.Items.Add(speed);
            menu.Items.Add(new Separator());
            menu.Items.Add(quit);

            // Written each time it opens, so it says what is true now and in the language
            // chosen now.
            menu.Opened += (_, _) =>
            {
                state.Header = Describe();
                open.Header = LocalizationManager.Instance["TrayOpen"];
                quit.Header = LocalizationManager.Instance["TrayQuit"];

                if (_viewModel.IsPaused)
                {
                    sync.Header = LocalizationManager.Instance["ResumeSync"];
                    sync.IsEnabled = true;
                }
                else
                {
                    sync.Header = LocalizationManager.Instance["SyncNow"];
                    sync.IsEnabled = !_viewModel.IsSyncing && _viewModel.IsValid;
                }

                // The speed of a sync running out of sight, changed without opening the window.
                speed.Header = LocalizationManager.Instance["TraySyncSpeed"];
                speed.Visibility = _viewModel.IsTransferring ? Visibility.Visible : Visibility.Collapsed;
                speed.Items.Clear();

                foreach (var choice in _viewModel.SpeedChoices)
                {
                    var item = new MenuItem
                    {
                        Header = choice.Label,
                        IsCheckable = false,
                        IsChecked = ReferenceEquals(choice, _viewModel.SelectedSpeed)
                    };

                    item.Click += (_, _) => _viewModel.SelectedSpeed = choice;
                    speed.Items.Add(item);
                }
            };

            return menu;
        }

        public void Dispose()
        {
            _window.Closing -= OnWindowClosing;
            _window.StateChanged -= OnWindowStateChanged;
            _viewModel.PropertyChanged -= OnViewModelChanged;

            _icon?.Dispose();
            _icon = null;
        }
    }
}
