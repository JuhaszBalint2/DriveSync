// Ported from the WPF app's ProviderHistoryWindow: the same reading and putting back.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using Microsoft.Extensions.Logging;

namespace DriveSync.WinUI.Views
{
    /// <summary>One deleted file, or one earlier version, as listed in the window.</summary>
    public partial class ProviderHistoryRow : ObservableObject
    {
        public ProviderHistoryRow(ProviderHistoryItem item, ProviderHistoryKind kind)
        {
            Item = item;

            var size = ByteSize.Format(item.Size);

            Detail = kind == ProviderHistoryKind.Versions && item.VersionTime.HasValue
                ? string.Format(LocalizationManager.Instance["ProviderHistoryVersionOf"], When(item.VersionTime)) + " · " + size
                : item.Modified.HasValue
                    ? string.Format(LocalizationManager.Instance["ProviderHistoryChanged"], When(item.Modified)) + " · " + size
                    : size;
        }

        public ProviderHistoryItem Item { get; }

        /// <summary>Where the file belongs, which is what someone looking for it recognises.</summary>
        public string Path => Item.OriginalPath;

        public string Detail { get; }

        /// <summary>What happened when it was restored; empty until then.</summary>
        [ObservableProperty]
        private string outcome = string.Empty;

        private static string When(DateTimeOffset? moment) =>
            moment.HasValue
                ? moment.Value.LocalDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                : string.Empty;
    }

    /// <summary>
    /// What a provider still holds of files that are no longer in place, in and below one
    /// folder, with the means to put them back.
    ///
    /// The application's own kept files only cover what a sync replaced or removed. Files
    /// deleted by hand, on another device or by another program, and every earlier version
    /// on storage that keeps them, were out of reach without the provider's website.
    /// </summary>
    public sealed partial class ProviderHistoryView : UserControl, INotifyPropertyChanged
    {
        private readonly IRcloneService _rcloneService;
        private readonly ILogger? _logger;
        private readonly string _remote;
        private readonly string _folder;
        private readonly ProviderHistoryKind _kind;
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();

        private bool _isIdle = true;
        private string _statusMessage = string.Empty;
        private string _emptyText = string.Empty;

        public ModalWindow? Host { get; set; }

        public ProviderHistoryView(
            IRcloneService rcloneService,
            ILogger? logger,
            string remote,
            string folder,
            ProviderHistoryKind kind)
        {
            InitializeComponent();

            _rcloneService = rcloneService;
            _logger = logger;
            _remote = remote;
            _folder = (folder ?? string.Empty).Trim('/');
            _kind = kind;

            var place = string.IsNullOrEmpty(_folder) ? _remote : _remote + ": " + _folder;

            Lede = string.Format(
                LocalizationManager.Instance[kind == ProviderHistoryKind.Trash ? "ProviderTrashLede" : "ProviderVersionsLede"],
                place);

            Loaded += async (_, _) => await LoadAsync();
        }

        public string Lede { get; }

        public ObservableCollection<ProviderHistoryRow> Rows { get; } = new ObservableCollection<ProviderHistoryRow>();

        /// <summary>True once anything has been put back, so the folder behind can be read again.</summary>
        public bool RestoredAny { get; private set; }

        public bool IsIdle
        {
            get => _isIdle;
            private set
            {
                _isIdle = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsBusy));
            }
        }

        public bool IsBusy => !_isIdle;

        public string StatusMessage
        {
            get => _statusMessage;
            private set { _statusMessage = value; OnPropertyChanged(); }
        }

        /// <summary>Said in the middle of the list when there is nothing in it.</summary>
        public string EmptyText
        {
            get => _emptyText;
            private set { _emptyText = value; OnPropertyChanged(); }
        }

        private async Task LoadAsync()
        {
            IsIdle = false;
            Rows.Clear();
            EmptyText = string.Empty;
            StatusMessage = string.Format(LocalizationManager.Instance["ProviderHistoryReading"], _remote);

            try
            {
                var items = await _rcloneService.ListProviderHistory(_remote, _folder, _kind, _closing.Token);

                foreach (var item in items)
                {
                    Rows.Add(new ProviderHistoryRow(item, _kind));
                }

                EmptyText = Rows.Count == 0
                    ? string.Format(LocalizationManager.Instance["ProviderHistoryEmpty"], _remote)
                    : string.Empty;

                StatusMessage = Rows.Count == 0
                    ? string.Empty
                    : string.Format(LocalizationManager.Instance["ProviderHistoryCount"], Rows.Count);
            }
            catch (OperationCanceledException)
            {
                // The window is closing.
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not read what {Remote} keeps of earlier files", _remote);
                StatusMessage = string.Format(
                    LocalizationManager.Instance["ProviderHistoryFailed"],
                    _remote,
                    RcloneService.MostTellingLine(ex.Message.Replace("Command failed:", string.Empty)).Trim());
            }
            finally
            {
                IsIdle = true;
            }
        }

        private async void Restore_Click(object sender, RoutedEventArgs e)
        {
            // Nothing may escape an async void handler: there is no caller to catch it.
            try
            {
                await RestoreSelectedAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Restoring from the provider's history failed");
                StatusMessage = ex.Message.Split('\n')[0].Trim();
                IsIdle = true;
            }
        }

        private async Task RestoreSelectedAsync()
        {
            var chosen = HistoryList.SelectedItems.OfType<ProviderHistoryRow>().ToList();

            if (chosen.Count == 0)
            {
                StatusMessage = LocalizationManager.Instance["ProviderHistoryChooseFirst"];
                return;
            }

            // Only one version of a file can become the current one, and restoring two in turn
            // would quietly leave whichever happened to go last.
            if (_kind == ProviderHistoryKind.Versions &&
                chosen.GroupBy(r => r.Item.OriginalPath, StringComparer.Ordinal).Any(g => g.Count() > 1))
            {
                StatusMessage = LocalizationManager.Instance["ProviderHistoryOneVersionEach"];
                return;
            }

            IsIdle = false;

            var restored = 0;
            var failures = new List<string>();

            try
            {
                foreach (var row in chosen)
                {
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["ProviderHistoryRestoring"], row.Path);

                    try
                    {
                        var target = await _rcloneService.RestoreFromProviderHistory(
                            _remote, _folder, row.Item, _kind, _closing.Token);

                        row.Outcome = string.Format(LocalizationManager.Instance["ProviderHistoryRestoredTo"], target);
                        restored++;
                        RestoredAny = true;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Could not restore {Path} on {Remote}", row.Path, _remote);
                        failures.Add(RcloneService.MostTellingLine(ex.Message.Replace("Command failed:", string.Empty)).Trim());
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                IsIdle = true;
            }

            StatusMessage = failures.Count == 0
                ? string.Format(LocalizationManager.Instance["ProviderHistoryRestored"], restored)
                : string.Format(
                    LocalizationManager.Instance["ProviderHistoryRestoreFailed"],
                    restored,
                    failures.Count,
                    failures[0]);
        }

        private async void Reload_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Reading the provider's history again failed");
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Host?.Close();

        /// <summary>Stops what is being read or put back, as the window closes.</summary>
        public void Stop() => _closing.Cancel();

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>What the provider keeps, as a window of its own.</summary>
    public sealed class ProviderHistoryWindow : ModalWindow
    {
        private readonly ProviderHistoryView _view;

        public ProviderHistoryWindow(
            IRcloneService rcloneService,
            ILogger? logger,
            string remote,
            string folder,
            ProviderHistoryKind kind)
        {
            _view = new ProviderHistoryView(rcloneService, logger, remote, folder, kind) { Host = this };
            Content = _view;
            Title = LocalizationManager.Instance["ProviderHistoryTitle"];
            Resizable = true;
            SizeTo(780, 560);
            Closed += (_, _) => _view.Stop();
        }

        /// <summary>True once anything has been put back, so the folder behind can be read again.</summary>
        public bool RestoredAny => _view.RestoredAny;
    }
}
