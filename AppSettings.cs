using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace DriveSync.WPF
{
    public class AppSettings
    {
        private const string SettingsFileName = "appsettings.json";

        /// <summary>
        /// Settings live with the app's other user data. They used to be written next to the
        /// executable, which is not writable under Program Files, so saving threw and the
        /// user's choices were lost on restart.
        /// </summary>
        private static readonly string SettingsFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            SettingsFileName);

        /// <summary>Where the settings are kept, for moving them to another computer.</summary>
        public static string SettingsFilePath => SettingsFile;

        /// <summary>The previous location, still read once so existing settings carry over.</summary>
        private static readonly string LegacySettingsFile = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, SettingsFileName);

        // Application Configuration
        public string RcloneExecutablePath { get; set; } = "rclone";

        /// <summary>
        /// The mode the main screen starts in, stored as the name of a
        /// <see cref="DriveSync.Infrastructure.Services.SyncType"/>. Read it with
        /// <see cref="ParseSyncMode"/>, which also understands what older versions wrote.
        ///
        /// Copy by default: of the modes, it is the only one that cannot remove anything.
        /// </summary>
        public string DefaultSyncMode { get; set; } = nameof(DriveSync.Infrastructure.Services.SyncType.Backup);

        /// <summary>
        /// Reads a stored default sync mode.
        ///
        /// Older versions stored the mode's label instead of the mode, and matched it against
        /// labels that have since been reworded, so every save fell through to "Mirror Sync":
        /// whatever was chosen, the default became the one mode that deletes files. Those
        /// labels are still recognised here, in both languages, so nothing already stored is
        /// misread; anything unrecognised is Copy, which cannot remove anything.
        /// </summary>
        public static DriveSync.Infrastructure.Services.SyncType ParseSyncMode(string? stored)
        {
            switch ((stored ?? string.Empty).Trim())
            {
                case "Mirror":
                case "Mirror Sync":
                case "Tükrözés":
                case "Tükrözéses szinkronizálás":
                    return DriveSync.Infrastructure.Services.SyncType.Mirror;

                case "Move":
                case "Move Files":
                case "Áthelyezés":
                case "Fájlok áthelyezése":
                    return DriveSync.Infrastructure.Services.SyncType.Move;

                // Offered as a default too; it only chooses the mode on screen, and the first run
                // between two places still asks before anything happens.
                case "TwoWay":
                    return DriveSync.Infrastructure.Services.SyncType.TwoWay;

                default:
                    return DriveSync.Infrastructure.Services.SyncType.Backup;
            }
        }
        // Start when the user signs in to Windows; carried out by a sign in task, which every
        // installation from when the application asked for administrator rights already has.
        public bool LaunchAtStartup { get; set; } = false;
        public bool MinimizeToTray { get; set; } = false;

        /// <summary>Whether sync outcomes are announced as Windows toast notifications.</summary>
        public bool ShowNotifications { get; set; } = true;

        /// <summary>
        /// Watermark for scheduled run reporting. Runs older than this have already been
        /// announced, so the same failure is not repeated on every launch.
        /// </summary>
        public DateTime LastScheduledCheckUtc { get; set; } = DateTime.MinValue;

        // Interface Configuration
        public string Theme { get; set; } = "Light";
        public bool UseSystemTheme { get; set; } = true;
        public string Language { get; set; } = "English";

        // Sync Behavior Settings
        public bool DeleteEmptyDirs { get; set; } = false;
        public bool IgnoreExisting { get; set; } = false;
        // Off by default on purpose. This asks rclone to decide whether a file changed
        // from its size alone, which is weaker than its usual size-and-time comparison and
        // can miss an edit that leaves the size unchanged.
        public bool CompareSize { get; set; } = false;
        public string[] ExcludedPaths { get; set; } = Array.Empty<string>();

        // Ready made exclusions, so the common cases need no pattern typed by hand: the
        // files Windows and macOS scatter through folders, and the temporary and lock files
        // programs leave while a document is open.
        public bool ExcludeSystemFiles { get; set; } = true;
        public bool ExcludeTemporaryFiles { get; set; } = true;

        // Files larger than this are left out. 0 means no limit.
        public int MaxFileSizeMb { get; set; } = 0;
        public string[] IncludedPaths { get; set; } = Array.Empty<string>();

        // Transfer Security Settings
        // How many files a mirror may remove before it stops instead. Without a cap, a
        // source that fails to mount reads as empty and the mirror faithfully empties the
        // destination to match. 0 means no limit, which is rclone's own behaviour.
        public int MaxDeleteLimit { get; set; } = 100;

        // Move whatever a sync would have overwritten or deleted into a dated folder
        // instead, so a mirror can be undone.
        public bool BackupReplacedFiles { get; set; } = false;

        // How many days kept files are held before they are removed to make room. Every
        // sync that keeps files makes a folder of its own, and on a cloud account those
        // folders count against the same quota as everything else. 0 keeps them for ever.
        public int KeepReplacedDays { get; set; } = 30;

        // Pairs of places that have had their first two way sync, so a schedule may carry on
        // from there. The first run needs the user's answer; later ones do not.
        public List<string> TwoWayBaselines { get; set; } = new List<string>();

        /// <summary>How a pair of places is written in <see cref="TwoWayBaselines"/>.</summary>
        public static string TwoWayPair(string sourceRemote, string sourcePath, string targetRemote, string targetPath) =>
            $"{sourceRemote}:{(sourcePath ?? string.Empty).Trim('/')}|{targetRemote}:{(targetPath ?? string.Empty).Trim('/')}";

        // Leave a file alone when the copy at the destination is the newer one.
        public bool NeverOverwriteNewer { get; set; } = false;

        // Recognise a file that was only renamed or moved and move it at the far end,
        // rather than uploading the same contents again.
        public bool TrackRenames { get; set; } = false;

        // Tolerance when comparing modification times, in seconds. Network shares often
        // record times a second or two out, which otherwise makes every sync copy files
        // that never changed. 0 leaves rclone's exact comparison alone.
        public int ModifyWindowSeconds { get; set; } = 0;

        /// <summary>
        /// Whether a one way sync tells a changed file by its checksum rather than by its size
        /// and modification time. Slower, since files on this computer are read to work it out,
        /// but it catches a change that kept both. Size only (<see cref="CompareSize"/>) and
        /// this are alternatives; size only wins if both are somehow set.
        /// </summary>
        public bool Checksum { get; set; } = false;
        public bool IgnoreTimes { get; set; } = false;
        public bool CreateEmptyDirs { get; set; } = true;


        // Rclone-specific Transfer Configuration
        public int MaxTransfers { get; set; } = 4;
        public int CheckerThreads { get; set; } = 8;
        public int BufferSize { get; set; } = 16;
        public bool UseMmap { get; set; } = true;
        public int RetryCount { get; set; } = 3;
        public int ConnectTimeout { get; set; } = 60;
        public bool FastList { get; set; } = true;
        /// <summary>
        /// Off by default to match rclone. Turning it on changes how modification times are
        /// compared, which can force a one-off re-transfer of everything.
        /// </summary>
        public bool UseServerModTime { get; set; } = false;

        public bool NoTraverse { get; set; } = false;

        /// <summary>
        /// How often one request that failed, such as a single upload, is tried again before the
        /// file counts as failed (rclone's --low-level-retries; its own default is 10).
        /// </summary>
        public int LowLevelRetries { get; set; } = 10;

        /// <summary>
        /// How long a transfer may sit with no data moving before it is given up and tried again,
        /// in seconds (rclone's --timeout; its own default is 5 minutes). 0 waits for ever.
        /// </summary>
        public int IdleTimeoutSeconds { get; set; } = 300;

        /// <summary>
        /// How many parts of one large file are sent at the same time (rclone's
        /// --multi-thread-streams; its own default is 4). 1 sends each file in one piece.
        /// </summary>
        public int MultiThreadStreams { get; set; } = 4;

        /// <summary>
        /// At most this many requests a second to the storage provider, 0 for no limit (rclone's
        /// --tpslimit). For providers that refuse or slow down a client that asks too often.
        /// </summary>
        public int TpsLimit { get; set; } = 0;

        /// <summary>
        /// A folder holding a file of this name is left out of one way syncs, with everything in
        /// it (rclone's --exclude-if-present), for example ".nosync". Empty to switch it off.
        /// </summary>
        public string ExcludeIfPresent { get; set; } = string.Empty;


        // Bandwidth Configuration
        public int BandwidthLimit { get; set; } = 0;
        public string CutoffMode { get; set; } = "hard";

        /// <summary>
        /// A timetable of speed limits, in rclone's own notation, for example
        /// "08:00,512k 19:00,off". Empty means the single limit above applies at all times.
        /// </summary>
        public string BandwidthSchedule { get; set; } = string.Empty;

        /// <summary>
        /// Upload and download limits apart, in KiB/s, 0 for none. Home connections usually send
        /// far more slowly than they receive, and a backup can fill the upload while leaving the
        /// download alone. The single limit above, from older versions, becomes both of these.
        /// </summary>
        public int BandwidthUploadKiB { get; set; } = 0;

        public int BandwidthDownloadKiB { get; set; } = 0;

        /// <summary>The limits only between these times of day, full speed otherwise.</summary>
        public bool BandwidthOnlyBetween { get; set; } = false;

        public string BandwidthFrom { get; set; } = "08:00";

        public string BandwidthTo { get; set; } = "19:00";

        /// <summary>
        /// Before a mirror deletes anything, a trial run lists what would go and asks. It lists both
        /// places once more, which on a large cloud folder can take as long as the sync itself.
        /// </summary>
        public bool AskBeforeMirrorDeletes { get; set; } = true;

        /// <summary>
        /// Whether a mirror into this place asks first. Not when the question is switched off, and
        /// not while replaced files are kept, since nothing it deletes is lost then; a destination
        /// at a location's root keeps nothing, so it still asks there. The limit on deletions
        /// stops a mirror that would delete too many either way.
        /// </summary>
        public bool MirrorNeedsQuestion(string? targetPath) =>
            AskBeforeMirrorDeletes &&
            !(BackupReplacedFiles && (targetPath ?? string.Empty).Trim().Trim('/').Length > 0);

        /// <summary>
        /// Large files are uploaded to Google Drive, OneDrive and Dropbox in bigger pieces: fewer
        /// requests and faster uploads, for more memory, since each piece is held in memory while
        /// it is sent, for each file sent at once.
        /// </summary>
        public bool FasterLargeUploads { get; set; } = false;

        // ------------------------------------------------------------------ more of rclone

        /// <summary>
        /// File attributes, permissions and other metadata go along with the files, where both
        /// places can keep them (--metadata).
        /// </summary>
        public bool PreserveMetadata { get; set; } = false;

        /// <summary>
        /// What happens to shortcuts and links on a disk in this computer (symbolic links and
        /// junctions): "skip" leaves them out, "follow" copies what they point to, "keep" stores
        /// the link itself. Empty for rclone's own way, which is to leave them out with a notice.
        /// </summary>
        public string LinkHandling { get; set; } = string.Empty;

        /// <summary>
        /// The order files are sent in: "smallest", "largest", "newest", "oldest", or empty
        /// for rclone's own (--order-by).
        /// </summary>
        public string TransferOrder { get; set; } = string.Empty;

        /// <summary>
        /// A file already at the destination is never changed: one that differs there is
        /// reported, not overwritten (--immutable). For archives that must stay as written.
        /// </summary>
        public bool NeverChangeExisting { get; set; } = false;

        /// <summary>Files smaller than this, in KB, are left out; 0 for no limit (--min-size).</summary>
        public int MinFileSizeKb { get; set; } = 0;

        /// <summary>
        /// A file whose name differs at the destination only in upper and lower case is renamed
        /// there to match the source (--fix-case).
        /// </summary>
        public bool FixNameCase { get; set; } = false;

        /// <summary>
        /// Copies between two accounts of the same provider are made by the provider itself,
        /// without the data passing through this computer, where it allows that
        /// (--server-side-across-configs).
        /// </summary>
        public bool ServerSideAcrossAccounts { get; set; } = false;

        /// <summary>
        /// How Google Docs, Sheets and Slides are copied out of Google Drive: "office" as Word,
        /// Excel and PowerPoint files, "open" as OpenDocument files, "pdf", "skip" to leave them
        /// out; empty for rclone's own, which is the Office formats.
        /// </summary>
        public string GoogleDocsAs { get; set; } = string.Empty;

        /// <summary>Shortcuts in Google Drive are left out instead of followed (--drive-skip-shortcuts).</summary>
        public bool SkipDriveShortcuts { get; set; } = false;

        // ------------------------------------------------------------------ rsync

        /// <summary>
        /// An rsync.exe of the user's own; empty for the cwRsync DriveSync downloads and keeps in
        /// its own folder.
        /// </summary>
        public string RsyncExecutablePath { get; set; } = string.Empty;

        /// <summary>Data sent over the network by rsync is compressed on the way (-z).</summary>
        public bool RsyncCompress { get; set; } = true;

        /// <summary>
        /// A file only partly sent when a run stops is kept aside and carried on from the next
        /// time, instead of being sent again from the start (--partial-dir).
        /// </summary>
        public bool RsyncResumePartial { get; set; } = true;

        /// <summary>Files that are hard links of one another stay so at the destination (-H).</summary>
        public bool RsyncHardLinks { get; set; } = false;

        /// <summary>
        /// Permissions are kept on a server or NAS (-p). Never on a disk in this computer, where
        /// they would come out as Windows permissions nobody chose.
        /// </summary>
        public bool RsyncPermissions { get; set; } = false;

        /// <summary>
        /// The limits are lifted while nobody is using the computer: after a few minutes without
        /// keyboard or mouse, and no video playing. Off by default: a limit is often there for
        /// the other people on the connection, who are not this computer's user.
        /// </summary>
        public bool BandwidthFullWhenAway { get; set; } = false;

        /// <summary>A limit in KiB/s for whenever the connection is metered, 0 for none.</summary>
        public int BandwidthMeteredKiB { get; set; } = 0;

        /// <summary>
        /// A one way run stops once it has transferred this much, in GB, 0 for no limit, and
        /// carries on from there the next time. For data caps.
        /// </summary>
        public int MaxTransferGB { get; set; } = 0;

        /// <summary>A one way run stops after this many minutes, 0 for no limit. For overnight windows.</summary>
        public int MaxDurationMinutes { get; set; } = 0;

        /// <summary>
        /// Only files changed within this many days take part in a one way sync; 0 for all of
        /// them. A file left out this way is neither copied nor, by a mirror, deleted.
        /// </summary>
        public int MaxAgeDays { get; set; } = 0;

        /// <summary>
        /// Files changed within this many minutes are left for a later run, so a file still
        /// being written is not copied half finished; 0 to take everything.
        /// </summary>
        public int MinAgeMinutes { get; set; } = 0;

        /// <summary>The rules a two way sync may settle a conflict by, as rclone names them.</summary>
        public static readonly string[] TwoWayConflictRules = { "none", "newer", "path1", "path2" };

        /// <summary>
        /// What a two way sync does with a file changed on both sides since the last run:
        /// "none" keeps both and asks, "newer" keeps the one changed last, "path1" the
        /// source's, "path2" the destination's.
        /// </summary>
        public string TwoWayConflictRule { get; set; } = "none";

        /// <summary>
        /// When a rule settles a conflict, whether the version it passed over is kept beside the
        /// winner as a copy, rather than deleted. On by default: nothing is lost unless asked.
        /// </summary>
        public bool TwoWayKeepLoser { get; set; } = true;

        /// <summary>
        /// Copies files other programs have open, an Outlook mailbox or a database in use, from
        /// a Windows snapshot of the drive taken as the sync starts. Off by default: taking a
        /// snapshot adds a few seconds to every run, and needs the drive to be an NTFS one.
        /// </summary>
        public bool CopyFilesInUse { get; set; } = false;

        /// <summary>
        /// Opens again, when DriveSync starts, the locations that were open as folders or shared
        /// on the network when it last closed.
        /// </summary>
        public bool ReopenLiveLocations { get; set; } = true;

        /// <summary>Whether folders in Windows Explorer offer "Sync with DriveSync" when right clicked.</summary>
        public bool ExplorerMenu { get; set; } = false;

        /// <summary>When the user was last told about backups that have fallen behind, so it is at most daily.</summary>
        public DateTime LastStaleNoticeUtc { get; set; } = DateTime.MinValue;

        /// <summary>
        /// When the person last said no to lowering older tasks' rights, so it is asked at most
        /// weekly. See <see cref="Services.TaskRights"/>.
        /// </summary>
        public DateTime TaskRightsDeclinedUtc { get; set; } = DateTime.MinValue;

        /// <summary>A summary of the week's runs once a week, as a Windows notification.</summary>
        public bool WeeklyReport { get; set; } = true;

        /// <summary>The weekly report sent by the email and web address set up for alerts as well.</summary>
        public bool WeeklyReportByAlert { get; set; } = false;

        /// <summary>When the last weekly report went out; the next is due a week after.</summary>
        public DateTime LastWeeklyReportUtc { get; set; } = DateTime.MinValue;

        // ------------------------------------------------------------------ alerts when away

        /// <summary>
        /// When a run nobody started by hand is reported by email or to a web address: "" never,
        /// "failures" when it fails, "always" after every one.
        /// </summary>
        public string AlertWhen { get; set; } = string.Empty;

        /// <summary>Where alerts are mailed, several separated by commas; empty for no email.</summary>
        public string AlertEmailTo { get; set; } = string.Empty;

        public string AlertSmtpHost { get; set; } = string.Empty;
        public int AlertSmtpPort { get; set; } = 587;
        public bool AlertSmtpSsl { get; set; } = true;
        public string AlertSmtpUser { get; set; } = string.Empty;

        /// <summary>The mail password, encrypted for this Windows account; read it through <see cref="Services.Alerts"/>.</summary>
        public string AlertSmtpPasswordProtected { get; set; } = string.Empty;

        /// <summary>The sender's address; empty for the user name.</summary>
        public string AlertSmtpFrom { get; set; } = string.Empty;

        /// <summary>A web address alerts are posted to: ntfy, Discord, Slack or any other; empty for none.</summary>
        public string AlertWebhookUrl { get; set; } = string.Empty;

        // ------------------------------------------------------------------ dated folders with rclone

        /// <summary>
        /// With "keep each run in a new dated folder" on a copy made with rclone: a new full copy
        /// after this many days, changes since the last full copy in between. 0 never starts
        /// another full copy.
        /// </summary>
        public int IncrementalFullEveryDays { get; set; } = 30;

        public string GetEffectiveTheme()
        {
            if (UseSystemTheme)
            {
                return DetectSystemTheme();
            }
            return Theme;
        }

        /// <summary>
        /// The rclone to run. A program chosen in Settings comes first. Otherwise it is the copy
        /// DriveSync downloads and keeps up to date, and only when there is none, whatever
        /// "rclone" Windows finds on the system path.
        ///
        /// Read through here rather than hardcoded in each caller, because the path the user
        /// typed into Settings used to be saved and then ignored by everything that actually
        /// launched rclone. And the copy DriveSync keeps up to date, the one Settings and the
        /// status bar named, was itself never run: every sync used the one on the system path.
        /// </summary>
        public static string ResolveRcloneExecutable()
        {
            try
            {
                return ResolveRcloneExecutable(Load().RcloneExecutablePath);
            }
            catch (Exception)
            {
                return ManagedRcloneExecutable() ?? "rclone";
            }
        }

        /// <summary>The rclone a given Settings value stands for; see the overload above.</summary>
        public static string ResolveRcloneExecutable(string? configured)
        {
            var chosen = (configured ?? string.Empty).Trim().Trim('"');

            if (IsAutomaticRclone(chosen))
            {
                return ManagedRcloneExecutable() ?? "rclone";
            }

            // A full path to a program that has since gone is not run: the copy DriveSync keeps
            // is, rather than every sync failing until Settings is visited.
            if (Path.IsPathRooted(chosen) && !File.Exists(chosen))
            {
                return ManagedRcloneExecutable() ?? "rclone";
            }

            return chosen;
        }

        /// <summary>Whether a Settings value leaves the choice of rclone to DriveSync.</summary>
        public static bool IsAutomaticRclone(string? configured)
        {
            var chosen = (configured ?? string.Empty).Trim().Trim('"');
            return chosen.Length == 0 ||
                   string.Equals(chosen, "rclone", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(chosen, "rclone.exe", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The newest copy of rclone DriveSync has downloaded, or null if it has none. They are
        /// kept as RcloneVersions\v1.2.3\rclone.exe beside the settings.
        /// </summary>
        public static string? ManagedRcloneExecutable()
        {
            try
            {
                var root = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DriveSync",
                    "RcloneVersions");

                if (!Directory.Exists(root))
                {
                    return null;
                }

                string? best = null;
                Version? bestVersion = null;

                foreach (var folder in Directory.GetDirectories(root, "v*"))
                {
                    var name = Path.GetFileName(folder).TrimStart('v', 'V');
                    var executable = Path.Combine(folder, "rclone.exe");

                    if (Version.TryParse(name, out var version) &&
                        File.Exists(executable) &&
                        (bestVersion == null || version > bestVersion))
                    {
                        best = executable;
                        bestVersion = version;
                    }
                }

                return best;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Keeps a settings file that could not be read, instead of letting the next save
        /// write over it. The defaults returned after a failure are indistinguishable from
        /// a fresh install, so without this a damaged file takes every setting with it and
        /// leaves nothing behind to show what happened.
        /// </summary>
        private static bool _unreadableKept;

        private static void PreserveUnreadableSettings()
        {
            try
            {
                if (!File.Exists(SettingsFile))
                {
                    return;
                }

                // Under a name of its own each time: a second failure used to write over the copy
                // of the first, which is the one holding the settings as they were.
                // Once per run: the settings are read often, and each read of the same damaged
                // file would otherwise leave another copy.
                if (_unreadableKept)
                {
                    return;
                }

                var kept = SettingsFile + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
                if (File.Exists(kept))
                {
                    return;
                }

                File.Copy(SettingsFile, kept, overwrite: false);
                _unreadableKept = true;
                Console.WriteLine($"Kept the unreadable settings file as {kept}");
            }
            catch (Exception)
            {
                // Nothing more can be done here, and the defaults still load.
            }
        }

        public static string DetectSystemTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object appsUseLightTheme = key.GetValue("AppsUseLightTheme");
                        return appsUseLightTheme?.ToString() == "0" ? "Dark" : "Light";
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error detecting system theme: {ex.Message}");
            }
            return "Light";
        }

        public static AppSettings Load()
        {
            try
            {
                var sourceFile = File.Exists(SettingsFile) ? SettingsFile : LegacySettingsFile;

                if (File.Exists(sourceFile))
                {
                    string json = File.ReadAllText(sourceFile);

                    // A file holding literal "null" deserialises to null, which used to throw
                    // and silently reset every setting by way of the catch below.
                    var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();

                    if (settings.UseSystemTheme)
                    {
                        settings.Theme = DetectSystemTheme();
                    }

                    settings.ValidateAndFixSettings();
                    return settings;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading settings: {ex.Message}");
                PreserveUnreadableSettings();
            }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                ValidateAndFixSettings();
                string directory = Path.GetDirectoryName(SettingsFile);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string json = JsonSerializer.Serialize(this, new JsonSerializerOptions
                {
                    WriteIndented = true
                });

                // Written beside the real file and then swapped in, so a reader always
                // sees one whole version. Writing straight over it meant an interrupted
                // save left half a file, which the next start could not read. Under a name
                // of its own: two saves at once, from two threads or two processes, used to
                // share one and fail.
                var temporary = SettingsFile + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                File.WriteAllText(temporary, json);

                lock (SaveGate)
                {
                    if (File.Exists(SettingsFile))
                    {
                        File.Replace(temporary, SettingsFile, null);
                    }
                    else
                    {
                        File.Move(temporary, SettingsFile, overwrite: true);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving settings: {ex.Message}");
                throw;
            }
        }

        private static readonly object SaveGate = new object();

        /// <summary>
        /// Changes the settings as they are on disk now, one change at a time across every
        /// DriveSync process. For anything that changes one or two settings in the background:
        /// loading them, changing one and saving the whole lot later used to put back whatever
        /// had been saved in between, a change made in Settings meanwhile included.
        /// </summary>
        public static void Update(Action<AppSettings> change)
        {
            WithFileLock(() =>
            {
                var settings = Load();
                change(settings);
                settings.Save();
            });
        }

        /// <summary>
        /// Saves what was chosen in Settings, keeping what DriveSync keeps for itself as it is on
        /// disk now: which pairs have had their first two way sync, and when schedules and
        /// backups were last reported. Saved from the window's copy, those went back to how they
        /// were when the window opened, and a two way pair that had its first run meanwhile was
        /// asked about it again.
        /// </summary>
        public void SaveChosen()
        {
            WithFileLock(() =>
            {
                var onDisk = Load();
                TwoWayBaselines = new List<string>(onDisk.TwoWayBaselines ?? new List<string>());
                LastScheduledCheckUtc = onDisk.LastScheduledCheckUtc;
                LastStaleNoticeUtc = onDisk.LastStaleNoticeUtc;
                TaskRightsDeclinedUtc = onDisk.TaskRightsDeclinedUtc;
                LastWeeklyReportUtc = onDisk.LastWeeklyReportUtc;
                Save();
            });
        }

        private static void WithFileLock(Action work)
        {
            using var gate = Services.SharedNames.Mutex(@"Local\DriveSync.Settings");
            var held = false;

            try
            {
                try
                {
                    held = gate.WaitOne(TimeSpan.FromSeconds(10));
                }
                catch (System.Threading.AbandonedMutexException)
                {
                    // A process that ended without letting go; the file is whole, being replaced in one step.
                    held = true;
                }

                lock (SaveGate)
                {
                    work();
                }
            }
            finally
            {
                if (held)
                {
                    gate.ReleaseMutex();
                }
            }
        }

        /// <summary>
        /// A file name for --exclude-if-present: a name, not a path or a pattern, since rclone
        /// looks for exactly that name in each folder.
        /// </summary>
        /// <summary>The value if it is one of those allowed, compared without case; otherwise empty.</summary>
        private static string OneOf(string? value, params string[] allowed)
        {
            var trimmed = (value ?? string.Empty).Trim();
            foreach (var candidate in allowed)
            {
                if (string.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }

            return string.Empty;
        }

        public static string CleanMarkerName(string? name)
        {
            var cleaned = (name ?? string.Empty).Trim().Trim('"');
            return cleaned.IndexOfAny(new[] { '/', '\\', '*', '?', '[', ']', '{', '}', ':' }) >= 0 ? string.Empty : cleaned;
        }

        private void ValidateAndFixSettings()
        {
            // Transfer settings validation
            MaxTransfers = Math.Max(1, Math.Min(MaxTransfers, 32));
            CheckerThreads = Math.Max(1, Math.Min(CheckerThreads, 64));
            BufferSize = Math.Max(1, Math.Min(BufferSize, 1024));
            // rclone runs a command this many times at most; 1 is a single attempt. 0 reads to
            // rclone as 1 too, but would read here as "never", so it is shown and kept as 1.
            RetryCount = Math.Max(1, Math.Min(RetryCount, 100));
            LowLevelRetries = Math.Clamp(LowLevelRetries, 1, 100);
            IdleTimeoutSeconds = Math.Clamp(IdleTimeoutSeconds, 0, 3600);
            MultiThreadStreams = Math.Clamp(MultiThreadStreams, 1, 64);
            TpsLimit = Math.Clamp(TpsLimit, 0, 1000);
            ExcludeIfPresent = CleanMarkerName(ExcludeIfPresent);

            // Size only and checksum are two answers to the same question.
            if (CompareSize && Checksum)
            {
                Checksum = false;
            }
            ConnectTimeout = Math.Max(1, Math.Min(ConnectTimeout, 3600));

            MaxDeleteLimit = Math.Max(0, Math.Min(MaxDeleteLimit, 100000));
            ModifyWindowSeconds = Math.Max(0, Math.Min(ModifyWindowSeconds, 60));

            // Anything a newer or older version wrote that this one does not know goes back to
            // rclone's own behaviour rather than to a guess.
            MinFileSizeKb = Math.Clamp(MinFileSizeKb, 0, 100 * 1024 * 1024);
            LinkHandling = OneOf(LinkHandling, "skip", "follow", "keep");
            TransferOrder = OneOf(TransferOrder, "smallest", "largest", "newest", "oldest");
            GoogleDocsAs = OneOf(GoogleDocsAs, "office", "open", "pdf", "skip");
            RsyncExecutablePath = (RsyncExecutablePath ?? string.Empty).Trim().Trim('"');

            // Bandwidth settings validation. The single limit of older versions becomes the
            // upload and the download limit, once, and is then cleared so it is not applied twice.
            BandwidthLimit = Math.Max(0, BandwidthLimit);
            if (BandwidthLimit > 0)
            {
                if (BandwidthUploadKiB <= 0 && BandwidthDownloadKiB <= 0)
                {
                    BandwidthUploadKiB = BandwidthLimit * 1024;
                    BandwidthDownloadKiB = BandwidthLimit * 1024;
                }

                BandwidthLimit = 0;
            }

            BandwidthUploadKiB = Math.Clamp(BandwidthUploadKiB, 0, 100 * 1024 * 1024);
            BandwidthDownloadKiB = Math.Clamp(BandwidthDownloadKiB, 0, 100 * 1024 * 1024);
            BandwidthMeteredKiB = Math.Clamp(BandwidthMeteredKiB, 0, 100 * 1024 * 1024);
            BandwidthSchedule = (BandwidthSchedule ?? string.Empty).Trim();

            if (!Services.Bandwidth.TryMinutes(BandwidthFrom, out _))
            {
                BandwidthFrom = "08:00";
            }

            if (!Services.Bandwidth.TryMinutes(BandwidthTo, out _))
            {
                BandwidthTo = "19:00";
            }

            AlertWhen = OneOf(AlertWhen, Services.Alerts.WhenFailures, Services.Alerts.WhenAlways);
            AlertEmailTo = (AlertEmailTo ?? string.Empty).Trim();
            AlertSmtpHost = (AlertSmtpHost ?? string.Empty).Trim();
            AlertSmtpPort = AlertSmtpPort is > 0 and < 65536 ? AlertSmtpPort : 587;
            AlertSmtpUser = (AlertSmtpUser ?? string.Empty).Trim();
            AlertSmtpPasswordProtected ??= string.Empty;
            AlertSmtpFrom = (AlertSmtpFrom ?? string.Empty).Trim();
            AlertWebhookUrl = (AlertWebhookUrl ?? string.Empty).Trim();
            IncrementalFullEveryDays = Math.Clamp(IncrementalFullEveryDays, 0, 3650);

            MaxTransferGB = Math.Clamp(MaxTransferGB, 0, 1_000_000);
            MaxDurationMinutes = Math.Clamp(MaxDurationMinutes, 0, 7 * 24 * 60);
            CutoffMode = (CutoffMode ?? "hard").ToLowerInvariant() == "soft" ? "soft" : "hard";

            // "Transfer everything again, every time": it used to be read from here and passed to
            // rclone, under a label that described the opposite. Nothing offers it any more, and a
            // value left behind by an older version is not honoured.
            IgnoreTimes = false;

            KeepReplacedDays = Math.Clamp(KeepReplacedDays, 0, 3650);
            MaxFileSizeMb = Math.Max(0, MaxFileSizeMb);
            MaxAgeDays = Math.Clamp(MaxAgeDays, 0, 36500);
            MinAgeMinutes = Math.Clamp(MinAgeMinutes, 0, 525600);

            if (Array.IndexOf(TwoWayConflictRules, TwoWayConflictRule) < 0)
            {
                TwoWayConflictRule = "none";
            }

            // Array validations
            TwoWayBaselines ??= new List<string>();
            ExcludedPaths ??= Array.Empty<string>();
            IncludedPaths ??= Array.Empty<string>();
        }
    }
}