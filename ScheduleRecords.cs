using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Serilog;
using TaskSched = Microsoft.Win32.TaskScheduler;

namespace DriveSync.WPF.Services
{
    /// <summary>How one schedule last ended, beyond the exit code Windows keeps for it.</summary>
    public sealed class ScheduleRecord
    {
        /// <summary>When a run of it last finished without an error.</summary>
        public DateTime? LastSuccessUtc { get; set; }

        /// <summary>When a run of it last decided not to sync, and why.</summary>
        public DateTime? LastSkippedUtc { get; set; }

        public string? SkipReason { get; set; }

        /// <summary>When a check schedule last ran, how many files did not match, and whether it compared at all.</summary>
        public DateTime? LastCheckUtc { get; set; }

        public int LastCheckProblems { get; set; }

        public bool LastCheckCompared { get; set; }
    }

    /// <summary>
    /// What a check found, file by file, from the list rclone writes: "* path" differs, "+ path"
    /// is missing at the destination, "- path" is only at the destination, "! path" could not be
    /// read, "= path" matches.
    /// </summary>
    public sealed class CheckFindings
    {
        public List<string> Differ { get; } = new();

        public List<string> MissingAtTarget { get; } = new();

        /// <summary>Counted only by a check that both places match: a copy leaves such files on purpose.</summary>
        public List<string> OnlyAtTarget { get; } = new();

        public List<string> Unreadable { get; } = new();

        public int Total => Differ.Count + MissingAtTarget.Count + OnlyAtTarget.Count + Unreadable.Count;

        public static CheckFindings From(IEnumerable<string> lines, bool oneWay)
        {
            var findings = new CheckFindings();

            foreach (var line in lines ?? Array.Empty<string>())
            {
                if (line == null || line.Length < 3 || line[1] != ' ')
                {
                    continue;
                }

                var path = line.Substring(2).TrimEnd('\r');

                switch (line[0])
                {
                    case '*': findings.Differ.Add(path); break;
                    case '+': findings.MissingAtTarget.Add(path); break;
                    case '-' when !oneWay: findings.OnlyAtTarget.Add(path); break;
                    case '!': findings.Unreadable.Add(path); break;
                }
            }

            return findings;
        }
    }

    /// <summary>
    /// What each schedule's runs came to, written by the runs themselves.
    ///
    /// Windows keeps only the result of the last run. That says nothing about when a schedule
    /// last actually worked, which is what tells someone their backups have quietly stopped,
    /// and it cannot tell a run that chose not to sync, on a metered connection, from one that
    /// synced: both end without an error.
    /// </summary>
    public static class ScheduleRecords
    {
        public const string SkippedMetered = "metered";

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "schedule-runs.json");

        // Scheduled runs are processes of their own, several of which may end at once.
        private const string MutexName = @"Local\DriveSync.ScheduleRecords";

        public static IReadOnlyDictionary<string, ScheduleRecord> ReadAll()
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    return new Dictionary<string, ScheduleRecord>(StringComparer.OrdinalIgnoreCase);
                }

                var read = JsonSerializer.Deserialize<Dictionary<string, ScheduleRecord>>(File.ReadAllText(FilePath));
                return read == null
                    ? new Dictionary<string, ScheduleRecord>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, ScheduleRecord>(read, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not read how the schedules last ended");
                return new Dictionary<string, ScheduleRecord>(StringComparer.OrdinalIgnoreCase);
            }
        }

        public static ScheduleRecord? Read(string taskName) =>
            ReadAll().TryGetValue(taskName, out var record) ? record : null;

        public static void NoteSuccess(string taskName) =>
            Update(taskName, record => record.LastSuccessUtc = DateTime.UtcNow);

        public static void NoteCheck(string taskName, int problems, bool compared) =>
            Update(taskName, record =>
            {
                record.LastCheckUtc = DateTime.UtcNow;
                record.LastCheckProblems = problems;
                record.LastCheckCompared = compared;
            });

        public static void NoteSkipped(string taskName, string reason) =>
            Update(taskName, record =>
            {
                record.LastSkippedUtc = DateTime.UtcNow;
                record.SkipReason = reason;
            });

        /// <summary>
        /// Whether the run Windows reports as the last one was a run that chose not to sync.
        /// A run writes its record after it starts, so a skip noted at or after the start of the
        /// last run belongs to that run.
        /// </summary>
        public static bool LastRunWasSkipped(ScheduleRecord? record, DateTime lastRunLocal) =>
            record?.LastSkippedUtc is DateTime skipped &&
            lastRunLocal > new DateTime(2000, 1, 1) &&
            skipped >= lastRunLocal.ToUniversalTime().AddSeconds(-5);

        private static void Update(string taskName, Action<ScheduleRecord> change)
        {
            if (string.IsNullOrWhiteSpace(taskName))
            {
                return;
            }

            Mutex? gate = null;
            var held = false;

            try
            {
                gate = SharedNames.Mutex(MutexName);

                try
                {
                    held = gate.WaitOne(TimeSpan.FromSeconds(10));
                }
                catch (AbandonedMutexException)
                {
                    // A run that ended without letting go; the file is still whole, since it
                    // is replaced in one step.
                    held = true;
                }

                var all = ReadAll().ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);

                if (!all.TryGetValue(taskName, out var record))
                {
                    record = new ScheduleRecord();
                    all[taskName] = record;
                }

                change(record);

                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

                var temporary = FilePath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporary, FilePath, overwrite: true);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not note how the schedule {Task} ended", taskName);
            }
            finally
            {
                if (held)
                {
                    try
                    {
                        gate?.ReleaseMutex();
                    }
                    catch
                    {
                        // Not ours to release after all.
                    }
                }

                gate?.Dispose();
            }
        }
    }

    /// <summary>A schedule that has not completed a sync for longer than it should have.</summary>
    public sealed class OverdueSchedule
    {
        public string TaskName { get; init; } = string.Empty;

        /// <summary>What it syncs, as the user would recognise it.</summary>
        public string Description { get; init; } = string.Empty;

        /// <summary>When it last completed, in local time, or null when it never has.</summary>
        public DateTime? LastSuccess { get; init; }

        /// <summary>How long it has gone without completing.</summary>
        public TimeSpan Behind { get; init; }
    }

    /// <summary>
    /// Finds schedules that have stopped working without anyone noticing: a computer that was
    /// off at the time every night, a sign in that expired, a disk that was not plugged in.
    /// One failed run raises a notification; a schedule that has simply not managed a sync in
    /// days raised nothing at all.
    /// </summary>
    public static class OverdueSchedules
    {
        private const string TaskNamePrefix = "DriveSync_";

        public static IReadOnlyList<OverdueSchedule> Find(DateTime nowUtc)
        {
            var found = new List<OverdueSchedule>();
            var records = ScheduleRecords.ReadAll();

            try
            {
                using var service = new TaskSched.TaskService();

                foreach (var task in service.RootFolder.AllTasks
                             .Where(t => t.Name.StartsWith(TaskNamePrefix, StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        var overdue = Check(task, records.TryGetValue(task.Name, out var r) ? r : null, nowUtc);
                        if (overdue != null)
                        {
                            found.Add(overdue);
                        }
                    }
                    catch (Exception ex)
                    {
                        // One unreadable task does not hide the others.
                        Log.Debug(ex, "Could not tell whether {Task} is behind", task.Name);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not look for schedules that have fallen behind");
            }

            return found.OrderByDescending(o => o.Behind).ToList();
        }

        /// <summary>How often a schedule is meant to run, or null for one with no rhythm to miss.</summary>
        public static TimeSpan? ExpectedInterval(TaskSched.TaskDefinition definition, DateTime nowLocal)
        {
            TimeSpan? shortest = null;

            foreach (var trigger in definition.Triggers)
            {
                if (!trigger.Enabled)
                {
                    continue;
                }

                // Finished, or not begun yet: nothing is due from it.
                if (trigger.EndBoundary != DateTime.MaxValue && trigger.EndBoundary < nowLocal)
                {
                    continue;
                }

                TimeSpan? interval = trigger switch
                {
                    TaskSched.DailyTrigger daily => TimeSpan.FromDays(Math.Max((short)1, daily.DaysInterval)),
                    TaskSched.WeeklyTrigger weekly => TimeSpan.FromDays(7 * Math.Max((short)1, weekly.WeeksInterval)),
                    TaskSched.MonthlyTrigger => TimeSpan.FromDays(31),
                    _ => null
                };

                // A one time trigger repeated without end runs every so often for good.
                if (interval == null &&
                    trigger is TaskSched.TimeTrigger &&
                    trigger.Repetition.Interval > TimeSpan.Zero &&
                    trigger.Repetition.Duration == TimeSpan.Zero)
                {
                    interval = trigger.Repetition.Interval;
                }

                if (interval.HasValue && (shortest == null || interval < shortest))
                {
                    shortest = interval;
                }
            }

            return shortest;
        }

        /// <summary>
        /// Overdue once it has gone twice its own interval, and never sooner than two days,
        /// without completing: a nightly backup missed once is not news, missed twice it is.
        /// </summary>
        public static TimeSpan Allowance(TimeSpan interval)
        {
            var twice = TimeSpan.FromTicks(interval.Ticks * 2);
            return twice < TimeSpan.FromDays(2) ? TimeSpan.FromDays(2) : twice;
        }

        private static OverdueSchedule? Check(TaskSched.Task task, ScheduleRecord? record, DateTime nowUtc)
        {
            // Only schedules that sync. A helper task sharing the name, such as an older
            // version's wake-up task, has no backup to fall behind on.
            // Nor checks: a check that has not run leaves no backup behind.
            if (!task.Enabled || !task.Definition.Settings.Enabled || !ScheduledRun.IsSyncSchedule(task) ||
                ScheduledRun.IsCheckSchedule(task))
            {
                return null;
            }

            var nowLocal = nowUtc.ToLocalTime();
            var interval = ExpectedInterval(task.Definition, nowLocal);
            if (interval == null)
            {
                return null;
            }

            // When it last completed: as the run itself noted, or, for runs from before it
            // noted anything, a last run Windows says ended well and that was not a skip.
            DateTime? lastSuccessUtc = record?.LastSuccessUtc;

            if (lastSuccessUtc == null)
            {
                DateTime lastRun;
                int result;
                try
                {
                    lastRun = task.LastRunTime;
                    result = task.LastTaskResult;
                }
                catch
                {
                    lastRun = DateTime.MinValue;
                    result = -1;
                }

                if (result == 0 &&
                    lastRun > new DateTime(2000, 1, 1) &&
                    !ScheduleRecords.LastRunWasSkipped(record, lastRun))
                {
                    lastSuccessUtc = lastRun.ToUniversalTime();
                }
            }

            // Never completed: counted from when it was first due, so a schedule made yesterday
            // is not reported as having failed for years.
            var since = lastSuccessUtc ?? FirstDue(task.Definition);
            if (since == null)
            {
                return null;
            }

            var behind = nowUtc - since.Value;
            if (behind <= Allowance(interval.Value))
            {
                return null;
            }

            return new OverdueSchedule
            {
                TaskName = task.Name,
                Description = Describe(task),
                LastSuccess = lastSuccessUtc?.ToLocalTime(),
                Behind = behind
            };
        }

        private static DateTime? FirstDue(TaskSched.TaskDefinition definition)
        {
            var starts = definition.Triggers
                .Where(t => t.Enabled && t.StartBoundary > new DateTime(2000, 1, 1))
                .Select(t => t.StartBoundary.ToUniversalTime())
                .ToList();

            return starts.Count == 0 ? null : starts.Min();
        }

        /// <summary>The places a schedule syncs, which is how people tell their schedules apart.</summary>
        public static string Describe(TaskSched.Task task)
        {
            var state = ScheduledRun.ReadSettings(task);

            if (state != null)
            {
                state.TryGetValue("sourcePath", out var sourcePath);
                state.TryGetValue("targetPath", out var targetPath);

                return $"{state["source"]}:{(sourcePath ?? string.Empty).TrimStart('/')} → " +
                       $"{state["target"]}:{(targetPath ?? string.Empty).TrimStart('/')}";
            }

            try
            {
                var description = task.Definition.RegistrationInfo.Description;
                return string.IsNullOrWhiteSpace(description) ? task.Name : description;
            }
            catch
            {
                return task.Name;
            }
        }
    }

    /// <summary>Whether this computer is on a connection that is paid for by the amount used.</summary>
    public static class NetworkCost
    {
        /// <summary>
        /// True on a connection Windows has been told is metered, such as a phone shared as a
        /// hotspot or a mobile data plan, and when roaming or over the plan's limit. False when
        /// it cannot be told, so a run is never held back by not knowing.
        /// </summary>
        public static bool IsMetered()
        {
            try
            {
                var profile = Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
                if (profile == null)
                {
                    return false;
                }

                var cost = profile.GetConnectionCost();

                return cost.NetworkCostType == Windows.Networking.Connectivity.NetworkCostType.Fixed ||
                       cost.NetworkCostType == Windows.Networking.Connectivity.NetworkCostType.Variable ||
                       cost.Roaming ||
                       cost.OverDataLimit;
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not tell whether the connection is metered");
                return false;
            }
        }
    }
}
