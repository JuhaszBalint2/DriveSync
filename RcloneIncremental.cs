using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// "Keep each run in a new dated folder" for a copy made with rclone, which has no hard links
    /// to make a full snapshot cheap the way rsync does. The first run copies everything into
    /// "Full 2026-12-08 193000". Each later run copies into a folder of its own,
    /// "Changes 2026-12-09 193000", only the files that are new or different from that full copy
    /// (rclone's --compare-dest). After a set number of days a new full copy starts the next round.
    ///
    /// Putting a moment back together takes the full copy and the changes folder of that moment
    /// laid over it. Nothing is deleted or replaced at the destination, ever: every run writes
    /// only into a folder that did not exist before it.
    /// </summary>
    public static class RcloneIncremental
    {
        public const string FullPrefix = "Full ";
        public const string ChangesPrefix = "Changes ";
        public const string StampFormat = "yyyy-MM-dd HHmmss";

        /// <summary>What one run is to do: the new folder it writes into, and the full copy it compares with.</summary>
        public sealed record Plan(string Folder, string? CompareWith)
        {
            public bool IsFull => CompareWith == null;
        }

        /// <summary>When a folder of this scheme was made, read from its name; null for any other folder.</summary>
        public static DateTime? StampOf(string folder, string prefix)
        {
            var name = (folder ?? string.Empty).Trim().TrimEnd('/');
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return null;
            }

            // A second run in the same second gets " (2)" after the stamp.
            var stamp = name.Substring(prefix.Length);
            var bracket = stamp.IndexOf(" (", StringComparison.Ordinal);
            if (bracket > 0)
            {
                stamp = stamp.Substring(0, bracket);
            }

            return DateTime.TryParseExact(stamp, StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)
                ? when
                : null;
        }

        /// <summary>
        /// Decides a run from the folders already at the destination: a full copy when there is none
        /// yet or the last one is at least <paramref name="fullEveryDays"/> old (0: never again);
        /// otherwise the changes since the newest full copy.
        /// </summary>
        public static Plan Decide(IEnumerable<string> existingFolders, DateTime now, int fullEveryDays)
        {
            var names = (existingFolders ?? Array.Empty<string>())
                .Select(f => (f ?? string.Empty).Trim().TrimEnd('/'))
                .Where(f => f.Length > 0)
                .ToList();

            var lastFull = names
                .Select(n => (Name: n, When: StampOf(n, FullPrefix)))
                .Where(x => x.When != null)
                .OrderByDescending(x => x.When)
                .ThenByDescending(x => x.Name, StringComparer.Ordinal)
                .FirstOrDefault();

            var stamp = now.ToString(StampFormat, CultureInfo.InvariantCulture);
            var needFull = lastFull.Name == null ||
                           (fullEveryDays > 0 && now - lastFull.When!.Value >= TimeSpan.FromDays(fullEveryDays));

            var folder = Unique((needFull ? FullPrefix : ChangesPrefix) + stamp, names);
            return new Plan(folder, needFull ? null : lastFull.Name);
        }

        /// <summary>
        /// The full copy a changes folder made at <paramref name="when"/> was compared with: the
        /// newest one made before it. Null when there is none.
        /// </summary>
        public static string? FullFor(IEnumerable<string> folders, DateTime when) =>
            (folders ?? Array.Empty<string>())
                .Select(f => (Name: (f ?? string.Empty).Trim().TrimEnd('/'), When: StampOf(f ?? string.Empty, FullPrefix)))
                .Where(x => x.When != null && x.When <= when)
                .OrderByDescending(x => x.When)
                .ThenByDescending(x => x.Name, StringComparer.Ordinal)
                .Select(x => x.Name)
                .FirstOrDefault();

        /// <summary>A name not yet taken, with " (2)", " (3)" … after it when it is.</summary>
        private static string Unique(string wanted, IReadOnlyCollection<string> taken)
        {
            var name = wanted;
            for (var i = 2; taken.Contains(name, StringComparer.OrdinalIgnoreCase); i++)
            {
                name = wanted + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
            }

            return name;
        }

        /// <summary>Joins a folder onto a path the way rclone writes it.</summary>
        public static string Join(string path, string folder)
        {
            var trimmed = (path ?? string.Empty).Trim().Trim('/');
            return trimmed.Length == 0 ? folder : trimmed + "/" + folder;
        }

        /// <summary>
        /// Decides this run for a destination, by listing what is there. A destination that does not
        /// exist yet holds nothing and gets a full copy; any other failure to list is passed on, so a
        /// run that could not see the destination does not start a needless full copy.
        /// </summary>
        public static async Task<Plan> DecideAsync(
            IRcloneService rcloneService, string targetRemote, string targetPath, DateTime now, int fullEveryDays)
        {
            string[] folders;
            try
            {
                folders = await rcloneService.ListDirectories(targetRemote, targetPath ?? string.Empty);
            }
            catch (Exception ex) when (IsNotFound(ex))
            {
                folders = Array.Empty<string>();
            }

            return Decide(folders, now, fullEveryDays);
        }

        private static bool IsNotFound(Exception ex) =>
            ex.Message.Contains("directory not found", StringComparison.OrdinalIgnoreCase) ||
            ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
            ex.Message.Contains("cannot find", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// What makes rclone leave out files the full copy already has. Folder times are left alone
        /// as well: a folder whose files were all left out is never made, and rclone then fails the
        /// whole run trying to set the time of a folder that is not there (seen with rclone 1.76).
        /// </summary>
        public static IReadOnlyList<string> CompareArguments(string targetRemote, string targetPath, Plan plan) =>
            plan.CompareWith == null
                ? Array.Empty<string>()
                : new[] { "--compare-dest", $"{targetRemote}:{Join(targetPath, plan.CompareWith)}", "--no-update-dir-modtime" };
    }
}
