using System;
using System.Linq;
using System.Windows.Controls;

namespace DriveSync.WPF.Views.SettingsPanels
{
    public partial class SyncSettingsPanel : UserControl, ISettingsPanel
    {
        public SyncSettingsPanel()
        {
            InitializeComponent();
        }

        public void LoadSettings(AppSettings settings)
        {
            // Load sync behavior settings
            DeleteEmptyDirsCheckBox.IsChecked = settings.DeleteEmptyDirs;
            IgnoreExistingCheckBox.IsChecked = settings.IgnoreExisting;
            CompareSizeCheckBox.IsChecked = settings.CompareSize;
            NeverOverwriteNewerCheckBox.IsChecked = settings.NeverOverwriteNewer;
            BackupReplacedCheckBox.IsChecked = settings.BackupReplacedFiles;
            SelectRetention(settings.KeepReplacedDays);
            SelectComboValue(MaxDeleteCombo, settings.MaxDeleteLimit);

            ExcludeSystemFilesCheckBox.IsChecked = settings.ExcludeSystemFiles;
            ExcludeTemporaryFilesCheckBox.IsChecked = settings.ExcludeTemporaryFiles;
            SelectMaxFileSize(settings.MaxFileSizeMb);

            // Load file filtering settings
            ExcludedPathsTextBox.Text = string.Join(", ", settings.ExcludedPaths);
            IncludedPathsTextBox.Text = string.Join(", ", settings.IncludedPaths);
        }

        public void SaveSettings(AppSettings settings)
        {
            // Save sync behavior settings
            settings.DeleteEmptyDirs = DeleteEmptyDirsCheckBox.IsChecked ?? false;
            settings.IgnoreExisting = IgnoreExistingCheckBox.IsChecked ?? false;
            settings.CompareSize = CompareSizeCheckBox.IsChecked ?? false;
            settings.NeverOverwriteNewer = NeverOverwriteNewerCheckBox.IsChecked ?? false;
            settings.BackupReplacedFiles = BackupReplacedCheckBox.IsChecked ?? false;

            if (KeepReplacedDaysCombo.SelectedItem is ComboBoxItem keepItem &&
                int.TryParse(keepItem.Tag?.ToString(), out var keepDays))
            {
                settings.KeepReplacedDays = keepDays;
            }

            if (MaxDeleteCombo.SelectedItem is ComboBoxItem maxDeleteItem &&
                int.TryParse(maxDeleteItem.Content?.ToString(), out int maxDelete))
            {
                settings.MaxDeleteLimit = maxDelete;
            }

            settings.ExcludeSystemFiles = ExcludeSystemFilesCheckBox.IsChecked ?? false;
            settings.ExcludeTemporaryFiles = ExcludeTemporaryFilesCheckBox.IsChecked ?? false;

            if (MaxFileSizeCombo.SelectedItem is ComboBoxItem sizeItem &&
                int.TryParse(sizeItem.Tag?.ToString(), out var maxSize))
            {
                settings.MaxFileSizeMb = maxSize;
            }

            // Save file filtering settings
            settings.ExcludedPaths = ExcludedPathsTextBox.Text
                .Split(',')
                .Select(p => p.Trim())
                .Where(p => !string.IsNullOrEmpty(p))
                .ToArray();

            settings.IncludedPaths = IncludedPathsTextBox.Text
                .Split(',')
                .Select(p => p.Trim())
                .Where(p => !string.IsNullOrEmpty(p))
                .ToArray();
        }
    
        /// <summary>
        /// Selects the size limit entry for a number of megabytes. A value set outside this
        /// form selects the nearest larger limit, so nothing is left out that the user meant
        /// to include.
        /// </summary>
        private void SelectMaxFileSize(int megabytes)
        {
            var items = MaxFileSizeCombo.Items.OfType<ComboBoxItem>().ToList();

            MaxFileSizeCombo.SelectedItem = megabytes <= 0
                ? items.First()
                : items
                      .Where(i => int.TryParse(i.Tag?.ToString(), out var mb) && mb >= megabytes)
                      .OrderBy(i => int.Parse(i.Tag!.ToString()!))
                      .FirstOrDefault()
                  ?? items.First();
        }

        /// <summary>
        /// Selects the retention entry for a number of days. A value set outside this form,
        /// that matches none of them, selects the nearest longer one, so nothing is removed
        /// sooner than the user asked for.
        /// </summary>
        private void SelectRetention(int days)
        {
            var items = KeepReplacedDaysCombo.Items.OfType<ComboBoxItem>().ToList();

            ComboBoxItem? chosen = days <= 0
                ? items.FirstOrDefault(i => (string?)i.Tag == "0")
                : items
                    .Where(i => int.TryParse(i.Tag?.ToString(), out var d) && d >= days)
                    .OrderBy(i => int.Parse(i.Tag!.ToString()!))
                    .FirstOrDefault(i => (string?)i.Tag != "0")
                  ?? items.FirstOrDefault(i => (string?)i.Tag == "0");

            KeepReplacedDaysCombo.SelectedItem = chosen ?? items.FirstOrDefault();
        }

        /// <summary>Selects the entry holding this number, or the nearest one below it.</summary>
        private static void SelectComboValue(ComboBox comboBox, int value)
        {
            ComboBoxItem best = null;

            foreach (ComboBoxItem item in comboBox.Items)
            {
                if (!int.TryParse(item.Content?.ToString(), out int candidate))
                {
                    continue;
                }

                if (candidate == value)
                {
                    comboBox.SelectedItem = item;
                    return;
                }

                if (candidate < value)
                {
                    best = item;
                }
            }

            comboBox.SelectedItem = best ?? (comboBox.Items.Count > 0 ? comboBox.Items[0] : null);
        }
}
}