using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Shell;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using DriveSync.WPF.Views;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.ViewModels
{
    /// <summary>
    /// Saved jobs, following folders as they change, schedules that have fallen behind, the
    /// progress shown on the taskbar button, and folders handed over from Windows Explorer.
    /// </summary>
    public partial class MainViewModel
    {
        /// <summary>How the last run started from the window ended, for running jobs one after another.</summary>
        private enum RunOutcome
        {
            /// <summary>Not started after all: a question before it was answered no.</summary>
            Declined,
            Succeeded,
            Failed,
            Cancelled
        }

        private RunOutcome _lastRunOutcome = RunOutcome.Declined;

        private JobWatcher? _jobWatcher;

        public ObservableCollection<SavedJob> SavedJobs { get; } = new ObservableCollection<SavedJob>();

        public bool HasSavedJobs => SavedJobs.Count > 0;

        /// <summary>Called once, from the constructor.</summary>
        private void InitialiseJobs()
        {
            foreach (var job in SavedJobStore.Load())
            {
                SavedJobs.Add(job);
            }

            SavedJobs.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSavedJobs));
            BuildSpeedChoices();

            _jobWatcher = new JobWatcher(_rcloneService, _logger);
            _jobWatcher.JobRan += (id, succeeded, problem) =>
                Application.Current?.Dispatcher.InvokeAsync(() => OnWatchedRun(id, succeeded, problem));

            LocalizationManager.Instance.PropertyChanged += (_, e) =>
            {
                if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == "CurrentLanguage")
                {
                    foreach (var job in SavedJobs)
                    {
                        job.RefreshText();
                    }

                    BuildSpeedChoices();
                    RefreshWatching();

                    if (HasOverdue)
                    {
                        _ = CheckOverdueAsync(notify: false);
                    }
                }
            };

            // Schedules that have stopped completing are looked for now and every few hours
            // after, since DriveSync may stay open beside the clock for days.
            _overdueTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(4) };
            _overdueTimer.Tick += (_, _) => _ = CheckOverdueAsync(notify: true);
            _overdueTimer.Start();
            _ = CheckOverdueAsync(notify: true);
        }

        private void SaveJobs() => SavedJobStore.Save(SavedJobs);

        private static Window? Owner => Application.Current?.MainWindow is { IsVisible: true } window ? window : null;

        /// <summary>
        /// Follows the folders of the jobs set to sync when files change. Called whenever the
        /// jobs or the locations change, since either decides what can be followed.
        /// </summary>
        private void RefreshWatching()
        {
            if (_jobWatcher == null)
            {
                return;
            }

            var problems = _jobWatcher.Watch(SavedJobs.ToList(), new Dictionary<string, string>(_localRoots, StringComparer.OrdinalIgnoreCase));

            foreach (var job in SavedJobs)
            {
                job.WatchProblem = job.WatchForChanges && problems.TryGetValue(job.Id, out var problem)
                    ? problem
                    : string.Empty;
            }
        }

        private void OnWatchedRun(string id, bool succeeded, string? problem)
        {
            var job = SavedJobs.FirstOrDefault(j => j.Id == id);
            if (job == null)
            {
                return;
            }

            job.LastRunUtc = DateTime.UtcNow;
            job.LastRunSucceeded = succeeded;
            SaveJobs();

            if (succeeded)
            {
                if (!IsSyncing)
                {
                    StatusMessage = string.Format(LocalizationManager.Instance["JobWatchCopied"], job.Name);
                }

                return;
            }

            var reason = string.IsNullOrWhiteSpace(problem) ? LocalizationManager.Instance["JobWatchFailedUnknown"] : problem;
            _notificationService.ShowSyncFailed(string.Format(LocalizationManager.Instance["JobWatchFailed"], job.Name, reason));

            if (!IsSyncing)
            {
                StatusMessage = string.Format(LocalizationManager.Instance["JobWatchFailed"], job.Name, reason);
            }
        }

        /// <summary>Notes the end of a run from the window on the saved job it was, if any.</summary>
        private void NoteRunOnJobs(string sourceRemote, string sourcePath, string targetRemote, string targetPath, SyncType type)
        {
            if (_lastRunOutcome != RunOutcome.Succeeded && _lastRunOutcome != RunOutcome.Failed)
            {
                return;
            }

            var changed = false;

            foreach (var job in SavedJobs.Where(j => j.Matches(sourceRemote, sourcePath, targetRemote, targetPath, type)))
            {
                job.LastRunUtc = DateTime.UtcNow;
                job.LastRunSucceeded = _lastRunOutcome == RunOutcome.Succeeded;
                changed = true;
            }

            if (changed)
            {
                SaveJobs();
            }
        }

        /// <summary>Keeps what is chosen now as a job of its own, under a name the user gives it.</summary>
        [RelayCommand]
        private void SaveJob()
        {
            if (!IsValid || SelectedSyncMode == null)
            {
                StatusMessage = LocalizationManager.Instance["InvalidSourceTarget"];
                return;
            }

            var existing = SavedJobs.FirstOrDefault(j =>
                j.Matches(SelectedSourceRemote, SourcePath, SelectedTargetRemote, TargetPath, SelectedSyncMode.Value));

            var dialog = new TextPromptDialog(
                LocalizationManager.Instance["SaveJobTitle"],
                LocalizationManager.Instance["SaveJobAction"],
                existing?.Name ?? $"{SelectedSourceRemote} → {SelectedTargetRemote}",
                LocalizationManager.Instance["SaveJobExplain"],
                isName: false);

            if (Owner != null)
            {
                dialog.Owner = Owner;
            }

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            var name = dialog.Answer.Trim();

            // The same places and mode again: the one job is renamed rather than doubled.
            if (existing != null)
            {
                existing.Name = name;
            }
            else
            {
                SavedJobs.Add(new SavedJob
                {
                    Name = name,
                    SourceRemote = SelectedSourceRemote,
                    SourcePath = SourcePath ?? string.Empty,
                    TargetRemote = SelectedTargetRemote,
                    TargetPath = TargetPath ?? string.Empty,
                    Mode = SelectedSyncMode.Value.ToString()
                });
            }

            SaveJobs();
            StatusMessage = string.Format(LocalizationManager.Instance["JobSaved"], name);
        }

        /// <summary>Puts a job's places and mode on screen. False when it cannot be, and says why.</summary>
        private bool LoadJobIntoWindow(SavedJob job)
        {
            if (job == null || IsSyncing)
            {
                return false;
            }

            string? Configured(string remote) =>
                AvailableRemotes.FirstOrDefault(r => string.Equals(r, remote, StringComparison.OrdinalIgnoreCase));

            var source = Configured(job.SourceRemote);
            var target = Configured(job.TargetRemote);

            if (source == null || target == null)
            {
                StatusMessage = string.Format(
                    LocalizationManager.Instance["JobLocationMissing"],
                    job.Name,
                    source == null ? job.SourceRemote : job.TargetRemote);
                StatusIndicatorBrush = ColorDelete;
                return false;
            }

            IsSourcePickerOpen = false;
            IsTargetPickerOpen = false;

            SelectedSourceRemote = source;
            SourcePath = job.SourcePath;
            SelectedTargetRemote = target;
            TargetPath = job.TargetPath;
            SelectedSyncMode = AvailableSyncModes.FirstOrDefault(m => m.Value == job.Type) ?? SelectedSyncMode;

            _ = RefreshSpaceAsync(source, forSource: true);
            _ = RefreshSpaceAsync(target, forSource: false);
            RememberJob();

            StatusMessage = string.Format(LocalizationManager.Instance["JobLoaded"], job.Name);
            StatusIndicatorBrush = ColorCheck;
            return true;
        }

        [RelayCommand]
        private void LoadJob(SavedJob job) => LoadJobIntoWindow(job);

        [RelayCommand]
        private async Task RunJob(SavedJob job)
        {
            if (IsSyncing || !LoadJobIntoWindow(job))
            {
                return;
            }

            await SyncAsync();
        }

        /// <summary>
        /// Runs every saved job, one after another, each the way it would run on its own, with
        /// the same questions before a mirror deletes anything. Stops at the first one cancelled;
        /// one that fails does not stop the rest, since the jobs have nothing to do with each other.
        /// </summary>
        [RelayCommand]
        private async Task RunAllJobs()
        {
            if (IsSyncing || SavedJobs.Count == 0)
            {
                return;
            }

            int succeeded = 0, failed = 0, skipped = 0;
            var stopped = false;

            foreach (var job in SavedJobs.ToList())
            {
                if (!LoadJobIntoWindow(job))
                {
                    skipped++;
                    continue;
                }

                await SyncAsync();

                switch (_lastRunOutcome)
                {
                    case RunOutcome.Succeeded:
                        succeeded++;
                        break;
                    case RunOutcome.Failed:
                        failed++;
                        break;
                    case RunOutcome.Cancelled:
                        stopped = true;
                        break;
                    default:
                        skipped++;
                        break;
                }

                if (stopped)
                {
                    break;
                }
            }

            StatusMessage = string.Format(
                LocalizationManager.Instance[stopped ? "JobsRunAllStopped" : "JobsRunAllDone"],
                succeeded, failed, skipped);
            StatusIndicatorBrush = failed > 0 || stopped ? ColorSkip : ColorCheck;
        }

        [RelayCommand]
        private void RenameJob(SavedJob job)
        {
            if (job == null)
            {
                return;
            }

            var dialog = new TextPromptDialog(
                LocalizationManager.Instance["RenameJobTitle"],
                LocalizationManager.Instance["RenameAccept"],
                job.Name,
                string.Empty,
                isName: false);

            if (Owner != null)
            {
                dialog.Owner = Owner;
            }

            if (dialog.ShowDialog() == true)
            {
                job.Name = dialog.Answer.Trim();
                SaveJobs();
            }
        }

        [RelayCommand]
        private void DeleteJob(SavedJob job)
        {
            if (job == null)
            {
                return;
            }

            if (ThemedMessageBox.Show(
                    string.Format(LocalizationManager.Instance["DeleteJobQuestion"], job.Name),
                    LocalizationManager.Instance["DeleteJobTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            SavedJobs.Remove(job);
            SaveJobs();
            RefreshWatching();
        }

        /// <summary>Starts or stops copying a job's changes as they happen.</summary>
        [RelayCommand]
        private void ToggleWatchJob(SavedJob job)
        {
            if (job == null)
            {
                return;
            }

            if (!job.WatchForChanges)
            {
                if (!job.ModeCanWatch)
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["JobWatchWrongModeExplain"],
                        job.Name,
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                if (!_localRoots.ContainsKey(job.SourceRemote))
                {
                    ThemedMessageBox.Show(
                        LocalizationManager.Instance["JobWatchNotLocalExplain"],
                        job.Name,
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                // Said once, as it is switched on: what it does and what it never does.
                if (ThemedMessageBox.Show(
                        string.Format(LocalizationManager.Instance["JobWatchExplain"], job.Name),
                        job.Name,
                        MessageBoxButton.OKCancel,
                        MessageBoxImage.Information) != MessageBoxResult.OK)
                {
                    return;
                }
            }

            job.WatchForChanges = !job.WatchForChanges;
            SaveJobs();
            RefreshWatching();
        }

        // ------------------------------------------------------------------ schedules fallen behind

        private DispatcherTimer? _overdueTimer;
        private bool _overdueDismissed;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasOverdue))]
        private string _overdueText = string.Empty;

        public bool HasOverdue => !string.IsNullOrEmpty(OverdueText);

        private async Task CheckOverdueAsync(bool notify)
        {
            IReadOnlyList<OverdueSchedule> found;

            try
            {
                found = await Task.Run(() => OverdueSchedules.Find(DateTime.UtcNow));
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not look for schedules that have fallen behind");
                return;
            }

            if (found.Count == 0)
            {
                OverdueText = string.Empty;
                return;
            }

            var first = found[0];
            var since = first.LastSuccess is DateTime last
                ? string.Format(
                    LocalizationManager.Instance["OverdueLastCompleted"],
                    last.ToString("d", CultureInfo.CurrentCulture),
                    (int)Math.Floor(first.Behind.TotalDays))
                : LocalizationManager.Instance["OverdueNeverCompleted"];

            var text = found.Count == 1
                ? string.Format(LocalizationManager.Instance["OverdueOne"], first.Description, since)
                : string.Format(LocalizationManager.Instance["OverdueMany"], found.Count, first.Description, since);

            if (!_overdueDismissed)
            {
                OverdueText = text;
            }

            if (!notify)
            {
                return;
            }

            // A notification at most once a day: a backup that has stopped needs saying, not
            // saying every few hours.
            try
            {
                var settings = AppSettings.Load();
                if (DateTime.UtcNow - settings.LastStaleNoticeUtc > TimeSpan.FromHours(20))
                {
                    settings.LastStaleNoticeUtc = DateTime.UtcNow;
                    settings.Save();
                    _notificationService.ShowNotice(LocalizationManager.Instance["OverdueTitle"], text);
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not tell the user about schedules that have fallen behind");
            }
        }

        /// <summary>Put away until DriveSync next starts; the daily notification still comes.</summary>
        [RelayCommand]
        private void DismissOverdue()
        {
            _overdueDismissed = true;
            OverdueText = string.Empty;
        }

        [RelayCommand]
        private async Task OpenOverdueSchedules()
        {
            OpenScheduledTasks();

            // A schedule may have been run or changed meanwhile.
            _overdueDismissed = false;
            await CheckOverdueAsync(notify: false);
        }

        // ------------------------------------------------------------------ speed of a running sync

        /// <summary>One speed a running sync can be switched to.</summary>
        public sealed class SpeedChoice
        {
            public string Label { get; init; } = string.Empty;

            /// <summary>The rate given to rclone, or null for whatever the settings call for now.</summary>
            public string? Rate { get; init; }

            public override string ToString() => Label;
        }

        /// <summary>
        /// The speeds a sync can be switched to while it runs, without stopping it: slower when the
        /// connection is wanted for something else, full speed when it is not.
        /// </summary>
        public ObservableCollection<SpeedChoice> SpeedChoices { get; } = new ObservableCollection<SpeedChoice>();

        [ObservableProperty]
        private SpeedChoice? _selectedSpeed;

        // Set while the choice is put back without it being a request to change anything.
        private bool _settingSpeedQuietly;

        private void BuildSpeedChoices()
        {
            var at = SelectedSpeed == null ? 0 : Math.Max(0, SpeedChoices.IndexOf(SelectedSpeed));

            string Speed(string amount) => string.Format(LocalizationManager.Instance["SpeedChoiceAmount"], amount);

            _settingSpeedQuietly = true;
            try
            {
                SpeedChoices.Clear();
                SpeedChoices.Add(new SpeedChoice { Label = LocalizationManager.Instance["SpeedChoiceAsSet"], Rate = null });
                SpeedChoices.Add(new SpeedChoice { Label = Speed(LocalizationManager.Instance["SpeedHalfMB"]), Rate = "512k" });
                SpeedChoices.Add(new SpeedChoice { Label = Speed("1 MB/s"), Rate = "1M" });
                SpeedChoices.Add(new SpeedChoice { Label = Speed("2 MB/s"), Rate = "2M" });
                SpeedChoices.Add(new SpeedChoice { Label = Speed("5 MB/s"), Rate = "5M" });
                SpeedChoices.Add(new SpeedChoice { Label = Speed("10 MB/s"), Rate = "10M" });
                SpeedChoices.Add(new SpeedChoice { Label = Speed("20 MB/s"), Rate = "20M" });
                SpeedChoices.Add(new SpeedChoice { Label = LocalizationManager.Instance["SpeedChoiceFull"], Rate = "off" });
                SelectedSpeed = SpeedChoices[Math.Min(at, SpeedChoices.Count - 1)];
            }
            finally
            {
                _settingSpeedQuietly = false;
            }
        }

        // Every run starts at the speed the settings give it.
        partial void OnIsTransferringChanged(bool value)
        {
            if (!value || SpeedChoices.Count == 0)
            {
                return;
            }

            _settingSpeedQuietly = true;
            try
            {
                SelectedSpeed = SpeedChoices[0];
            }
            finally
            {
                _settingSpeedQuietly = false;
            }
        }

        partial void OnSelectedSpeedChanged(SpeedChoice? value)
        {
            if (_settingSpeedQuietly || value == null || !IsTransferring)
            {
                return;
            }

            _ = ApplySpeedAsync(value);
        }

        private async Task ApplySpeedAsync(SpeedChoice choice)
        {
            try
            {
                // rclone changes a running sync to one rate, never to a timetable, so "as set"
                // means the rate the settings call for at this moment.
                var rate = choice.Rate ?? Bandwidth.CurrentRate(AppSettings.Load(), DateTime.Now);
                var changed = await _rcloneService.SetRunningBandwidthAsync(rate);

                StatusMessage = changed
                    ? string.Format(LocalizationManager.Instance["SpeedChanged"], choice.Label)
                    : LocalizationManager.Instance["SpeedNotChanged"];
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not change the speed of the running sync");
                StatusMessage = LocalizationManager.Instance["SpeedNotChanged"];
            }
        }

        // ------------------------------------------------------------------ the taskbar button

        /// <summary>
        /// The progress shown on DriveSync's taskbar button, so a sync can be followed while
        /// another window is in front, the way Windows shows a copy in Explorer.
        /// </summary>
        public TaskbarItemProgressState TaskbarState =>
            IsPaused ? TaskbarItemProgressState.Paused
            : !IsSyncing ? TaskbarItemProgressState.None
            : IsTransferring && ProgressValue > 0 ? TaskbarItemProgressState.Normal
            : TaskbarItemProgressState.Indeterminate;

        public double TaskbarProgress =>
            IsSyncing || IsPaused ? Math.Clamp(ProgressValue / 100.0, 0.0, 1.0) : 0.0;

        // ------------------------------------------------------------------ folders from Explorer

        private string? _pendingExplorerFolder;
        private string? _explorerFolderAsked;

        // Set once the list of locations has been read, whether or not it held any.
        private bool _remotesKnown;

        /// <summary>
        /// Takes a folder chosen with "Sync with DriveSync" in Windows Explorer as the source. Kept
        /// until the locations are known if they are not yet, as at a start from Explorer.
        /// </summary>
        public void OpenFolderFromExplorer(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            _pendingExplorerFolder = path;

            if (_remotesKnown)
            {
                ApplyExplorerFolder();
            }
        }

        /// <summary>Called once the locations are known, and when a folder is handed over.</summary>
        private void ApplyExplorerFolder()
        {
            var path = _pendingExplorerFolder;
            if (path == null)
            {
                return;
            }

            _pendingExplorerFolder = null;

            if (IsSyncing)
            {
                StatusMessage = LocalizationManager.Instance["ExplorerFolderWhileSyncing"];
                return;
            }

            string full;
            try
            {
                full = Path.GetFullPath(path.Trim().Trim('"')).TrimEnd('\\');
            }
            catch
            {
                return;
            }

            if (!Directory.Exists(full + "\\"))
            {
                StatusMessage = string.Format(LocalizationManager.Instance["ExplorerFolderMissing"], full);
                return;
            }

            // The location on this computer that holds it most closely. Never one the folder is
            // the very root of: the root of a location is not offered as a source anywhere.
            var holder = _localRoots
                .Select(r => (Name: r.Key, Root: r.Value.TrimEnd('\\', '/')))
                .Where(r => r.Root.Length > 0 &&
                            full.Length > r.Root.Length &&
                            full.StartsWith(r.Root + "\\", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.Root.Length)
                .FirstOrDefault();

            if (holder.Name != null)
            {
                IsSourcePickerOpen = false;
                IsTargetPickerOpen = false;
                SelectedSourceRemote = holder.Name;
                SourcePath = full.Substring(holder.Root.Length + 1).Replace('\\', '/');
                _ = RefreshSpaceAsync(holder.Name, forSource: true);
                RememberJob();

                StatusMessage = HasTarget
                    ? string.Format(LocalizationManager.Instance["ExplorerFolderChosen"], full)
                    : string.Format(LocalizationManager.Instance["ExplorerFolderChooseTarget"], full);
                StatusIndicatorBrush = ColorCheck;
                return;
            }

            // Not inside any location yet. The drive it is on is offered as one, once, which then
            // serves every later folder on that drive.
            var drive = Path.GetPathRoot(full);

            if (string.IsNullOrEmpty(drive) || drive.Length != 3 || drive[1] != ':' ||
                string.Equals(full + "\\", drive, StringComparison.OrdinalIgnoreCase))
            {
                ThemedMessageBox.Show(
                    LocalizationManager.Instance["ExplorerFolderUnsupported"],
                    LocalizationManager.Instance["ApplicationTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (string.Equals(_explorerFolderAsked, full, StringComparison.OrdinalIgnoreCase))
            {
                // Asked already and it did not work out; not asked over and over.
                return;
            }

            _explorerFolderAsked = full;

            var letter = char.ToUpperInvariant(drive[0]);
            var name = UniqueRemoteName(string.Format(LocalizationManager.Instance["ExplorerDriveLocationName"], letter));

            if (ThemedMessageBox.Show(
                    string.Format(LocalizationManager.Instance["ExplorerAddDriveQuestion"], full, letter, name),
                    LocalizationManager.Instance["ApplicationTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            _ = AddDriveAndChooseAsync(name, drive, full);
        }

        private async Task AddDriveAndChooseAsync(string name, string drive, string folder)
        {
            try
            {
                await _rcloneService.CreateRemote(
                    name,
                    "alias",
                    new Dictionary<string, string> { ["remote"] = drive });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not add {Drive} as a location", drive);
                StatusMessage = string.Format(
                    LocalizationManager.Instance["ExplorerAddDriveFailed"], drive, ex.Message.Split('\n')[0].Trim());
                StatusIndicatorBrush = ColorDelete;
                return;
            }

            // Chosen as soon as the list of locations has been read again.
            _pendingExplorerFolder = folder;
            LoadRemotesAsync();
        }

        /// <summary>A name rclone accepts for a location, not yet taken.</summary>
        private string UniqueRemoteName(string wanted)
        {
            var cleaned = new string(wanted
                .Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' || c == ' ' ? c : '_')
                .ToArray()).Trim();

            if (cleaned.Length == 0)
            {
                cleaned = "Local";
            }

            var name = cleaned;
            for (var i = 2; AvailableRemotes.Contains(name, StringComparer.OrdinalIgnoreCase); i++)
            {
                name = cleaned + " " + i.ToString(CultureInfo.InvariantCulture);
            }

            return name;
        }

        /// <summary>
        /// Takes in what an import from another computer brought: its jobs, its locations, its
        /// appearance, and its schedules for the warning about those that have fallen behind.
        /// </summary>
        public void ReloadAfterImport()
        {
            SavedJobs.Clear();
            foreach (var job in SavedJobStore.Load())
            {
                SavedJobs.Add(job);
            }

            try
            {
                ApplyTheme(AppSettings.Load().GetEffectiveTheme());
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not apply the imported appearance");
            }

            // Reading the locations again also decides which jobs' folders can be followed.
            LoadRemotesAsync();

            _overdueDismissed = false;
            _ = CheckOverdueAsync(notify: false);
        }

        /// <summary>Stops following folders as DriveSync closes.</summary>
        private void StopWatching()
        {
            _overdueTimer?.Stop();
            _jobWatcher?.Dispose();
            _jobWatcher = null;
        }
    }
}
