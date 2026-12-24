using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Where DriveSync's rsync comes from: cwRsync, rsync and ssh built for Windows, downloaded
    /// the first time it is needed into DriveSync's own folder, the way rclone is. The version is
    /// fixed and the download is checked against its known SHA-256 before anything in it is used.
    /// An rsync.exe of the user's own can be named in the settings instead.
    /// </summary>
    public static class RsyncSetup
    {
        public const string Version = "6.5.0";
        public const string DownloadUrl = "https://itefix.net/download/free/cwrsync_6.5.0_x64_free.zip";

        /// <summary>The archive's SHA-256, as published for it and as downloaded and checked.</summary>
        public const string Sha256 = "8DC20AFEC889908C05C2ABAA21D37F3FCAD3E7EA5F3F37E95B25E6178F6B983A";

        /// <summary>Where it is kept instead, for tests; null for the real place.</summary>
        internal static string? FolderOverride;

        public static string Folder => FolderOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriveSync", "Rsync");

        public static string ManagedFolder => Path.Combine(Folder, Version);

        /// <summary>DriveSync's own rsync.exe, if it has been downloaded.</summary>
        public static string? ManagedExecutable()
        {
            var path = Path.Combine(ManagedFolder, "bin", "rsync.exe");
            return File.Exists(path) ? path : null;
        }

        /// <summary>The rsync.exe to use: the user's own when one is named and there, otherwise DriveSync's.</summary>
        public static string? Resolve(AppSettings? settings)
        {
            var own = settings?.RsyncExecutablePath;
            if (!string.IsNullOrWhiteSpace(own))
            {
                return File.Exists(own) ? own : null;
            }

            return ManagedExecutable();
        }

        /// <summary>
        /// Downloads and unpacks cwRsync, unless it is there already, and returns its rsync.exe.
        /// Nothing is used before its SHA-256 has been checked; nothing is deleted on the way.
        /// </summary>
        public static async Task<string> InstallAsync(IProgress<string>? progress, CancellationToken cancellationToken)
        {
            if (ManagedExecutable() is string already)
            {
                return already;
            }

            Directory.CreateDirectory(Folder);
            var archive = Path.Combine(Folder, $"cwrsync_{Version}_x64_free.zip");

            if (!File.Exists(archive) || !HashMatches(archive))
            {
                // Each try downloads to a name of its own and is used only once it checks out.
                var download = Path.Combine(Folder, $"cwrsync_{Version}_x64_free.{Guid.NewGuid():N}.download");
                progress?.Report(LocalizationManager.Instance["RsyncDownloading"]);

                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("DriveSync");
                    using var response = await http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                    response.EnsureSuccessStatusCode();

                    await using var file = new FileStream(download, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await response.Content.CopyToAsync(file, cancellationToken);
                }

                if (!HashMatches(download))
                {
                    throw new IOException(LocalizationManager.Instance["RsyncDownloadMismatch"]);
                }

                if (File.Exists(archive))
                {
                    // An earlier archive that does not check out stays where it is; this one is used.
                    archive = download;
                }
                else
                {
                    File.Move(download, archive);
                }
            }

            progress?.Report(LocalizationManager.Instance["RsyncUnpacking"]);

            // Unpacked under a name of its own and only then given the version's name, so a
            // half-unpacked folder is never taken for a working one.
            var unpacking = Path.Combine(Folder, Version + ".unpacking-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            ZipFile.ExtractToDirectory(archive, unpacking);

            if (!File.Exists(Path.Combine(unpacking, "bin", "rsync.exe")))
            {
                throw new IOException(LocalizationManager.Instance["RsyncDownloadMismatch"]);
            }

            if (!Directory.Exists(ManagedFolder))
            {
                Directory.Move(unpacking, ManagedFolder);
            }

            return ManagedExecutable() ?? throw new IOException(LocalizationManager.Instance["RsyncNotInstalled"]);
        }

        public static bool HashMatches(string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                return string.Equals(Convert.ToHexString(SHA256.HashData(stream)), Sha256, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// What an rsync process needs around it: its own folder on the PATH for the libraries it
        /// loads, and no complaint about Windows paths.
        /// </summary>
        public static void Prepare(ProcessStartInfo startInfo, string rsync)
        {
            var bin = Path.GetDirectoryName(rsync) ?? string.Empty;
            startInfo.Environment["PATH"] = bin + ";" + Environment.GetEnvironmentVariable("PATH");
            startInfo.Environment["CYGWIN"] = "nodosfilewarning";
            startInfo.WorkingDirectory = bin;
        }

        /// <summary>A Windows path as rsync takes it: "C:\Users\me" becomes "/cygdrive/c/Users/me".</summary>
        public static string CygwinPath(string windowsPath)
        {
            var path = (windowsPath ?? string.Empty).Replace('\\', '/');

            if (path.StartsWith("//", StringComparison.Ordinal))
            {
                return path;
            }

            if (path.Length >= 2 && char.IsLetter(path[0]) && path[1] == ':')
            {
                return "/cygdrive/" + char.ToLowerInvariant(path[0]) + path.Substring(2);
            }

            return path;
        }
    }

    /// <summary>A server that offers rsync modules directly, rsync://host/module.</summary>
    public sealed class RsyncServer
    {
        public string Name { get; set; } = string.Empty;
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 873;
        public string Module { get; set; } = string.Empty;
        public string User { get; set; } = string.Empty;

        /// <summary>The password, protected by Windows for this user on this computer.</summary>
        public string ProtectedPassword { get; set; } = string.Empty;

        [JsonIgnore]
        public string Password
        {
            get
            {
                if (string.IsNullOrEmpty(ProtectedPassword))
                {
                    return string.Empty;
                }

                try
                {
                    return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                        Convert.FromBase64String(ProtectedPassword), null, DataProtectionScope.CurrentUser));
                }
                catch (Exception)
                {
                    return string.Empty;
                }
            }
            set => ProtectedPassword = string.IsNullOrEmpty(value)
                ? string.Empty
                : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
        }

        /// <summary>The module's address, rsync://user@host:port/module/.</summary>
        [JsonIgnore]
        public string Address
        {
            get
            {
                var user = string.IsNullOrWhiteSpace(User) ? string.Empty : User.Trim() + "@";
                return $"rsync://{user}{Host.Trim()}:{Port}/{Module.Trim().Trim('/')}/";
            }
        }
    }

    /// <summary>
    /// The rsync servers the user added. They are shown among the storage locations under names
    /// of their own, "rsync:name", which no rclone location can have, since rclone does not allow
    /// a colon in a name: nothing meant for one can ever reach the other.
    /// </summary>
    public static class RsyncServers
    {
        public const string Prefix = "rsync:";

        internal static string? PathOverride;

        private static readonly object Gate = new();

        public static string FilePath => PathOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriveSync", "rsync-servers.json");

        public static bool IsServerName(string? name) =>
            !string.IsNullOrWhiteSpace(name) && name.Trim().StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

        public static string LocationName(RsyncServer server) => Prefix + server.Name.Trim();

        public static IReadOnlyList<RsyncServer> All()
        {
            lock (Gate)
            {
                try
                {
                    return File.Exists(FilePath)
                        ? JsonSerializer.Deserialize<List<RsyncServer>>(File.ReadAllText(FilePath)) ?? new List<RsyncServer>()
                        : new List<RsyncServer>();
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning(ex, "Could not read the rsync servers");
                    return new List<RsyncServer>();
                }
            }
        }

        public static RsyncServer? Find(string? locationName)
        {
            if (!IsServerName(locationName))
            {
                return null;
            }

            var name = locationName!.Trim().Substring(Prefix.Length).TrimEnd(':');
            return All().FirstOrDefault(s => string.Equals(s.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Adds a server, or replaces the one of the same name.</summary>
        public static void Save(RsyncServer server, string? replacing = null)
        {
            lock (Gate)
            {
                var list = All().ToList();
                var old = replacing ?? server.Name;
                var at = list.FindIndex(s => string.Equals(s.Name.Trim(), old.Trim(), StringComparison.OrdinalIgnoreCase));

                if (at >= 0)
                {
                    list[at] = server;
                }
                else
                {
                    list.Add(server);
                }

                Write(list);
            }
        }

        /// <summary>Takes a server off the list. Nothing on the server itself is touched.</summary>
        public static void Forget(string name)
        {
            lock (Gate)
            {
                var list = All().Where(s => !string.Equals(s.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                Write(list);
            }
        }

        private static void Write(List<RsyncServer> list)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temporary = FilePath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".new";
            File.WriteAllText(temporary, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, FilePath, overwrite: true);
        }
    }

    public enum RsyncPlaceKind
    {
        /// <summary>A folder on a disk in this computer, or on a Windows share.</summary>
        Local,

        /// <summary>A folder on a server reached over SSH, which runs rsync itself.</summary>
        Ssh,

        /// <summary>A module of an rsync server.</summary>
        Daemon
    }

    /// <summary>One end of an rsync transfer, as rsync is given it.</summary>
    /// <param name="Argument">The folder itself: "/cygdrive/c/x", "user@host:x" or "rsync://host:873/module/x".</param>
    /// <param name="Root">The location's top, in the same form.</param>
    /// <param name="Within">The folder inside the location, forward slashes, none at either end.</param>
    /// <param name="WindowsPath">For a folder on this computer, its Windows path.</param>
    /// <param name="Shell">For SSH, the ssh command rsync is to run.</param>
    /// <param name="Password">For an rsync server, its password.</param>
    public sealed record RsyncPlace(
        RsyncPlaceKind Kind,
        string Argument,
        string Root,
        string Within,
        string? WindowsPath,
        string? Shell,
        string? Password);

    /// <summary>
    /// Which storage locations rsync can work with, and how it is to reach them: a folder on this
    /// computer, an SFTP location that logs in with a key (rsync runs on the server over SSH), or
    /// an rsync server. Cloud storage is rclone's alone.
    /// </summary>
    public static class RsyncPlaces
    {
        public static RsyncPlace? Resolve(string remote, string? path, int connectTimeoutSeconds, out string? whyNot)
        {
            whyNot = null;
            var within = (path ?? string.Empty).Replace('\\', '/').Trim().Trim('/');

            if (RsyncServers.IsServerName(remote))
            {
                var server = RsyncServers.Find(remote);
                if (server == null)
                {
                    whyNot = string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["RsyncServerMissing"], remote);
                    return null;
                }

                var root = server.Address;
                return new RsyncPlace(RsyncPlaceKind.Daemon, root + within, root, within, null, null, server.Password);
            }

            var settings = RemoteKinds.SettingsOf(remote);
            settings.TryGetValue("type", out var type);

            if (string.Equals(type, "sftp", StringComparison.OrdinalIgnoreCase))
            {
                return Ssh(remote, settings, within, connectTimeoutSeconds, out whyNot);
            }

            var windows = RemoteKinds.WindowsPathOf(remote, within);
            var windowsRoot = RemoteKinds.WindowsPathOf(remote, string.Empty);
            if (windows != null && windowsRoot != null)
            {
                return new RsyncPlace(
                    RsyncPlaceKind.Local,
                    RsyncSetup.CygwinPath(windows),
                    RsyncSetup.CygwinPath(windowsRoot),
                    within,
                    windows,
                    null,
                    null);
            }

            whyNot = string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["RsyncPlaceUnsupported"], remote);
            return null;
        }

        /// <summary>A server or user name ssh takes as just that: no leading dash, no space or quote.</summary>
        private static readonly Regex SshNamePattern = new Regex(@"^(?!-)[^\s\x00-\x1F'""]+$", RegexOptions.Compiled);

        private static RsyncPlace? Ssh(
            string remote, IReadOnlyDictionary<string, string> settings, string within, int connectTimeoutSeconds, out string? whyNot)
        {
            whyNot = null;
            string Value(string key) => settings.TryGetValue(key, out var v) ? (v ?? string.Empty).Trim() : string.Empty;

            var host = Value("host");
            if (host.Length == 0)
            {
                whyNot = string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["RsyncPlaceUnsupported"], remote);
                return null;
            }

            var user = Value("user");
            if (user.Length == 0)
            {
                user = Environment.UserName;
            }

            // Both reach ssh on its command line. One beginning with a dash, as
            // "-oProxyCommand=...", is read by ssh as a setting, and that one runs a program; a
            // space or a quote would split it into more than one.
            if (!SshNamePattern.IsMatch(host) || !SshNamePattern.IsMatch(user))
            {
                whyNot = string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["RsyncPlaceUnsupported"], remote);
                return null;
            }

            var port = int.TryParse(Value("port"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) && p > 0 ? p : 22;
            var keyFile = Environment.ExpandEnvironmentVariables(Value("key_file"));
            if (keyFile.StartsWith("~", StringComparison.Ordinal))
            {
                keyFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), keyFile.TrimStart('~', '/', '\\'));
            }

            // rsync logs in with ssh, which cannot be handed a password. A key in a file, or the
            // keys in the user's own .ssh folder, are what it can use.
            if (Value("key_pem").Length > 0)
            {
                whyNot = string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["RsyncSshKeyInline"], remote);
                return null;
            }

            if (keyFile.Length == 0 && Value("pass").Length > 0)
            {
                whyNot = string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["RsyncSshPasswordOnly"], remote);
                return null;
            }

            var shell = new StringBuilder("ssh -p ")
                .Append(port.ToString(CultureInfo.InvariantCulture))
                .Append(" -o BatchMode=yes -o StrictHostKeyChecking=accept-new -o ConnectTimeout=")
                .Append(Math.Max(5, connectTimeoutSeconds).ToString(CultureInfo.InvariantCulture));

            if (keyFile.Length > 0)
            {
                shell.Append(" -i '").Append(RsyncSetup.CygwinPath(keyFile).Replace("'", "'\\''")).Append('\'');
            }

            var root = $"{user}@{host}:";
            return new RsyncPlace(RsyncPlaceKind.Ssh, root + within, root, within, null, shell.ToString(), null);
        }
    }

    /// <summary>What one rsync run is to do.</summary>
    public sealed class RsyncJob
    {
        public string SourceRemote { get; init; } = string.Empty;
        public string SourcePath { get; init; } = string.Empty;
        public string TargetRemote { get; init; } = string.Empty;
        public string TargetPath { get; init; } = string.Empty;

        /// <summary>Mirror, Backup or Move. rsync has no two way sync.</summary>
        public SyncType Mode { get; init; } = SyncType.Backup;

        /// <summary>Each run into a new dated folder of the destination, unchanged files as hard links to the last.</summary>
        public bool Snapshots { get; init; }

        /// <summary>The name of the folder this run keeps what it replaces in; null for the moment it starts.</summary>
        public string? KeptFolderName { get; init; }

        public AppSettings Settings { get; init; } = new AppSettings();

        public bool DryRun { get; init; }

        /// <summary>The run may stop after this many minutes, carried on by the next.</summary>
        public bool UseTimeLimit { get; init; } = true;
    }

    /// <summary>An rsync command, ready to start.</summary>
    public sealed class RsyncCommand
    {
        public string Executable { get; init; } = string.Empty;
        public List<string> Arguments { get; init; } = new();
        public Dictionary<string, string> Environment { get; init; } = new();
        public RsyncPlace Source { get; init; } = null!;
        public RsyncPlace Target { get; init; } = null!;

        /// <summary>For a snapshot run, the new folder's name.</summary>
        public string? SnapshotFolder { get; init; }

        /// <summary>The folder what this run replaces or deletes is kept in, under the destination's top; null when nothing is kept.</summary>
        public string? KeptFolder { get; init; }
    }

    /// <summary>A run of rsync that did not finish as it should, with its reason in the user's words.</summary>
    public sealed class RsyncException : Exception
    {
        public RsyncException(int exitCode, string message, string log) : base(message)
        {
            ExitCode = exitCode;
            Log = log;
        }

        public int ExitCode { get; }

        public string Log { get; }

        /// <summary>Stopped by the limit on deletions before deleting anything more.</summary>
        public bool StoppedByDeleteLimit => ExitCode == 25;
    }

    public static class RsyncCommands
    {
        /// <summary>How snapshot folders are named, which is also how they sort.</summary>
        public const string SnapshotFormat = "yyyy-MM-dd_HH-mm-ss";

        private static readonly Regex SnapshotName = new(@"^\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2}$", RegexOptions.Compiled);

        public static bool IsSnapshotName(string? name) => name != null && SnapshotName.IsMatch(name);

        private static readonly string[] SystemFiles =
        {
            "Thumbs.db", "desktop.ini", ".DS_Store", "$RECYCLE.BIN/", "System Volume Information/"
        };

        private static readonly string[] TemporaryFiles = { "*.tmp", "~$*", ".~lock.*#", "*.partial" };

        /// <summary>
        /// Whether rsync can do this transfer: both ends places it can reach, and at least one of
        /// them on this computer, since rsync never copies between two other machines.
        /// </summary>
        public static bool CanRun(string sourceRemote, string targetRemote, out string? whyNot)
        {
            var source = RsyncPlaces.Resolve(sourceRemote, string.Empty, 15, out whyNot);
            if (source == null)
            {
                return false;
            }

            var target = RsyncPlaces.Resolve(targetRemote, string.Empty, 15, out whyNot);
            if (target == null)
            {
                return false;
            }

            if (source.Kind != RsyncPlaceKind.Local && target.Kind != RsyncPlaceKind.Local)
            {
                whyNot = LocalizationManager.Instance["RsyncBothRemote"];
                return false;
            }

            return true;
        }

        /// <param name="existingSnapshots">For a snapshot run, the snapshot folders already at the destination.</param>
        public static RsyncCommand Build(RsyncJob job, string rsync, IReadOnlyCollection<string>? existingSnapshots = null)
        {
            var settings = job.Settings ?? new AppSettings();
            var timeout = Math.Max(5, settings.ConnectTimeout);

            if (job.Mode == SyncType.TwoWay)
            {
                throw new InvalidOperationException(LocalizationManager.Instance["RsyncNoTwoWay"]);
            }

            var source = RsyncPlaces.Resolve(job.SourceRemote, job.SourcePath, timeout, out var whyNot)
                         ?? throw new InvalidOperationException(whyNot);
            var target = RsyncPlaces.Resolve(job.TargetRemote, job.TargetPath, timeout, out whyNot)
                         ?? throw new InvalidOperationException(whyNot);

            if (source.Kind != RsyncPlaceKind.Local && target.Kind != RsyncPlaceKind.Local)
            {
                throw new InvalidOperationException(LocalizationManager.Instance["RsyncBothRemote"]);
            }

            if (source.Kind == RsyncPlaceKind.Ssh && target.Kind == RsyncPlaceKind.Daemon ||
                source.Kind == RsyncPlaceKind.Daemon && target.Kind == RsyncPlaceKind.Ssh)
            {
                throw new InvalidOperationException(LocalizationManager.Instance["RsyncBothRemote"]);
            }

            var args = new List<string>
            {
                "-rt",
                "-8",
                "--no-inc-recursive",
                "--out-format=%i %n%L",
                "--info=progress2,stats2",
                "--mkpath"
            };

            if (job.DryRun)
            {
                args.Add("-n");
            }

            // A folder on this computer gets ordinary permissions. Copied from a server, rsync
            // would otherwise turn them into Windows permissions nobody chose.
            if (target.Kind == RsyncPlaceKind.Local)
            {
                args.Add("--chmod=ugo=rwX");
            }
            else if (settings.RsyncPermissions)
            {
                args.Add("-p");
            }

            if (settings.ModifyWindowSeconds > 0)
            {
                args.Add("--modify-window=" + settings.ModifyWindowSeconds.ToString(CultureInfo.InvariantCulture));
            }

            if (settings.CompareSize) args.Add("--size-only");
            else if (settings.Checksum) args.Add("-c");

            if (settings.NeverOverwriteNewer) args.Add("-u");
            if (settings.IgnoreExisting) args.Add("--ignore-existing");
            if (!settings.CreateEmptyDirs) args.Add("-m");
            if (settings.RsyncHardLinks) args.Add("-H");

            var overNetwork = source.Kind != RsyncPlaceKind.Local || target.Kind != RsyncPlaceKind.Local;
            if (overNetwork && settings.RsyncCompress) args.Add("-z");
            if (settings.RsyncResumePartial) args.Add("--partial-dir=.rsync-partial");

            if (settings.IdleTimeoutSeconds > 0)
            {
                args.Add("--timeout=" + settings.IdleTimeoutSeconds.ToString(CultureInfo.InvariantCulture));
            }

            if (source.Kind == RsyncPlaceKind.Daemon || target.Kind == RsyncPlaceKind.Daemon)
            {
                args.Add("--contimeout=" + timeout.ToString(CultureInfo.InvariantCulture));
            }

            // The same speed limits as everything else: upload when sending out, download when
            // fetching, none between disks in this computer.
            if (overNetwork)
            {
                var (up, down, _) = Bandwidth.LimitsNow(settings, DateTime.Now, SafeMetered(), away: false);
                var limit = target.Kind != RsyncPlaceKind.Local ? up : down;
                if (limit > 0)
                {
                    args.Add("--bwlimit=" + limit.ToString(CultureInfo.InvariantCulture));
                }
            }

            if (!job.DryRun && job.UseTimeLimit && settings.MaxDurationMinutes > 0)
            {
                args.Add("--stop-after=" + settings.MaxDurationMinutes.ToString(CultureInfo.InvariantCulture));
            }

            AppendFilters(args, settings, IsRoot(job.SourcePath) || IsRoot(job.TargetPath));

            string? snapshotFolder = null;
            string? keptFolder = null;
            var targetArgument = target.Argument;

            if (job.Snapshots)
            {
                // A new folder each run, the files that did not change as hard links to the
                // last snapshot's. Nothing is deleted or replaced, so nothing needs keeping.
                snapshotFolder = DateTime.Now.ToString(SnapshotFormat, CultureInfo.InvariantCulture);
                var previous = (existingSnapshots ?? Array.Empty<string>())
                    .Where(IsSnapshotName)
                    .Where(name => string.CompareOrdinal(name, snapshotFolder) < 0)
                    .OrderByDescending(name => name, StringComparer.Ordinal)
                    .FirstOrDefault();

                if (previous != null)
                {
                    args.Add("--link-dest=../" + previous);
                }

                targetArgument = Join(target.Argument, snapshotFolder);
            }
            else
            {
                switch (job.Mode)
                {
                    case SyncType.Mirror:
                        args.Add("--delete");

                        // A trial run lists every file it would delete, past the limit too, so the
                        // preview is whole; the real run stops at the limit.
                        if (settings.MaxDeleteLimit > 0 && !job.DryRun)
                        {
                            args.Add("--max-delete=" + settings.MaxDeleteLimit.ToString(CultureInfo.InvariantCulture));
                        }

                        break;

                    case SyncType.Move:
                        args.Add("--remove-source-files");
                        break;
                }

                // What a run replaces or deletes is kept at the top of the destination, in the
                // same folder rclone uses, so the restore window finds it. A folder on this computer
                // always keeps it. Not at a location's top, which has no room outside the run, nor
                // on an rsync server, where DriveSync cannot write down where the files belong.
                // A move too, as rclone's does: a file of the same name at the destination is written
                // over by what is moved there, and was lost.
                var keeps = !IsRoot(job.TargetPath) && target.Kind != RsyncPlaceKind.Daemon &&
                            (settings.BackupReplacedFiles || target.Kind == RsyncPlaceKind.Local);

                if (keeps)
                {
                    keptFolder = job.KeptFolderName ?? DateTime.Now.ToString(RcloneService.RunFolderFormat, CultureInfo.InvariantCulture);
                    var depth = job.TargetPath.Replace('\\', '/').Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).Length;
                    var up = string.Concat(Enumerable.Repeat("../", depth));
                    args.Add("--backup");
                    args.Add("--backup-dir=" + up + RcloneService.ReplacedFolderName + "/" + keptFolder);
                }
            }

            var environment = new Dictionary<string, string>();

            var shell = source.Shell ?? target.Shell;
            if (shell != null)
            {
                args.Add("-e");
                args.Add(shell);
            }

            var password = source.Password ?? target.Password;
            if (!string.IsNullOrEmpty(password))
            {
                environment["RSYNC_PASSWORD"] = password;
            }

            // The source's contents go into the destination folder, not a folder of the same name.
            args.Add(WithSlash(source.Argument));
            args.Add(WithSlash(targetArgument));

            return new RsyncCommand
            {
                Executable = rsync,
                Arguments = args,
                Environment = environment,
                Source = source,
                Target = target,
                SnapshotFolder = snapshotFolder,
                KeptFolder = keptFolder
            };
        }

        private static void AppendFilters(List<string> args, AppSettings settings, bool atTop)
        {
            // DriveSync's kept files at the top of a location stay out of every run, as with rclone.
            if (atTop)
            {
                args.Add("--exclude=/" + RcloneService.ReplacedFolderName + "/");
            }

            if (settings.ExcludeSystemFiles)
            {
                args.AddRange(SystemFiles.Select(p => "--exclude=" + p));
            }

            if (settings.ExcludeTemporaryFiles)
            {
                args.AddRange(TemporaryFiles.Select(p => "--exclude=" + p));
            }

            foreach (var pattern in settings.ExcludedPaths.Where(p => !string.IsNullOrWhiteSpace(p)))
            {
                args.Add("--exclude=" + pattern.Trim());
            }

            var includes = settings.IncludedPaths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            if (includes.Count > 0)
            {
                // Every folder is looked into, only the files named are taken, and folders left
                // empty by that are not made at the destination.
                args.Add("--include=*/");
                args.AddRange(includes.Select(p => "--include=" + p.Trim()));
                args.Add("--exclude=*");
                if (!args.Contains("-m"))
                {
                    args.Add("-m");
                }
            }

            if (settings.MaxFileSizeMb > 0)
            {
                args.Add("--max-size=" + settings.MaxFileSizeMb.ToString(CultureInfo.InvariantCulture) + "M");
            }

            if (settings.MinFileSizeKb > 0)
            {
                args.Add("--min-size=" + settings.MinFileSizeKb.ToString(CultureInfo.InvariantCulture) + "K");
            }
        }

        public static bool IsRoot(string? path) => (path ?? string.Empty).Replace('\\', '/').Trim().Trim('/').Length == 0;

        /// <summary>
        /// A folder written so rsync takes what is in it: "x/". The top of an SSH location,
        /// "user@host:", is the home folder, written "user@host:./" for the same reason.
        /// </summary>
        internal static string WithSlash(string place) =>
            place.EndsWith("/", StringComparison.Ordinal) ? place
            : place.EndsWith(":", StringComparison.Ordinal) ? place + "./"
            : place + "/";

        private static string Join(string place, string folder) =>
            place.EndsWith("/", StringComparison.Ordinal) || place.EndsWith(":", StringComparison.Ordinal)
                ? place + folder
                : place + "/" + folder;

        private static bool SafeMetered()
        {
            try
            {
                return NetworkCost.IsMetered();
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>Starts rsync, follows its progress, and reads what it lists.</summary>
    public static class RsyncRunner
    {
        // "    600,006 100%   77.28MB/s    0:00:00 (xfr#4, to-chk=0/6)"
        private static readonly Regex Progress = new(
            @"^\s*(?<bytes>[\d,.]+)\s+(?<percent>\d+)%\s+(?<speed>[\d.,]+\s*[kKMGT]?B/s)\s+(?<eta>\d+:\d{2}:\d{2})",
            RegexOptions.Compiled);

        // ">f+++++++++ name", "cd+++++++++ dir/", "*deleting   name"
        private static readonly Regex Item = new(
            @"^(?:(?<code>[<>ch.*][fdLDS][^\s]{9})|\*deleting)\s+(?<name>.+)$",
            RegexOptions.Compiled);

        /// <summary>
        /// What rsync is doing to an item it lists: "*deleting" deletes it, a code beginning with
        /// "." changes nothing but perhaps its details, and the rest send it or make it.
        /// </summary>
        private static string KindOf(Match item, bool moving)
        {
            var code = item.Groups["code"];
            if (!code.Success)
            {
                return ProgressLine.Delete;
            }

            if (code.Value[0] == '.')
            {
                return ProgressLine.Check;
            }

            return moving ? ProgressLine.Move : ProgressLine.Copy;
        }

        /// <summary>Runs a command and returns everything it said but its progress lines.</summary>
        /// <param name="saidSoFar">Given everything rsync said, however the run ends.</param>
        public static async Task<string> RunAsync(
            RsyncCommand command,
            IProgress<SyncProgress>? progress,
            CancellationToken cancellationToken,
            StringBuilder? saidSoFar = null)
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = command.Executable,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            RsyncSetup.Prepare(process.StartInfo, command.Executable);
            foreach (var argument in command.Arguments)
            {
                process.StartInfo.ArgumentList.Add(argument);
            }

            foreach (var pair in command.Environment)
            {
                process.StartInfo.Environment[pair.Key] = pair.Value;
            }

            var log = new StringBuilder();
            var errors = new StringBuilder();
            var gate = new object();

            // A move sends each file and then takes it away from where it was.
            var moving = command.Arguments.Contains("--remove-source-files");

            var state = new SyncProgress
            {
                PercentComplete = 0,
                CurrentOperation = LocalizationManager.Instance["ScanningOperation"],
                CurrentFile = LocalizationManager.Instance["ScanningForChanges"],
                Speed = LocalizationManager.Instance["ZeroSpeed"],
                TimeRemaining = LocalizationManager.Instance["CalculatingProgress"],
                IsScanning = true
            };
            progress?.Report(state.Snapshot());

            process.Start();
            using var kill = cancellationToken.Register(() =>
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // Already gone.
                }
            });

            // Progress comes as lines ended by a carriage return alone, so the output is read in
            // pieces and split on either end of line.
            var readOut = Task.Run(async () =>
            {
                var buffer = new char[4096];
                var line = new StringBuilder();
                int read;
                while ((read = await process.StandardOutput.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    for (var i = 0; i < read; i++)
                    {
                        var c = buffer[i];
                        if (c == '\r' || c == '\n')
                        {
                            Take(line.ToString());
                            line.Clear();
                        }
                        else
                        {
                            line.Append(c);
                        }
                    }
                }

                Take(line.ToString());
            });

            var readErrors = Task.Run(async () =>
            {
                string? text;
                while ((text = await process.StandardError.ReadLineAsync()) != null)
                {
                    lock (gate)
                    {
                        errors.AppendLine(text);
                        log.AppendLine(text);
                    }
                }
            });

            void Take(string text)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    return;
                }

                var progressMatch = Progress.Match(text);
                lock (gate)
                {
                    if (progressMatch.Success)
                    {
                        state.IsScanning = false;
                        state.PercentComplete = int.Parse(progressMatch.Groups["percent"].Value, CultureInfo.InvariantCulture);
                        state.Speed = progressMatch.Groups["speed"].Value.Trim();
                        state.TimeRemaining = progressMatch.Groups["eta"].Value;
                        state.CurrentOperation = LocalizationManager.Instance["SyncOperation"];
                        progress?.Report(state.Snapshot());
                        return;
                    }

                    log.AppendLine(text);
                    var item = Item.Match(text);
                    if (item.Success)
                    {
                        state.IsScanning = false;

                        // Said as what is done to the file, as for rclone: given only its name, the
                        // card showed the name twice and a mark guessed from the letters in it.
                        state.CurrentFile = ProgressLine.For(
                            KindOf(item, moving), item.Groups["name"].Value.Trim(), DateTime.Now);
                        progress?.Report(state.Snapshot());
                    }
                }
            }

            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(readOut, readErrors);

            string said;
            lock (gate)
            {
                said = log.ToString();
            }

            // What it said is handed back however it ended, a cancelled run included, so what it
            // deleted before it stopped can still be listed.
            if (said.Length > 0 && saidSoFar != null)
            {
                saidSoFar.Append(said);
            }

            cancellationToken.ThrowIfCancellationRequested();

            // 24 is files that vanished from the source while it ran, which is not a failure.
            if (process.ExitCode is 0 or 24)
            {
                state.PercentComplete = 100;
                state.IsScanning = false;
                state.CurrentOperation = LocalizationManager.Instance["SyncComplete"];
                state.CurrentFile = LocalizationManager.Instance["SyncCompletedSuccess"];
                progress?.Report(state.Snapshot());
                return said;
            }

            string errorText;
            lock (gate)
            {
                errorText = errors.ToString();
            }

            // Stopped at the time a run may take, as set: done as far as it was meant to go, and
            // carried on by the next run, as with rclone.
            if (process.ExitCode == 30 && errorText.Contains("run-time limit exceeded", StringComparison.OrdinalIgnoreCase))
            {
                throw new RunLimitReachedException(byTime: true, said);
            }

            throw new RsyncException(process.ExitCode, Explain(process.ExitCode, errorText), said);
        }

        /// <summary>What went wrong, in the user's words where the exit code says it, else rsync's own line.</summary>
        public static string Explain(int exitCode, string errorText)
        {
            var key = exitCode switch
            {
                5 => "RsyncFailedLogin",
                10 => "RsyncFailedConnect",
                12 or 255 => "RsyncFailedConnect",
                23 => "RsyncFailedPartial",
                25 => "RsyncFailedDeleteLimit",
                30 or 35 => "RsyncFailedTimeout",
                _ => null
            };

            var line = (errorText ?? string.Empty)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith("@ERROR", StringComparison.Ordinal) || l.StartsWith("rsync:", StringComparison.Ordinal) ||
                                     l.Contains("Permission denied", StringComparison.Ordinal) || l.Contains("ssh:", StringComparison.Ordinal))
                ?? (errorText ?? string.Empty).Trim();

            if (key == null)
            {
                return line.Length == 0
                    ? string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["RsyncFailedCode"], exitCode)
                    : line;
            }

            var explained = LocalizationManager.Instance[key];
            return line.Length == 0 ? explained : explained + " " + line;
        }

        // "drwx------              0 2026/12/08 03:49:36 inner"
        private static readonly Regex ListLine = new(
            @"^(?<mode>[dl\-][rwxsStT\-]{9})\s+(?<size>[\d,.]+)\s+(?<date>\d{4}/\d{2}/\d{2})\s+(?<time>\d{2}:\d{2}:\d{2})\s+(?<name>.+)$",
            RegexOptions.Compiled);

        /// <summary>What is directly inside a folder rsync can reach, listed without changing anything.</summary>
        public static async Task<IReadOnlyList<RemoteEntry>> ListAsync(
            string rsync, RsyncPlace place, CancellationToken cancellationToken)
        {
            var command = new RsyncCommand
            {
                Executable = rsync,
                Arguments = new List<string> { "--list-only", "-8", "--no-h" }
                    .Concat(place.Shell == null ? Array.Empty<string>() : new[] { "-e", place.Shell })
                    .Concat(place.Kind == RsyncPlaceKind.Daemon ? new[] { "--contimeout=20" } : Array.Empty<string>())
                    .Append(RsyncCommands.WithSlash(place.Argument))
                    .ToList(),
                Environment = string.IsNullOrEmpty(place.Password)
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string> { ["RSYNC_PASSWORD"] = place.Password! },
                Source = place,
                Target = place
            };

            var output = await RunAsync(command, null, cancellationToken);
            return ParseListing(output, place.Within);
        }

        public static IReadOnlyList<RemoteEntry> ParseListing(string output, string within)
        {
            var entries = new List<RemoteEntry>();
            foreach (var raw in (output ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var match = ListLine.Match(raw.TrimEnd('\r'));
                if (!match.Success)
                {
                    continue;
                }

                var name = match.Groups["name"].Value;
                if (name == "." || name == "..")
                {
                    continue;
                }

                var isLink = match.Groups["mode"].Value.StartsWith("l", StringComparison.Ordinal);
                if (isLink)
                {
                    var arrow = name.IndexOf(" -> ", StringComparison.Ordinal);
                    if (arrow > 0)
                    {
                        name = name.Substring(0, arrow);
                    }
                }

                DateTimeOffset? when = DateTime.TryParseExact(
                    match.Groups["date"].Value + " " + match.Groups["time"].Value,
                    "yyyy/MM/dd HH:mm:ss",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeLocal,
                    out var parsed)
                    ? new DateTimeOffset(parsed)
                    : null;

                entries.Add(new RemoteEntry
                {
                    Name = name,
                    Path = string.IsNullOrEmpty(within) ? name : within + "/" + name,
                    IsDir = match.Groups["mode"].Value.StartsWith("d", StringComparison.Ordinal),
                    Size = long.TryParse(match.Groups["size"].Value.Replace(",", string.Empty).Replace(".", string.Empty),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out var size) ? size : 0,
                    ModTime = when
                });
            }

            return entries;
        }

        /// <summary>The snapshot folders already at a destination, for the next snapshot to link to.</summary>
        public static async Task<IReadOnlyList<string>> SnapshotsAsync(
            string rsync, RsyncPlace target, CancellationToken cancellationToken)
        {
            if (target.Kind == RsyncPlaceKind.Local)
            {
                return target.WindowsPath != null && Directory.Exists(target.WindowsPath)
                    ? Directory.GetDirectories(target.WindowsPath).Select(Path.GetFileName).Where(RsyncCommands.IsSnapshotName).Cast<string>().ToList()
                    : Array.Empty<string>();
            }

            try
            {
                var listed = await ListAsync(rsync, target, cancellationToken);
                return listed.Where(e => e.IsDir && RsyncCommands.IsSnapshotName(e.Name)).Select(e => e.Name).ToList();
            }
            catch (RsyncException)
            {
                // A destination folder not made yet has no snapshots.
                return Array.Empty<string>();
            }
        }
    }

    /// <summary>
    /// One rsync job from start to end, as a sync started from the window or by a schedule runs
    /// it: the same guard on deleting across the whole of a place as rclone's, a record of where
    /// kept files belong, and what it deleted in the list of deleted files, however it ends.
    /// </summary>
    public static class RsyncSync
    {
        public static async Task<string> RunAsync(
            IRcloneService rclone,
            RsyncJob job,
            IProgress<SyncProgress>? progress,
            CancellationToken cancellationToken,
            bool rootConfirmed,
            string deletionJob,
            string? scheduleName = null)
        {
            var rsync = RsyncSetup.Resolve(job.Settings)
                        ?? throw new InvalidOperationException(LocalizationManager.Instance["RsyncNotInstalled"]);

            // A mirror deletes at its destination; over the whole of a location or a drive only
            // once the user has typed its name. Snapshots and trial runs delete nothing.
            if (!job.DryRun && !job.Snapshots && !rootConfirmed && job.Mode == SyncType.Mirror &&
                RcloneGuard.IsRoot(job.TargetRemote, job.TargetPath))
            {
                throw new RcloneGuardException(string.Format(
                    CultureInfo.CurrentCulture,
                    LocalizationManager.Instance["GuardRootSync"],
                    $"{job.TargetRemote}:{job.TargetPath}"));
            }

            IReadOnlyCollection<string>? snapshots = null;
            if (job.Snapshots)
            {
                var target = RsyncPlaces.Resolve(job.TargetRemote, job.TargetPath, job.Settings.ConnectTimeout, out var whyNot)
                             ?? throw new InvalidOperationException(whyNot);
                snapshots = await RsyncRunner.SnapshotsAsync(rsync, target, cancellationToken);
            }

            var command = RsyncCommands.Build(job, rsync, snapshots);

            // Written before the run starts, so one cut short still says where its kept files belong.
            if (!job.DryRun && command.KeptFolder != null)
            {
                await rclone.RecordKeptDestination(
                    new[] { "--backup-dir", $"{job.TargetRemote}:{RcloneService.ReplacedFolderName}/{command.KeptFolder}" },
                    job.SourceRemote, job.SourcePath, job.TargetRemote, job.TargetPath, job.Mode, scheduleName);
            }

            Serilog.Log.Information("Starting rsync: {Rsync} {Arguments}", rsync, CommandLog.Of(command.Arguments));

            var said = new StringBuilder();
            try
            {
                return await RsyncRunner.RunAsync(command, progress, cancellationToken, said);
            }
            finally
            {
                if (!job.DryRun && !job.Snapshots)
                {
                    DeletionLog.RecordSync(
                        said.ToString(), deletionJob,
                        job.SourceRemote, job.SourcePath, job.TargetRemote, job.TargetPath, job.Mode,
                        removalsKept: command.KeptFolder != null);
                }
            }
        }

        /// <summary>What a run would do, from a trial run that changes nothing.</summary>
        public static async Task<SyncPreview> PreviewAsync(
            IRcloneService rclone, RsyncJob job, IProgress<SyncProgress>? progress, CancellationToken cancellationToken)
        {
            var trial = new RsyncJob
            {
                SourceRemote = job.SourceRemote,
                SourcePath = job.SourcePath,
                TargetRemote = job.TargetRemote,
                TargetPath = job.TargetPath,
                Mode = job.Mode,
                Snapshots = job.Snapshots,
                Settings = job.Settings,
                DryRun = true,
                UseTimeLimit = false
            };

            var log = await RunAsync(rclone, trial, progress, cancellationToken, rootConfirmed: false, DeletionJob.ForSync(job.Mode));
            var keeps = !job.Snapshots && !RsyncCommands.IsRoot(job.TargetPath) &&
                        !RsyncServers.IsServerName(job.TargetRemote) &&
                        (job.Settings.BackupReplacedFiles || RemoteKinds.IsLocal(job.TargetRemote));

            var changes = SyncChanges.Parse(log, job.Mode == SyncType.Move)
                .Where(c => c.Kind != SyncChangeKind.KeptNewer)
                .Select(c => keeps && c.Kind == SyncChangeKind.Deleted ? new SyncChange(SyncChangeKind.SetAside, c.Path) : c)
                .ToList();

            return new SyncPreview { Changes = changes, Log = log };
        }
    }
}
