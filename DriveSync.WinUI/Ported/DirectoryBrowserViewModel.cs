// Ported from the WPF app's DirectoryBrowserViewModel.cs.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Dispatching;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using DriveSync.WinUI.Views;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.ViewModels
{
    public enum BrowserSortField
    {
        Name,
        Size,
        Modified,
        Type
    }

    /// <summary>One row in the browser: a remote entry plus its lazily loaded thumbnail.</summary>
    public partial class BrowserItem : ObservableObject
    {
        public BrowserItem(RemoteEntry entry)
        {
            Entry = entry;
        }

        /// <summary>
        /// Where a search found this, relative to the folder searched from. Shown in place of
        /// the bare name, since a list of matches from many folders is little use without it.
        /// </summary>
        public string? Location { get; set; }

        public string DisplayName => string.IsNullOrEmpty(Location) ? Entry.Name : Location;

        public RemoteEntry Entry { get; }

        public string Name => Entry.Name;
        public string FullPath => Entry.Path;
        public bool IsDir => Entry.IsDir;
        public RemoteEntryKind Kind => Entry.Kind;
        public bool CanHaveThumbnail => Entry.SupportsContentThumbnail;

        public string SizeText => Entry.IsDir ? string.Empty : RemoteEntry.FormatSize(Entry.Size);

        public string ModifiedText => Entry.ModTime.HasValue
            ? Entry.ModTime.Value.LocalDateTime.ToString("yyyy-MM-dd HH:mm")
            : string.Empty;

        [ObservableProperty]
        private BitmapSource? thumbnail;

        partial void OnThumbnailChanged(BitmapSource? value)
        {
            OnPropertyChanged(nameof(HasThumbnail));
            OnPropertyChanged(nameof(ShowsKindIcon));
        }

        public bool HasThumbnail => Thumbnail != null;

        /// <summary>
        /// True while this file's picture is being fetched. Thumbnails come from the
        /// provider one at a time and a folder of photographs can take a while, so the tile
        /// says it is working rather than showing a generic icon that then changes without
        /// explanation.
        /// </summary>
        [ObservableProperty]
        private bool isThumbnailLoading;

        partial void OnIsThumbnailLoadingChanged(bool value)
        {
            OnPropertyChanged(nameof(ShowsKindIcon));
        }

        /// <summary>
        /// The plain icon for this kind of file, shown when there is no picture and none is
        /// on its way: a folder, a file the provider cannot render, or one whose thumbnail
        /// could not be fetched.
        /// </summary>
        public bool ShowsKindIcon => !HasThumbnail && !IsThumbnailLoading;
    }

    /// <summary>One segment of the clickable path bar.</summary>
    public class BreadcrumbItem
    {
        public BreadcrumbItem(string label, string path, bool isCurrent)
        {
            Label = label;
            Path = path;
            IsCurrent = isCurrent;
        }

        public string Label { get; }
        public string Path { get; }
        public bool IsCurrent { get; }

        /// <summary>What the path bar shows for it.</summary>
        public override string ToString() => Label;
    }

    public partial class DirectoryBrowserViewModel : ObservableObject
    {
        private const int ThumbnailPixelWidth = 132;
        private const int PreviewPixelWidth = 560;
        private const int MaxAutoThumbnails = 400;
        private const int ThumbnailWorkers = 4;

        private readonly IRcloneService _rcloneService;
        private readonly RemotePreviewCache _previewCache;
        private readonly ILogger<DirectoryBrowserViewModel> _logger;
        private readonly string _remoteName;
        private readonly bool _isSourceRemote;
        private readonly UiDispatcher _dispatcher;
        private readonly List<BrowserItem> _allItems = new List<BrowserItem>();
        private readonly Stack<string> _backStack = new Stack<string>();
        private readonly Stack<string> _forwardStack = new Stack<string>();

        private CancellationTokenSource? _navigationCts;
        private CancellationTokenSource? _previewCts;

        /// <summary>Where this location sits on this computer, when it is here at all.</summary>
        private string? _localRoot;

        public DirectoryBrowserViewModel(
            IRcloneService rcloneService,
            RemotePreviewCache previewCache,
            ILogger<DirectoryBrowserViewModel> logger,
            string remoteName,
            bool isSourceRemote = true,
            bool allowRoot = false)
        {
            _allowRoot = allowRoot;
            _rcloneService = rcloneService;
            _previewCache = previewCache;
            _logger = logger;
            _remoteName = remoteName;
            _isSourceRemote = isSourceRemote;
            _dispatcher = Ui.Dispatcher;

            UpdateDialogTitle();
            LocalizationManager.Instance.PropertyChanged += OnLanguageChanged;

            _previewCache.TrimInBackground();

            if (!string.IsNullOrWhiteSpace(remoteName))
            {
                _ = LoadAsync(string.Empty);
                _ = FindOutWhetherLocal();
                _ = FindOutProviderHistory();
            }
        }

        /// <summary>
        /// Asks what the provider keeps of deleted and replaced files, so the button to look
        /// through it appears only where there is something it can show. Off the path of the
        /// listing, like the question about Explorer above.
        /// </summary>
        private async Task FindOutProviderHistory()
        {
            try
            {
                ProviderHistory = await _rcloneService.GetProviderHistoryKind(_remoteName, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not tell what {Remote} keeps of earlier files", _remoteName);
            }
        }

        /// <summary>Whether the provider keeps a trash or earlier versions this can show.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasProviderHistory))]
        private ProviderHistoryKind providerHistory = ProviderHistoryKind.None;

        public bool HasProviderHistory => ProviderHistory != ProviderHistoryKind.None;

        /// <summary>
        /// Opens what the provider still holds of files deleted from, or replaced in, the folder
        /// on screen and those below it, with the means to put them back.
        /// </summary>
        [RelayCommand]
        private async Task OpenProviderHistory()
        {
            if (!HasProviderHistory)
            {
                return;
            }

            var window = new ProviderHistoryWindow(
                _rcloneService, _logger, _remoteName, CurrentPath, ProviderHistory)
            {
                Owner = ActiveWindow
            };

            await window.ShowDialogAsync();

            if (window.RestoredAny)
            {
                // What came back is in this folder or below it, and the list should show it.
                await LoadAsync(CurrentPath);
            }
        }

        /// <summary>
        /// Downloads a file from the web straight into the folder on screen. The name comes from
        /// the address, or from the web server; only when neither gives one is the user asked.
        /// Nothing already here is ever overwritten.
        /// </summary>
        [RelayCommand]
        private async Task DownloadFromWebLink()
        {
            if (IsLoading)
            {
                return;
            }

            var prompt = new TextPromptDialog(
                LocalizationManager.Instance["WebLinkTitle"],
                LocalizationManager.Instance["WebLinkAccept"],
                explanation: string.Format(LocalizationManager.Instance["WebLinkExplanation"], HereName),
                complain: typed =>
                    Uri.TryCreate(typed, UriKind.Absolute, out var address) &&
                    (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
                        ? null
                        : LocalizationManager.Instance["WebLinkInvalid"],
                isName: false)
            {
                Owner = ActiveWindow
            };

            if (await prompt.ShowDialogAsync() != true)
            {
                return;
            }

            var url = prompt.Answer;
            string? name = null;

            // At most a few rounds: one by the address's own name, then by a name the user gives
            // whenever there is none, or the one there is already in use.
            for (var round = 0; round < 5; round++)
            {
                IsLoading = true;
                ErrorMessage = null;
                StatusText = LocalizationManager.Instance["WebLinkDownloading"];

                UrlCopyResult result;

                try
                {
                    result = await _rcloneService.CopyFromUrl(
                        _remoteName, CurrentPath, url, name, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Download from a web link failed on {Remote}", _remoteName);
                    result = new UrlCopyResult { Error = ex.Message.Split('\n')[0].Trim() };
                }
                finally
                {
                    IsLoading = false;
                }

                if (result.Succeeded)
                {
                    await LoadAsync(CurrentPath);
                    StatusText = string.Format(LocalizationManager.Instance["WebLinkSaved"], result.FileName);
                    return;
                }

                if (result.Error != null)
                {
                    ErrorMessage = string.Format(LocalizationManager.Instance["WebLinkFailed"], result.Error);
                    UpdateStatusText();
                    return;
                }

                var taken = new HashSet<string>(Items.Select(i => i.Name), StringComparer.OrdinalIgnoreCase);

                var namePrompt = new TextPromptDialog(
                    LocalizationManager.Instance["WebLinkNameTitle"],
                    LocalizationManager.Instance["WebLinkAccept"],
                    result.FileName ?? string.Empty,
                    result.NameTaken
                        ? string.Format(LocalizationManager.Instance["WebLinkNameTaken"], result.FileName)
                        : LocalizationManager.Instance["WebLinkNeedsName"],
                    complain: typed => taken.Contains(typed)
                        ? LocalizationManager.Instance["NameAlreadyUsed"]
                        : null)
                {
                    Owner = ActiveWindow
                };

                if (await namePrompt.ShowDialogAsync() != true)
                {
                    UpdateStatusText();
                    return;
                }

                name = namePrompt.Answer;
            }

            UpdateStatusText();
        }

        /// <summary>
        /// Asks where this location lives, so that a folder on this computer can also be opened
        /// in Explorer. Kept off the path that loads the listing, which is what the user is
        /// waiting for; the button simply appears a moment later.
        /// </summary>
        private async Task FindOutWhetherLocal()
        {
            try
            {
                _localRoot = await LocalPlaces.PathOf(_rcloneService, _remoteName, null);
                IsLocalPlace = _localRoot != null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not tell whether {Remote} is a folder on this computer", _remoteName);
            }
        }

        public bool IsSourceRemote => _isSourceRemote;
        public string RemoteName => _remoteName;

        /// <summary>Backing list for the sort selector in the toolbar.</summary>
        public IReadOnlyList<BrowserSortField> SortFields { get; } =
            (BrowserSortField[])Enum.GetValues(typeof(BrowserSortField));

        /// <summary>
        /// The path the dialog hands back: the highlighted folder when there is one,
        /// otherwise the folder currently being browsed.
        /// </summary>
        public string SelectedPath =>
            SelectedItem != null && SelectedItem.IsDir ? SelectedItem.FullPath : CurrentPath;

        // A sync is never pointed at a whole location from here, so the root is not a choice
        // there; moving files into it is an ordinary thing to want.
        private readonly bool _allowRoot;

        public bool CanSelect => _allowRoot || !string.IsNullOrEmpty(SelectedPath);

        public bool CanGoUp => !string.IsNullOrEmpty(CurrentPath);
        public bool CanGoBack => _backStack.Count > 0;
        public bool CanGoForward => _forwardStack.Count > 0;

        [ObservableProperty]
        private ObservableCollection<BrowserItem> items = new ObservableCollection<BrowserItem>();

        [ObservableProperty]
        private ObservableCollection<BreadcrumbItem> breadcrumbs = new ObservableCollection<BreadcrumbItem>();

        [ObservableProperty]
        private string dialogTitle = string.Empty;

        [ObservableProperty]
        private string currentPath = string.Empty;

        [ObservableProperty]
        private bool isLoading;

        [ObservableProperty]
        private string? errorMessage;

        [ObservableProperty]
        private string filterText = string.Empty;

        [ObservableProperty]
        private bool showFiles = true;

        [ObservableProperty]
        private bool showThumbnails = true;

        [ObservableProperty]
        private bool isGridView = true;

        [ObservableProperty]
        private BrowserSortField sortMode = BrowserSortField.Name;

        [ObservableProperty]
        private BrowserItem? selectedItem;

        [ObservableProperty]
        private string statusText = string.Empty;

        [ObservableProperty]
        private bool isEmpty;

        // Preview pane state.
        [ObservableProperty]
        private BitmapSource? previewImage;

        [ObservableProperty]
        private string? previewText;

        [ObservableProperty]
        private string? previewMessage;

        [ObservableProperty]
        private bool isPreviewLoading;

        [ObservableProperty]
        private bool hasPreviewTarget;

        /// <summary>True when the highlighted entry is a video, so playback can be offered.</summary>
        [ObservableProperty]
        private bool isVideoSelected;

        /// <summary>Set by the view while the player is on screen; hides the still frame.</summary>
        [ObservableProperty]
        private bool isPlaybackActive;

        /// <summary>True when there is something worth enlarging: a picture, a video or text.</summary>
        [ObservableProperty]
        private bool canFullScreenPreview;

        [ObservableProperty]
        private string previewName = string.Empty;

        [ObservableProperty]
        private string previewTypeText = string.Empty;

        [ObservableProperty]
        private string previewSizeText = string.Empty;

        [ObservableProperty]
        private string previewModifiedText = string.Empty;

        [ObservableProperty]
        private string previewPathText = string.Empty;

        partial void OnCurrentPathChanged(string value)
        {
            OnPropertyChanged(nameof(SelectedPath));
            OnPropertyChanged(nameof(CanSelect));
            OnPropertyChanged(nameof(CanGoUp));
        }

        partial void OnSelectedItemChanged(BrowserItem? value)
        {
            OnPropertyChanged(nameof(SelectedPath));
            OnPropertyChanged(nameof(CanSelect));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(CanUnpack));
            OnPropertyChanged(nameof(CanAssembleDated));
            _ = UpdatePreviewAsync(value);
        }

        partial void OnFilterTextChanged(string value)
        {
            // Emptying the box after a search goes back to the folder itself.
            if (IsSearchResults && string.IsNullOrWhiteSpace(value))
            {
                _ = LoadAsync(CurrentPath);
                return;
            }

            ApplyFilter();
            OnPropertyChanged(nameof(CanSearch));
        }

        /// <summary>True while the list shows matches from below the folder rather than the folder.</summary>
        [ObservableProperty]
        private bool isSearchResults;

        /// <summary>
        /// Whether this location is a folder on this computer, in which case what is on screen
        /// can also be opened in Windows Explorer. Asked once, when the dialog opens.
        /// </summary>
        [ObservableProperty]
        private bool isLocalPlace;

        public bool CanSearch => !string.IsNullOrWhiteSpace(FilterText) && !IsLoading;

        [ObservableProperty]
        private string searchSummary = string.Empty;

        partial void OnShowFilesChanged(bool value) => ApplyFilter();

        partial void OnSortModeChanged(BrowserSortField value) => ApplyFilter();

        partial void OnShowThumbnailsChanged(bool value)
        {
            if (value)
            {
                _ = LoadThumbnailsAsync(_navigationCts?.Token ?? CancellationToken.None);
            }
            else
            {
                foreach (var item in _allItems)
                {
                    item.Thumbnail = null;
                    item.IsThumbnailLoading = false;
                }
            }
        }

        [RelayCommand]
        private async Task OpenItem(BrowserItem? item)
        {
            if (item != null && item.IsDir)
            {
                await NavigateAsync(item.FullPath);
            }
        }

        //
        // Working with the files themselves, rather than only choosing among them.
        //
        // Everything here goes through rclone, so it works the same on every kind of
        // storage: a network share, a cloud account, a folder on this computer. Anything
        // that removes or overwrites asks first and names what it is about to act on,
        // because the browser is also a picker and a stray click should not cost a file.
        //

        /// <summary>True when something is highlighted that can be acted on.</summary>
        // Everything highlighted, which may be several entries; the view keeps it current.
        private List<BrowserItem> _selection = new List<BrowserItem>();

        public void SetSelection(IEnumerable<BrowserItem> items)
        {
            _selection = items?.ToList() ?? new List<BrowserItem>();
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(HasSingleSelection));
            OnPropertyChanged(nameof(CanUnpack));
            OnPropertyChanged(nameof(CanAssembleDated));
        }

        /// <summary>What the actions work on: the highlighted entries, or the one selected.</summary>
        private List<BrowserItem> ActedOn =>
            _selection.Count > 0
                ? _selection.ToList()
                : SelectedItem != null ? new List<BrowserItem> { SelectedItem } : new List<BrowserItem>();

        public bool HasSelection => ActedOn.Count > 0;

        /// <summary>Renaming needs exactly one.</summary>
        public bool HasSingleSelection => ActedOn.Count == 1;

        private static bool IsInKeptFiles(BrowserItem item)
        {
            var trimmed = item.FullPath.Trim('/');
            return string.Equals(trimmed, RcloneService.ReplacedFolderName, StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith(RcloneService.ReplacedFolderName + "/", StringComparison.OrdinalIgnoreCase);
        }

        private Window? ActiveWindow =>
            Ui.Front;

        [RelayCommand]
        private async Task NewFolder()
        {
            var taken = new HashSet<string>(
                Items.Select(i => i.Name), StringComparer.OrdinalIgnoreCase);

            var prompt = new TextPromptDialog(
                LocalizationManager.Instance["NewFolderTitle"],
                LocalizationManager.Instance["NewFolderCreate"],
                complain: name => taken.Contains(name)
                    ? LocalizationManager.Instance["NameAlreadyUsed"]
                    : null)
            {
                Owner = Ui.Front
            };

            if (await prompt.ShowDialogAsync() != true)
            {
                return;
            }

            var path = string.IsNullOrEmpty(CurrentPath)
                ? prompt.Answer
                : CurrentPath.TrimEnd('/') + "/" + prompt.Answer;

            await RunFileOperation(
                () => _rcloneService.CreateFolder(_remoteName, path, CancellationToken.None),
                string.Format(LocalizationManager.Instance["FolderCreated"], prompt.Answer));
        }

        [RelayCommand]
        private async Task RenameSelected()
        {
            var item = SelectedItem;

            if (item == null || !HasSingleSelection)
            {
                return;
            }

            var taken = new HashSet<string>(
                Items.Where(i => i != item).Select(i => i.Name), StringComparer.OrdinalIgnoreCase);

            var prompt = new TextPromptDialog(
                LocalizationManager.Instance["RenameTitle"],
                LocalizationManager.Instance["RenameAccept"],
                item.Name,
                complain: name => taken.Contains(name)
                    ? LocalizationManager.Instance["NameAlreadyUsed"]
                    : null)
            {
                Owner = Ui.Front
            };

            if (await prompt.ShowDialogAsync() != true || prompt.Answer == item.Name)
            {
                return;
            }

            // Asked of the folder itself: the list on screen may be filtered, or be search results
            // from other folders, and a name taken by something not shown was written over.
            if (!await NameFreeAsync(RemoteEntry.ParentPath(item.FullPath), prompt.Answer, item.Name))
            {
                ErrorMessage = LocalizationManager.Instance["NameAlreadyUsed"];
                return;
            }

            await RunFileOperation(
                () => _rcloneService.RenameEntry(
                    _remoteName, item.FullPath, prompt.Answer, CancellationToken.None),
                string.Format(LocalizationManager.Instance["Renamed"], item.Name, prompt.Answer));
        }

        [RelayCommand]
        private async Task DeleteSelected()
        {
            var items = ActedOn;

            if (items.Count == 0)
            {
                return;
            }

            string question;

            if (items.Any(IsInKeptFiles))
            {
                // The kept files are restore points. Deleting them here gives no hint of that,
                // so it is said, and the window made for managing them is pointed to.
                question = string.Format(
                    LocalizationManager.Instance["DeleteKeptFilesQuestion"],
                    items.First(IsInKeptFiles).Name);
            }
            else if (items.Count == 1)
            {
                // A folder takes everything inside it, which is the part people do not
                // picture, so it is said outright rather than left to be discovered.
                question = string.Format(
                    LocalizationManager.Instance[items[0].IsDir ? "DeleteFolderQuestion" : "DeleteFileQuestion"],
                    items[0].Name);
            }
            else
            {
                question = string.Format(
                    LocalizationManager.Instance[items.Any(i => i.IsDir) ? "DeleteManyWithFoldersQuestion" : "DeleteManyQuestion"],
                    items.Count);
            }

            if (await ThemedMessageBox.ShowAsync(
                    question,
                    LocalizationManager.Instance["DeleteTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            // How much this takes, before anything goes: a folder is counted file by file, so the
            // limit on deletions holds here as it does for a mirror, and the list of deleted files
            // can say how large each was.
            var counts = new Dictionary<BrowserItem, (long Files, long Bytes)?>();
            long totalFiles = 0;
            var allCounted = true;

            StatusText = LocalizationManager.Instance["CountingFiles"];
            foreach (var item in items)
            {
                if (!item.IsDir)
                {
                    counts[item] = (1, item.Entry.Size);
                    totalFiles += 1;
                    continue;
                }

                try
                {
                    var counted = await _rcloneService.CountFiles(_remoteName, item.FullPath, CancellationToken.None);
                    counts[item] = counted;
                    totalFiles += counted.Files;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not count the files in {Remote}:{Path}", _remoteName, item.FullPath);
                    counts[item] = null;
                    allCounted = false;
                }
            }

            StatusText = string.Empty;

            var limit = 0;
            try
            {
                limit = AppSettings.Load().MaxDeleteLimit;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not read the limit on deletions; asking as if it were reached");
                allCounted = false;
            }

            // More than the limit allows, or a folder that could not be counted: typed, not clicked.
            if ((limit > 0 && totalFiles > limit) || !allCounted)
            {
                var word = items.Count == 1
                    ? items[0].Name
                    : totalFiles.ToString(System.Globalization.CultureInfo.CurrentCulture);

                var explanation = allCounted
                    ? string.Format(
                        LocalizationManager.Instance["DeleteOverLimitText"],
                        totalFiles,
                        RemoteEntry.FormatSize(counts.Values.Where(c => c.HasValue).Sum(c => c!.Value.Bytes)),
                        limit,
                        word)
                    : string.Format(LocalizationManager.Instance["DeleteUncountedText"], word);

                if (!await TypedConfirmation.AskAsync(
                        LocalizationManager.Instance["DeleteOverLimitTitle"],
                        explanation,
                        word,
                        LocalizationManager.Instance["DeleteAccept"]))
                {
                    return;
                }
            }

            await RunFileOperation(
                async () =>
                {
                    foreach (var item in items)
                    {
                        var counted = counts.TryGetValue(item, out var known) ? known : null;
                        var details = new DeletionDetails
                        {
                            Job = DeletionJob.Browser,
                            Bytes = counted?.Bytes,
                            Files = item.IsDir && counted.HasValue ? (int)Math.Min(int.MaxValue, counted.Value.Files) : null
                        };

                        try
                        {
                            await _rcloneService.DeleteEntry(
                                _remoteName, item.FullPath, item.IsDir, CancellationToken.None, details);
                        }
                        catch (NoRecycleBinException noBin)
                        {
                            // Nothing was deleted. Deleting it for good is asked for by name.
                            if (!await TypedConfirmation.AskAsync(
                                    LocalizationManager.Instance["NoRecycleBinTitle"],
                                    string.Format(LocalizationManager.Instance["NoRecycleBinText"], item.Name, noBin.Reason, item.Name),
                                    item.Name,
                                    LocalizationManager.Instance["DeletePermanentlyAccept"]))
                            {
                                continue;
                            }

                            await _rcloneService.DeleteEntry(
                                _remoteName, item.FullPath, item.IsDir, CancellationToken.None,
                                new DeletionDetails
                                {
                                    Job = details.Job,
                                    Bytes = details.Bytes,
                                    Files = details.Files,
                                    PermanentConfirmed = true
                                });
                        }
                        catch (OperationCanceledException)
                        {
                            // Windows asked whether to delete it for good, and the answer was no.
                        }
                    }
                },
                items.Count == 1
                    ? string.Format(LocalizationManager.Instance["Deleted"], items[0].Name)
                    : string.Format(LocalizationManager.Instance["DeletedMany"], items.Count));
        }

        [RelayCommand]
        private async Task DownloadSelected()
        {
            var items = ActedOn;

            if (items.Count == 0)
            {
                return;
            }

            if (items.Count == 1 && !items[0].IsDir)
            {
                var item = items[0];
                var saveAs = new SaveFileDialog
                {
                    Title = LocalizationManager.Instance["DownloadFileTitle"],

                    // As a name only: the dialog would take one with a backslash or a colon as a
                    // path, to a folder the person never chose.
                    FileName = LocalPlaces.FileNameFor(item.Name)
                };

                if (await saveAs.ShowDialogAsync() != true)
                {
                    return;
                }

                var file = saveAs.FileName;

                await RunFileOperation(
                    () => _rcloneService.DownloadTo(
                        _remoteName, item.FullPath, false, file, CancellationToken.None),
                    string.Format(LocalizationManager.Instance["Downloaded"], item.Name),
                    refresh: false);
                return;
            }

            // A folder, or several entries: one place on this computer to put them all.
            var picker = new OpenFolderDialog
            {
                Title = LocalizationManager.Instance["DownloadFolderTitle"]
            };

            if (await picker.ShowDialogAsync() != true)
            {
                return;
            }

            var folder = picker.FolderName;

            // Each one goes directly into that folder, whatever its name says: a name from other
            // storage can hold a backslash, a colon or only dots, and was read as a path.
            List<(BrowserItem Item, string Target)> targets;
            try
            {
                targets = items.Select(i => (i, LocalPlaces.ChildPath(folder, i.Name))).ToList();
            }
            catch (IOException ex)
            {
                ErrorMessage = ex.Message;
                return;
            }

            // Two that are told apart only by capital letters, as other storage does and Windows
            // does not, are one name here: the second used to replace the first without a word.
            var sameName = targets
                .GroupBy(t => t.Target, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Sum(g => g.Count());
            if (sameName > 0)
            {
                ErrorMessage = string.Format(LocalizationManager.Instance["DownloadSameName"], sameName);
                return;
            }

            // Anything of the same name in that folder would be written over without a word.
            var clashes = targets.Count(t => File.Exists(t.Target) || Directory.Exists(t.Target));
            if (clashes > 0 &&
                await ThemedMessageBox.ShowAsync(
                    string.Format(LocalizationManager.Instance["TransferReplaces"], clashes),
                    LocalizationManager.Instance["DownloadFolderTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            await RunFileOperation(
                async () =>
                {
                    foreach (var (item, target) in targets)
                    {
                        await _rcloneService.DownloadTo(
                            _remoteName,
                            item.FullPath,
                            item.IsDir,
                            target,
                            CancellationToken.None);
                    }
                },
                items.Count == 1
                    ? string.Format(LocalizationManager.Instance["Downloaded"], items[0].Name)
                    : string.Format(LocalizationManager.Instance["DownloadedMany"], items.Count),
                refresh: false);
        }

        [RelayCommand]
        private Task MoveSelected() => TransferSelected(move: true);

        [RelayCommand]
        private Task CopySelected() => TransferSelected(move: false);

        /// <summary>
        /// Moves or copies the highlighted entries into a folder chosen with the same kind of
        /// browser, on the same location.
        /// </summary>
        private async Task TransferSelected(bool move)
        {
            var items = ActedOn;

            if (items.Count == 0)
            {
                return;
            }

            var pickerModel = new DirectoryBrowserViewModel(
                _rcloneService, _previewCache, _logger, _remoteName, isSourceRemote: false, allowRoot: true);
            var picker = new DirectoryBrowserDialog(pickerModel) { Owner = ActiveWindow };

            if (await picker.ShowDialogAsync() != true)
            {
                return;
            }

            var destination = (picker.SelectedPath ?? string.Empty).Trim('/');

            // A folder cannot go inside itself, and moving something to where it already is
            // would only delete it on the way.
            foreach (var item in items)
            {
                var from = item.FullPath.Trim('/');
                var parent = RemoteEntry.ParentPath(from).Trim('/');

                if ((item.IsDir && (destination == from || destination.StartsWith(from + "/", StringComparison.Ordinal))) ||
                    string.Equals(parent, destination, StringComparison.Ordinal))
                {
                    await ThemedMessageBox.ShowAsync(
                        string.Format(LocalizationManager.Instance["TransferIntoItself"], item.Name),
                        LocalizationManager.Instance[move ? "MoveTitle" : "CopyTitle"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }
            }

            // Anything of the same name already there would be replaced without a word, so
            // that is asked about first.
            try
            {
                var present = await _rcloneService.ListEntries(_remoteName, destination, false, CancellationToken.None);
                var clashes = items.Count(i => present.Any(p => string.Equals(p.Name, i.Name, StringComparison.OrdinalIgnoreCase)));

                if (clashes > 0 &&
                    await ThemedMessageBox.ShowAsync(
                        string.Format(LocalizationManager.Instance["TransferReplaces"], clashes),
                        LocalizationManager.Instance[move ? "MoveTitle" : "CopyTitle"],
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    return;
                }
            }
            catch (Exception ex)
            {
                // A move or copy writes over what has the same name, and keeps nothing of it.
                _logger.LogDebug(ex, "Could not look inside {Folder} before the transfer", destination);
                if (!await GoOnUncheckedAsync(move ? "MoveTitle" : "CopyTitle"))
                {
                    return;
                }
            }

            await RunFileOperation(
                async () =>
                {
                    foreach (var item in items)
                    {
                        await _rcloneService.TransferWithin(
                            _remoteName, item.FullPath, item.IsDir, destination, move, CancellationToken.None);
                    }
                },
                string.Format(
                    LocalizationManager.Instance[move ? "MovedMany" : "CopiedMany"],
                    items.Count,
                    string.IsNullOrEmpty(destination) ? "/" : destination));
        }

        /// <summary>
        /// Opens what is on screen in Windows Explorer: the highlighted file or folder if there
        /// is one, otherwise the folder being browsed. Only ever offered for a folder on this
        /// computer, where there is something for Explorer to open.
        /// </summary>
        [RelayCommand]
        private async Task OpenInExplorer()
        {
            if (_localRoot == null)
            {
                return;
            }

            // A search result lives somewhere below the folder on screen, so its own place is
            // used rather than where the list happens to be standing.
            var chosen = ActedOn.Count == 1 ? ActedOn[0] : null;
            var within = chosen?.FullPath ?? CurrentPath;

            if (LocalPlaces.Show(LocalPlaces.Join(_localRoot, within), _logger))
            {
                return;
            }

            // Either it has been removed or renamed since the listing was taken, or the drive it
            // was on is no longer attached. The list is read again first, so the user sees what
            // is actually there; the reading clears any message, so this one is said after.
            var name = chosen?.Name ??
                       (string.IsNullOrEmpty(CurrentPath) ? _remoteName : CurrentPath);

            await LoadAsync(CurrentPath);

            ErrorMessage = string.Format(LocalizationManager.Instance["ExplorerGone"], name);
        }

        [RelayCommand]
        private async Task UploadFolderHere()
        {
            var picker = new OpenFolderDialog
            {
                Title = LocalizationManager.Instance["UploadFolderTitle"]
            };

            if (await picker.ShowDialogAsync() != true)
            {
                return;
            }

            var folder = picker.FolderName;
            var name = new System.IO.DirectoryInfo(folder).Name;

            // Asked of the folder itself, not of the list on screen, which in search results holds
            // other folders' entries and may lack one of the same name here.
            bool present;
            try
            {
                present = (await _rcloneService.ListEntries(_remoteName, (CurrentPath ?? string.Empty).Trim('/'), false, CancellationToken.None))
                    .Any(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not look inside the folder before the upload");
                present = _allItems.Any(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            }

            if (present &&
                await ThemedMessageBox.ShowAsync(
                    string.Format(LocalizationManager.Instance["UploadFolderMerges"], name),
                    LocalizationManager.Instance["UploadFolderTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            await RunFileOperation(
                () => _rcloneService.UploadFrom(folder, true, _remoteName, CurrentPath, CancellationToken.None),
                string.Format(LocalizationManager.Instance["UploadedFolder"], name));
        }

        /// <summary>Looks for the typed text in every folder below this one.</summary>
        [RelayCommand]
        private async Task SearchSubfolders()
        {
            var text = FilterText?.Trim() ?? string.Empty;

            if (text.Length == 0 || IsLoading)
            {
                return;
            }

            _navigationCts?.Cancel();
            var cts = new CancellationTokenSource();
            _navigationCts = cts;

            IsLoading = true;
            ErrorMessage = null;
            SelectedItem = null;

            try
            {
                var found = await _rcloneService.SearchEntries(_remoteName, CurrentPath, text, cts.Token);

                if (cts.IsCancellationRequested)
                {
                    return;
                }

                var root = CurrentPath.Trim('/');

                _allItems.Clear();
                foreach (var entry in found)
                {
                    var relative = entry.Path.Trim('/');
                    if (root.Length > 0 && relative.StartsWith(root + "/", StringComparison.Ordinal))
                    {
                        relative = relative.Substring(root.Length + 1);
                    }

                    _allItems.Add(new BrowserItem(entry) { Location = relative });
                }

                IsSearchResults = true;
                SearchSummary = string.Format(LocalizationManager.Instance["SearchFound"], found.Length, text);
                ApplyFilter();

                _ = LoadThumbnailsAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Search for {Text} failed on {Remote}", text, _remoteName);
                ErrorMessage = string.Format(
                    LocalizationManager.Instance["BrowserLoadFailed"], ShortenError(ex.Message));
            }
            finally
            {
                if (ReferenceEquals(_navigationCts, cts))
                {
                    IsLoading = false;
                }
            }
        }

        [RelayCommand]
        private async Task LeaveSearch()
        {
            FilterText = string.Empty;
            await LoadAsync(CurrentPath);
        }

        [RelayCommand]
        private async Task UploadHere()
        {
            var picker = new OpenFileDialog
            {
                Title = LocalizationManager.Instance["UploadTitle"],
                Multiselect = true
            };

            if (await picker.ShowDialogAsync() != true || picker.FileNames.Length == 0)
            {
                return;
            }

            var files = picker.FileNames;

            if (!await ConfirmReplacingAsync(CurrentPath, files.Select(Path.GetFileName), "UploadTitle"))
            {
                return;
            }

            await RunFileOperation(
                async () =>
                {
                    foreach (var file in files)
                    {
                        await _rcloneService.UploadFrom(
                            file, false, _remoteName, CurrentPath, CancellationToken.None);
                    }
                },
                string.Format(LocalizationManager.Instance["Uploaded"], files.Length));
        }

        /// <summary>
        /// Whether to offer dragging files in from Windows.
        ///
        /// Windows will not hand a drag from an ordinary window to one running as administrator.
        /// DriveSync no longer asks to be one, but it can still be started that way, and then the
        /// drop would be refused by Windows before this application heard of it, so it is not
        /// offered: a hint that does nothing is worse than no hint. The buttons for adding files
        /// work either way.
        /// </summary>
        public bool CanAcceptDrops => DropsArrive;

        // Asked once for the life of the application; it cannot change while it runs. Held in a
        // static, but read through an instance property because that is what a binding can see.
        private static readonly bool DropsArrive = !IsElevated();

        private static bool IsElevated()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// What to call the folder on screen when telling someone where their files will land.
        /// The location's own name stands in for its root, which has no name of its own.
        /// </summary>
        public string HereName =>
            string.IsNullOrEmpty(CurrentPath?.Trim('/'))
                ? _remoteName
                : CurrentPath.Trim('/').Split('/').Last();

        /// <summary>
        /// Takes files and folders dragged in from outside and adds them here, or inside the
        /// folder they were dropped on. Folders keep their name and everything in them, the same
        /// as choosing one with the folder button.
        /// </summary>
        public async Task AddFromOutside(IReadOnlyList<string> paths, string? intoFolder)
        {
            if (paths == null || paths.Count == 0)
            {
                return;
            }

            var destination = string.IsNullOrEmpty(intoFolder) ? CurrentPath : intoFolder;
            var failed = new List<string>();

            if (!await ConfirmReplacingAsync(destination, paths.Select(p => Path.GetFileName(p.TrimEnd('\\', '/'))), "UploadTitle"))
            {
                return;
            }

            await RunFileOperation(
                async () =>
                {
                    foreach (var path in paths)
                    {
                        var isFolder = Directory.Exists(path);

                        if (!isFolder && !File.Exists(path))
                        {
                            // Dragged from somewhere that is no longer there, which happens with
                            // a search result or a temporary file. The rest still go.
                            failed.Add(Path.GetFileName(path.TrimEnd('\\')));
                            continue;
                        }

                        await _rcloneService.UploadFrom(
                            path, isFolder, _remoteName, destination, CancellationToken.None);
                    }
                },
                string.Format(
                    LocalizationManager.Instance["Uploaded"], paths.Count - failed.Count));

            if (failed.Count > 0)
            {
                ErrorMessage = string.Format(
                    LocalizationManager.Instance["DropMissing"], string.Join(", ", failed));
            }
        }

        /// <summary>
        /// Asks before files of the same name in a folder of this location are written over. True to
        /// go ahead: nothing clashes, or the user said yes. When the folder cannot be read, the
        /// user is asked whether to go on without knowing.
        /// </summary>
        private async Task<bool> ConfirmReplacingAsync(string? folder, IEnumerable<string?> names, string titleKey)
        {
            try
            {
                var present = await _rcloneService.ListEntries(_remoteName, (folder ?? string.Empty).Trim('/'), false, CancellationToken.None);
                var clashes = names
                    .Where(n => !string.IsNullOrEmpty(n))
                    .Count(n => present.Any(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)));

                return clashes == 0 ||
                       await ThemedMessageBox.ShowAsync(
                           string.Format(LocalizationManager.Instance["TransferReplaces"], clashes),
                           LocalizationManager.Instance[titleKey],
                           MessageBoxButton.YesNo,
                           MessageBoxImage.Warning) == MessageBoxResult.Yes;
            }
            catch (Exception ex)
            {
                // Not known, so asked rather than assumed: it used to go ahead as though nothing
                // were there, and anything that was got written over without a word.
                _logger.LogDebug(ex, "Could not look inside {Folder} before adding files", folder);
                return await GoOnUncheckedAsync(titleKey);
            }
        }

        /// <summary>Whether to go on when what is already at the destination could not be read.</summary>
        private static async Task<bool> GoOnUncheckedAsync(string titleKey) =>
            await ThemedMessageBox.ShowAsync(
                LocalizationManager.Instance["TransferUnchecked"],
                LocalizationManager.Instance[titleKey],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes;

        /// <summary>
        /// Whether a name is free in a folder of this location: nothing else there has it. The
        /// entry being renamed may have it in another case, which is a change of case, not a clash.
        /// </summary>
        private async Task<bool> NameFreeAsync(string folder, string name, string renaming)
        {
            try
            {
                var present = await _rcloneService.ListEntries(_remoteName, (folder ?? string.Empty).Trim('/'), false, CancellationToken.None);
                return !present.Any(p =>
                    string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(p.Name, renaming, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                // Not known, so not risked: a rename over something is not undone.
                _logger.LogDebug(ex, "Could not look inside {Folder} before renaming", folder);
                return false;
            }
        }

        /// <summary>
        /// Runs one change to the files and puts the result on screen.
        ///
        /// The listing is read again afterwards because rclone has changed what is there and
        /// the window would otherwise go on showing what used to be. A failure is reported
        /// where the user is looking rather than only written to the log.
        /// </summary>
        private async Task RunFileOperation(Func<Task> operation, string doneMessage, bool refresh = true)
        {
            if (IsLoading)
            {
                return;
            }

            IsLoading = true;
            ErrorMessage = null;

            try
            {
                await operation();
                StatusText = doneMessage;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "File operation failed on {Remote}", _remoteName);
                ErrorMessage = ex.Message.Split('\n')[0].Trim();
                refresh = false;
            }
            finally
            {
                IsLoading = false;
            }

            if (refresh)
            {
                // Read again directly. Navigating to the folder already open does nothing, so
                // the list used to go on showing what had just been deleted or renamed.
                await LoadAsync(CurrentPath);
            }
        }

        [RelayCommand]
        private async Task NavigateToPath(string? path)
        {
            await NavigateAsync(path ?? string.Empty);
        }

        [RelayCommand]
        private async Task GoUp()
        {
            if (CanGoUp)
            {
                await NavigateAsync(RemoteEntry.ParentPath(CurrentPath));
            }
        }

        [RelayCommand]
        private async Task GoHome()
        {
            await NavigateAsync(string.Empty);
        }

        [RelayCommand]
        private async Task GoBack()
        {
            if (!CanGoBack)
            {
                return;
            }

            _forwardStack.Push(CurrentPath);
            var target = _backStack.Pop();
            await LoadAsync(target);
        }

        [RelayCommand]
        private async Task GoForward()
        {
            if (!CanGoForward)
            {
                return;
            }

            _backStack.Push(CurrentPath);
            var target = _forwardStack.Pop();
            await LoadAsync(target);
        }

        [RelayCommand]
        private async Task Refresh()
        {
            await LoadAsync(CurrentPath);
        }

        [RelayCommand]
        private void ToggleView()
        {
            IsGridView = !IsGridView;
        }

        [RelayCommand]
        private void ClearFilter()
        {
            FilterText = string.Empty;
        }

        private async Task NavigateAsync(string path)
        {
            if (string.Equals(path, CurrentPath, StringComparison.Ordinal) && _allItems.Count > 0)
            {
                return;
            }

            _backStack.Push(CurrentPath);
            _forwardStack.Clear();
            await LoadAsync(path);
        }

        private async Task LoadAsync(string path)
        {
            OnPropertyChanged(nameof(CanSearch));

            // Only cancel, never dispose: thumbnail workers from the previous
            // navigation may still be awaiting on this token, and awaiting a token
            // whose source has been disposed throws ObjectDisposedException.
            _navigationCts?.Cancel();

            var cts = new CancellationTokenSource();
            _navigationCts = cts;
            var token = cts.Token;

            IsLoading = true;
            ErrorMessage = null;
            SelectedItem = null;

            try
            {
                var entries = await _rcloneService.ListEntries(_remoteName, path, false, token);
                if (token.IsCancellationRequested)
                {
                    return;
                }

                CurrentPath = path;
                IsSearchResults = false;
                SearchSummary = string.Empty;
                _allItems.Clear();
                foreach (var entry in entries)
                {
                    _allItems.Add(new BrowserItem(entry));
                }

                BuildBreadcrumbs();
                ApplyFilter();
                RefreshNavigationState();

                _ = LoadThumbnailsAsync(token);
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer navigation; the newer one owns the UI state.
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to list {Remote}:{Path}", _remoteName, path);
                ErrorMessage = string.Format(
                    LocalizationManager.Instance["BrowserLoadFailed"],
                    ShortenError(ex.Message));
                _allItems.Clear();
                ApplyFilter();
            }
            finally
            {
                if (ReferenceEquals(_navigationCts, cts))
                {
                    IsLoading = false;
                }
            }
        }

        private void ApplyFilter()
        {
            IEnumerable<BrowserItem> query = _allItems;

            if (!ShowFiles)
            {
                query = query.Where(i => i.IsDir);
            }

            if (!string.IsNullOrWhiteSpace(FilterText))
            {
                var needle = FilterText.Trim();
                query = query.Where(i => i.Name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            // Folders always lead, whichever sort is active.
            IOrderedEnumerable<BrowserItem> ordered = query.OrderBy(i => i.IsDir ? 0 : 1);
            ordered = SortMode switch
            {
                BrowserSortField.Size => ordered.ThenByDescending(i => i.Entry.Size),
                BrowserSortField.Modified => ordered.ThenByDescending(i => i.Entry.ModTime ?? DateTimeOffset.MinValue),
                BrowserSortField.Type => ordered
                    .ThenBy(i => i.Entry.Extension, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
                _ => ordered.ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            };

            Items.Clear();
            foreach (var item in ordered)
            {
                Items.Add(item);
            }

            IsEmpty = Items.Count == 0;
            UpdateStatusText();
        }

        private void BuildBreadcrumbs()
        {
            Breadcrumbs.Clear();
            var segments = string.IsNullOrEmpty(CurrentPath)
                ? Array.Empty<string>()
                : CurrentPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

            Breadcrumbs.Add(new BreadcrumbItem(_remoteName, string.Empty, segments.Length == 0));

            var accumulated = string.Empty;
            for (var i = 0; i < segments.Length; i++)
            {
                accumulated = RemoteEntry.CombinePath(accumulated, segments[i]);
                Breadcrumbs.Add(new BreadcrumbItem(segments[i], accumulated, i == segments.Length - 1));
            }
        }

        private void RefreshNavigationState()
        {
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoForward));
            OnPropertyChanged(nameof(CanGoUp));
        }

        private void UpdateStatusText()
        {
            var folders = Items.Count(i => i.IsDir);
            var files = Items.Count - folders;
            StatusText = string.Format(
                LocalizationManager.Instance["BrowserItemCount"],
                folders,
                files);
        }

        private async Task LoadThumbnailsAsync(CancellationToken token)
        {
            if (!ShowThumbnails || token.IsCancellationRequested)
            {
                return;
            }

            var targets = Items
                .Where(i => i.CanHaveThumbnail && i.Thumbnail == null)
                .Take(MaxAutoThumbnails)
                .ToList();

            if (targets.Count == 0)
            {
                return;
            }

            // Marked before any worker starts, so every tile that is going to get a picture
            // shows that it is waiting from the outset rather than one at a time as the
            // workers happen to reach it.
            foreach (var target in targets)
            {
                target.IsThumbnailLoading = true;
            }

            var queue = new ConcurrentQueue<BrowserItem>(targets);
            var workers = new List<Task>(ThumbnailWorkers);

            for (var i = 0; i < ThumbnailWorkers; i++)
            {
                workers.Add(Task.Run(async () =>
                {
                    while (!token.IsCancellationRequested && queue.TryDequeue(out var item))
                    {
                        BitmapSource? bitmap = null;

                        try
                        {
                            bitmap = await _previewCache
                                .GetImageAsync(_remoteName, item.Entry, ThumbnailPixelWidth, token)
                                .ConfigureAwait(false);
                        }
                        finally
                        {
                            // Cleared whatever happened. A file the provider will not render
                            // has to stop saying it is working and go back to its icon, or
                            // the tile turns for as long as the window is open.
                            var loaded = bitmap;
                            var waiting = item;

                            await _dispatcher.InvokeAsync(() =>
                            {
                                if (loaded != null)
                                {
                                    waiting.Thumbnail = loaded;
                                }

                                waiting.IsThumbnailLoading = false;
                            });
                        }
                    }
                }, token));
            }

            try
            {
                await Task.WhenAll(workers);
            }
            catch (OperationCanceledException)
            {
                // Navigated away while thumbnails were still loading.
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Thumbnail loading stopped early");
            }
        }

        private async Task UpdatePreviewAsync(BrowserItem? item)
        {
            // Same reasoning as in LoadAsync: cancel, but leave disposal to the GC.
            _previewCts?.Cancel();
            _previewCts = null;

            PreviewImage = null;
            PreviewText = null;
            PreviewMessage = null;
            IsPreviewLoading = false;
            IsPlaybackActive = false;
            IsVideoSelected = item != null && !item.IsDir && item.Kind == RemoteEntryKind.Video;
            CanFullScreenPreview = item != null && !item.IsDir
                && (item.Entry.SupportsContentThumbnail || item.Entry.SupportsTextPreview);
            HasPreviewTarget = item != null;

            if (item == null)
            {
                PreviewName = string.Empty;
                PreviewTypeText = string.Empty;
                PreviewSizeText = string.Empty;
                PreviewModifiedText = string.Empty;
                PreviewPathText = string.Empty;
                return;
            }

            PreviewName = item.Name;
            PreviewTypeText = KindLabel(item.Kind);
            PreviewSizeText = item.IsDir ? "-" : RemoteEntry.FormatSize(item.Entry.Size);
            PreviewModifiedText = string.IsNullOrEmpty(item.ModifiedText) ? "-" : item.ModifiedText;
            PreviewPathText = _remoteName + ":" + item.FullPath;

            if (item.IsDir)
            {
                return;
            }

            var canRenderImage = item.Entry.SupportsContentThumbnail;
            var canRenderText = item.Entry.SupportsTextPreview;

            // No ffmpeg means no still frame, but the video can still be played.
            if (item.Entry.SupportsVideoThumbnail && !_previewCache.CanRenderVideoThumbnails)
            {
                PreviewMessage = LocalizationManager.Instance["BrowserVideoNeedsFfmpeg"];
                return;
            }

            if (!canRenderImage && !canRenderText)
            {
                PreviewMessage = LocalizationManager.Instance["BrowserNoPreview"];
                return;
            }

            // Images and text are fetched whole, so the size cap applies to them. A video
            // is range-read for a single frame, so its total size is irrelevant.
            if (!item.Entry.SupportsVideoThumbnail && item.Entry.Size > RemotePreviewCache.MaxPreviewBytes)
            {
                PreviewMessage = LocalizationManager.Instance["BrowserTooLargeForPreview"];
                return;
            }

            var cts = new CancellationTokenSource();
            _previewCts = cts;
            IsPreviewLoading = true;

            try
            {
                if (canRenderImage)
                {
                    var image = await _previewCache.GetImageAsync(
                        _remoteName, item.Entry, PreviewPixelWidth, cts.Token);

                    if (cts.Token.IsCancellationRequested)
                    {
                        return;
                    }

                    if (image != null)
                    {
                        PreviewImage = image;
                    }
                    else
                    {
                        PreviewMessage = LocalizationManager.Instance["BrowserNoPreview"];
                    }
                }
                else
                {
                    var text = await _previewCache.GetTextAsync(_remoteName, item.Entry, cts.Token);

                    if (cts.Token.IsCancellationRequested)
                    {
                        return;
                    }

                    if (!string.IsNullOrEmpty(text))
                    {
                        PreviewText = text;
                    }
                    else
                    {
                        PreviewMessage = LocalizationManager.Instance["BrowserNoPreview"];
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Selection moved on before this preview finished.
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Preview failed for {Path}", item.FullPath);
                PreviewMessage = LocalizationManager.Instance["BrowserNoPreview"];
            }
            finally
            {
                if (ReferenceEquals(_previewCts, cts))
                {
                    IsPreviewLoading = false;
                }
            }
        }

        /// <summary>
        /// Loopback URL for streaming the highlighted video, or null when it is not a video
        /// or the preview server is unavailable. Nothing is transferred until the player
        /// actually starts reading, so this stays cheap if the user never presses play.
        /// </summary>
        /// <summary>
        /// Asks the provider for a link anyone can open, and puts it on the clipboard.
        ///
        /// This is a share: whoever receives the link can reach the file without signing in,
        /// so it is only ever created when the user asks for it on a file they have picked.
        /// Providers that do not offer links simply say so.
        /// </summary>
        /// <param name="expire">How long the link should work, in rclone's notation ("7d"), or null for no limit.</param>
        /// <param name="expireLabel">The same span in words, for the message that follows.</param>
        public async Task<bool> CopyShareLinkAsync(
            CancellationToken cancellationToken,
            string? expire = null,
            string? expireLabel = null)
        {
            var item = SelectedItem;
            if (item == null)
            {
                return false;
            }

            PreviewMessage = LocalizationManager.Instance["BrowserCreatingLink"];

            try
            {
                var link = await _rcloneService.CreateShareLink(
                    _remoteName, item.Entry.Path, cancellationToken, expire);

                if (string.IsNullOrWhiteSpace(link))
                {
                    PreviewMessage = LocalizationManager.Instance["BrowserNoLink"];
                    return false;
                }

                Ui.CopyText(link);

                // rclone cannot say whether the provider honoured the limit: those that cannot
                // set one hand back a link that never expires. Promising otherwise would leave
                // someone believing a link had lapsed that is still open to anyone holding it.
                PreviewMessage = string.IsNullOrEmpty(expire)
                    ? LocalizationManager.Instance["BrowserLinkCopied"]
                    : string.Format(LocalizationManager.Instance["BrowserLinkCopiedExpiring"], expireLabel ?? expire);
                return true;
            }
            catch (OperationCanceledException)
            {
                PreviewMessage = null;
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not create a share link for {Path}", item.Entry.Path);
                PreviewMessage = LocalizationManager.Instance["BrowserNoLink"];
                return false;
            }
        }

        public async Task<string?> GetPlaybackUrlAsync(CancellationToken cancellationToken)
        {
            var item = SelectedItem;
            if (item == null || item.IsDir || item.Kind != RemoteEntryKind.Video)
            {
                return null;
            }

            return await _previewCache
                .GetStreamUrlAsync(_remoteName, item.Entry, cancellationToken)
                .ConfigureAwait(true);
        }

        private static string KindLabel(RemoteEntryKind kind)
        {
            var key = kind switch
            {
                RemoteEntryKind.Folder => "KindFolder",
                RemoteEntryKind.Image => "KindImage",
                RemoteEntryKind.Video => "KindVideo",
                RemoteEntryKind.Audio => "KindAudio",
                RemoteEntryKind.Document => "KindDocument",
                RemoteEntryKind.Archive => "KindArchive",
                RemoteEntryKind.Code => "KindCode",
                RemoteEntryKind.Text => "KindText",
                _ => "KindOther"
            };
            return LocalizationManager.Instance[key];
        }

        /// <summary>rclone errors can run to many lines; the banner only needs the gist.</summary>
        private static string ShortenError(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return string.Empty;
            }

            var firstLine = message
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?
                .Trim() ?? message.Trim();

            return firstLine.Length > 220 ? firstLine.Substring(0, 220) + "..." : firstLine;
        }

        private void UpdateDialogTitle()
        {
            DialogTitle = string.Format(
                LocalizationManager.Instance["SelectDirectoryFromRemote"],
                _remoteName);
        }

        private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!string.IsNullOrEmpty(e.PropertyName) && e.PropertyName != "CurrentLanguage")
            {
                return;
            }

            UpdateDialogTitle();
            UpdateStatusText();
            if (SelectedItem != null)
            {
                PreviewTypeText = KindLabel(SelectedItem.Kind);
            }
        }

        /// <summary>Detaches the localization hook so the dialog can be garbage collected.</summary>
        public void Cleanup()
        {
            LocalizationManager.Instance.PropertyChanged -= OnLanguageChanged;
            _navigationCts?.Cancel();
            _previewCts?.Cancel();
            _previewCache.StopServers();
        }
    }
}
