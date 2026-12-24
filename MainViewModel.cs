using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using DriveSync.WPF.Views;
using TaskSched = Microsoft.Win32.TaskScheduler;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.ViewModels
{
    public class SyncTypeOption : INotifyPropertyChanged
    {
        private string displayName;
        public string DisplayName
        {
            get => displayName;
            set
            {
                if (displayName != value)
                {
                    displayName = value;
                    OnPropertyChanged(nameof(DisplayName));
                }
            }
        }
        public SyncType Value { get; set; }

        private string description;

        /// <summary>
        /// What this mode does to the files already at the destination, in one sentence.
        /// Shown on the card itself: the mode that deletes files was previously just a line
        /// in a dropdown that never said so.
        /// </summary>
        public string Description
        {
            get => description;
            set
            {
                if (description != value)
                {
                    description = value;
                    OnPropertyChanged(nameof(Description));
                }
            }
        }

        private string warning;

        /// <summary>Set only on the modes that can remove files. Empty otherwise.</summary>
        public string Warning
        {
            get => warning;
            set
            {
                if (warning != value)
                {
                    warning = value;
                    OnPropertyChanged(nameof(Warning));
                    OnPropertyChanged(nameof(HasWarning));
                }
            }
        }

        public bool HasWarning => !string.IsNullOrEmpty(Warning);

        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public void UpdateLocalization()
        {
            DisplayName = Value switch
            {
                SyncType.Mirror => LocalizationManager.Instance["SyncModeOption1"],
                SyncType.Backup => LocalizationManager.Instance["SyncModeOption2"],
                SyncType.Move => LocalizationManager.Instance["SyncModeOption3"],
                SyncType.TwoWay => LocalizationManager.Instance["SyncModeOption4"],
                _ => DisplayName
            };

            Description = Value switch
            {
                SyncType.Mirror => LocalizationManager.Instance["SyncModeOption1Detail"],
                SyncType.Backup => LocalizationManager.Instance["SyncModeOption2Detail"],
                SyncType.Move => LocalizationManager.Instance["SyncModeOption3Detail"],
                SyncType.TwoWay => LocalizationManager.Instance["SyncModeOption4Detail"],
                _ => Description
            };

            Warning = Value switch
            {
                SyncType.Mirror => LocalizationManager.Instance["SyncModeWarningDeletes"],
                SyncType.Move => LocalizationManager.Instance["SyncModeWarningEmptiesSource"],
                SyncType.TwoWay => LocalizationManager.Instance["SyncModeWarningTwoWay"],
                _ => string.Empty
            };
        }
    }

    [ObservableObject]
    public partial class MainViewModel
    {
        // Dependency and core service fields
        private readonly IRcloneService _rcloneService;
        private readonly ILogger<MainViewModel> _logger;
        private readonly ILoggerFactory _loggerFactory;
        private readonly RcloneManager _rcloneManager;
        private readonly IRcloneVersionService _rcloneVersionService;
        private readonly RemotePreviewCache _previewCache;
        private readonly NotificationService _notificationService;
        private CancellationTokenSource _syncCancellationTokenSource;

        // Progress tracking constants
        private double _lastReportedProgress;
        private DateTime _lastProgressUpdateTime;
        private const double MINIMUM_PROGRESS_STEP = 0.1;
        private const int MINIMUM_UPDATE_INTERVAL_MS = 100;

        // Status indicator color constants
        private static readonly SolidColorBrush ColorCheck = new(Colors.Blue);
        private static readonly SolidColorBrush ColorCopy = new(Colors.Green);
        private static readonly SolidColorBrush ColorDelete = new(Colors.Red);
        private static readonly SolidColorBrush ColorSkip = new(Colors.Orange);
        private static readonly SolidColorBrush ColorScanning = new(Colors.Purple);
        private static readonly SolidColorBrush ColorUpdate = new(Colors.Teal);

        // History file configuration
        private const string HistoryFileName = "syncHistory.json";

        // Observable properties
        [ObservableProperty]
        private string _rcloneVersion = "Unknown";

        [ObservableProperty]
        private ObservableCollection<string> _availableRemotes = new();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsValid))]
        [NotifyPropertyChangedFor(nameof(HasSource))]
        [NotifyPropertyChangedFor(nameof(SourceTitle))]
        [NotifyPropertyChangedFor(nameof(SourceSubtitle))]
        [NotifyPropertyChangedFor(nameof(SourceLook))]
        [NotifyPropertyChangedFor(nameof(IsSourceLocal))]
        [NotifyPropertyChangedFor(nameof(SyncSummary))]
        [NotifyPropertyChangedFor(nameof(SyncConsequence))]
        [NotifyPropertyChangedFor(nameof(IsSamePlace))]
        [NotifyPropertyChangedFor(nameof(CanStartRun))]
        [NotifyPropertyChangedFor(nameof(CanUseSyncButton))]
        [NotifyPropertyChangedFor(nameof(CanUseRsync))]
        [NotifyPropertyChangedFor(nameof(RsyncRequired))]
        [NotifyPropertyChangedFor(nameof(UsesRsync))]
        [NotifyPropertyChangedFor(nameof(ShowEngineChoice))]
        [NotifyPropertyChangedFor(nameof(ShowSnapshotChoice))]
        private string _selectedSourceRemote;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsValid))]
        [NotifyPropertyChangedFor(nameof(HasTarget))]
        [NotifyPropertyChangedFor(nameof(TargetTitle))]
        [NotifyPropertyChangedFor(nameof(TargetSubtitle))]
        [NotifyPropertyChangedFor(nameof(TargetLook))]
        [NotifyPropertyChangedFor(nameof(IsTargetLocal))]
        [NotifyPropertyChangedFor(nameof(SyncSummary))]
        [NotifyPropertyChangedFor(nameof(SyncConsequence))]
        [NotifyPropertyChangedFor(nameof(IsSamePlace))]
        [NotifyPropertyChangedFor(nameof(CanStartRun))]
        [NotifyPropertyChangedFor(nameof(CanUseSyncButton))]
        [NotifyPropertyChangedFor(nameof(CanUseRsync))]
        [NotifyPropertyChangedFor(nameof(RsyncRequired))]
        [NotifyPropertyChangedFor(nameof(UsesRsync))]
        [NotifyPropertyChangedFor(nameof(ShowEngineChoice))]
        [NotifyPropertyChangedFor(nameof(ShowSnapshotChoice))]
        private string _selectedTargetRemote;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsValid))]
        [NotifyPropertyChangedFor(nameof(SourceSubtitle))]
        [NotifyPropertyChangedFor(nameof(SyncSummary))]
        [NotifyPropertyChangedFor(nameof(SyncConsequence))]
        [NotifyPropertyChangedFor(nameof(IsSamePlace))]
        [NotifyPropertyChangedFor(nameof(CanStartRun))]
        [NotifyPropertyChangedFor(nameof(CanUseSyncButton))]
        private string _sourcePath;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsValid))]
        [NotifyPropertyChangedFor(nameof(TargetSubtitle))]
        [NotifyPropertyChangedFor(nameof(SyncSummary))]
        [NotifyPropertyChangedFor(nameof(SyncConsequence))]
        [NotifyPropertyChangedFor(nameof(IsSamePlace))]
        [NotifyPropertyChangedFor(nameof(CanStartRun))]
        [NotifyPropertyChangedFor(nameof(CanUseSyncButton))]
        private string _targetPath;

        [ObservableProperty]
        private string _statusMessage = "Loading remotes...";

        [ObservableProperty]
        private string _updateMessage = "";

        [ObservableProperty]
        private string _currentSyncOperation;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowsProgress))]
        [NotifyPropertyChangedFor(nameof(CanPause))]
        [NotifyPropertyChangedFor(nameof(IsIdle))]
        [NotifyPropertyChangedFor(nameof(CanStartRun))]
        [NotifyPropertyChangedFor(nameof(CanUseSyncButton))]
        [NotifyPropertyChangedFor(nameof(TaskbarState))]
        [NotifyPropertyChangedFor(nameof(TaskbarProgress))]
        private bool _isSyncing;

        /// <summary>
        /// True only while a sync is actually moving files, the one kind of run that stopping and
        /// starting again can carry on from. The check a mirror makes before it starts, a trial
        /// run and a verification are runs too, but pausing one of those has nothing to resume.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanPause))]
        [NotifyPropertyChangedFor(nameof(TaskbarState))]
        private bool _isTransferring;

        /// <summary>
        /// True while a sync has been stopped part way and can be picked up again.
        ///
        /// rclone is not held in place: it is stopped, and starting again skips whatever already
        /// arrived, which is how a sync over a slow connection is meant to be interrupted. Held
        /// open connections to a provider time out anyway, so a true pause would only look like
        /// one for a minute or two and then fail.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowsProgress))]
        [NotifyPropertyChangedFor(nameof(TaskbarState))]
        [NotifyPropertyChangedFor(nameof(TaskbarProgress))]
        private bool _isPaused;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(TaskbarState))]
        [NotifyPropertyChangedFor(nameof(TaskbarProgress))]
        private double _progressValue;

        [ObservableProperty]
        private string _currentFile = "";

        [ObservableProperty]
        private string _currentSpeed = "";

        [ObservableProperty]
        private string _remainingTime = "";

        [ObservableProperty]
        private string _progressPercentage = "";

        [ObservableProperty]
        private ObservableCollection<SyncHistoryItem> _syncHistory = new();

        [ObservableProperty]
        private Brush _statusIndicatorBrush = new SolidColorBrush(Colors.Blue);

        [ObservableProperty]
        private ObservableCollection<SyncTypeOption> _availableSyncModes = new();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SyncSummary))]
        [NotifyPropertyChangedFor(nameof(SyncConsequence))]
        [NotifyPropertyChangedFor(nameof(SyncConsequenceIsWarning))]
        [NotifyPropertyChangedFor(nameof(CanPause))]
        [NotifyPropertyChangedFor(nameof(ShowSnapshotChoice))]
        private SyncTypeOption _selectedSyncMode;

        /// <summary>rsync chosen for this sync instead of rclone, where it can do it.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(UsesRsync))]
        [NotifyPropertyChangedFor(nameof(ShowSnapshotChoice))]
        private bool _useRsync;

        /// <summary>With rsync, each run into a new dated folder, unchanged files as hard links to the last.</summary>
        [ObservableProperty]
        private bool _makeSnapshots;

        /// <summary>Whether rsync can do this sync: both places within its reach, one of them on this computer.</summary>
        public bool CanUseRsync =>
            HasSource && HasTarget && RsyncCommands.CanRun(SelectedSourceRemote, SelectedTargetRemote, out _);

        /// <summary>An rsync server is one of the places, which only rsync can reach.</summary>
        public bool RsyncRequired =>
            RsyncServers.IsServerName(SelectedSourceRemote) || RsyncServers.IsServerName(SelectedTargetRemote);

        /// <summary>This sync will run with rsync.</summary>
        public bool UsesRsync => RsyncRequired || (UseRsync && CanUseRsync);

        /// <summary>The choice between rclone and rsync is offered: rsync could do it, and rclone could too.</summary>
        public bool ShowEngineChoice => CanUseRsync && !RsyncRequired;

        /// <summary>
        /// Dated folders are offered for a copy or a mirror run with rsync, each a whole snapshot,
        /// and for a copy run with rclone, a full copy now and then with the changes in between.
        /// </summary>
        public bool ShowSnapshotChoice =>
            UsesRsync
                ? SelectedSyncMode?.Value is SyncType.Backup or SyncType.Mirror
                : SelectedSyncMode?.Value == SyncType.Backup;

        /// <summary>What the dated folder choice is called, for the program that will run it.</summary>
        public string SnapshotChoiceText => LocalizationManager.Instance[UsesRsync ? "RsyncSnapshots" : "DatedFoldersChoice"];

        public string SnapshotChoiceHint => UsesRsync
            ? LocalizationManager.Instance["RsyncSnapshotsHint"]
            : string.Format(LocalizationManager.Instance["DatedFoldersRcloneHint"], AppSettings.Load().IncrementalFullEveryDays);

        /// <summary>The dated folder a paused run was writing into, to carry on there.</summary>
        private RcloneIncremental.Plan? _datedPlanInProgress;

        /// <summary>This run is a copy with rclone into a new dated folder.</summary>
        private bool UsesRcloneDatedFolders =>
            !UsesRsync && ShowSnapshotChoice && MakeSnapshots && SelectedSyncMode?.Value == SyncType.Backup;

        /// <summary>A run's mode as the history names it, saying when it ran with rsync or made a snapshot.</summary>
        private static string RunName(string mode, bool viaRsync, bool snapshot) =>
            !viaRsync ? mode
            : snapshot ? string.Format(LocalizationManager.Instance["HistoryRsyncSnapshot"], mode)
            : string.Format(LocalizationManager.Instance["HistoryRsync"], mode);

        /// <summary>
        /// Whether what a mirror deletes at the destination on screen is kept aside: as rclone keeps
        /// it, except that nothing is kept on an rsync server.
        /// </summary>
        private bool KeepsReplacedHere(AppSettings settings) =>
            RcloneService.KeepsReplaced(settings, SelectedTargetRemote, TargetPath) &&
            !(UsesRsync && RsyncServers.IsServerName(SelectedTargetRemote));

        /// <summary>What an rsync run of what is on screen is to do.</summary>
        private RsyncJob RsyncJobFor(
            string sourceRemote, string sourcePath, string targetRemote, string targetPath, SyncType syncType, bool dryRun = false) =>
            new RsyncJob
            {
                SourceRemote = sourceRemote,
                SourcePath = sourcePath ?? string.Empty,
                TargetRemote = targetRemote,
                TargetPath = targetPath ?? string.Empty,
                Mode = syncType,
                Snapshots = ShowSnapshotChoice && MakeSnapshots,
                Settings = AppSettings.Load(),
                DryRun = dryRun
            };

        /// <summary>
        /// Whether rsync is there to run, offering to download it first when DriveSync has none yet.
        /// When it is not, the status line says why.
        /// </summary>
        private async Task<bool> EnsureRsyncReadyAsync()
        {
            string? said = null;
            var rsync = await RsyncServersWindow.EnsureRsyncAsync(
                Application.Current?.MainWindow,
                text =>
                {
                    said = text;
                    StatusMessage = text;
                });

            if (rsync != null)
            {
                return true;
            }

            StatusMessage = said ?? LocalizationManager.Instance["RsyncNotInstalled"];
            StatusIndicatorBrush = ColorSkip;
            return false;
        }

        /// <summary>The storage locations offered when the user opens a chooser.</summary>
        [ObservableProperty]
        private ObservableCollection<RemotePresentation> _remoteChoices = new();

        [ObservableProperty]
        private bool _isSourcePickerOpen;

        [ObservableProperty]
        private bool _isTargetPickerOpen;

        [ObservableProperty]
        private string _lastSyncSummary = string.Empty;

        /// <summary>How much room the destination has, once the provider has been asked.</summary>
        [ObservableProperty]
        private string _targetSpaceText = string.Empty;

        // The same figures the storage list shows, on the tiles where the choice is made.
        [ObservableProperty]
        private string _sourceSpaceSummary = string.Empty;

        [ObservableProperty]
        private string _targetSpaceSummary = string.Empty;

        [ObservableProperty]
        private bool _isSourceSpaceLoading;

        [ObservableProperty]
        private bool _isTargetSpaceLoading;

        // Backend type per remote name, so a location can be shown with the right mark and
        // a description the user recognises instead of rclone's identifier for it.
        // Which round of asking is the current one. Opening and closing the storage window
        // starts another round while the one before it may still be waiting on a provider,
        // and without this the slower, older answer would land last and win.
        private int _spaceRound;

        // What each location last answered when asked how much room it has. Both choosers,
        // both tiles and the destination line show the same figure, and remembering it means
        // picking a location shows its size at once instead of waiting for the provider again.
        private readonly Dictionary<string, string> _spaceSummaries =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Which locations are folders on this computer. Stored as aliases like any other
        // shortcut, so the config has to be read to tell them apart, and the chooser would
        // otherwise describe someone's Documents folder as a shortcut.
        private readonly HashSet<string> _localFolders =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Where each of those folders actually is, so it can be opened in Explorer without
        // reading the config again every time.
        private readonly Dictionary<string, string> _localRoots =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, string> _remoteTypes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        [ObservableProperty]
        private string _buttonText;

        [ObservableProperty]
        private bool _isUpdateAvailable;

        [ObservableProperty]
        private bool _isCheckingForUpdates;

        [ObservableProperty]
        private string _currentSpeedColor;

        [ObservableProperty]
        private string _currentETAColor;

        [ObservableProperty]
        private string _currentFileColor;

        [ObservableProperty]
        private string _currentDateColor;

        // Property changed handlers
        partial void OnIsSyncingChanged(bool value)
        {
            if (value)
            {
                _runStartedUtc = DateTime.UtcNow;

                // Its progress and its Cancel are on the sync screen, wherever it was started from.
                CurrentPage = PageSync;

                // A new run is not covered by an earlier agreement to stop for closing, such as
                // one given as Windows began a sign out that was then called off.
                _stoppingForExit = false;
            }

            ButtonText = value ?
                LocalizationManager.Instance["Cancel"] :
                LocalizationManager.Instance["SyncNow"];

            // Folders followed for changes wait while the window runs anything, so two rclones
            // never write to the same place at once.
            _jobWatcher?.HoldForWindow(value);
        }

        // A paused run can only be carried on with the same places and mode. Once any of them
        // changes, "Resume" would start a different job under that name, so the paused run is
        // let go and the panel offering it closes.
        partial void OnSelectedSourceRemoteChanged(string value) => ForgetPausedRunIfChanged();
        partial void OnSelectedTargetRemoteChanged(string value) => ForgetPausedRunIfChanged();
        partial void OnSourcePathChanged(string value) => ForgetPausedRunIfChanged();
        partial void OnTargetPathChanged(string value) => ForgetPausedRunIfChanged();
        partial void OnSelectedSyncModeChanged(SyncTypeOption value) => ForgetPausedRunIfChanged();

        private void ForgetPausedRunIfChanged()
        {
            if (IsPaused && !string.Equals(_pausedRun, RunSignature(), StringComparison.Ordinal))
            {
                IsPaused = false;
                _pausedRun = null;
                CurrentFile = string.Empty;
            }
        }

        // When the current run started, so the second click of a double click on "Sync now",
        // which lands on the same button a moment later now saying "Cancel", is not taken as a
        // request to stop the run the first click started.
        private DateTime _runStartedUtc = DateTime.MinValue;
        private static readonly TimeSpan CancelGrace = TimeSpan.FromMilliseconds(600);

        /// <summary>
        /// Nothing is running, so the source, the destination and the mode may be changed. While
        /// something runs they are held as they are: the screen goes on saying what is being
        /// done, and what follows a run, its history entry, tidying its kept files and noting a
        /// two way pair, is about the places it ran on rather than whatever was picked since.
        /// </summary>
        public bool IsIdle => !IsSyncing;

        /// <summary>A trial run, a verification or a schedule can be started.</summary>
        public bool CanStartRun => IsValid && !IsSyncing;

        /// <summary>
        /// The main button is "Sync now" when idle and "Cancel" while running, so it is usable
        /// whenever either applies. Cancelling must never depend on the choices being valid.
        /// </summary>
        public bool CanUseSyncButton => IsSyncing || IsValid;

        /// <summary>
        /// Whether the panel that reports on a run is on screen. It stays up while a run is
        /// paused, because that is where the button to carry on with it lives.
        /// </summary>
        public bool ShowsProgress => IsSyncing || IsPaused;

        /// <summary>
        /// Which runs can be stopped and picked up again. A two way sync cannot: rclone keeps a
        /// record of both sides between runs, and one stopped half way through leaves that record
        /// disagreeing with the files, which it will only recover from by comparing everything
        /// again. Such a run can still be cancelled, which is the honest thing to offer.
        /// </summary>
        public bool CanPause => IsSyncing && IsTransferring && SelectedSyncMode?.Value != SyncType.TwoWay;

        /// <summary>
        /// True while no storage is configured at all. Someone opening the application for
        /// the first time was told so in the status line at the bottom of the window, which
        /// is the last place a new user looks.
        /// </summary>
        public bool HasNoStorage => RemoteChoices.Count == 0;

        public bool HasSource => !string.IsNullOrWhiteSpace(SelectedSourceRemote);
        public bool HasTarget => !string.IsNullOrWhiteSpace(SelectedTargetRemote);

        public RemotePresentation SourceLook => RemotePresentations.For(
            SelectedSourceRemote,
            TypeOf(SelectedSourceRemote),
            _localFolders.Contains(SelectedSourceRemote ?? string.Empty));

        public RemotePresentation TargetLook => RemotePresentations.For(
            SelectedTargetRemote,
            TypeOf(SelectedTargetRemote),
            _localFolders.Contains(SelectedTargetRemote ?? string.Empty));

        /// <summary>
        /// Whether either side is a folder on this computer, and so has somewhere Windows
        /// Explorer could open. Drives the extra entry on the tile's right click menu.
        /// </summary>
        public bool IsSourceLocal => _localFolders.Contains(SelectedSourceRemote ?? string.Empty);

        public bool IsTargetLocal => _localFolders.Contains(SelectedTargetRemote ?? string.Empty);

        public string SourceTitle => HasSource
            ? SelectedSourceRemote
            : LocalizationManager.Instance["ChooseSource"];

        public string TargetTitle => HasTarget
            ? SelectedTargetRemote
            : LocalizationManager.Instance["ChooseTarget"];

        public string SourceSubtitle => Subtitle(HasSource, SourcePath);
        public string TargetSubtitle => Subtitle(HasTarget, TargetPath);

        private static string Subtitle(bool chosen, string path)
        {
            if (!chosen)
            {
                return LocalizationManager.Instance["ChooseStorageHint"];
            }

            return string.IsNullOrWhiteSpace(path)
                ? LocalizationManager.Instance["NoFolderChosen"]
                : path;
        }

        private string TypeOf(string remote)
        {
            if (RsyncServers.IsServerName(remote))
            {
                return "rsyncd";
            }

            if (!string.IsNullOrWhiteSpace(remote) && _remoteTypes.TryGetValue(remote, out var type))
            {
                return type;
            }

            return string.Empty;
        }

        /// <summary>
        /// The whole operation restated as one sentence, so that someone who does not know
        /// what "mirror" means can still tell whether this is what they meant to set up.
        /// </summary>
        public string SyncSummary
        {
            get
            {
                if (IsSamePlace)
                {
                    return LocalizationManager.Instance["SummarySamePlace"];
                }

                if (!IsValid || SelectedSyncMode == null)
                {
                    return LocalizationManager.Instance["SummaryIncomplete"];
                }

                var key = SelectedSyncMode.Value switch
                {
                    SyncType.Mirror => "SummaryMirror",
                    SyncType.Move => "SummaryMove",
                    SyncType.TwoWay => "SummaryTwoWay",
                    _ => "SummaryCopy"
                };

                return string.Format(
                    LocalizationManager.Instance[key],
                    SelectedSourceRemote, SourcePath, SelectedTargetRemote, TargetPath);
            }
        }

        /// <summary>What this will do to files that are already there.</summary>
        public string SyncConsequence
        {
            get
            {
                if (!IsValid || SelectedSyncMode == null)
                {
                    return string.Empty;
                }

                return SelectedSyncMode.Value switch
                {
                    SyncType.Mirror => LocalizationManager.Instance["ConsequenceMirror"],
                    SyncType.Move => LocalizationManager.Instance["ConsequenceMove"],
                    SyncType.TwoWay => LocalizationManager.Instance["ConsequenceTwoWay"],
                    _ => LocalizationManager.Instance["ConsequenceCopy"]
                };
            }
        }

        public bool SyncConsequenceIsWarning =>
            SelectedSyncMode != null &&
            (SelectedSyncMode.Value == SyncType.Mirror || SelectedSyncMode.Value == SyncType.Move);

        /// <summary>
        /// Whether there is a sensible operation to run. Both ends have to be chosen, and
        /// they have to be different places: syncing a folder onto itself does nothing in
        /// the best case, and with Move it would carry files out of a folder and back into
        /// the same one.
        /// </summary>
        public bool IsValid =>
            !string.IsNullOrWhiteSpace(SelectedSourceRemote) &&
            !string.IsNullOrWhiteSpace(SelectedTargetRemote) &&
            !string.IsNullOrWhiteSpace(SourcePath) &&
            !string.IsNullOrWhiteSpace(TargetPath) &&
            !IsSamePlace;

        /// <summary>
        /// True when the source and the destination are the same folder, or one lies inside the
        /// other: on the same location, or on two locations of this computer that reach the same
        /// folders. Only the very same folder used to count, and a mirror of a folder into a folder
        /// of its own, or out of one, ran over its own files.
        /// </summary>
        public bool IsSamePlace =>
            !string.IsNullOrWhiteSpace(SelectedSourceRemote) &&
            !string.IsNullOrWhiteSpace(SelectedTargetRemote) &&
            PlacesOverlap(SelectedSourceRemote, SourcePath, SelectedTargetRemote, TargetPath, _localRoots);

        /// <summary>Whether two places are the same folder or one holds the other.</summary>
        internal static bool PlacesOverlap(
            string sourceRemote, string? sourcePath, string targetRemote, string? targetPath,
            IReadOnlyDictionary<string, string>? localRoots)
        {
            static bool Nested(string a, string b, char separator, StringComparison comparison) =>
                string.Equals(a, b, comparison) ||
                (a.Length == 0 || b.Length == 0) ||
                a.StartsWith(b + separator, comparison) ||
                b.StartsWith(a + separator, comparison);

            var source = (sourcePath ?? string.Empty).Trim().Trim('/');
            var target = (targetPath ?? string.Empty).Trim().Trim('/');

            if (string.Equals(sourceRemote, targetRemote, StringComparison.OrdinalIgnoreCase))
            {
                return Nested(source, target, '/', StringComparison.OrdinalIgnoreCase);
            }

            // Two locations of this computer, compared by where their folders really are: from the
            // list the window keeps, or else from rclone's settings, which also follow a location
            // that points at another.
            string? Folder(string remote, string path) =>
                localRoots != null && localRoots.TryGetValue(remote, out var root)
                    ? LocalSnapshot.LocalPathOf(root, path)
                    : RemoteKinds.WindowsPathOf(remote, path);

            var sourceFolder = Folder(sourceRemote, source);
            var targetFolder = Folder(targetRemote, target);
            if (sourceFolder != null && targetFolder != null)
            {
                return Nested(
                    sourceFolder.Replace('/', '\\').TrimEnd('\\'), targetFolder.Replace('/', '\\').TrimEnd('\\'), '\\', StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        /// <summary>
        /// Opens the list of storage locations for the source. Picking one leads straight
        /// into the folder browser, so choosing a place and a folder is one movement rather
        /// than a dropdown, a button and a text field the user has to visit in order.
        /// </summary>
        [RelayCommand]
        private void OpenSourcePicker()
        {
            if (IsSyncing)
            {
                return;
            }

            IsTargetPickerOpen = false;
            IsSourcePickerOpen = !IsSourcePickerOpen;
        }

        [RelayCommand]
        private void OpenTargetPicker()
        {
            if (IsSyncing)
            {
                return;
            }

            IsSourcePickerOpen = false;
            IsTargetPickerOpen = !IsTargetPickerOpen;
        }

        [RelayCommand]
        private async Task PickSource(RemotePresentation choice)
        {
            if (choice == null || IsSyncing)
            {
                IsSourcePickerOpen = false;
                return;
            }

            IsSourcePickerOpen = false;

            if (!string.Equals(SelectedSourceRemote, choice.Name, StringComparison.Ordinal))
            {
                SelectedSourceRemote = choice.Name;
                SourcePath = string.Empty;
            }

            _ = RefreshSpaceAsync(choice.Name, forSource: true);
            await BrowseSource();
            RememberJob();
        }

        [RelayCommand]
        private async Task PickTarget(RemotePresentation choice)
        {
            if (choice == null || IsSyncing)
            {
                IsTargetPickerOpen = false;
                return;
            }

            IsTargetPickerOpen = false;

            if (!string.Equals(SelectedTargetRemote, choice.Name, StringComparison.Ordinal))
            {
                SelectedTargetRemote = choice.Name;
                TargetPath = string.Empty;
            }

            _ = RefreshSpaceAsync(choice.Name, forSource: false);
            await BrowseTarget();
            RememberJob();
        }

        /// <summary>
        /// Asks a location how much room it has, so the figures are on screen while the
        /// choice is being made rather than discovered when a sync runs out of space.
        ///
        /// Both sides use this. The destination additionally gets the free figure spelled
        /// out beneath the summary, because that is the one that decides whether the sync
        /// about to be started can finish at all.
        /// </summary>
        private async Task RefreshSpaceAsync(string remote, bool forSource)
        {
            // A location that answered when the list was built already has a figure. Showing
            // it straight away keeps the tile from going blank for the second or two that the
            // provider takes to answer again.
            var known = !string.IsNullOrWhiteSpace(remote)
                        && _spaceSummaries.TryGetValue(remote, out var remembered)
                ? remembered
                : string.Empty;

            if (forSource)
            {
                SourceSpaceSummary = known;
                IsSourceSpaceLoading = !string.IsNullOrWhiteSpace(remote);
            }
            else
            {
                TargetSpaceSummary = known;
                TargetSpaceText = string.Empty;
                IsTargetSpaceLoading = !string.IsNullOrWhiteSpace(remote);
            }

            if (string.IsNullOrWhiteSpace(remote))
            {
                return;
            }

            try
            {
                var space = await _rcloneService.GetSpace(remote, CancellationToken.None);

                if (space == null)
                {
                    return;
                }

                var summary = RemoteSpaceText.Describe(space);
                Remember(remote, summary);

                // Picked again while this one was still being asked: the figure that arrives
                // now belongs to a location the tile no longer shows.
                var current = forSource ? SelectedSourceRemote : SelectedTargetRemote;
                if (!string.Equals(remote, current, StringComparison.Ordinal))
                {
                    return;
                }

                if (forSource)
                {
                    SourceSpaceSummary = summary;
                    return;
                }

                TargetSpaceSummary = summary;

                var free = space.FreeOrDerived;
                if (free.HasValue)
                {
                    TargetSpaceText = string.Format(
                        LocalizationManager.Instance["TargetFreeSpace"],
                        ByteSize.Format(free.Value));
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "No space information for {Remote}", remote);
            }
            finally
            {
                if (forSource)
                {
                    IsSourceSpaceLoading = false;
                }
                else
                {
                    IsTargetSpaceLoading = false;
                }
            }
        }

        /// <summary>
        /// Asks every location offered in the choosers how much room it has.
        ///
        /// All of them at once rather than one after another: a provider that has stopped
        /// answering spends its whole timeout, and in sequence a handful of locations took
        /// most of a minute before the last figure appeared. Each row shows its own spinner
        /// until its own answer arrives, so the list can be used throughout.
        /// </summary>
        private async Task LoadChoiceSpacesAsync(IReadOnlyList<RemotePresentation> choices, int round)
        {
            // Last time's figures first, so the list is never blank while the providers are
            // being asked; each is replaced the moment its own answer arrives.
            LoadRememberedSpace();

            foreach (var choice in choices)
            {
                if (_spaceSummaries.TryGetValue(choice.Name, out var remembered))
                {
                    choice.SpaceText = remembered;
                }
            }

            await Task.WhenAll(choices.Select(choice => LoadChoiceSpaceAsync(choice, round)));

            if (round == _spaceRound)
            {
                SaveRememberedSpace();
            }
        }

        private async Task LoadChoiceSpaceAsync(RemotePresentation choice, int round)
        {
            choice.IsLoadingSpace = true;

            try
            {
                var space = await _rcloneService.GetSpace(choice.Name, CancellationToken.None);

                if (space == null && round == _spaceRound)
                {
                    // Nothing came back. Storage without a quota always answers that way, but
                    // so does a provider asked before the network is up, which is what
                    // happens right after signing in to Windows. Asking once more a little
                    // later costs one extra request for the first kind and fixes the second.
                    await Task.Delay(TimeSpan.FromSeconds(30));

                    if (round == _spaceRound)
                    {
                        space = await _rcloneService.GetSpace(choice.Name, CancellationToken.None);
                    }
                }

                if (round != _spaceRound)
                {
                    // A newer round has since been started and its answers are the ones worth
                    // showing. This one belongs to a list that is no longer on screen.
                    return;
                }

                var summary = RemoteSpaceText.Describe(space);

                choice.SpaceText = summary;
                Remember(choice.Name, summary);

                // If this location is already the source or the destination, its tile should
                // show the figure too rather than wait to be picked a second time.
                if (string.Equals(choice.Name, SelectedSourceRemote, StringComparison.Ordinal))
                {
                    SourceSpaceSummary = summary;
                }

                if (string.Equals(choice.Name, SelectedTargetRemote, StringComparison.Ordinal))
                {
                    TargetSpaceSummary = summary;
                }
            }
            catch (Exception ex)
            {
                // A location that is signed out or unreachable simply reports no figure. The
                // storage list is where that is explained; here the row just stays blank.
                _logger.LogDebug(ex, "No space information for {Remote}", choice.Name);
            }
            finally
            {
                choice.IsLoadingSpace = false;
            }
        }

        private void Remember(string remote, string summary)
        {
            if (!string.IsNullOrWhiteSpace(remote) && !string.IsNullOrEmpty(summary))
            {
                _spaceSummaries[remote] = summary;
            }
        }

        /// <summary>Where the last known sizes are kept between runs.</summary>
        private static string SpaceFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "known-sizes.json");

        /// <summary>
        /// Brings back the figures from last time, so the tiles and the choosers have
        /// something to show at once instead of waiting a second or two on every provider
        /// each time the application starts. Each one is replaced as its provider answers.
        /// </summary>
        private void LoadRememberedSpace()
        {
            try
            {
                if (!File.Exists(SpaceFilePath))
                {
                    return;
                }

                var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(
                    File.ReadAllText(SpaceFilePath));

                if (saved == null)
                {
                    return;
                }

                foreach (var pair in saved)
                {
                    _spaceSummaries[pair.Key] = pair.Value;
                }
            }
            catch (Exception ex)
            {
                // Only a convenience; the figures are asked for again regardless.
                _logger.LogDebug(ex, "Could not read the last known sizes");
            }
        }

        private void SaveRememberedSpace()
        {
            try
            {
                var directory = Path.GetDirectoryName(SpaceFilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(SpaceFilePath, JsonSerializer.Serialize(_spaceSummaries));
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not keep the sizes for next time");
            }
        }

        /// <summary>
        /// Compares the two places file by file and reports what differs. A backup is only
        /// worth having if it can be checked, and nothing here writes anything.
        /// </summary>
        /// <summary>
        /// The newest folder at a destination kept as dated folders that holds a whole copy: with
        /// rsync the newest snapshot; with rclone the newest run, when that was a full copy. Null,
        /// with the reason, when there is none.
        /// </summary>
        private async Task<(string? Folder, string Why)> NewestWholeCopyAsync(string remote, string path, bool viaRsync)
        {
            string[] listed;
            try
            {
                listed = await _rcloneService.ListDirectories(remote, path ?? string.Empty);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not list the dated folders at {Remote}:{Path}", remote, path);
                listed = Array.Empty<string>();
            }

            var names = listed.Select(n => n.Trim().TrimEnd('/')).Where(n => n.Length > 0).ToList();

            if (viaRsync)
            {
                var snapshot = names.Where(RsyncCommands.IsSnapshotName).OrderByDescending(n => n, StringComparer.Ordinal).FirstOrDefault();
                return snapshot != null ? (snapshot, string.Empty) : (null, LocalizationManager.Instance["VerifyDatedNone"]);
            }

            var newest = names
                .Select(n => (Name: n,
                              Full: RcloneIncremental.StampOf(n, RcloneIncremental.FullPrefix),
                              Changes: RcloneIncremental.StampOf(n, RcloneIncremental.ChangesPrefix)))
                .Where(x => x.Full != null || x.Changes != null)
                .OrderByDescending(x => x.Full ?? x.Changes)
                .FirstOrDefault();

            if (newest.Name == null)
            {
                return (null, LocalizationManager.Instance["VerifyDatedNone"]);
            }

            return newest.Full != null
                ? (newest.Name, string.Empty)
                : (null, string.Format(LocalizationManager.Instance["VerifyDatedChanges"], newest.Name));
        }

        [RelayCommand]
        private async Task Verify()
        {
            if (IsSyncing)
            {
                return;
            }

            if (!IsValid)
            {
                StatusMessage = LocalizationManager.Instance["InvalidSourceTarget"];
                StatusIndicatorBrush = ColorDelete;
                return;
            }

            try
            {
                IsSyncing = true;
                StatusMessage = LocalizationManager.Instance["VerifyRunning"];
                CurrentFile = LocalizationManager.Instance["VerifyRunning"];
                StatusIndicatorBrush = ColorScanning;

                _syncCancellationTokenSource = new CancellationTokenSource();

                // A destination kept as dated folders holds no one folder that should match the
                // source: compared at its top, everything looked different. The newest whole
                // copy is compared with instead, or it is said why there is none.
                var verifyTargetPath = TargetPath;
                var comparedWith = string.Empty;
                if (ShowSnapshotChoice && MakeSnapshots)
                {
                    var (folder, why) = await NewestWholeCopyAsync(SelectedTargetRemote, TargetPath, UsesRsync);
                    if (folder == null)
                    {
                        StatusMessage = why;
                        CurrentFile = string.Empty;
                        StatusIndicatorBrush = ColorSkip;
                        return;
                    }

                    verifyTargetPath = RcloneIncremental.Join(TargetPath, folder);
                    comparedWith = string.Format(LocalizationManager.Instance["VerifyAgainstDated"], folder) + " ";
                }

                var outcome = await _rcloneService.CompareDirectories(
                    SelectedSourceRemote,
                    SourcePath,
                    SelectedTargetRemote,
                    verifyTargetPath,
                    _syncCancellationTokenSource.Token);

                var message = comparedWith + DescribeVerification(outcome);

                // Files only their sizes could be compared for were counted as matching, which
                // is not the same as being the same. Said, and the slow way of really comparing
                // them offered, rather than left to look like a clean bill of health.
                var sizeOnly = outcome.Compared && !outcome.ContentCompared
                    ? (outcome.Unhashed > 0 ? outcome.Unhashed : outcome.Matching)
                    : 0;

                if (sizeOnly > 0)
                {
                    StatusMessage = message;
                    StatusIndicatorBrush = ColorSkip;

                    var deeper = ThemedMessageBox.Show(
                        message + Environment.NewLine + Environment.NewLine +
                        string.Format(LocalizationManager.Instance["VerifySizeOnlyQuestion"], sizeOnly),
                        LocalizationManager.Instance["VerifyTitle"],
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (deeper != MessageBoxResult.Yes)
                    {
                        StatusMessage = message + " " + string.Format(
                            LocalizationManager.Instance["VerifySizeOnlyNote"], sizeOnly);
                        return;
                    }

                    StatusMessage = LocalizationManager.Instance["VerifyDownloading"];
                    CurrentFile = LocalizationManager.Instance["VerifyDownloading"];

                    outcome = await _rcloneService.CompareDirectories(
                        SelectedSourceRemote,
                        SourcePath,
                        SelectedTargetRemote,
                        TargetPath,
                        _syncCancellationTokenSource.Token,
                        download: true);

                    message = DescribeVerification(outcome);
                }

                StatusMessage = message;
                StatusIndicatorBrush = outcome.Identical ? ColorCheck : ColorSkip;

                ThemedMessageBox.Show(
                    message,
                    LocalizationManager.Instance["VerifyTitle"],
                    MessageBoxButton.OK,
                    outcome.Identical ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            catch (OperationCanceledException)
            {
                StatusMessage = LocalizationManager.Instance["SyncCancelled"];
                StatusIndicatorBrush = ColorSkip;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Verification failed");
                StatusMessage = ExplainSyncFailure(ex.Message);
                StatusIndicatorBrush = ColorDelete;
            }
            finally
            {
                IsSyncing = false;
                CurrentFile = string.Empty;
                _syncCancellationTokenSource?.Dispose();
                _syncCancellationTokenSource = null;
            }
        }

        private static string DescribeVerification(CheckOutcome outcome)
        {
            if (!outcome.Compared)
            {
                // rclone stopped before comparing anything, a location it could not reach.
                return string.Format(
                    LocalizationManager.Instance["VerifyCouldNotCompare"],
                    string.IsNullOrWhiteSpace(outcome.Detail) ? "?" : outcome.Detail);
            }

            return outcome.Identical
                ? string.Format(LocalizationManager.Instance["VerifyIdentical"], outcome.Matching)
                // rclone counts a file that exists on only one side in both its
                // "missing" and its "differences" totals, so only the total is shown.
                : string.Format(
                    LocalizationManager.Instance["VerifyDiffers"],
                    outcome.Matching, outcome.Differences + (outcome.Differences == 0 ? outcome.Errors : 0));
        }

        // Command for Browse Source
        [RelayCommand]
        private async Task BrowseSource()
        {
            if (string.IsNullOrWhiteSpace(SelectedSourceRemote))
            {
                ThemedMessageBox.Show(
                    LocalizationManager.Instance["PleaseSelectSourceRemoteFirst"],
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                StatusMessage = LocalizationManager.Instance["PleaseSelectSourceRemoteFirst"];
                StatusIndicatorBrush = ColorDelete;
                return;
            }

            try
            {
                var logger = _loggerFactory.CreateLogger<DirectoryBrowserViewModel>();
                var viewModel = new DirectoryBrowserViewModel(_rcloneService, _previewCache, logger, SelectedSourceRemote, true);
                var dialog = new DirectoryBrowserDialog(viewModel);

                if (Application.Current.MainWindow != null)
                {
                    dialog.Owner = Application.Current.MainWindow;
                }

                if (dialog.ShowDialog() == true)
                {
                    SourcePath = dialog.SelectedPath;
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["SelectedSourcePath"],
                        SourcePath
                    );
                    StatusIndicatorBrush = ColorCheck;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error browsing source directory");
                StatusMessage = string.Format(
                    LocalizationManager.Instance["BrowseFolderFailed"], ex.Message.Split('\n')[0].Trim());
                StatusIndicatorBrush = ColorDelete;
            }
        }

        /// <summary>
        /// Opens the chosen folder in Windows Explorer, when the chosen place is on this
        /// computer. Offered on the tile's right click menu, which is where someone stands when
        /// they want to look at the folder itself rather than sync it.
        /// </summary>
        [RelayCommand]
        private void OpenSourceInExplorer() => ShowInExplorer(SelectedSourceRemote, SourcePath);

        [RelayCommand]
        private void OpenTargetInExplorer() => ShowInExplorer(SelectedTargetRemote, TargetPath);

        private void ShowInExplorer(string remote, string path)
        {
            if (string.IsNullOrWhiteSpace(remote) ||
                !_localRoots.TryGetValue(remote, out var root))
            {
                return;
            }

            if (!LocalPlaces.Show(LocalPlaces.Join(root, path), _logger))
            {
                // A folder on a drive that has since been unplugged, or one that has been moved
                // or renamed outside this application.
                StatusMessage = string.Format(
                    LocalizationManager.Instance["ExplorerGone"], remote);
                StatusIndicatorBrush = ColorSkip;
            }
        }

        [RelayCommand]
        private async Task BrowseTarget()
        {
            if (string.IsNullOrWhiteSpace(SelectedTargetRemote))
            {
                ThemedMessageBox.Show(
                    LocalizationManager.Instance["PleaseSelectTargetRemoteFirst"],
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
                StatusMessage = LocalizationManager.Instance["PleaseSelectTargetRemoteFirst"];
                StatusIndicatorBrush = ColorDelete;
                return;
            }

            try
            {
                var logger = _loggerFactory.CreateLogger<DirectoryBrowserViewModel>();
                var viewModel = new DirectoryBrowserViewModel(_rcloneService, _previewCache, logger, SelectedTargetRemote, false);
                var dialog = new DirectoryBrowserDialog(viewModel);

                if (Application.Current.MainWindow != null)
                {
                    dialog.Owner = Application.Current.MainWindow;
                }

                if (dialog.ShowDialog() == true)
                {
                    TargetPath = dialog.SelectedPath;
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["SelectedTargetPath"],
                        TargetPath
                    );
                    StatusIndicatorBrush = ColorCheck;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error browsing target directory");
                StatusMessage = string.Format(
                    LocalizationManager.Instance["BrowseFolderFailed"], ex.Message.Split('\n')[0].Trim());
                StatusIndicatorBrush = ColorDelete;
            }
        }



        // Rclone version retrieval method
        /// <summary>
        /// The version of the rclone that actually runs. It used to be the newest folder DriveSync
        /// had downloaded, whichever rclone was in use, so the status bar could name a version
        /// that never ran.
        /// </summary>
        private async Task GetRcloneVersion()
        {
            try
            {
                var used = AppSettings.ResolveRcloneExecutable();
                var managed = AppSettings.ManagedRcloneExecutable();

                // DriveSync's own copy is named for its version, so it need not be started.
                if (managed != null && string.Equals(used, managed, StringComparison.OrdinalIgnoreCase))
                {
                    var folder = Path.GetFileName(Path.GetDirectoryName(managed)) ?? string.Empty;
                    if (folder.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                    {
                        RcloneVersion = folder.Substring(1);
                        UpdateMessage = $"rclone v{RcloneVersion}";
                        _logger.LogInformation($"Using DriveSync's own rclone {RcloneVersion} at {managed}");
                        return;
                    }
                }

                // If we couldn't find the version from the local directory, fall back to running the command
                using var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = AppSettings.ResolveRcloneExecutable(),
                        Arguments = "version",
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        StandardOutputEncoding = System.Text.Encoding.UTF8
                    }
                };

                process.Start();
                string output = await process.StandardOutput.ReadToEndAsync();
                await process.WaitForExitAsync();

                // Parse the version from the output
                var versionMatch = Regex.Match(output, @"rclone\s+v(\d+\.\d+\.\d+)");
                if (versionMatch.Success)
                {
                    RcloneVersion = versionMatch.Groups[1].Value;
                    UpdateMessage = $"rclone v{RcloneVersion}";
                    _logger.LogInformation($"Retrieved rclone version via command: {RcloneVersion}");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get rclone version");
                RcloneVersion = "Unknown";
            }
        }

        // Constructor
        public MainViewModel(
            IRcloneService rcloneService,
            ILogger<MainViewModel> logger,
            ILoggerFactory loggerFactory,
            RcloneManager rcloneManager,
            IRcloneVersionService rcloneVersionService,
            RemotePreviewCache previewCache,
            NotificationService notificationService)
        {
            _rcloneService = rcloneService;
            _logger = logger;
            _loggerFactory = loggerFactory;
            _rcloneManager = rcloneManager;
            _rcloneVersionService = rcloneVersionService;
            _previewCache = previewCache;
            _notificationService = notificationService;

            // A schedule that failed overnight is the thing a backup tool must not stay
            // quiet about, and nothing can report it at the time because the app is closed.
            Task.Run(() => _notificationService.ReportScheduledFailures());

            // Subscribe to RcloneManager events
            _rcloneManager.DownloadProgress += (sender, progress) =>
            {
                StatusMessage = string.Format(
                    LocalizationManager.Instance["DownloadingRcloneUpdate"],
                    progress.ToString("F1"));
                StatusIndicatorBrush = ColorUpdate;
            };

            _rcloneManager.InitializationError += (sender, message) =>
            {
                StatusMessage = string.Format(LocalizationManager.Instance["RcloneInitError"], message);
                StatusIndicatorBrush = ColorDelete;
            };

            _rcloneManager.RclonePathChanged += async (sender, path) =>
            {
                // This used to be written out in Hungarian whatever the language was.
                StatusMessage = string.Format(
                    LocalizationManager.Instance["RemotesLoadedMessage"], AvailableRemotes.Count);
                StatusIndicatorBrush = ColorCheck;

                // The version of the rclone that runs, which is this one unless another was
                // chosen in Settings; the status bar shows it.
                await GetRcloneVersion();
            };

            // Copy is listed first, and so is also what the fallback at the end of this
            // method lands on when no saved default matches: of the three, it is the only
            // one that cannot remove any of the user's files.
            AvailableSyncModes = new ObservableCollection<SyncTypeOption>
            {
                new SyncTypeOption { DisplayName = LocalizationManager.Instance["SyncModeOption2"], Value = SyncType.Backup },
                new SyncTypeOption { DisplayName = LocalizationManager.Instance["SyncModeOption1"], Value = SyncType.Mirror },
                new SyncTypeOption { DisplayName = LocalizationManager.Instance["SyncModeOption3"], Value = SyncType.Move },
                new SyncTypeOption { DisplayName = LocalizationManager.Instance["SyncModeOption4"], Value = SyncType.TwoWay }
            };

            foreach (var mode in AvailableSyncModes)
            {
                mode.UpdateLocalization();
            }

            ButtonText = LocalizationManager.Instance["SyncNow"];

            LocalizationManager.Instance.PropertyChanged += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == "CurrentLanguage")
                {
                    UpdateSyncModeDisplayNames();
                    ButtonText = IsSyncing ?
                        LocalizationManager.Instance["Cancel"] :
                        LocalizationManager.Instance["SyncNow"];

                    // Sentences built from the choices, which stayed in the language they were
                    // first written in until something was chosen again: the summary of what the
                    // sync will do, the tiles' hints, the last sync and how full each place is.
                    foreach (var name in new[]
                             {
                                 nameof(SyncSummary), nameof(SyncConsequence), nameof(SourceTitle),
                                 nameof(SourceSubtitle), nameof(TargetTitle), nameof(TargetSubtitle)
                             })
                    {
                        OnPropertyChanged(name);
                    }

                    RefreshLastSyncSummary();

                    if (!IsSyncing)
                    {
                        if (HasSource)
                        {
                            _ = RefreshSpaceAsync(SelectedSourceRemote, forSource: true);
                        }

                        if (HasTarget)
                        {
                            _ = RefreshSpaceAsync(SelectedTargetRemote, forSource: false);
                        }

                        if (RemoteChoices.Count > 0)
                        {
                            _ = LoadChoiceSpacesAsync(RemoteChoices.ToList(), ++_spaceRound);
                        }
                    }
                }
            };

            var settings = AppSettings.Load();

            // The saved default, read the same way everywhere. Matching it against the labels
            // here meant a default of "Mirror" was honoured in English and ignored in Hungarian.
            var defaultMode = AppSettings.ParseSyncMode(settings.DefaultSyncMode);
            SelectedSyncMode = AvailableSyncModes.FirstOrDefault(x => x.Value == defaultMode)
                ?? AvailableSyncModes.First();

            // Windows' light or dark is followed only when Settings says to. This used to write
            // Windows' mode over the saved theme whatever the setting, so a theme pinned to
            // Light or Dark lasted only until DriveSync was next started.
            var initialTheme = settings.GetEffectiveTheme();

            _logger.LogInformation($"Applying initial theme from settings: {initialTheme}");
            ApplyTheme(initialTheme);

            // Before the locations are read: reading them is what decides which jobs' folders
            // can be followed as they change.
            InitialiseJobs();

            LoadRemotesAsync();
            LoadHistory();
            MergeScheduledRuns();

            // When the network comes back, every figure is asked for again: they were most
            // likely blank because the providers could not be reached.
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += (_, e) =>
            {
                if (!e.IsAvailable)
                {
                    return;
                }

                Application.Current?.Dispatcher.InvokeAsync(() =>
                {
                    if (RemoteChoices.Count > 0)
                    {
                        _ = LoadChoiceSpacesAsync(RemoteChoices.ToList(), ++_spaceRound);
                    }
                });
            };
            RefreshLastSyncSummary();

            // Ensure we get the rclone version
            GetRcloneVersion().ConfigureAwait(false);
        }

        private string ExtractVersionFromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "Unknown";

            // First, try to extract version from the path (which may contain v1.69.1, etc.)
            var match = Regex.Match(path, @"[vV](\d+\.\d+\.\d+)");
            if (match.Success)
            {
                return match.Groups[1].Value;
            }

            // If we couldn't extract version from the path, try to run rclone.exe with version flag
            try
            {
                if (File.Exists(path))
                {
                    using var process = new Process
                    {
                        StartInfo = new ProcessStartInfo
                        {
                            FileName = path,
                            Arguments = "version",
                            RedirectStandardOutput = true,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        }
                    };

                    process.Start();

                    // With a limit, as anywhere a program is asked something on the window's thread.
                    var reading = process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(5000) || !reading.Wait(2000))
                    {
                        try { process.Kill(entireProcessTree: true); } catch { }
                        return "Unknown";
                    }

                    string output = reading.Result;

                    var versionMatch = Regex.Match(output, @"rclone\s+v(\d+\.\d+\.\d+)");
                    if (versionMatch.Success)
                    {
                        return versionMatch.Groups[1].Value;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting version from executable");
            }

            return "Unknown";
        }

        [RelayCommand]
        private async Task CheckForUpdatesAsync()
        {
            try
            {
                IsCheckingForUpdates = true;
                StatusMessage = LocalizationManager.Instance["CheckingRcloneUpdates"];
                StatusIndicatorBrush = ColorScanning;

                await _rcloneManager.ReinitializeAsync();

                // Update version after check
                await GetRcloneVersion();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking for updates");
                StatusMessage = LocalizationManager.Instance["RcloneUpdateCheckFailed"];
                StatusIndicatorBrush = ColorDelete;
            }
            finally
            {
                IsCheckingForUpdates = false;
            }
        }

        /// <summary>
        /// History lives with the app's other user data. It used to be written next to the
        /// executable, which is not writable under Program Files, so saving failed and the
        /// list silently never persisted.
        /// </summary>
        private static string GetHistoryFilePath()
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DriveSync");
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, HistoryFileName);
        }

        /// <summary>The pre-existing location, still read once so old history is not lost.</summary>
        private static string GetLegacyHistoryFilePath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, HistoryFileName);
        }

        /// <summary>
        /// When the last run happened, shown beside the sync button. The status bar used to
        /// carry the rclone version in this place, which told the user nothing they wanted.
        /// </summary>
        private void RefreshLastSyncSummary()
        {
            var latest = SyncHistory.FirstOrDefault();

            LastSyncSummary = latest == null
                ? string.Empty
                : string.Format(
                    LocalizationManager.Instance["LastSyncAt"],
                    latest.Timestamp.ToString("g"));
        }

        private void LoadHistory()
        {
            try
            {
                string filePath = GetHistoryFilePath();
                if (!File.Exists(filePath))
                {
                    var legacyPath = GetLegacyHistoryFilePath();
                    if (File.Exists(legacyPath))
                    {
                        filePath = legacyPath;
                    }
                }

                if (File.Exists(filePath))
                {
                    string json = File.ReadAllText(filePath);
                    var historyItems = JsonSerializer.Deserialize<ObservableCollection<SyncHistoryItem>>(json);
                    if (historyItems != null)
                    {
                        SyncHistory = historyItems;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading sync history");
            }
        }

        /// <summary>
        /// Folds the runs Windows carried out on a schedule into the same history as the ones
        /// started here.
        ///
        /// Until now the history only knew about syncs someone sat and watched, which is the
        /// opposite of what an unattended backup is for: the whole question about a schedule
        /// is whether it ran while nobody was looking. Windows already records when each task
        /// last ran and whether it succeeded, so that is read rather than guessed at, and the
        /// log rclone wrote at the time is attached so the entry can be opened and read.
        /// </summary>
        private void MergeScheduledRuns()
        {
            try
            {
                using var service = new TaskSched.TaskService();

                // Sync schedules only: a helper task sharing the name is not a sync, and its
                // results were entered in the history as failed syncs. Nor checks, which change
                // nothing and are listed with the schedules instead.
                var ours = service.RootFolder.AllTasks
                    .Where(t => t.Name.StartsWith("DriveSync_", StringComparison.OrdinalIgnoreCase) &&
                                ScheduledRun.IsSyncSchedule(t) &&
                                !ScheduledRun.IsCheckSchedule(t));

                var added = false;
                var records = ScheduleRecords.ReadAll();

                foreach (var task in ours)
                {
                    DateTime lastRun;
                    int result;

                    try
                    {
                        lastRun = task.LastRunTime;
                        result = task.LastTaskResult;
                    }
                    catch
                    {
                        // A task being edited elsewhere, or one this account may not read.
                        continue;
                    }

                    // Task Scheduler reports a date in 1999 for a task that has never run.
                    if (lastRun <= new DateTime(2000, 1, 1))
                    {
                        continue;
                    }

                    // A run that chose not to sync, on a metered connection, also ends without
                    // an error; it is not reported as one that synced.
                    var skipped = result == 0 &&
                                  ScheduleRecords.LastRunWasSkipped(
                                      records.TryGetValue(task.Name, out var record) ? record : null, lastRun);

                    var description = string.Format(
                        LocalizationManager.Instance[
                            skipped ? "ScheduledRunSkipped"
                            : result == 0 ? "ScheduledRunSucceeded"
                            : "ScheduledRunFailed"],
                        task.Name);

                    if (SyncHistory.Any(h =>
                            h.Timestamp == lastRun &&
                            string.Equals(h.Description, description, StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    SyncHistory.Add(new SyncHistoryItem
                    {
                        Timestamp = lastRun,
                        Description = description,
                        Log = ReadScheduledLog(task.Name)
                    });

                    added = true;
                }

                if (!added)
                {
                    return;
                }

                // Newest first, however the entries arrived.
                var ordered = SyncHistory.OrderByDescending(h => h.Timestamp).Take(7).ToList();

                SyncHistory.Clear();
                foreach (var item in ordered)
                {
                    SyncHistory.Add(item);
                }

                SaveHistory();
            }
            catch (Exception ex)
            {
                // No schedules, or no permission to read them. The history is still valid.
                _logger.LogDebug(ex, "Could not read what the schedules have done");
            }
        }

        /// <summary>
        /// The tail of the log a scheduled run wrote. Only the end of it: these files grow
        /// with every run, and what happened last is what the entry is about.
        /// </summary>
        private static string ReadScheduledLog(string taskName)
        {
            try
            {
                var path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DriveSync",
                    "Logs",
                    "ScheduledSync-" + taskName + ".log");

                if (!File.Exists(path))
                {
                    return string.Empty;
                }

                // Only the end is read, and the file is shared: a run going on writes to it, and
                // reading the whole of it, up to ten megabytes, failed while it did and left the
                // entry with no log at all.
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                stream.Seek(Math.Max(0, stream.Length - 32 * 1024), SeekOrigin.Begin);
                using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
                var text = reader.ReadToEnd();

                return text.Length <= 8000 ? text : text.Substring(text.Length - 8000);
            }
            catch
            {
                return string.Empty;
            }
        }

        private void SaveHistory()
        {
            try
            {
                string filePath = GetHistoryFilePath();
                string json = JsonSerializer.Serialize(SyncHistory);

                // Swapped in rather than written over, for the same reason as the settings.
                var temporary = filePath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                File.WriteAllText(temporary, json);

                if (File.Exists(filePath))
                {
                    File.Replace(temporary, filePath, null);
                }
                else
                {
                    File.Move(temporary, filePath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving sync history");
            }
        }

        [RelayCommand]
        private void OpenSyncHistoryList()
        {
            if (SyncHistory == null || SyncHistory.Count == 0)
            {
                ThemedMessageBox.Show(
                    LocalizationManager.Instance["NoSyncHistoryAvailable"],
                    LocalizationManager.Instance["SyncHistory"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
                return;
            }

            // Create a new window to display sync history  
            var historyListWindow = new SyncHistoryListWindow(SyncHistory);
            historyListWindow.Owner = Application.Current.MainWindow;
            historyListWindow.ShowDialog();
        }

        [RelayCommand]
        private void OpenSettings()
        {
            var settingsWindow = new SettingsWindow(
                App.ServiceProvider.GetService<ILogger<SettingsWindow>>()
            )
            {
                Owner = Application.Current.MainWindow
            };

            if (settingsWindow.ShowDialog() == true)
            {
                // A changed default mode is applied by the settings window itself, and only
                // when it changed. Doing it here as well reset the mode on screen at every save.
                var settings = AppSettings.Load();
                ApplyTheme(settings.Theme);

                // Another rclone may have been chosen; the status bar names the one that runs.
                _ = GetRcloneVersion();
            }
        }

        /// <summary>
        /// Runs the whole operation with rclone told to change nothing, then shows which files it
        /// would add, replace or delete, with "Sync now" to go ahead. This exists because of the
        /// mirroring mode: it is the only way to see what a sync is about to delete before it
        /// deletes it. It used to give only two numbers.
        /// </summary>
        [RelayCommand]
        private async Task DryRun()
        {
            if (IsSyncing)
            {
                return;
            }

            if (!IsValid)
            {
                StatusMessage = LocalizationManager.Instance["InvalidSourceTarget"];
                StatusIndicatorBrush = ColorDelete;
                return;
            }

            SyncPreview? preview = null;
            var mode = SelectedSyncMode.Value;
            var signature = RunSignature();

            if (UsesRsync && mode == SyncType.TwoWay)
            {
                StatusMessage = LocalizationManager.Instance["RsyncNoTwoWay"];
                StatusIndicatorBrush = ColorSkip;
                return;
            }

            if (UsesRsync && !await EnsureRsyncReadyAsync())
            {
                return;
            }

            try
            {
                IsSyncing = true;
                ProgressValue = 0;
                _lastReportedProgress = 0;
                StatusMessage = LocalizationManager.Instance["DryRunRunning"];
                CurrentFile = LocalizationManager.Instance["DryRunRunning"];
                CurrentSpeed = LocalizationManager.Instance["ZeroSpeed"];
                RemainingTime = LocalizationManager.Instance["CalculatingProgress"];
                StatusIndicatorBrush = ColorScanning;

                _syncCancellationTokenSource = new CancellationTokenSource();
                var progress = new Progress<SyncProgress>(OnSyncProgress);

                // A copy into dated folders is shown against what it will be compared with: the
                // newest full copy, so the list is the changes the run will copy; or, when a new
                // full copy is due, a folder not there yet, so the list is everything.
                var previewTargetPath = TargetPath;
                if (UsesRcloneDatedFolders)
                {
                    var plan = await RcloneIncremental.DecideAsync(
                        _rcloneService, SelectedTargetRemote, TargetPath, DateTime.Now, AppSettings.Load().IncrementalFullEveryDays);
                    previewTargetPath = RcloneIncremental.Join(TargetPath, plan.CompareWith ?? plan.Folder);
                }

                // A two way pair never synced before would have its first run; that is what is
                // shown, rather than rclone refusing for want of a first run.
                preview = UsesRsync
                    ? await RsyncSync.PreviewAsync(
                        _rcloneService,
                        RsyncJobFor(SelectedSourceRemote, SourcePath, SelectedTargetRemote, TargetPath, mode),
                        progress,
                        _syncCancellationTokenSource.Token)
                    : await _rcloneService.PreviewSync(
                    SelectedSourceRemote,
                    SourcePath,
                    SelectedTargetRemote,
                    previewTargetPath,
                    mode,
                    progress,
                    _syncCancellationTokenSource.Token,
                    twoWayFirstRun: mode == SyncType.TwoWay && !TwoWayPairReady());

                StatusMessage = preview.Changes.Count == 0
                    ? LocalizationManager.Instance["DryRunNoChanges"]
                    : string.Format(LocalizationManager.Instance["PreviewStatus"], SyncChanges.Summarise(preview.Changes));
                StatusIndicatorBrush = ColorCheck;
            }
            catch (OperationCanceledException)
            {
                StatusMessage = LocalizationManager.Instance["SyncCancelled"];
                StatusIndicatorBrush = ColorSkip;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Trial run failed");
                StatusMessage = string.Format(
                    LocalizationManager.Instance["DryRunFailed"], ExplainSyncFailure(ex.Message));
                StatusIndicatorBrush = ColorDelete;
            }
            finally
            {
                IsSyncing = false;
                ProgressValue = 0;
                CurrentFile = string.Empty;
                _syncCancellationTokenSource?.Dispose();
                _syncCancellationTokenSource = null;
            }

            // Shown once the window is back to normal, and the sync, if chosen, started from
            // there: the places on screen are still the ones the list is about.
            if (preview != null && ShowPreview(preview, mode, question: null) &&
                string.Equals(signature, RunSignature(), StringComparison.Ordinal))
            {
                _approvedByPreview = signature;
                await SyncAsync();
            }
        }

        /// <summary>
        /// A sync just looked over in its preview, by source, destination and mode. The question
        /// a mirror asks before deleting is not asked again for it: its answer was "Sync now".
        /// </summary>
        private string? _approvedByPreview;

        /// <summary>Shows what a sync would do and says whether the user chose to go ahead.</summary>
        /// <param name="question">Put above the list, when the preview is a question before a mirror.</param>
        private bool ShowPreview(SyncPreview preview, SyncType mode, string? question)
        {
            var warnings = new List<string>();
            if (!string.IsNullOrWhiteSpace(question))
            {
                warnings.Add(question);
            }

            var canSync = true;
            var settings = AppSettings.Load();

            // The limit on deletions stops a real mirror before it deletes anything, so going
            // ahead from here would not do what the list shows. A two way sync is held to the same
            // limit, by DriveSync since rclone has none by count; its first run deletes nothing.
            var limited = mode == SyncType.Mirror || (mode == SyncType.TwoWay && TwoWayPairReady());
            if (limited && settings.MaxDeleteLimit > 0 && preview.Removals > settings.MaxDeleteLimit)
            {
                warnings.Add(string.Format(
                    LocalizationManager.Instance[mode == SyncType.Mirror ? "PreviewOverDeleteLimit" : "PreviewOverDeleteLimitTwoWay"],
                    preview.Removals,
                    settings.MaxDeleteLimit));
                canSync = false;
            }

            if (mode == SyncType.TwoWay && !TwoWayPairReady())
            {
                warnings.Add(LocalizationManager.Instance["PreviewTwoWayFirstRun"]);
            }

            if (preview.Problems.Count > 0)
            {
                warnings.Add(string.Format(LocalizationManager.Instance["PreviewProblemsNote"], preview.Problems.Count));
            }

            var description = string.Format(
                LocalizationManager.Instance["PreviewDescription"],
                SelectedSyncMode?.DisplayName ?? mode.ToString(),
                $"{SelectedSourceRemote}:{SourcePath}",
                $"{SelectedTargetRemote}:{TargetPath}");

            var window = LogViewerWindow.ForPreview(
                preview,
                description,
                warnings.Count == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, warnings),
                canSync);

            window.Owner = Application.Current?.MainWindow;
            return window.ShowDialog() == true;
        }

        /// <summary>
        /// Turns rclone's own wording for a failure the user can act on into something that
        /// says what happened and what to do, rather than passing the raw text through.
        /// </summary>
        private static string ExplainSyncFailure(string message)
        {
            // A location built out of other locations fails outright when one of its parts
            // has been removed, and rclone reports that as a missing section of a config
            // file, which means nothing to the person reading it. Named plainly, the message
            // points straight at the repair.
            var missingPart = MissingMemberName(message);
            if (missingPart != null)
            {
                return string.Format(
                    LocalizationManager.Instance["CombineMemberMissing"], missingPart);
            }

            if (!string.IsNullOrEmpty(message) &&
                message.IndexOf("--max-delete threshold reached", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return string.Format(
                    LocalizationManager.Instance["SyncStoppedByDeleteLimit"],
                    AppSettings.Load().MaxDeleteLimit);
            }

            if (RcloneService.TwoWayAllChanged(message))
            {
                return LocalizationManager.Instance["TwoWayAllChangedReason"];
            }

            if (string.IsNullOrEmpty(message))
            {
                return string.Empty;
            }

            // rclone's own words, but the line that says what went wrong. The first line used
            // to be shown, and with the fullest output that is only rclone's version number.
            return RcloneService.MostTellingLine(message.Replace("Sync failed:", string.Empty));
        }

        /// <summary>
        /// The name rclone could not find, taken out of "didn't find section in config file
        /// ("name")", or null when the failure was about something else.
        /// </summary>
        private static string? MissingMemberName(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return null;
            }

            var marker = message.IndexOf(
                "didn't find section in config file", StringComparison.OrdinalIgnoreCase);

            if (marker < 0)
            {
                return null;
            }

            var open = message.IndexOf('"', marker);
            var close = open < 0 ? -1 : message.IndexOf('"', open + 1);

            return close > open ? message.Substring(open + 1, close - open - 1) : null;
        }

        /// <summary>
        /// Counts what a mirror would remove, and asks about it.
        ///
        /// True means carry on: either nothing is being removed, or the user said yes, or the
        /// question could not be answered at all. A failed trial run is not a reason to
        /// refuse the sync, only a reason not to be able to describe it.
        /// </summary>
        private async Task<bool> ConfirmMirrorAsync()
        {
            // The trial run lists both places once more, which on a large cloud folder can take as
            // long as the mirror itself. Not done when the question is switched off, nor while
            // replaced files are kept, since nothing a mirror deletes is lost then. The limit on
            // deletions still stops a mirror that would delete too many.
            // A folder on this computer always keeps what a mirror deletes, so it counts as keeping.
            try
            {
                var settings = AppSettings.Load();
                if (!settings.AskBeforeMirrorDeletes || KeepsReplacedHere(settings))
                {
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not read whether to ask before mirroring; asking");
            }

            _syncCancellationTokenSource = new CancellationTokenSource();

            try
            {
                IsSyncing = true;
                StatusIndicatorBrush = ColorScanning;
                StatusMessage = LocalizationManager.Instance["CheckingWhatChanges"];
                CurrentFile = LocalizationManager.Instance["CheckingWhatChanges"];

                var keepingReplaced = false;
                try
                {
                    keepingReplaced = KeepsReplacedHere(AppSettings.Load());
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Could not read the settings for the trial run");
                }

                var preview = UsesRsync
                    ? await RsyncSync.PreviewAsync(
                        _rcloneService,
                        RsyncJobFor(SelectedSourceRemote, SourcePath, SelectedTargetRemote, TargetPath, SyncType.Mirror),
                        new Progress<SyncProgress>(_ => { }),
                        _syncCancellationTokenSource.Token)
                    : await _rcloneService.PreviewSync(
                    SelectedSourceRemote,
                    SourcePath,
                    SelectedTargetRemote,
                    TargetPath,
                    SyncType.Mirror,
                    new Progress<SyncProgress>(_ => { }),
                    _syncCancellationTokenSource.Token);

                var deletes = preview.Removals;

                if (deletes == 0)
                {
                    // Nothing is being removed, so there is nothing worth interrupting for.
                    return true;
                }

                // The files themselves, not only how many: the list of what would be deleted,
                // with the question above it. It used to be a count in a message box.
                var question = string.Format(
                    LocalizationManager.Instance[keepingReplaced ? "MirrorWillDeleteKept" : "MirrorWillDelete"],
                    deletes,
                    preview.Changes.Count - deletes,
                    SelectedTargetRemote);

                IsSyncing = false;
                return ShowPreview(preview, SyncType.Mirror, question);
            }
            catch (OperationCanceledException)
            {
                StatusMessage = LocalizationManager.Instance["SyncCancelled"];
                StatusIndicatorBrush = ColorSkip;
                return false;
            }
            catch (Exception ex)
            {
                // Unable to say what would happen; that is no reason to stop the user.
                _logger.LogWarning(ex, "Could not work out what the mirror would change");
                return true;
            }
            finally
            {
                IsSyncing = false;
                CurrentFile = string.Empty;
                _syncCancellationTokenSource?.Dispose();
                _syncCancellationTokenSource = null;
            }
        }

        /// <summary>
        /// Asks for the name of the location to be typed before a mirror into the whole of it, or a
        /// two way sync over the whole of it. Named as a drive when the location is one.
        /// </summary>
        private bool ConfirmWholePlace(
            SyncType syncType, string sourceRemote, string sourcePath, string targetRemote, string targetPath)
        {
            var (remote, path) = RcloneGuard.IsRoot(targetRemote, targetPath)
                ? (targetRemote, targetPath)
                : (sourceRemote, sourcePath);

            var described = RcloneGuard.DescribeRoot(remote, path);

            return TypedConfirmation.Ask(
                string.Format(LocalizationManager.Instance["RootConfirmTitle"], described),
                string.Format(
                    LocalizationManager.Instance[syncType == SyncType.TwoWay ? "RootConfirmTwoWay" : "RootConfirmMirror"],
                    described,
                    remote),
                remote,
                LocalizationManager.Instance["RootConfirmAccept"]);
        }

        /// <summary>
        /// Whether a two way sync would delete no more than the limit allows, from a trial run that
        /// changes nothing. When it would, the list is shown with the reason and nothing is started.
        /// A first run deletes nothing, and a trial run that fails is no reason to refuse: the real
        /// run meets the same problem and says so, and rclone's own safeguard still applies.
        /// </summary>
        private async Task<bool> TwoWayWithinDeleteLimitAsync(
            string sourceRemote, string sourcePath, string targetRemote, string targetPath)
        {
            int limit;
            try
            {
                limit = AppSettings.Load().MaxDeleteLimit;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not read the limit on deletions for a two way sync");
                return true;
            }

            if (limit <= 0 || !TwoWayPairReady())
            {
                return true;
            }

            _syncCancellationTokenSource = new CancellationTokenSource();
            SyncPreview? preview = null;

            try
            {
                IsSyncing = true;
                StatusIndicatorBrush = ColorScanning;
                StatusMessage = LocalizationManager.Instance["CheckingTwoWayDeletes"];
                CurrentFile = LocalizationManager.Instance["CheckingTwoWayDeletes"];

                preview = await _rcloneService.PreviewSync(
                    sourceRemote, sourcePath, targetRemote, targetPath, SyncType.TwoWay,
                    new Progress<SyncProgress>(_ => { }),
                    _syncCancellationTokenSource.Token);
            }
            catch (OperationCanceledException)
            {
                StatusMessage = LocalizationManager.Instance["SyncCancelled"];
                StatusIndicatorBrush = ColorSkip;
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not count what the two way sync would delete; the run goes ahead");
                return true;
            }
            finally
            {
                IsSyncing = false;
                CurrentFile = string.Empty;
                _syncCancellationTokenSource?.Dispose();
                _syncCancellationTokenSource = null!;
            }

            if (preview.Removals <= limit)
            {
                return true;
            }

            StatusMessage = string.Format(
                LocalizationManager.Instance["PreviewOverDeleteLimitTwoWay"], preview.Removals, limit);
            StatusIndicatorBrush = ColorSkip;
            ShowPreview(preview, SyncType.TwoWay, question: null);
            return false;
        }

        /// <summary>
        /// How many files were left alone because the copy at the destination was newer.
        ///
        /// rclone says so once per file, and only in its fullest output, which is what a sync
        /// started from the window asks for. Without this the setting worked in silence and
        /// people had no way to tell it had done anything.
        /// </summary>
        private static int CountFilesKeptAsNewer(string log)
        {
            if (string.IsNullOrEmpty(log))
            {
                return 0;
            }

            var count = 0;
            var at = 0;

            while (true)
            {
                at = log.IndexOf(
                    "Destination is newer than source", at, StringComparison.OrdinalIgnoreCase);

                if (at < 0)
                {
                    return count;
                }

                count++;
                at += 1;
            }
        }

        // Set while a run is being stopped in order to be carried on later, which is the only
        // thing that tells a pause from a cancellation once rclone has stopped.
        private bool _pausing;

        // Which run was paused. Pressing sync after changing the source, the destination or the
        // mode is a new run and must be treated as one, however the screen still looks; without
        // this it would inherit the answer given to the question a mirror asks.
        private string? _pausedRun;

        private string RunSignature() =>
            $"{SelectedSourceRemote} | {SourcePath} | {SelectedTargetRemote} | {TargetPath} | {SelectedSyncMode?.Value}";

        /// <summary>
        /// Stops the run in a way that can be picked up again. rclone is stopped rather than held:
        /// when it starts again it skips the files that already arrived, so what was transferred
        /// is not transferred twice.
        /// </summary>
        [RelayCommand]
        private void PauseSync()
        {
            if (!CanPause)
            {
                return;
            }

            _pausing = true;
            _pausedRun = RunSignature();
            StatusMessage = LocalizationManager.Instance["SyncPausing"];
            _syncCancellationTokenSource?.Cancel();
        }

        /// <summary>Carries on with a run that was paused.</summary>
        [RelayCommand]
        private Task ResumeSync() => SyncAsync();

        // Concurrent executions allowed on purpose. While a sync runs this same button reads
        // "Cancel", and the second press is what stops it; by default the toolkit disables a
        // command until its first execution finishes, so "Cancel" was greyed out for the whole
        // of every sync, and a two way sync, which has no pause button, could not be stopped
        // from the window at all.
        [RelayCommand(AllowConcurrentExecutions = true)]
        private async Task SyncAsync()
        {
            if (IsSyncing)
            {
                if (DateTime.UtcNow - _runStartedUtc < CancelGrace)
                {
                    return;
                }

                _pausing = false;
                _syncCancellationTokenSource?.Cancel();
                return;
            }
            if (!IsValid)
            {
                StatusMessage = LocalizationManager.Instance["InvalidSourceTarget"];
                StatusIndicatorBrush = ColorDelete;
                return;
            }

            // Until it is known to have started, a run counts as not started: a question before
            // it, answered no, ends it here as much as anything does.
            _lastRunOutcome = RunOutcome.Declined;

            // Whether this is the same run being picked up again. Read once and then cleared, so
            // that a run stopped and carried on and stopped again behaves the same way each time.
            var carryingOn = IsPaused && string.Equals(_pausedRun, RunSignature(), StringComparison.Ordinal);
            IsPaused = false;
            _pausedRun = null;
            _pausing = false;

            // What this run is about, taken once. Everything done after the transfer, the
            // history entry, tidying kept files, noting a two way pair and offering conflicts,
            // belongs to these places, not to whatever the screen shows by the time it ends.
            var sourceRemote = SelectedSourceRemote;
            var sourcePath = SourcePath;
            var targetRemote = SelectedTargetRemote;
            var targetPath = TargetPath;
            var mode = SelectedSyncMode;
            var syncType = mode.Value;
            var twoWayPair = AppSettings.TwoWayPair(sourceRemote, sourcePath, targetRemote, targetPath);

            // rsync, when chosen for this sync or needed for an rsync server. A snapshot run makes a
            // new folder each time and deletes nothing, so the questions about deleting are not for it.
            var viaRsync = UsesRsync;
            var snapshots = viaRsync && ShowSnapshotChoice && MakeSnapshots;

            // A copy with rclone into a new dated folder: a full copy, or the changes since it.
            var dated = UsesRcloneDatedFolders;

            if (viaRsync && syncType == SyncType.TwoWay)
            {
                StatusMessage = LocalizationManager.Instance["RsyncNoTwoWay"];
                StatusIndicatorBrush = ColorSkip;
                return;
            }

            if (viaRsync && !await EnsureRsyncReadyAsync())
            {
                return;
            }

            // Mirroring is the one mode that removes files at the destination, and the person
            // starting it usually has no idea how many. Finding out first costs a trial run,
            // which changes nothing, and turns the one mistake that actually loses files into
            // a question with a number in it.
            //
            // Not asked again when carrying on with a run that was paused: the question was
            // answered when it started, and the files it named are already gone.
            // Nor when the user has just looked over this very sync in its preview and chose
            // "Sync now" there: the list they saw is the answer to the question.
            var approved = string.Equals(_approvedByPreview, RunSignature(), StringComparison.Ordinal);
            _approvedByPreview = null;

            if (!carryingOn &&
                !approved &&
                !snapshots &&
                syncType == SyncType.Mirror &&
                !await ConfirmMirrorAsync())
            {
                return;
            }

            // A mirror into the whole of a location or a drive, or a two way sync with either side
            // one, is confirmed by typing its name: a click is given without reading. A run being
            // carried on was confirmed when it started.
            var rootConfirmed = carryingOn;
            if (!carryingOn && !snapshots && RcloneService.CoversWholePlace(syncType, sourceRemote, sourcePath, targetRemote, targetPath))
            {
                if (!ConfirmWholePlace(syncType, sourceRemote, sourcePath, targetRemote, targetPath))
                {
                    StatusMessage = LocalizationManager.Instance["SyncCancelled"];
                    StatusIndicatorBrush = ColorSkip;
                    return;
                }

                rootConfirmed = true;
            }

            // A two way sync is held to the limit on deletions too. rclone's own safeguard for it
            // is a share of all files, half by default, so a count is had from a trial run first.
            // Not when the preview just shown was within the limit, which is what "Sync now" there means.
            if (syncType == SyncType.TwoWay && !approved &&
                !await TwoWayWithinDeleteLimitAsync(sourceRemote, sourcePath, targetRemote, targetPath))
            {
                return;
            }

            // Files a two way sync kept both versions of. Offered once the sync has ended and
            // the window is back to normal, rather than while it still shows a sync running.
            IReadOnlyList<TwoWayConflict>? conflictsFound = null;

            // Where the files actually went: the destination, or a new dated folder in it.
            var runTargetPath = targetPath;

            // For the record of runs, which the statistics and the weekly report are made from.
            var runStartedUtc = DateTime.UtcNow;
            string? runLog = null;

            try
            {
                IsSyncing = true;
                IsTransferring = true;
                StatusMessage = LocalizationManager.Instance["StartingSync"];
                ProgressValue = 0;
                ProgressPercentage = string.Format(LocalizationManager.Instance["ProgressPercentage"], "0");
                CurrentSpeed = LocalizationManager.Instance["ZeroSpeed"];
                RemainingTime = LocalizationManager.Instance["CalculatingProgress"];
                CurrentFile = LocalizationManager.Instance["PreparingToSync"];
                CurrentSyncOperation = LocalizationManager.Instance["SyncInitializing"];
                StatusIndicatorBrush = ColorScanning;
                _lastReportedProgress = 0;

                _syncCancellationTokenSource = new CancellationTokenSource();
                var progress = new Progress<SyncProgress>(OnSyncProgress);

                string syncLog;

                if (viaRsync)
                {
                    // rsync, held to the same guards: the deletion limit, the whole of a place
                    // confirmed by typing, kept copies, and the list of what it deleted.
                    syncLog = await RsyncSync.RunAsync(
                        _rcloneService,
                        RsyncJobFor(sourceRemote, sourcePath, targetRemote, targetPath, syncType),
                        progress,
                        _syncCancellationTokenSource.Token,
                        rootConfirmed,
                        DeletionJob.ForSync(syncType));
                }
                else if (dated)
                {
                    // Into a folder no run has written before, so nothing there is replaced or
                    // deleted; a changes folder leaves out what the full copy already has.
                    // A paused run carries on into the folder it started, not into a new one.
                    var plan = carryingOn && _datedPlanInProgress != null
                        ? _datedPlanInProgress
                        : await RcloneIncremental.DecideAsync(
                            _rcloneService, targetRemote, targetPath, DateTime.Now, AppSettings.Load().IncrementalFullEveryDays);
                    _datedPlanInProgress = plan;
                    runTargetPath = RcloneIncremental.Join(targetPath, plan.Folder);
                    CurrentSyncOperation = string.Format(
                        LocalizationManager.Instance[plan.IsFull ? "DatedRunFull" : "DatedRunChanges"],
                        plan.Folder,
                        plan.CompareWith ?? string.Empty);

                    syncLog = await _rcloneService.SyncDirectories(
                        sourceRemote,
                        sourcePath,
                        targetRemote,
                        runTargetPath,
                        syncType,
                        progress,
                        _syncCancellationTokenSource.Token,
                        rootConfirmed: rootConfirmed,
                        extraArguments: RcloneIncremental.CompareArguments(targetRemote, targetPath, plan));
                }
                else
                {
                    try
                    {
                        syncLog = await _rcloneService.SyncDirectories(
                            sourceRemote,
                            sourcePath,
                            targetRemote,
                            targetPath,
                            syncType,
                            progress,
                            _syncCancellationTokenSource.Token,
                            rootConfirmed: rootConfirmed);
                    }
                    catch (Exception ex) when (
                        syncType == SyncType.TwoWay &&
                        RcloneService.NeedsTwoWayFirstRun(ex.Message))
                    {
                        // Whatever was known about this pair no longer holds.
                        SetTwoWayPairReady(twoWayPair, false);

                        // These two places have never been synced both ways together, so rclone
                        // has no record of how they looked last time and cannot tell a new file
                        // from a deleted one. The first run has to make them match, which means
                        // deciding what "match" means, so it is put to the user rather than
                        // assumed. Nothing has been changed at this point.
                        var answer = ThemedMessageBox.Show(
                            string.Format(
                                LocalizationManager.Instance["TwoWayFirstRunQuestion"],
                                sourceRemote,
                                targetRemote),
                            LocalizationManager.Instance["TwoWayFirstRunTitle"],
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning);

                        if (answer != MessageBoxResult.Yes)
                        {
                            StatusMessage = LocalizationManager.Instance["SyncCancelled"];
                            StatusIndicatorBrush = ColorSkip;
                            return;
                        }

                        syncLog = await _rcloneService.SyncDirectories(
                            sourceRemote,
                            sourcePath,
                            targetRemote,
                            targetPath,
                            syncType,
                            progress,
                            _syncCancellationTokenSource.Token,
                            dryRun: false,
                            twoWayFirstRun: true,
                            rootConfirmed: rootConfirmed);
                    }
                    catch (Exception ex) when (
                        syncType == SyncType.TwoWay &&
                        RcloneService.TwoWayAllChanged(ex.Message))
                    {
                        // rclone stops when every file on one side changed, which is how a wrong
                        // folder or a damaged drive tends to look. It can also just be a small
                        // folder where everything was edited, so the user decides. Nothing has
                        // been changed at this point.
                        if (ThemedMessageBox.Show(
                                LocalizationManager.Instance["TwoWayAllChangedQuestion"],
                                LocalizationManager.Instance["TwoWayAllChangedTitle"],
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Warning) != MessageBoxResult.Yes)
                        {
                            StatusMessage = LocalizationManager.Instance["SyncCancelled"];
                            StatusIndicatorBrush = ColorSkip;
                            return;
                        }

                        syncLog = await _rcloneService.SyncDirectories(
                            sourceRemote,
                            sourcePath,
                            targetRemote,
                            targetPath,
                            syncType,
                            progress,
                            _syncCancellationTokenSource.Token,
                            dryRun: false,
                            twoWayFirstRun: false,
                            twoWayForce: true,
                            rootConfirmed: rootConfirmed);
                    }
                }

                if (syncType == SyncType.TwoWay)
                {
                    // Finished, so rclone now has a record of both sides and a schedule can
                    // carry on from here.
                    SetTwoWayPairReady(twoWayPair, true);
                }

                _lastRunOutcome = RunOutcome.Succeeded;
                runLog = syncLog;

                var historyItem = new SyncHistoryItem
                {
                    Timestamp = DateTime.Now,
                    Description = string.Format(
                        LocalizationManager.Instance["HistorySynced"],
                        $"{sourceRemote}:{sourcePath}",
                        $"{targetRemote}:{runTargetPath}",
                        RunName(mode.DisplayName, viaRsync, snapshots)),
                    Log = syncLog,

                    // Kept because a move cannot be told from a replacement by reading the log
                    // alone: both appear as a file arriving where one was taken away.
                    Mode = syncType.ToString()
                };
                SyncHistory.Insert(0, historyItem);
                while (SyncHistory.Count > 7)
                {
                    SyncHistory.RemoveAt(SyncHistory.Count - 1);
                }
                SaveHistory();
                RefreshLastSyncSummary();

                // The sync may have added a folder of kept files; older ones beyond the
                // retention setting go now. Not awaited: the result is on screen already, and
                // the tidying reports only to the log.
                _ = _rcloneService.PruneKeptFiles(targetRemote);

                // A two way sync keeps files on its source side too.
                if (syncType == SyncType.TwoWay && !string.Equals(sourceRemote, targetRemote, StringComparison.Ordinal))
                {
                    _ = _rcloneService.PruneKeptFiles(sourceRemote);
                }

                ProgressValue = 100;
                ProgressPercentage = string.Format(LocalizationManager.Instance["ProgressPercentage"], "100");
                CurrentFile = LocalizationManager.Instance["SyncCompleted"];

                // "Never overwrite newer" used to act in silence. If it held anything back,
                // the result says so, because a file that did not arrive is exactly the sort
                // of thing people notice later and mistrust the program for.
                var keptAsNewer = CountFilesKeptAsNewer(syncLog);

                // What the run actually did to files, out of rclone's own account of it. Files
                // it left alone are not changes, so they stay out of this count; the one case
                // worth naming, a newer copy held back, has its own wording below.
                var changed = SyncChanges
                    .Parse(syncLog, syncType == SyncType.Move)
                    .Where(change => change.Kind != SyncChangeKind.KeptNewer)
                    .ToList();

                if (keptAsNewer > 0)
                {
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["SyncCompletedKeptNewer"], keptAsNewer);
                }
                else if (changed.Count > 0)
                {
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["SyncCompletedChanges"],
                        SyncChanges.Summarise(changed));
                }
                else
                {
                    // Saying so plainly heads off the usual worry that nothing happened because
                    // something went wrong.
                    StatusMessage = LocalizationManager.Instance["SyncCompletedNothing"];
                }

                _notificationService.ShowSyncSucceeded(
                    $"{sourceRemote}:{sourcePath} -> {targetRemote}:{targetPath}");
                StatusIndicatorBrush = ColorCheck;

                if (syncType == SyncType.TwoWay)
                {
                    // Looked for over the whole of the first place, so conflicts left by a
                    // scheduled run, which had nobody to ask, are offered here as well.
                    try
                    {
                        conflictsFound = await _rcloneService.FindTwoWayConflicts(
                            sourceRemote, sourcePath, CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Could not look for files changed on both sides");
                    }

                    if (conflictsFound?.Count > 0)
                    {
                        StatusMessage = string.Format(
                            LocalizationManager.Instance["SyncCompletedWithConflicts"], conflictsFound.Count);
                        StatusIndicatorBrush = ColorSkip;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _lastRunOutcome = RunOutcome.Cancelled;

                // A pause stops rclone the same way cancelling does. What separates them is only
                // what happens next: a paused run stays on screen with a button to carry on.
                if (_pausing)
                {
                    _pausing = false;
                    IsPaused = true;
                    StatusMessage = LocalizationManager.Instance["SyncPaused"];
                    CurrentFile = LocalizationManager.Instance["SyncPaused"];
                }
                else
                {
                    StatusMessage = LocalizationManager.Instance["SyncCancelled"];
                }

                StatusIndicatorBrush = ColorSkip;
            }
            catch (RunLimitReachedException limit)
            {
                // Stopped at the amount of data or the time a run may take, as set. Not a
                // failure, and said as what it is: the rest follows with the next run.
                _lastRunOutcome = RunOutcome.Succeeded;
                _pausing = false;
                runLog = limit.Log;

                SyncHistory.Insert(0, new SyncHistoryItem
                {
                    Timestamp = DateTime.Now,
                    Description = string.Format(
                        LocalizationManager.Instance["HistoryStoppedAtLimit"],
                        $"{sourceRemote}:{sourcePath}",
                        $"{targetRemote}:{runTargetPath}",
                        RunName(mode.DisplayName, viaRsync, snapshots)),
                    Log = limit.Log,
                    Mode = syncType.ToString()
                });
                while (SyncHistory.Count > 7)
                {
                    SyncHistory.RemoveAt(SyncHistory.Count - 1);
                }

                SaveHistory();
                RefreshLastSyncSummary();
                _ = _rcloneService.PruneKeptFiles(targetRemote);

                // A two way sync keeps files on its source side too.
                if (syncType == SyncType.TwoWay && !string.Equals(sourceRemote, targetRemote, StringComparison.Ordinal))
                {
                    _ = _rcloneService.PruneKeptFiles(sourceRemote);
                }

                StatusMessage = LocalizationManager.Instance[limit.ByTime ? "SyncStoppedAtTimeLimit" : "SyncStoppedAtDataLimit"];
                CurrentFile = StatusMessage;
                StatusIndicatorBrush = ColorSkip;
            }
            catch (Exception ex)
            {
                _lastRunOutcome = RunOutcome.Failed;
                _pausing = false;
                _logger.LogError(ex, "Sync failed");
                var reason = ExplainSyncFailure(ex.Message);
                StatusMessage = string.Format(LocalizationManager.Instance["SyncFailed"], reason);
                _notificationService.ShowSyncFailed(reason);
                StatusIndicatorBrush = ColorDelete;
            }
            finally
            {
                IsTransferring = false;
                IsSyncing = false;
                CurrentSyncOperation = "";
                _syncCancellationTokenSource?.Dispose();
                _syncCancellationTokenSource = null;

                // Kept only for a run that is paused, to carry on into the same folder.
                if (!IsPaused)
                {
                    _datedPlanInProgress = null;
                }
            }

            NoteRunOnJobs(sourceRemote, sourcePath, targetRemote, targetPath, syncType);

            if (_lastRunOutcome != RunOutcome.Declined)
            {
                var outcome = _lastRunOutcome switch
                {
                    RunOutcome.Succeeded => RunRecord.Succeeded,
                    RunOutcome.Cancelled => RunRecord.Cancelled,
                    _ => RunRecord.Failed
                };

                var record = (Source: $"{sourceRemote}:{sourcePath}", Target: $"{targetRemote}:{runTargetPath}", Mode: syncType.ToString(), Log: runLog);
                _ = Task.Run(() => RunLedger.RecordRun(record.Source, record.Target, record.Mode, outcome, record.Log, runStartedUtc));
                RefreshHomeSoon();
            }

            if (conflictsFound?.Count > 0)
            {
                OfferConflicts(conflictsFound, sourceRemote, sourcePath, targetRemote, targetPath);
            }
        }

        private void OfferConflicts(
            IReadOnlyList<TwoWayConflict> conflicts,
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath)
        {
            try
            {
                var window = new ConflictWindow(
                    _rcloneService,
                    _loggerFactory?.CreateLogger<ConflictWindow>(),
                    sourceRemote,
                    sourcePath,
                    targetRemote,
                    targetPath,
                    conflicts)
                {
                    Owner = Application.Current?.MainWindow
                };

                if (window.ShowDialog() == true)
                {
                    StatusMessage = LocalizationManager.Instance["SyncCompletedSuccess"];
                    StatusIndicatorBrush = ColorCheck;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not show the files changed on both sides");
            }
        }

        [RelayCommand]
        private void OpenSyncHistoryItem(SyncHistoryItem historyItem)
        {
            if (historyItem == null || string.IsNullOrWhiteSpace(historyItem.Log))
            {
                ThemedMessageBox.Show(LocalizationManager.Instance["NoLogForSync"], LocalizationManager.Instance["SyncLogTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var logViewer = new LogViewerWindow(
                historyItem.Log,
                historyItem.Timestamp,
                string.Equals(historyItem.Mode, nameof(SyncType.Move), StringComparison.Ordinal));
            logViewer.Owner = Application.Current.MainWindow;
            logViewer.ShowDialog();
        }

        private void UpdateSyncModeDisplayNames()
        {
            if (AvailableSyncModes != null)
            {
                foreach (var mode in AvailableSyncModes)
                {
                    mode.UpdateLocalization();
                }
            }
        }

        private string TranslateLog(string rawLog)
        {
            if (string.IsNullOrWhiteSpace(rawLog))
                return "No details available.";

            string friendlyLog = rawLog;
            friendlyLog = friendlyLog.Replace("rclone", "File Sync Tool");
            friendlyLog = friendlyLog.Replace("sync", "Synchronization");
            friendlyLog = friendlyLog.Replace("copy", "Backup");
            friendlyLog = friendlyLog.Replace("move", "Move Files");
            friendlyLog = friendlyLog.Replace("CHECK", "Verification");
            friendlyLog = friendlyLog.Replace("COPY", "Copy");
            friendlyLog = friendlyLog.Replace("DELETE", "Delete");
            friendlyLog = friendlyLog.Replace("SKIP", "Skip");
            friendlyLog = friendlyLog.Replace("SCANNING", "Scanning for changes");
            friendlyLog = friendlyLog.Replace("COMPLETE", "Completed");
            return friendlyLog;
        }

        private async void LoadRemotesAsync()
        {
            try
            {
                var remotes = await _rcloneService.ListRemotes();
                AvailableRemotes.Clear();
                RemoteChoices.Clear();
                _remoteTypes.Clear();
                _localFolders.Clear();
                _localRoots.Clear();

                // The backend type of each location, so the chooser can show what kind of
                // place it is rather than only its name.
                try
                {
                    foreach (var detail in await _rcloneService.ListRemoteDetails())
                    {
                        _remoteTypes[detail.Name] = detail.Type;
                    }

                    foreach (var stored in await _rcloneService.GetAllRemoteConfigs())
                    {
                        if (RemoteDefinitions.IsLocalFolder(TypeOf(stored.Key), stored.Value))
                        {
                            _localFolders.Add(stored.Key);

                            if (stored.Value.TryGetValue("remote", out var root))
                            {
                                _localRoots[stored.Key] = root;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not read the kinds of the storage locations");
                }

                // The rsync servers the user added, under names no rclone location can have.
                var rsyncServers = RsyncServers.All();

                if ((remotes != null && remotes.Any()) || rsyncServers.Count > 0)
                {
                    foreach (var remote in remotes ?? Array.Empty<string>())
                    {
                        var name = remote.TrimEnd(':');
                        AvailableRemotes.Add(name);
                        RemoteChoices.Add(RemotePresentations.For(
                            name, TypeOf(name), _localFolders.Contains(name)));
                    }

                    foreach (var server in rsyncServers)
                    {
                        var name = RsyncServers.LocationName(server);
                        AvailableRemotes.Add(name);
                        RemoteChoices.Add(RemotePresentations.For(name, "rsyncd"));
                    }

                    // A location with a one-letter name, made outside DriveSync, is read by rclone as
                    // the drive of that letter. Nothing is ever done with it; said here rather than
                    // only when something is refused.
                    var driveLike = AvailableRemotes.FirstOrDefault(RcloneGuard.IsDriveLetterName);
                    if (driveLike != null)
                    {
                        StatusMessage = string.Format(
                            LocalizationManager.Instance["OneLetterRemoteWarning"], driveLike, driveLike.ToUpperInvariant());
                        StatusIndicatorBrush = ColorSkip;
                    }

                    OnPropertyChanged(nameof(SourceLook));
                    OnPropertyChanged(nameof(TargetLook));
                    OnPropertyChanged(nameof(HasNoStorage));

                    // Which of the chosen places are on this computer is only known once the
                    // config has been read, which happens after they were first chosen.
                    OnPropertyChanged(nameof(IsSourceLocal));
                    OnPropertyChanged(nameof(IsTargetLocal));

                    // Whether the two chosen places overlap can depend on where the folders of
                    // this computer are, which is known only now.
                    OnPropertyChanged(nameof(IsSamePlace));
                    OnPropertyChanged(nameof(IsValid));
                    OnPropertyChanged(nameof(SyncSummary));
                    OnPropertyChanged(nameof(CanStartRun));
                    OnPropertyChanged(nameof(CanUseSyncButton));

                    ForgetMissingChoices();

                    if (!_lastJobRestored)
                    {
                        _lastJobRestored = true;
                        RestoreLastJob();
                    }

                    // Which jobs' folders are on this computer is known only now.
                    RefreshWatching();

                    // A folder handed over from Explorer before the locations were known, or
                    // waiting for the location just added for it.
                    _remotesKnown = true;
                    ApplyExplorerFolder();

                    // Not awaited: the list can be used the moment it is on screen, and the
                    // sizes fill themselves in as each provider answers.
                    _ = LoadChoiceSpacesAsync(RemoteChoices.ToList(), ++_spaceRound);

                    StatusMessage = string.Format(
                        LocalizationManager.Instance["RemotesLoadedMessage"],
                        AvailableRemotes.Count
                    );

                    StatusIndicatorBrush = ColorCheck;

                    // A job asked for from a shortcut before the locations were known.
                    ApplyCommandLineJobs();
                }
                else
                {
                    StatusMessage = LocalizationManager.Instance["NoRemotesFound"];
                    StatusIndicatorBrush = ColorDelete;
                    OnPropertyChanged(nameof(HasNoStorage));

                    // Every location has been removed, the chosen ones with them.
                    ForgetMissingChoices();

                    _localRoots.Clear();
                    RefreshWatching();

                    // A folder from Explorer with nothing set up yet: its drive is offered.
                    _remotesKnown = true;
                    ApplyExplorerFolder();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load remotes");

                // Whatever reached the list before the failure is still usable, so report
                // what is actually there rather than implying that nothing loaded at all.
                if (AvailableRemotes.Count > 0)
                {
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["RemotesLoadedMessage"],
                        AvailableRemotes.Count);
                    StatusIndicatorBrush = ColorCheck;
                }
                else
                {
                    StatusMessage = LocalizationManager.Instance["RemotesLoadError"];
                    StatusIndicatorBrush = ColorDelete;
                }
            }
        }

        /// <summary>
        /// Lets go of a source or destination that is no longer configured, typically one
        /// just removed in the storage window. The tile used to go on offering it, and the next
        /// sync failed on a location that did not exist.
        /// </summary>
        private void ForgetMissingChoices()
        {
            // A run in progress keeps its places; rclone read them when it started.
            if (IsSyncing)
            {
                return;
            }

            bool Missing(string remote) =>
                !string.IsNullOrWhiteSpace(remote) &&
                !AvailableRemotes.Contains(remote, StringComparer.OrdinalIgnoreCase);

            if (Missing(SelectedSourceRemote))
            {
                SelectedSourceRemote = string.Empty;
                SourcePath = string.Empty;
                SourceSpaceSummary = string.Empty;
                IsSourceSpaceLoading = false;
            }

            if (Missing(SelectedTargetRemote))
            {
                SelectedTargetRemote = string.Empty;
                TargetPath = string.Empty;
                TargetSpaceSummary = string.Empty;
                TargetSpaceText = string.Empty;
                IsTargetSpaceLoading = false;
            }
        }

        /// <summary>The source and destination last chosen, kept between runs of the application.</summary>
        private sealed class LastJob
        {
            public string? SourceRemote { get; set; }
            public string? SourcePath { get; set; }
            public string? TargetRemote { get; set; }
            public string? TargetPath { get; set; }
            public bool UseRsync { get; set; }
            public bool Snapshots { get; set; }
        }

        partial void OnUseRsyncChanged(bool value) => RememberJob();

        partial void OnMakeSnapshotsChanged(bool value) => RememberJob();

        private static string LastJobFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "last-job.json");

        // Brought back once, when the list of locations is first known.
        private bool _lastJobRestored;

        /// <summary>
        /// Writes down what is chosen now, so the next start opens on the same job instead of
        /// asking for the source, the destination and both folders all over again.
        /// </summary>
        private void RememberJob()
        {
            try
            {
                var directory = Path.GetDirectoryName(LastJobFilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(LastJobFilePath, JsonSerializer.Serialize(new LastJob
                {
                    SourceRemote = SelectedSourceRemote,
                    SourcePath = SourcePath,
                    TargetRemote = SelectedTargetRemote,
                    TargetPath = TargetPath,
                    UseRsync = UseRsync,
                    Snapshots = MakeSnapshots
                }));
            }
            catch (Exception ex)
            {
                // A convenience only; the choice on screen is unaffected.
                _logger.LogDebug(ex, "Could not keep the chosen places for next time");
            }
        }

        /// <summary>
        /// Puts back the source and destination chosen last time, each only if that location
        /// is still configured and nothing has been chosen on that side yet. The mode is not
        /// brought back: that is what the default mode in the settings is for.
        /// </summary>
        private void RestoreLastJob()
        {
            LastJob? job;

            try
            {
                if (!File.Exists(LastJobFilePath))
                {
                    return;
                }

                job = JsonSerializer.Deserialize<LastJob>(File.ReadAllText(LastJobFilePath));
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not read the places chosen last time");
                return;
            }

            if (job == null)
            {
                return;
            }

            string? Configured(string? remote) =>
                string.IsNullOrWhiteSpace(remote)
                    ? null
                    : AvailableRemotes.FirstOrDefault(r => string.Equals(r, remote, StringComparison.OrdinalIgnoreCase));

            var source = Configured(job.SourceRemote);
            if (source != null && !HasSource)
            {
                SelectedSourceRemote = source;
                SourcePath = job.SourcePath ?? string.Empty;
                _ = RefreshSpaceAsync(source, forSource: true);
            }

            var target = Configured(job.TargetRemote);
            if (target != null && !HasTarget)
            {
                SelectedTargetRemote = target;
                TargetPath = job.TargetPath ?? string.Empty;
                _ = RefreshSpaceAsync(target, forSource: false);
            }

            UseRsync = job.UseRsync;
            MakeSnapshots = job.Snapshots;
        }

        /// <summary>
        /// Asked before the application closes for good. True when nothing is running, or when
        /// the user agrees to stop what is; the run is then stopped at once.
        ///
        /// Closing used to leave rclone running with no window: a mirror went on deleting at the
        /// destination with nothing on screen to say so and nothing left to stop it.
        /// </summary>
        public bool ConfirmStopBeforeExit()
        {
            if (_stoppingForExit)
            {
                return true;
            }

            // Files saved into a location opened as a folder or shared, that rclone has not
            // uploaded yet. Quitting leaves them on this computer until that location is next
            // opened or shared, so it is asked, not assumed. Asked before the sync question,
            // since saying no here should leave a running sync alone.
            var uploads = LiveLocations.PendingUploadsNow(TimeSpan.FromSeconds(2));

            if (uploads > 0)
            {
                var keepGoing = ThemedMessageBox.Show(
                    string.Format(LocalizationManager.Instance["ExitWithUploadsQuestion"], uploads),
                    LocalizationManager.Instance["ExitWhileSyncingTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (keepGoing != MessageBoxResult.Yes)
                {
                    return false;
                }

                // Agreed; the window closing after the tray's Quit must not ask again.
                _stoppingForExit = true;
            }

            if (!IsSyncing)
            {
                return true;
            }

            var answer = ThemedMessageBox.Show(
                LocalizationManager.Instance["ExitWhileSyncingQuestion"],
                LocalizationManager.Instance["ExitWhileSyncingTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (answer != MessageBoxResult.Yes)
            {
                // Not closing after all, so a later attempt asks both questions afresh.
                _stoppingForExit = false;
                return false;
            }

            StopForExit();
            return true;
        }

        // Set once the user has agreed to stop for closing, so the question is not asked twice
        // on the way out: once by the tray's Quit and again as the window closes.
        private bool _stoppingForExit;

        /// <summary>
        /// Stops whatever is running, without asking, as the application ends. Cancelling ends
        /// rclone there and then: the sync registers its process to be killed on cancellation,
        /// and that happens on this thread, before the application has gone.
        /// </summary>
        public void StopForExit()
        {
            _stoppingForExit = true;
            _pausing = false;

            StopWatching();

            try
            {
                _syncCancellationTokenSource?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The run finished in the meantime; there is nothing left to stop.
            }
        }

        private string CurrentTwoWayPair() =>
            AppSettings.TwoWayPair(SelectedSourceRemote, SourcePath, SelectedTargetRemote, TargetPath);

        private bool TwoWayPairReady()
        {
            try
            {
                return AppSettings.Load().TwoWayBaselines.Contains(CurrentTwoWayPair());
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Writes down, or forgets, that a pair has a two way baseline.</summary>
        private void SetTwoWayPairReady(string pair, bool ready)
        {
            try
            {
                if (AppSettings.Load().TwoWayBaselines.Contains(pair) == ready)
                {
                    return;
                }

                // Changed on the settings as they are on disk at that moment, so nothing saved
                // meanwhile is put back.
                AppSettings.Update(settings =>
                {
                    if (ready && !settings.TwoWayBaselines.Contains(pair))
                    {
                        settings.TwoWayBaselines.Add(pair);
                    }
                    else if (!ready)
                    {
                        settings.TwoWayBaselines.Remove(pair);
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not note the two way state of {Pair}", pair);
            }
        }

        [RelayCommand]
        private void ScheduleSync()
        {
            if (SelectedSyncMode == null)
            {
                return;
            }

            // A two way sync has to be run once with someone watching, because its first run
            // for a pair of places asks a question only a person can answer. Until that has
            // happened there is nothing for an unattended run to build on, so it is refused
            // rather than offered and failing at three in the morning. After it, a schedule
            // simply carries on from there.
            if (SelectedSyncMode?.Value == SyncType.TwoWay && !TwoWayPairReady())
            {
                ThemedMessageBox.Show(
                    LocalizationManager.Instance["TwoWayNotSchedulable"],
                    LocalizationManager.Instance["ScheduleSyncTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var scheduleWindow = new ScheduledSyncWindow(
                SelectedSourceRemote,
                SourcePath,
                SelectedTargetRemote,
                TargetPath,
                SelectedSyncMode.Value
            );
            if (Application.Current?.MainWindow != null)
            {
                scheduleWindow.Owner = Application.Current.MainWindow;
            }

            // The program and the dated folders as chosen on screen, so the schedule does what the
            // sync it was made from does; it used to start as a plain copy with rclone.
            scheduleWindow.PresetEngine(UsesRsync, ShowSnapshotChoice && MakeSnapshots);

            scheduleWindow.ShowDialog();
        }

        /// <summary>
        /// Opens the storage location manager, so remotes can be added, tested, signed into
        /// again and removed without ever touching an rclone command line.
        /// </summary>
        [RelayCommand]
        private void OpenRemoteManager()
        {
            var logger = _loggerFactory.CreateLogger<RemoteManagerWindow>();
            var window = new RemoteManagerWindow(_rcloneService, logger);

            if (Application.Current?.MainWindow != null)
            {
                window.Owner = Application.Current.MainWindow;
            }

            window.ShowDialog();

            // Remotes may have been added or removed while it was open.
            LoadRemotesAsync();
        }

        /// <summary>
        /// Opens the list of schedules this app has already created, so they can be run,
        /// paused or removed without going to the Windows Task Scheduler.
        /// </summary>
        /// <summary>Everything DriveSync deleted or set aside, newest first.</summary>
        [RelayCommand]
        private void OpenDeletionLog()
        {
            var window = new DeletionLogWindow();

            if (Application.Current?.MainWindow != null)
            {
                window.Owner = Application.Current.MainWindow;
            }

            window.ShowDialog();
        }

        /// <summary>
        /// Opens the window that brings back files a sync replaced or removed.
        /// </summary>
        [RelayCommand]
        private void OpenRestore()
        {
            var window = new RestoreWindow(
                _rcloneService,
                _loggerFactory?.CreateLogger<RestoreWindow>(),
                _loggerFactory,
                _previewCache);

            if (Application.Current?.MainWindow != null)
            {
                window.Owner = Application.Current.MainWindow;
            }

            window.ShowDialog();
        }

        [RelayCommand]
        private void OpenScheduledTasks()
        {
            var window = new ScheduledTasksWindow();

            if (Application.Current?.MainWindow != null)
            {
                window.Owner = Application.Current.MainWindow;
            }

            window.ShowDialog();
        }

        private void OnSyncProgress(SyncProgress progress)
        {
            // Once a second, with the figures: what limit holds the run back now.
            RefreshSpeedLimitNow();

            if (!Application.Current.Dispatcher.CheckAccess())
            {
                Application.Current.Dispatcher.Invoke(() => OnSyncProgress(progress));
                return;
            }

            try
            {
                var now = DateTime.Now;
                bool shouldUpdate = _lastReportedProgress == 0 ||
                                    progress.PercentComplete == 100 ||
                                    (now - _lastProgressUpdateTime).TotalMilliseconds >= MINIMUM_UPDATE_INTERVAL_MS ||
                                    Math.Abs(progress.PercentComplete - _lastReportedProgress) >= 0.1 ||
                                    progress.CurrentOperation != CurrentSyncOperation;

                if (shouldUpdate)
                {
                    // The operation as the engine says it, already in the language showing. It
                    // used to be matched against "COPY", "DELETE" and the like, which no engine
                    // says, so every run read "Scanning for changes" whatever it was doing; and
                    // since that never equalled what the engine said, the check above always
                    // found it changed.
                    CurrentSyncOperation = string.IsNullOrWhiteSpace(progress.CurrentOperation)
                        ? LocalizationManager.Instance["ScanningForChanges"]
                        : progress.CurrentOperation;

                    ProgressLine.TryRead(progress.CurrentFile, out var kind, out _, out _, out _);

                    StatusIndicatorBrush = progress.IsScanning ? ColorScanning : kind switch
                    {
                        ProgressLine.Copy or ProgressLine.Move => ColorCopy,
                        ProgressLine.Delete => ColorDelete,
                        ProgressLine.Skip => ColorSkip,
                        _ => ColorCheck
                    };

                    if (!string.IsNullOrWhiteSpace(progress.CurrentFile))
                    {
                        CurrentFile = progress.CurrentFile;

                        // In words, "Copying files: photos/a.jpg": the status bar used to show
                        // the line itself, braces and all, after "Scanning for changes".
                        StatusMessage = ProgressLine.Describe(CurrentFile);
                    }

                    if (progress.PercentComplete >= 0 && progress.PercentComplete <= 100)
                    {
                        ProgressValue = progress.PercentComplete;
                        ProgressPercentage = string.Format(
                            LocalizationManager.Instance["PercentComplete"],
                            progress.PercentComplete.ToString("F1")
                        );
                        _lastReportedProgress = progress.PercentComplete;
                        _lastProgressUpdateTime = now;
                    }

                    CurrentSpeed = !string.IsNullOrWhiteSpace(progress.Speed)
                        ? progress.Speed
                        : LocalizationManager.Instance["ZeroSpeed"];

                    // Add color properties
                    CurrentSpeedColor = progress.SpeedColor;
                    CurrentETAColor = progress.ETAColor;
                    CurrentFileColor = progress.FileColor;
                    CurrentDateColor = progress.DateColor;

                    // New code - use the raw time value without the wrapper
                    RemainingTime = !string.IsNullOrWhiteSpace(progress.TimeRemaining)
                        ? progress.TimeRemaining
                        : LocalizationManager.Instance["CalculatingTime"];
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating sync progress");
            }
        }

        public void ApplyTheme(string themeName)
        {
            var settings = AppSettings.Load();
            var appResources = Application.Current.Resources.MergedDictionaries;

            _logger.LogInformation($"ApplyTheme called with themeName: {themeName}");
            _logger.LogInformation($"Current settings - UseSystemTheme: {settings.UseSystemTheme}, Theme: {settings.Theme}");

            // Important: Do not detect system theme if a specific theme is requested
            string effectiveTheme = themeName;

            _logger.LogInformation($"Effective theme to be applied: {effectiveTheme}");

            // Remove existing theme dictionaries
            var existingThemes = appResources
                .Where(d => d.Source != null &&
                    (d.Source.ToString().Contains("LightTheme.xaml") ||
                     d.Source.ToString().Contains("DarkTheme.xaml")))
                .ToList();

            foreach (var theme in existingThemes)
            {
                _logger.LogInformation($"Removing theme: {theme.Source}");
                appResources.Remove(theme);
            }

            bool isDarkTheme =
                effectiveTheme.Equals("Dark", StringComparison.OrdinalIgnoreCase) ||
                effectiveTheme.Equals("Sötét", StringComparison.OrdinalIgnoreCase);

            string themePath;
            if (isDarkTheme)
            {
                themePath = "pack://application:,,,/Themes/DarkTheme.xaml";
            }
            else
            {
                themePath = "pack://application:,,,/Themes/LightTheme.xaml";
            }

            try
            {
                var newTheme = new ResourceDictionary
                {
                    Source = new Uri(themePath, UriKind.Absolute)
                };

                _logger.LogInformation($"Loading theme from: {themePath}");

                appResources.Add(newTheme);

                // Windows 11's Fluent colours and controls, light or dark with the rest, and Mica
                // behind every window drawn in the matching shade.
                try
                {
                    Wpf.Ui.Appearance.ApplicationThemeManager.Apply(
                        isDarkTheme ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light,
                        Wpf.Ui.Controls.WindowBackdropType.Mica,
                        updateAccent: false);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not switch the Fluent controls to the {Theme} theme", effectiveTheme);
                }

                // After the theme is in place, take the accent from Windows so the
                // application matches the colour the user chose for the system.
                SystemAppearance.ApplyAccent(isDarkTheme);
                FluentResources.Prepare();

                // Only update settings if not using system theme
                if (!settings.UseSystemTheme && !string.Equals(settings.Theme, effectiveTheme, StringComparison.Ordinal))
                {
                    AppSettings.Update(fresh => fresh.Theme = effectiveTheme);
                    _logger.LogInformation($"Saved theme settings - Theme: {effectiveTheme}, UseSystemTheme: false");
                }

                _logger.LogInformation($"Successfully applied {effectiveTheme} theme");
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error applying {effectiveTheme} theme: {ex.Message}");
            }
        }

        // SyncHistoryItem class for tracking sync operations
        public class SyncHistoryItem
        {
            public DateTime Timestamp { get; set; }
            public string Description { get; set; }
            public string Log { get; set; }

            /// <summary>
            /// Which kind of sync this was, as the name of a <see cref="SyncType"/>. Empty on
            /// entries written by earlier versions, which is read as "not a move".
            /// </summary>
            public string Mode { get; set; }
        }
    }
}