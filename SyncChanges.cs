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
        public SyncChange(SyncChangeKind kind, string path, string? label = null)
        {
            Kind = kind;
            Path = path;
            Label = label;
        }

        public SyncChangeKind Kind { get; }

        public string Path { get; }

        /// <summary>
        /// A heading of its own, where the kind alone does not say enough: in a two way sync,
        /// which side a file is added to or deleted from. Null to head it by its kind.
        /// </summary>
        public string? Label { get; }
    }

    /// <summary>What a sync would do, worked out by a trial run that changes nothing.</summary>
    public sealed class SyncPreview
    {
        public IReadOnlyList<SyncChange> Changes { get; init; } = Array.Empty<SyncChange>();

        /// <summary>Files rclone could not read or compare, so cannot say what would happen to.</summary>
        public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();

        /// <summary>Everything rclone wrote during the trial run.</summary>
        public string Log { get; init; } = string.Empty;

        /// <summary>
        /// rclone would move the whole folder in one step, which it can do within one drive or
        /// account, and so lists no files: the list is empty without nothing happening.
        /// </summary>
        public bool WholeFolderMove { get; init; }

        /// <summary>Files that would go from where they are now, kept or not.</summary>
        public int Removals => Changes.Count(c => c.Kind is SyncChangeKind.Deleted or SyncChangeKind.SetAside);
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
        // runs to the last ": " that is followed by one of the things rclone says happened to a
        // file. Names in cloud storage may hold colons themselves, "notes: May.txt", and the path
        // used to end at the first one, so such a file's line was not read at all: its deletion
        // was missing from the list of deleted files and from what a run said it did.
        private static readonly Regex Line = new Regex(
            @"^(?:\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2}(?:\.\d+)?\s+)?(?<level>[A-Z]+)\s*:\s*(?<path>.+):\s*(?<action>(?:Copied|Moved|Deleted|Skipped|Destination is newer|Updated|Removing|Made directory|Set directory|Created directory|Server side).*)$",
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
                var cleaned = ControlCodes.Replace(raw, string.Empty).Trim();

                // A line of rsync's, one per file it acted on, which no line of rclone's looks like.
                if (RecogniseRsync(cleaned, wasMove, out var rsyncPath, out var rsyncKind))
                {
                    if (rsyncPath.Length > 0)
                    {
                        if (!byPath.TryGetValue(rsyncPath, out var rsyncKinds))
                        {
                            rsyncKinds = new HashSet<SyncChangeKind>();
                            byPath[rsyncPath] = rsyncKinds;
                        }

                        rsyncKinds.Add(rsyncKind);
                    }

                    continue;
                }

                var match = Line.Match(cleaned);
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

        // rsync's line for each thing it acts on, ">f+++++++++ name" or "*deleting   name". The
        // second letter says what it is: f a file, d a folder, L a link, D or S a special file.
        private static readonly Regex RsyncLine = new Regex(
            @"^(?:(?<code>[<>ch.][fdLDS][^\s]{9})|(?<deleting>\*deleting))\s+(?<path>.+)$",
            RegexOptions.Compiled);

        /// <summary>
        /// Whether a line is one of rsync's, and if so what it says happened to which file. A
        /// line about a folder, or about a file whose contents did not change, is rsync's but
        /// names no change: true, with an empty path.
        /// </summary>
        private static bool RecogniseRsync(string line, bool wasMove, out string path, out SyncChangeKind kind)
        {
            path = string.Empty;
            kind = SyncChangeKind.Added;

            var match = RsyncLine.Match(line);
            if (!match.Success)
            {
                return false;
            }

            var name = match.Groups["path"].Value.Trim();

            // A link is named "link -> target".
            var arrow = name.IndexOf(" -> ", StringComparison.Ordinal);
            if (arrow > 0)
            {
                name = name.Substring(0, arrow);
            }

            if (match.Groups["deleting"].Success)
            {
                if (!name.EndsWith("/", StringComparison.Ordinal))
                {
                    path = name;
                    kind = SyncChangeKind.Deleted;
                }

                return true;
            }

            var code = match.Groups["code"].Value;
            var what = code[1];

            // Folders, files whose only change is their date or attributes, and hard links are
            // not what anyone means by a change.
            if (what == 'd' || code[0] == '.' || code[0] == 'h')
            {
                return true;
            }

            var isNew = code.Substring(2).All(c => c == '+');
            path = name;
            kind = wasMove ? SyncChangeKind.Moved : isNew ? SyncChangeKind.Added : SyncChangeKind.Replaced;
            return true;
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

        /// <summary>
        /// What a group of these is called where it heads a list: what happened, or with
        /// <paramref name="preview"/>, what would.
        /// </summary>
        public static string Describe(SyncChangeKind kind, bool preview = false) => LocalizationManager.Instance[kind switch
        {
            SyncChangeKind.Added => preview ? "PreviewAdded" : "ChangeAdded",
            SyncChangeKind.Replaced => preview ? "PreviewReplaced" : "ChangeReplaced",
            SyncChangeKind.Deleted => preview ? "PreviewDeleted" : "ChangeDeleted",
            SyncChangeKind.SetAside => preview ? "PreviewSetAside" : "ChangeSetAside",
            SyncChangeKind.Moved => preview ? "PreviewMoved" : "ChangeMoved",
            _ => "ChangeKeptNewer"
        }];

        /// <summary>
        /// What a copy, mirror or move would do, from the list rclone writes during a trial run:
        /// one line per file, "+ path" for a file only at the source, "* path" for one that
        /// differs, "- path" for one only at the destination, "= path" for one that matches,
        /// "! path" for one it could not read. That list says which files would be replaced,
        /// which what rclone prints during a trial run does not: a new file and a changed one
        /// are both just "Skipped copy" there.
        /// </summary>
        public static SyncPreview FromReport(
            IEnumerable<string> lines, DriveSync.Infrastructure.Services.SyncType mode, bool keepingReplaced, string log)
        {
            var changes = new List<SyncChange>();
            var problems = new List<string>();
            var isMove = mode == DriveSync.Infrastructure.Services.SyncType.Move;
            var isMirror = mode == DriveSync.Infrastructure.Services.SyncType.Mirror;

            foreach (var line in lines ?? Array.Empty<string>())
            {
                if (line == null || line.Length < 3 || line[1] != ' ')
                {
                    continue;
                }

                var path = line.Substring(2).TrimEnd('\r');

                switch (line[0])
                {
                    case '+':
                        changes.Add(new SyncChange(isMove ? SyncChangeKind.Moved : SyncChangeKind.Added, path));
                        break;

                    case '*':
                        changes.Add(new SyncChange(SyncChangeKind.Replaced, path));
                        break;

                    // Only at the destination: a mirror removes it; a copy or a move leaves it be.
                    case '-' when isMirror:
                        changes.Add(new SyncChange(keepingReplaced ? SyncChangeKind.SetAside : SyncChangeKind.Deleted, path));
                        break;

                    // Already at the destination: a move still takes it away from the source.
                    case '=' when isMove:
                        changes.Add(new SyncChange(SyncChangeKind.Moved, path));
                        break;

                    case '!':
                        problems.Add(path);
                        break;
                }
            }

            return new SyncPreview
            {
                Changes = Ordered(changes),
                Problems = problems,
                Log = log ?? string.Empty,
                WholeFolderMove = isMove && changes.Count == 0 &&
                                  (log ?? string.Empty).IndexOf("server-side directory move", StringComparison.OrdinalIgnoreCase) >= 0
            };
        }

        private static readonly Regex TwoWayHeading = new Regex(
            @"-\s+Path(?<from>[12])\s+(?<what>Do queued copies to|Resync is copying files to)\s+-\s+Path(?<to>[12])\s*$",
            RegexOptions.Compiled);

        private static readonly Regex TwoWayDetected = new Regex(
            @"-\s+Path(?<side>[12])\s+(?<what>File is new|File changed.*?|File was deleted)\s+-\s+(?<path>.+)$",
            RegexOptions.Compiled);

        private static readonly Regex TwoWayConflict = new Regex(
            @"-\s+WARNING\s+New or changed in both paths\s+-\s+(?<path>.+)$",
            RegexOptions.Compiled);

        private static readonly Regex TwoWayHeld = new Regex(
            @"^(?:[A-Z]+\s*:\s*)?(?<path>.+?): Skipped (?<what>copy|delete) as --dry-run",
            RegexOptions.Compiled);

        private static readonly Regex Stamp = new Regex(@"^\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2}\s+", RegexOptions.Compiled);

        /// <summary>
        /// What a two way sync would do, read from what rclone says during a trial run, since it
        /// writes no list for one. It announces which side its copies and deletions go to before
        /// it names them, "Do queued copies to Path2", so each file is told by that heading which
        /// side it lands on. Path1 is the source, Path2 the destination.
        /// </summary>
        /// <param name="keptAtSource">Whether what goes from the source is kept, rather than deleted.</param>
        /// <param name="keptAtTarget">The same for the destination.</param>
        public static SyncPreview FromTwoWayLog(string log, bool keptAtSource, bool keptAtTarget)
        {
            var changes = new List<SyncChange>();
            var changedOn = new Dictionary<string, bool>(StringComparer.Ordinal);
            var conflicts = new HashSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            string? side = null;
            var firstRun = false;

            foreach (var raw in (log ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = Stamp.Replace(ControlCodes.Replace(raw, string.Empty).Trim(), string.Empty);

                var heading = TwoWayHeading.Match(line);
                if (heading.Success)
                {
                    side = heading.Groups["to"].Value;
                    firstRun |= heading.Groups["what"].Value.StartsWith("Resync", StringComparison.Ordinal);
                    continue;
                }

                var conflict = TwoWayConflict.Match(line);
                if (conflict.Success)
                {
                    var path = conflict.Groups["path"].Value.Trim();
                    if (conflicts.Add(path))
                    {
                        changes.Add(new SyncChange(SyncChangeKind.Replaced, path, LocalizationManager.Instance["PreviewConflict"]));
                    }

                    continue;
                }

                var detected = TwoWayDetected.Match(line);
                if (detected.Success)
                {
                    // Which side it changed on, to tell a file sent across because it is new
                    // from one sent across because it changed.
                    var what = detected.Groups["what"].Value;
                    changedOn[detected.Groups["side"].Value + "|" + detected.Groups["path"].Value.Trim()] =
                        what.StartsWith("File changed", StringComparison.Ordinal);
                    continue;
                }

                var held = TwoWayHeld.Match(line);
                if (!held.Success || side == null)
                {
                    continue;
                }

                var file = held.Groups["path"].Value.Trim();
                if (conflicts.Contains(file) || !seen.Add(side + "|" + file))
                {
                    continue;
                }

                var toTarget = side == "2";
                if (held.Groups["what"].Value == "delete")
                {
                    changes.Add((toTarget ? keptAtTarget : keptAtSource)
                        ? new SyncChange(SyncChangeKind.SetAside, file, LocalizationManager.Instance[toTarget ? "PreviewSetAsideAtTarget" : "PreviewSetAsideAtSource"])
                        : new SyncChange(SyncChangeKind.Deleted, file, LocalizationManager.Instance[toTarget ? "PreviewDeletedFromTarget" : "PreviewDeletedFromSource"]));
                }
                else if (firstRun)
                {
                    // The first run makes the two sides match and says nothing about why each
                    // file goes across, new or newer.
                    changes.Add(new SyncChange(SyncChangeKind.Added, file, LocalizationManager.Instance[toTarget ? "PreviewCopiedToTarget" : "PreviewCopiedToSource"]));
                }
                else
                {
                    var from = toTarget ? "1" : "2";
                    var changed = changedOn.TryGetValue(from + "|" + file, out var wasChanged) && wasChanged;
                    changes.Add(changed
                        ? new SyncChange(SyncChangeKind.Replaced, file, LocalizationManager.Instance[toTarget ? "PreviewUpdatedAtTarget" : "PreviewUpdatedAtSource"])
                        : new SyncChange(SyncChangeKind.Added, file, LocalizationManager.Instance[toTarget ? "PreviewAddedToTarget" : "PreviewAddedToSource"]));
                }
            }

            return new SyncPreview { Changes = Ordered(changes), Log = log ?? string.Empty };
        }

        /// <summary>One file a two way sync removed: on which side, "1" the source and "2" the destination, and whether it was kept.</summary>
        public readonly record struct TwoWayRemoval(string Side, string Path, bool Kept);

        /// <summary>
        /// What a two way sync that really ran removed, read from what it said. It announces the
        /// side before acting on it, "Do queued copies to Path2", exactly as in a trial run, and
        /// then says "Deleted" of each file it removes there, or "Moved into backup dir" of one it
        /// kept. A file named before any such heading cannot be placed and is left out.
        /// </summary>
        public static IReadOnlyList<TwoWayRemoval> RemovalsFromTwoWayLog(string log)
        {
            var removals = new List<TwoWayRemoval>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            string? side = null;

            foreach (var raw in (log ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var cleaned = ControlCodes.Replace(raw, string.Empty).Trim();

                var heading = TwoWayHeading.Match(Stamp.Replace(cleaned, string.Empty));
                if (heading.Success)
                {
                    side = heading.Groups["to"].Value;
                    continue;
                }

                var match = Line.Match(cleaned);
                if (side == null || !match.Success)
                {
                    continue;
                }

                var path = match.Groups["path"].Value.Trim();
                var action = match.Groups["action"].Value.Trim();
                var kept = action.StartsWith("Moved into backup dir", StringComparison.Ordinal);

                if (path.Length == 0 || (!kept && !action.StartsWith("Deleted", StringComparison.Ordinal)))
                {
                    continue;
                }

                if (seen.Add(side + "|" + path))
                {
                    removals.Add(new TwoWayRemoval(side, path, kept));
                }
            }

            return removals;
        }

        /// <summary>In the order of the kinds, then by heading, then by path.</summary>
        private static IReadOnlyList<SyncChange> Ordered(IEnumerable<SyncChange> changes) =>
            changes
                .OrderBy(change => change.Kind)
                .ThenBy(change => change.Label ?? string.Empty, StringComparer.CurrentCulture)
                .ThenBy(change => change.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();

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
