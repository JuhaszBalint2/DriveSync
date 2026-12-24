using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DriveSync.WPF.Services
{
    /// <summary>How a speed limit is given to rclone for one transfer.</summary>
    public enum LimitForm
    {
        /// <summary>
        /// Upload and download apart, "1M:2M", as cloud storage takes them. A limit on one direction
        /// alone applies to HTTP only; with both limited, rclone also holds everything else the
        /// process moves to the higher of the two.
        /// </summary>
        Split,

        /// <summary>One rate for everything the transfer moves: other network storage.</summary>
        Total,

        /// <summary>No limit: a copy between disks in this computer uses no connection at all.</summary>
        None
    }

    /// <summary>The form of limit a transfer takes, and for a single rate, which way the data goes.</summary>
    /// <param name="Upload">True to use the upload limit, false the download limit, null the lower of the two.</param>
    public readonly record struct BandwidthUse(LimitForm Form, bool? Upload)
    {
        /// <summary>Cloud storage, or anything not known to be otherwise.</summary>
        public static BandwidthUse Network => new(LimitForm.Split, null);

        public static BandwidthUse Unlimited => new(LimitForm.None, null);
    }

    /// <summary>
    /// The speed limits, turned into what rclone is given.
    ///
    /// rclone takes one setting, --bwlimit, that can be a single rate, an upload and a download
    /// rate apart ("1M:off"), or a timetable of either through the day or the week. The
    /// settings offer the common cases as plain choices and keep the timetable for whoever wants
    /// it written out; this is where the two meet.
    /// </summary>
    public static class Bandwidth
    {
        /// <summary>A rate in KiB/s as rclone writes it: "off" for none, megabytes where they divide evenly.</summary>
        public static string Rate(int kib) =>
            kib <= 0 ? "off"
            : kib % 1024 == 0 ? (kib / 1024).ToString(CultureInfo.InvariantCulture) + "M"
            : kib.ToString(CultureInfo.InvariantCulture) + "k";

        /// <summary>Upload and download rates together, written once when they are the same.</summary>
        public static string Pair(int uploadKib, int downloadKib) =>
            Math.Max(0, uploadKib) == Math.Max(0, downloadKib)
                ? Rate(uploadKib)
                : Rate(uploadKib) + ":" + Rate(downloadKib);

        private static int Cap(int current, int cap) => current <= 0 ? cap : Math.Min(current, cap);

        /// <summary>
        /// Upload and download limits in KiB/s as rclone is given them for one transfer: as a pair
        /// for cloud storage, each direction to its own limit; one rate for other network storage,
        /// which a pair limited in one direction only would not reach; or none at all between
        /// disks in this computer. That last is what keeps such a copy at full speed: rclone holds
        /// every transfer to a single rate, and to the higher of a pair when both are limited.
        /// </summary>
        public static string Format(int uploadKiB, int downloadKiB, BandwidthUse use)
        {
            uploadKiB = Math.Max(0, uploadKiB);
            downloadKiB = Math.Max(0, downloadKiB);

            switch (use.Form)
            {
                case LimitForm.None:
                    return "off";

                case LimitForm.Total:
                    var one = use.Upload == true ? uploadKiB
                        : use.Upload == false ? downloadKiB
                        : uploadKiB <= 0 ? downloadKiB
                        : downloadKiB <= 0 ? uploadKiB
                        : Math.Min(uploadKiB, downloadKiB);
                    return Rate(one);

                default:
                    return uploadKiB <= 0 && downloadKiB <= 0 ? "off" : Rate(uploadKiB) + ":" + Rate(downloadKiB);
            }
        }

        /// <summary>
        /// What --bwlimit a transfer starts with, or null for none: the limit of this moment, in
        /// the form the transfer takes. From there the coordinator keeps it to its share and
        /// follows the hours, the connection and the settings as they change.
        /// </summary>
        public static string? StartingArgument(AppSettings? settings, BandwidthUse use)
        {
            if (settings == null || use.Form == LimitForm.None)
            {
                return null;
            }

            var (upload, download, _) = LimitsNow(settings, DateTime.Now, SafeMetered(), away: false);
            return upload <= 0 && download <= 0 ? null : Format(upload, download, use);
        }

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

        /// <summary>The limits that apply on a metered connection, or the usual ones if none is set for it.</summary>
        private static (int Upload, int Download, bool Metered) Limits(AppSettings settings, bool? metered)
        {
            var upload = Math.Max(0, settings.BandwidthUploadKiB);
            var download = Math.Max(0, settings.BandwidthDownloadKiB);

            if (settings.BandwidthMeteredKiB > 0 && (metered ?? NetworkCost.IsMetered()))
            {
                return (Cap(upload, settings.BandwidthMeteredKiB), Cap(download, settings.BandwidthMeteredKiB), true);
            }

            return (upload, download, false);
        }

        /// <summary>
        /// What --bwlimit is given, or null for no limit at all. A timetable written out by hand
        /// replaces every other choice. On a metered connection its own limit applies all day,
        /// hours or not, since the connection costs the same at any hour.
        /// </summary>
        /// <param name="metered">Whether the connection is metered, when already known; asked of Windows otherwise.</param>
        public static string? ArgumentFor(AppSettings? settings, bool? metered = null)
        {
            if (settings == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(settings.BandwidthSchedule))
            {
                return settings.BandwidthSchedule.Trim();
            }

            var (upload, download, isMetered) = Limits(settings, metered);

            if (upload <= 0 && download <= 0)
            {
                return null;
            }

            var pair = Pair(upload, download);

            if (isMetered || !settings.BandwidthOnlyBetween ||
                !TryMinutes(settings.BandwidthFrom, out var from) ||
                !TryMinutes(settings.BandwidthTo, out var to) ||
                from == to)
            {
                return pair;
            }

            // In the order of the day, so a window across midnight reads the way rclone expects:
            // full speed from the morning, limited again from the evening.
            return from < to
                ? $"{settings.BandwidthFrom},{pair} {settings.BandwidthTo},off"
                : $"{settings.BandwidthTo},off {settings.BandwidthFrom},{pair}";
        }

        /// <summary>
        /// The single rate the settings call for at this moment, which is what a sync already
        /// running can be switched back to: rclone changes a running transfer to one rate, never
        /// to a timetable.
        /// </summary>
        public static string CurrentRate(AppSettings? settings, DateTime now, bool? metered = null)
        {
            var argument = ArgumentFor(settings, metered);
            return string.IsNullOrWhiteSpace(argument) ? "off" : RateInTimetable(argument, now) ?? "off";
        }

        /// <summary>
        /// The upload and download limits in force at a moment, in KiB/s, 0 for none: from the
        /// settings, the hours and the timetable, the metered limit on a metered connection, and
        /// full speed while nobody is using the computer when that is asked for. A metered
        /// connection keeps its limit even then: what it costs does not depend on who is watching.
        /// </summary>
        public static (int UploadKiB, int DownloadKiB, bool FullBecauseAway) LimitsNow(
            AppSettings? settings, DateTime now, bool metered, bool away)
        {
            if (settings == null)
            {
                return (0, 0, false);
            }

            var rate = CurrentRate(settings, now, metered);
            var limited = TryParseRate(rate, out var upload, out var download) && (upload > 0 || download > 0);

            if (limited && away && !metered && settings.BandwidthFullWhenAway)
            {
                return (0, 0, true);
            }

            return limited ? (upload, download, false) : (0, 0, false);
        }

        private static readonly Regex Size = new Regex(
            @"^(?<number>\d+(?:\.\d+)?)\s*(?<unit>[bBkKmMgGtT]?)i?[bB]?$",
            RegexOptions.CultureInvariant);

        /// <summary>
        /// Reads a rate as rclone writes it, "off", "512k", "1.5M", "10Mi" or an upload and a
        /// download apart as "1M:off", into KiB/s, 0 for no limit. A bare number is KiB/s, as rclone
        /// takes it.
        /// </summary>
        public static bool TryParseRate(string? rate, out int uploadKiB, out int downloadKiB)
        {
            uploadKiB = 0;
            downloadKiB = 0;

            if (string.IsNullOrWhiteSpace(rate))
            {
                return false;
            }

            var parts = rate.Trim().Split(':');
            if (parts.Length > 2 || !TryParseOne(parts[0], out uploadKiB))
            {
                return false;
            }

            if (parts.Length == 1)
            {
                downloadKiB = uploadKiB;
                return true;
            }

            return TryParseOne(parts[1], out downloadKiB);
        }

        private static bool TryParseOne(string text, out int kib)
        {
            kib = 0;
            text = text.Trim();

            if (string.Equals(text, "off", StringComparison.OrdinalIgnoreCase) || text == "0")
            {
                return true;
            }

            var match = Size.Match(text);
            if (!match.Success ||
                !double.TryParse(match.Groups["number"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                return false;
            }

            var inKib = char.ToLowerInvariant(match.Groups["unit"].Value.FirstOrDefault('k')) switch
            {
                'b' => number / 1024,
                'm' => number * 1024,
                'g' => number * 1024 * 1024,
                't' => number * 1024 * 1024 * 1024,
                _ => number
            };

            // A rate too small to show as a whole KiB/s is still a limit, not none.
            kib = inKib <= 0 ? 0 : (int)Math.Max(1, Math.Min(int.MaxValue, Math.Round(inKib)));
            return true;
        }

        private static readonly Regex Entry = new Regex(
            @"^(?:(?<day>Mon|Tue|Wed|Thu|Fri|Sat|Sun)[a-z]*-)?(?<time>\d{1,2}:\d{2}),(?<rate>\S+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// The rate a --bwlimit value gives at a moment: itself if it is a single rate, or the
        /// entry of the timetable most recently begun, counting back across midnight and across
        /// the week. Null for a value that cannot be read.
        /// </summary>
        public static string? RateInTimetable(string value, DateTime now)
        {
            var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 1 && !parts[0].Contains(','))
            {
                return parts[0];
            }

            var entries = new List<(int MinuteOfWeek, string Rate)>();

            foreach (var part in parts)
            {
                var match = Entry.Match(part);
                if (!match.Success || !TryMinutes(match.Groups["time"].Value, out var minutes))
                {
                    return null;
                }

                var rate = match.Groups["rate"].Value;

                if (match.Groups["day"].Success)
                {
                    entries.Add((DayIndex(match.Groups["day"].Value) * 1440 + minutes, rate));
                }
                else
                {
                    // Every day of the week.
                    for (var day = 0; day < 7; day++)
                    {
                        entries.Add((day * 1440 + minutes, rate));
                    }
                }
            }

            if (entries.Count == 0)
            {
                return null;
            }

            var nowMinute = DayIndex(now.DayOfWeek) * 1440 + now.Hour * 60 + now.Minute;
            var begun = entries.Where(e => e.MinuteOfWeek <= nowMinute).ToList();

            // Before the first entry of the week: the last one of the week before still holds.
            return (begun.Count > 0 ? begun.OrderBy(e => e.MinuteOfWeek).Last() : entries.OrderBy(e => e.MinuteOfWeek).Last()).Rate;
        }

        private static int DayIndex(DayOfWeek day) => ((int)day + 6) % 7;

        private static int DayIndex(string day) => day.Substring(0, 3).ToLowerInvariant() switch
        {
            "mon" => 0,
            "tue" => 1,
            "wed" => 2,
            "thu" => 3,
            "fri" => 4,
            "sat" => 5,
            _ => 6
        };

        public static bool TryMinutes(string? text, out int minutes)
        {
            minutes = 0;
            var match = Regex.Match(text ?? string.Empty, @"^(\d{1,2}):(\d{2})$");
            if (!match.Success)
            {
                return false;
            }

            var hours = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var mins = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (hours > 23 || mins > 59)
            {
                return false;
            }

            minutes = hours * 60 + mins;
            return true;
        }

        /// <summary>
        /// Whether rclone accepts a timetable, asked of rclone itself: its notation has more to it
        /// than a check written here would ever match exactly, and a value it refuses stops every
        /// sync before it starts. Null when accepted, or rclone's reason. Accepted when rclone
        /// cannot be asked, so a missing rclone does not block saving the settings.
        /// </summary>
        public static string? CheckWithRclone(string timetable)
        {
            if (string.IsNullOrWhiteSpace(timetable))
            {
                return null;
            }

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = AppSettings.ResolveRcloneExecutable(),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                startInfo.ArgumentList.Add("version");
                startInfo.ArgumentList.Add("--bwlimit");
                startInfo.ArgumentList.Add(timetable.Trim());

                using var process = Process.Start(startInfo);
                if (process == null)
                {
                    return null;
                }

                // Both streams read alongside, so neither can fill up and hold rclone.
                var errors = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEndAsync();

                if (!process.WaitForExit(10000))
                {
                    process.Kill(entireProcessTree: true);
                    return null;
                }

                if (process.ExitCode == 0)
                {
                    return null;
                }

                // Finished with the process, so these complete without waiting on anything.
                Task.WaitAll(new Task[] { errors, output }, 2000);
                var said = errors.IsCompletedSuccessfully ? errors.Result : string.Empty;
                var reason = Regex.Match(said, @"failed: (.+)$", RegexOptions.Multiline);
                return reason.Success ? reason.Groups[1].Value.Trim() : said.Split('\n')[0].Trim();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// The limits on how much one run may do: an amount of data or a length of time, and what
        /// to do on reaching either. Not for a two way sync, which would have to compare
        /// everything again after being cut short, and not for a trial run, which moves nothing.
        /// </summary>
        public static IEnumerable<string> RunLimitArguments(AppSettings? settings)
        {
            if (settings == null)
            {
                yield break;
            }

            var any = false;

            if (settings.MaxTransferGB > 0)
            {
                any = true;
                yield return "--max-transfer";
                yield return settings.MaxTransferGB.ToString(CultureInfo.InvariantCulture) + "G";
            }

            if (settings.MaxDurationMinutes > 0)
            {
                any = true;
                yield return "--max-duration";
                yield return settings.MaxDurationMinutes.ToString(CultureInfo.InvariantCulture) + "m";
            }

            // Means something only beside a limit; rclone stops at once unless told otherwise.
            if (any && string.Equals(settings.CutoffMode, "soft", StringComparison.OrdinalIgnoreCase))
            {
                yield return "--cutoff-mode";
                yield return "soft";
            }
        }

        /// <summary>rclone's exit code for a run stopped at its data limit.</summary>
        public const int ExitMaxTransfer = 8;

        /// <summary>rclone's exit code for a run stopped at its time limit.</summary>
        public const int ExitMaxDuration = 10;

        public static bool StoppedAtLimit(int exitCode) => exitCode == ExitMaxTransfer || exitCode == ExitMaxDuration;
    }
}
