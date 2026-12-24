// Ported from the WPF app's ConflictWindow: the same choices, the same way of settling them.
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DriveSync.WinUI.Views
{
    /// <summary>One file that changed in both places, and what to do about it.</summary>
    public partial class ConflictRow : ObservableObject
    {
        public const int KeepBoth = 0;
        public const int KeepFirst = 1;
        public const int KeepSecond = 2;

        public ConflictRow(TwoWayConflict conflict, string firstName, string secondName)
        {
            Conflict = conflict;

            Options = new[]
            {
                LocalizationManager.Instance["ConflictKeepBoth"],
                string.Format(LocalizationManager.Instance["ConflictKeepVersion"],
                    firstName, Describe(conflict.FirstModified, conflict.FirstSize)),
                string.Format(LocalizationManager.Instance["ConflictKeepVersion"],
                    secondName, Describe(conflict.SecondModified, conflict.SecondSize))
            };

            // The newer one is suggested, since that is usually the one meant. It is only a
            // suggestion: nothing happens until the user applies it, and both versions are
            // shown with their dates to choose from.
            choice = conflict.FirstModified.HasValue && conflict.SecondModified.HasValue
                ? (conflict.SecondModified > conflict.FirstModified ? KeepSecond : KeepFirst)
                : KeepBoth;
        }

        public TwoWayConflict Conflict { get; }

        public string Path => Conflict.Path;

        public IReadOnlyList<string> Options { get; }

        [ObservableProperty]
        private int choice;

        private static string Describe(DateTimeOffset? modified, long size) =>
            (modified.HasValue
                ? modified.Value.LocalDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " · "
                : string.Empty)
            + ByteSize.Format(size);
    }

    /// <summary>
    /// Lets the user settle the files a two way sync found changed on both sides. rclone never
    /// picks a winner: it keeps both versions under new names on both sides, and the file the
    /// user knows disappears; this says why, and lets them choose.
    /// </summary>
    public sealed partial class ConflictModel : ObservableObject
    {
        public ObservableCollection<ConflictRow> Rows { get; } = new();

        public string Lede { get; init; } = string.Empty;

        [ObservableProperty]
        private bool _isIdle = true;

        [ObservableProperty]
        private string _statusMessage = string.Empty;
    }

    public sealed partial class ConflictView : UserControl
    {
        private readonly IRcloneService _rcloneService;
        private readonly ILogger? _logger;
        private readonly string _firstRemote;
        private readonly string _firstPath;
        private readonly string _secondRemote;
        private readonly string _secondPath;

        public ConflictModel Model { get; }

        public ModalWindow? Host { get; set; }

        public ConflictView(
            IRcloneService rcloneService,
            ILogger? logger,
            string firstRemote,
            string firstPath,
            string secondRemote,
            string secondPath,
            IReadOnlyList<TwoWayConflict> conflicts)
        {
            _rcloneService = rcloneService;
            _logger = logger;
            _firstRemote = firstRemote;
            _firstPath = firstPath ?? string.Empty;
            _secondRemote = secondRemote;
            _secondPath = secondPath ?? string.Empty;

            Model = new ConflictModel
            {
                Lede = string.Format(LocalizationManager.Instance["ConflictsLede"], Place(firstRemote, _firstPath), Place(secondRemote, _secondPath))
            };

            foreach (var conflict in conflicts)
            {
                Model.Rows.Add(new ConflictRow(conflict, firstRemote, secondRemote));
            }

            InitializeComponent();
        }

        private static string Place(string remote, string path) =>
            string.IsNullOrEmpty(path.Trim('/')) ? remote : $"{remote} „{path.Trim('/')}”";

        private async void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (!Model.IsIdle)
            {
                return;
            }

            var chosen = Model.Rows.Where(r => r.Choice != ConflictRow.KeepBoth).ToList();
            if (chosen.Count == 0)
            {
                Host?.Close();
                return;
            }

            Model.IsIdle = false;
            Model.StatusMessage = LocalizationManager.Instance["ConflictsWorking"];
            var settled = 0;
            var failed = 0;

            foreach (var row in chosen)
            {
                try
                {
                    await _rcloneService.ResolveTwoWayConflict(
                        _firstRemote, _firstPath,
                        _secondRemote, _secondPath,
                        row.Conflict.Path,
                        row.Choice == ConflictRow.KeepFirst,
                        CancellationToken.None);
                    Model.Rows.Remove(row);
                    settled++;
                }
                catch (Exception ex)
                {
                    // Left in the list, so the user can see which one did not take and try
                    // again. Both versions of it still exist.
                    _logger?.LogError(ex, "Could not settle the conflict on {Path}", row.Conflict.Path);
                    failed++;
                }
            }

            Model.IsIdle = true;

            if (failed == 0 && Model.Rows.All(r => r.Choice == ConflictRow.KeepBoth))
            {
                if (Host != null)
                {
                    Host.DialogResult = true;
                }

                return;
            }

            Model.StatusMessage = failed == 0
                ? string.Format(LocalizationManager.Instance["ConflictsDone"], settled)
                : string.Format(LocalizationManager.Instance["ConflictsSomeFailed"], settled, failed);
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Host?.Close();
    }

    /// <summary>The conflicts as a window of their own, as the WPF app has them.</summary>
    public sealed class ConflictWindow : ModalWindow
    {
        public ConflictWindow(
            IRcloneService rcloneService,
            ILogger? logger,
            string firstRemote,
            string firstPath,
            string secondRemote,
            string secondPath,
            IReadOnlyList<TwoWayConflict> conflicts)
        {
            Content = new ConflictView(rcloneService, logger, firstRemote, firstPath, secondRemote, secondPath, conflicts) { Host = this };
            Title = LocalizationManager.Instance["ConflictsTitle"];
            SizeTo(780, 540);
        }
    }
}
