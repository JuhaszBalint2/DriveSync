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
            SelectComboValue(MaxDeleteCombo, settings.MaxDeleteLimit);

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

            if (MaxDeleteCombo.SelectedItem is ComboBoxItem maxDeleteItem &&
                int.TryParse(maxDeleteItem.Content?.ToString(), out int maxDelete))
            {
                settings.MaxDeleteLimit = maxDelete;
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