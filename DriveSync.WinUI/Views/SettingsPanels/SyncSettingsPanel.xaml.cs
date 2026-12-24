// Ported from the WPF app's SyncSettingsPanel.xaml.cs.
using System;
using System.Linq;
using Microsoft.UI.Xaml.Controls;

using DriveSync.WinUI.Views;

using DriveSync.WPF;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;

namespace DriveSync.WinUI.Views.SettingsPanels
{
    public partial class SyncSettingsPanel : UserControl, ISettingsPanel, IValidatingSettingsPanel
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
            var detection = settings.CompareSize ? "size" : settings.Checksum ? "checksum" : "time";
            ChangeDetectionCombo.SelectedItem = ChangeDetectionCombo.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals(i.Tag as string, detection, StringComparison.Ordinal))
                ?? ChangeDetectionCombo.Items[0];
            ExcludeIfPresentTextBox.Text = settings.ExcludeIfPresent ?? string.Empty;
            NeverOverwriteNewerCheckBox.IsChecked = settings.NeverOverwriteNewer;
            BackupReplacedCheckBox.IsChecked = settings.BackupReplacedFiles;
            CopyFilesInUseCheckBox.IsChecked = settings.CopyFilesInUse;
            AskBeforeMirrorCheckBox.IsChecked = settings.AskBeforeMirrorDeletes;
            UseServerModTimeCheckBox.IsChecked = settings.UseServerModTime;
            CreateEmptyDirsCheckBox.IsChecked = settings.CreateEmptyDirs;
            SelectRetention(settings.KeepReplacedDays);
            SelectComboValue(MaxDeleteCombo, settings.MaxDeleteLimit);

            ExcludeSystemFilesCheckBox.IsChecked = settings.ExcludeSystemFiles;
            ExcludeTemporaryFilesCheckBox.IsChecked = settings.ExcludeTemporaryFiles;
            SelectMaxFileSize(settings.MaxFileSizeMb);
            SelectAtLeast(MaxAgeCombo, settings.MaxAgeDays);
            SelectAtLeast(MinAgeCombo, settings.MinAgeMinutes);

            ConflictRuleCombo.SelectedItem = ConflictRuleCombo.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals(i.Tag as string, settings.TwoWayConflictRule, StringComparison.Ordinal))
                ?? ConflictRuleCombo.Items[0];
            KeepConflictLoserCheckBox.IsChecked = settings.TwoWayKeepLoser;
            UpdateConflictLoserChoice();

            // Load file filtering settings
            ExcludedPathsTextBox.Text = string.Join(", ", settings.ExcludedPaths);
            IncludedPathsTextBox.Text = string.Join(", ", settings.IncludedPaths);
        }

        /// <summary>
        /// rclone looks for the marker by its exact name in each folder, so a path or a pattern
        /// there would never match anything; it is refused rather than quietly dropped.
        /// </summary>
        public string? Validate()
        {
            var typed = ExcludeIfPresentTextBox.Text?.Trim() ?? string.Empty;
            return typed.Length > 0 && AppSettings.CleanMarkerName(typed).Length == 0
                ? DriveSync.WPF.Localization.LocalizationManager.Instance["ExcludeIfPresentInvalid"]
                : null;
        }

        public void SaveSettings(AppSettings settings)
        {
            // Save sync behavior settings
            settings.DeleteEmptyDirs = DeleteEmptyDirsCheckBox.IsChecked ?? false;
            settings.IgnoreExisting = IgnoreExistingCheckBox.IsChecked ?? false;
            var chosen = (ChangeDetectionCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "time";
            settings.CompareSize = chosen == "size";
            settings.Checksum = chosen == "checksum";
            settings.ExcludeIfPresent = AppSettings.CleanMarkerName(ExcludeIfPresentTextBox.Text);
            settings.NeverOverwriteNewer = NeverOverwriteNewerCheckBox.IsChecked ?? false;
            settings.BackupReplacedFiles = BackupReplacedCheckBox.IsChecked ?? false;
            settings.CopyFilesInUse = CopyFilesInUseCheckBox.IsChecked ?? false;
            settings.AskBeforeMirrorDeletes = AskBeforeMirrorCheckBox.IsChecked ?? true;
            settings.UseServerModTime = UseServerModTimeCheckBox.IsChecked ?? false;
            settings.CreateEmptyDirs = CreateEmptyDirsCheckBox.IsChecked ?? false;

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

            if (MaxAgeCombo.SelectedItem is ComboBoxItem maxAgeItem &&
                int.TryParse(maxAgeItem.Tag?.ToString(), out var maxAge))
            {
                settings.MaxAgeDays = maxAge;
            }

            if (MinAgeCombo.SelectedItem is ComboBoxItem minAgeItem &&
                int.TryParse(minAgeItem.Tag?.ToString(), out var minAge))
            {
                settings.MinAgeMinutes = minAge;
            }

            settings.TwoWayConflictRule = (ConflictRuleCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "none";
            settings.TwoWayKeepLoser = KeepConflictLoserCheckBox.IsChecked ?? true;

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
        /// Selects the entry for a number, or the nearest larger one when the number was set
        /// outside this form: a wider window, never a narrower one, so nothing is left out that
        /// the user meant to include. Zero, and anything past the last entry, select the first.
        /// </summary>
        private static void SelectAtLeast(ComboBox comboBox, int value)
        {
            var items = comboBox.Items.OfType<ComboBoxItem>().ToList();

            comboBox.SelectedItem = value <= 0
                ? items.First()
                : items
                      .Where(i => int.TryParse(i.Tag?.ToString(), out var v) && v >= value)
                      .OrderBy(i => int.Parse(i.Tag!.ToString()!))
                      .FirstOrDefault()
                  ?? items.First();
        }

        private void ConflictRuleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            UpdateConflictLoserChoice();

        /// <summary>Keeping the other version only means something once a rule picks a winner.</summary>
        private void UpdateConflictLoserChoice()
        {
            if (KeepConflictLoserCheckBox == null || ConflictRuleCombo == null)
            {
                return;
            }

            KeepConflictLoserCheckBox.IsEnabled =
                !string.Equals((ConflictRuleCombo.SelectedItem as ComboBoxItem)?.Tag as string, "none", StringComparison.Ordinal);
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