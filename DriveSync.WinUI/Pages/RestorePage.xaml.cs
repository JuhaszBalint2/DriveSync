// Ported from the WPF app's RestoreWindow: the same restore points, put back the same way.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.WinUI.Views;
using DriveSync.WPF;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Extensions.DependencyInjection;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using DriveSync.WPF.ViewModels;
using Microsoft.Extensions.Logging;

namespace DriveSync.WinUI.Pages
{
    /// <summary>
    /// One folder of kept files: a day's worth set aside by syncs started by hand, a
    /// schedule's, or the versions a restore moved out of the way.
    /// </summary>
    public partial class RestoreDay : ObservableObject
    {
        protected override void OnPropertyChanged(PropertyChangedEventArgs e)
        {
            if (Ui.Dispatcher.CheckAccess())
            {
                base.OnPropertyChanged(e);
            }
            else
            {
                Ui.Dispatcher.BeginInvoke(() => base.OnPropertyChanged(e));
            }
        }

        public RestoreDay(string name, string path)
        {
            Name = name;
            Path = path;

            if (DateTime.TryParseExact(
                    name, RcloneService.RunFolderFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var started))
            {
                IsDated = true;
                Label = started.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            }
            else if (DateTime.TryParseExact(
                    name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                // A folder from before each run had its own: it may hold the files of several
                // syncs, and nothing says where any of them came from.
                IsDated = true;
                IsSharedDay = true;
                Label = name;
            }
            else if (name.EndsWith(RcloneService.BeforeRestoreSuffix, StringComparison.Ordinal) &&
                     DateTime.TryParseExact(
                         name.Substring(0, name.Length - RcloneService.BeforeRestoreSuffix.Length),
                         "yyyy-MM-dd HH-mm-ss",
                         CultureInfo.InvariantCulture,
                         DateTimeStyles.None,
                         out var when))
            {
                IsDated = true;
                Label = string.Format(
                    LocalizationManager.Instance["RestorePointBeforeRestore"],
                    when.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            }
            else
            {
                // Scheduled runs file what they replace under the schedule's name, because a
                // scheduled task's arguments are fixed when it is made and cannot carry today's
                // date. Calling that name a day, as the wording used to, made no sense.
                Label = string.Format(LocalizationManager.Instance["RestorePointSchedule"], name);
            }
        }

        /// <summary>The folder's name on the storage location.</summary>
        public string Name { get; }

        /// <summary>What the folder is, in words.</summary>
        public string Label { get; }

        /// <summary>Where those files sit on the storage location.</summary>
        public string Path { get; }

        /// <summary>
        /// True when the name starts with the date it was made, so these can be listed newest
        /// first and the schedules' folders after them.
        /// </summary>
        public bool IsDated { get; }

        /// <summary>A day's folder from an earlier version, shared by every sync that day.</summary>
        public bool IsSharedDay { get; }

        [ObservableProperty]
        private string summary = string.Empty;

        /// <summary>Where these files came from, once the record has been read.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(OriginText))]
        private KeptRecord? record;

        /// <summary>True once the record has been looked for, found or not.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(OriginText))]
        private bool recordLooked;

        /// <summary>Where the files came from, in words, shown under the folder's name.</summary>
        public string OriginText
        {
            get
            {
                if (Record != null && !string.IsNullOrEmpty(Record.DestinationPath))
                {
                    return string.IsNullOrEmpty(Record.ScheduleName)
                        ? string.Format(
                            LocalizationManager.Instance["RestoreOrigin"],
                            Record.DestinationRemote,
                            Record.DestinationPath)
                        : string.Format(
                            LocalizationManager.Instance["RestoreOriginScheduled"],
                            Record.DestinationRemote,
                            Record.DestinationPath,
                            Record.ScheduleName);
                }

                if (!RecordLooked)
                {
                    return string.Empty;
                }

                return LocalizationManager.Instance[IsSharedDay ? "RestoreOriginShared" : "RestoreOriginUnknown"];
            }
        }
    }

    /// <summary>
    /// Brings back files that a sync overwrote or deleted.
    ///
    /// When "keep replaced files" is on, a mirror moves whatever it was about to destroy
    /// into a folder of its own instead of losing it. That made mirroring recoverable in
    /// principle; this window is what makes it recoverable in practice, because a folder
    /// full of rescued files is no use if the only way back is to know it is there.
    /// </summary>
    public sealed partial class RestorePage : Page, INotifyPropertyChanged
    {
        private readonly IRcloneService _rcloneService;
        private readonly ILogger<RestorePage>? _logger;
        private readonly ILoggerFactory? _loggerFactory;
        private readonly RemotePreviewCache? _previewCache;

        private string? _selectedRemote;
        private RestoreDay? _selectedDay;
        private string _statusMessage = string.Empty;
        private string _listError = string.Empty;
        private bool _isListing;
        private bool _isRestoring;
        private bool _isEmpty;

        // Which listing is the current one. Opening the window lists the first location
        // twice over, once by choosing it and once by asking, and switching locations
        // quickly starts a new listing while the old one is still waiting. Only the latest
        // may fill the list, or the same folders appear twice, or another location's do.
        private int _listRound;

        private CancellationTokenSource? _restoreCancellation;
        private bool _closed;

        public RestorePage()
        {
            InitializeComponent();

            _rcloneService = App.ServiceProvider.GetRequiredService<IRcloneService>();
            _loggerFactory = App.ServiceProvider.GetService<ILoggerFactory>();
            _logger = _loggerFactory?.CreateLogger<RestorePage>();
            _previewCache = App.ServiceProvider.GetService<RemotePreviewCache>();

            // The page is kept while the app runs, so a restore carries on whichever page is on
            // screen; it is read again each time it is opened, in case a sync set more aside.
            Loaded += async (_, _) =>
            {
                if (!_isRestoring)
                {
                    await LoadRemotesAsync();
                }
            };
        }

        public ObservableCollection<string> Remotes { get; } = new ObservableCollection<string>();

        public ObservableCollection<RestoreDay> Days { get; } = new ObservableCollection<RestoreDay>();

        public string? SelectedRemote
        {
            get => _selectedRemote;
            set
            {
                _selectedRemote = value;
                OnPropertyChanged();
                if (!Equals(StorageCombo.SelectedItem, value))
                {
                    _settingRemote = true;
                    StorageCombo.SelectedItem = value;
                    _settingRemote = false;
                }
            }
        }

        public RestoreDay? SelectedDay
        {
            get => _selectedDay;
            set
            {
                _selectedDay = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanRestore));
                if (!ReferenceEquals(DayList.SelectedItem, value))
                {
                    DayList.SelectedItem = value;
                }
            }
        }

        /// <summary>Something is chosen and nothing is already being put back.</summary>
        public bool CanRestore => _selectedDay != null && !_isRestoring;

        /// <summary>
        /// Switching location while a restore runs would clear the list out from under it,
        /// so the choice is held still until it finishes.
        /// </summary>
        public bool CanChangeStorage => !_isRestoring;

        public bool IsBusy => _isListing || _isRestoring;

        private bool IsListing
        {
            get => _isListing;
            set { _isListing = value; OnPropertyChanged(nameof(IsBusy)); }
        }

        private bool IsRestoring
        {
            get => _isRestoring;
            set
            {
                _isRestoring = value;
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(CanRestore));
                OnPropertyChanged(nameof(CanChangeStorage));
            }
        }

        public bool IsEmpty
        {
            get => _isEmpty;
            private set { _isEmpty = value; OnPropertyChanged(); }
        }

        /// <summary>
        /// Why the location could not be listed. Kept apart from the empty state on purpose:
        /// "nothing was ever set aside" and "this could not be opened" call for different
        /// things, and telling someone looking for a lost file that there is nothing to
        /// recover, when in fact the location was unreachable, is the worst answer possible.
        /// </summary>
        public string ListError
        {
            get => _listError;
            private set
            {
                _listError = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasListError));
            }
        }

        public bool HasListError => !string.IsNullOrEmpty(_listError);

        public string StatusMessage
        {
            get => _statusMessage;
            private set { _statusMessage = value; OnPropertyChanged(); }
        }

        private bool _settingRemote;

        private async Task LoadRemotesAsync()
        {
            try
            {
                var remotes = await _rcloneService.ListRemotes();
                var was = SelectedRemote;

                _settingRemote = true;
                Remotes.Clear();
                foreach (var remote in remotes ?? Enumerable.Empty<string>())
                {
                    Remotes.Add(remote.TrimEnd(':'));
                }

                _settingRemote = false;

                if (Remotes.Count > 0)
                {
                    SelectedRemote = was != null && Remotes.Contains(was) ? was : Remotes[0];
                    await LoadDaysAsync();
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not list the storage locations");
                StatusMessage = FirstLine(ex);
            }
        }

        private async void StorageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_settingRemote)
            {
                return;
            }

            _selectedRemote = StorageCombo.SelectedItem as string;
            OnPropertyChanged(nameof(SelectedRemote));

            try
            {
                await LoadDaysAsync();
            }
            catch (Exception ex)
            {
                // Nobody is waiting on this, so anything let out here would end the application
                // rather than the listing.
                ListError = FirstLine(ex);
                IsListing = false;
            }
        }

        /// <summary>Lists the folders of kept files on the chosen location.</summary>
        private async Task LoadDaysAsync()
        {
            var round = ++_listRound;

            Days.Clear();
            SelectedDay = null;
            IsEmpty = false;
            ListError = string.Empty;

            var remote = SelectedRemote;
            if (string.IsNullOrWhiteSpace(remote))
            {
                return;
            }

            IsListing = true;
            StatusMessage = LocalizationManager.Instance["RestoreLooking"];

            try
            {
                var entries = await _rcloneService.ListEntries(
                    remote, RcloneService.ReplacedFolderName, false, CancellationToken.None);

                if (round != _listRound)
                {
                    return;
                }

                var folders = entries
                    .Where(e => e.IsDir && !e.Name.StartsWith(".", StringComparison.Ordinal))
                    .Select(e => new RestoreDay(e.Name, $"{RcloneService.ReplacedFolderName}/{e.Name}"))
                    .ToList();

                // Dated folders newest first, then the schedules' folders by name. A plain
                // descending sort put every schedule above every date, because a letter sorts
                // after a digit.
                foreach (var day in folders.Where(d => d.IsDated).OrderByDescending(d => d.Name, StringComparer.Ordinal)
                             .Concat(folders.Where(d => !d.IsDated).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)))
                {
                    Days.Add(day);
                }

                IsEmpty = Days.Count == 0;
                StatusMessage = Days.Count == 0
                    ? string.Empty
                    : string.Format(LocalizationManager.Instance["RestoreDaysFound"], Days.Count);

                _ = DescribeDaysAsync(Days.ToList(), remote, round);
            }
            catch (Exception ex)
            {
                if (round != _listRound)
                {
                    return;
                }

                StatusMessage = string.Empty;

                if (IsNothingKept(ex))
                {
                    // The folder only appears once a sync has set something aside, so its
                    // absence is the ordinary case, not a failure.
                    _logger?.LogDebug(ex, "No replaced files kept on {Remote}", remote);
                    IsEmpty = true;
                }
                else
                {
                    _logger?.LogWarning(ex, "Could not list the kept files on {Remote}", remote);
                    ListError = string.Format(
                        LocalizationManager.Instance["RestoreCouldNotList"], FirstLine(ex));
                }
            }
            finally
            {
                if (round == _listRound)
                {
                    IsListing = false;
                }
            }
        }

        /// <summary>
        /// rclone's own words for a folder that does not exist, as against one it could not
        /// reach. Only the first means there is nothing to show.
        /// </summary>
        private static bool IsNothingKept(Exception ex) =>
            ex.Message.IndexOf("directory not found", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Counts what each folder holds, in the background so the list appears at once.</summary>
        private async Task DescribeDaysAsync(List<RestoreDay> days, string remote, int round)
        {
            foreach (var day in days)
            {
                if (round != _listRound || _closed)
                {
                    // The list has moved on; there is no point asking about folders that are
                    // no longer on screen.
                    return;
                }

                try
                {
                    day.Record = await _rcloneService.ReadKeptRecord(remote, day.Name, CancellationToken.None);
                }
                finally
                {
                    day.RecordLooked = true;
                }

                if (round != _listRound || _closed)
                {
                    return;
                }

                try
                {
                    var usage = await _rcloneService.GetFolderUsage(remote, day.Path, CancellationToken.None);

                    day.Summary = string.Format(
                        LocalizationManager.Instance["RestoreDaySummary"],
                        usage.Sum(u => u.Files),
                        ByteSize.Format(usage.Sum(u => u.Bytes)));
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "Could not measure {Path}", day.Path);
                }
            }
        }

        /// <summary>
        /// Puts a folder of kept files back where the user says they came from. Where that
        /// was is not recorded, so the user chooses; anything already there with the same
        /// name is moved aside first, which is what lets a restore to the wrong place, or of
        /// the wrong version, be undone from this same window.
        /// </summary>
        private async void RestoreButton_Click(object sender, RoutedEventArgs e)
        {
            var day = SelectedDay;
            var remote = SelectedRemote;

            if (IsRestoring || day == null || string.IsNullOrWhiteSpace(remote))
            {
                return;
            }

            // Everything below is guarded: a handler declared like this has no caller to
            // catch what it throws, and opening the folder browser is more than it looks.
            try
            {
                var destination = await ChooseRecordedOrOtherDestination(day, remote);
                if (destination == null)
                {
                    return;
                }

                IsRestoring = true;
                StatusMessage = LocalizationManager.Instance["RestoreRunning"];
                _restoreCancellation = new CancellationTokenSource();

                var outcome = await _rcloneService.RestoreKeptFiles(
                    remote, day.Path, destination, _restoreCancellation.Token);

                var done = outcome.SetAsideFiles > 0
                    ? string.Format(
                        LocalizationManager.Instance["RestoreDoneSetAside"],
                        day.Label,
                        outcome.SetAsideFiles,
                        new RestoreDay(outcome.SetAsideFolder, string.Empty).Label)
                    : string.Format(LocalizationManager.Instance["RestoreDone"], day.Label);

                StatusMessage = done;

                if (_closed)
                {
                    return;
                }

                await ThemedMessageBox.ShowAsync(
                    done,
                    LocalizationManager.Instance["RestoreTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                // The versions just moved aside are a restore point of their own now, and the
                // list should show it.
                if (outcome.SetAsideFiles > 0 && string.Equals(SelectedRemote, remote, StringComparison.Ordinal))
                {
                    IsRestoring = false;
                    await LoadDaysAsync();
                }
            }
            catch (OperationCanceledException)
            {
                _logger?.LogInformation("Restore of {Path} stopped when the window closed", day.Path);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not restore {Path}", day.Path);
                StatusMessage = string.Format(LocalizationManager.Instance["RestoreFailed"], FirstLine(ex));
            }
            finally
            {
                IsRestoring = false;
                _restoreCancellation?.Dispose();
                _restoreCancellation = null;
            }
        }

        /// <summary>Removes the highlighted restore point, after asking.</summary>
        private async void DeletePointButton_Click(object sender, RoutedEventArgs e)
        {
            var day = SelectedDay;
            var remote = SelectedRemote;

            if (IsRestoring || day == null || string.IsNullOrWhiteSpace(remote))
            {
                return;
            }

            try
            {
                if (await ThemedMessageBox.ShowAsync(
                        string.Format(LocalizationManager.Instance["RestoreDeletePointQuestion"], day.Label),
                        LocalizationManager.Instance["RestoreTitle"],
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    return;
                }

                IsRestoring = true;
                StatusMessage = LocalizationManager.Instance["RestoreDeleting"];

                await _rcloneService.DeleteKeptFolder(remote, day.Name, CancellationToken.None);

                IsRestoring = false;
                await LoadDaysAsync();
                StatusMessage = string.Format(LocalizationManager.Instance["RestorePointDeleted"], day.Label);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not remove the restore point {Folder}", day.Name);
                StatusMessage = string.Format(LocalizationManager.Instance["RestoreFailed"], FirstLine(ex));
            }
            finally
            {
                IsRestoring = false;
            }
        }

        /// <summary>
        /// Removes every restore point older than the retention setting, or older than a
        /// month when the setting keeps them for ever, after saying how many that is.
        /// </summary>
        private async void PruneButton_Click(object sender, RoutedEventArgs e)
        {
            var remote = SelectedRemote;

            if (IsRestoring || string.IsNullOrWhiteSpace(remote))
            {
                return;
            }

            try
            {
                var days = 30;
                try
                {
                    var configured = AppSettings.Load().KeepReplacedDays;
                    days = configured > 0 ? configured : 30;
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "Could not read the retention setting");
                }

                IsRestoring = true;
                StatusMessage = LocalizationManager.Instance["RestoreLooking"];

                var old = await _rcloneService.FindKeptFoldersOlderThan(remote, days, CancellationToken.None);

                IsRestoring = false;
                StatusMessage = string.Empty;

                if (old.Count == 0)
                {
                    await ThemedMessageBox.ShowAsync(
                        string.Format(LocalizationManager.Instance["RestorePruneNothing"], days),
                        LocalizationManager.Instance["RestoreTitle"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                if (await ThemedMessageBox.ShowAsync(
                        string.Format(LocalizationManager.Instance["RestorePruneQuestion"], old.Count, days),
                        LocalizationManager.Instance["RestoreTitle"],
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    return;
                }

                IsRestoring = true;
                StatusMessage = LocalizationManager.Instance["RestoreDeleting"];

                var removed = 0;
                foreach (var folder in old)
                {
                    try
                    {
                        await _rcloneService.DeleteKeptFolder(remote, folder, CancellationToken.None);
                        removed++;
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Could not remove {Folder}", folder);
                    }
                }

                IsRestoring = false;
                await LoadDaysAsync();
                StatusMessage = string.Format(LocalizationManager.Instance["RestorePruned"], removed);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not tidy the restore points on {Remote}", remote);
                StatusMessage = string.Format(LocalizationManager.Instance["RestoreFailed"], FirstLine(ex));
            }
            finally
            {
                IsRestoring = false;
            }
        }

        /// <summary>
        /// Where to put the files back, with the question that goes with it already asked.
        ///
        /// When the folder says where its files came from, that place is offered outright,
        /// with the option of choosing another. Otherwise the user picks a folder, which is all
        /// that was possible before each sync recorded where it was writing. Null means the
        /// user stopped.
        /// </summary>
        private async Task<string?> ChooseRecordedOrOtherDestination(RestoreDay day, string remote)
        {
            var record = day.Record;

            if (record == null && !day.RecordLooked)
            {
                // Pressed before the list finished reading the records; read this one now
                // rather than ask the user something the application could have known.
                record = await _rcloneService.ReadKeptRecord(remote, day.Name, CancellationToken.None);
            }

            if (record != null &&
                !string.IsNullOrEmpty(record.DestinationPath) &&
                string.Equals(record.DestinationRemote, remote, StringComparison.Ordinal) &&
                !IsInsideKeptFiles(record.DestinationPath))
            {
                var known = await ThemedMessageBox.ShowAsync(
                    string.Format(
                        LocalizationManager.Instance["RestoreConfirmKnown"],
                        day.Label, remote, record.DestinationPath),
                    LocalizationManager.Instance["RestoreTitle"],
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (known == MessageBoxResult.Yes)
                {
                    return record.DestinationPath;
                }

                if (known != MessageBoxResult.No)
                {
                    return null;
                }
            }

            var chosen = await ChooseDestination(remote);
            if (chosen == null)
            {
                return null;
            }

            if (IsInsideKeptFiles(chosen))
            {
                await ThemedMessageBox.ShowAsync(
                    LocalizationManager.Instance["RestoreIntoKeptFolder"],
                    LocalizationManager.Instance["RestoreTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return null;
            }

            return await ThemedMessageBox.ShowAsync(
                       string.Format(
                           LocalizationManager.Instance["RestoreConfirm"],
                           day.Label, remote, chosen),
                       LocalizationManager.Instance["RestoreTitle"],
                       MessageBoxButton.YesNo,
                       MessageBoxImage.Question) == MessageBoxResult.Yes
                ? chosen
                : null;
        }

        /// <summary>
        /// Whether a chosen destination is the kept files' own folder or somewhere inside it.
        /// Restoring there would copy kept files over other kept files, or onto themselves.
        /// </summary>
        private static bool IsInsideKeptFiles(string path)
        {
            var trimmed = (path ?? string.Empty).Trim().Trim('/');

            return string.Equals(trimmed, RcloneService.ReplacedFolderName, StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith(RcloneService.ReplacedFolderName + "/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Asks where the files should go, using the folder browser already in the app. Only
        /// folders on the same location are offered: that is where the sync was writing, and
        /// the versions moved aside have to be on the same location as the folder they came from.
        /// </summary>
        private async Task<string?> ChooseDestination(string remote)
        {
            if (_loggerFactory == null || _previewCache == null)
            {
                _logger?.LogWarning("The folder browser is not available to the restore window");
                return null;
            }

            var viewModel = new DirectoryBrowserViewModel(
                _rcloneService,
                _previewCache,
                _loggerFactory.CreateLogger<DirectoryBrowserViewModel>(),
                remote,
                false);

            var dialog = new DirectoryBrowserDialog(viewModel);

            return await dialog.ShowDialogAsync() == true ? dialog.SelectedPath : null;
        }

        private static string FirstLine(Exception ex) =>
            (ex.Message ?? string.Empty).Split('\n')[0].Trim();

        private void DayList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ReferenceEquals(SelectedDay, DayList.SelectedItem))
            {
                SelectedDay = DayList.SelectedItem as RestoreDay;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
