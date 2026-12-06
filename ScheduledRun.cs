using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using Microsoft.Extensions.Logging;
using TaskSched = Microsoft.Win32.TaskScheduler;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// A scheduled sync, carried out by this application with no window open.
    ///
    /// Windows used to start rclone directly for a schedule. That had one limit that could
    /// not be worked around: a scheduled task's command is fixed when the task is made, so
    /// every run of a schedule set its replaced files aside in the same folder, and a later
    /// run overwrote what an earlier one had kept. Putting the date in the command was only
    /// possible through a shell, and nothing here uses one.
    ///
    /// So Windows starts this application instead, naming the schedule. It reads what the
    /// schedule was set up to do, gives this run a folder of its own named for the moment it
    /// started, writes down where those files belong, and then starts rclone itself. The run
    /// ends with rclone's own exit code, which is what Windows records as the task's result,
    /// so the history and the failure notifications read it exactly as before.
    /// </summary>
    public static class ScheduledRun
    {
        /// <summary>The argument that asks for a scheduled run rather than the window.</summary>
        public const string Argument = "--run-schedule";

        /// <summary>The name of the schedule to run, when the application was started for one.</summary>
        public static bool TryGetTaskName(IReadOnlyList<string> arguments, out string taskName)
        {
            taskName = string.Empty;

            for (var i = 0; arguments != null && i < arguments.Count - 1; i++)
            {
                if (string.Equals(arguments[i], Argument, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(arguments[i + 1]))
                {
                    taskName = arguments[i + 1];
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The action Windows runs for a schedule: this application, told which schedule.
        /// Pointed at the copy of the application that made or last looked at the task, so a
        /// moved installation repairs its schedules the next time it starts.
        /// </summary>
        public static TaskSched.ExecAction ActionFor(string taskName)
        {
            var executable = CurrentExecutable;

            return new TaskSched.ExecAction(
                executable,
                WindowsCommandLine.For(new[] { Argument, taskName }),
                Path.GetDirectoryName(executable));
        }

        /// <summary>This application's own executable.</summary>
        public static string CurrentExecutable =>
            Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "DriveSync.exe";

        /// <summary>
        /// Whether a task is one of the application's sync schedules, as against another task
        /// that only shares the name's beginning, such as the wake-up helper an older version
        /// registered, which starts a service rather than syncing anything.
        /// </summary>
        public static bool IsSyncSchedule(TaskSched.Task task)
        {
            try
            {
                if (ReadSettings(task) != null)
                {
                    return true;
                }

                // Older schedules, made before the form was kept with them, start rclone itself
                // or, once moved over, this application.
                return task.Definition.Actions.OfType<TaskSched.ExecAction>().Any(action =>
                    IsOurAction(action) ||
                    string.Equals(Path.GetFileNameWithoutExtension(action.Path?.Trim('"') ?? string.Empty), "rclone", StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Whether an action already starts this application for a schedule.</summary>
        public static bool IsOurAction(TaskSched.ExecAction action) =>
            action != null &&
            !string.IsNullOrEmpty(action.Arguments) &&
            action.Arguments.TrimStart().StartsWith(Argument, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// What a schedule was set up to do: the snapshot of the form stored with the task.
        /// Null when there is none, or when it lacks the part a run needs.
        /// </summary>
        public static Dictionary<string, string>? ReadSettings(TaskSched.Task task)
        {
            try
            {
                return ReadSettings(task?.Definition?.Data);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>The same, from the snapshot text itself.</summary>
        public static Dictionary<string, string>? ReadSettings(string? data)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(data))
                {
                    return null;
                }

                var state = JsonSerializer.Deserialize<Dictionary<string, string>>(data);

                return state != null &&
                       state.ContainsKey("source") &&
                       state.ContainsKey("target") &&
                       state.ContainsKey("mode")
                    ? state
                    : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Stored key: the schedule uses settings of its own.</summary>
        public const string OwnSettingsKey = "own";
        public const string KeepReplacedKey = "keepReplaced";
        public const string MaxDeleteKey = "maxDelete";
        public const string ExcludedKey = "excluded";
        public const string IncludedKey = "included";
        public const string MaxSizeKey = "maxSizeMb";
        public const string MaxAgeKey = "maxAgeDays";
        public const string MinAgeKey = "minAgeMinutes";
        public const string ConflictRuleKey = "conflictRule";
        public const string KeepLoserKey = "keepLoser";

        /// <summary>
        /// The schedule's own speed limit in MB/s, "0" for none, or <see cref="BandwidthAsApp"/>
        /// to leave the application's limit, timetable included, as it is.
        /// </summary>
        public const string BandwidthKey = "bandwidth";
        public const string BandwidthAsApp = "app";

        /// <summary>Stored key: the run is skipped while the connection is metered.</summary>
        public const string SkipMeteredKey = "skipMetered";

        /// <summary>
        /// The settings a run uses: the user's, with the schedule's own choices laid over them
        /// when the schedule has its own. Everything else, how many transfers or how files are
        /// compared, stays shared. A choice the schedule was saved without, by a version that
        /// did not offer it, is left as the application has it.
        /// </summary>
        public static AppSettings SettingsFor(IReadOnlyDictionary<string, string> state)
        {
            var settings = AppSettings.Load();

            if (state == null ||
                !state.TryGetValue(OwnSettingsKey, out var own) || own != "1")
            {
                return settings;
            }

            static bool Number(IReadOnlyDictionary<string, string> s, string key, out int value)
            {
                value = 0;
                return s.TryGetValue(key, out var text) &&
                       int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) &&
                       value >= 0;
            }

            if (state.TryGetValue(KeepReplacedKey, out var keep))
            {
                settings.BackupReplacedFiles = keep == "1";
            }

            if (Number(state, MaxDeleteKey, out var max))
            {
                settings.MaxDeleteLimit = max;
            }

            if (state.TryGetValue(ExcludedKey, out var excluded))
            {
                settings.ExcludedPaths = SplitList(excluded);
            }

            if (state.TryGetValue(IncludedKey, out var included))
            {
                settings.IncludedPaths = SplitList(included);
            }

            if (Number(state, MaxSizeKey, out var maxSize))
            {
                settings.MaxFileSizeMb = maxSize;
            }

            if (Number(state, MaxAgeKey, out var maxAge))
            {
                settings.MaxAgeDays = maxAge;
            }

            if (Number(state, MinAgeKey, out var minAge))
            {
                settings.MinAgeMinutes = minAge;
            }

            if (state.TryGetValue(ConflictRuleKey, out var rule) &&
                AppSettings.TwoWayConflictRules.Contains(rule, StringComparer.Ordinal))
            {
                settings.TwoWayConflictRule = rule;
            }

            if (state.TryGetValue(KeepLoserKey, out var keepLoser))
            {
                settings.TwoWayKeepLoser = keepLoser == "1";
            }

            // A limit of its own replaces the application's timetable as well as its single
            // figure: rclone takes one or the other, and the schedule's choice is the one meant.
            if (state.TryGetValue(BandwidthKey, out var bandwidth) &&
                !string.Equals(bandwidth, BandwidthAsApp, StringComparison.Ordinal) &&
                Number(state, BandwidthKey, out var limit))
            {
                // One speed both ways, at all hours; a limit for metered connections still
                // applies on top, since it is about what the connection costs.
                settings.BandwidthLimit = 0;
                settings.BandwidthUploadKiB = limit * 1024;
                settings.BandwidthDownloadKiB = limit * 1024;
                settings.BandwidthOnlyBetween = false;
                settings.BandwidthSchedule = string.Empty;
            }

            return settings;
        }

        /// <summary>A comma separated list, as typed on the form.</summary>
        public static string[] SplitList(string text) =>
            (text ?? string.Empty)
                .Split(',')
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .ToArray();

        // A schedule's log is appended to by every run, for as long as the schedule exists, and
        // nothing ever shortened it: a nightly sync of a large folder grew it without limit, and
        // "Open log" handed a text editor hundreds of megabytes. Only the recent end is of use;
        // the history reads only its last few thousand characters.
        private const long LogLimitBytes = 10L * 1024 * 1024;
        private const int LogKeepBytes = 2 * 1024 * 1024;

        /// <summary>
        /// Cuts a schedule's log down to its most recent part once it has grown past the limit,
        /// starting at a whole line. Done before rclone opens it, and skipped, never forced, if
        /// anything else has the file open.
        /// </summary>
        private static void TrimLog(string path, ILogger? logger)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length <= LogLimitBytes)
                {
                    return;
                }

                using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

                var keep = new byte[LogKeepBytes];
                stream.Seek(-LogKeepBytes, SeekOrigin.End);
                stream.ReadExactly(keep);

                // From the start of the next line, so the first entry kept is a whole one.
                var start = Array.IndexOf(keep, (byte)'\n') + 1;

                stream.SetLength(0);
                stream.Write(keep, start, keep.Length - start);
            }
            catch (Exception ex)
            {
                logger?.LogDebug(ex, "Could not shorten the schedule's log {Path}", path);
            }
        }

        /// <summary>Carries out one run of a schedule and returns the exit code for Windows.</summary>
        public static async Task<int> RunAsync(string taskName, IRcloneService rcloneService, ILogger logger)
        {
            try
            {
                Dictionary<string, string>? settings;

                using (var service = new TaskSched.TaskService())
                {
                    settings = ReadSettings(service.GetTask(taskName));
                }

                if (settings == null)
                {
                    logger?.LogError("Scheduled run {Task}: the schedule says nothing about what to sync", taskName);
                    return 2;
                }

                var source = settings["source"];
                var sourcePath = settings.TryGetValue("sourcePath", out var sp) ? (sp ?? string.Empty).TrimStart('/') : string.Empty;
                var target = settings["target"];
                var targetPath = settings.TryGetValue("targetPath", out var tp) ? (tp ?? string.Empty).TrimStart('/') : string.Empty;

                if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(target) ||
                    !Enum.TryParse<SyncType>(settings["mode"], out var syncType))
                {
                    logger?.LogError("Scheduled run {Task}: the stored settings are incomplete", taskName);
                    return 2;
                }

                var logPath = ScheduledTaskMigration.ScheduledLogPath(taskName);
                Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
                TrimLog(logPath, logger);

                // Not on a connection paid for by the amount used, if the schedule says so.
                // Windows has no such condition for a task, so the run itself looks. It ends
                // without an error, since nothing went wrong, and says in its log and its record
                // that it did not sync, so the history and the warning about schedules that have
                // fallen behind do not take it for a run that did.
                if (settings.TryGetValue(SkipMeteredKey, out var skipMetered) && skipMetered == "1" &&
                    NetworkCost.IsMetered())
                {
                    logger?.LogInformation("Scheduled run {Task}: skipped, the connection is metered", taskName);
                    AppendToLog(logPath, "DriveSync: " + Localization.LocalizationManager.Instance["ScheduledRunSkippedMetered"]);
                    ScheduleRecords.NoteSkipped(taskName, ScheduleRecords.SkippedMetered);
                    return 0;
                }

                // This run's own folder for what it replaces, named for the moment it started,
                // the same way a sync started from the window names its folder.
                var folder = DateTime.Now.ToString(RcloneService.RunFolderFormat, CultureInfo.InvariantCulture);

                var runSettings = SettingsFor(settings);

                var arguments = rcloneService.BuildSyncArguments(
                    source, sourcePath, target, targetPath, syncType,
                    dryRun: false,
                    backupFolderName: folder,
                    settings: runSettings).ToList();

                // Written before rclone starts, and with the destination as it is now: a
                // schedule whose folder has since been changed files each run under the place
                // that run actually wrote to.
                await rcloneService.RecordKeptDestination(
                    arguments, source, sourcePath, target, targetPath, syncType, taskName);

                // Files other programs hold open are read from a snapshot of the drive, when
                // that is asked for and can be had; otherwise from where they are, as before.
                await using var snapshot = await UseSnapshotAsync(
                    rcloneService, runSettings, arguments, source, sourcePath, syncType, logger);

                arguments.Add("--log-file");
                arguments.Add(logPath);
                arguments.Add("--log-level");
                arguments.Add("INFO");
                arguments.Add("--stats");
                arguments.Add("1m");
                arguments.Add("--stats-one-line");

                var rclone = AppSettings.ResolveRcloneExecutable();

                logger?.LogInformation(
                    "Scheduled run {Task}: {Rclone} {Arguments}", taskName, rclone, string.Join(" ", arguments));

                using var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = rclone,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WorkingDirectory = Path.GetDirectoryName(rclone) ?? string.Empty
                    }
                };

                foreach (var argument in arguments)
                {
                    process.StartInfo.ArgumentList.Add(argument);
                }

                process.Start();
                await process.WaitForExitAsync();

                logger?.LogInformation(
                    "Scheduled run {Task} finished with exit code {Code}", taskName, process.ExitCode);

                // Stopped at the data or time limit a run may take: done as far as it was meant
                // to go, and carried on by the next run. Reported to Windows as finished, so it is
                // not announced as a failure every night it reaches the limit it was given.
                if (Bandwidth.StoppedAtLimit(process.ExitCode))
                {
                    AppendToLog(logPath, "DriveSync: " + Localization.LocalizationManager.Instance[
                        process.ExitCode == Bandwidth.ExitMaxDuration ? "ScheduledRunStoppedAtTime" : "ScheduledRunStoppedAtData"]);
                    ScheduleRecords.NoteSuccess(taskName);
                    await rcloneService.PruneKeptFiles(target);
                    return 0;
                }

                if (process.ExitCode == 0)
                {
                    ScheduleRecords.NoteSuccess(taskName);
                }

                // Awaited here, unlike after a sync from the window: this process ends as soon
                // as the run does, and would take an unfinished tidy-up with it.
                await rcloneService.PruneKeptFiles(target);

                // A two way sync keeps files on its source side too.
                if (syncType == SyncType.TwoWay && !string.Equals(source, target, StringComparison.Ordinal))
                {
                    await rcloneService.PruneKeptFiles(source);
                }

                return process.ExitCode;
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Scheduled run {Task} could not be carried out", taskName);
                return 1;
            }
        }

        /// <summary>
        /// Points a run's arguments at a snapshot of its source, when copying files in use is
        /// switched on and a snapshot can be taken. The snapshot is returned so the caller
        /// removes it once rclone has finished; null when the files are read where they are.
        /// </summary>
        public static async Task<LocalSnapshot?> UseSnapshotAsync(
            IRcloneService rcloneService,
            AppSettings settings,
            List<string> arguments,
            string source,
            string sourcePath,
            SyncType syncType,
            ILogger? logger)
        {
            var taken = await LocalSnapshot.ForSyncAsync(
                rcloneService, settings, source, sourcePath, syncType, logger, System.Threading.CancellationToken.None);

            if (taken == null)
            {
                return null;
            }

            if (!LocalSnapshot.ReplaceSource(arguments, source, sourcePath, taken.Value.SourcePath))
            {
                // Not the shape expected; the files are read in place and the snapshot let go.
                await taken.Value.Snapshot.DisposeAsync();
                return null;
            }

            logger?.LogInformation("Reading {Source}:{Path} from a snapshot at {Snapshot}", source, sourcePath, taken.Value.SourcePath);
            return taken.Value.Snapshot;
        }

        /// <summary>Adds a line of the application's own to a schedule's log, where the history reads it.</summary>
        private static void AppendToLog(string path, string line)
        {
            try
            {
                File.AppendAllText(
                    path,
                    DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture) + " NOTICE: " + line + Environment.NewLine);
            }
            catch
            {
                // The record of the skip is kept regardless.
            }
        }
    }
}
