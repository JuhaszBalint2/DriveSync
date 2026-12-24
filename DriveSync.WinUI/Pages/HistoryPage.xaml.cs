// Ported from the WPF app's SyncHistoryListWindow: the same runs, opening the same log viewer.
using System.Collections.Specialized;
using System.Globalization;
using DriveSync.Infrastructure.Services;
using DriveSync.WinUI.Views;
using DriveSync.WPF.Localization;
using DriveSync.WPF.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DriveSync.WinUI.Pages
{
    /// <summary>One run as the list shows it.</summary>
    public sealed class HistoryRow
    {
        public string When { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public MainViewModel.SyncHistoryItem Item { get; init; } = null!;
    }

    public sealed partial class HistoryPage : Page
    {
        private readonly MainViewModel _model = App.Main;

        public HistoryPage()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                _model.SyncHistory.CollectionChanged += HistoryChanged;
                Show();
            };
            Unloaded += (_, _) => _model.SyncHistory.CollectionChanged -= HistoryChanged;
        }

        private void HistoryChanged(object? sender, NotifyCollectionChangedEventArgs e) => DispatcherQueue.TryEnqueue(Show);

        private void Show()
        {
            var rows = _model.SyncHistory.Select(item => new HistoryRow
            {
                When = item.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture),
                Description = item.Description ?? string.Empty,
                Item = item
            }).ToList();

            Runs.ItemsSource = rows;
            EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void Run_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not HistoryRow { Item: var item })
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(item.Log))
            {
                await ThemedMessageBox.ShowAsync(
                    LocalizationManager.Instance["NoLogForSync"],
                    LocalizationManager.Instance["SyncLogTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            // Whether the run was a move: the log alone cannot tell a moved file from a replaced one.
            var viewer = new LogViewerWindow(
                item.Log,
                item.Timestamp,
                string.Equals(item.Mode, nameof(SyncType.Move), StringComparison.Ordinal));
            await viewer.ShowDialogAsync();
        }
    }
}
