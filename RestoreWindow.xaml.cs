using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using DriveSync.WPF.ViewModels;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Views
{
    /// <summary>One day's worth of files that a sync replaced or removed.</summary>
    public partial class RestoreDay : ObservableObject
    {
        public RestoreDay(string day, string path)
        {
            Day = day;
            Path = path;
        }

        /// <summary>The dated folder's name, which is the day the files were set aside.</summary>
        public string Day { get; }

        /// <summary>Where those files sit on the storage location.</summary>
        public string Path { get; }

        [ObservableProperty]
        private string summary = string.Empty;
    }

    /// <summary>
    /// Brings back files that a sync overwrote or deleted.
    ///
    /// When "keep replaced files" is on, a mirror moves whatever it was about to destroy
    /// into a dated folder instead of losing it. That made mirroring recoverable in
    /// principle; this window is what makes it recoverable in practice, because a folder
    /// full of rescued files is no use if the only way back is to know it is there.
    /// </summary>
    public partial class RestoreWindow : ModernWindowBase, INotifyPropertyChanged
    {
        private readonly IRcloneService _rcloneService;
        private readonly ILogger<RestoreWindow>? _logger;
        private readonly ILoggerFactory? _loggerFactory;
        private readonly RemotePreviewCache? _previewCache;

        private string? _selectedRemote;
        private RestoreDay? _selectedDay;
        private string _statusMessage = string.Empty;
        private bool _isBusy;
        private bool _isEmpty;

        public RestoreWindow(
            IRcloneService rcloneService,
            ILogger<RestoreWindow>? logger = null,
            ILoggerFactory? loggerFactory = null,
            RemotePreviewCache? previewCache = null)
        {
            InitializeComponent();
            DataContext = this;

            _rcloneService = rcloneService;
            _logger = logger;
            _loggerFactory = loggerFactory;
            _previewCache = previewCache;

            Loaded += async (_, _) => await LoadRemotesAsync();
        }

        public ObservableCollection<string> Remotes { get; } = new ObservableCollection<string>();

        public ObservableCollection<RestoreDay> Days { get; } = new ObservableCollection<RestoreDay>();

        public string? SelectedRemote
        {
            get => _selectedRemote;
            set { _selectedRemote = value; OnPropertyChanged(); }
        }

        public RestoreDay? SelectedDay
        {
            get => _selectedDay;
            set { _selectedDay = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSelection)); }
        }

        public bool HasSelection => _selectedDay != null;

        public bool IsBusy
        {
            get => _isBusy;
            private set { _isBusy = value; OnPropertyChanged(); }
        }

        public bool IsEmpty
        {
            get => _isEmpty;
            private set { _isEmpty = value; OnPropertyChanged(); }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            private set { _statusMessage = value; OnPropertyChanged(); }
        }

        private async Task LoadRemotesAsync()
        {
            try
            {
                var remotes = await _rcloneService.ListRemotes();

                Remotes.Clear();
                foreach (var remote in remotes ?? Enumerable.Empty<string>())
                {
                    Remotes.Add(remote.TrimEnd(':'));
                }

                if (Remotes.Count > 0)
                {
                    SelectedRemote = Remotes[0];
                    await LoadDaysAsync();
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not list the storage locations");
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
        }

        private async void StorageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            await LoadDaysAsync();
        }

        /// <summary>
        /// Lists the dated folders kept on this location. A location that has never had a
        /// sync remove anything simply has no such folder, which is not an error.
        /// </summary>
        private async Task LoadDaysAsync()
        {
            Days.Clear();
            SelectedDay = null;
            IsEmpty = false;

            var remote = SelectedRemote;
            if (string.IsNullOrWhiteSpace(remote))
            {
                return;
            }

            IsBusy = true;
            StatusMessage = LocalizationManager.Instance["RestoreLooking"];

            try
            {
                var entries = await _rcloneService.ListEntries(
                    remote, RcloneService.ReplacedFolderName, false, CancellationToken.None);

                foreach (var entry in entries.Where(e => e.IsDir).OrderByDescending(e => e.Name))
                {
                    Days.Add(new RestoreDay(entry.Name, $"{RcloneService.ReplacedFolderName}/{entry.Name}"));
                }

                IsEmpty = Days.Count == 0;
                StatusMessage = Days.Count == 0
                    ? string.Empty
                    : string.Format(LocalizationManager.Instance["RestoreDaysFound"], Days.Count);

                _ = DescribeDaysAsync(Days.ToList(), remote);
            }
            catch (Exception ex)
            {
                // Nothing kept here yet: the folder only appears once a sync has set
                // something aside, so its absence is the ordinary case.
                _logger?.LogDebug(ex, "No replaced files kept on {Remote}", remote);
                IsEmpty = true;
                StatusMessage = string.Empty;
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>Counts what each day holds, in the background so the list appears at once.</summary>
        private async Task DescribeDaysAsync(List<RestoreDay> days, string remote)
        {
            foreach (var day in days)
            {
                try
                {
                    var usage = await _rcloneService.GetFolderUsage(remote, day.Path, CancellationToken.None);

                    var files = usage.Sum(u => u.Files);
                    var bytes = usage.Sum(u => u.Bytes);

                    day.Summary = string.Format(
                        LocalizationManager.Instance["RestoreDaySummary"], files, ByteSize.Format(bytes));
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "Could not measure {Path}", day.Path);
                }
            }
        }

        /// <summary>
        /// Copies a day's files back. Where they belong depends on what the sync was writing
        /// to at the time, which is not recorded, so the user chooses the folder. Copying
        /// rather than moving means a restore that goes to the wrong place changes nothing
        /// that cannot be undone by deleting what arrived.
        /// </summary>
        private async void RestoreButton_Click(object sender, RoutedEventArgs e)
        {
            var day = SelectedDay;
            var remote = SelectedRemote;

            if (day == null || string.IsNullOrWhiteSpace(remote))
            {
                return;
            }

            var chosen = ChooseDestination();
            if (chosen == null)
            {
                return;
            }

            var answer = ThemedMessageBox.Show(
                string.Format(
                    LocalizationManager.Instance["RestoreConfirm"],
                    day.Day, chosen.Value.Remote, chosen.Value.Path),
                LocalizationManager.Instance["RestoreTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            IsBusy = true;
            StatusMessage = LocalizationManager.Instance["RestoreRunning"];

            try
            {
                var progress = new Progress<SyncProgress>(_ => { });

                // Copy, never mirror: restoring must not remove anything already there.
                await _rcloneService.SyncDirectories(
                    remote,
                    day.Path,
                    chosen.Value.Remote,
                    chosen.Value.Path,
                    SyncType.Backup,
                    progress,
                    CancellationToken.None);

                StatusMessage = string.Format(LocalizationManager.Instance["RestoreDone"], day.Day);

                ThemedMessageBox.Show(
                    string.Format(LocalizationManager.Instance["RestoreDone"], day.Day),
                    LocalizationManager.Instance["RestoreTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not restore {Path}", day.Path);
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>Asks where the files should go, using the folder browser already in the app.</summary>
        private (string Remote, string Path)? ChooseDestination()
        {
            var remote = SelectedRemote;
            if (string.IsNullOrWhiteSpace(remote) || _loggerFactory == null || _previewCache == null)
            {
                return null;
            }

            var viewModel = new DirectoryBrowserViewModel(
                _rcloneService,
                _previewCache,
                _loggerFactory.CreateLogger<DirectoryBrowserViewModel>(),
                remote,
                false);

            var dialog = new DirectoryBrowserDialog(viewModel) { Owner = this };

            return dialog.ShowDialog() == true
                ? (remote, dialog.SelectedPath)
                : ((string, string)?)null;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
