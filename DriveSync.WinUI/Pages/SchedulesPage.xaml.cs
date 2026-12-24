// Ported from the WPF app's ScheduledTasksWindow: the same schedules, the same actions.
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using DriveSync.WinUI.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using DriveSync.WPF.Localization;
using DriveSync.WPF.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.TaskScheduler;
using ScheduledTask = Microsoft.Win32.TaskScheduler.Task;

namespace DriveSync.WinUI.Pages
{
    /// <summary>
    /// Lists the scheduled syncs this application created and lets them be run, paused or
    /// removed. Without it the only way to manage them is the Windows Task Scheduler MMC.
    /// </summary>
    public sealed partial class SchedulesPage : Page, INotifyPropertyChanged
    {
        /// <summary>Every task DriveSync registers is named with this prefix.</summary>
        private const string TaskNamePrefix = "DriveSync_";

        private readonly ILogger<SchedulesPage>? _logger;

        private ScheduledTaskItem? _selectedTask;
        private string _statusText = string.Empty;

        public SchedulesPage()
        {
            InitializeComponent();

            _logger = App.ServiceProvider?.GetService<ILoggerFactory>()
                ?.CreateLogger<SchedulesPage>();

            TaskList.ItemsSource = Tasks;
            UpdateToggleButtonCaption();
            Loaded += (_, _) => LoadTasks();
        }

        /// <summary>The mark beside a schedule: the accent, red when its last run failed, grey when paused.</summary>
        public static Brush Mark(bool lastRunFailed, bool isEnabled) => Resource(
            lastRunFailed ? "SystemFillColorCriticalBrush" : !isEnabled ? "TextFillColorTertiaryBrush" : "AccentFillColorDefaultBrush");

        public static Brush ResultInk(bool lastRunFailed) => Resource(
            lastRunFailed ? "SystemFillColorCriticalBrush" : "TextFillColorPrimaryBrush");

        private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];

        public ObservableCollection<ScheduledTaskItem> Tasks { get; } =
            new ObservableCollection<ScheduledTaskItem>();

        public ScheduledTaskItem? SelectedTask
        {
            get => _selectedTask;
            set
            {
                _selectedTask = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSelection));
                RunNowButton.IsEnabled = ToggleEnabledButton.IsEnabled = EditButton.IsEnabled = DeleteButton.IsEnabled = HasSelection;
                if (!ReferenceEquals(TaskList.SelectedItem, value))
                {
                    TaskList.SelectedItem = value;
                }

                UpdateToggleButtonCaption();
            }
        }

        public bool HasSelection => _selectedTask != null;

        public bool IsEmpty => Tasks.Count == 0;

        public string CountText =>
            string.Format(LocalizationManager.Instance["TaskCountLabel"], Tasks.Count);

        public string StatusText
        {
            get => _statusText;
            private set
            {
                _statusText = value;
                StatusText_.Text = value;
                OnPropertyChanged();
            }
        }

        private void LoadTasks()
        {
            var previouslySelected = SelectedTask?.Name;

            Tasks.Clear();
            try
            {
                using var service = new TaskService();
                // Sync and check schedules only, as the notifications about them count them: a
                // helper task an old version registered under the same prefix was listed too, and
                // offered for editing it could not be.
                var ours = service.RootFolder.AllTasks
                    .Where(t => t.Name.StartsWith(TaskNamePrefix, StringComparison.OrdinalIgnoreCase) &&
                                DriveSync.WPF.Services.ScheduledRun.IsSyncSchedule(t))
                    .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase);

                foreach (var task in ours)
                {
                    Tasks.Add(ScheduledTaskItem.FromTask(task));
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not read scheduled tasks");
                StatusText = string.Format(
                    LocalizationManager.Instance["TaskListFailed"], ex.Message.Split('\n')[0]);
            }

            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(CountText));
            EmptyText.Visibility = IsEmpty ? Visibility.Visible : Visibility.Collapsed;
            CountText_.Text = CountText;

            // Keep the highlight on the same schedule across a refresh.
            SelectedTask = previouslySelected == null
                ? null
                : Tasks.FirstOrDefault(t => t.Name == previouslySelected);
        }

        /// <summary>
        /// Resolves the selected row back to the live task and applies an action to it,
        /// reporting rather than throwing if it has since been removed elsewhere.
        /// </summary>
        private async System.Threading.Tasks.Task ApplyToSelected(Action<ScheduledTask> action, string successKey)
        {
            if (DriveSync.WPF.AppFolders.IsTestProfile)
            {
                await ThemedMessageBox.ShowAsync(
                    LocalizationManager.Instance["TestProfileNoSchedules"],
                    LocalizationManager.Instance["ScheduledTasksTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var selected = SelectedTask;
            if (selected == null)
            {
                return;
            }

            try
            {
                using var service = new TaskService();

                // Resolved by name through the same enumeration the list was built from.
                // TaskService.GetTask takes a task *path* ("\Name"), not a bare name, so
                // passing the name there would silently find nothing.
                var task = service.RootFolder.AllTasks
                    .FirstOrDefault(t => string.Equals(t.Name, selected.Name, StringComparison.Ordinal));

                if (task == null)
                {
                    StatusText = LocalizationManager.Instance["TaskNotFound"];
                    LoadTasks();
                    return;
                }

                action(task);
                StatusText = string.Format(
                    LocalizationManager.Instance[successKey], selected.Description);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Scheduled task action failed for {Task}", selected.Name);
                await ThemedMessageBox.ShowAsync(
                    ex.Message,
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }

            LoadTasks();
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            LoadTasks();
        }

        private async void RunNowButton_Click(object sender, RoutedEventArgs e)
        {
            await ApplyToSelected(task => task.Run(), "TaskStarted");
        }

        private async void ToggleEnabledButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedTask;
            if (selected == null)
            {
                return;
            }

            var enable = !selected.IsEnabled;
            await ApplyToSelected(task => task.Enabled = enable, enable ? "TaskEnabled" : "TaskDisabled");
        }

        /// <summary>
        /// Opens a schedule so it can be changed, rather than deleted and built again.
        ///
        /// Rebuilding meant re-entering every answer, from the folders down to whether it
        /// may run on battery, to change the time by an hour, and the schedule lost its
        /// record of what it had done in the process.
        /// </summary>
        private async void EditButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedTask;

            if (selected == null)
            {
                return;
            }

            try
            {
                var window = new ScheduledSyncWindow(selected.Name);

                if (await window.ShowDialogAsync() == true)
                {
                    LoadTasks();
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not open the schedule {Task}", selected.Name);
            }
        }

        private async void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            if (DriveSync.WPF.AppFolders.IsTestProfile)
            {
                await ThemedMessageBox.ShowAsync(
                    LocalizationManager.Instance["TestProfileNoSchedules"],
                    LocalizationManager.Instance["ScheduledTasksTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var selected = SelectedTask;
            if (selected == null)
            {
                return;
            }

            var answer = await ThemedMessageBox.ShowAsync(
                string.Format(LocalizationManager.Instance["ConfirmDeleteTask"], selected.Description),
                LocalizationManager.Instance["ScheduledTasksTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                using var service = new TaskService();
                service.RootFolder.DeleteTask(selected.Name, exceptionOnNotExists: false);
                StatusText = string.Format(
                    LocalizationManager.Instance["TaskDeleted"], selected.Description);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not delete scheduled task {Task}", selected.Name);
                await ThemedMessageBox.ShowAsync(
                    ex.Message,
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }

            LoadTasks();
        }

        /// <summary>Opens the log the scheduled runs write to, if one exists yet.</summary>
        private void OpenLogButton_Click(object sender, RoutedEventArgs e)
        {
            // Each schedule writes its own log. The shared file this used to open has not
            // been written to since, so it showed either nothing or something stale.
            var selected = SelectedTask;
            var logPath = selected != null
                ? DriveSync.WPF.Services.ScheduledTaskMigration.ScheduledLogPath(selected.Name)
                : string.Empty;

            if (selected == null)
            {
                StatusText = LocalizationManager.Instance["TaskChooseFirst"];
                return;
            }

            if (!File.Exists(logPath))
            {
                StatusText = LocalizationManager.Instance["TaskLogMissing"];
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(logPath) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not open the scheduled sync log");
                StatusText = ex.Message.Split('\n')[0];
            }
        }

        private void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ReferenceEquals(SelectedTask, TaskList.SelectedItem))
            {
                SelectedTask = TaskList.SelectedItem as ScheduledTaskItem;
            }
        }

        /// <summary>A double click opens the schedule for changing, as the button does.</summary>
        private void TaskList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (SelectedTask != null)
            {
                EditButton_Click(sender, e);
            }
        }

        /// <summary>The one button that has to say either Enable or Disable.</summary>
        private void UpdateToggleButtonCaption()
        {
            if (ToggleEnabledButton == null)
            {
                return;
            }

            var disabling = _selectedTask != null && _selectedTask.IsEnabled;
            ToggleEnabledButton.Label = LocalizationManager.Instance[disabling ? "TaskDisable" : "TaskEnable"];
            ToggleIcon.Glyph = disabling ? "\uE769" : "\uE768";
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
