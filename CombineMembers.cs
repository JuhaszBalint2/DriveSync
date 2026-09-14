using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// The parts a combined location is made of.
    ///
    /// rclone keeps them as a single line of "folder=remote:" entries, and it refuses to open
    /// the combined location at all while any one of those remotes is missing: every
    /// operation on it fails, including the harmless question of how much room it has. The
    /// failure it reports names a missing section of a config file, which means nothing to
    /// the person who owns the storage.
    ///
    /// Reading that line is therefore how the application can tell someone which part has
    /// gone, and writing it back without that part is how the application can put it right
    /// for them, instead of leaving them with a location that simply does not work.
    /// </summary>
    public static class CombineMembers
    {
        /// <summary>
        /// The entries of a stored list, each of the form "folder=remote:". An entry is
        /// quoted when either side of it contains a space, and the quotes are dropped here.
        /// </summary>
        public static IEnumerable<string> Split(string upstreams)
        {
            if (string.IsNullOrWhiteSpace(upstreams))
            {
                yield break;
            }

            var current = new StringBuilder();
            var quoted = false;

            foreach (var character in upstreams)
            {
                if (character == '"')
                {
                    quoted = !quoted;
                    continue;
                }

                if (character == ' ' && !quoted)
                {
                    if (current.Length > 0)
                    {
                        yield return current.ToString();
                        current.Clear();
                    }
                    continue;
                }

                current.Append(character);
            }

            if (current.Length > 0)
            {
                yield return current.ToString();
            }
        }

        /// <summary>The location an entry points at, with its folder label and path removed.</summary>
        public static string TargetOf(string entry)
        {
            if (string.IsNullOrEmpty(entry))
            {
                return string.Empty;
            }

            var separator = entry.IndexOf('=');
            var target = separator >= 0 ? entry.Substring(separator + 1) : entry;

            var colon = target.IndexOf(':');
            if (colon >= 0)
            {
                target = target.Substring(0, colon);
            }

            return target.Trim();
        }

        /// <summary>
        /// The parts that point at a location which is no longer configured, in the order
        /// they are listed and without repeats.
        /// </summary>
        public static IReadOnlyList<string> Missing(string upstreams, ISet<string> configured)
        {
            if (string.IsNullOrWhiteSpace(upstreams) || configured == null)
            {
                return Array.Empty<string>();
            }

            var missing = new List<string>();

            foreach (var entry in Split(upstreams))
            {
                var target = TargetOf(entry);

                if (target.Length == 0 || configured.Contains(target))
                {
                    continue;
                }

                if (!missing.Contains(target, StringComparer.OrdinalIgnoreCase))
                {
                    missing.Add(target);
                }
            }

            return missing;
        }

        /// <summary>
        /// The same list with the named parts taken out, ready to be stored again. Entries
        /// containing a space are quoted on the way back, the way rclone wrote them.
        /// </summary>
        public static string Without(string upstreams, IReadOnlyCollection<string> targets)
        {
            if (string.IsNullOrWhiteSpace(upstreams) || targets == null || targets.Count == 0)
            {
                return upstreams ?? string.Empty;
            }

            var kept = Split(upstreams)
                .Where(entry => !targets.Contains(TargetOf(entry), StringComparer.OrdinalIgnoreCase))
                .Select(entry => entry.Contains(' ') ? "\"" + entry + "\"" : entry);

            return string.Join(" ", kept);
        }
    }
}
