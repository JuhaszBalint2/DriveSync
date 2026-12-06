using System;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views.SettingsPanels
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

            // Labels in the language chosen now, also after it is changed with this window open.
            LocalizationManager.Instance.PropertyChanged += (_, e) =>
            {
                if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == "CurrentLanguage")
                {
                    foreach (var item in IdleTimeoutCombo.Items.OfType<ComboBoxItem>())
                    {
                        item.Content = IdleLabel((int)item.Tag);
                    }
                }
            };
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