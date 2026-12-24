// Ported from the WPF app's PerformanceSettingsPanel.xaml.cs.
using System;
using System.Globalization;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;

using DriveSync.WinUI.Views;

using DriveSync.WPF;

namespace DriveSync.WinUI.Views.SettingsPanels
{
    public partial class PerformanceSettingsPanel : UserControl, ISettingsPanel, IValidatingSettingsPanel
    {
        // Speeds offered, in KiB/s; 0 for no limit.
        private static readonly int[] Rates = { 0, 256, 512, 1024, 2048, 5120, 10240, 20480, 51200, 102400 };
        private static readonly int[] MeteredRates = { 0, 256, 512, 1024, 2048, 5120 };
        private static readonly int[] TransferLimits = { 0, 1, 5, 10, 25, 50, 100, 250, 500, 1000 };
        private static readonly int[] DurationLimits = { 0, 30, 60, 120, 240, 480, 720 };
        private static readonly int[] StreamChoices = { 1, 2, 4, 8, 16 };
        private static readonly int[] TpsChoices = { 0, 1, 2, 5, 10, 20, 50 };

        public PerformanceSettingsPanel()
        {
            InitializeComponent();
            FillChoices();

            // Labels in the language chosen now, also after it is changed with this window open.
            // Only while the page is on screen, so a closed Settings window is not held in memory.
            System.ComponentModel.PropertyChangedEventHandler relabel = (_, e) =>
            {
                if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == "CurrentLanguage")
                {
                    RelabelChoices();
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

        private static string Text(string key) => LocalizationManager.Instance[key];

        private static string SpeedLabel(int kib) =>
            kib <= 0 ? Text("SpeedNoLimit")
            : kib < 1024 ? kib.ToString(CultureInfo.InvariantCulture) + " KB/s"
            : (kib / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " MB/s";

        private static string MeteredLabel(int kib) => kib <= 0 ? Text("SpeedMeteredNone") : SpeedLabel(kib);

        private static string TransferLabel(int gb) =>
            gb <= 0 ? Text("RunLimitNone")
            : gb >= 1000 && gb % 1000 == 0 ? (gb / 1000).ToString(CultureInfo.InvariantCulture) + " TB"
            : gb.ToString(CultureInfo.InvariantCulture) + " GB";

        private static string DurationLabel(int minutes) =>
            minutes <= 0 ? Text("RunLimitNone")
            : minutes < 60 ? string.Format(Text("RunLimitMinutes"), minutes)
            : string.Format(Text("RunLimitHours"), (minutes / 60.0).ToString("0.#", CultureInfo.CurrentCulture));

        private static string StreamsLabel(int streams) =>
            streams <= 1 ? Text("MultiThreadOff") : streams.ToString(CultureInfo.InvariantCulture);

        private static string TpsLabel(int perSecond) =>
            perSecond <= 0 ? Text("RunLimitNone") : string.Format(Text("TpsPerSecond"), perSecond);

        private static ComboBoxItem Item(object tag, string label) => new ComboBoxItem { Tag = tag, Content = label };

        private void FillChoices()
        {
            foreach (var rate in Rates)
            {
                UploadLimitCombo.Items.Add(Item(rate, SpeedLabel(rate)));
                DownloadLimitCombo.Items.Add(Item(rate, SpeedLabel(rate)));
            }

            foreach (var rate in MeteredRates)
            {
                MeteredLimitCombo.Items.Add(Item(rate, MeteredLabel(rate)));
            }

            for (var minutes = 0; minutes < 24 * 60; minutes += 30)
            {
                var time = $"{minutes / 60:00}:{minutes % 60:00}";
                FromCombo.Items.Add(Item(time, time));
                ToCombo.Items.Add(Item(time, time));
            }

            foreach (var gb in TransferLimits)
            {
                MaxTransferCombo.Items.Add(Item(gb, TransferLabel(gb)));
            }

            foreach (var minutes in DurationLimits)
            {
                MaxDurationCombo.Items.Add(Item(minutes, DurationLabel(minutes)));
            }

            CutoffModeCombo.Items.Add(Item("hard", Text("CutoffStopAtOnce")));
            CutoffModeCombo.Items.Add(Item("soft", Text("CutoffFinishFiles")));

            foreach (var streams in StreamChoices)
            {
                MultiThreadCombo.Items.Add(Item(streams, StreamsLabel(streams)));
            }

            foreach (var perSecond in TpsChoices)
            {
                TpsLimitCombo.Items.Add(Item(perSecond, TpsLabel(perSecond)));
            }
        }

        private void RelabelChoices()
        {
            foreach (var combo in new[] { UploadLimitCombo, DownloadLimitCombo })
            {
                foreach (var item in combo.Items.OfType<ComboBoxItem>())
                {
                    item.Content = SpeedLabel((int)item.Tag);
                }
            }

            foreach (var item in MeteredLimitCombo.Items.OfType<ComboBoxItem>())
            {
                item.Content = MeteredLabel((int)item.Tag);
            }

            foreach (var item in MaxTransferCombo.Items.OfType<ComboBoxItem>())
            {
                item.Content = TransferLabel((int)item.Tag);
            }

            foreach (var item in MaxDurationCombo.Items.OfType<ComboBoxItem>())
            {
                item.Content = DurationLabel((int)item.Tag);
            }

            foreach (var item in CutoffModeCombo.Items.OfType<ComboBoxItem>())
            {
                item.Content = Text((string)item.Tag == "soft" ? "CutoffFinishFiles" : "CutoffStopAtOnce");
            }

            foreach (var item in MultiThreadCombo.Items.OfType<ComboBoxItem>())
            {
                item.Content = StreamsLabel((int)item.Tag);
            }

            foreach (var item in TpsLimitCombo.Items.OfType<ComboBoxItem>())
            {
                item.Content = TpsLabel((int)item.Tag);
            }
        }

        /// <summary>
        /// Selects the choice carrying a value. A value none of them carries, from an older
        /// version, an import or a hand edit, is added as a choice of its own rather than replaced
        /// by the nearest one: that used to change the setting just by opening and saving this page.
        /// </summary>
        private static void Select<T>(ComboBox combo, T value, Func<T, string> label)
        {
            var match = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, value));

            if (match == null)
            {
                match = Item(value!, label(value));
                combo.Items.Add(match);
            }

            combo.SelectedItem = match;
        }

        private static T Chosen<T>(ComboBox combo, T fallback) =>
            combo.SelectedItem is ComboBoxItem { Tag: T value } ? value : fallback;

        public void LoadSettings(AppSettings settings)
        {
            SelectNumber(TransfersTextBox, settings.MaxTransfers);
            SelectNumber(CheckersTextBox, settings.CheckerThreads);
            SelectNumber(BufferSizeTextBox, settings.BufferSize);
            UseMemoryMappingCheckBox.IsChecked = settings.UseMmap;
            FasterLargeUploadsCheckBox.IsChecked = settings.FasterLargeUploads;
            Select(MultiThreadCombo, settings.MultiThreadStreams, StreamsLabel);
            Select(TpsLimitCombo, settings.TpsLimit, TpsLabel);

            Select(UploadLimitCombo, settings.BandwidthUploadKiB, SpeedLabel);
            Select(DownloadLimitCombo, settings.BandwidthDownloadKiB, SpeedLabel);
            OnlyBetweenCheckBox.IsChecked = settings.BandwidthOnlyBetween;
            FullWhenAwayCheckBox.IsChecked = settings.BandwidthFullWhenAway;
            Select(FromCombo, settings.BandwidthFrom, t => t);
            Select(ToCombo, settings.BandwidthTo, t => t);
            Select(MeteredLimitCombo, settings.BandwidthMeteredKiB, MeteredLabel);
            BandwidthScheduleBox.Text = settings.BandwidthSchedule ?? string.Empty;
            ScheduleProblem.Visibility = Visibility.Collapsed;

            Select(MaxTransferCombo, settings.MaxTransferGB, TransferLabel);
            Select(MaxDurationCombo, settings.MaxDurationMinutes, DurationLabel);
            Select(CutoffModeCombo, settings.CutoffMode == "soft" ? "soft" : "hard", m => m);
        }

        public void SaveSettings(AppSettings settings)
        {
            if (TransfersTextBox.SelectedItem is ComboBoxItem transfersItem &&
                int.TryParse(transfersItem.Content.ToString(), out int transfers))
                settings.MaxTransfers = Math.Max(1, Math.Min(transfers, 32));

            if (CheckersTextBox.SelectedItem is ComboBoxItem checkersItem &&
                int.TryParse(checkersItem.Content.ToString(), out int checkers))
                settings.CheckerThreads = Math.Max(1, Math.Min(checkers, 64));

            if (BufferSizeTextBox.SelectedItem is ComboBoxItem bufferItem &&
                int.TryParse(bufferItem.Content.ToString(), out int bufferSize))
                settings.BufferSize = Math.Max(1, Math.Min(bufferSize, 1024));

            settings.UseMmap = UseMemoryMappingCheckBox.IsChecked ?? false;
            settings.FasterLargeUploads = FasterLargeUploadsCheckBox.IsChecked == true;
            settings.MultiThreadStreams = Chosen(MultiThreadCombo, 4);
            settings.TpsLimit = Chosen(TpsLimitCombo, 0);

            // The single limit of older versions is replaced by the two below.
            settings.BandwidthLimit = 0;
            settings.BandwidthUploadKiB = Chosen(UploadLimitCombo, 0);
            settings.BandwidthDownloadKiB = Chosen(DownloadLimitCombo, 0);
            settings.BandwidthOnlyBetween = OnlyBetweenCheckBox.IsChecked == true;
            settings.BandwidthFullWhenAway = FullWhenAwayCheckBox.IsChecked == true;
            settings.BandwidthFrom = Chosen(FromCombo, "08:00");
            settings.BandwidthTo = Chosen(ToCombo, "19:00");
            settings.BandwidthMeteredKiB = Chosen(MeteredLimitCombo, 0);
            settings.BandwidthSchedule = BandwidthScheduleBox.Text?.Trim() ?? string.Empty;

            settings.MaxTransferGB = Chosen(MaxTransferCombo, 0);
            settings.MaxDurationMinutes = Chosen(MaxDurationCombo, 0);
            settings.CutoffMode = Chosen(CutoffModeCombo, "hard");
        }

        /// <summary>
        /// Refuses what rclone would refuse. A timetable it cannot read stopped every sync and
        /// every scheduled run before it started, and was saved here without a word.
        /// </summary>
        public string? Validate()
        {
            ScheduleProblem.Visibility = Visibility.Collapsed;

            if (OnlyBetweenCheckBox.IsChecked == true &&
                string.Equals(Chosen(FromCombo, "08:00"), Chosen(ToCombo, "19:00"), StringComparison.Ordinal))
            {
                return Text("SpeedHoursSame");
            }

            var timetable = BandwidthScheduleBox.Text?.Trim() ?? string.Empty;
            if (timetable.Length == 0)
            {
                return null;
            }

            var problem = Bandwidth.CheckWithRclone(timetable);
            if (problem == null)
            {
                return null;
            }

            ScheduleProblem.Text = string.Format(Text("SpeedTimetableInvalid"), problem);
            ScheduleProblem.Visibility = Visibility.Visible;
            return ScheduleProblem.Text;
        }

        /// <summary>The choice showing a number, or one added for it when none does.</summary>
        private static void SelectNumber(ComboBox comboBox, int value)
        {
            var text = value.ToString(CultureInfo.InvariantCulture);
            var match = comboBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Content?.ToString() == text);

            if (match == null)
            {
                match = new ComboBoxItem { Content = text };
                comboBox.Items.Add(match);
            }

            comboBox.SelectedItem = match;
        }
    }

    /// <summary>A settings page that can refuse to be saved as it stands, and say why.</summary>
    public interface IValidatingSettingsPanel
    {
        /// <summary>Null when it may be saved; otherwise what is wrong.</summary>
        string? Validate();
    }
}
