using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
#if !DRIVESYNC_CORE
using System.Windows;
using System.Windows.Interop;
#endif
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Services
{
    /// <summary>A command DriveSync refused to start, with the reason in the user's words.</summary>
    public sealed class RcloneGuardException : InvalidOperationException
    {
        public RcloneGuardException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// What every rclone command DriveSync starts is checked against first.
    ///
    /// rclone on Windows reads one letter and a colon as a drive: "f:" is drive F:, never a
    /// storage location called "f". A location given such a name therefore sent everything
    /// done to it, a delete or a mirror included, to the drive of that letter. That is how a
    /// whole external drive was once emptied by a command meant for a test location. No
    /// command naming a place that way is started, whatever it is.
    ///
    /// A command that deletes everything in a place, the whole of a location or a drive, is
    /// not started either unless the user has confirmed exactly that by typing its name.
    /// </summary>
    public static class RcloneGuard
    {
        /// <summary>Commands that delete what is in the place they are given.</summary>
        private static readonly HashSet<string> RemovingVerbs = new(StringComparer.Ordinal)
        {
            "delete", "purge", "rmdirs", "rmdir"
        };

        /// <summary>
        /// Flags whose value is free text rather than a place, such as a filter rule, so a
        /// rule that happens to read "a:b" is not taken for a drive.
        /// </summary>
        private static readonly HashSet<string> TextValued = new(StringComparer.Ordinal)
        {
            "--filter", "--exclude", "--include", "--exclude-if-present", "--header", "--header-upload",
            "--header-download", "--user-agent", "--conflict-suffix", "--suffix", "--description", "--log-format"
        };

        /// <summary>Whether a location name is a single letter, which rclone reads as a drive.</summary>
        public static bool IsDriveLetterName(string? name)
        {
            var trimmed = (name ?? string.Empty).Trim();
            return trimmed.Length == 1 && IsAsciiLetter(trimmed[0]);
        }

        /// <summary>
        /// The first argument that rclone would read as a drive although DriveSync never names a
        /// folder on a disk that way: a letter and a colon on their own, or followed by anything
        /// but a backslash or a slash. Null when there is none.
        /// </summary>
        public static string? DriveLetterArgument(IReadOnlyList<string> arguments)
        {
            if (arguments == null)
            {
                return null;
            }

            for (var i = 0; i < arguments.Count; i++)
            {
                if (i > 0 && TextValued.Contains(arguments[i - 1] ?? string.Empty))
                {
                    continue;
                }

                var argument = arguments[i] ?? string.Empty;
                if (argument.Length >= 2 && IsAsciiLetter(argument[0]) && argument[1] == ':' &&
                    (argument.Length == 2 || (argument[2] != '\\' && argument[2] != '/')))
                {
                    return argument;
                }
            }

            return null;
        }

        /// <summary>
        /// Throws, with the reason, if the command must not be started: it names a place by a
        /// one-letter location name, or it would delete everything in a location or a drive
        /// without <paramref name="rootConfirmed"/>.
        /// </summary>
        public static void CheckArguments(IReadOnlyList<string> arguments, bool rootConfirmed = false)
        {
            if (arguments == null || arguments.Count == 0)
            {
                return;
            }

            // An rsync server is reached by rsync alone; rclone would read "rsync:name" as a
            // location called "rsync".
            var server = arguments.FirstOrDefault(a => RsyncServers.IsServerName(a));
            if (server != null)
            {
                throw new RcloneGuardException(string.Format(CultureInfo.CurrentCulture, Loc("RsyncServerNeedsRsync"), server));
            }

            var drive = DriveLetterArgument(arguments);
            if (drive != null)
            {
                throw new RcloneGuardException(string.Format(
                    CultureInfo.CurrentCulture,
                    Loc("GuardDriveLetterName"),
                    drive.Substring(0, 1).ToUpperInvariant(),
                    drive));
            }

            if (!rootConfirmed && RemovingVerbs.Contains(arguments[0] ?? string.Empty))
            {
                var target = arguments.Skip(1).FirstOrDefault(a => !string.IsNullOrEmpty(a) && !a.StartsWith("-", StringComparison.Ordinal));
                if (target != null && IsRootReference(target))
                {
                    throw new RcloneGuardException(string.Format(CultureInfo.CurrentCulture, Loc("GuardRootDelete"), target));
                }
            }
        }

        /// <summary>
        /// Whether a place is the whole of a location, its top level, or the whole of a drive or
        /// network share on this computer, which a location can stand for.
        /// </summary>
        public static bool IsRoot(string? remote, string? path)
        {
            var within = (path ?? string.Empty).Replace('\\', '/').Trim().Trim('/');
            if (within.Length == 0)
            {
                return true;
            }

            var windows = RemoteKinds.WindowsPathOf(remote ?? string.Empty, path);
            return windows != null && IsDiskRoot(windows);
        }

        /// <summary>The same, for a place written as rclone is given it: "name:path", "C:\path" or "\\server\share".</summary>
        public static bool IsRootReference(string reference)
        {
            var place = (reference ?? string.Empty).Trim().Trim('"');

            if (IsWindowsAbsolute(place) || place.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return IsDiskRoot(place);
            }

            if (place.StartsWith(":", StringComparison.Ordinal))
            {
                // A location described on the spot, ":type,option=...:path".
                var second = place.IndexOf(':', 1);
                return second < 0 || place.Substring(second + 1).Replace('\\', '/').Trim('/').Length == 0;
            }

            var colon = place.IndexOf(':');
            return colon > 0 && IsRoot(place.Substring(0, colon), place.Substring(colon + 1));
        }

        /// <summary>
        /// How the whole of a place is named to the user: "drive F:\" when the location is a
        /// drive on this computer, otherwise the location's own name in quotes.
        /// </summary>
        public static string DescribeRoot(string remote, string? path)
        {
            var windows = RemoteKinds.WindowsPathOf(remote ?? string.Empty, path);
            if (windows != null && IsDiskRoot(windows))
            {
                return string.Format(CultureInfo.CurrentCulture, Loc("RootWholeDrive"), windows.TrimEnd('\\', '/') + "\\");
            }

            return string.Format(CultureInfo.CurrentCulture, Loc("RootWholeLocation"), remote);
        }

        private static bool IsWindowsAbsolute(string path) =>
            path.Length >= 3 && IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/');

        /// <summary>"F:", "F:\", "\\server\share" or "\\server\share\".</summary>
        private static bool IsDiskRoot(string path)
        {
            var normal = path.Replace('/', '\\').Trim();

            if (normal.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return normal.Trim('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries).Length <= 2;
            }

            var trimmed = normal.TrimEnd('\\');
            return trimmed.Length == 2 && IsAsciiLetter(trimmed[0]) && trimmed[1] == ':';
        }

        private static bool IsAsciiLetter(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        private static string Loc(string key) => LocalizationManager.Instance[key];
    }

    /// <summary>How sending something to the Recycle Bin went.</summary>
    public enum RecycleOutcome
    {
        /// <summary>It is in the Recycle Bin.</summary>
        Recycled,

        /// <summary>The user said no when Windows asked; nothing was deleted.</summary>
        Declined,

        /// <summary>That drive has no Recycle Bin, so nothing was done.</summary>
        NoRecycleBin
    }

    /// <summary>Something on this computer that could not go to the Recycle Bin, and so was left alone.</summary>
    public sealed class NoRecycleBinException : IOException
    {
        public NoRecycleBinException(string path, string reason)
            : base(string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["NoRecycleBinError"], path, reason))
        {
            Path = path;
            Reason = reason;
        }

        public string Path { get; }

        public string Reason { get; }
    }

    /// <summary>
    /// Deleting on this computer by way of the Recycle Bin, as Windows Explorer does, rather than
    /// rclone's deletion, which is final. On a drive that tells the disk which space is free, a
    /// file deleted for good cannot be brought back by any program even a minute later.
    /// </summary>
    public static class RecycleBin
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FileOperation
        {
            public IntPtr Window;
            public uint Function;
            [MarshalAs(UnmanagedType.LPWStr)] public string From;
            [MarshalAs(UnmanagedType.LPWStr)] public string? To;
            public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)] public bool AnyAborted;
            public IntPtr NameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string? ProgressTitle;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RecycleBinInfo
        {
            public int Size;
            public long Bytes;
            public long Items;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation(ref FileOperation operation);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string rootPath, ref RecycleBinInfo info);

        private const uint Delete = 3;
        private const ushort Silent = 0x0004;
        private const ushort NoConfirmation = 0x0010;
        private const ushort AllowUndo = 0x0040;
        private const ushort NoErrorUi = 0x0400;
        private const ushort WantNukeWarning = 0x4000;

        /// <summary>Whether the drive a path is on has a Recycle Bin. Asks Windows; changes nothing.</summary>
        public static bool HasRecycleBin(string path)
        {
            try
            {
                var root = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(path));
                if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    return false;
                }

                var drive = new DriveInfo(root);
                if (drive.DriveType is DriveType.Network or DriveType.NoRootDirectory or DriveType.CDRom)
                {
                    return false;
                }

                var info = new RecycleBinInfo { Size = Marshal.SizeOf<RecycleBinInfo>() };
                return SHQueryRecycleBin(root, ref info) == 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <param name="interactive">
        /// True when someone asked for this deletion and is there to answer: Windows then asks
        /// before deleting anything for good that it cannot put in the bin, a file larger than
        /// the bin for one. False for DriveSync's own tidying, which nobody is watching.
        /// </param>
        public static Task<RecycleOutcome> SendAsync(string path, bool interactive)
        {
            if (!HasRecycleBin(path))
            {
                return Task.FromResult(RecycleOutcome.NoRecycleBin);
            }

            var owner = interactive ? OwnerWindow() : IntPtr.Zero;
            var done = new TaskCompletionSource<RecycleOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

            // The shell wants a thread of this kind, and a large folder takes a while: neither
            // the window nor the thread pool is held up by it.
            var thread = new Thread(() =>
            {
                try
                {
                    var operation = new FileOperation
                    {
                        Window = owner,
                        Function = Delete,
                        From = System.IO.Path.GetFullPath(path) + "\0\0",
                        Flags = (ushort)(AllowUndo | NoConfirmation | NoErrorUi | (interactive ? WantNukeWarning : Silent))
                    };

                    var result = SHFileOperation(ref operation);

                    if (operation.AnyAborted)
                    {
                        done.SetResult(RecycleOutcome.Declined);
                    }
                    else if (result != 0)
                    {
                        done.SetException(new NoRecycleBinException(
                            path,
                            string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["RecycleFailedReason"], result)));
                    }
                    else
                    {
                        done.SetResult(RecycleOutcome.Recycled);
                    }
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
            })
            {
                IsBackground = true,
                Name = "Recycle Bin"
            };

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

#if DRIVESYNC_CORE
        /// <summary>
        /// The window Windows' own questions about the Recycle Bin sit in front of, for an app that
        /// has no WPF window to find: the WinUI app gives its main window here.
        /// </summary>
        public static Func<IntPtr>? OwnerWindowProvider { get; set; }

        private static IntPtr OwnerWindow()
        {
            try
            {
                return OwnerWindowProvider?.Invoke() ?? IntPtr.Zero;
            }
            catch (Exception)
            {
                return IntPtr.Zero;
            }
        }
#else
        private static IntPtr OwnerWindow()
        {
            try
            {
                var application = Application.Current;
                if (application == null || !application.Dispatcher.CheckAccess())
                {
                    return IntPtr.Zero;
                }

                var window = application.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? application.MainWindow;
                return window == null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
            }
            catch (Exception)
            {
                return IntPtr.Zero;
            }
        }
#endif
    }

    /// <summary>Where something DriveSync removed went, as kept in the list of deleted files.</summary>
    public static class DeletionHow
    {
        /// <summary>Into the Windows Recycle Bin.</summary>
        public const string Recycled = "recycled";

        /// <summary>Into a folder of kept files, from where it can be restored.</summary>
        public const string Kept = "kept";

        /// <summary>Deleted by rclone. Some cloud storage keeps deleted files in a bin of its own for a while.</summary>
        public const string Deleted = "deleted";
    }

    /// <summary>What did a deletion, as kept in the list: a code, and for a schedule its name.</summary>
    public static class DeletionJob
    {
        public const string Browser = "browser";
        public const string Mirror = "mirror";
        public const string TwoWay = "twoway";
        public const string Copy = "copy";
        public const string Move = "move";
        public const string KeptCleanup = "keptcleanup";
        public const string Conflict = "conflict";
        public const string EmptyTrash = "emptytrash";
        public const string SchedulePrefix = "schedule:";

        public static string ForSync(SyncType syncType) => syncType switch
        {
            SyncType.Mirror => Mirror,
            SyncType.TwoWay => TwoWay,
            SyncType.Move => Move,
            _ => Copy
        };
    }

    /// <summary>What goes with a request to delete something: who asked, what is known of it, and what was confirmed.</summary>
    public sealed class DeletionDetails
    {
        /// <summary>What is deleting it, as listed: one of <see cref="DeletionJob"/>.</summary>
        public string Job { get; init; } = DeletionJob.Browser;

        public long? Bytes { get; init; }

        public int? Files { get; init; }

        /// <summary>The user typed the name of the location or drive, the whole of which this is.</summary>
        public bool RootConfirmed { get; init; }

        /// <summary>The user typed the name to delete it for good, because it cannot go to the Recycle Bin.</summary>
        public bool PermanentConfirmed { get; init; }

        /// <summary>Someone is there to answer a question from Windows; false for DriveSync's own tidying.</summary>
        public bool Interactive { get; init; } = true;
    }

    /// <summary>One thing DriveSync deleted or set aside.</summary>
    /// <param name="Location">The storage location's name.</param>
    /// <param name="Path">Where inside the location, with forward slashes; empty for all of it.</param>
    /// <param name="Bytes">Its size, when known. rclone does not say how large a file a sync deleted was.</param>
    /// <param name="Files">For a folder, how many files were in it, when known.</param>
    public sealed record DeletionRecord(
        DateTime TimeUtc,
        string Job,
        string Location,
        string Path,
        long? Bytes,
        int? Files,
        string How);

    /// <summary>
    /// The list of everything DriveSync deleted or set aside: when, what did it, where, how large
    /// and where it went. Written by the window, by scheduled runs and by watched folders alike,
    /// each in a process of its own, so writes take turns. Nothing is ever removed from it; once
    /// it grows large it is renamed with the date and a new one is started.
    /// </summary>
    public static class DeletionLog
    {
        /// <summary>Where the list is written instead, for tests; null for the real one.</summary>
        internal static string? PathOverride;

        private const string MutexName = @"Local\DriveSync.DeletionLog";
        private const long RollAt = 16L * 1024 * 1024;
        private const string FileName = "deletions.jsonl";

        private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

        public static string FilePath => PathOverride ?? System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriveSync", FileName);

        public static void Append(DeletionRecord record) => Append(new[] { record });

        public static void Append(IEnumerable<DeletionRecord> records)
        {
            var list = records?.Where(r => r != null).ToList() ?? new List<DeletionRecord>();
            if (list.Count == 0)
            {
                return;
            }

            try
            {
                using var mutex = SharedNames.Mutex(MutexName);
                var owned = false;

                try
                {
                    owned = mutex.WaitOne(TimeSpan.FromSeconds(15));
                }
                catch (AbandonedMutexException)
                {
                    owned = true;
                }

                try
                {
                    var path = FilePath;
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                    RollIfLarge(path);

                    var text = new StringBuilder();
                    foreach (var record in list)
                    {
                        text.Append(JsonSerializer.Serialize(record, Json)).Append('\n');
                    }

                    File.AppendAllText(path, text.ToString(), new UTF8Encoding(false));
                }
                finally
                {
                    if (owned)
                    {
                        mutex.ReleaseMutex();
                    }
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "Could not add {Count} entries to the list of deleted files", list.Count);
            }
        }

        /// <summary>A list grown large is set aside under its date, and a new one begun. Renamed, never removed.</summary>
        private static void RollIfLarge(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length < RollAt)
            {
                return;
            }

            var stamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
            var rolled = System.IO.Path.Combine(
                info.DirectoryName!,
                System.IO.Path.GetFileNameWithoutExtension(info.Name) + " " + stamp + info.Extension);

            if (!File.Exists(rolled))
            {
                File.Move(path, rolled);
            }
        }

        /// <summary>The list, newest first, from the current file and the ones set aside before it.</summary>
        public static IReadOnlyList<DeletionRecord> Read(int most = 200000)
        {
            var result = new List<DeletionRecord>();

            try
            {
                var current = FilePath;
                var folder = System.IO.Path.GetDirectoryName(current)!;
                var stem = System.IO.Path.GetFileNameWithoutExtension(current);
                var files = new List<string>();

                if (File.Exists(current))
                {
                    files.Add(current);
                }

                if (Directory.Exists(folder))
                {
                    files.AddRange(Directory
                        .GetFiles(folder, stem + " *" + System.IO.Path.GetExtension(current))
                        .OrderByDescending(f => f, StringComparer.Ordinal));
                }

                foreach (var file in files)
                {
                    string[] lines;
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    }

                    for (var i = lines.Length - 1; i >= 0 && result.Count < most; i--)
                    {
                        try
                        {
                            var record = JsonSerializer.Deserialize<DeletionRecord>(lines[i], Json);
                            if (record != null)
                            {
                                result.Add(record);
                            }
                        }
                        catch (JsonException)
                        {
                            // A line cut short by a crash; the rest of the list still reads.
                        }
                    }

                    if (result.Count >= most)
                    {
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "Could not read the list of deleted files");
            }

            return result;
        }

        /// <summary>
        /// What a sync deleted or set aside, out of what rclone said while it ran. A mirror
        /// removes files at its destination; a two way sync on either side, which it announces
        /// before it acts on each. A copy deletes nothing, and a move only takes away from the
        /// source what has arrived at the destination, so neither is listed.
        /// </summary>
        public static IReadOnlyList<DeletionRecord> FromSyncLog(
            string log,
            string job,
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            DateTime? whenUtc = null,
            bool removalsKept = false)
        {
            var records = new List<DeletionRecord>();
            if (string.IsNullOrWhiteSpace(log) || syncType is SyncType.Backup or SyncType.Move)
            {
                return records;
            }

            var now = whenUtc ?? DateTime.UtcNow;

            if (syncType == SyncType.TwoWay)
            {
                foreach (var removal in SyncChanges.RemovalsFromTwoWayLog(log))
                {
                    var (remote, root) = removal.Side == "1" ? (sourceRemote, sourcePath) : (targetRemote, targetPath);
                    records.Add(new DeletionRecord(
                        now, job, remote, JoinPath(root, removal.Path), null, null,
                        removal.Kept ? DeletionHow.Kept : DeletionHow.Deleted));
                }

                return records;
            }

            foreach (var change in SyncChanges.Parse(log))
            {
                if (change.Kind is SyncChangeKind.Deleted or SyncChangeKind.SetAside)
                {
                    // rsync says "deleting" of a file it set aside as well; whether it did is
                    // known from how it was started, and passed in.
                    records.Add(new DeletionRecord(
                        now, job, targetRemote, JoinPath(targetPath, change.Path), null, null,
                        change.Kind == SyncChangeKind.SetAside || removalsKept ? DeletionHow.Kept : DeletionHow.Deleted));
                }
            }

            return records;
        }

        /// <summary>Lists what a sync deleted, as <see cref="FromSyncLog"/> reads it. Never throws.</summary>
        public static void RecordSync(
            string log,
            string job,
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            bool removalsKept = false)
        {
            try
            {
                Append(FromSyncLog(log, job, sourceRemote, sourcePath, targetRemote, targetPath, syncType, null, removalsKept));
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "Could not list what a sync deleted");
            }
        }

        /// <summary>A path inside a location, with forward slashes and none at either end.</summary>
        public static string JoinPath(string? root, string? path)
        {
            var first = (root ?? string.Empty).Replace('\\', '/').Trim('/');
            var second = (path ?? string.Empty).Replace('\\', '/').Trim('/');
            return first.Length == 0 ? second : second.Length == 0 ? first : first + "/" + second;
        }
    }
}
