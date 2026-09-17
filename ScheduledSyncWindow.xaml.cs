using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.TaskScheduler;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.ViewModels;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DriveSync.WPF.Views
{
    public partial class ScheduledSyncWindow : ModernWindowBase, INotifyPropertyChanged
    {
        // Dependency and core service fields
        private readonly IRcloneService _rcloneService;
        private readonly ILoggerFactory _loggerFactory;
        private readonly RemotePreviewCache _previewCache;
        private readonly ILogger<ScheduledSyncWindow> _logger;

        // Backing fields for bound properties
        private string _selectedSourceRemote;
        private string _sourcePath;
        private string _selectedTargetRemote;
        private string _targetPath;
        private SyncModeOption _selectedSyncMode;
        private ObservableCollection<SyncModeOption> _availableSyncModes;
        private ObservableCollection<string> _availableRemotes;

        // Properties bound to the UI
        public string SelectedSourceRemote
        {
            get => _selectedSourceRemote;
            set { _selectedSourceRemote = value; OnPropertyChanged(nameof(SelectedSourceRemote)); }
        }

        public string SourcePath
        {
            get => _sourcePath;
            set { _sourcePath = value; OnPropertyChanged(nameof(SourcePath)); }
        }

        public string SelectedTargetRemote
        {
            get => _selectedTargetRemote;
            set { _selectedTargetRemote = value; OnPropertyChanged(nameof(SelectedTargetRemote)); }
        }

        public string TargetPath
        {
            get => _targetPath;
            set { _targetPath = value; OnPropertyChanged(nameof(TargetPath)); }
        }

        public SyncModeOption SelectedSyncMode
        {
            get => _selectedSyncMode;
            set { _selectedSyncMode = value; OnPropertyChanged(nameof(SelectedSyncMode)); }
        }

        public ObservableCollection<SyncModeOption> AvailableSyncModes
        {
            get => _availableSyncModes;
            set { _availableSyncModes = value; OnPropertyChanged(nameof(AvailableSyncModes)); }
        }

        public ObservableCollection<string> AvailableRemotes
        {
            get => _availableRemotes;
            set { _availableRemotes = value; OnPropertyChanged(nameof(AvailableRemotes)); }
        }
        // INotifyPropertyChanged Implementation
        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        // Constructor
        /// <summary>The schedule being changed, or null when a new one is being made.</summary>
        private string _editingTask;

        /// <summary>
        /// Opens an existing schedule for changing.
        ///
        /// Everything the form was filled in with is restored, because the schedule carries
        /// it: a snapshot of the form is stored alongside the task when it is made. Working
        /// it back out of the task instead would mean reading a trigger, a repetition, an
        /// expiry and a command line and guessing which boxes produced them, and a wrong
        /// guess silently changes a schedule the user believed they were only retiming.
        /// </summary>
        public ScheduledSyncWindow(string taskName)
            : this(string.Empty, string.Empty, string.Empty, string.Empty, SyncType.Mirror)
        {
            _editingTask = taskName;

            Title = LocalizationManager.Instance["EditScheduleTitle"];
            CreateTaskButton.Content = LocalizationManager.Instance["SaveChanges"];

            Loaded += (_, _) => RestoreFrom(taskName);
        }

        public ScheduledSyncWindow(string initialSourceRemote, string initialSourcePath,
            string initialTargetRemote, string initialTargetPath, SyncType initialSyncType)
        {
            InitializeComponent();
            DataContext = this;

            // Access DI via the static App.ServiceProvider property
            _rcloneService = App.ServiceProvider.GetService<IRcloneService>();
            _loggerFactory = App.ServiceProvider.GetService<ILoggerFactory>();
            _previewCache = App.ServiceProvider.GetService<RemotePreviewCache>();
            _logger = _loggerFactory.CreateLogger<ScheduledSyncWindow>();

            // Initialize properties
            SelectedSourceRemote = initialSourceRemote;
            SourcePath = initialSourcePath;
            SelectedTargetRemote = initialTargetRemote;
            TargetPath = initialTargetPath;

            AvailableSyncModes = new ObservableCollection<SyncModeOption>
            {
                new SyncModeOption { DisplayName = "Mirror Sync", Value = SyncType.Mirror },
                new SyncModeOption { DisplayName = "Backup (Copy)", Value = SyncType.Backup },
                new SyncModeOption { DisplayName = "Move Files", Value = SyncType.Move }
            };
            SelectedSyncMode = AvailableSyncModes.FirstOrDefault(x => x.Value == initialSyncType)
                ?? AvailableSyncModes.First();

            // Initialize remotes collection and load remotes
            AvailableRemotes = new ObservableCollection<string>();
            LoadRemotesAsync();

            LoadNetworkInterfaces();
            LoadAdvancedOptions();
            LoadTimeOptions();

            StartDatePicker.SelectedDate = DateTime.Today;
        }

        /// <summary>
        /// Locations the app's own downloaded rclone builds live in, newest first, so a
        /// task is created against the current version rather than a stale one.
        /// </summary>
        private static IEnumerable<string> ManagedRclonePaths()
        {
            var baseDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DriveSync",
                "RcloneVersions");

            if (!Directory.Exists(baseDirectory))
            {
                yield break;
            }

            string[] versionDirectories;
            try
            {
                versionDirectories = Directory.GetDirectories(baseDirectory);
            }
            catch
            {
                yield break;
            }

            foreach (var directory in versionDirectories.OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase))
            {
                var candidate = Path.Combine(directory, "rclone.exe");
                if (File.Exists(candidate))
                {
                    yield return candidate;
                }
            }
        }

        private string GetRclonePath()
        {
            try
            {
                // What the user set in Settings comes first. The rest of the application
                // runs that copy, and a scheduled sync using a different one would behave
                // differently from the same sync started by hand. Only an absolute path
                // that exists is used, because the task needs a real folder to run in.
                var configuredPath = AppSettings.ResolveRcloneExecutable();
                if (!string.IsNullOrWhiteSpace(configuredPath) &&
                    Path.IsPathRooted(configuredPath) &&
                    File.Exists(configuredPath))
                {
                    _logger.LogInformation($"Using the rclone chosen in Settings: {configuredPath}");
                    return configuredPath;
                }

                // RcloneManager owns the copy the app downloads and keeps current; ask it
                // first, otherwise a scheduled task can point at a version that no longer
                // exists, or at nothing at all on a machine with no separate rclone install.
                var managedPath = App.ServiceProvider?.GetService<RcloneManager>()?.CurrentRclonePath;
                if (!string.IsNullOrWhiteSpace(managedPath) && File.Exists(managedPath))
                {
                    _logger.LogInformation($"Using the application's managed rclone at: {managedPath}");
                    return managedPath;
                }

                var possiblePaths = new List<string>
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rclone.exe"),
                    @"C:\rclone\rclone-v1.64.0-windows-amd64\rclone.exe",
                    @"C:\rclone\rclone.exe",
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                        "rclone", "rclone.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                        "rclone", "rclone.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "rclone", "rclone.exe")
                };

                // Managed builds take priority over the fixed fallbacks below them.
                possiblePaths.InsertRange(1, ManagedRclonePaths());

                foreach (var path in possiblePaths)
                {
                    _logger.LogInformation($"Checking for rclone at: {path}");
                    if (File.Exists(path))
                    {
                        _logger.LogInformation($"Found rclone at: {path}");
                        return path;
                    }
                }

                var searchedPaths = string.Join("\n", possiblePaths);
                var errorMessage = $"rclone.exe not found. Searched in:\n{searchedPaths}\n\n" +
                                 "Please ensure rclone is installed and in one of these locations, " +
                                 "or copy rclone.exe to the application directory.";

                _logger.LogError(errorMessage);
                ThemedMessageBox.Show(errorMessage, LocalizationManager.Instance["Error"], MessageBoxButton.OK,
                    MessageBoxImage.Error);
                throw new FileNotFoundException(errorMessage);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while trying to locate rclone.exe");
                throw;
            }
        }
        private async void LoadRemotesAsync()
        {
            try
            {
                var remotes = await _rcloneService.ListRemotes();
                AvailableRemotes.Clear();

                if (remotes != null && remotes.Any())
                {
                    foreach (var r in remotes)
                    {
                        AvailableRemotes.Add(r.TrimEnd(':'));
                    }
                }
                else
                {
                    _logger.LogWarning("No remotes found for scheduling.");
                    ThemedMessageBox.Show(LocalizationManager.Instance["NoStorageConfigured"],
                                    LocalizationManager.Instance["ManageRemotes"],
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading remotes in ScheduledSyncWindow");
                ThemedMessageBox.Show(LocalizationManager.Instance["RemotesLoadError"],
                                "Error",
                                MessageBoxButton.OK,
                                MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Leaves the network selector on its single localized "any network" entry.
        ///
        /// This previously listed adapters whose IPv4 interface index happened to equal 12
        /// or 5 - indices from whichever machine it was written on - so on any other PC the
        /// list came up empty. It also cleared the localized entry and re-added the literal
        /// string "Any network", which is why it showed in English inside a Hungarian dialog.
        ///
        /// Offering real choices would mean listing network *profiles*, which Task Scheduler
        /// matches by GUID; adapter names do not match and a wrong value means the task
        /// silently never runs. Reading those GUIDs needs the Network List Manager COM API,
        /// so until that is implemented and tested the honest option is the only one shown.
        /// </summary>
        private void LoadNetworkInterfaces()
        {
            if (NetworkCombo == null)
            {
                return;
            }

            NetworkCombo.SelectedIndex = 0;
        }

        /// <summary>
        /// Fills the scheduling option combos. Every item carries its real value in Tag:
        /// identifying an option by its displayed text breaks the moment the UI language
        /// changes, which is exactly how the recurrence selector used to fail.
        /// </summary>
        private void LoadAdvancedOptions()
        {
            static ComboBoxItem Item(string text, object value) =>
                new ComboBoxItem { Content = text, Tag = value, FontSize = 12 };

            string Loc(string key) => LocalizationManager.Instance[key];

            // "Every N" days or weeks.
            IntervalCombo.Items.Clear();
            for (var i = 1; i <= 30; i++)
            {
                IntervalCombo.Items.Add(Item(i.ToString(CultureInfo.InvariantCulture), i));
            }
            IntervalCombo.SelectedIndex = 0;

            // Repeat the task within its scheduled day.
            RepetitionIntervalCombo.Items.Clear();
            foreach (var minutes in new[] { 5, 10, 15, 30, 60, 120, 240, 360, 720 })
            {
                var text = minutes < 60
                    ? minutes + " " + Loc("MinutesShort")
                    : (minutes / 60) + " " + Loc("HoursShort");
                RepetitionIntervalCombo.Items.Add(Item(text, TimeSpan.FromMinutes(minutes)));
            }
            RepetitionIntervalCombo.SelectedIndex = 3;

            RepetitionDurationCombo.Items.Clear();
            RepetitionDurationCombo.Items.Add(Item(Loc("DurationIndefinite"), TimeSpan.Zero));
            foreach (var hours in new[] { 1, 4, 8, 12, 24 })
            {
                var text = hours < 24
                    ? hours + " " + Loc("HoursShort")
                    : "1 " + Loc("DaysShort");
                RepetitionDurationCombo.Items.Add(Item(text, TimeSpan.FromHours(hours)));
            }
            RepetitionDurationCombo.SelectedIndex = 0;

            ExpiryDatePicker.SelectedDate = DateTime.Today.AddYears(1);

            // Task Scheduler's own default priority for a task is 7, which is below normal.
            PriorityCombo.Items.Clear();
            PriorityCombo.Items.Add(Item(Loc("PriorityBelowNormal"), ProcessPriorityClass.BelowNormal));
            PriorityCombo.Items.Add(Item(Loc("PriorityNormal"), ProcessPriorityClass.Normal));
            PriorityCombo.Items.Add(Item(Loc("PriorityLow"), ProcessPriorityClass.Idle));
            PriorityCombo.Items.Add(Item(Loc("PriorityHigh"), ProcessPriorityClass.High));
            PriorityCombo.SelectedIndex = 0;

            RestartIntervalCombo.Items.Clear();
            foreach (var minutes in new[] { 1, 5, 10, 15, 30, 60 })
            {
                RestartIntervalCombo.Items.Add(
                    Item(minutes.ToString(CultureInfo.InvariantCulture), TimeSpan.FromMinutes(minutes)));
            }
            RestartIntervalCombo.SelectedIndex = 1;

            RestartCountCombo.Items.Clear();
            foreach (var count in new[] { 1, 2, 3, 5, 10 })
            {
                RestartCountCombo.Items.Add(Item(count.ToString(CultureInfo.InvariantCulture), count));
            }
            RestartCountCombo.SelectedIndex = 2;
        }

        /// <summary>Reads the value a combo item carries, rather than its label.</summary>
        private static T SelectedValue<T>(ComboBox combo, T fallback)
        {
            return combo?.SelectedItem is ComboBoxItem item && item.Tag is T value ? value : fallback;
        }

        private void LoadTimeOptions()
        {
            if (StartTimeCombo == null)
                return;

            StartTimeCombo.Items.Clear();
            for (int hour = 0; hour < 24; hour++)
            {
                for (int minute = 0; minute < 60; minute += 15)
                {
                    TimeSpan time = new TimeSpan(hour, minute, 0);
                    string timeString = time.ToString(@"hh\:mm");
                    StartTimeCombo.Items.Add(timeString);
                }
            }
            int defaultIndex = StartTimeCombo.Items.IndexOf("08:00");
            StartTimeCombo.SelectedIndex = defaultIndex >= 0 ? defaultIndex : 0;

            if (IdleDurationCombo != null)
            {
                var defaultIdleDurationItem = IdleDurationCombo.Items
                    .Cast<ComboBoxItem>()
                    .FirstOrDefault(item => item.Content.ToString() == "10");

                if (defaultIdleDurationItem != null)
                {
                    IdleDurationCombo.SelectedItem = defaultIdleDurationItem;
                }
            }
        }

        private void BrowseSource_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(SelectedSourceRemote))
            {
                ThemedMessageBox.Show(
                    LocalizationManager.Instance["PleaseSelectSourceRemoteFirst"],
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                return;
            }

            var logger = _loggerFactory.CreateLogger<DirectoryBrowserViewModel>();
            var vm = new DirectoryBrowserViewModel(_rcloneService, _previewCache, logger, SelectedSourceRemote, true);
            var dialog = new DirectoryBrowserDialog(vm) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                SourcePath = dialog.SelectedPath;
            }
        }

        private void BrowseTarget_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(SelectedTargetRemote))
            {
                ThemedMessageBox.Show(
                    LocalizationManager.Instance["PleaseSelectTargetRemoteFirst"],
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                return;
            }

            var logger = _loggerFactory.CreateLogger<DirectoryBrowserViewModel>();
            var vm = new DirectoryBrowserViewModel(_rcloneService, _previewCache, logger, SelectedTargetRemote, false);
            var dialog = new DirectoryBrowserDialog(vm) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                TargetPath = dialog.SelectedPath;
            }
        }

        private void CreateTaskButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Input validation
                if (string.IsNullOrWhiteSpace(SelectedSourceRemote) || string.IsNullOrWhiteSpace(SourcePath))
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["PleaseSelectSourceRemoteFirst"],
                        LocalizationManager.Instance["Error"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning
                    );
                    return;
                }
                if (string.IsNullOrWhiteSpace(SelectedTargetRemote) || string.IsNullOrWhiteSpace(TargetPath))
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["PleaseSelectTargetRemoteFirst"],
                        LocalizationManager.Instance["Error"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning
                    );
                    return;
                }
                if (!StartDatePicker.SelectedDate.HasValue)
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["PleaseSelectValidStartDate"],
                        LocalizationManager.Instance["Error"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning
                    );
                    return;
                }
                var startDate = StartDatePicker.SelectedDate.Value;
                string timeString = StartTimeCombo.SelectedItem?.ToString();
                if (!TimeSpan.TryParseExact(timeString, "hh\\:mm", CultureInfo.InvariantCulture, out var startTime))
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["InvalidStartTime"],
                        LocalizationManager.Instance["Error"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning
                    );
                    return;
                }
                var startBoundary = startDate.Date + startTime;

                using (TaskService ts = new TaskService())
                {
                    string rclonePath = GetRclonePath();
                    _logger.LogInformation($"Using rclone path: {rclonePath}");

                    // Create descriptive task name
                    string CreateDescriptiveTaskName()
                    {
                        // Base format: DriveSync_[SyncMode]_[SourceRemote]_to_[TargetRemote]_[Timestamp]
                        string syncModeShorthand = SelectedSyncMode.Value switch
                        {
                            SyncType.Mirror => "Mirror",
                            SyncType.Backup => "Backup",
                            SyncType.Move => "Move",
                            _ => "Sync"
                        };

                        // Sanitize remote names to remove special characters and spaces
                        string sanitizedSourceRemote = Regex.Replace(SelectedSourceRemote, @"[^\w\-]", "_");
                        string sanitizedTargetRemote = Regex.Replace(SelectedTargetRemote, @"[^\w\-]", "_");

                        // Truncate remote names if they're too long
                        sanitizedSourceRemote = sanitizedSourceRemote.Length > 20
                            ? sanitizedSourceRemote.Substring(0, 20)
                            : sanitizedSourceRemote;

                        sanitizedTargetRemote = sanitizedTargetRemote.Length > 20
                            ? sanitizedTargetRemote.Substring(0, 20)
                            : sanitizedTargetRemote;

                        // Create timestamp in a compact format
                        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

                        // Construct the task name
                        string taskName = $"DriveSync_{syncModeShorthand}_{sanitizedSourceRemote}_to_{sanitizedTargetRemote}_{timestamp}";

                        // Ensure the task name is valid (Windows has some restrictions on task names)
                        taskName = new string(taskName.Select(c =>
                                            char.IsLetterOrDigit(c) || c == '_' || c == '-'
                                            ? c
                                            : '_').ToArray());

                        return taskName;
                    }

                    // Create new task definition
                    var td = ts.NewTask();

                    // A schedule being changed keeps its own name, so it is replaced rather
                    // than joined by a second copy of itself.
                    string taskName = _editingTask ?? CreateDescriptiveTaskName();
                    td.RegistrationInfo.Description = $"Scheduled DriveSync ({SelectedSyncMode.Value}) from {SelectedSourceRemote}:{SourcePath} to {SelectedTargetRemote}:{TargetPath}";
                    td.Principal.LogonType = TaskLogonType.InteractiveToken;
                    td.Principal.RunLevel = RunHighestPrivilegesCheckBox.IsChecked.GetValueOrDefault()
                        ? TaskRunLevel.Highest
                        : TaskRunLevel.LUA;

                    // Qualified: WPF also defines a Trigger type.
                    Microsoft.Win32.TaskScheduler.Trigger trigger;

                    // Matched on the combo's index, not its text. The items are localized
                    // ("Daily Sync" / "Napi szinkron"), so comparing against "Daily" matched
                    // in neither language and every schedule silently became a one-shot task.
                    // Index order is fixed by the XAML: 0 one time, 1 daily, 2 weekly, 3 monthly.
                    switch (RepeatTypeCombo.SelectedIndex)
                    {
                        case 1:
                            trigger = new DailyTrigger
                            {
                                StartBoundary = startBoundary,
                                DaysInterval = (short)SelectedValue(IntervalCombo, 1)
                            };
                            break;

                        case 2:
                            trigger = new WeeklyTrigger
                            {
                                StartBoundary = startBoundary,
                                DaysOfWeek = (DaysOfTheWeek)(1 << (int)startDate.DayOfWeek),
                                WeeksInterval = (short)SelectedValue(IntervalCombo, 1)
                            };
                            break;

                        case 3:
                            trigger = new MonthlyTrigger
                            {
                                StartBoundary = startBoundary,
                                DaysOfMonth = new[] { startDate.Day },
                                // Left implicit this would depend on the library default;
                                // an empty month set means the trigger never fires.
                                MonthsOfYear = MonthsOfTheYear.AllMonths
                            };
                            break;

                        case 4:
                            trigger = new LogonTrigger
                            {
                                // Without this the trigger means "any user", which only an
                                // administrator may register; scoped to the current account
                                // it registers normally.
                                UserId = WindowsIdentity.GetCurrent().Name
                            };
                            break;

                        case 5:
                            trigger = new BootTrigger();
                            break;

                        case 6:
                            trigger = new IdleTrigger();
                            break;

                        case 7:
                            trigger = new RegistrationTrigger();
                            break;

                        default:
                            trigger = new TimeTrigger { StartBoundary = startBoundary };
                            break;
                    }

                    // Repeat within the scheduled window. Task Scheduler requires the
                    // duration to exceed the interval; zero duration means indefinitely.
                    if (RepetitionCheckBox.IsChecked.GetValueOrDefault())
                    {
                        var interval = SelectedValue(RepetitionIntervalCombo, TimeSpan.Zero);
                        var duration = SelectedValue(RepetitionDurationCombo, TimeSpan.Zero);

                        if (interval > TimeSpan.Zero)
                        {
                            trigger.Repetition.Interval = interval;
                            trigger.Repetition.Duration =
                                duration > interval ? duration : TimeSpan.Zero;
                        }
                    }

                    if (ExpiresCheckBox.IsChecked.GetValueOrDefault() &&
                        ExpiryDatePicker.SelectedDate.HasValue)
                    {
                        var expiry = ExpiryDatePicker.SelectedDate.Value.Date.AddDays(1).AddSeconds(-1);
                        if (expiry > startBoundary)
                        {
                            trigger.EndBoundary = expiry;
                        }
                    }

                    td.Triggers.Add(trigger);

                    // Configure task settings
                    td.Settings.Enabled = !DisableTaskCheckBox.IsChecked.GetValueOrDefault();
                    td.Settings.Hidden = HiddenTaskCheckBox.IsChecked.GetValueOrDefault();

                    // Network and idle settings
                    td.Settings.RunOnlyIfIdle = RunOnlyIfIdleCheckBox.IsChecked.GetValueOrDefault();
                    td.Settings.RunOnlyIfNetworkAvailable = RunOnlyIfNetworkAvailableCheckBox.IsChecked.GetValueOrDefault();

                    // Assigned unconditionally. These two default to true in Task Scheduler,
                    // so the old "only write it when the box is ticked" approach meant
                    // unticking them changed nothing and the task still refused to run on
                    // battery. Using the typed properties also removes the XML round trip.
                    td.Settings.DisallowStartIfOnBatteries = OnACPowerCheckBox.IsChecked.GetValueOrDefault();
                    td.Settings.StopIfGoingOnBatteries = StopOnBatteryCheckBox.IsChecked.GetValueOrDefault();
                    td.Settings.WakeToRun = WakeToRunCheckBox.IsChecked.GetValueOrDefault();

                    // These three were named in XAML but never read, so ticking them did nothing.
                    td.Settings.StartWhenAvailable = StartWhenAvailableCheckBox.IsChecked.GetValueOrDefault();
                    td.Settings.AllowDemandStart = AllowDemandStartCheckBox.IsChecked.GetValueOrDefault();
                    td.Settings.AllowHardTerminate = ForceKillCheckBox.IsChecked.GetValueOrDefault();

                    // Idle behaviour that pairs with "run only when idle".
                    td.Settings.IdleSettings.StopOnIdleEnd = StopOnIdleEndCheckBox.IsChecked.GetValueOrDefault();
                    td.Settings.IdleSettings.RestartOnIdle = RestartOnIdleCheckBox.IsChecked.GetValueOrDefault();

                    td.Settings.Priority = SelectedValue(PriorityCombo, ProcessPriorityClass.BelowNormal);

                    // RestartCount is only accepted alongside RestartInterval.
                    if (RestartOnFailureCheckBox.IsChecked.GetValueOrDefault())
                    {
                        td.Settings.RestartInterval = SelectedValue(RestartIntervalCombo, TimeSpan.FromMinutes(5));
                        td.Settings.RestartCount = SelectedValue(RestartCountCombo, 3);
                    }

                    // Only meaningful for a task that expires, so it is tied to the end date.
                    if (DeleteExpiredCheckBox.IsChecked.GetValueOrDefault() &&
                        ExpiresCheckBox.IsChecked.GetValueOrDefault())
                    {
                        td.Settings.DeleteExpiredTaskAfter = TimeSpan.FromDays(30);
                    }

                    if (RunOnlyIfIdleCheckBox.IsChecked.GetValueOrDefault() &&
                        IdleDurationCombo.SelectedItem is ComboBoxItem selectedItem &&
                        int.TryParse(selectedItem.Content.ToString(), out int idleMins))
                    {
                        td.Settings.IdleSettings.IdleDuration = TimeSpan.FromMinutes(idleMins);
                    }

                    // Multiple instance handling
                    td.Settings.MultipleInstances = MultipleInstancesCombo.SelectedIndex switch
                    {
                        0 => TaskInstancesPolicy.Queue,
                        1 => TaskInstancesPolicy.StopExisting,
                        2 => TaskInstancesPolicy.IgnoreNew,
                        3 => TaskInstancesPolicy.Parallel,
                        _ => TaskInstancesPolicy.IgnoreNew
                    };

                    // Execution time limit
                    if (StopAfterCheckBox.IsChecked.GetValueOrDefault() &&
                        int.TryParse(ExecutionTimeLimitBox.Text, out int limitMins))
                    {
                        td.Settings.ExecutionTimeLimit = TimeSpan.FromMinutes(limitMins);
                    }

                    // Determine command verb
                    string commandVerb = SelectedSyncMode.Value switch
                    {
                        SyncType.Mirror => "sync",
                        SyncType.Backup => "copy",
                        SyncType.Move => "move",
                        _ => "sync"
                    };

                    // The log lives beside the app's own data, not next to rclone.exe:
                    // that directory is often read-only (Program Files), which used to make
                    // the whole scheduled command fail before the sync even started.
                    string logDirectory = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "DriveSync",
                        "Logs");
                    Directory.CreateDirectory(logDirectory);
                    // One log per schedule rather than one shared by all of them, so a run
                    // can be read back and reported without untangling it from the others.
                    string logPath = Path.Combine(
                        logDirectory, "ScheduledSync-" + taskName + ".log");

                    // The same arguments a sync started from the window would get, so an
                    // unattended run keeps the delete limit, the copies of replaced files and
                    // the bandwidth settings instead of running with none of them.
                    var arguments = _rcloneService.BuildSyncArguments(
                        SelectedSourceRemote,
                        SourcePath.TrimStart('/'),
                        SelectedTargetRemote,
                        TargetPath.TrimStart('/'),
                        SelectedSyncMode.Value,
                        dryRun: false,
                        backupFolderName: taskName).ToList();

                    arguments.Add("--log-file");
                    arguments.Add(logPath);
                    arguments.Add("--log-level");
                    arguments.Add("INFO");
                    arguments.Add("--stats");
                    arguments.Add("1m");
                    arguments.Add("--stats-one-line");

                    // Windows starts rclone itself. Nothing interprets this line but the
                    // argument parser every Windows program shares, so no shell is involved
                    // at any point: not to build it, not to run it. A scheduled task that
                    // launches a shell is also the shape endpoint protection scores on, which
                    // is worth avoiding in an application people install on their own machine.
                    string commandLine = WindowsCommandLine.For(arguments);

                    _logger.LogInformation($"Scheduled task will run: {rclonePath} {commandLine}");

                    td.Actions.Add(new ExecAction(
                        rclonePath,
                        commandLine,
                        Path.GetDirectoryName(rclonePath)
                    ));

                    // Register the task
                    // What the form was filled in with, kept with the schedule so it can be
                    // opened and changed later without anything being inferred.
                    td.Data = SnapshotForm();

                    ts.RootFolder.RegisterTaskDefinition(
                        taskName,
                        td,
                        _editingTask == null ? TaskCreation.Create : TaskCreation.CreateOrUpdate,
                        null,
                        null,
                        TaskLogonType.InteractiveToken
                    );

                    _logger.LogInformation($"Task {taskName} written successfully");

                    // A scheduled run is started by Windows, with nothing of this application
                    // there to say where its kept files belong, so that is written down now,
                    // while the schedule is being made. Its folder is named after the schedule
                    // and every run of it writes to the same place, so one record serves them
                    // all; changing the schedule writes it again.
                    _ = _rcloneService.RecordKeptDestination(
                        arguments,
                        SelectedSourceRemote,
                        SourcePath.TrimStart('/'),
                        SelectedTargetRemote,
                        TargetPath.TrimStart('/'),
                        SelectedSyncMode.Value);

                    ThemedMessageBox.Show(
                        string.Format(
                            LocalizationManager.Instance[_editingTask == null
                                ? "ScheduledTaskCreatedSuccessfully"
                                : "ScheduledTaskUpdatedSuccessfully"],
                            taskName),
                        LocalizationManager.Instance["Success"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Information
                    );

                    DialogResult = true;
                    Close();
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogError(ex, "Scheduled task creation denied");

                ThemedMessageBox.Show(
                    LocalizationManager.Instance["TaskNeedsAdminRights"],
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch (Exception ex) when ((uint)ex.HResult == 0x80070005)
            {
                _logger.LogError(ex, "Scheduled task creation denied");

                ThemedMessageBox.Show(
                    LocalizationManager.Instance["TaskNeedsAdminRights"],
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception during scheduled task creation");

                ThemedMessageBox.Show(
                    $"An unexpected error occurred: {ex.Message}",
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }
        /// <summary>
        /// Everything the form is set to, as text.
        ///
        /// Written generically over the window's own named controls rather than field by
        /// field, so a control added to the form later is carried along without anyone
        /// having to remember to add it here as well. Controls inside a style's template are
        /// not reached: this walks what the window itself contains.
        /// </summary>
        private string SnapshotForm()
        {
            var state = new Dictionary<string, string>
            {
                ["source"] = SelectedSourceRemote ?? string.Empty,
                ["sourcePath"] = SourcePath ?? string.Empty,
                ["target"] = SelectedTargetRemote ?? string.Empty,
                ["targetPath"] = TargetPath ?? string.Empty,
                ["mode"] = (SelectedSyncMode?.Value ?? SyncType.Mirror).ToString()
            };

            foreach (var element in NamedElements(this))
            {
                switch (element)
                {
                    case CheckBox box:
                        state["check:" + box.Name] = box.IsChecked.GetValueOrDefault() ? "1" : "0";
                        break;

                    case ComboBox combo:
                        state["pick:" + combo.Name] =
                            combo.SelectedIndex.ToString(CultureInfo.InvariantCulture);
                        break;

                    case DatePicker picker:
                        state["date:" + picker.Name] = picker.SelectedDate.HasValue
                            ? picker.SelectedDate.Value.ToString("O", CultureInfo.InvariantCulture)
                            : string.Empty;
                        break;
                }
            }

            return JsonSerializer.Serialize(state);
        }

        /// <summary>Puts the form back the way it was when this schedule was made.</summary>
        private void RestoreFrom(string taskName)
        {
            Dictionary<string, string> state = null;

            try
            {
                using var service = new TaskService();
                var task = service.GetTask(taskName);

                if (!string.IsNullOrWhiteSpace(task?.Definition?.Data))
                {
                    state = JsonSerializer.Deserialize<Dictionary<string, string>>(
                        task.Definition.Data);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not read the schedule {Task}", taskName);
            }

            if (state == null)
            {
                // Made by a version that kept nothing to reopen. Rebuilding the form from
                // the task itself would be guesswork, and a wrong guess would quietly change
                // a schedule that works.
                ThemedMessageBox.Show(
                    LocalizationManager.Instance["ScheduleNotEditable"],
                    LocalizationManager.Instance["EditScheduleTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                DialogResult = false;
                Close();
                return;
            }

            if (state.TryGetValue("source", out var source)) SelectedSourceRemote = source;
            if (state.TryGetValue("sourcePath", out var sourcePath)) SourcePath = sourcePath;
            if (state.TryGetValue("target", out var target)) SelectedTargetRemote = target;
            if (state.TryGetValue("targetPath", out var targetPath)) TargetPath = targetPath;

            if (state.TryGetValue("mode", out var mode) &&
                Enum.TryParse<SyncType>(mode, out var syncType))
            {
                SelectedSyncMode = AvailableSyncModes.FirstOrDefault(m => m.Value == syncType)
                                   ?? SelectedSyncMode;
            }

            foreach (var element in NamedElements(this))
            {
                switch (element)
                {
                    case CheckBox box when state.TryGetValue("check:" + box.Name, out var ticked):
                        box.IsChecked = ticked == "1";
                        break;

                    case ComboBox combo when state.TryGetValue("pick:" + combo.Name, out var index):
                        if (int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out var at) &&
                            at >= 0 && at < combo.Items.Count)
                        {
                            combo.SelectedIndex = at;
                        }
                        break;

                    case DatePicker picker when state.TryGetValue("date:" + picker.Name, out var date):
                        picker.SelectedDate = DateTime.TryParse(
                            date, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when)
                            ? when
                            : null;
                        break;
                }
            }
        }

        /// <summary>
        /// The window's own named controls. The logical tree is walked rather than the visual
        /// one so that the named parts inside control templates, of which the styles here have
        /// many, are left alone.
        /// </summary>
        private static IEnumerable<FrameworkElement> NamedElements(DependencyObject parent)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is not DependencyObject node)
                {
                    continue;
                }

                if (node is FrameworkElement element && !string.IsNullOrEmpty(element.Name))
                {
                    yield return element;
                }

                foreach (var descendant in NamedElements(node))
                {
                    yield return descendant;
                }
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        // Supporting class for sync mode options
        public class SyncModeOption
        {
            public string DisplayName { get; set; }
            public SyncType Value { get; set; }
        }
    }
}