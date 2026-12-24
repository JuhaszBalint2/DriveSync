using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.WPF;

namespace DriveSync.Infrastructure.Services
{
    public enum SyncType
    {
        Mirror, // Uses rclone sync.
        Backup, // Uses rclone copy.
        Move,   // Uses rclone move.

        /// <summary>
        /// Both places end up holding the same files, whichever side a change was made on.
        /// Uses rclone bisync, which keeps a record of the previous state so it can tell a
        /// new file from a deleted one, and which therefore has to be told to establish that
        /// record the first time a pair of places is used.
        /// </summary>
        TwoWay
    }

    public interface IRcloneService
    {
        Task<bool> ValidateRcloneInstallation();
        Task<string[]> ListRemotes();
        Task<string[]> ListDirectories(string remote, string path = "");

        /// <summary>
        /// Lists one directory level of a remote, returning both folders and files with
        /// their size, modification time and MIME type.
        /// </summary>
        /// <param name="remote">Remote name, without the trailing colon.</param>
        /// <param name="path">Path relative to the remote root; empty for the root.</param>
        /// <param name="foldersOnly">When true, files are excluded from the listing.</param>
        Task<RemoteEntry[]> ListEntries(
            string remote,
            string path = "",
            bool foldersOnly = false,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Copies a single remote file to a local path, creating parent directories as needed.
        /// Used to populate the preview cache.
        /// </summary>
        Task DownloadFile(
            string remote,
            string path,
            string destinationFile,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Removes a file, or a folder and everything inside it. rclone has a separate
        /// command for each, and asking the wrong one either refuses or takes far more than
        /// was meant, so which it is has to be known rather than guessed.
        /// On this computer it goes to the Recycle Bin; something that cannot is left alone,
        /// with <see cref="DriveSync.WPF.Services.NoRecycleBinException"/>, unless deleting it
        /// for good was confirmed. Whatever is deleted is added to the list of deleted files.
        /// </summary>
        Task DeleteEntry(
            string remote,
            string path,
            bool isDirectory,
            CancellationToken cancellationToken = default,
            DriveSync.WPF.Services.DeletionDetails? details = null);

        /// <summary>How many files a place holds and how large they are together.</summary>
        Task<(long Files, long Bytes)> CountFiles(string remote, string path, CancellationToken cancellationToken = default);

        /// <summary>
        /// Writes down where a sync is writing, when that sync keeps what it replaces, so the
        /// kept files can later be put back in the right place. Never throws: a record that
        /// cannot be written must not stop the sync it describes.
        /// </summary>
        Task RecordKeptDestination(
            IReadOnlyList<string> syncArguments,
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            string? scheduleName = null);

        /// <summary>The files a two way sync kept both versions of, under the first place.</summary>
        Task<IReadOnlyList<TwoWayConflict>> FindTwoWayConflicts(
            string remote, string path, CancellationToken cancellationToken = default);

        /// <summary>
        /// Settles one conflict on both places at once: the chosen version takes the file's
        /// own name again and the other is removed.
        /// </summary>
        Task ResolveTwoWayConflict(
            string firstRemote,
            string firstPath,
            string secondRemote,
            string secondPath,
            string conflictPath,
            bool keepFirst,
            CancellationToken cancellationToken = default);

        /// <summary>Removes one folder of kept files, and its record.</summary>
        Task DeleteKeptFolder(string remote, string folderName, CancellationToken cancellationToken = default);

        /// <summary>
        /// The folders of kept files on a location that are older than the given number of
        /// days. A folder whose age cannot be told is never included.
        /// </summary>
        Task<IReadOnlyList<string>> FindKeptFoldersOlderThan(
            string remote, int days, CancellationToken cancellationToken = default);

        /// <summary>
        /// Removes the kept folders older than the user's retention setting. Returns how many
        /// were removed. Never throws.
        /// </summary>
        Task<int> PruneKeptFiles(string remote, CancellationToken cancellationToken = default);

        /// <summary>The record for one folder of kept files, or null if there is none.</summary>
        Task<KeptRecord?> ReadKeptRecord(
            string remote,
            string folderName,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Copies kept files back into the folder they were taken from, moving whatever they
        /// replace aside first so that the restore can itself be undone.
        /// </summary>
        Task<RestoreOutcome> RestoreKeptFiles(
            string remote,
            string keptPath,
            string destinationPath,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Everything under a folder whose name contains the given text, at any depth, as
        /// entries whose paths are relative to the location's root.
        /// </summary>
        Task<RemoteEntry[]> SearchEntries(
            string remote, string path, string text, CancellationToken cancellationToken = default);

        /// <summary>Moves or copies an entry into another folder of the same location.</summary>
        Task TransferWithin(
            string remote,
            string path,
            bool isDirectory,
            string destinationFolder,
            bool move,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// The settings rclone knows for a storage type, or null when rclone does not know
        /// the type at all.
        /// </summary>
        Task<IReadOnlyList<BackendOption>?> GetBackendOptions(string type, CancellationToken cancellationToken = default);

        /// <summary>
        /// Every kind of storage rclone can reach, in the order rclone lists them. Empty if
        /// rclone could not be asked, which is not fatal: the kinds this application has its own
        /// wording for are still offered.
        /// </summary>
        Task<IReadOnlyList<BackendKind>> ListBackends(CancellationToken cancellationToken = default);

        /// <summary>Gives an entry a new name, leaving it where it is.</summary>
        Task RenameEntry(string remote, string path, string newName, CancellationToken cancellationToken = default);

        /// <summary>Makes a folder, including any folders above it that do not exist yet.</summary>
        Task CreateFolder(string remote, string path, CancellationToken cancellationToken = default);

        /// <summary>Copies one entry out of a location and onto this computer.</summary>
        Task DownloadTo(
            string remote,
            string path,
            bool isDirectory,
            string destination,
            CancellationToken cancellationToken = default);

        /// <summary>Copies something from this computer into a folder of a location.</summary>
        Task UploadFrom(
            string localPath,
            bool isDirectory,
            string remote,
            string targetFolder,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Reads at most maxBytes bytes from the start of a remote file as text,
        /// for the preview pane.
        /// </summary>
        Task<string> ReadTextHead(
            string remote,
            string path,
            int maxBytes,
            CancellationToken cancellationToken = default);

        /// <summary>Configured remotes with their backend type.</summary>
        Task<RemoteInfo[]> ListRemoteDetails(CancellationToken cancellationToken = default);

        /// <summary>Creates a remote in rclone.conf, obscuring any password fields.</summary>
        Task CreateRemote(
            string name,
            string type,
            IDictionary<string, string> options,
            bool attachToSignedInAccount = false,
            CancellationToken cancellationToken = default);

        /// <summary>Clears the named credentials, leaving the remote configured.</summary>
        Task SignOutRemote(
            string name,
            IEnumerable<string> keysToClear,
            CancellationToken cancellationToken = default);

        /// <summary>Changes settings on an existing remote.</summary>
        Task UpdateRemote(
            string name,
            IDictionary<string, string> options,
            CancellationToken cancellationToken = default);

        /// <summary>Current settings of a remote, for pre-filling an edit form.</summary>
        Task<Dictionary<string, string>> GetRemoteConfig(
            string name,
            CancellationToken cancellationToken = default);

        /// <summary>Settings of every configured remote, as rclone stores them.</summary>
        Task<Dictionary<string, Dictionary<string, string>>> GetAllRemoteConfigs(
            CancellationToken cancellationToken = default);

        /// <summary>Runs a provider's browser sign in and returns the resulting token.</summary>
        Task<string> AuthorizeRemote(
            string type,
            string? clientId = null,
            string? clientSecret = null,
            CancellationToken cancellationToken = default);

        Task DeleteRemote(string name, CancellationToken cancellationToken = default);

        /// <summary>Returns null when the remote is reachable, otherwise the failure reason.</summary>
        Task<string?> TestRemote(string name, CancellationToken cancellationToken = default);

        /// <summary>How much room a location has, or null when the provider does not say.</summary>
        Task<RemoteSpace?> GetSpace(string remote, CancellationToken cancellationToken = default);

        /// <summary>Compares two places file by file without changing either of them.</summary>
        /// <param name="download">
        /// Reads every file from both places and compares the contents themselves, for places
        /// that share no kind of checksum. Slow: everything is downloaded.
        /// </param>
        /// <param name="oneWay">
        /// Only whether everything at the source is at the destination, unchanged: files found
        /// only at the destination, as a copy leaves them, are not counted as differences.
        /// </param>
        /// <param name="settings">Whose filters to compare with: the user's when none are given.</param>
        /// <param name="reportFile">Where rclone writes one line per file and what it found.</param>
        Task<CheckOutcome> CompareDirectories(
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            CancellationToken cancellationToken = default,
            bool download = false,
            bool oneWay = false,
            DriveSync.WPF.AppSettings? settings = null,
            string? reportFile = null);

        /// <summary>
        /// A link anyone can open, for providers that offer them. With an expiry, such as "7d",
        /// the link stops working after that long on providers that support it; providers that
        /// do not ignore it, and their link does not expire.
        /// </summary>
        Task<string?> CreateShareLink(
            string remote,
            string path,
            CancellationToken cancellationToken = default,
            string? expire = null);

        /// <summary>
        /// Downloads what a web address points to straight into a folder of a location. With no
        /// name given, the name is taken from the address, or failing that from what the web
        /// server says it is; nothing already there is overwritten.
        /// </summary>
        Task<UrlCopyResult> CopyFromUrl(
            string remote,
            string folder,
            string url,
            string? fileName,
            CancellationToken cancellationToken = default);

        /// <summary>Which of the provider's own records of earlier files a location offers.</summary>
        Task<ProviderHistoryKind> GetProviderHistoryKind(string remote, CancellationToken cancellationToken = default);

        /// <summary>
        /// The files the provider still holds that are no longer in place: deleted files waiting
        /// in its trash, or earlier versions of files, in and below a folder.
        /// </summary>
        Task<IReadOnlyList<ProviderHistoryItem>> ListProviderHistory(
            string remote,
            string folder,
            ProviderHistoryKind kind,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Puts an item from the provider's history back in place, and returns the path it was
        /// restored to. A deleted file never replaces one that is there now; it is restored under
        /// a name of its own instead. An earlier version becomes the current one.
        /// </summary>
        Task<string> RestoreFromProviderHistory(
            string remote,
            string folder,
            ProviderHistoryItem item,
            ProviderHistoryKind kind,
            CancellationToken cancellationToken = default);

        /// <summary>Empties the provider's own recycle bin, where it has one.</summary>
        Task EmptyTrash(string remote, CancellationToken cancellationToken = default);

        /// <summary>Reports files stored under the same name, changing nothing.</summary>
        Task<IReadOnlyList<DuplicateSet>> FindDuplicates(
            string remote, string path, CancellationToken cancellationToken = default);

        /// <summary>The kinds of checksum a location keeps for its files, as rclone names them.</summary>
        Task<IReadOnlyList<string>> GetHashKinds(string remote, CancellationToken cancellationToken = default);

        /// <summary>Writes every file's checksum under the path to a new file on this computer.</summary>
        Task<int> WriteChecksumList(
            string remote, string path, string hashKind, bool download, string listFile,
            CancellationToken cancellationToken = default);

        /// <summary>Compares the files under the path with a checksum list made earlier, changing nothing.</summary>
        Task<ChecksumReport> CheckAgainstChecksumList(
            string remote, string path, string hashKind, string listFile, bool download,
            CancellationToken cancellationToken = default);

        /// <summary>Packs a folder into a new archive file on this computer.</summary>
        Task CreateArchive(string remote, string folder, string archiveFile, CancellationToken cancellationToken = default);

        /// <summary>Unpacks an archive into a new folder beside it, and returns that folder's name.</summary>
        Task<string> ExtractArchive(string remote, string archivePath, CancellationToken cancellationToken = default);

        /// <summary>Writes every file under the path, with size and date, to a new CSV file on this computer.</summary>
        Task<int> ExportFileList(string remote, string path, string csvFile, CancellationToken cancellationToken = default);

        /// <summary>
        /// Changes the speed of the sync running now, without stopping it: one rate such as "2M",
        /// "1M:off" for upload and download apart, or "off" for full speed, held until it ends; or
        /// null to go back to the settings, their hours and the shared limit. False when nothing
        /// is running.
        /// </summary>
        Task<bool> SetRunningBandwidthAsync(string? rate, CancellationToken cancellationToken = default);

        /// <summary>The running sync's place in the shared speed limit, or null when none runs.</summary>
        DriveSync.WPF.Services.BandwidthMember? RunningBandwidth { get; }

        /// <summary>
        /// Puts one moment of a copy kept as dated folders back together, in a new folder beside
        /// them: the changes folder chosen, and the full copy it was compared with for the rest.
        /// Returns the new folder's name.
        /// </summary>
        Task<string> AssembleDatedCopy(string remote, string parentPath, string changesFolder, CancellationToken cancellationToken = default);

        /// <summary>
        /// What a folder holds at every depth, added up from one listing, for the view of what
        /// takes up space. Reads only; reports how many files it has counted so far.
        /// </summary>
        Task<SpaceNode> ScanSpace(string remote, string path, IProgress<long>? progress, CancellationToken cancellationToken = default);

        /// <summary>What the folders directly under this path add up to, largest first.</summary>
        Task<IReadOnlyList<FolderUsage>> GetFolderUsage(
            string remote, string path, CancellationToken cancellationToken = default);

        /// <summary>
        /// Attaches an account to a remote through the provider's browser sign in,
        /// replacing whichever account it used before.
        /// </summary>
        Task SignInRemote(string name, string type, CancellationToken cancellationToken = default);

        /// <summary>
        /// Everything rclone needs for one transfer, the user's settings included. Public so
        /// that a scheduled sync, which Windows runs on its own, is given the same limits and
        /// safeguards as one started from the window.
        /// </summary>
        IReadOnlyList<string> BuildSyncArguments(
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            bool dryRun = false,
            string? backupFolderName = null,
            bool twoWayFirstRun = false,
            AppSettings? settings = null,
            bool twoWayForce = false);

        /// <param name="rootConfirmed">
        /// The user typed the name of the location or drive this mirror or two way sync covers the
        /// whole of. Without it such a run is refused before it starts.
        /// </param>
        Task<string> SyncDirectories(
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            IProgress<SyncProgress> progress,
            CancellationToken cancellationToken,
            bool dryRun = false,
            bool twoWayFirstRun = false,
            bool twoWayForce = false,
            string? reportFile = null,
            bool ignoreDeleteLimit = false,
            bool rootConfirmed = false,
            IReadOnlyList<string>? extraArguments = null);

        /// <summary>
        /// What a sync would do to which files, from a trial run that changes nothing. A mirror
        /// lists every file it would delete, even past the limit on deletions.
        /// </summary>
        Task<DriveSync.WPF.Services.SyncPreview> PreviewSync(
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            IProgress<SyncProgress> progress,
            CancellationToken cancellationToken,
            bool twoWayFirstRun = false);
    }
}
