// Ported from the WPF app's DirectoryBrowserDialog: the same browsing, choosing and working
// with files, on WinUI's own controls. Playing a video uses Windows' media player and its
// own controls; full screen takes the window to full screen with the preview filling it.
using System.ComponentModel;
using System.Windows.Input;
using DriveSync.WPF.Localization;
using DriveSync.WPF.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;

namespace DriveSync.WinUI.Views
{
    public sealed partial class DirectoryBrowserView : UserControl
    {
        private const double DefaultVolume = 0.6;

        private readonly MediaPlayer _player = new() { Volume = DefaultVolume };
        private readonly DispatcherTimer _filterDelay = new() { Interval = TimeSpan.FromMilliseconds(180) };

        private CancellationTokenSource? _playbackCts;
        private bool _fullScreen;
        private OverlappedPresenter? _windowedPresenter;
        private int _previewHostIndex;
        private bool _syncingSelection;
        private bool _syncingFilter;

        private DataPackageView? _dragView;
        private string[] _dragPaths = Array.Empty<string>();

        private bool _splitting;
        private double _splitStartX;
        private double _splitStartWidth;

        public DirectoryBrowserViewModel VM { get; }

        public ModalWindow? Host { get; set; }

        public DirectoryBrowserView(DirectoryBrowserViewModel viewModel)
        {
            VM = viewModel;
            InitializeComponent();

            VideoPlayer.SetMediaPlayer(_player);
            _player.MediaFailed += (_, _) => Ui.Dispatcher.BeginInvoke(() =>
            {
                StopPlayback();
                VM.PreviewMessage = LocalizationManager.Instance["BrowserPlaybackFailed"];
            });
            _player.MediaEnded += (_, _) => Ui.Dispatcher.BeginInvoke(() =>
            {
                // Rewound and held on the first frame rather than torn down.
                _player.Pause();
                _player.PlaybackSession.Position = TimeSpan.Zero;
            });

            foreach (var field in VM.SortFields)
            {
                SortBox.Items.Add(new ComboBoxItem { Content = SortName(field), Tag = field });
            }

            SortBox.SelectedIndex = Math.Max(0, VM.SortFields.ToList().IndexOf(VM.SortMode));
            FilterBox.Text = VM.FilterText ?? string.Empty;
            UpdateViewToggle();

            _filterDelay.Tick += (_, _) =>
            {
                _filterDelay.Stop();
                VM.FilterText = FilterBox.Text;
            };

            VM.PropertyChanged += ViewModelPropertyChanged;
            Loaded += OnLoaded;
        }

        private static string SortName(BrowserSortField field) => LocalizationManager.Instance[field switch
        {
            BrowserSortField.Size => "BrowserSortSize",
            BrowserSortField.Modified => "BrowserSortModified",
            BrowserSortField.Type => "BrowserSortType",
            _ => "BrowserSortName"
        }];

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;

            // A missing location is said once the window is up, and then it closes.
            if (string.IsNullOrWhiteSpace(VM.RemoteName))
            {
                await ThemedMessageBox.ShowAsync(
                    VM.IsSourceRemote
                        ? LocalizationManager.Instance["PleaseSelectSourceRemoteFirst"]
                        : LocalizationManager.Instance["PleaseSelectTargetRemoteFirst"],
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                if (Host != null)
                {
                    Host.DialogResult = false;
                }

                return;
            }

            CurrentList.Focus(FocusState.Programmatic);
        }

        private ListViewBase CurrentList => VM.IsGridView ? Tiles : Rows;

        private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(DirectoryBrowserViewModel.SelectedItem):
                    // Moving to another entry, or another folder, never leaves a video playing.
                    StopPlayback();
                    if (VM.SelectedItem == null && !_syncingSelection)
                    {
                        _syncingSelection = true;
                        try
                        {
                            Tiles.SelectedItems.Clear();
                            Rows.SelectedItems.Clear();
                        }
                        finally
                        {
                            _syncingSelection = false;
                        }
                    }

                    break;
                case nameof(DirectoryBrowserViewModel.IsGridView):
                    UpdateViewToggle();
                    break;
                case nameof(DirectoryBrowserViewModel.FilterText):
                    if (!_syncingFilter && FilterBox.Text != (VM.FilterText ?? string.Empty))
                    {
                        _syncingFilter = true;
                        FilterBox.Text = VM.FilterText ?? string.Empty;
                        _syncingFilter = false;
                    }

                    break;
            }
        }

        private void UpdateViewToggle()
        {
            // The icon shows what a click changes to.
            ViewToggleIcon.Glyph = VM.IsGridView ? "\uE8FD" : "\uF0E2";
        }

        // ---------- commands by name ----------

        private void Command_Click(object sender, RoutedEventArgs e)
        {
            var name = (sender as FrameworkElement)?.Tag as string;
            if (string.IsNullOrEmpty(name))
            {
                return;
            }

            Run(name);
        }

        /// <summary>Runs the view model's command of that name, as the WPF window's buttons did by binding.</summary>
        private void Run(string name, object? parameter = null)
        {
            if (VM.GetType().GetProperty(name + "Command")?.GetValue(VM) is ICommand command && command.CanExecute(parameter))
            {
                command.Execute(parameter);
            }
        }

        private void Path_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
        {
            if (args.Item is BreadcrumbItem crumb)
            {
                Run("NavigateToPath", crumb.Path);
            }
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingFilter)
            {
                return;
            }

            _filterDelay.Stop();
            _filterDelay.Start();
        }

        private void SortBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SortBox.SelectedItem is ComboBoxItem { Tag: BrowserSortField field } && VM.SortMode != field)
            {
                VM.SortMode = field;
            }
        }

        // ---------- the list ----------

        private static BrowserItem? ItemOf(object? source) => (source as FrameworkElement)?.DataContext as BrowserItem;

        private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingSelection || sender is not ListViewBase list || list.Visibility != Visibility.Visible)
            {
                return;
            }

            var chosen = list.SelectedItems.OfType<BrowserItem>().ToList();
            _syncingSelection = true;
            try
            {
                VM.SelectedItem = chosen.FirstOrDefault();
            }
            finally
            {
                _syncingSelection = false;
            }

            VM.SetSelection(chosen);
        }

        /// <summary>Double-clicking a folder goes into it, as in a file manager.</summary>
        private void List_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (ItemOf(e.OriginalSource) is { IsDir: true } item)
            {
                Run("OpenItem", item);
                e.Handled = true;
            }
        }

        /// <summary>
        /// Clicking the empty space around the entries lets go of whatever was highlighted: the
        /// actions on the highlighted entry would otherwise stay armed on one moved on from.
        /// </summary>
        private void List_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is ListViewBase list && ItemOf(e.OriginalSource) == null)
            {
                list.SelectedItems.Clear();
            }
        }

        /// <summary>
        /// The right button highlights what it lands on before the menu opens, and lets go when
        /// it lands on nothing: the menu, Delete on it included, acts on what was clicked.
        /// </summary>
        private void List_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            if (sender is not ListViewBase list)
            {
                return;
            }

            var item = ItemOf(e.OriginalSource);
            if (item == null)
            {
                list.SelectedItems.Clear();
            }
            else if (!list.SelectedItems.Contains(item))
            {
                // A right click inside what is highlighted keeps all of it; anywhere else it
                // starts again from that one entry.
                list.SelectedItems.Clear();
                list.SelectedItems.Add(item);
            }

            EntryMenu.ShowAt(list, new FlyoutShowOptions { Position = e.GetPosition(list) });
            e.Handled = true;
        }

        private void EntryMenu_Opening(object? sender, object e)
        {
            MenuDownload.IsEnabled = VM.HasSelection;
            MenuRename.IsEnabled = VM.HasSingleSelection;
            MenuMove.IsEnabled = VM.HasSelection;
            MenuCopy.IsEnabled = VM.HasSelection;
            MenuDelete.IsEnabled = VM.HasSelection;
            MenuExplorer.Visibility = VM.IsLocalPlace ? Visibility.Visible : Visibility.Collapsed;
            MenuHistory.Visibility = VM.HasProviderHistory ? Visibility.Visible : Visibility.Collapsed;
            MenuTools.Visibility = VM.HasFolderTools ? Visibility.Visible : Visibility.Collapsed;
            MenuUnpack.IsEnabled = VM.CanUnpack;
            MenuDated.Visibility = VM.CanAssembleDated ? Visibility.Visible : Visibility.Collapsed;
        }

        private void List_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            switch (e.Key)
            {
                case VirtualKey.Enter:
                    if (VM.SelectedItem is { IsDir: true } selected)
                    {
                        Run("OpenItem", selected);
                        e.Handled = true;
                    }

                    break;
                case VirtualKey.Back:
                    if (VM.CanGoUp)
                    {
                        Run("GoUp");
                        e.Handled = true;
                    }

                    break;
                case VirtualKey.F11:
                    ToggleFullScreen();
                    e.Handled = true;
                    break;

                // The keys Explorer uses, for the same things.
                case VirtualKey.Delete:
                    if (VM.HasSelection)
                    {
                        Run("DeleteSelected");
                        e.Handled = true;
                    }

                    break;
                case VirtualKey.F2:
                    if (VM.HasSingleSelection)
                    {
                        Run("RenameSelected");
                        e.Handled = true;
                    }

                    break;
            }
        }

        private void Root_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Handled)
            {
                return;
            }

            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                if (_fullScreen)
                {
                    ToggleFullScreen();
                }
                else if (Host != null)
                {
                    Host.DialogResult = false;
                }
            }
            else if (e.Key == VirtualKey.F11)
            {
                e.Handled = true;
                ToggleFullScreen();
            }
            else if (e.Key == VirtualKey.Enter && VM.CanSelect && e.OriginalSource is not TextBox)
            {
                e.Handled = true;
                SelectButton_Click(this, new RoutedEventArgs());
            }
        }

        // ---------- dropping files in from outside ----------

        /// <summary>
        /// Files and folders dragged in from outside land in the folder on screen, or in a folder
        /// they are dropped on. While the drag is over the list it says which.
        /// </summary>
        private async void List_DragOver(object sender, DragEventArgs e)
        {
            var deferral = e.GetDeferral();
            try
            {
                var paths = await DroppedPathsAsync(e.DataView);
                if (paths.Length == 0 || VM.IsLoading)
                {
                    e.AcceptedOperation = DataPackageOperation.None;
                    DropHint.Visibility = Visibility.Collapsed;
                    return;
                }

                var into = FolderUnder(e);
                DropHintText.Text = string.Format(
                    LocalizationManager.Instance[paths.Length == 1 ? "DropOne" : "DropMany"],
                    paths.Length == 1 ? System.IO.Path.GetFileName(paths[0].TrimEnd('\\')) : paths.Length.ToString(),
                    into?.Name ?? VM.HereName);
                DropHint.Visibility = Visibility.Visible;

                // Copied rather than moved: the files stay where they were.
                e.AcceptedOperation = DataPackageOperation.Copy;
                e.DragUIOverride.Caption = DropHintText.Text;
            }
            catch (Exception)
            {
                e.AcceptedOperation = DataPackageOperation.None;
            }
            finally
            {
                deferral.Complete();
            }
        }

        private void List_DragLeave(object sender, DragEventArgs e)
        {
            DropHint.Visibility = Visibility.Collapsed;
        }

        private async void List_Drop(object sender, DragEventArgs e)
        {
            DropHint.Visibility = Visibility.Collapsed;
            var into = FolderUnder(e)?.FullPath;

            try
            {
                var paths = await DroppedPathsAsync(e.DataView);
                _dragView = null;
                if (paths.Length > 0)
                {
                    await VM.AddFromOutside(paths, into);
                }
            }
            catch (Exception)
            {
                // What went wrong has been put on screen by the operation itself; nothing thrown
                // here has anyone to catch it, and it must not end the application.
            }
        }

        /// <summary>The real files and folders being dragged, if that is what is being dragged.</summary>
        private async Task<string[]> DroppedPathsAsync(DataPackageView? view)
        {
            if (view == null || !view.Contains(StandardDataFormats.StorageItems))
            {
                return Array.Empty<string>();
            }

            if (ReferenceEquals(view, _dragView))
            {
                return _dragPaths;
            }

            var items = await view.GetStorageItemsAsync();
            _dragView = view;
            _dragPaths = items.Select(i => i.Path).Where(p => !string.IsNullOrEmpty(p)).ToArray();
            return _dragPaths;
        }

        private static BrowserItem? FolderUnder(DragEventArgs e) =>
            ItemOf(e.OriginalSource) is { IsDir: true } item ? item : null;

        // ---------- the preview's width ----------

        private void Splitter_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            _splitting = Splitter.CapturePointer(e.Pointer);
            _splitStartX = e.GetCurrentPoint(Body).Position.X;
            _splitStartWidth = PreviewColumn.ActualWidth;
            e.Handled = true;
        }

        private void Splitter_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!_splitting)
            {
                return;
            }

            var moved = e.GetCurrentPoint(Body).Position.X - _splitStartX;
            var widest = Math.Max(PreviewColumn.MinWidth, Body.ActualWidth - 330);
            PreviewColumn.Width = new GridLength(Math.Clamp(_splitStartWidth - moved, PreviewColumn.MinWidth, widest));
        }

        private void Splitter_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            _splitting = false;
            Splitter.ReleasePointerCapture(e.Pointer);
        }

        private void Splitter_PointerCaptureLost(object sender, PointerRoutedEventArgs e) => _splitting = false;

        // ---------- a link to the file ----------

        /// <summary>
        /// Puts a link to the selected file on the clipboard, where the provider offers one,
        /// after asking how long it should work.
        /// </summary>
        private void ShareLinkButton_Click(object sender, RoutedEventArgs e)
        {
            var menu = new MenuFlyout { Placement = FlyoutPlacementMode.Bottom };

            void Offer(string headerKey, string? expire, string? labelKey)
            {
                var item = new MenuFlyoutItem { Text = LocalizationManager.Instance[headerKey] };
                item.Click += async (_, _) =>
                {
                    try
                    {
                        await VM.CopyShareLinkAsync(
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
            menu.Items.Add(new MenuFlyoutSeparator());
            Offer("LinkExpires1Day", "1d", "Duration1Day");
            Offer("LinkExpires7Days", "7d", "Duration7Days");
            Offer("LinkExpires30Days", "30d", "Duration30Days");
            menu.ShowAt(ShareLinkButton);
        }

        // ---------- playing a video ----------

        /// <summary>Playing is always asked for: nothing streams until this is clicked.</summary>
        private async void PlayOverlayButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await StartPlaybackAsync();
            }
            catch (OperationCanceledException)
            {
                // Moved on to something else.
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Could not start playback");
                VM.PreviewMessage = LocalizationManager.Instance["BrowserPlaybackFailed"];
                VM.IsPlaybackActive = false;
            }
        }

        private async Task StartPlaybackAsync()
        {
            _playbackCts?.Cancel();
            var cts = new CancellationTokenSource();
            _playbackCts = cts;

            VM.PreviewMessage = LocalizationManager.Instance["BrowserOpeningStream"];

            string? url;
            try
            {
                url = await VM.GetPlaybackUrlAsync(cts.Token);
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
                VM.PreviewMessage = LocalizationManager.Instance["BrowserPlaybackFailed"];
                return;
            }

            VM.PreviewMessage = null;
            VM.IsPlaybackActive = true;
            _player.Source = MediaSource.CreateFromUri(new Uri(url, UriKind.Absolute));
            _player.Play();
        }

        private void StopPlayback()
        {
            _playbackCts?.Cancel();

            try
            {
                _player.Pause();
                _player.Source = null;
            }
            catch (Exception)
            {
                // Never opened, or already torn down.
            }

            VM.IsPlaybackActive = false;
        }

        // ---------- full screen ----------

        private void FullScreenButton_Click(object sender, RoutedEventArgs e) => ToggleFullScreen();

        private void PreviewHost_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (VM.CanFullScreenPreview || _fullScreen)
            {
                e.Handled = true;
                ToggleFullScreen();
            }
        }

        private void FullScreenLayer_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
        {
            if (!e.Handled && _fullScreen)
            {
                ToggleFullScreen();
            }
        }

        /// <summary>
        /// Moves the preview surface to fill the window and the window to full screen, and back.
        /// Nothing is made again, so a playing video carries on from where it was.
        /// </summary>
        private void ToggleFullScreen()
        {
            var window = Host;
            if (_fullScreen)
            {
                _fullScreen = false;
                FullScreenSlot.Child = null;
                PreviewPane.Children.Insert(Math.Min(Math.Max(_previewHostIndex, 0), PreviewPane.Children.Count), PreviewHost);
                FullScreenLayer.Visibility = Visibility.Collapsed;
                if (window != null && _windowedPresenter != null)
                {
                    window.AppWindow.SetPresenter(_windowedPresenter);
                }

                return;
            }

            if (!VM.CanFullScreenPreview)
            {
                return;
            }

            _fullScreen = true;
            _previewHostIndex = PreviewPane.Children.IndexOf(PreviewHost);
            PreviewPane.Children.Remove(PreviewHost);
            FullScreenSlot.Child = PreviewHost;
            FullScreenLayer.Visibility = Visibility.Visible;

            if (window != null)
            {
                _windowedPresenter = window.AppWindow.Presenter as OverlappedPresenter;
                window.AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
            }
        }

        // ---------- the answer ----------

        private void SelectButton_Click(object sender, RoutedEventArgs e)
        {
            if (Host != null)
            {
                Host.DialogResult = true;
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            if (Host != null)
            {
                Host.DialogResult = false;
            }
        }

        /// <summary>When the window closes: the video stopped, and what the view model holds let go.</summary>
        public void Closing()
        {
            VM.PropertyChanged -= ViewModelPropertyChanged;
            _filterDelay.Stop();
            StopPlayback();
            try
            {
                _player.Dispose();
            }
            catch (Exception)
            {
                // Already gone.
            }

            VM.Cleanup();
        }
    }

    /// <summary>The folder browser as a window of its own, as the WPF app has it.</summary>
    public sealed class DirectoryBrowserDialog : ModalWindow
    {
        private readonly DirectoryBrowserView _view;

        public DirectoryBrowserDialog(DirectoryBrowserViewModel viewModel)
        {
            _view = new DirectoryBrowserView(viewModel) { Host = this };
            Content = _view;
            Title = LocalizationManager.Instance["SelectDirectory"];
            Resizable = true;
            SizeTo(1080, 720);
            Closed += (_, _) => _view.Closing();
        }

        public string SelectedPath => _view.VM.SelectedPath;
    }
}
