using System.Windows.Controls;
using DriveSync.WPF.ViewModels;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Views
{
    public partial class MainWindow : ModernWindowBase
    {
        /// <summary>This is the main screen, so there is nowhere for a home button to go.</summary>
        protected override bool ShowsHomeButton => false;

        private readonly MainViewModel _viewModel;
        private readonly ILogger<MainWindow> _logger;

        public MainWindow(MainViewModel viewModel, ILogger<MainWindow> logger = null)
        {
            InitializeComponent();
            _viewModel = viewModel;
            _logger = logger;
            base.DataContext = viewModel;

            RestoreBoundsFromLastTime();

            // Log window opening
            _logger?.LogInformation("MainWindow initialized and opened");

            // Handle closing to prevent accidental shutdown
            Closing += (s, e) =>
            {
                _logger?.LogInformation("MainWindow closing");
            };
        }

        /// <summary>Where the window's place on the screen is kept between runs.</summary>
        private static string BoundsFile => System.IO.Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "window.json");

        private sealed class SavedBounds
        {
            public double Left { get; set; }
            public double Top { get; set; }
        }

        /// <summary>
        /// Opens the window where it was left. Its size is always its own, so only the place is
        /// kept; and only a place still on a screen, since a monitor unplugged since would
        /// otherwise open it where nobody can see it. Otherwise it opens in the middle.
        /// </summary>
        private void RestoreBoundsFromLastTime()
        {
            try
            {
                if (!System.IO.File.Exists(BoundsFile))
                {
                    return;
                }

                var saved = System.Text.Json.JsonSerializer.Deserialize<SavedBounds>(System.IO.File.ReadAllText(BoundsFile));
                if (saved == null || double.IsNaN(saved.Left) || double.IsNaN(saved.Top))
                {
                    return;
                }

                // The whole window on the screens, so none of it, buttons included, is out of reach.
                var screen = new System.Windows.Rect(
                    System.Windows.SystemParameters.VirtualScreenLeft,
                    System.Windows.SystemParameters.VirtualScreenTop,
                    System.Windows.SystemParameters.VirtualScreenWidth,
                    System.Windows.SystemParameters.VirtualScreenHeight);

                if (!screen.Contains(new System.Windows.Rect(saved.Left, saved.Top, Width, Height)))
                {
                    return;
                }

                WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
                Left = saved.Left;
                Top = saved.Top;
            }
            catch (System.Exception ex)
            {
                _logger?.LogDebug(ex, "Could not open the window where it was left");
            }
        }

        private void SaveBounds()
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(BoundsFile)!);
                System.IO.File.WriteAllText(BoundsFile, System.Text.Json.JsonSerializer.Serialize(new SavedBounds
                {
                    Left = Left,
                    Top = Top
                }));
            }
            catch (System.Exception ex)
            {
                _logger?.LogDebug(ex, "Could not keep the window's place for next time");
            }
        }

        /// <summary>
        /// Closing for good while something runs asks first, and stops the run if the answer is
        /// yes. The handlers go first: with the icon beside the clock, closing only hides the
        /// window and the run carries on, which needs no question.
        /// </summary>
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // Kept whether it is closing for good or only going beside the clock.
            if (IsLoaded && WindowState != System.Windows.WindowState.Minimized)
            {
                SaveBounds();
            }

            base.OnClosing(e);

            if (e.Cancel || _viewModel == null)
            {
                return;
            }

            // Out of sight, as it is beside the clock: nobody is there to answer, and when the
            // application is being shut down the answer could not hold it open anyway.
            if (!IsVisible)
            {
                _viewModel.StopForExit();
                return;
            }

            if (!_viewModel.ConfirmStopBeforeExit())
            {
                e.Cancel = true;
            }
        }

        /// <summary>
        /// The tiles' right click menu holds one thing, opening the folder in Windows Explorer,
        /// which only makes sense for a folder on this computer. Rather than show a menu with
        /// nothing usable on it, no menu opens at all for anywhere else.
        /// </summary>
        private void SourceChooser_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = !(_viewModel?.IsSourceLocal ?? false);
        }

        private void TargetChooser_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = !(_viewModel?.IsTargetLocal ?? false);
        }

        /// <summary>A saved job's "…" button opens its menu on an ordinary click, like a row's in the storage window.</summary>
        private void JobMenu_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (sender is System.Windows.FrameworkElement element && element.ContextMenu != null)
            {
                element.ContextMenu.PlacementTarget = element;
                element.ContextMenu.IsOpen = true;
            }
        }

        private static Services.SavedJob? JobOf(object sender) =>
            (sender as System.Windows.FrameworkElement)?.DataContext as Services.SavedJob;

        private void JobOptions_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (JobOf(sender) is { } job)
            {
                _viewModel?.OpenJobOptionsCommand.Execute(job);
            }
        }

        private void JobWatch_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (JobOf(sender) is { } job)
            {
                _viewModel?.ToggleWatchJobCommand.Execute(job);
            }
        }

        private void JobCheck_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (JobOf(sender) is { } job)
            {
                _viewModel?.ScheduleJobCheckCommand.Execute(job);
            }
        }

        private void JobRename_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (JobOf(sender) is { } job)
            {
                _viewModel?.RenameJobCommand.Execute(job);
            }
        }

        private void JobDelete_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (JobOf(sender) is { } job)
            {
                _viewModel?.DeleteJobCommand.Execute(job);
            }
        }
    }
}