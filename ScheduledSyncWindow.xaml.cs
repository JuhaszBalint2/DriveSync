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

        // The user typed the name of the location or drive this schedule mirrors into, or syncs
        // both ways over, the whole of. Stored with the schedule; a run without it is refused.
        private bool _rootConfirmed;

        // Runs with rsync, and makes snapshots, as checked when the schedule is saved.
        private bool _useRsync;
        private bool _snapshots;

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
                // In the user's language, like the same choice on the main screen. These were
                // English whatever the language, and two way syncing was missing entirely, so a
                // schedule made from a two way choice quietly became a mirror.
                new SyncModeOption { DisplayName = LocalizationManager.Instance["SyncModeOption1"], Value = SyncType.Mirror },
                new SyncModeOption { DisplayName = LocalizationManager.Instance["SyncModeOption2"], Value = SyncType.Backup },
                new SyncModeOption { DisplayName = LocalizationManager.Instance["SyncModeOption3"], Value = SyncType.Move },
                new SyncModeOption { DisplayName = LocalizationManager.Instance["SyncModeOption4"], Value = SyncType.TwoWay }
            };
            SelectedSyncMode = AvailableSyncModes.FirstOrDefault(x => x.Value == initialSyncType)
                ?? AvailableSyncModes.First();

            // Initialize remotes collection and load remotes
            AvailableRemotes = new ObservableCollection<string>();
            LoadRemotesAsync();

            LoadNetworkInterfaces();
            LoadAdvancedOptions();
            LoadTimeOptions();

            // Shown chosen rather than blank. A blank repeat quietly made a schedule that ran
            // once; daily is what a backup schedule is usually for, and it is there to be seen
            // and changed. A blank "if it is already running" meant ignoring the new run, which
            // is what is now shown.
            RepeatTypeCombo.SelectedIndex = 1;
            MultipleInstancesCombo.SelectedIndex = 2;

            StartDatePicker.SelectedDate = DateTime.Today;

            // A new schedule's own settings start as the application's, so ticking the box
            // changes nothing until something is actually changed.
            PrefillOwnSettings();
        }

        private void PrefillOwnSettings()
        {
            AppSettings settings;
            try
            {
                settings = AppSettings.Load();
            }
            catch
            {
                settings = new AppSettings();
            }

            OwnKeepReplacedCheckBox.IsChecked = settings.BackupReplacedFiles;
            OwnExcludedBox.Text = string.Join(", ", settings.ExcludedPaths);
            OwnIncludedBox.Text = string.Join(", ", settings.IncludedPaths);

            var items = OwnMaxDeleteCombo.Items.OfType<ComboBoxItem>().ToList();
            OwnMaxDeleteCombo.SelectedItem =
                items.FirstOrDefault(i => (string)i.Tag == settings.MaxDeleteLimit.ToString(CultureInfo.InvariantCulture))
                ?? items.Where(i => int.Parse((string)i.Tag, CultureInfo.InvariantCulture) >= settings.MaxDeleteLimit && (string)i.Tag != "0")
                        .OrderBy(i => int.Parse((string)i.Tag, CultureInfo.InvariantCulture))
                        .FirstOrDefault()
                ?? items.First();

            SelectAtLeast(OwnMaxSizeCombo, settings.MaxFileSizeMb);
            SelectAtLeast(OwnMaxAgeCombo, settings.MaxAgeDays);
            SelectAtLeast(OwnMinAgeCombo, settings.MinAgeMinutes);

            // Starts as the application's speed, whatever that is, timetable included.
            OwnBandwidthCombo.SelectedIndex = 0;

            OwnConflictRuleCombo.SelectedItem = OwnConflictRuleCombo.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals(i.Tag as string, settings.TwoWayConflictRule, StringComparison.Ordinal))
                ?? OwnConflictRuleCombo.Items[0];
            OwnKeepLoserCheckBox.IsChecked = settings.TwoWayKeepLoser;
        }

        /// <summary>
        /// Selects the entry for a number, or the nearest larger one: a wider limit, never a
        /// narrower one, so nothing is left out that the user meant to include. Zero, and
        /// anything past the last entry, select the first.
        /// </summary>
        private static void SelectAtLeast(ComboBox comboBox, int value)
        {
            var items = comboBox.Items.OfType<ComboBoxItem>().ToList();

            comboBox.SelectedItem = value <= 0
                ? items.First()
                : items
                      .Where(i => int.TryParse(i.Tag as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v >= value)
                      .OrderBy(i => int.Parse((string)i.Tag, CultureInfo.InvariantCulture))
                      .FirstOrDefault()
                  ?? items.First();
        }

        /// <summary>Keeping the other version only means something once a rule picks a winner, as in Settings.</summary>
        private void OwnConflictRuleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (OwnKeepLoserCheckBox != null)
            {
                OwnKeepLoserCheckBox.IsEnabled = !string.Equals(TagOf(OwnConflictRuleCombo, "none"), "none", StringComparison.Ordinal);
            }
        }

        private static string TagOf(ComboBox combo, string fallback) =>
            (combo.SelectedItem as ComboBoxItem)?.Tag as string ?? fallback;

        /// <summary>What the schedule does: "sync", or one of the two kinds of check.</summary>
        private string ChosenTask => ScheduleTaskCombo == null ? "sync" : TagOf(ScheduleTaskCombo, "sync");

        private bool IsCheckChosen => !string.Equals(ChosenTask, "sync", StringComparison.Ordinal);

        private void ScheduleTaskCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateForTask();

        /// <summary>
        /// A check changes nothing, so the sync mode and the settings about what a sync may change
        /// do not apply to it, and are shown as not applying rather than left to look as if they did.
        /// Its filters, the files it looks at, still do.
        /// </summary>
        private void UpdateForTask()
        {
            if (SyncModePanel == null || CheckHintText == null || OwnKeepLoserCheckBox == null)
            {
                // Still being built.
                return;
            }

            var check = IsCheckChosen;
            SyncModePanel.IsEnabled = !check;
            CheckHintText.Visibility = check ? Visibility.Visible : Visibility.Collapsed;

            OwnKeepReplacedCheckBox.IsEnabled = !check;
            OwnMaxDeleteCombo.IsEnabled = !check;
            OwnBandwidthCombo.IsEnabled = !check;
            OwnConflictRuleCombo.IsEnabled = !check;

            // As the conflict rule sets it, and never for a check.
            OwnKeepLoserCheckBox.IsEnabled = !check &&
                !string.Equals(TagOf(OwnConflictRuleCombo, "none"), "none", StringComparison.Ordinal);
        }

        /// <summary>
        /// Starts the form as a weekly check of these two places: of everything at the source being
        /// at the destination, or of both places matching exactly.
        /// </summary>
        public void PresetCheck(bool complete)
        {
            var tag = complete ? ScheduledRun.TaskCheckComplete : ScheduledRun.TaskCheckMatch;
            ScheduleTaskCombo.SelectedItem = ScheduleTaskCombo.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals(i.Tag as string, tag, StringComparison.Ordinal))
                ?? ScheduleTaskCombo.SelectedItem;

            // Weekly: often enough to catch a problem, rarely enough to stay out of the way.
            RepeatTypeCombo.SelectedIndex = 2;
            UpdateForTask();
        }

        /// <summary>
        /// Starts the form with the program and the dated folders chosen for the sync on screen.
        /// </summary>
        public void PresetEngine(bool useRsync, bool datedFolders)
        {
            UseRsyncCheckBox.IsChecked = useRsync;
            SnapshotsCheckBox.IsChecked = datedFolders;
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
                var rsyncServers = RsyncServers.All();
                AvailableRemotes.Clear();

                if ((remotes != null && remotes.Any()) || rsyncServers.Count > 0)
                {
                    foreach (var r in remotes ?? Array.Empty<string>())
                    {
                        AvailableRemotes.Add(r.TrimEnd(':'));
                    }

                    // The rsync servers the user added, which a schedule runs with rsync.
                    foreach (var server in rsyncServers)
                    {
                        AvailableRemotes.Add(RsyncServers.LocationName(server));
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
                // The same folder on both sides, or one inside the other, as the main window refuses:
                // a schedule did not ask, and mirrored a folder into itself every night.
                if (MainViewModel.PlacesOverlap(SelectedSourceRemote, SourcePath, SelectedTargetRemote, TargetPath, null))
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["SummarySamePlace"],
                        LocalizationManager.Instance["Error"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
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

                if (!IsCheckChosen && SelectedSyncMode.Value == SyncType.TwoWay && !HasTwoWayBaseline())
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["TwoWayNotSchedulable"],
                        LocalizationManager.Instance["Error"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                // rsync, chosen or needed for an rsync server, is checked now rather than failing at
                // night: it cannot sync both ways, must reach both places, and must be installed.
                var rsyncServerChosen = RsyncServers.IsServerName(SelectedSourceRemote) || RsyncServers.IsServerName(SelectedTargetRemote);
                if (IsCheckChosen && rsyncServerChosen)
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["RsyncServerNoCheck"],
                        LocalizationManager.Instance["Error"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                _useRsync = !IsCheckChosen && (UseRsyncCheckBox.IsChecked == true || rsyncServerChosen);
                if (_useRsync)
                {
                    string? whyNot = null;
                    if (SelectedSyncMode.Value == SyncType.TwoWay)
                    {
                        whyNot = LocalizationManager.Instance["RsyncNoTwoWay"];
                    }
                    else if (!RsyncCommands.CanRun(SelectedSourceRemote, SelectedTargetRemote, out var unreachable))
                    {
                        whyNot = unreachable;
                    }
                    else if (RsyncSetup.Resolve(AppSettings.Load()) == null)
                    {
                        whyNot = LocalizationManager.Instance["RsyncNotInstalled"];
                    }

                    if (whyNot != null)
                    {
                        ThemedMessageBox.Show(whyNot, LocalizationManager.Instance["Error"], MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                }

                // With rsync for a copy or a mirror, each a whole snapshot; with rclone for a copy,
                // a full copy now and then and the changes since it in between.
                _snapshots = !IsCheckChosen && SnapshotsCheckBox.IsChecked == true &&
                             (_useRsync
                                 ? SelectedSyncMode.Value is SyncType.Backup or SyncType.Mirror
                                 : SelectedSyncMode.Value == SyncType.Backup);

                if (!IsCheckChosen && SnapshotsCheckBox.IsChecked == true && !_snapshots)
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["DatedNeedsCopy"],
                        LocalizationManager.Instance["Error"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                var hooksProblem = HooksPanel.Problem();
                if (hooksProblem != null)
                {
                    ThemedMessageBox.Show(hooksProblem, LocalizationManager.Instance["Error"], MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // A mirror into the whole of a location or a drive, or a two way sync over the whole
                // of one, deletes there on every run, with nobody watching. Confirmed here once, by
                // typing its name; a scheduled run without that confirmation is refused. A snapshot
                // run deletes nothing.
                _rootConfirmed = false;
                if (!IsCheckChosen && !_snapshots && RcloneService.CoversWholePlace(
                        SelectedSyncMode.Value, SelectedSourceRemote, SourcePath, SelectedTargetRemote, TargetPath))
                {
                    var (wholeRemote, wholePath) = RcloneGuard.IsRoot(SelectedTargetRemote, TargetPath)
                        ? (SelectedTargetRemote, TargetPath)
                        : (SelectedSourceRemote, SourcePath);

                    var described = RcloneGuard.DescribeRoot(wholeRemote, wholePath);

                    if (!TypedConfirmation.Ask(
                            string.Format(LocalizationManager.Instance["RootConfirmTitle"], described),
                            string.Format(
                                LocalizationManager.Instance[SelectedSyncMode.Value == SyncType.TwoWay
                                    ? "ScheduleRootConfirmTwoWay"
                                    : "ScheduleRootConfirmMirror"],
                                described,
                                wholeRemote),
                            wholeRemote,
                            LocalizationManager.Instance["RootConfirmAccept"]))
                    {
                        return;
                    }

                    _rootConfirmed = true;
                }

                using (TaskService ts = new TaskService())
                {
                    // Only noted: a schedule starts DriveSync, which finds rclone itself when it
                    // runs. Looking for rclone.exe in a few fixed folders here refused every
                    // schedule where rclone was found only on the system path.
                    _logger.LogInformation("rclone for this schedule's runs: {Rclone}", AppSettings.ResolveRcloneExecutable());

                    // Create descriptive task name
                    string CreateDescriptiveTaskName()
                    {
                        // Base format: DriveSync_[SyncMode]_[SourceRemote]_to_[TargetRemote]_[Timestamp]
                        string syncModeShorthand = IsCheckChosen ? "Check" : SelectedSyncMode.Value switch
                        {
                            SyncType.Mirror => "Mirror",
                            SyncType.Backup => "Backup",
                            SyncType.Move => "Move",
                            SyncType.TwoWay => "TwoWay",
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
                    td.RegistrationInfo.Description = IsCheckChosen
                        ? $"Scheduled DriveSync check ({(ChosenTask == ScheduledRun.TaskCheckComplete ? "complete" : "match")}) of {SelectedSourceRemote}:{SourcePath} against {SelectedTargetRemote}:{TargetPath}"
                        : $"Scheduled DriveSync ({SelectedSyncMode.Value}) from {SelectedSourceRemote}:{SourcePath} to {SelectedTargetRemote}:{TargetPath}";
                    td.Principal.LogonType = TaskLogonType.InteractiveToken;
                    // With the person's own rights, as the application now runs: an administrator's
                    // would have DriveSync run, without a prompt, what any program can change in
                    // the person's folders. See TaskRights.
                    td.Principal.RunLevel = DriveSync.WPF.Services.TaskRights.Level;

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

                    // Windows starts this application and names the schedule; the application
                    // reads what the schedule is for, gives the run a folder of its own for
                    // anything it replaces, and starts rclone. A command fixed at this moment
                    // could not do that, because it cannot carry the date of each run.
                    Directory.CreateDirectory(Path.GetDirectoryName(
                        ScheduledTaskMigration.ScheduledLogPath(taskName))!);

                    td.Actions.Add(ScheduledRun.ActionFor(taskName));

                    _logger.LogInformation(
                        $"Scheduled task will run: {ScheduledRun.CurrentExecutable} {ScheduledRun.Argument} {taskName}");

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

                    // Each run writes its own record of where its kept files belong, at the
                    // moment it runs, so nothing is written down here.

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
                    string.Format(LocalizationManager.Instance["UnexpectedErrorWithReason"], ex.Message),
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }
        /// <summary>
        /// Whether this pair of places has had its first two way sync, which only a person
        /// can start because it needs an answer about which side is right.
        /// </summary>
        private bool HasTwoWayBaseline()
        {
            try
            {
                return AppSettings.Load().TwoWayBaselines.Contains(AppSettings.TwoWayPair(
                    SelectedSourceRemote, SourcePath, SelectedTargetRemote, TargetPath));
            }
            catch
            {
                return false;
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
                // A check stores no sync mode, so that an older DriveSync refuses it rather than
                // syncing; what it does is under a key of its own.
                ["mode"] = IsCheckChosen ? ScheduledRun.CheckMode : (SelectedSyncMode?.Value ?? SyncType.Mirror).ToString(),
                [ScheduledRun.TaskKey] = ChosenTask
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

                    case TextBox box:
                        state["text:" + box.Name] = box.Text ?? string.Empty;
                        break;
                }
            }

            // What a scheduled run reads, under names of its own rather than the names of
            // controls, so rearranging the form cannot change what a schedule does.
            state[ScheduledRun.OwnSettingsKey] = UseOwnSettingsCheckBox.IsChecked == true ? "1" : "0";
            state[ScheduledRun.KeepReplacedKey] = OwnKeepReplacedCheckBox.IsChecked == true ? "1" : "0";
            state[ScheduledRun.MaxDeleteKey] = (OwnMaxDeleteCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "100";
            state[ScheduledRun.ExcludedKey] = string.Join(",", ScheduledRun.SplitList(OwnExcludedBox.Text));
            state[ScheduledRun.IncludedKey] = string.Join(",", ScheduledRun.SplitList(OwnIncludedBox.Text));
            state[ScheduledRun.MaxSizeKey] = TagOf(OwnMaxSizeCombo, "0");
            state[ScheduledRun.MaxAgeKey] = TagOf(OwnMaxAgeCombo, "0");
            state[ScheduledRun.MinAgeKey] = TagOf(OwnMinAgeCombo, "0");
            state[ScheduledRun.BandwidthKey] = TagOf(OwnBandwidthCombo, ScheduledRun.BandwidthAsApp);
            state[ScheduledRun.ConflictRuleKey] = TagOf(OwnConflictRuleCombo, "none");
            state[ScheduledRun.KeepLoserKey] = OwnKeepLoserCheckBox.IsChecked == true ? "1" : "0";

            // A condition rather than a setting: it applies whether or not the schedule has
            // settings of its own.
            state[ScheduledRun.SkipMeteredKey] = SkipMeteredCheckBox.IsChecked == true ? "1" : "0";

            // Confirmed by typing, when this schedule covers the whole of a location or a drive.
            state[ScheduledRun.RootConfirmedKey] = _rootConfirmed ? "1" : "0";

            // Which program runs it, and whether each run is a snapshot.
            state[ScheduledRun.EngineKey] = _useRsync ? ScheduledRun.EngineRsync : "rclone";
            state[ScheduledRun.SnapshotsKey] = _snapshots ? "1" : "0";

            // What happens before and after each run.
            state[ScheduledRun.HooksKey] = HooksPanel.Read().ToJson();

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

                // Rebuilt from an older task: it knows what to sync but not how the form
                // was filled in. Opening it would show default times, and saving would put
                // them on a schedule that has its own.
                if (state != null && state.TryGetValue("partial", out var partial) && partial == "1")
                {
                    state = null;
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
                        else if (at < 0)
                        {
                            // Saved with nothing chosen, from before these started out chosen.
                            // Shown as what such a schedule actually does, so saving it again
                            // changes nothing: a single run, and a new run ignored while one is
                            // still going.
                            if (ReferenceEquals(combo, RepeatTypeCombo))
                            {
                                combo.SelectedIndex = 0;
                            }
                            else if (ReferenceEquals(combo, MultipleInstancesCombo))
                            {
                                combo.SelectedIndex = 2;
                            }
                        }
                        break;

                    case TextBox box when state.TryGetValue("text:" + box.Name, out var text):
                        box.Text = text;
                        break;

                    case DatePicker picker when state.TryGetValue("date:" + picker.Name, out var date):
                        picker.SelectedDate = DateTime.TryParse(
                            date, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when)
                            ? when
                            : null;
                        break;
                }
            }

            // From the key the run reads, not from how the box was left: a box ticked while rsync
            // was chosen and left ticked when it was not meant nothing then, and would now make
            // dated folders with rclone on the next save.
            if (state.TryGetValue(ScheduledRun.SnapshotsKey, out var snapshotsSaved))
            {
                SnapshotsCheckBox.IsChecked = snapshotsSaved == "1";
            }

            // What happens before and after each run, from its own key.
            HooksPanel.Load(state.TryGetValue(ScheduledRun.HooksKey, out var hooksJson)
                ? JobHooks.FromJson(hooksJson)
                : new JobHooks());

            // What the schedule does is read from its own key, whatever the form's layout was.
            if (state.TryGetValue(ScheduledRun.TaskKey, out var doing))
            {
                ScheduleTaskCombo.SelectedItem = ScheduleTaskCombo.Items
                    .OfType<ComboBoxItem>()
                    .FirstOrDefault(i => string.Equals(i.Tag as string, doing, StringComparison.Ordinal))
                    ?? ScheduleTaskCombo.Items[0];
            }

            UpdateForTask();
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