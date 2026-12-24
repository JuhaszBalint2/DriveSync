using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// What takes up space in a location or a folder: every folder in it, largest first, with how
    /// much of the whole each one is, opened further with a double click. Built from one listing,
    /// so going down and back up costs nothing more. It only reads.
    /// </summary>
    public partial class SpaceWindow : ModernWindowBase
    {
        /// <summary>One row: a folder, or the files lying directly in the folder shown.</summary>
        public sealed class Row
        {
            public string Label { get; init; } = string.Empty;
            public string SizeText { get; init; } = string.Empty;
            public string ShareText { get; init; } = string.Empty;
            public double BarWidth { get; init; }
            public FontWeight Weight { get; init; } = FontWeights.Normal;
            public SpaceNode? Folder { get; init; }
        }

        private const double BarFull = 144;

        private readonly IRcloneService _rcloneService;
        private readonly string _remote;
        private readonly string _path;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private SpaceNode? _root;
        private SpaceNode? _shown;

        public SpaceWindow(IRcloneService rcloneService, string remote, string path)
        {
            InitializeComponent();
            _rcloneService = rcloneService;
            _remote = remote;
            _path = (path ?? string.Empty).Trim('/');

            var place = _path.Length == 0 ? remote : remote + ":" + _path;
            Title = string.Format(LocalizationManager.Instance["SpaceTitle"], place);
            TitleText.Text = Title;

            Loaded += async (_, _) => await ScanAsync();
            Closed += (_, _) => _stop.Cancel();
        }

        private async System.Threading.Tasks.Task ScanAsync()
        {
            var text = LocalizationManager.Instance;
            StatusText.Text = text["SpaceScanning"];
            var progress = new Progress<long>(count =>
                StatusText.Text = string.Format(text["SpaceScanningCount"], count.ToString("N0", CultureInfo.CurrentCulture)));

            try
            {
                _root = await _rcloneService.ScanSpace(_remote, _path, progress, _stop.Token);
                StatusText.Text = string.Format(
                    text["SpaceTotal"],
                    ByteSize.Format(_root.Bytes),
                    _root.Files.ToString("N0", CultureInfo.CurrentCulture));
                Show(_root);
            }
            catch (OperationCanceledException)
            {
                StatusText.Text = text["SpaceStopped"];
            }
            catch (Exception ex)
            {
                StatusText.Text = string.Format(text["SpaceFailed"], ex.Message.Split('\n')[0].Trim());
            }
            finally
            {
                StopButton.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>The rows for one folder of the breakdown: its folders, largest first, then its own files.</summary>
        internal static IReadOnlyList<Row> RowsFor(SpaceNode folder)
        {
            var text = LocalizationManager.Instance;
            var total = Math.Max(1, folder.Bytes);
            var largest = Math.Max(1, folder.Children.Values.Select(c => c.Bytes).DefaultIfEmpty(0).Max());
            largest = Math.Max(largest, folder.OwnBytes);

            Row Make(string label, long bytes, long files, SpaceNode? node, FontWeight weight) => new Row
            {
                Label = label,
                SizeText = ByteSize.Format(bytes),
                ShareText = (bytes * 100.0 / total).ToString(bytes * 100.0 / total < 10 ? "0.0" : "0", CultureInfo.CurrentCulture) + " %",
                BarWidth = Math.Max(bytes > 0 ? 2 : 0, BarFull * bytes / largest),
                Weight = weight,
                Folder = node
            };

            var rows = folder.Children.Values
                .OrderByDescending(c => c.Bytes)
                .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(c => Make(
                    string.Format(text["SpaceFolderRow"], c.Name, c.Files.ToString("N0", CultureInfo.CurrentCulture)),
                    c.Bytes, c.Files, c, FontWeights.SemiBold))
                .ToList();

            if (folder.OwnFiles > 0)
            {
                rows.Add(Make(
                    string.Format(text["SpaceOwnFilesRow"], folder.OwnFiles.ToString("N0", CultureInfo.CurrentCulture)),
                    folder.OwnBytes, folder.OwnFiles, null, FontWeights.Normal));
            }

            return rows;
        }

        private void Show(SpaceNode folder)
        {
            _shown = folder;
            Rows.ItemsSource = RowsFor(folder);
            UpButton.IsEnabled = folder.Parent != null;

            var path = folder.Path;
            var place = _path.Length == 0 ? _remote + ":" : _remote + ":" + _path;
            PlaceText.Text = path.Length == 0
                ? place + "  —  " + ByteSize.Format(folder.Bytes)
                : place + (place.EndsWith(":", StringComparison.Ordinal) ? string.Empty : "/") + path + "  —  " + ByteSize.Format(folder.Bytes);

            if (folder.Bytes == 0 && folder.Files == 0)
            {
                StatusText.Text = LocalizationManager.Instance["UsageEmpty"];
            }
        }

        private void OpenChosen()
        {
            if (Rows.SelectedItem is Row { Folder: { } folder })
            {
                Show(folder);
            }
        }

        private void Rows_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenChosen();

        private void Rows_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                OpenChosen();
                e.Handled = true;
            }
            else if (e.Key == Key.Back && _shown?.Parent != null)
            {
                Show(_shown.Parent);
                e.Handled = true;
            }
        }

        private void Up_Click(object sender, RoutedEventArgs e)
        {
            if (_shown?.Parent != null)
            {
                Show(_shown.Parent);
            }
        }

        private void Stop_Click(object sender, RoutedEventArgs e) => _stop.Cancel();

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
