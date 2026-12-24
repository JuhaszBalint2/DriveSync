using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Views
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
    /// Lets the user settle the files a two way sync found changed on both sides.
    ///
    /// rclone never picks a winner: it keeps both versions under new names on both sides,
    /// and the file the user knows disappears. Without this window that looked like a file
    /// lost and two strange ones appearing, with no word from the application about why.
    /// </summary>
    public partial class ConflictWindow : ModernWindowBase, INotifyPropertyChanged
    {
        private readonly IRcloneService _rcloneService;
        private readonly ILogger? _logger;
        private readonly string _firstRemote;
        private readonly string _firstPath;
        private readonly string _secondRemote;
        private readonly string _secondPath;

        private bool _isIdle = true;
        private string _statusMessage = string.Empty;

        public ConflictWindow(
            IRcloneService rcloneService,
            ILogger? logger,
            string firstRemote,
            string firstPath,
            string secondRemote,
            string secondPath,
            IReadOnlyList<TwoWayConflict> conflicts)
        {
            InitializeComponent();
            DataContext = this;

            _rcloneService = rcloneService;
            _logger = logger;
            _firstRemote = firstRemote;
            _firstPath = firstPath ?? string.Empty;
            _secondRemote = secondRemote;
            _secondPath = secondPath ?? string.Empty;

            var firstName = Place(firstRemote, _firstPath);
            var secondName = Place(secondRemote, _secondPath);

            Lede = string.Format(LocalizationManager.Instance["ConflictsLede"], firstName, secondName);

            foreach (var conflict in conflicts)
            {
                Rows.Add(new ConflictRow(conflict, firstRemote, secondRemote));
            }
        }

        public ObservableCollection<ConflictRow> Rows { get; } = new ObservableCollection<ConflictRow>();

        public string Lede { get; }

        public bool IsIdle
        {
            get => _isIdle;
            private set { _isIdle = value; OnPropertyChanged(); }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            private set { _statusMessage = value; OnPropertyChanged(); }
        }

        private static string Place(string remote, string path) =>
            string.IsNullOrEmpty(path.Trim('/')) ? remote : $"{remote} „{path.Trim('/')}”";

        private async void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (!IsIdle)
            {
                return;
            }

            var chosen = Rows.Where(r => r.Choice != ConflictRow.KeepBoth).ToList();

            if (chosen.Count == 0)
            {
                Close();
                return;
            }

            IsIdle = false;
            StatusMessage = LocalizationManager.Instance["ConflictsWorking"];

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

                    Rows.Remove(row);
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

            IsIdle = true;

            if (failed == 0 && Rows.All(r => r.Choice == ConflictRow.KeepBoth))
            {
                // Closed by hand while the conflicts were being settled: setting a closed
                // window's result throws, from a handler nothing can catch.
                if (IsLoaded)
                {
                    try
                    {
                        DialogResult = true;
                    }
                    catch (InvalidOperationException)
                    {
                        // Not shown as a dialog.
                    }

                    Close();
                }

                return;
            }

            StatusMessage = failed == 0
                ? string.Format(LocalizationManager.Instance["ConflictsDone"], settled)
                : string.Format(LocalizationManager.Instance["ConflictsSomeFailed"], settled, failed);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
