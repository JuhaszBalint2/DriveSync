using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using FontAwesome.Sharp;
using Microsoft.Win32;

namespace DriveSync.WPF.Views
{
    /// <summary>One file in the list of what a sync did.</summary>
    public sealed class ChangeRow
    {
        public ChangeRow(SyncChange change, bool preview = false)
        {
            Kind = change.Kind;
            Path = change.Path;
            KindLabel = change.Label ?? SyncChanges.Describe(change.Kind, preview);

            // The folder is kept apart from the file's own name so the name can be the part
            // that stands out. Most of a long list is the same few folders repeated.
            var cut = Path.LastIndexOf('/');
            Folder = cut < 0 ? string.Empty : Path.Substring(0, cut + 1);
            Name = cut < 0 ? Path : Path.Substring(cut + 1);
        }

        public SyncChangeKind Kind { get; }

        public string Path { get; }

        public string KindLabel { get; }

        public string Folder { get; }

        public string Name { get; }

        public IconChar Icon => Kind switch
        {
            SyncChangeKind.Added => IconChar.Plus,
            SyncChangeKind.Replaced => IconChar.ArrowRotateRight,
            SyncChangeKind.Deleted => IconChar.Xmark,
            SyncChangeKind.SetAside => IconChar.BoxArchive,
            SyncChangeKind.Moved => IconChar.ArrowRight,
            _ => IconChar.Clock
        };

        /// <summary>
        /// A colour by meaning rather than by decoration: what arrived is a good outcome, what
        /// went for good is the one worth a red mark, and a version kept for restoring sits
        /// between the two.
        /// </summary>
        public Brush Tint
        {
            get
            {
                var key = Kind switch
                {
                    SyncChangeKind.Added => "SuccessBrush",
                    SyncChangeKind.Replaced => "WarningBrush",
                    SyncChangeKind.Deleted => "ErrorBrush",
                    SyncChangeKind.SetAside => "AccentTextBrush",
                    SyncChangeKind.Moved => "AccentTextBrush",
                    _ => "TextSecondaryBrush"
                };

                return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
            }
        }
    }

    /// <summary>
    /// What one sync did, as a list of files, with everything rclone wrote kept a click away.
    ///
    /// The log itself is the record and is still here in full, but it is not an answer to the
    /// question people actually have after a sync, which is what happened to their files. The
    /// list is that answer, and it comes out of the same log.
    /// </summary>
    public partial class LogViewerWindow : ModernWindowBase
    {
        private readonly string _rawLog;
        private readonly DateTime _timestamp;
        private readonly bool _wasMove;
        private bool _showingLog;

        // Set when this shows what a sync would do, before it runs.
        private SyncPreview? _preview;
        private string _previewDescription = string.Empty;
        private string? _previewWarning;
        private bool _previewCanSync;

        public LogViewerWindow(string log, DateTime timestamp, bool wasMove = false)
        {
            InitializeComponent();

            _rawLog = log ?? string.Empty;
            _timestamp = timestamp;
            _wasMove = wasMove;

            Loaded += Window_Loaded;
        }

        /// <summary>
        /// What a sync would do, before it runs, from a trial run that changed nothing: the same
        /// list as afterwards, with "Sync now" to go ahead. Shown as a dialog, which says true
        /// when the user chose to sync.
        /// </summary>
        /// <param name="description">Which places, and how, for the line at the bottom.</param>
        /// <param name="warning">Something to read before going ahead, or null.</param>
        /// <param name="canSync">False when going ahead would not do what the list shows.</param>
        public static LogViewerWindow ForPreview(SyncPreview preview, string description, string? warning, bool canSync)
        {
            var window = new LogViewerWindow(preview?.Log ?? string.Empty, DateTime.Now)
            {
                _preview = preview,
                _previewDescription = description ?? string.Empty,
                _previewWarning = warning,
                _previewCanSync = canSync
            };

            window.Title = LocalizationManager.Instance["PreviewTitle"];
            return window;
        }

        private bool IsPreview => _preview != null;

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_preview != null)
            {
                // What could not be read is listed too: it is part of the answer.
                var problems = _preview.Problems.Select(path =>
                    new SyncChange(SyncChangeKind.KeptNewer, path, LocalizationManager.Instance["PreviewProblems"]));
                Show(_preview.Changes.Concat(problems).ToList());

                if (!string.IsNullOrWhiteSpace(_previewWarning))
                {
                    WarningText.Text = _previewWarning;
                    WarningPanel.Visibility = Visibility.Visible;
                }

                SyncNowButton.Visibility = Visibility.Visible;
                SyncNowButton.IsEnabled = _previewCanSync && _preview.Changes.Count > 0;
            }
            else
            {
                Show(SyncChanges.Parse(_rawLog, _wasMove));
            }

            LogTextBlock.Text = string.IsNullOrWhiteSpace(_rawLog)
                ? LocalizationManager.Instance["NoLogForSync"]
                : _rawLog.Replace("\r\n", "\n").Trim();

            TimestampText.Text = IsPreview
                ? _previewDescription
                : string.Format(
                    LocalizationManager.Instance["WhatChangedWhen"],
                    _timestamp.ToString("yyyy-MM-dd HH:mm:ss"));

            ShowView(showingLog: false);
        }

        private void Show(IReadOnlyList<SyncChange> changes)
        {
            var rows = changes.Select(change => new ChangeRow(change, IsPreview)).ToList();

            // Grouped by what happened, in the order the kinds are declared, which runs from
            // what arrived to what was left alone.
            var view = new CollectionViewSource { Source = rows };
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ChangeRow.KindLabel)));
            ChangeList.ItemsSource = view.View;

            // Before a sync the counts are said to be of a trial run: "2 removed" alone reads as
            // something already done.
            var counts = SyncChanges.Summarise(changes.Where(c => c.Label == null || c.Kind != SyncChangeKind.KeptNewer).ToList());
            SummaryText.Text = rows.Count == 0
                ? LocalizationManager.Instance[IsPreview ? "PreviewNothingShort" : "WhatChangedNothingShort"]
                : IsPreview ? string.Format(LocalizationManager.Instance["PreviewSummary"], counts) : counts;

            if (rows.Count == 0)
            {
                // A run can legitimately change nothing, and a log can also be missing or hold
                // nothing readable. Those are different things to be told. Before a sync, a move
                // done in one step lists no files, which is not the same as doing nothing.
                NothingChangedText.Text = LocalizationManager.Instance[
                    IsPreview
                        ? (_preview!.WholeFolderMove ? "PreviewWholeFolderMove" : "PreviewNothing")
                        : string.IsNullOrWhiteSpace(_rawLog) ? "NoLogForSync" : "WhatChangedNothing"];
                NothingChangedText.Visibility = Visibility.Visible;
                ChangeList.Visibility = Visibility.Collapsed;
            }
            else
            {
                NothingChangedText.Visibility = Visibility.Collapsed;
                ChangeList.Visibility = Visibility.Visible;
            }
        }

        private void ShowView(bool showingLog)
        {
            _showingLog = showingLog;

            ChangesPanel.Visibility = showingLog ? Visibility.Collapsed : Visibility.Visible;
            LogScroller.Visibility = showingLog ? Visibility.Visible : Visibility.Collapsed;

            HeadingText.Text = LocalizationManager.Instance[
                showingLog ? "SyncLogTitle" : IsPreview ? "PreviewTitle" : "WhatChangedTitle"];
            SummaryText.Visibility = showingLog ? Visibility.Collapsed : Visibility.Visible;
            ViewToggleButton.Content = LocalizationManager.Instance[
                showingLog ? "WhatChangedShowList" : "WhatChangedShowLog"];

            if (showingLog)
            {
                LogScroller.ScrollToTop();
                LogScroller.ScrollToLeftEnd();
            }
        }

        private void ViewToggleButton_Click(object sender, RoutedEventArgs e)
        {
            ShowView(!_showingLog);
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Whichever of the two is on screen: someone reading the list wants the list,
                // and someone who opened the log wants the log, usually to send it on.
                var text = _showingLog ? _rawLog : AsText();

                if (string.IsNullOrWhiteSpace(text))
                {
                    return;
                }

                Clipboard.SetText(text);
                ThemedMessageBox.Show(LocalizationManager.Instance["LogCopied"], LocalizationManager.Instance["Success"],
                              MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(string.Format(LocalizationManager.Instance["LogCopyFailed"], ex.Message), LocalizationManager.Instance["Error"],
                              MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt|Log files (*.log)|*.log|All files (*.*)|*.*",
                DefaultExt = _showingLog ? ".log" : ".txt",
                FileName = _showingLog
                    ? $"DriveSync_Log_{_timestamp:yyyy-MM-dd_HH-mm-ss}"
                    : $"DriveSync_{_timestamp:yyyy-MM-dd_HH-mm-ss}"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                File.WriteAllText(dialog.FileName, _showingLog ? _rawLog : AsText());
                ThemedMessageBox.Show(LocalizationManager.Instance["LogExported"], LocalizationManager.Instance["Success"],
                              MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(string.Format(LocalizationManager.Instance["LogExportFailed"], ex.Message), LocalizationManager.Instance["Error"],
                              MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>The list as plain text, for copying out or saving.</summary>
        private string AsText()
        {
            var lines = new List<string>
            {
                LocalizationManager.Instance[IsPreview ? "PreviewTitle" : "WhatChangedTitle"],
                IsPreview
                    ? _previewDescription
                    : string.Format(
                        LocalizationManager.Instance["WhatChangedWhen"],
                        _timestamp.ToString("yyyy-MM-dd HH:mm:ss")),
                string.Empty
            };

            if (IsPreview && !string.IsNullOrWhiteSpace(_previewWarning))
            {
                lines.Insert(2, _previewWarning);
            }

            var rows = ChangeList.ItemsSource?.OfType<ChangeRow>().ToList() ?? new List<ChangeRow>();

            if (rows.Count == 0)
            {
                lines.Add(NothingChangedText.Text);
            }

            foreach (var group in rows.GroupBy(row => row.KindLabel))
            {
                lines.Add($"{group.Key} ({group.Count()})");
                lines.AddRange(group.Select(row => "    " + row.Path));
                lines.Add(string.Empty);
            }

            return string.Join(Environment.NewLine, lines).TrimEnd();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void SyncNowButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                DialogResult = true;
            }
            catch (InvalidOperationException)
            {
                // Not opened as a dialog; nothing waits for the answer.
            }

            Close();
        }
    }
}
