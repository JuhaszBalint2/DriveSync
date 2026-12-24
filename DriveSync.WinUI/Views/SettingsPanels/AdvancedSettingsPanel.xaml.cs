// Ported from the WPF app's AdvancedSettingsPanel.xaml.cs.
using Microsoft.UI.Xaml;
using System;
using System.Globalization;
using System.Linq;
using Microsoft.UI.Xaml.Controls;
using DriveSync.WPF.Localization;

using DriveSync.WinUI.Views;

using DriveSync.WPF;
using DriveSync.WPF.Services;

namespace DriveSync.WinUI.Views.SettingsPanels
{
    public partial class AdvancedSettingsPanel : UserControl, ISettingsPanel
    {
        private static readonly int[] LowLevelChoices = { 1, 3, 5, 10, 20, 50 };

        // Seconds; 0 waits for ever.
        private static readonly int[] IdleChoices = { 60, 120, 300, 600, 1800, 3600, 0 };

        public AdvancedSettingsPanel()
        {
            InitializeComponent();

            foreach (var count in LowLevelChoices)
            {
                LowLevelRetriesCombo.Items.Add(new ComboBoxItem { Tag = count, Content = count.ToString(CultureInfo.InvariantCulture) });
            }

            foreach (var seconds in IdleChoices)
            {
                IdleTimeoutCombo.Items.Add(new ComboBoxItem { Tag = seconds, Content = IdleLabel(seconds) });
            }

            foreach (var kb in MinSizeChoices)
            {
                MinFileSizeCombo.Items.Add(new ComboBoxItem { Tag = kb, Content = SizeLabel(kb) });
            }

            // Labels in the language chosen now, also after it is changed with this window open.
            // Only while the page is on screen: held for good, every Settings window ever opened
            // stayed in memory, its page answering each change of language.
            System.ComponentModel.PropertyChangedEventHandler relabel = (_, e) =>
            {
                if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == "CurrentLanguage")
                {
                    foreach (var item in IdleTimeoutCombo.Items.OfType<ComboBoxItem>())
                    {
                        item.Content = IdleLabel((int)item.Tag);
                    }

                    foreach (var item in MinFileSizeCombo.Items.OfType<ComboBoxItem>())
                    {
                        item.Content = SizeLabel((int)item.Tag);
                    }

                    foreach (var item in DatedFullEveryCombo.Items.OfType<ComboBoxItem>())
                    {
                        item.Content = FullEveryLabel((int)item.Tag);
                    }
                }
            };

            Loaded += (_, _) =>
            {
                LocalizationManager.Instance.PropertyChanged -= relabel;
                LocalizationManager.Instance.PropertyChanged += relabel;

                // A change made while this page was not on screen.
                relabel(null, new System.ComponentModel.PropertyChangedEventArgs(string.Empty));
            };
            Unloaded += (_, _) => LocalizationManager.Instance.PropertyChanged -= relabel;
        }

        private static string IdleLabel(int seconds) =>
            seconds <= 0 ? LocalizationManager.Instance["IdleTimeoutNever"]
            : seconds < 60 ? string.Format(LocalizationManager.Instance["SecondsShort"], seconds)
            : seconds < 3600 ? string.Format(LocalizationManager.Instance["RunLimitMinutes"], seconds / 60)
            : string.Format(LocalizationManager.Instance["RunLimitHours"],
                (seconds / 3600.0).ToString("0.#", CultureInfo.CurrentCulture));

        /// <summary>Selects the choice carrying a value, adding one for a value none carries.</summary>
        private static void SelectTagged(ComboBox combo, int value, Func<int, string> label)
        {
            var match = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is int v && v == value);
            if (match == null)
            {
                match = new ComboBoxItem { Tag = value, Content = label(value) };
                combo.Items.Add(match);
            }

            combo.SelectedItem = match;
        }

        private static int ChosenTag(ComboBox combo, int fallback) =>
            combo.SelectedItem is ComboBoxItem { Tag: int value } ? value : fallback;

        public void LoadSettings(AppSettings settings)
        {
            // Error Handling Settings
            SetComboBoxValueByContent(RetryCountTextBox, settings.RetryCount.ToString());
            SetComboBoxValueByContent(ConnectTimeoutTextBox, settings.ConnectTimeout.ToString());
            SelectTagged(LowLevelRetriesCombo, settings.LowLevelRetries, v => v.ToString(CultureInfo.InvariantCulture));
            SelectTagged(IdleTimeoutCombo, settings.IdleTimeoutSeconds, IdleLabel);

            // Advanced Transfer Settings
            FastListCheckBox.IsChecked = settings.FastList;
            NoTraversalCheckBox.IsChecked = settings.NoTraverse;
            TrackRenamesCheckBox.IsChecked = settings.TrackRenames;
            SetComboBoxValueByContent(ModifyWindowCombo, settings.ModifyWindowSeconds.ToString());

            // More of rclone
            PreserveMetadataCheckBox.IsChecked = settings.PreserveMetadata;
            NeverChangeExistingCheckBox.IsChecked = settings.NeverChangeExisting;
            FixNameCaseCheckBox.IsChecked = settings.FixNameCase;
            ServerSideAcrossCheckBox.IsChecked = settings.ServerSideAcrossAccounts;
            SkipShortcutsCheckBox.IsChecked = settings.SkipDriveShortcuts;
            SelectText(LinkHandlingCombo, settings.LinkHandling);
            SelectText(TransferOrderCombo, settings.TransferOrder);
            SelectText(GoogleDocsCombo, settings.GoogleDocsAs);
            SelectTagged(MinFileSizeCombo, settings.MinFileSizeKb, SizeLabel);

            if (DatedFullEveryCombo.Items.Count == 0)
            {
                foreach (var days in new[] { 7, 14, 30, 60, 90, 180, 365, 0 })
                {
                    DatedFullEveryCombo.Items.Add(new ComboBoxItem { Tag = days, Content = FullEveryLabel(days) });
                }
            }

            SelectTagged(DatedFullEveryCombo, settings.IncrementalFullEveryDays, FullEveryLabel);

            // rsync
            RsyncPathBox.Text = settings.RsyncExecutablePath ?? string.Empty;
            RsyncCompressCheckBox.IsChecked = settings.RsyncCompress;
            RsyncResumeCheckBox.IsChecked = settings.RsyncResumePartial;
            RsyncHardLinksCheckBox.IsChecked = settings.RsyncHardLinks;
            RsyncPermissionsCheckBox.IsChecked = settings.RsyncPermissions;
            ShowRsyncStatus(settings);
        }

        // In KB; 0 for none.
        private static readonly int[] MinSizeChoices = { 0, 1, 10, 100, 1024, 10 * 1024, 100 * 1024 };

        private static string FullEveryLabel(int days) =>
            days <= 0
                ? LocalizationManager.Instance["DatedFullNever"]
                : string.Format(LocalizationManager.Instance["DatedFullDays"], days);

        private static string SizeLabel(int kb) =>
            kb <= 0 ? LocalizationManager.Instance["MinFileSizeNone"]
            : kb < 1024 ? kb.ToString(CultureInfo.CurrentCulture) + " KB"
            : (kb / 1024).ToString(CultureInfo.CurrentCulture) + " MB";

        private static void SelectText(ComboBox combo, string? value)
        {
            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>()
                                     .FirstOrDefault(i => string.Equals(i.Tag as string, value ?? string.Empty, StringComparison.Ordinal))
                                 ?? combo.Items[0];
        }

        private static string ChosenText(ComboBox combo) =>
            (combo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;

        private void ShowRsyncStatus(AppSettings settings)
        {
            var own = settings.RsyncExecutablePath;
            var managed = DriveSync.WPF.Services.RsyncSetup.ManagedExecutable();

            if (!string.IsNullOrWhiteSpace(own))
            {
                RsyncStatusText.Text = System.IO.File.Exists(own)
                    ? string.Format(LocalizationManager.Instance["RsyncStatusOwn"], own)
                    : string.Format(LocalizationManager.Instance["RsyncOwnMissing"], own);
            }
            else
            {
                RsyncStatusText.Text = managed != null
                    ? string.Format(LocalizationManager.Instance["RsyncStatusInstalled"], DriveSync.WPF.Services.RsyncSetup.Version)
                    : LocalizationManager.Instance["RsyncStatusNone"];
            }

            InstallRsyncButton.Content = string.Format(LocalizationManager.Instance["RsyncInstallButton"], DriveSync.WPF.Services.RsyncSetup.Version);
            InstallRsyncButton.Visibility = managed == null ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void InstallRsync_Click(object sender, RoutedEventArgs e)
        {
            InstallRsyncButton.IsEnabled = false;
            try
            {
                var rsync = await RsyncServersWindow.EnsureRsyncAsync(
                    Ui.Front, text => RsyncStatusText.Text = text);

                if (rsync != null)
                {
                    InstallRsyncButton.Visibility = Visibility.Collapsed;
                }
            }
            finally
            {
                InstallRsyncButton.IsEnabled = true;
            }
        }

        public void SaveSettings(AppSettings settings)
        {
            // Error Handling Settings
            if (RetryCountTextBox.SelectedItem is ComboBoxItem retryItem &&
                int.TryParse(retryItem.Content.ToString(), out int retryCount))
            {
                settings.RetryCount = Math.Max(1, Math.Min(retryCount, 100));
            }

            if (ConnectTimeoutTextBox.SelectedItem is ComboBoxItem timeoutItem &&
                int.TryParse(timeoutItem.Content.ToString(), out int timeout))
            {
                settings.ConnectTimeout = Math.Max(1, Math.Min(timeout, 3600));
            }

            settings.LowLevelRetries = ChosenTag(LowLevelRetriesCombo, 10);
            settings.IdleTimeoutSeconds = ChosenTag(IdleTimeoutCombo, 300);

            // Advanced Transfer Settings
            settings.FastList = FastListCheckBox.IsChecked ?? false;
            settings.TrackRenames = TrackRenamesCheckBox.IsChecked ?? false;

            if (ModifyWindowCombo.SelectedItem is ComboBoxItem modifyWindowItem &&
                int.TryParse(modifyWindowItem.Content?.ToString(), out int modifyWindow))
            {
                settings.ModifyWindowSeconds = modifyWindow;
            }
            settings.NoTraverse = NoTraversalCheckBox.IsChecked ?? false;

            // More of rclone
            settings.PreserveMetadata = PreserveMetadataCheckBox.IsChecked ?? false;
            settings.NeverChangeExisting = NeverChangeExistingCheckBox.IsChecked ?? false;
            settings.FixNameCase = FixNameCaseCheckBox.IsChecked ?? false;
            settings.ServerSideAcrossAccounts = ServerSideAcrossCheckBox.IsChecked ?? false;
            settings.SkipDriveShortcuts = SkipShortcutsCheckBox.IsChecked ?? false;
            settings.LinkHandling = ChosenText(LinkHandlingCombo);
            settings.TransferOrder = ChosenText(TransferOrderCombo);
            settings.GoogleDocsAs = ChosenText(GoogleDocsCombo);
            settings.MinFileSizeKb = ChosenTag(MinFileSizeCombo, 0);
            settings.IncrementalFullEveryDays = ChosenTag(DatedFullEveryCombo, 30);

            // rsync
            settings.RsyncExecutablePath = (RsyncPathBox.Text ?? string.Empty).Trim().Trim('"');
            settings.RsyncCompress = RsyncCompressCheckBox.IsChecked ?? true;
            settings.RsyncResumePartial = RsyncResumeCheckBox.IsChecked ?? true;
            settings.RsyncHardLinks = RsyncHardLinksCheckBox.IsChecked ?? false;
            settings.RsyncPermissions = RsyncPermissionsCheckBox.IsChecked ?? false;
        }

        private void SetComboBoxValueByContent(ComboBox comboBox, string value)
        {
            foreach (ComboBoxItem item in comboBox.Items)
            {
                if (item.Content.ToString() == value)
                {
                    comboBox.SelectedItem = item;
                    return;
                }
            }

            // If exact match not found, find the closest value
            if (int.TryParse(value, out int intValue))
            {
                ComboBoxItem closestItem = null;
                int closestDifference = int.MaxValue;

                foreach (ComboBoxItem item in comboBox.Items)
                {
                    if (int.TryParse(item.Content.ToString(), out int itemValue))
                    {
                        int difference = Math.Abs(itemValue - intValue);
                        if (difference < closestDifference)
                        {
                            closestDifference = difference;
                            closestItem = item;
                        }
                    }
                }

                if (closestItem != null)
                {
                    comboBox.SelectedItem = closestItem;
                }
                else
                {
                    // Default to first item if no match found
                    comboBox.SelectedIndex = 0;
                }
            }
            else
            {
                // Default to first item if value is not a number
                comboBox.SelectedIndex = 0;
            }
        }
    }
}