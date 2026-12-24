// Ported from the WPF app's RemoteManagerWindow: the same locations and the same actions, as a page.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.WinUI.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using Microsoft.Extensions.Logging;

namespace DriveSync.WinUI.Pages
{
    /// <summary>What the status pill on a row is saying.</summary>
    public enum RemoteStatusKind
    {
        None,
        Ok,
        SignedOut,
        Unreachable,

        /// <summary>Built out of other locations, one of which no longer exists.</summary>
        NeedsRepair
    }

    /// <summary>One configured storage location, with the result of its last test.</summary>
    public partial class RemoteListItem : ObservableObject
    {
        protected override void OnPropertyChanged(PropertyChangedEventArgs e)
        {
            if (Ui.Dispatcher.CheckAccess())
            {
                base.OnPropertyChanged(e);
            }
            else
            {
                Ui.Dispatcher.BeginInvoke(() => base.OnPropertyChanged(e));
            }
        }

        public RemoteListItem(string name, string type, IReadOnlyDictionary<string, string> config)
        {
            Name = name;
            Type = type;
            Config = config;
            IsLocalFolder = RemoteDefinitions.IsLocalFolder(type, config);
            Look = RemotePresentations.For(name, type, IsLocalFolder);
        }

        /// <summary>
        /// How this location is shown: a mark to recognise it by and a description of what
        /// kind of place it is. The row used to carry rclone's backend identifier instead,
        /// so the user read "smb" or "combine" as the description of their own storage.
        /// </summary>
        public RemotePresentation Look { get; }

        public string Name { get; }
        public string Type { get; }

        /// <summary>What rclone has stored for this location, as read from its config.</summary>
        public IReadOnlyDictionary<string, string> Config { get; }

        /// <summary>True when this is a folder on this computer rather than a shortcut.</summary>
        public bool IsLocalFolder { get; }

        /// <summary>Whether this location holds an account, and of which kind.</summary>
        public RemoteAccountKind AccountKind => RemoteAccounts.KindOf(Type, Config);

        public bool IsSignedOut => RemoteAccounts.IsSignedOut(Type, Config);

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(NeedsAttention))]
        [NotifyPropertyChangedFor(nameof(CanSignInFromRow))]
        [NotifyPropertyChangedFor(nameof(SignInLabel))]
        private RemoteStatusKind statusKind = RemoteStatusKind.None;

        [ObservableProperty]
        private string statusText = string.Empty;

        /// <summary>How full this location is, once the provider has been asked.</summary>
        [ObservableProperty]
        private string spaceText = string.Empty;

        /// <summary>True while the provider is being asked, so the row can show it is working.</summary>
        [ObservableProperty]
        private bool isLoadingSpace;

        /// <summary>The folder on this computer this location is open at, while it is.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsOpenAsFolder), nameof(CanOpenAsFolder), nameof(LiveText))]
        private string? openFolder;

        /// <summary>The address this location is shared at on the network, while it is.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsShared), nameof(IsNotShared), nameof(LiveText))]
        private string? sharedAt;

        public bool IsOpenAsFolder => !string.IsNullOrEmpty(OpenFolder);

        /// <summary>A folder on this computer is a folder already; opening it as one would add nothing.</summary>
        public bool CanOpenAsFolder => !IsLocalFolder && !IsOpenAsFolder;

        public bool IsShared => !string.IsNullOrEmpty(SharedAt);

        public bool IsNotShared => !IsShared;

        /// <summary>Said on the row while the location is open or shared, so it is not forgotten.</summary>
        public string LiveText
        {
            get
            {
                var parts = new List<string>();

                if (IsOpenAsFolder)
                {
                    parts.Add(string.Format(LocalizationManager.Instance["LiveOpenAt"], OpenFolder));
                }

                if (IsShared)
                {
                    parts.Add(string.Format(LocalizationManager.Instance["LiveSharedAt"], SharedAt));
                }

                return string.Join("  ·  ", parts);
            }
        }

        /// <summary>Marks the row itself, so a problem is visible without reading the pill.</summary>
        public bool NeedsAttention =>
            StatusKind == RemoteStatusKind.SignedOut ||
            StatusKind == RemoteStatusKind.Unreachable ||
            StatusKind == RemoteStatusKind.NeedsRepair;

        /// <summary>
        /// Parts of a combined location that point at storage which is no longer configured.
        /// While any of them is listed rclone will not open the location at all, so these are
        /// what have to go for it to work again.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasMissingMembers))]
        private IReadOnlyList<string> missingMembers = Array.Empty<string>();

        public bool HasMissingMembers => MissingMembers.Count > 0;

        /// <summary>The missing parts as one phrase, for a sentence that names them.</summary>
        public string MissingMembersText => string.Join(", ", MissingMembers);

        /// <summary>
        /// A signed out location that signs in through a browser has one obvious next step,
        /// so that step is offered on the row rather than hidden behind the actions menu.
        /// </summary>
        /// <summary>
        /// A signed out row carries its own way back in, whichever kind it is: the browser
        /// sign in for a cloud account, or the form for one with a user name and password.
        /// Without this the only route back was buried in the actions menu.
        /// </summary>
        public bool CanSignInFromRow =>
            (StatusKind == RemoteStatusKind.SignedOut || StatusKind == RemoteStatusKind.Unreachable) &&
            (AccountKind == RemoteAccountKind.BrowserSignIn || ShowEdit);

        /// <summary>Whether this application has a form that can edit this kind of location.</summary>
        // Any kind with settings: this application's own form where it has one, rclone's
        // description of the kind where it does not.
        private bool HasEditableForm => RemoteDefinitions.CanEdit(Type);

        //
        // Two different ideas, kept apart on purpose.
        //
        // An action that this kind of location simply does not have is not shown at all:
        // a network share has no browser sign in, a cloud account has no settings to type.
        // Greying those out fills the menu with entries that could never be used, and it
        // produced a plain contradiction, a working "Sign in" button on the row beside a
        // greyed out "Sign in" entry in its own menu.
        //
        // An action the location does have, but which makes no sense right now, is shown
        // and greyed: testing or signing out of somewhere already signed out.
        //

        /// <summary>Shown always; testing something signed out only reports what is known.</summary>
        public bool CanTest => !IsSignedOut;

        /// <summary>
        /// Only locations that sign in through a browser have this, and they have it whether
        /// or not they are signed in: signing in again is how the user moves one to a
        /// different account. Only the wording changes with the state.
        /// </summary>
        public bool ShowSignIn => AccountKind == RemoteAccountKind.BrowserSignIn;

        /// <summary>
        /// A browser based provider has nothing to type, so it has no form; its account is
        /// changed by signing in instead.
        /// </summary>
        public bool ShowEdit => AccountKind != RemoteAccountKind.BrowserSignIn && HasEditableForm;

        /// <summary>A location that holds no account of its own has nothing to sign out of.</summary>
        public bool ShowSignOut => AccountKind != RemoteAccountKind.None;

        /// <summary>Shown for those, greyed while there is no account attached to leave.</summary>
        public bool CanSignOut => ShowSignOut && !IsSignedOut;

        /// <summary>
        /// Three different jobs wear this label, so it says which one it is: attaching an
        /// account to a location that has none, renewing one that has stopped working, and
        /// moving a working location to a different account.
        /// </summary>
        public string SignInLabel
        {
            get
            {
                if (IsSignedOut)
                {
                    return LocalizationManager.Instance["SignInNow"];
                }

                return StatusKind == RemoteStatusKind.Unreachable
                    ? LocalizationManager.Instance["ReconnectRemote"]
                    : LocalizationManager.Instance["SignInDifferentAccount"];
            }
        }
    }

    /// <summary>
    /// Adds, tests, reauthorises and removes rclone remotes from the interface, so none of
    /// it requires a terminal.
    /// </summary>
    public sealed partial class StoragePage : Page, INotifyPropertyChanged
    {
        private readonly IRcloneService _rcloneService;
        private readonly ILogger<StoragePage>? _logger;

        private RemoteListItem? _selectedRemote;
        private string _statusMessage = string.Empty;
        private bool _isBusy;

        public StoragePage()
        {
            InitializeComponent();

            _rcloneService = App.ServiceProvider.GetRequiredService<IRcloneService>();
            _logger = App.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger<StoragePage>();

            Loaded += async (_, _) =>
            {
                // A location opened or shared, or one that stopped by itself, shows at once.
                LiveLocations.Changed += OnLiveLocationsChanged;
                await LoadRemotesAsync();
            };

            // Locations may have been added or removed meanwhile: the sync screen reads them again.
            Unloaded += (_, _) =>
            {
                LiveLocations.Changed -= OnLiveLocationsChanged;
                App.Main.AfterStorageChanged();
            };
        }

        /// <summary>The colour a row's status says itself in.</summary>
        public static Brush Ink(RemoteStatusKind kind) => (Brush)Application.Current.Resources[kind switch
        {
            RemoteStatusKind.Ok => "SystemFillColorSuccessBrush",
            RemoteStatusKind.SignedOut => "SystemFillColorCautionBrush",
            RemoteStatusKind.Unreachable or RemoteStatusKind.NeedsRepair => "SystemFillColorCriticalBrush",
            _ => "TextFillColorSecondaryBrush"
        }];

        /// <summary>A row that needs looking at is outlined in the warning colour.</summary>
        public static Brush RowEdge(bool needsAttention) => (Brush)Application.Current.Resources[
            needsAttention ? "SystemFillColorCautionBrush" : "CardStrokeColorDefaultBrush"];

        private void OnLiveLocationsChanged(object? sender, EventArgs e) =>
            Ui.Dispatcher.BeginInvoke(RefreshLive);

        /// <summary>Marks each row with where it is open or shared, if anywhere.</summary>
        private void RefreshLive()
        {
            foreach (var row in Remotes)
            {
                row.OpenFolder = LiveLocations.Find(row.Name, LiveKind.Folder)?.Where;
                row.SharedAt = LiveLocations.Find(row.Name, LiveKind.Share)?.Where;
            }
        }

        /// <summary>
        /// Opens a location as a folder on this computer, so any program can work with its
        /// files in place without a sync. When it is open already, this shows the folder.
        /// </summary>
        private async void OpenAsFolder_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            var open = LiveLocations.Find(selected.Name, LiveKind.Folder);
            if (open != null)
            {
                LocalPlaces.Show(open.Where, _logger);
                return;
            }

            // rclone needs WinFsp for this on Windows and cannot install it itself. Saying so
            // here, with the way to get it, beats an error from deep inside rclone.
            if (!LiveLocations.WinFspInstalled())
            {
                var answer = await ThemedMessageBox.ShowAsync(
                    LocalizationManager.Instance["WinFspNeeded"],
                    LocalizationManager.Instance["OpenAsFolderAction"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (answer == MessageBoxResult.Yes)
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(LiveLocations.WinFspDownload)
                        {
                            UseShellExecute = true
                        });
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Could not open the WinFsp download page");
                    }
                }

                return;
            }

            IsBusy = true;
            StatusMessage = string.Format(LocalizationManager.Instance["OpeningAsFolder"], selected.Name);

            try
            {
                var live = await LiveLocations.OpenAsFolderAsync(selected.Name, CancellationToken.None);
                StatusMessage = string.Format(LocalizationManager.Instance["OpenedAsFolder"], selected.Name, live.Where);
                LocalPlaces.Show(live.Where, _logger);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not open {Remote} as a folder", selected.Name);
                StatusMessage = string.Format(
                    LocalizationManager.Instance["OpenAsFolderFailed"], selected.Name, ex.Message.Split('\n')[0].Trim());
            }
            finally
            {
                IsBusy = false;
                RefreshLive();
            }
        }

        /// <summary>
        /// Closes a location opened as a folder. Files saved into it that have not reached the
        /// provider yet are named first: closing now would leave them until it is next opened.
        /// </summary>
        private async void CloseFolder_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            var open = selected == null ? null : LiveLocations.Find(selected.Name, LiveKind.Folder);
            if (selected == null || open == null)
            {
                return;
            }

            IsBusy = true;

            try
            {
                if (await LiveLocations.StopAskingAboutUploadsAsync(open, message => StatusMessage = message))
                {
                    StatusMessage = string.Format(LocalizationManager.Instance["FolderClosed"], selected.Name);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not close {Remote} as a folder", selected.Name);
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                IsBusy = false;
                RefreshLive();
            }
        }

        /// <summary>Shares a location on the network, or shows how to reach it while it is shared.</summary>
        private async void Share_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            var window = new ShareWindow(selected.Name, _logger);
            await window.ShowDialogAsync();
            RefreshLive();
        }

        private async void StopSharing_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            var share = selected == null ? null : LiveLocations.Find(selected.Name, LiveKind.Share);
            if (selected == null || share == null)
            {
                return;
            }

            IsBusy = true;

            try
            {
                if (await LiveLocations.StopAskingAboutUploadsAsync(share, message => StatusMessage = message))
                {
                    StatusMessage = string.Format(LocalizationManager.Instance["SharingStoppedFor"], selected.Name);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not stop sharing {Remote}", selected.Name);
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                IsBusy = false;
                RefreshLive();
            }
        }

        public ObservableCollection<RemoteListItem> Remotes { get; } =
            new ObservableCollection<RemoteListItem>();

        public RemoteListItem? SelectedRemote
        {
            get => _selectedRemote;
            set
            {
                _selectedRemote = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSelection));
                if (!ReferenceEquals(RemoteList.SelectedItem, value))
                {
                    RemoteList.SelectedItem = value;
                }
            }
        }

        public bool HasSelection => _selectedRemote != null;

        private bool _isEmpty;

        /// <summary>True when there is nothing configured yet, so the list can say so.</summary>
        public bool IsEmpty
        {
            get => _isEmpty;
            private set { _isEmpty = value; OnPropertyChanged(); }
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set { _isBusy = value; OnPropertyChanged(); }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            private set { _statusMessage = value; OnPropertyChanged(); }
        }

        private async Task LoadRemotesAsync()
        {
            var previous = SelectedRemote?.Name;
            Remotes.Clear();

            try
            {
                var remotes = await _rcloneService.ListRemoteDetails(CancellationToken.None);

                // Which locations actually exist, to judge the parts of a combined one by.
                var configured = new HashSet<string>(
                    remotes.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);

                // Reading the stored settings once tells which locations have had their
                // account cleared, so the list can say so itself rather than leaving the
                // user to discover it from a failure when they next try to use one.
                Dictionary<string, Dictionary<string, string>> configs;
                try
                {
                    configs = await _rcloneService.GetAllRemoteConfigs(CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Could not read the stored settings of the remotes");
                    configs = new Dictionary<string, Dictionary<string, string>>();
                }

                foreach (var remote in remotes.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var config = configs.TryGetValue(remote.Name, out var stored)
                        ? stored
                        : new Dictionary<string, string>();

                    var item = new RemoteListItem(remote.Name, remote.Type, config);

                    if (item.IsSignedOut)
                    {
                        item.StatusKind = RemoteStatusKind.SignedOut;
                        item.StatusText = LocalizationManager.Instance["RemoteSignedOut"];
                    }

                    // A location made of others cannot be opened at all while one of its
                    // parts is missing, and every operation on it fails the same way. It is
                    // worked out here from what has already been read, so the row can name
                    // the missing part instead of the user meeting it as a failure later.
                    if (config.TryGetValue("upstreams", out var upstreams))
                    {
                        var missing = CombineMembers.Missing(upstreams, configured);

                        if (missing.Count > 0)
                        {
                            item.MissingMembers = missing;
                            item.StatusKind = RemoteStatusKind.NeedsRepair;
                            item.StatusText = string.Format(
                                LocalizationManager.Instance["RemoteMissingMembers"],
                                item.MissingMembersText);
                        }
                    }

                    Remotes.Add(item);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not list remotes");
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }

            IsEmpty = Remotes.Count == 0;

            // Which are open as folders or shared, which the rows have just been rebuilt without.
            RefreshLive();

            // Asked for in the background, one location at a time: the list is usable
            // immediately and each row fills in its own figure when the provider answers.
            _ = LoadSpaceAsync(Remotes.ToList());

            SelectedRemote = previous == null
                ? null
                : Remotes.FirstOrDefault(r => r.Name == previous);
        }

        /// <summary>
        /// Asks each location how much room it has. Providers that do not keep a quota,
        /// a network share for instance, simply say nothing and the row stays as it was.
        /// </summary>
        private async Task LoadSpaceAsync(List<RemoteListItem> items)
        {
            // Asked all at once rather than one after another. Each location has its own
            // timeout, and a provider that has stopped answering spends all of it, so in
            // sequence a handful of locations took most of a minute before the last row
            // filled in. Every row shows its own spinner until its own answer arrives.
            await Task.WhenAll(items.Select(LoadSpaceForAsync));
        }

        private async Task LoadSpaceForAsync(RemoteListItem item)
        {
            item.IsLoadingSpace = true;

            try
            {
                var space = await _rcloneService.GetSpace(item.Name, CancellationToken.None);

                // Nothing at all comes back from a location with no account attached, and
                // from storage that keeps no quota of its own, a network share for instance.
                // Saying nothing is then the honest result; the status pill on the row
                // already explains a location that is signed out.
                item.SpaceText = RemoteSpaceText.Describe(space);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "No space information for {Remote}", item.Name);
            }
            finally
            {
                item.IsLoadingSpace = false;
            }
        }

        /// <summary>The rsync servers, kept by DriveSync rather than in rclone's settings.</summary>
        private async void RsyncServersButton_Click(object sender, RoutedEventArgs e)
        {
            var window = new RsyncServersWindow();
            await window.ShowDialogAsync();
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await LoadRemotesAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not refresh the storage list");
                StatusMessage = LocalizationManager.Instance["RemoteActionFailed"];
            }
        }

        private async void AddButton_Click(object sender, RoutedEventArgs e)
        {
            // Nothing may escape a handler declared this way: it has no caller to catch it,
            // so an exception here goes straight past everything and used to end the
            // application. Opening a window is more than it looks, and this one is on the
            // path someone follows the very first time they use the program.
            try
            {
                var dialog = new AddRemoteDialog(_rcloneService, Remotes.Select(r => r.Name));

                if (await dialog.ShowDialogAsync() == true)
                {
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["RemoteCreated"], dialog.CreatedRemoteName);
                    await LoadRemotesAsync();
                    SelectedRemote = Remotes.FirstOrDefault(r => r.Name == dialog.CreatedRemoteName);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not add a storage location");
                StatusMessage = LocalizationManager.Instance["RemoteActionFailed"];
            }
        }

        private async void TestButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            if (selected.IsSignedOut)
            {
                selected.StatusText = LocalizationManager.Instance["RemoteSignedOut"];
                StatusMessage = string.Format(
                    LocalizationManager.Instance["SignedOutCannotTest"], selected.Name);
                return;
            }

            IsBusy = true;
            StatusMessage = string.Format(LocalizationManager.Instance["TestingNamedRemote"], selected.Name);

            try
            {
                var failure = await _rcloneService.TestRemote(selected.Name, CancellationToken.None);

                selected.StatusKind = failure == null
                    ? RemoteStatusKind.Ok
                    : RemoteStatusKind.Unreachable;
                selected.StatusText = failure == null
                    ? LocalizationManager.Instance["RemoteConnected"]
                    : LocalizationManager.Instance["RemoteUnreachable"];

                if (failure == null && string.IsNullOrEmpty(selected.SpaceText))
                {
                    // It could not answer when the list was built; now that it can, ask again.
                    _ = LoadSpaceAsync(new List<RemoteListItem> { selected });
                }

                StatusMessage = failure ?? string.Format(
                    LocalizationManager.Instance["RemoteTestOk"], selected.Name);
            }
            catch (Exception ex)
            {
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// Attaches an account through the provider's browser sign in, whether the location
        /// was signed out first or is simply being moved to a different account. rclone
        /// opens the provider's page; the app waits for it to finish rather than asking the
        /// user to run anything themselves.
        /// </summary>
        private async void ReconnectButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            if (selected.AccountKind != RemoteAccountKind.BrowserSignIn)
            {
                StatusMessage = string.Format(
                    LocalizationManager.Instance[selected.AccountKind == RemoteAccountKind.Credentials
                        ? "SignInUsesEdit"
                        : "NoAccountToSignOut"],
                    selected.Name);
                return;
            }

            var answer = await ThemedMessageBox.ShowAsync(
                string.Format(LocalizationManager.Instance["ReconnectPrompt"], selected.Name),
                LocalizationManager.Instance["RemoteManagerTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            IsBusy = true;
            StatusMessage = LocalizationManager.Instance["ReconnectWaiting"];

            var name = selected.Name;

            try
            {
                await _rcloneService.SignInRemote(name, selected.Type, CancellationToken.None);

                var failure = await _rcloneService.TestRemote(name, CancellationToken.None);

                // The sign in rewrites the stored settings, so the list is read again for
                // the new state before the result is shown against the location.
                await LoadRemotesAsync();

                var refreshed = Remotes.FirstOrDefault(r => r.Name == name);
                if (refreshed != null)
                {
                    refreshed.StatusKind = failure == null
                        ? RemoteStatusKind.Ok
                        : RemoteStatusKind.Unreachable;
                    refreshed.StatusText = failure == null
                        ? LocalizationManager.Instance["RemoteConnected"]
                        : LocalizationManager.Instance["RemoteUnreachable"];
                }

                StatusMessage = failure ?? string.Format(
                    LocalizationManager.Instance["RemoteTestOk"], name);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Reconnect failed for {Remote}", selected.Name);
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// The locations that wrap this one or include it: an encrypted location, a shortcut, a
        /// compressed one or a pool over it. Empty when there are none or the settings cannot be
        /// read; this only adds a warning.
        /// </summary>
        private async Task<IReadOnlyList<string>> LocationsBuiltOnAsync(string remote)
        {
            var found = new List<string>();

            try
            {
                foreach (var (name, config) in await _rcloneService.GetAllRemoteConfigs(CancellationToken.None))
                {
                    if (string.Equals(name, remote, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var wraps = config.TryGetValue("remote", out var under) &&
                                string.Equals(CombineMembers.TargetOf(under ?? string.Empty), remote, StringComparison.OrdinalIgnoreCase) &&
                                (under ?? string.Empty).Contains(':');

                    var includes = config.TryGetValue("upstreams", out var upstreams) &&
                                   CombineMembers.Split(upstreams).Any(e =>
                                       string.Equals(CombineMembers.TargetOf(e), remote, StringComparison.OrdinalIgnoreCase));

                    if (wraps || includes)
                    {
                        found.Add(name);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Could not look for locations built on {Remote}", remote);
            }

            return found;
        }

        /// <summary>
        /// The schedules that sync from or to a location, by the name they are listed under.
        /// Empty when there are none, and also when the schedules cannot be read: this only
        /// adds a warning, and must never stand in the way of removing a location.
        /// </summary>
        private IReadOnlyList<string> SchedulesUsing(string remote)
        {
            var found = new List<string>();

            try
            {
                using var service = new Microsoft.Win32.TaskScheduler.TaskService();

                foreach (var task in service.RootFolder.AllTasks
                             .Where(t => t.Name.StartsWith("DriveSync_", StringComparison.OrdinalIgnoreCase)))
                {
                    var stored = ScheduledRun.ReadSettings(task);
                    if (stored == null)
                    {
                        continue;
                    }

                    var uses =
                        (stored.TryGetValue("source", out var source) &&
                         string.Equals(source, remote, StringComparison.OrdinalIgnoreCase)) ||
                        (stored.TryGetValue("target", out var target) &&
                         string.Equals(target, remote, StringComparison.OrdinalIgnoreCase));

                    if (uses)
                    {
                        found.Add(DriveSync.WPF.ViewModels.ScheduledTaskItem.FromTask(task).Description);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Could not look for schedules that use {Remote}", remote);
            }

            return found;
        }

        private async void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            // A schedule names its places when it is made, so one that uses this location
            // would go on starting and failing every night with nothing said here about it.
            var schedules = SchedulesUsing(selected.Name);

            var question = schedules.Count == 0
                ? string.Format(LocalizationManager.Instance["ConfirmDeleteRemote"], selected.Name)
                : string.Format(
                    LocalizationManager.Instance["ConfirmDeleteRemoteWithSchedules"],
                    selected.Name,
                    string.Join("\n", schedules.Select(s => "• " + s)));

            // What else stops working with it: locations built on it, an encrypted one, a shortcut
            // or a pool over it, and saved jobs that use it. Removing it used to break those with
            // nothing said.
            var dependents = await LocationsBuiltOnAsync(selected.Name);
            var jobs = SavedJobStore.Load()
                .Where(j => string.Equals(j.SourceRemote, selected.Name, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(j.TargetRemote, selected.Name, StringComparison.OrdinalIgnoreCase))
                .Select(j => j.Name)
                .ToList();

            if (dependents.Count > 0)
            {
                question += "\n\n" + string.Format(
                    LocalizationManager.Instance["DeleteRemoteDependents"], string.Join("\n", dependents.Select(d => "• " + d)));
            }

            if (jobs.Count > 0)
            {
                question += "\n\n" + string.Format(
                    LocalizationManager.Instance["DeleteRemoteJobs"], string.Join("\n", jobs.Select(j => "• " + j)));
            }

            var answer = await ThemedMessageBox.ShowAsync(
                question,
                LocalizationManager.Instance["RemoteManagerTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            // An encrypted location's password is the only key to what was stored through it, and
            // removing the location removes that password. Nothing is deleted, but without the
            // password written down elsewhere the files can never be read again; that is said, and
            // confirmed by typing the name.
            if (string.Equals(selected.Type, "crypt", StringComparison.OrdinalIgnoreCase) &&
                !await TypedConfirmation.AskAsync(
                    string.Format(LocalizationManager.Instance["DeleteCryptTitle"], selected.Name),
                    string.Format(LocalizationManager.Instance["DeleteCryptExplain"], selected.Name),
                    selected.Name,
                    LocalizationManager.Instance["DeleteCryptAccept"]))
            {
                return;
            }

            try
            {
                // Closed first if it is open as a folder or shared: those would otherwise go on
                // running against a location that no longer exists.
                foreach (var live in LiveLocations.All
                             .Where(l => string.Equals(l.Remote, selected.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    if (!await LiveLocations.StopAskingAboutUploadsAsync(live, message => StatusMessage = message))
                    {
                        // Kept open on the user's word, so the location is kept too.
                        return;
                    }
                }

                await _rcloneService.DeleteRemote(selected.Name, CancellationToken.None);

                // Nothing about it is to be opened again at the next start either.
                LiveLocations.ForgetLocation(selected.Name);

                StatusMessage = string.Format(
                    LocalizationManager.Instance["RemoteDeleted"], selected.Name);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not delete remote {Remote}", selected.Name);
                await ThemedMessageBox.ShowAsync(
                    ex.Message,
                    LocalizationManager.Instance["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }

            await LoadRemotesAsync();
        }

        /// <summary>
        /// Changes the settings of a remote in place, for example pointing the network share
        /// at a different server or user. Providers that sign in through a browser have no
        /// settings to type, so those are changed by signing in again instead.
        /// </summary>
        private async void EditButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            var definition = RemoteDefinitions.All
                .FirstOrDefault(d => string.Equals(d.Type, selected.Type, StringComparison.OrdinalIgnoreCase));

            RemoteTypeDefinition? built = null;

            if (definition == null)
            {
                // A kind this application has no form for, set up somewhere else. rclone
                // describes its settings, so a form is made from that.
                try
                {
                    var options = await _rcloneService.GetBackendOptions(selected.Type, CancellationToken.None);
                    if (options != null)
                    {
                        built = RemoteDefinitions.FromBackend(selected.Type, options, selected.Config);
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Could not read rclone's description of {Type}", selected.Type);
                }

                if (built == null || built.Fields.Length == 0)
                {
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["RemoteTypeNotEditable"], selected.Type);
                    return;
                }

                definition = built;
            }

            if (definition.RequiresSignIn)
            {
                StatusMessage = LocalizationManager.Instance["EditNotSupportedForSignIn"];
                return;
            }

            // As above: an exception escaping this handler has nowhere to go but the top.
            try
            {
                var dialog = new AddRemoteDialog(
                    _rcloneService,
                    Remotes.Select(r => r.Name),
                    selected.Name,
                    selected.Type,
                    RemoteDefinitions.KeyFor(selected.Type, selected.Config),
                    built);

                if (await dialog.ShowDialogAsync() == true)
                {
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["RemoteUpdated"], selected.Name);
                    await LoadRemotesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not edit {Remote}", selected.Name);
                StatusMessage = LocalizationManager.Instance["RemoteActionFailed"];
            }
        }

        /// <summary>
        /// Signs out of an account without removing the location, so a different account can
        /// be attached to it afterwards. Locations that wrap others, a combined view or an
        /// encrypted folder, hold no account of their own and say so instead: an encrypted
        /// folder's password is the key to the data, and clearing it would lose access to
        /// everything stored through it.
        /// </summary>
        private async void SignOutButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            if (selected.AccountKind == RemoteAccountKind.None)
            {
                StatusMessage = string.Format(
                    LocalizationManager.Instance["NoAccountToSignOut"], selected.Name);
                return;
            }

            var browserSignIn = selected.AccountKind == RemoteAccountKind.BrowserSignIn;

            var answer = await ThemedMessageBox.ShowAsync(
                string.Format(
                    LocalizationManager.Instance[browserSignIn ? "ConfirmSignOut" : "ConfirmSignOutCredentials"],
                    selected.Name),
                LocalizationManager.Instance["RemoteManagerTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            IsBusy = true;
            StatusMessage = LocalizationManager.Instance["SigningOut"];

            var name = selected.Name;

            try
            {
                await _rcloneService.SignOutRemote(
                    name,
                    RemoteAccounts.KeysToClear(selected.Type, selected.Config),
                    CancellationToken.None);

                // Read back rather than assume: the list then shows the state on disk.
                await LoadRemotesAsync();

                var signedOut = Remotes.FirstOrDefault(r => r.Name == name);
                if (signedOut != null)
                {
                    signedOut.StatusKind = RemoteStatusKind.SignedOut;
                }

                StatusMessage = string.Format(
                    LocalizationManager.Instance[browserSignIn
                        ? "RemoteSignedOutDetail"
                        : "RemoteSignedOutCredentialsDetail"],
                    name);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Sign out failed for {Remote}", name);
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// Opens a row's actions. The row becomes the selection first, so every action
        /// behaves exactly as it did when these were buttons in a toolbar above the list.
        /// </summary>
        /// <summary>
        /// Takes the parts that no longer exist out of a combined location, so that it opens
        /// again.
        ///
        /// This is the repair offered on the row itself. Nothing is deleted anywhere: an
        /// entry in this list is only a reference to another location, and the storage behind
        /// the parts that remain is untouched. Doing it here rather than in the edit form
        /// matters, because the form lists the locations that exist and so cannot show a part
        /// that has gone: the person looking at it would have no way to see the problem, let
        /// alone correct it.
        /// </summary>
        private async void RepairMembers_Click(object sender, RoutedEventArgs e)
        {
            var item = (sender as FrameworkElement)?.Tag as RemoteListItem ?? SelectedRemote;

            if (item == null || !item.HasMissingMembers)
            {
                return;
            }

            SelectedRemote = item;

            try
            {
                var answer = await ThemedMessageBox.ShowAsync(
                    string.Format(
                        LocalizationManager.Instance["RepairMembersQuestion"],
                        item.Name,
                        item.MissingMembersText),
                    LocalizationManager.Instance["RepairMembersTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (answer != MessageBoxResult.Yes)
                {
                    return;
                }

                var config = await _rcloneService.GetRemoteConfig(item.Name, CancellationToken.None);

                if (!config.TryGetValue("upstreams", out var upstreams))
                {
                    return;
                }

                var repaired = CombineMembers.Without(upstreams, item.MissingMembers);

                if (string.IsNullOrWhiteSpace(repaired))
                {
                    // Every part was missing, so there would be nothing left to combine.
                    // Emptying it would leave a location that still cannot be opened; saying
                    // so leaves the choice of deleting or rebuilding it with the user.
                    StatusMessage = LocalizationManager.Instance["RepairMembersNothingLeft"];
                    return;
                }

                await _rcloneService.UpdateRemote(
                    item.Name,
                    new Dictionary<string, string> { ["upstreams"] = repaired },
                    CancellationToken.None);

                StatusMessage = string.Format(
                    LocalizationManager.Instance["RepairMembersDone"], item.Name);

                await LoadRemotesAsync();
                SelectedRemote = Remotes.FirstOrDefault(r => r.Name == item.Name);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not repair {Remote}", item.Name);
                StatusMessage = LocalizationManager.Instance["RemoteActionFailed"];
            }
        }

        /// <summary>A row's "…" button: its actions, as this kind of location has them.</summary>
        private void RowMenu_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement element || element.Tag is not RemoteListItem item)
            {
                return;
            }

            SelectedRemote = item;

            var text = LocalizationManager.Instance;
            var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };

            void Add(string label, string? glyph, RoutedEventHandler handler, bool show = true, bool enabled = true)
            {
                if (!show)
                {
                    return;
                }

                var entry = new MenuFlyoutItem { Text = label, IsEnabled = enabled };
                if (glyph != null)
                {
                    entry.Icon = new FontIcon { Glyph = glyph };
                }

                entry.Click += handler;
                menu.Items.Add(entry);
            }

            // What this kind of location does not have is not shown; what makes no sense now is greyed.
            Add(text["TestRemote"], "\uE9D5", TestButton_Click, enabled: item.CanTest);
            Add(item.SignInLabel, "\uE8D7", ReconnectButton_Click, show: item.ShowSignIn);
            Add(text["RepairMembersAction"], "\uE90F", RepairMembers_Click, show: item.HasMissingMembers);
            Add(text["EditRemote"], "\uE70F", EditButton_Click, show: item.ShowEdit);
            Add(text["SignOutRemote"], "\uF3B1", SignOutButton_Click, show: item.ShowSignOut, enabled: item.CanSignOut);
            menu.Items.Add(new MenuFlyoutSeparator());
            Add(text["OpenAsFolderAction"], "\uE8B7", OpenAsFolder_Click, show: item.CanOpenAsFolder);
            Add(text["ShowFolderAction"], "\uE8B7", OpenAsFolder_Click, show: item.IsOpenAsFolder);
            Add(text["CloseFolderAction"], null, CloseFolder_Click, show: item.IsOpenAsFolder);
            Add(text["ShareAction"], "\uE72D", Share_Click, show: item.IsNotShared);
            Add(text["SharingDetailsAction"], "\uE72D", Share_Click, show: item.IsShared);
            Add(text["StopSharingAction"], null, StopSharing_Click, show: item.IsShared);
            menu.Items.Add(new MenuFlyoutSeparator());
            Add(text["EmptyTrash"], "\uE74D", EmptyTrash_Click);
            Add(text["FindDuplicates"], "\uE8C8", FindDuplicates_Click);
            Add(text["SpaceUsage"], "\uEDA2", SpaceUsage_Click);
            menu.Items.Add(new MenuFlyoutSeparator());

            var delete = new MenuFlyoutItem
            {
                Text = text["TaskDelete"],
                Icon = new FontIcon { Glyph = "\uE74D" },
                Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"]
            };
            delete.Click += DeleteButton_Click;
            menu.Items.Add(delete);

            menu.ShowAt(element);
        }

        private void RemoteList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ReferenceEquals(SelectedRemote, RemoteList.SelectedItem))
            {
                SelectedRemote = RemoteList.SelectedItem as RemoteListItem;
            }
        }

        /// <summary>The repair offered on the row itself, where the problem is stated.</summary>
        private void RowRepair_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { Tag: RemoteListItem item })
            {
                SelectedRemote = item;
                RepairMembers_Click(sender, e);
            }
        }

        /// <summary>Signs a row in without going through its menu first.</summary>
        private void RowSignIn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement element || element.Tag is not RemoteListItem item)
            {
                return;
            }

            SelectedRemote = item;

            // A cloud account signs back in through the browser; one with a user name and
            // password is filled in on the form instead.
            if (item.AccountKind == RemoteAccountKind.BrowserSignIn)
            {
                ReconnectButton_Click(sender, e);
            }
            else
            {
                EditButton_Click(sender, e);
            }
        }

        /// <summary>
        /// Empties the provider's own recycle bin. Files deleted from a cloud account often
        /// sit there still taking up the quota, which is why a location can read as full
        /// after a clear-out.
        /// </summary>
        private async void EmptyTrash_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            var answer = await ThemedMessageBox.ShowAsync(
                string.Format(LocalizationManager.Instance["ConfirmEmptyTrash"], selected.Name),
                LocalizationManager.Instance["RemoteManagerTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            IsBusy = true;
            StatusMessage = LocalizationManager.Instance["EmptyingTrash"];

            try
            {
                await _rcloneService.EmptyTrash(selected.Name, CancellationToken.None);
                StatusMessage = string.Format(
                    LocalizationManager.Instance["TrashEmptied"], selected.Name);
                await LoadRemotesAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not empty the trash for {Remote}", selected.Name);
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// Reports files kept under the same name, which some providers allow and which
        /// then quietly take up room twice. Nothing is removed here: which copy to keep is
        /// the user's decision.
        /// </summary>
        private async void FindDuplicates_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            IsBusy = true;
            StatusMessage = LocalizationManager.Instance["LookingForDuplicates"];

            try
            {
                var duplicates = await _rcloneService.FindDuplicates(
                    selected.Name, string.Empty, CancellationToken.None);

                if (duplicates.Count == 0)
                {
                    StatusMessage = string.Format(
                        LocalizationManager.Instance["NoDuplicatesFound"], selected.Name);
                    await ThemedMessageBox.ShowAsync(
                        string.Format(LocalizationManager.Instance["NoDuplicatesFound"], selected.Name),
                        LocalizationManager.Instance["DuplicatesTitle"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                var listed = string.Join("\n", duplicates.Take(20).Select(d => "  " + d.Name));
                var more = duplicates.Count > 20
                    ? "\n" + string.Format(LocalizationManager.Instance["AndMoreItems"], duplicates.Count - 20)
                    : string.Empty;

                StatusMessage = string.Format(
                    LocalizationManager.Instance["DuplicatesFound"], duplicates.Count);

                await ThemedMessageBox.ShowAsync(
                    string.Format(LocalizationManager.Instance["DuplicatesFound"], duplicates.Count)
                        + "\n\n" + listed + more,
                    LocalizationManager.Instance["DuplicatesTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Could not look for duplicates in {Remote}", selected.Name);
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// Adds up what each folder holds, so a location that is filling up can be explained
        /// rather than just reported. Built from one recursive listing, which on a large
        /// account takes a while, so it can be left running while the window stays usable.
        /// </summary>
        private void SpaceUsage_Click(object sender, RoutedEventArgs e)
        {
            var selected = SelectedRemote;
            if (selected == null)
            {
                return;
            }

            // A window of its own, which can be gone down into folder by folder, rather than a
            // message listing the top fifteen.
            new SpaceWindow(_rcloneService, selected.Name, string.Empty).ShowModeless();
        }


        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
