using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace DriveSync.WPF.Services
{
    /// <summary>One finished run, as the statistics, the home page and the weekly report see it.</summary>
    public sealed class RunRecord
    {
        public const string Succeeded = "Succeeded";
        public const string Failed = "Failed";
        public const string Cancelled = "Cancelled";

        public const string Manual = "Manual";
        public const string Scheduled = "Scheduled";
        public const string Check = "Check";

        public DateTime EndedUtc { get; set; }

        /// <summary>How long it took, in seconds; zero when not known.</summary>
        public double Seconds { get; set; }

        /// <summary><see cref="Manual"/> (a sync or saved job started here), <see cref="Scheduled"/> or <see cref="Check"/>.</summary>
        public string Kind { get; set; } = Manual;

        /// <summary>The schedule's name, for a scheduled run; empty otherwise.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>"location:folder", as rclone names it.</summary>
        public string Source { get; set; } = string.Empty;

        public string Target { get; set; } = string.Empty;

        /// <summary>The mode, by its name in SyncType.</summary>
        public string Mode { get; set; } = string.Empty;

        public string Outcome { get; set; } = Succeeded;

        public long Bytes { get; set; }

        public long Files { get; set; }

        public long Errors { get; set; }

        public long Deleted { get; set; }

        public bool IsSync => !string.Equals(Kind, Check, StringComparison.Ordinal);
    }

    /// <summary>
    /// What rclone said at the end of a run: how much it moved, how many files, how many errors
    /// and how long it took. rclone ends every run with these lines, and where a log holds several
    /// (the progress as it went, then the final count) the last of each is the one that counts.
    /// </summary>
    public static class RunStats
    {
        private static readonly Regex BytesLine = new Regex(
            @"Transferred:\s+([\d.]+)\s*(B|[KMGTPE]i?B|[kKMGTPE])\s*/", RegexOptions.Compiled);

        private static readonly Regex FilesLine = new Regex(
            @"Transferred:\s+(\d+)\s*/\s*\d+\s*,", RegexOptions.Compiled);

        private static readonly Regex ErrorsLine = new Regex(@"Errors:\s+(\d+)", RegexOptions.Compiled);

        private static readonly Regex DeletedLine = new Regex(@"Deleted:\s+(\d+)", RegexOptions.Compiled);

        private static readonly Regex ElapsedLine = new Regex(@"Elapsed time:\s+([0-9dhms.]+)", RegexOptions.Compiled);

        private static readonly Regex Duration = new Regex(
            @"^(?:(\d+)d)?(?:(\d+)h)?(?:(\d+)m)?(?:([\d.]+)s)?$", RegexOptions.Compiled);

        /// <summary>rclone's progress as one line, "2.349 MiB / 2.349 MiB, 100%, 801 KiB/s, ETA 0s", without the word before it.</summary>
        private static readonly Regex ProgressLine = new Regex(
            @"(?m)^\s*([\d.]+)\s*(B|[KMGTPE]i?B)\s*/\s*[\d.]+\s*(?:B|[KMGTPE]i?B),\s*(?:\d+%|-)", RegexOptions.Compiled);

        private static readonly Regex TotalErrorsLine = new Regex(@"Total Errors:\s*(\d+)", RegexOptions.Compiled);

        private static readonly Regex CopiedLine = new Regex(@":\s+(?:Copied \(|Moved \(|Moved$|Copied$)", RegexOptions.Compiled | RegexOptions.Multiline);

        private static readonly Regex DeletedFileLine = new Regex(@":\s+Deleted\s*$", RegexOptions.Compiled | RegexOptions.Multiline);

        private static readonly Regex Stamp = new Regex(@"(?m)^(\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2})", RegexOptions.Compiled);

        /// <summary>
        /// Whether the text holds a count of rclone's at all: its closing figures, its progress on
        /// one line, or DriveSync's own summary of errors at the end.
        /// </summary>
        public static bool HasStats(string? log) =>
            !string.IsNullOrEmpty(log) &&
            (log.Contains("Transferred:", StringComparison.Ordinal) ||
             log.Contains("=== ERROR SUMMARY ===", StringComparison.Ordinal) ||
             ProgressLine.IsMatch(log));

        public static (long Bytes, long Files, long Errors, long Deleted, double Seconds) FromLog(string? log)
        {
            if (string.IsNullOrEmpty(log))
            {
                return (0, 0, 0, 0, 0);
            }

            long bytes = 0, files = 0, errors = 0, deleted = 0;
            double seconds = 0;

            var lastBytes = BytesLine.Matches(log).LastOrDefault();
            if (lastBytes != null)
            {
                bytes = ToBytes(lastBytes.Groups[1].Value, lastBytes.Groups[2].Value);
            }

            var lastFiles = FilesLine.Matches(log).LastOrDefault();
            if (lastFiles != null)
            {
                long.TryParse(lastFiles.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out files);
            }

            var lastErrors = ErrorsLine.Matches(log).LastOrDefault();
            if (lastErrors != null)
            {
                long.TryParse(lastErrors.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out errors);
            }

            var lastDeleted = DeletedLine.Matches(log).LastOrDefault();
            if (lastDeleted != null)
            {
                long.TryParse(lastDeleted.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out deleted);
            }

            var lastElapsed = ElapsedLine.Matches(log).LastOrDefault();
            if (lastElapsed != null)
            {
                seconds = ToSeconds(lastElapsed.Groups[1].Value);
            }

            // Where rclone gave its progress on one line instead, and named each file it copied,
            // moved or deleted: the figures from those, and the time from the first and last
            // moments it wrote down.
            if (lastBytes == null)
            {
                var lastProgress = ProgressLine.Matches(log).LastOrDefault();
                if (lastProgress != null)
                {
                    bytes = ToBytes(lastProgress.Groups[1].Value, lastProgress.Groups[2].Value);
                }
            }

            if (lastErrors == null)
            {
                var total = TotalErrorsLine.Matches(log).LastOrDefault();
                if (total != null)
                {
                    long.TryParse(total.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out errors);
                }
            }

            if (lastFiles == null)
            {
                files = CopiedLine.Matches(log).Count;
            }

            if (lastDeleted == null)
            {
                deleted = DeletedFileLine.Matches(log).Count;
            }

            if (lastElapsed == null)
            {
                var stamps = Stamp.Matches(log);
                if (stamps.Count >= 2 &&
                    DateTime.TryParseExact(stamps[0].Groups[1].Value, "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) &&
                    DateTime.TryParseExact(stamps[stamps.Count - 1].Groups[1].Value, "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last) &&
                    last >= first)
                {
                    seconds = (last - first).TotalSeconds;
                }
            }

            return (bytes, files, errors, deleted, seconds);
        }

        public static long ToBytes(string number, string unit)
        {
            if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                return 0;
            }

            var power = char.ToUpperInvariant(unit.Length > 0 ? unit[0] : 'B') switch
            {
                'K' => 1,
                'M' => 2,
                'G' => 3,
                'T' => 4,
                'P' => 5,
                'E' => 6,
                _ => 0
            };

            // rclone counts in powers of 1024 unless told otherwise, whatever the unit's spelling.
            return (long)Math.Round(value * Math.Pow(1024, power));
        }

        public static double ToSeconds(string text)
        {
            var match = Duration.Match(text.Trim());
            if (!match.Success)
            {
                return 0;
            }

            double Part(int group) =>
                match.Groups[group].Success && double.TryParse(match.Groups[group].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

            return Part(1) * 86400 + Part(2) * 3600 + Part(3) * 60 + Part(4);
        }
    }

    /// <summary>Names for the places runs went to.</summary>
    public static class RunPlaces
    {
        /// <summary>
        /// The place a run wrote to, by name: the location's, or for a folder on this computer
        /// named by its path, the drive's. Told apart without regard to capitals, as rclone does.
        /// </summary>
        public static string TargetName(string target)
        {
            var trimmed = (target ?? string.Empty).Trim();
            if (Regex.IsMatch(trimmed, @"^[A-Za-z]:[\\/]"))
            {
                return trimmed.Substring(0, 2).ToUpperInvariant() + "\\";
            }

            var name = trimmed.Split(':')[0].Trim();
            return name.Length == 0 ? Localization.LocalizationManager.Instance["StatsOtherPlace"] : name;
        }
    }

    /// <summary>
    /// Every run DriveSync has finished, one line each, for the statistics, the home page and the
    /// weekly report. The history on the main screen keeps only the last few, with their logs;
    /// this keeps the figures of all of them, and nothing else.
    ///
    /// The first time it is read, it is filled from the logs earlier versions kept of each run,
    /// so the statistics begin with the runs already made rather than empty.
    /// </summary>
    public static class RunLedger
    {
        private const string MutexName = @"Local\DriveSync.RunLedger";

        /// <summary>Lines kept: years of daily runs, in a few megabytes.</summary>
        private const int KeepLines = 20000;

        internal static string? PathOverride;

        public static string FilePath => PathOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "runs.jsonl");

        private static string LogsFolder => Path.Combine(
            Path.GetDirectoryName(FilePath)!,
            "Logs");

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions();

        /// <summary>Adds a finished run. Never throws: a run is never spoilt by its own record.</summary>
        public static void Record(RunRecord record)
        {
            WithLock(() =>
            {
                FillFromOldLogsIfNew();
                File.AppendAllText(FilePath, JsonSerializer.Serialize(record, Json) + "\n", Encoding.UTF8);
                TrimIfLong();
            });
        }

        /// <summary>
        /// A run of the main screen or a saved job, from what it ended with. The log, when there is
        /// one, gives the figures.
        /// </summary>
        public static void RecordRun(
            string source, string target, string mode, string outcome, string? log, DateTime startedUtc)
        {
            var (bytes, files, errors, deleted, seconds) = RunStats.FromLog(log);

            Record(new RunRecord
            {
                EndedUtc = DateTime.UtcNow,
                Seconds = seconds > 0 ? seconds : Math.Max(0, (DateTime.UtcNow - startedUtc).TotalSeconds),
                Kind = RunRecord.Manual,
                Source = source,
                Target = target,
                Mode = mode,
                Outcome = outcome,
                Bytes = bytes,
                Files = files,
                Errors = errors,
                Deleted = deleted
            });
        }

        /// <summary>
        /// A scheduled run, once it has ended: what it is for from the schedule itself, the figures
        /// from what this run added to the schedule's log, and how it ended from the code it ended
        /// with. A run that did not get as far as rclone (left for a metered connection, or one
        /// whose places could not be reached before starting) has nothing to count and is left out.
        /// </summary>
        public static void RecordScheduled(string taskName, int exitCode, string logPath, long logLengthBefore, DateTime startedUtc)
        {
            try
            {
                var added = string.Empty;
                if (File.Exists(logPath))
                {
                    using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (stream.Length > logLengthBefore)
                    {
                        stream.Seek(logLengthBefore, SeekOrigin.Begin);
                        using var reader = new StreamReader(stream, Encoding.UTF8);
                        added = reader.ReadToEnd();
                    }
                }

                if (!RunStats.HasStats(added) && exitCode == 0)
                {
                    return;
                }

                Dictionary<string, string>? state = null;
                try
                {
                    using var service = new Microsoft.Win32.TaskScheduler.TaskService();
                    var task = service.GetTask(taskName);
                    state = task == null ? null : ScheduledRun.ReadSettings(task);
                }
                catch (Exception)
                {
                    // Recorded with what is known.
                }

                string Value(string key) => state != null && state.TryGetValue(key, out var v) ? v ?? string.Empty : string.Empty;

                var isCheck = Value(ScheduledRun.TaskKey) is ScheduledRun.TaskCheckComplete or ScheduledRun.TaskCheckMatch;
                var (bytes, files, errors, deleted, seconds) = RunStats.FromLog(added);

                Record(new RunRecord
                {
                    EndedUtc = DateTime.UtcNow,
                    Seconds = seconds > 0 ? seconds : Math.Max(0, (DateTime.UtcNow - startedUtc).TotalSeconds),
                    Kind = isCheck ? RunRecord.Check : RunRecord.Scheduled,
                    Name = taskName,
                    Source = Value("source") + ":" + Value("sourcePath"),
                    Target = Value("target") + ":" + Value("targetPath"),
                    Mode = Value("mode"),
                    Outcome = exitCode == 0 ? RunRecord.Succeeded : RunRecord.Failed,
                    Bytes = bytes,
                    Files = files,
                    Errors = errors,
                    Deleted = deleted
                });
            }
            catch (Exception ex)
            {
                Serilog.Log.Debug(ex, "The scheduled run {Task} could not be recorded", taskName);
            }
        }

        /// <summary>All the runs that ended since the given moment, oldest first.</summary>
        public static List<RunRecord> Since(DateTime fromUtc)
        {
            var runs = new List<RunRecord>();

            WithLock(() =>
            {
                FillFromOldLogsIfNew();

                if (!File.Exists(FilePath))
                {
                    return;
                }

                foreach (var line in File.ReadLines(FilePath))
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    try
                    {
                        var run = JsonSerializer.Deserialize<RunRecord>(line, Json);
                        if (run != null && run.EndedUtc >= fromUtc)
                        {
                            runs.Add(run);
                        }
                    }
                    catch (JsonException)
                    {
                        // A line half written when the computer went off; the rest still count.
                    }
                }
            });

            return runs.OrderBy(r => r.EndedUtc).ToList();
        }

        private static void WithLock(Action work)
        {
            try
            {
                using var gate = SharedNames.Mutex(MutexName);
                var held = false;
                try
                {
                    try
                    {
                        held = gate.WaitOne(TimeSpan.FromSeconds(10));
                    }
                    catch (AbandonedMutexException)
                    {
                        held = true;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                    work();
                }
                finally
                {
                    if (held)
                    {
                        gate.ReleaseMutex();
                    }
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Debug(ex, "The record of runs could not be read or written");
            }
        }

        /// <summary>
        /// Keeps the last <see cref="KeepLines"/> runs. Written to a file beside it first and then
        /// put in its place in one step, so a run being recorded meanwhile, or the computer going
        /// off, never leaves it half written.
        /// </summary>
        private static void TrimIfLong()
        {
            var info = new FileInfo(FilePath);
            if (!info.Exists || info.Length < 4 * 1024 * 1024)
            {
                return;
            }

            var lines = File.ReadAllLines(FilePath);
            if (lines.Length <= KeepLines)
            {
                return;
            }

            var fresh = FilePath + ".new";
            File.WriteAllLines(fresh, lines.Skip(lines.Length - KeepLines), Encoding.UTF8);
            File.Move(fresh, FilePath, overwrite: true);
        }

        /// <summary>
        /// The runs earlier versions kept a log of each of, in Logs\Manual and Logs\Scheduled, read
        /// once when there is no record yet. Trial runs are left out, as is anything whose log does
        /// not say how it ended. The logs themselves are only read.
        /// </summary>
        private static void FillFromOldLogsIfNew()
        {
            if (File.Exists(FilePath))
            {
                return;
            }

            var found = new List<RunRecord>();

            foreach (var (folder, kind) in new[] { ("Manual", RunRecord.Manual), ("Scheduled", RunRecord.Scheduled) })
            {
                var directory = Path.Combine(LogsFolder, folder);
                if (!Directory.Exists(directory))
                {
                    continue;
                }

                foreach (var file in Directory.EnumerateFiles(directory, "*.log"))
                {
                    try
                    {
                        var run = FromOldLog(file, kind);
                        if (run != null)
                        {
                            found.Add(run);
                        }
                    }
                    catch (Exception)
                    {
                        // One unreadable log is left out; the others still count.
                    }
                }
            }

            var text = new StringBuilder();
            foreach (var run in found.OrderBy(r => r.EndedUtc))
            {
                text.Append(JsonSerializer.Serialize(run, Json)).Append('\n');
            }

            // Written even when empty, so the logs are read only the once.
            File.WriteAllText(FilePath, text.ToString(), Encoding.UTF8);
        }

        private static readonly Regex StampInName = new Regex(@"(\d{8})_(\d{6})", RegexOptions.Compiled);

        internal static RunRecord? FromOldLog(string file, string kind)
        {
            var log = File.ReadAllText(file);
            if (!RunStats.HasStats(log) || Regex.IsMatch(log, @"^Dry Run:\s*True", RegexOptions.Multiline | RegexOptions.IgnoreCase))
            {
                return null;
            }

            var stamp = StampInName.Matches(Path.GetFileName(file)).LastOrDefault();
            if (stamp == null ||
                !DateTime.TryParseExact(stamp.Groups[1].Value + stamp.Groups[2].Value, "yyyyMMddHHmmss",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var started))
            {
                return null;
            }

            string Header(string name)
            {
                var match = Regex.Match(log, "^" + name + @":\s*(.*)$", RegexOptions.Multiline);
                return match.Success ? match.Groups[1].Value.Trim() : string.Empty;
            }

            var (bytes, files, errors, deleted, seconds) = RunStats.FromLog(log);
            var name = kind == RunRecord.Scheduled
                ? Regex.Match(log, @"^=== Unattended Sync:\s*(.+?)\s*===", RegexOptions.Multiline).Groups[1].Value
                : string.Empty;
            var mode = Regex.Match(Path.GetFileName(file), @"DriveSync_(Mirror|Backup|Move|TwoWay)_").Groups[1].Value;
            if (string.IsNullOrEmpty(mode))
            {
                mode = Header("Operation") switch
                {
                    "sync" => "Mirror",
                    "copy" => "Backup",
                    "move" => "Move",
                    "bisync" => "TwoWay",
                    _ => string.Empty
                };
            }

            return new RunRecord
            {
                EndedUtc = started.ToUniversalTime().AddSeconds(seconds),
                Seconds = seconds,
                Kind = kind,
                Name = name,
                Source = Header("Source"),
                Target = Header("Target"),
                Mode = mode,
                Outcome = errors > 0 ? RunRecord.Failed : RunRecord.Succeeded,
                Bytes = bytes,
                Files = files,
                Errors = errors,
                Deleted = deleted
            };
        }
    }
}
