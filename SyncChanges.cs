using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Services
{
    /// <summary>What happened to one file during a sync.</summary>
    public enum SyncChangeKind
    {
        /// <summary>Was not there before.</summary>
        Added,

        /// <summary>Was there and now holds the source's version.</summary>
        Replaced,

        /// <summary>Removed at the destination, with no copy kept.</summary>
        Deleted,

        /// <summary>Removed or replaced, with the old version kept for restoring.</summary>
        SetAside,

        /// <summary>Moved rather than copied, which is what a move sync does.</summary>
        Moved,

        /// <summary>Left alone because the copy at the destination was the newer one.</summary>
        KeptNewer
    }

    public sealed class SyncChange
    {
        public SyncChange(SyncChangeKind kind, string path)
        {
            Kind = kind;
            Path = path;
        }

        public SyncChangeKind Kind { get; }

        public string Path { get; }
    }

    /// <summary>
    /// Turns what rclone said into a list of what happened to which file.
    ///
    /// The history kept rclone's own output, which is the right thing to keep but the wrong
    /// thing to read: hundreds of lines of timings, backends and byte counts, in which the
    /// four lines that say a file was replaced are easy to miss. The same lines answer the
    /// only question most people have, which is what changed.
    /// </summary>
    public static class SyncChanges
    {
        // "2026/09/19 10:00:00 INFO  : sub/deep.txt: Copied (new)", with the date optional
        // because a scheduled run's log file is written without the fuller output. The path
        // holds no colon: rclone names files by their place below the folder being synced,
        // never by a full path with a drive letter.
        private static readonly Regex Line = new Regex(
            @"^(?:\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2}\s+)?(?<level>[A-Z]+)\s*:\s*(?<path>[^:]+):\s*(?<action>.+)$",
            RegexOptions.Compiled);

        /// <summary>
        /// Terminal control codes. rclone leaves them out when its output is being read by a
        /// program rather than shown in a window, which is the case here, but a log pasted in
        /// from elsewhere may carry them.
        /// </summary>
        private static readonly Regex ControlCodes = new Regex(@"\x1b\[[0-9;?]*[A-Za-z]", RegexOptions.Compiled);

        /// <summary>
        /// Things rclone reports about folders rather than files, which nobody means by "what
        /// changed": a folder is only ever made or removed because of the files in it.
        /// </summary>
        private static readonly string[] AboutFolders =
        {
            "Removing directory", "Made directory", "Set directory modification time",
            "Created directory", "Removing empty directory", "Server side directory move",
            "Skipped set directory modification time", "Skipped remove directory",
            "Skipped make directory"
        };

        /// <param name="log">What rclone wrote while it ran.</param>
        /// <param name="wasMove">
        /// Whether the run moved files rather than copying them. A move that the storage cannot
        /// do in one step is a copy followed by a delete, and rclone says exactly that: without
        /// knowing the run's kind, such a file would be read as one whose old version was set
        /// aside, which is a different and more alarming thing.
        /// </param>
        public static IReadOnlyList<SyncChange> Parse(string log, bool wasMove = false)
        {
            if (string.IsNullOrWhiteSpace(log))
            {
                return Array.Empty<SyncChange>();
            }

            // One entry per file: a replaced file is reported twice, once as the old version
            // going aside and once as the new one arriving, and that is one change to a reader.
            var byPath = new Dictionary<string, HashSet<SyncChangeKind>>(StringComparer.Ordinal);

            foreach (var raw in log.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var match = Line.Match(ControlCodes.Replace(raw, string.Empty).Trim());
                if (!match.Success)
                {
                    continue;
                }

                var path = match.Groups["path"].Value.Trim();
                var action = match.Groups["action"].Value.Trim();

                if (path.Length == 0 || AboutFolders.Any(f => action.StartsWith(f, StringComparison.Ordinal)))
                {
                    continue;
                }

                if (!Recognise(action, out var kind))
                {
                    continue;
                }

                if (!byPath.TryGetValue(path, out var kinds))
                {
                    kinds = new HashSet<SyncChangeKind>();
                    byPath[path] = kinds;
                }

                kinds.Add(kind);
            }

            return byPath
                .Select(entry => new SyncChange(Settle(entry.Value, wasMove), entry.Key))
                .OrderBy(change => change.Kind)
                .ThenBy(change => change.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// What one of rclone's lines says happened, or false for the many that say nothing
        /// about a file's fate: checksums, timings, and the files it looked at and left alone.
        /// </summary>
        private static bool Recognise(string action, out SyncChangeKind kind)
        {
            kind = SyncChangeKind.Added;

            // "Copied (new)" is also what the new version of a replaced file gets, because from
            // rclone's side the old one has already been moved out of the way by then. Which of
            // the two it was is settled below, from everything said about that path.
            if (action.StartsWith("Copied (new)", StringComparison.Ordinal) ||
                action.StartsWith("Copied (server-side copy)", StringComparison.Ordinal) ||
                action.StartsWith("Skipped copy as --dry-run", StringComparison.Ordinal))
            {
                kind = SyncChangeKind.Added;
                return true;
            }

            // Said when no folder of kept files is in use, so the old version is simply gone.
            // A run that only corrects a file's date says "Updated modification time" instead,
            // and is deliberately not listed: the file itself did not change.
            if (action.StartsWith("Copied (replaced existing)", StringComparison.Ordinal))
            {
                kind = SyncChangeKind.Replaced;
                return true;
            }

            // Said of a file removed from the destination while a folder of kept files is in
            // use. A file whose *new version* arrived is never reported this way, even though
            // its old version is set aside too: that one shows only the move out of the way.
            if (action.StartsWith("Moved into backup dir", StringComparison.Ordinal))
            {
                kind = SyncChangeKind.SetAside;
                return true;
            }

            if (action.StartsWith("Moved", StringComparison.Ordinal))
            {
                kind = SyncChangeKind.Moved;
                return true;
            }

            if (action.StartsWith("Deleted", StringComparison.Ordinal) ||
                action.StartsWith("Skipped delete as --dry-run", StringComparison.Ordinal))
            {
                kind = SyncChangeKind.Deleted;
                return true;
            }

            if (action.StartsWith("Destination is newer than source", StringComparison.Ordinal))
            {
                kind = SyncChangeKind.KeptNewer;
                return true;
            }

            return false;
        }

        /// <summary>
        /// The one thing that happened to a file, out of everything rclone said about it.
        ///
        /// Several lines can name the same file, and the combination is what carries the
        /// meaning. A file that was moved out of the way and then arrived again was replaced,
        /// its old version kept. A file that was moved out of the way and never came back was
        /// removed, its old version kept. Only the first of those two is reported by rclone as
        /// having gone into the folder of kept files, which is why the arrival matters more
        /// here than the wording of the move.
        /// </summary>
        private static SyncChangeKind Settle(ICollection<SyncChangeKind> kinds, bool wasMove)
        {
            var arrived = kinds.Contains(SyncChangeKind.Added);
            var wasThere = kinds.Contains(SyncChangeKind.SetAside) ||
                           kinds.Contains(SyncChangeKind.Moved) ||
                           kinds.Contains(SyncChangeKind.Deleted);

            if (kinds.Contains(SyncChangeKind.Replaced))
            {
                return SyncChangeKind.Replaced;
            }

            if (arrived)
            {
                // In a move, the copy and the delete are the two halves of moving one file, not
                // a replacement. In every other kind of run, a file that was there before and
                // is there again now was replaced.
                return wasThere
                    ? (wasMove ? SyncChangeKind.Moved : SyncChangeKind.Replaced)
                    : SyncChangeKind.Added;
            }

            if (kinds.Contains(SyncChangeKind.SetAside))
            {
                return SyncChangeKind.SetAside;
            }

            if (kinds.Contains(SyncChangeKind.Deleted))
            {
                return SyncChangeKind.Deleted;
            }

            return kinds.Contains(SyncChangeKind.Moved)
                ? SyncChangeKind.Moved
                : SyncChangeKind.KeptNewer;
        }

        /// <summary>What a group of these is called where it heads a list.</summary>
        public static string Describe(SyncChangeKind kind) => LocalizationManager.Instance[kind switch
        {
            SyncChangeKind.Added => "ChangeAdded",
            SyncChangeKind.Replaced => "ChangeReplaced",
            SyncChangeKind.Deleted => "ChangeDeleted",
            SyncChangeKind.SetAside => "ChangeSetAside",
            SyncChangeKind.Moved => "ChangeMoved",
            _ => "ChangeKeptNewer"
        }];

        /// <summary>
        /// One line naming what a run did: "4 added, 1 replaced, 2 removed". Empty when there
        /// was nothing, which is worth saying in its own words rather than as an empty line.
        ///
        /// The phrases are written to follow a number, which is a separate wording from the
        /// headings above: languages that inflect a noun after a count need both.
        /// </summary>
        public static string Summarise(IReadOnlyList<SyncChange> changes)
        {
            if (changes == null || changes.Count == 0)
            {
                return string.Empty;
            }

            var parts = changes
                .GroupBy(change => change.Kind)
                .OrderBy(group => group.Key)
                .Select(group => string.Format(
                    LocalizationManager.Instance[group.Key switch
                    {
                        SyncChangeKind.Added => "ChangeCountAdded",
                        SyncChangeKind.Replaced => "ChangeCountReplaced",
                        SyncChangeKind.Deleted => "ChangeCountDeleted",
                        SyncChangeKind.SetAside => "ChangeCountSetAside",
                        SyncChangeKind.Moved => "ChangeCountMoved",
                        _ => "ChangeCountKeptNewer"
                    }],
                    group.Count()));

            return string.Join(", ", parts);
        }
    }
}
