using System;
using System.ComponentModel;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Services;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace DriveSync.WPF.ViewModels
{
    /// <summary>
    /// What the WPF app's window around the sync screen did for the main view model, done the
    /// WinUI way: the pages are the navigation view's, the home page and the statistics are the
    /// overview's, and the timers are WinUI's.
    /// </summary>
    public partial class MainViewModel
    {
        /// <summary>
        /// The look-only mode, which draws the pages as pictures: nothing is followed, nothing
        /// is told, and no sync can start. Set before the model is made.
        /// </summary>
        public static bool LookOnly { get; set; }

        /// <summary>
        /// Every notice on the window's thread, whichever thread changed the value. WPF's bindings
        /// moved them there themselves; WinUI's compiled bindings update the screen on the thread
        /// that raised the notice, which for rclone's progress is not the window's.
        /// </summary>
        protected override void OnPropertyChanged(PropertyChangedEventArgs e)
        {
            if (DriveSync.WinUI.Views.Ui.Dispatcher.CheckAccess())
            {
                base.OnPropertyChanged(e);
            }
            else
            {
                DriveSync.WinUI.Views.Ui.Dispatcher.BeginInvoke(() => base.OnPropertyChanged(e));
            }
        }

        public const string PageHome = "Home";
        public const string PageSync = "Sync";
        public const string PageStatistics = "Statistics";

        /// <summary>The page on screen, by the tag of its entry in the navigation pane. Setting it goes there.</summary>
        public string CurrentPage
        {
            get => DriveSync.WinUI.App.Window?.CurrentTag ?? PageHome;
            set
            {
                var window = DriveSync.WinUI.App.Window;
                if (window == null || string.Equals(window.CurrentTag, value, StringComparison.Ordinal))
                {
                    return;
                }

                if (DriveSync.WinUI.Views.Ui.Dispatcher.CheckAccess())
                {
                    window.Go(value);
                }
                else
                {
                    DriveSync.WinUI.Views.Ui.Dispatcher.BeginInvoke(() => window.Go(value));
                }
            }
        }

        /// <summary>Opens a saved job on the sync screen, to look at or change before running it.</summary>
        public void OpenJob(SavedJob? job)
        {
            if (job == null)
            {
                return;
            }

            LoadJobCommand.Execute(job);
            CurrentPage = PageSync;
        }

        private DispatcherTimer? _homeRefresh;

        /// <summary>Reads the home page again shortly, once however many times it is asked for meanwhile.</summary>
        public void RefreshHomeSoon()
        {
            DriveSync.WinUI.Views.Ui.Dispatcher.BeginInvoke(() =>
            {
                if (_homeRefresh == null)
                {
                    _homeRefresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                    _homeRefresh.Tick += async (_, _) =>
                    {
                        _homeRefresh.Stop();
                        try
                        {
                            await DriveSync.WinUI.App.Overview.RefreshHomeAsync();
                        }
                        catch (Exception ex)
                        {
                            _logger?.LogDebug(ex, "Could not read what the home page shows");
                        }
                    };
                }

                _homeRefresh.Stop();
                _homeRefresh.Start();
            });
        }

        /// <summary>After the settings page saved: the theme, and the rclone that runs, may have changed.</summary>
        public void AfterSettingsSaved()
        {
            ApplyTheme(AppSettings.Load().Theme);
            _ = GetRcloneVersion();
        }

        /// <summary>After the storage page: locations may have been added or removed while it was open.</summary>
        public void AfterStorageChanged() => LoadRemotesAsync();

        private DispatcherTimer? _reportTimer;

        /// <summary>
        /// Looks, now and every few hours while DriveSync is open, whether a week has gone by since
        /// the last weekly report, and sends one if it has. DriveSync is often left open by the clock
        /// for days, which is why it is not only looked at on starting.
        /// </summary>
        public void StartWeeklyReports()
        {
            if (_reportTimer != null)
            {
                return;
            }

            _reportTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(3) };
            _reportTimer.Tick += async (_, _) => await WeeklyReport.SendIfDueAsync(_notificationService, _logger);
            _reportTimer.Start();

            // A minute in, so starting DriveSync is not slowed by it.
            var first = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            first.Tick += async (_, _) =>
            {
                first.Stop();
                await WeeklyReport.SendIfDueAsync(_notificationService, _logger);
            };
            first.Start();
        }
    }
}

namespace DriveSync.WPF.Services
{
    /// <summary>A location's tile and its figures, told on the window's thread.</summary>
    public partial class RemotePresentation
    {
        protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (DriveSync.WinUI.Views.Ui.Dispatcher.CheckAccess())
            {
                base.OnPropertyChanged(e);
            }
            else
            {
                DriveSync.WinUI.Views.Ui.Dispatcher.BeginInvoke(() => base.OnPropertyChanged(e));
            }
        }
    }
}
