using System;
using System.Linq;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DriveSync.WPF.Localization;
using DriveSync.WPF.ViewModels;

namespace DriveSync.WPF.Views
{
    public partial class DirectoryBrowserDialog : ModernWindowBase
    {
        private const string PlayGeometry = "M8,5.14V19.14L19,12.14L8,5.14Z";
        private const string PauseGeometry = "M14,19H18V5H14M6,19H10V5H6V19Z";

        private const string VolumeGeometry =
            "M14,3.23V5.29C16.89,6.15 19,8.83 19,12C19,15.17 16.89,17.84 14,18.7V20.77C18,19.86 21,16.28 21,12C21,7.72 18,4.14 14,3.23M16.5,12C16.5,10.23 15.5,8.71 14,7.97V16C15.5,15.29 16.5,13.76 16.5,12M3,9V15H7L12,20V4L7,9H3Z";

        private const string MutedGeometry =
            "M12,4L9.91,6.09L12,8.18M4.27,3L3,4.27L7.73,9H3V15H7L12,20V13.27L16.25,17.53C15.58,18.04 14.83,18.46 14,18.7V20.77C15.38,20.45 16.63,19.82 17.68,18.96L19.73,21L21,19.73L12,10.73M19,12C19,12.94 18.8,13.82 18.46,14.64L19.97,16.15C20.62,14.91 21,13.5 21,12C21,7.72 18,4.14 14,3.23V5.29C16.89,6.15 19,8.83 19,12M16.5,12C16.5,10.23 15.5,8.71 14,7.97V10.18L16.45,12.63C16.5,12.43 16.5,12.21 16.5,12Z";

        private const double DefaultVolume = 0.6;

        private readonly DirectoryBrowserViewModel _viewModel;
        private readonly DispatcherTimer _positionTimer;

        private CancellationTokenSource? _playbackCts;
        private bool _isDraggingPosition;

        /// <summary>
        /// Set while the position timer writes into the slider, so those writes are not
        /// mistaken for the user scrubbing and turned back into a seek.
        /// </summary>
        private bool _suppressSliderSync;
        private bool _isPaused;
        private bool _isMuted;

        private readonly DispatcherTimer _clickTimer;
        private FullScreenPreviewWindow? _fullScreenWindow;
        private Panel? _previewHostParent;
        private int _previewHostIndex;

        public string SelectedPath => _viewModel.SelectedPath;

        public DirectoryBrowserDialog(DirectoryBrowserViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = viewModel;

            _positionTimer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _positionTimer.Tick += PositionTimer_Tick;

            // Click-to-pause waits out the double-click window, so enlarging with a
            // double-click does not also pause the video on the way.
            _clickTimer = new DispatcherTimer(DispatcherPriority.Input)
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _clickTimer.Tick += ClickTimer_Tick;

            // Moving to another entry (or another folder) must not leave a video playing.
            _viewModel.PropertyChanged += ViewModelPropertyChanged;

            // DialogResult cannot be set before the window is shown, so a missing remote
            // is reported once the dialog is actually up.
            if (string.IsNullOrWhiteSpace(viewModel.RemoteName))
            {
                Loaded += WarnAndCloseWhenNoRemote;
            }
        }

        private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DirectoryBrowserViewModel.SelectedItem))
            {
                StopPlayback();
            }
        }

        private void WarnAndCloseWhenNoRemote(object sender, RoutedEventArgs e)
        {
            Loaded -= WarnAndCloseWhenNoRemote;

            ThemedMessageBox.Show(
                _viewModel.IsSourceRemote
                    ? LocalizationManager.Instance["PleaseSelectSourceRemoteFirst"]
                    : LocalizationManager.Instance["PleaseSelectTargetRemoteFirst"],
                LocalizationManager.Instance["Error"],
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            DialogResult = false;
        }

        // ---------- browsing ----------

        /// <summary>Double-clicking a folder drills into it, as in a file manager.</summary>
        private void EntryList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is not DependencyObject source)
            {
                return;
            }

            // Ignore double-clicks landing on empty space rather than on a row.
            var container = ItemsControl.ContainerFromElement(EntryList, source) as ListBoxItem;
            if (container?.DataContext is BrowserItem item && item.IsDir)
            {
                _viewModel.OpenItemCommand.Execute(item);
            }
        }

        /// <summary>
        /// Clicking the empty space around the entries lets go of whatever was highlighted.
        ///
        /// A selection that cannot be dropped is a small trap: the preview stays open on a
        /// file the user has moved on from, and the actions that act on the highlighted entry
        /// stay armed. Clicking nothing is the obvious way to mean nothing.
        /// </summary>
        private void EntryList_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source &&
                ItemsControl.ContainerFromElement(EntryList, source) is ListBoxItem)
            {
                return;
            }

            EntryList.UnselectAll();
        }

        /// <summary>
        /// The right button highlights what it lands on before the menu opens, and lets go
        /// when it lands on nothing.
        ///
        /// Without this the menu acted on whatever happened to be highlighted already, which
        /// with Delete on that menu meant a right click on one file could offer to delete a
        /// different one.
        /// </summary>
        private void EntryList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is not DependencyObject source)
            {
                return;
            }

            var container = ItemsControl.ContainerFromElement(EntryList, source) as ListBoxItem;

            if (container == null)
            {
                EntryList.UnselectAll();
                return;
            }

            // A right click inside what is already highlighted keeps all of it, so the menu
            // can act on the lot; anywhere else it starts again from that one entry.
            if (!container.IsSelected)
            {
                EntryList.SelectedItem = container.DataContext as BrowserItem;
            }
        }

        private void EntryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _viewModel.SetSelection(EntryList.SelectedItems.OfType<BrowserItem>());
        }

        /// <summary>
        /// Files and folders dragged in from outside land in the folder on screen, or in a folder
        /// they are dropped on. While the drag is over the list it says which, because otherwise
        /// where the files went is a guess until the listing reappears.
        /// </summary>
        private void EntryList_DragOver(object sender, DragEventArgs e)
        {
            var paths = DroppedPaths(e);

            if (paths.Length == 0 || _viewModel.IsLoading)
            {
                e.Effects = DragDropEffects.None;
                DropHint.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return;
            }

            var into = FolderUnder(e);

            DropHintText.Text = string.Format(
                LocalizationManager.Instance[paths.Length == 1 ? "DropOne" : "DropMany"],
                paths.Length == 1
                    ? System.IO.Path.GetFileName(paths[0].TrimEnd('\\'))
                    : paths.Length.ToString(),
                into?.Name ?? _viewModel.HereName);

            DropHint.Visibility = Visibility.Visible;

            // Copied rather than moved: the files stay where they were, which is what dragging
            // into a storage location means and what the upload actually does.
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }

        private void EntryList_DragLeave(object sender, DragEventArgs e)
        {
            DropHint.Visibility = Visibility.Collapsed;
        }

        private async void EntryList_Drop(object sender, DragEventArgs e)
        {
            DropHint.Visibility = Visibility.Collapsed;

            var paths = DroppedPaths(e);

            if (paths.Length == 0)
            {
                return;
            }

            e.Handled = true;

            try
            {
                await _viewModel.AddFromOutside(paths, FolderUnder(e)?.FullPath);
            }
            catch (Exception)
            {
                // Nothing thrown here can be handled, and this runs with nobody waiting on it:
                // letting it out would end the application rather than the upload. What went
                // wrong has already been put on screen by the operation itself.
            }
        }

        /// <summary>The real files and folders being dragged, if that is what is being dragged.</summary>
        private static string[] DroppedPaths(DragEventArgs e) =>
            e.Data?.GetDataPresent(DataFormats.FileDrop) == true
                ? e.Data.GetData(DataFormats.FileDrop) as string[] ?? Array.Empty<string>()
                : Array.Empty<string>();

        /// <summary>The folder the pointer is over, if it is over one.</summary>
        private BrowserItem FolderUnder(DragEventArgs e)
        {
            if (e.OriginalSource is not DependencyObject source)
            {
                return null;
            }

            var container = ItemsControl.ContainerFromElement(EntryList, source) as ListBoxItem;

            return container?.DataContext is BrowserItem item && item.IsDir ? item : null;
        }

        private void EntryList_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    if (EntryList.SelectedItem is BrowserItem selected && selected.IsDir)
                    {
                        _viewModel.OpenItemCommand.Execute(selected);
                        e.Handled = true;
                    }
                    break;

                case Key.Back:
                    if (_viewModel.CanGoUp)
                    {
                        _viewModel.GoUpCommand.Execute(null);
                        e.Handled = true;
                    }
                    break;

                case Key.F11:
                    ToggleFullScreen();
                    e.Handled = true;
                    break;

                // The keys Explorer uses, for the same things.
                case Key.Delete:
                    if (_viewModel.HasSelection)
                    {
                        _viewModel.DeleteSelectedCommand.Execute(null);
                        e.Handled = true;
                    }
                    break;

                case Key.F2:
                    if (_viewModel.HasSingleSelection)
                    {
                        _viewModel.RenameSelectedCommand.Execute(null);
                        e.Handled = true;
                    }
                    break;
            }
        }

        // ---------- playback ----------

        /// <summary>
        /// Playback is always an explicit choice: nothing is streamed until this is clicked.
        /// </summary>
        /// <summary>
        /// Puts a link to the selected file on the clipboard, where the provider offers one,
        /// after asking how long it should work: a link handed to someone for a day need not
        /// stay open to anyone who finds it later.
        /// </summary>
        private void ShareLinkButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement button)
            {
                return;
            }

            var menu = new System.Windows.Controls.ContextMenu
            {
                PlacementTarget = button,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
            };

            void Offer(string headerKey, string? expire, string? labelKey)
            {
                var item = new System.Windows.Controls.MenuItem
                {
                    Header = LocalizationManager.Instance[headerKey]
                };

                item.Click += async (_, _) =>
                {
                    try
                    {
                        await _viewModel.CopyShareLinkAsync(
                            CancellationToken.None,
                            expire,
                            labelKey == null ? null : LocalizationManager.Instance[labelKey]);
                    }
                    catch (Exception ex)
                    {
                        Serilog.Log.Error(ex, "Could not copy a share link");
                    }
                };

                menu.Items.Add(item);
            }

            Offer("LinkNoExpiry", null, null);
            menu.Items.Add(new System.Windows.Controls.Separator());
            Offer("LinkExpires1Day", "1d", "Duration1Day");
            Offer("LinkExpires7Days", "7d", "Duration7Days");
            Offer("LinkExpires30Days", "30d", "Duration30Days");

            menu.IsOpen = true;
        }

        private async void PlayOverlayButton_Click(object sender, RoutedEventArgs e)
        {
            // Nothing may escape an async void handler: an exception here has no caller to
            // catch it and ends the application rather than the preview.
            try
            {
                await StartPlaybackAsync();
            }
            catch (OperationCanceledException)
            {
                // The user moved on to something else.
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Could not start playback");
                _viewModel.PreviewMessage = LocalizationManager.Instance["BrowserPlaybackFailed"];
                _viewModel.IsPlaybackActive = false;
            }
        }

        private async Task StartPlaybackAsync()
        {
            _playbackCts?.Cancel();
            var cts = new CancellationTokenSource();
            _playbackCts = cts;

            _viewModel.PreviewMessage = LocalizationManager.Instance["BrowserOpeningStream"];

            string? url;
            try
            {
                url = await _viewModel.GetPlaybackUrlAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (cts.Token.IsCancellationRequested || !ReferenceEquals(_playbackCts, cts))
            {
                return;
            }

            if (string.IsNullOrEmpty(url))
            {
                _viewModel.PreviewMessage = LocalizationManager.Instance["BrowserPlaybackFailed"];
                return;
            }

            _viewModel.PreviewMessage = null;
            _viewModel.IsPlaybackActive = true;

            _isPaused = false;
            VideoPlayer.Volume = _isMuted ? 0 : DefaultVolume;
            VideoPlayer.Source = new Uri(url, UriKind.Absolute);
            VideoPlayer.Play();

            SetPlayPauseIcon(playing: true);
            _positionTimer.Start();
        }

        private void StopPlayback()
        {
            _playbackCts?.Cancel();
            _positionTimer.Stop();
            _clickTimer.Stop();

            try
            {
                VideoPlayer.Stop();
                VideoPlayer.Close();
                VideoPlayer.Source = null;
            }
            catch
            {
                // The player was never opened, or is already torn down.
            }

            _isPaused = false;
            _isDraggingPosition = false;
            _viewModel.IsPlaybackActive = false;

            _suppressSliderSync = true;
            try
            {
                PositionSlider.Value = 0;
                PositionSlider.Maximum = 1;
            }
            finally
            {
                _suppressSliderSync = false;
            }

            PlaybackTimeText.Text = string.Empty;
            SetPlayPauseIcon(playing: true);
        }

        private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isPaused)
            {
                VideoPlayer.Play();
                _isPaused = false;
            }
            else
            {
                VideoPlayer.Pause();
                _isPaused = true;
            }

            SetPlayPauseIcon(!_isPaused);
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            StopPlayback();
        }

        private void MuteButton_Click(object sender, RoutedEventArgs e)
        {
            _isMuted = !_isMuted;
            VideoPlayer.Volume = _isMuted ? 0 : DefaultVolume;

            MuteIcon.Data = Geometry.Parse(_isMuted ? MutedGeometry : VolumeGeometry);
            MuteButton.ToolTip = LocalizationManager.Instance[_isMuted ? "BrowserUnmute" : "BrowserMute"];
        }

        private void PositionSlider_DragStarted(object sender, DragStartedEventArgs e)
        {
            _isDraggingPosition = true;
        }

        private void PositionSlider_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            _isDraggingPosition = false;
            Seek(PositionSlider.Value);
        }

        /// <summary>
        /// The seek path for every input: clicking the track, dragging the thumb, and the
        /// arrow keys all land here. Relying on DragCompleted alone missed plain clicks.
        /// </summary>
        private void PositionSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressSliderSync)
            {
                return;
            }

            Seek(e.NewValue);
        }

        private void Seek(double seconds)
        {
            if (VideoPlayer.Source == null)
            {
                return;
            }

            VideoPlayer.Position = TimeSpan.FromSeconds(seconds);
            UpdatePlaybackTime();
        }

        private void VideoSurface_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (VideoPlayer.Source == null)
            {
                return;
            }

            _clickTimer.Stop();

            // The second click of a double-click is the enlarge gesture; let it bubble
            // to PreviewHost and drop the pending pause.
            if (e.ClickCount == 1)
            {
                _clickTimer.Start();
            }
        }

        private void ClickTimer_Tick(object? sender, EventArgs e)
        {
            _clickTimer.Stop();

            if (VideoPlayer.Source != null)
            {
                PlayPauseButton_Click(this, new RoutedEventArgs());
            }
        }

        // ---------- full screen ----------

        private void FullScreenButton_Click(object sender, RoutedEventArgs e)
        {
            ToggleFullScreen();
        }

        private void PreviewHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 && _viewModel.CanFullScreenPreview)
            {
                e.Handled = true;
                ToggleFullScreen();
            }
        }

        /// <summary>
        /// Moves the whole preview container into a borderless window and back again.
        /// Nothing is recreated, so a playing video carries on from where it was.
        /// </summary>
        private void ToggleFullScreen()
        {
            if (_fullScreenWindow != null)
            {
                _fullScreenWindow.Close();
                return;
            }

            if (!_viewModel.CanFullScreenPreview)
            {
                return;
            }

            if (PreviewHost.Parent is not Panel parent)
            {
                return;
            }

            _previewHostParent = parent;
            _previewHostIndex = parent.Children.IndexOf(PreviewHost);

            // Bindings inside the container resolve through DataContext inheritance, which
            // would break once it is detached, so pin it before the move.
            PreviewHost.DataContext = _viewModel;
            parent.Children.Remove(PreviewHost);

            // The player keeps its position across the move only because the element
            // declares UnloadedBehavior="Manual"; the default would stop and rewind it
            // the moment it leaves the dialog's visual tree. StopPlayback() in OnClosed
            // is what tears it down instead.
            var window = new FullScreenPreviewWindow
            {
                Owner = this,
                DataContext = _viewModel
            };
            window.SetContent(PreviewHost);
            window.Closed += FullScreenWindowClosed;
            _fullScreenWindow = window;
            window.Show();
            window.Activate();
        }

        private void FullScreenWindowClosed(object? sender, EventArgs e)
        {
            var window = _fullScreenWindow;
            if (window == null)
            {
                return;
            }

            _fullScreenWindow = null;
            window.Closed -= FullScreenWindowClosed;
            window.ClearContent();

            var parent = _previewHostParent;
            if (parent != null && !parent.Children.Contains(PreviewHost))
            {
                var index = Math.Min(Math.Max(_previewHostIndex, 0), parent.Children.Count);
                parent.Children.Insert(index, PreviewHost);
            }

            _previewHostParent = null;
            Activate();
        }

        private void VideoPlayer_MediaOpened(object sender, RoutedEventArgs e)
        {
            if (VideoPlayer.NaturalDuration.HasTimeSpan)
            {
                var total = VideoPlayer.NaturalDuration.TimeSpan.TotalSeconds;

                _suppressSliderSync = true;
                try
                {
                    PositionSlider.Maximum = total > 0 ? total : 1;
                }
                finally
                {
                    _suppressSliderSync = false;
                }
            }

            UpdatePlaybackTime();
        }

        private void VideoPlayer_MediaEnded(object sender, RoutedEventArgs e)
        {
            // Rewind and hold on the first frame rather than tearing the player down.
            VideoPlayer.Pause();
            VideoPlayer.Position = TimeSpan.Zero;
            _isPaused = true;
            SetPlayPauseIcon(playing: false);
            UpdatePlaybackTime();
        }

        private void VideoPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            StopPlayback();
            _viewModel.PreviewMessage = LocalizationManager.Instance["BrowserPlaybackFailed"];
        }

        private void PositionTimer_Tick(object? sender, EventArgs e)
        {
            if (_isDraggingPosition)
            {
                return;
            }

            if (VideoPlayer.NaturalDuration.HasTimeSpan)
            {
                var total = VideoPlayer.NaturalDuration.TimeSpan.TotalSeconds;

                _suppressSliderSync = true;
                try
                {
                    // Some containers only report their length after playback starts; until
                    // then Maximum stays at 1 and the whole bar covers a single second.
                    if (total > 0 && Math.Abs(PositionSlider.Maximum - total) > 0.5)
                    {
                        PositionSlider.Maximum = total;
                    }

                    PositionSlider.Value = VideoPlayer.Position.TotalSeconds;
                }
                finally
                {
                    _suppressSliderSync = false;
                }
            }

            UpdatePlaybackTime();
        }

        private void UpdatePlaybackTime()
        {
            var position = VideoPlayer.Position;
            var total = VideoPlayer.NaturalDuration.HasTimeSpan
                ? VideoPlayer.NaturalDuration.TimeSpan
                : TimeSpan.Zero;

            PlaybackTimeText.Text = total > TimeSpan.Zero
                ? Format(position) + " / " + Format(total)
                : Format(position);
        }

        private static string Format(TimeSpan value)
        {
            return value.TotalHours >= 1
                ? value.ToString(@"h\:mm\:ss")
                : value.ToString(@"m\:ss");
        }

        private void SetPlayPauseIcon(bool playing)
        {
            PlayPauseIcon.Data = Geometry.Parse(playing ? PauseGeometry : PlayGeometry);
            PlayPauseButton.ToolTip =
                LocalizationManager.Instance[playing ? "BrowserPause" : "BrowserPlay"];
        }

        // ---------- dialog result ----------

        private void SelectButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        protected override void OnClosed(EventArgs e)
        {
            _viewModel.PropertyChanged -= ViewModelPropertyChanged;
            _fullScreenWindow?.Close();
            StopPlayback();
            _viewModel.Cleanup();
            base.OnClosed(e);
        }
    }
}
