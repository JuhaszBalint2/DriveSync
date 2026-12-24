// Ported from the WPF app's LogViewerWindow: the same list, the same log, the same preview.
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace DriveSync.WinUI.Views
{
    /// <summary>One change to one file, as the list shows it.</summary>
    public sealed class ChangeRow
    {
        public ChangeRow(SyncChange change, bool preview = false)
        {
            Kind = change.Kind;
            Path = change.Path;
            KindLabel = change.Label ?? SyncChanges.Describe(change.Kind, preview);

            // The folder kept apart from the name, so the name is the part that stands out.
            var cut = Path.LastIndexOf('/');
            Folder = cut < 0 ? string.Empty : Path.Substring(0, cut + 1);
            Name = cut < 0 ? Path : Path.Substring(cut + 1);
        }

        public SyncChangeKind Kind { get; }
        public string Path { get; }
        public string KindLabel { get; }
        public string Folder { get; }
        public string Name { get; }

        public string Icon => Kind switch
        {
            SyncChangeKind.Added => "\uE710",
            SyncChangeKind.Replaced => "\uE72C",
            SyncChangeKind.Deleted => "\uE711",
            SyncChangeKind.SetAside => "\uE7B8",
            SyncChangeKind.Moved => "\uE72A",
            _ => "\uE823"
        };

        public Brush Tint => (Brush)Application.Current.Resources[Kind switch
        {
            SyncChangeKind.Added => "SystemFillColorSuccessBrush",
            SyncChangeKind.Replaced => "SystemFillColorCautionBrush",
            SyncChangeKind.Deleted => "SystemFillColorCriticalBrush",
            SyncChangeKind.SetAside => "AccentTextFillColorPrimaryBrush",
            SyncChangeKind.Moved => "AccentTextFillColorPrimaryBrush",
            _ => "TextFillColorSecondaryBrush"
        }];

        /// <summary>What a screen reader says for the row: what happens, and to which file. A list
        /// row is named after its item, which was otherwise this class's own name.</summary>
        public override string ToString() => $"{KindLabel}: {Path}";
    }

    /// <summary>The changes of one kind, under a heading saying how many.</summary>
    public sealed class ChangeGroup : List<ChangeRow>
    {
        public ChangeGroup(string label, IEnumerable<ChangeRow> rows) : base(rows)
        {
            Label = label;
        }

        public string Label { get; }
        public string Heading => $"{Label} ({Count})";
    }

    public sealed partial class LogViewerView : UserControl
    {
        private readonly string _rawLog;
        private readonly DateTime _timestamp;
        private readonly bool _wasMove;
        private readonly SyncPreview? _preview;
        private readonly string _previewDescription;
        private readonly string? _previewWarning;
        private readonly bool _previewCanSync;
        private List<ChangeRow> _rows = new();
        private bool _showingLog;

        public ModalWindow? Host { get; set; }

        public LogViewerView(string log, DateTime timestamp, bool wasMove, SyncPreview? preview, string description, string? warning, bool canSync)
        {
            InitializeComponent();
            _rawLog = log ?? string.Empty;
            _timestamp = timestamp;
            _wasMove = wasMove;
            _preview = preview;
            _previewDescription = description ?? string.Empty;
            _previewWarning = warning;
            _previewCanSync = canSync;
            Loaded += (_, _) => Fill();
        }

        private bool IsPreview => _preview != null;

        private void Fill()
        {
            if (_preview != null)
            {
                // What could not be read is listed too: it is part of the answer.
                var problems = _preview.Problems.Select(path =>
                    new SyncChange(SyncChangeKind.KeptNewer, path, LocalizationManager.Instance["PreviewProblems"]));
                Show(_preview.Changes.Concat(problems).ToList());

                if (!string.IsNullOrWhiteSpace(_previewWarning))
                {
                    Warning.Message = _previewWarning;
                    Warning.IsOpen = true;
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
                : string.Format(LocalizationManager.Instance["WhatChangedWhen"], _timestamp.ToString("yyyy-MM-dd HH:mm:ss"));

            ShowView(showingLog: false);
        }

        private void Show(IReadOnlyList<SyncChange> changes)
        {
            _rows = changes.Select(change => new ChangeRow(change, IsPreview)).ToList();

            // Grouped by what happened, in the order the kinds are declared.
            Groups.Source = _rows.GroupBy(r => r.KindLabel).Select(g => new ChangeGroup(g.Key, g)).ToList();

            // Given to the list here, now that there is something in it. The binding in the
            // markup is made once, while the window is built, before any of this was known,
            // and left the list empty under a summary that counted what was in it.
            ChangeList.ItemsSource = Groups.View;

            var counts = SyncChanges.Summarise(changes.Where(c => c.Label == null || c.Kind != SyncChangeKind.KeptNewer).ToList());
            SummaryText.Text = _rows.Count == 0
                ? LocalizationManager.Instance[IsPreview ? "PreviewNothingShort" : "WhatChangedNothingShort"]
                : IsPreview ? string.Format(LocalizationManager.Instance["PreviewSummary"], counts) : counts;

            if (_rows.Count == 0)
            {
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
            LogPanel.Visibility = showingLog ? Visibility.Visible : Visibility.Collapsed;
            HeadingText.Text = LocalizationManager.Instance[showingLog ? "SyncLogTitle" : IsPreview ? "PreviewTitle" : "WhatChangedTitle"];
            SummaryText.Visibility = showingLog ? Visibility.Collapsed : Visibility.Visible;
            ViewToggleButton.Content = LocalizationManager.Instance[showingLog ? "WhatChangedShowList" : "WhatChangedShowLog"];
            if (showingLog)
            {
                LogScroller.ChangeView(0, 0, null, true);
            }
        }

        private void ViewToggleButton_Click(object sender, RoutedEventArgs e) => ShowView(!_showingLog);

        private async void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Whichever of the two is on screen.
                var text = _showingLog ? _rawLog : AsText();
                if (string.IsNullOrWhiteSpace(text))
                {
                    return;
                }

                var package = new DataPackage();
                package.SetText(text);
                Clipboard.SetContent(package);
                await ThemedMessageBox.ShowAsync(LocalizationManager.Instance["LogCopied"], LocalizationManager.Instance["Success"],
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                await ThemedMessageBox.ShowAsync(string.Format(LocalizationManager.Instance["LogCopyFailed"], ex.Message),
                    LocalizationManager.Instance["Error"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FileSavePicker
            {
                SuggestedFileName = _showingLog ? $"DriveSync_Log_{_timestamp:yyyy-MM-dd_HH-mm-ss}" : $"DriveSync_{_timestamp:yyyy-MM-dd_HH-mm-ss}"
            };
            picker.FileTypeChoices.Add(_showingLog ? "Log" : "Text", new List<string> { _showingLog ? ".log" : ".txt" });
            picker.FileTypeChoices.Add(_showingLog ? "Text" : "Log", new List<string> { _showingLog ? ".txt" : ".log" });
            WinRT.Interop.InitializeWithWindow.Initialize(picker, Ui.Handle(Host ?? Ui.Front));

            var file = await picker.PickSaveFileAsync();
            if (file == null)
            {
                return;
            }

            try
            {
                await File.WriteAllTextAsync(file.Path, _showingLog ? _rawLog : AsText());
                await ThemedMessageBox.ShowAsync(LocalizationManager.Instance["LogExported"], LocalizationManager.Instance["Success"],
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                await ThemedMessageBox.ShowAsync(string.Format(LocalizationManager.Instance["LogExportFailed"], ex.Message),
                    LocalizationManager.Instance["Error"], MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string AsText()
        {
            var lines = new List<string>
            {
                LocalizationManager.Instance[IsPreview ? "PreviewTitle" : "WhatChangedTitle"],
                IsPreview ? _previewDescription : string.Format(LocalizationManager.Instance["WhatChangedWhen"], _timestamp.ToString("yyyy-MM-dd HH:mm:ss")),
                string.Empty
            };

            if (IsPreview && !string.IsNullOrWhiteSpace(_previewWarning))
            {
                lines.Insert(2, _previewWarning);
            }

            if (_rows.Count == 0)
            {
                lines.Add(NothingChangedText.Text);
            }

            foreach (var group in _rows.GroupBy(row => row.KindLabel))
            {
                lines.Add($"{group.Key} ({group.Count()})");
                lines.AddRange(group.Select(row => "    " + row.Path));
                lines.Add(string.Empty);
            }

            return string.Join(Environment.NewLine, lines).TrimEnd();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Host?.Close();

        private void SyncNowButton_Click(object sender, RoutedEventArgs e)
        {
            if (Host != null)
            {
                Host.DialogResult = true;
            }
        }
    }

    /// <summary>What a run changed, or before a sync what it would change, as a window of its own.</summary>
    public sealed class LogViewerWindow : ModalWindow
    {
        public LogViewerWindow(string log, DateTime timestamp, bool wasMove = false)
            : this(log, timestamp, wasMove, null, string.Empty, null, false)
        {
        }

        private LogViewerWindow(string log, DateTime timestamp, bool wasMove, SyncPreview? preview, string description, string? warning, bool canSync)
        {
            Content = new LogViewerView(log, timestamp, wasMove, preview, description, warning, canSync) { Host = this };
            Title = LocalizationManager.Instance[preview != null ? "PreviewTitle" : "WhatChangedTitle"];
            SizeTo(880, 580);
            Resizable = true;
        }

        public static LogViewerWindow ForPreview(SyncPreview preview, string description, string? warning, bool canSync) =>
            new LogViewerWindow(preview?.Log ?? string.Empty, DateTime.Now, false, preview, description, warning, canSync);
    }
}
