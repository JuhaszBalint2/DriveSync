// Ported from the WPF app's DeletionLogWindow: the same list, read the same way.
using System.Globalization;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DriveSync.WinUI.Pages
{
    /// <summary>One line of the list, as shown.</summary>
    public sealed class DeletionRow
    {
        public string When { get; init; } = string.Empty;
        public string Job { get; init; } = string.Empty;
        public string Where { get; init; } = string.Empty;
        public string Size { get; init; } = string.Empty;
        public string How { get; init; } = string.Empty;
        internal string Search { get; init; } = string.Empty;
    }

    /// <summary>
    /// Everything DriveSync deleted or set aside, newest first: when, what did it, where, how
    /// large, and where it went. Read from the list every part of DriveSync adds to, scheduled
    /// runs and watched folders included.
    /// </summary>
    public sealed partial class DeletionsPage : Page
    {
        private List<DeletionRow> _all = new();
        private readonly DispatcherTimer _searchDelay = new() { Interval = TimeSpan.FromMilliseconds(250) };

        public DeletionsPage()
        {
            InitializeComponent();

            _searchDelay.Tick += (_, _) =>
            {
                _searchDelay.Stop();
                ShowRows();
            };

            Loaded += async (_, _) =>
            {
                CountText.Text = LocalizationManager.Instance["DeletionsLoading"];
                var records = await Task.Run(() => DeletionLog.Read());
                _all = records.Select(ToRow).ToList();
                ShowRows();
                SearchBox.Focus(FocusState.Programmatic);
            };
        }

        private static DeletionRow ToRow(DeletionRecord record)
        {
            var place = string.IsNullOrEmpty(record.Path)
                ? record.Location + ":"
                : record.Location + ":" + record.Path;

            var size = record.Bytes.HasValue
                ? DriveSync.Infrastructure.Services.RemoteEntry.FormatSize(record.Bytes.Value)
                : string.Empty;

            if (record.Files.HasValue && record.Bytes.HasValue)
            {
                size = string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["DeletionSizeFiles"], size, record.Files.Value);
            }

            var when = record.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture);
            var job = DescribeJob(record.Job);
            var how = DescribeHow(record.How);

            return new DeletionRow
            {
                When = when,
                Job = job,
                Where = place,
                Size = size,
                How = how,
                Search = (when + " " + job + " " + place + " " + how).ToLowerInvariant()
            };
        }

        private static string DescribeJob(string job)
        {
            if (job.StartsWith(DeletionJob.SchedulePrefix, StringComparison.Ordinal))
            {
                return string.Format(
                    CultureInfo.CurrentCulture,
                    LocalizationManager.Instance["DeletionJobSchedule"],
                    job.Substring(DeletionJob.SchedulePrefix.Length));
            }

            var key = job switch
            {
                DeletionJob.Browser => "DeletionJobBrowser",
                DeletionJob.Mirror => "DeletionJobMirror",
                DeletionJob.TwoWay => "DeletionJobTwoWay",
                DeletionJob.Copy => "DeletionJobCopy",
                DeletionJob.Move => "DeletionJobMove",
                DeletionJob.KeptCleanup => "DeletionJobKeptCleanup",
                DeletionJob.Conflict => "DeletionJobConflict",
                DeletionJob.EmptyTrash => "DeletionJobEmptyTrash",
                _ => null
            };

            return key == null ? job : LocalizationManager.Instance[key];
        }

        private static string DescribeHow(string how) => how switch
        {
            DeletionHow.Recycled => LocalizationManager.Instance["DeletionHowRecycled"],
            DeletionHow.Kept => LocalizationManager.Instance["DeletionHowKept"],
            DeletionHow.Deleted => LocalizationManager.Instance["DeletionHowDeleted"],
            _ => how
        };

        private void ShowRows()
        {
            var words = (SearchBox.Text ?? string.Empty)
                .ToLowerInvariant()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);

            var shown = words.Length == 0
                ? _all
                : _all.Where(r => words.All(w => r.Search.Contains(w, StringComparison.Ordinal))).ToList();

            Rows.ItemsSource = shown;
            EmptyText.Visibility = _all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CountText.Text = string.Format(
                CultureInfo.CurrentCulture,
                LocalizationManager.Instance["DeletionsCount"],
                shown.Count,
                _all.Count);
        }

        private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            _searchDelay.Stop();
            _searchDelay.Start();
        }
    }
}
