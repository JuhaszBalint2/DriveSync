using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using DriveSync.WPF.ViewModels;

using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views
{
    public partial class SyncHistoryListWindow : ModernWindowBase
    {
        public ObservableCollection<MainViewModel.SyncHistoryItem> SyncHistory { get; }

        public ICommand OpenSyncHistoryItemCommand { get; }

        public SyncHistoryListWindow(ObservableCollection<MainViewModel.SyncHistoryItem> syncHistory)
        {
            InitializeComponent();
            SyncHistory = syncHistory;

            // Create the command to open sync history item
            OpenSyncHistoryItemCommand = new RelayCommand<MainViewModel.SyncHistoryItem>(OpenSyncHistoryItem);

            DataContext = this;
        }

        private void OpenSyncHistoryItem(MainViewModel.SyncHistoryItem historyItem)
        {
            if (historyItem == null || string.IsNullOrWhiteSpace(historyItem.Log))
            {
                ThemedMessageBox.Show(LocalizationManager.Instance["NoLogForSync"], LocalizationManager.Instance["SyncLogTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Whether the run was a move has to be passed on: the log alone cannot tell a moved
            // file from a replaced one, so without it a move was summarised as replacements.
            var logViewer = new LogViewerWindow(
                historyItem.Log,
                historyItem.Timestamp,
                string.Equals(historyItem.Mode, nameof(DriveSync.Infrastructure.Services.SyncType.Move), StringComparison.Ordinal));
            logViewer.Owner = this;
            logViewer.ShowDialog();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}