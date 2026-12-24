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
        /// Stored key: "1" when the user typed the name of the location or drive this schedule
        /// mirrors into, or syncs both ways over, the whole of. Such a run is refused without it.
        /// </summary>
        public const string RootConfirmedKey = "rootConfirmed";

        /// <summary>Stored key: which program runs the schedule, <see cref="EngineRsync"/> or rclone.</summary>
        public const string EngineKey = "engine";
        public const string EngineRsync = "rsync";

        /// <summary>Stored key: "1" when each rsync run goes into a new dated snapshot folder.</summary>
        public const string SnapshotsKey = "snapshots";

        /// <summary>
        /// Stored key: what the schedule does. Absent, or anything else, for a sync; one of the
        /// two below for a check, which compares the two places and changes nothing.
        /// </summary>
        public const string TaskKey = "task";

        /// <summary>A check that everything at the source is at the destination, unchanged.</summary>
        public const string TaskCheckComplete = "checkComplete";

        /// <summary>A check that both places hold exactly the same files.</summary>
        public const string TaskCheckMatch = "checkMatch";

        /// <summary>
        /// What a check stores as its mode. Not a sync mode on purpose: a version of DriveSync from
        /// before checks then refuses the schedule as incomplete, rather than running a sync.
        /// </summary>
        public const string CheckMode = "Check";

        /// <summary>How a check ends, as Windows records it.</summary>
        public const int CheckMatched = 0;
        public const int CheckFoundDifferences = 1;
        public const int CheckCouldNotCompare = 2;

        /// <summary>Whether a schedule's stored form is a check rather than a sync.</summary>
        public static bool IsCheck(IReadOnlyDictionary<string, string>? state) =>
            state != null &&
            state.TryGetValue(TaskKey, out var task) &&
            (string.Equals(task, TaskCheckComplete, StringComparison.Ordinal) ||
             string.Equals(task, TaskCheckMatch, StringComparison.Ordinal));

        /// <summary>Whether a task is one of the application's check schedules.</summary>
        public static bool IsCheckSchedule(TaskSched.Task task)
        {
            try
            {
                return IsCheck(ReadSettings(task));
            }
            catch
            {
                return false;
            }
        }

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

        /// <summary>
        /// One run of a check schedule: the two places compared as Verify compares them, with the
        /// schedule's own filters when it has them, and every file that does not match written to
        /// the schedule's log, which the list of schedules opens. Ends with
        /// <see cref="CheckMatched"/>, <see cref="CheckFoundDifferences"/> or
        /// <see cref="CheckCouldNotCompare"/>, which is what the list and the notification about
        /// schedules read.
        /// </summary>
        public static async Task<int> RunCheckAsync(
            string taskName, IReadOnlyDictionary<string, string> state, IRcloneService rcloneService, ILogger? logger)
        {
            static string Value(IReadOnlyDictionary<string, string> s, string key) =>
                s.TryGetValue(key, out var v) ? (v ?? string.Empty).Trim() : string.Empty;

            var source = Value(state, "source");
            var sourcePath = Value(state, "sourcePath").TrimStart('/');
            var target = Value(state, "target");
            var targetPath = Value(state, "targetPath").TrimStart('/');
            var oneWay = string.Equals(Value(state, TaskKey), TaskCheckComplete, StringComparison.Ordinal);
            var text = Localization.LocalizationManager.Instance;

            var logPath = ScheduledTaskMigration.ScheduledLogPath(taskName);
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            TrimLog(logPath, logger);

            if (source.Length == 0 || target.Length == 0)
            {
                logger?.LogError("Scheduled check {Task}: the stored settings are incomplete", taskName);
                return CheckCouldNotCompare;
            }

            if (Value(state, SkipMeteredKey) == "1" && NetworkCost.IsMetered())
            {
                logger?.LogInformation("Scheduled check {Task}: skipped, the connection is metered", taskName);
                AppendToLog(logPath, "DriveSync: " + text["ScheduledRunSkippedMetered"]);
                ScheduleRecords.NoteSkipped(taskName, ScheduleRecords.SkippedMetered);
                return CheckMatched;
            }

            var report = Path.Combine(Path.GetTempPath(), "DriveSync-check-" + Guid.NewGuid().ToString("N") + ".txt");
            CheckOutcome outcome;
            string[] lines;

            try
            {
                outcome = await rcloneService.CompareDirectories(
                    source, sourcePath, target, targetPath,
                    System.Threading.CancellationToken.None,
                    download: false,
                    oneWay: oneWay,
                    settings: SettingsFor(state),
                    reportFile: report);

                lines = File.Exists(report) ? await File.ReadAllLinesAsync(report) : Array.Empty<string>();
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Scheduled check {Task} could not compare", taskName);
                AppendToLog(logPath, "DriveSync: " + string.Format(text["CheckLogFailed"], ex.Message.Split('\n')[0].Trim()));
                ScheduleRecords.NoteCheck(taskName, 0, compared: false);
                return CheckCouldNotCompare;
            }
            finally
            {
                try { File.Delete(report); } catch { /* a temporary file, removed by Windows in time */ }
            }

            var findings = CheckFindings.From(lines, oneWay);

            if (!outcome.Compared && findings.Total == 0)
            {
                var why = string.IsNullOrWhiteSpace(outcome.Detail) ? "-" : outcome.Detail;
                AppendToLog(logPath, "DriveSync: " + string.Format(text["CheckLogFailed"], why));
                ScheduleRecords.NoteCheck(taskName, 0, compared: false);
                return CheckCouldNotCompare;
            }

            AppendToLog(logPath, "DriveSync: " + (findings.Total == 0
                ? string.Format(text["CheckLogMatched"], outcome.Matching)
                : string.Format(text["CheckLogDifferences"], findings.Total)));

            if (outcome.NoCommonHash || outcome.Unhashed > 0)
            {
                // With no checksum in common every matching file was compared by size alone;
                // otherwise rclone counts those it could not hash.
                AppendToLog(logPath, "DriveSync: " + string.Format(
                    text["CheckLogSizesOnly"], outcome.NoCommonHash ? outcome.Matching : outcome.Unhashed));
            }

            WriteList(logPath, text["CheckListDiffer"], findings.Differ);
            WriteList(logPath, text["CheckListMissingAtTarget"], findings.MissingAtTarget);
            WriteList(logPath, text["CheckListOnlyAtTarget"], findings.OnlyAtTarget);
            WriteList(logPath, text["CheckListUnreadable"], findings.Unreadable);

            ScheduleRecords.NoteCheck(taskName, findings.Total, compared: true);

            if (findings.Total == 0)
            {
                ScheduleRecords.NoteSuccess(taskName);
                return CheckMatched;
            }

            return CheckFoundDifferences;
        }

        /// <summary>A heading and the files under it, at most a few hundred, into a schedule's log.</summary>
        private static void WriteList(string logPath, string heading, IReadOnlyList<string> paths)
        {
            const int Most = 300;

            if (paths.Count == 0)
            {
                return;
            }

            AppendToLog(logPath, "DriveSync: " + heading + " (" + paths.Count.ToString(CultureInfo.CurrentCulture) + ")");
            foreach (var path in paths.Take(Most))
            {
                AppendToLog(logPath, "    " + path);
            }

            if (paths.Count > Most)
            {
                AppendToLog(logPath, "    " + string.Format(
                    Localization.LocalizationManager.Instance["CheckListMore"], paths.Count - Most));
            }
        }

        /// <summary>Stored key: what happens before and after each run, as <see cref="JobHooks"/> JSON.</summary>
        public const string HooksKey = "hooks";

        /// <summary>
        /// Carries out one run of a schedule and returns the exit code for Windows: what is to
        /// happen before it, the run itself, what is to happen after it, and an alert by email or
        /// to a phone when one is set up.
        /// </summary>
        public static async Task<int> RunAsync(string taskName, IRcloneService rcloneService, ILogger logger)
        {
            Dictionary<string, string>? state = null;
            var described = taskName;

            try
            {
                using var service = new TaskSched.TaskService();
                var task = service.GetTask(taskName);
                state = ReadSettings(task);
                var description = task?.Definition?.RegistrationInfo?.Description;
                if (!string.IsNullOrWhiteSpace(description))
                {
                    described = description;
                }
            }
            catch (Exception ex)
            {
                logger?.LogDebug(ex, "Scheduled run {Task}: could not read the schedule ahead of the run", taskName);
            }

            var hooks = state != null && state.TryGetValue(HooksKey, out var hooksJson)
                ? JobHooks.FromJson(hooksJson)
                : new JobHooks();

            // A run skipped for a metered connection does nothing at all, the waking included.
            var skipped = state != null && state.TryGetValue(SkipMeteredKey, out var skipMetered) && skipMetered == "1" &&
                          NetworkCost.IsMetered();

            var logPath = ScheduledTaskMigration.ScheduledLogPath(taskName);
            int code;

            if (hooks.IsEmpty || skipped)
            {
                code = await RunScheduleAsync(taskName, rcloneService, logger);
            }
            else
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
                }
                catch (Exception ex)
                {
                    logger?.LogDebug(ex, "Could not make the folder of the schedule's log");
                }

                var (proceed, said) = await JobHookRunner.BeforeAsync(hooks, described, System.Threading.CancellationToken.None);
                AppendLines(logPath, said);

                if (!proceed)
                {
                    logger?.LogWarning("Scheduled run {Task}: not run, the command before it failed", taskName);
                    code = 2;
                }
                else
                {
                    code = await RunScheduleAsync(taskName, rcloneService, logger);
                }

                var after = await JobHookRunner.AfterAsync(
                    hooks, described, succeeded: code == 0, cancelledByUser: false, countdown: null,
                    System.Threading.CancellationToken.None);
                AppendLines(logPath, after);
            }

            if (!skipped)
            {
                var isCheck = IsCheck(state);
                var failed = code != 0;
                var (title, body) = Alerts.Describe(
                    described,
                    failed,
                    (isCheck && code == CheckFoundDifferences
                        ? Localization.LocalizationManager.Instance["AlertCheckDifferences"] + Environment.NewLine + Environment.NewLine
                        : string.Empty) + Alerts.Tail(ReadTail(logPath)));
                await Alerts.SendIfWantedAsync(title, body, failed);
            }

            return code;
        }

        /// <summary>Several lines of the application's own into a schedule's log.</summary>
        private static void AppendLines(string path, string lines)
        {
            if (string.IsNullOrWhiteSpace(lines))
            {
                return;
            }

            foreach (var line in lines.Replace("\r", string.Empty).Split('\n'))
            {
                if (line.Trim().Length > 0)
                {
                    AppendToLog(path, "DriveSync: " + line.TrimEnd());
                }
            }
        }

        /// <summary>The end of a schedule's log, for an alert.</summary>
        private static string ReadTail(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var start = Math.Max(0, stream.Length - 8192);
                stream.Seek(start, SeekOrigin.Begin);
                using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
                return reader.ReadToEnd();
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        /// <summary>The run itself, without what happens around it.</summary>
        private static async Task<int> RunScheduleAsync(string taskName, IRcloneService rcloneService, ILogger? logger)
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

                // A check compares and changes nothing; it is told apart before the mode is read,
                // since a check stores no sync mode.
                if (IsCheck(settings))
                {
                    return await RunCheckAsync(taskName, settings, rcloneService, logger);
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

                // rsync, when the schedule says so or an rsync server is one of the places. A snapshot
                // run makes a new folder each time and deletes nothing.
                var viaRsync = (settings.TryGetValue(EngineKey, out var engine) && engine == EngineRsync) ||
                               RsyncServers.IsServerName(source) || RsyncServers.IsServerName(target);
                var snapshots = viaRsync && settings.TryGetValue(SnapshotsKey, out var snapshotSetting) && snapshotSetting == "1";

                // A mirror into the whole of a location or a drive, or a two way sync over the whole
                // of one, runs only when that was confirmed by typing its name as the schedule was
                // saved. A schedule saved before that was asked is refused until it is saved again.
                if (!snapshots && RcloneService.CoversWholePlace(syncType, source, sourcePath, target, targetPath) &&
                    !(settings.TryGetValue(RootConfirmedKey, out var rootConfirmed) && rootConfirmed == "1"))
                {
                    var (wholeRemote, wholePath) = RcloneGuard.IsRoot(target, targetPath) ? (target, targetPath) : (source, sourcePath);
                    logger?.LogWarning("Scheduled run {Task}: refused, it covers the whole of {Remote} without confirmation", taskName, wholeRemote);
                    AppendToLog(logPath, "DriveSync: " + string.Format(
                        CultureInfo.CurrentCulture,
                        Localization.LocalizationManager.Instance["ScheduledRunRootRefused"],
                        RcloneGuard.DescribeRoot(wholeRemote, wholePath)));
                    return 2;
                }

                // This run's own folder for what it replaces, named for the moment it started,
                // the same way a sync started from the window names its folder.
                var folder = DateTime.Now.ToString(RcloneService.RunFolderFormat, CultureInfo.InvariantCulture);

                var runSettings = SettingsFor(settings);

                if (viaRsync)
                {
                    return await RunRsyncAsync(
                        taskName, source, sourcePath, target, targetPath, syncType, snapshots, folder, runSettings, logPath,
                        rcloneService, logger);
                }

                // A copy kept as dated folders, made with rclone: a full copy now and then, the
                // changes since it in between, each run into a folder of its own.
                IReadOnlyList<string> compareArguments = Array.Empty<string>();
                if (syncType == SyncType.Backup &&
                    settings.TryGetValue(SnapshotsKey, out var datedSetting) && datedSetting == "1")
                {
                    var plan = await RcloneIncremental.DecideAsync(
                        rcloneService, target, targetPath, DateTime.Now, runSettings.IncrementalFullEveryDays);
                    compareArguments = RcloneIncremental.CompareArguments(target, targetPath, plan);
                    targetPath = RcloneIncremental.Join(targetPath, plan.Folder);
                    AppendToLog(logPath, "DriveSync: " + string.Format(
                        Localization.LocalizationManager.Instance[plan.IsFull ? "DatedRunFull" : "DatedRunChanges"],
                        plan.Folder,
                        plan.CompareWith ?? string.Empty));
                }

                // A two way sync is held to the limit on deletions as a mirror is. rclone's own
                // safeguard for it is a share of all files, half by default, so the count comes from
                // a trial run, which changes nothing. One that cannot be counted goes ahead.
                if (syncType == SyncType.TwoWay && runSettings.MaxDeleteLimit > 0)
                {
                    var wouldRemove = await TwoWayRemovalsAsync(
                        rcloneService, source, sourcePath, target, targetPath, runSettings, logger);

                    if (wouldRemove != null && wouldRemove.Count > runSettings.MaxDeleteLimit)
                    {
                        logger?.LogWarning(
                            "Scheduled run {Task}: not run, it would delete {Count} files and {Limit} are allowed",
                            taskName, wouldRemove.Count, runSettings.MaxDeleteLimit);
                        AppendToLog(logPath, "DriveSync: " + string.Format(
                            CultureInfo.CurrentCulture,
                            Localization.LocalizationManager.Instance["ScheduledRunOverDeleteLimit"],
                            wouldRemove.Count,
                            runSettings.MaxDeleteLimit));
                        WriteList(logPath, Localization.LocalizationManager.Instance["ScheduledRunWouldDelete"], wouldRemove);
                        return 2;
                    }
                }

                var arguments = rcloneService.BuildSyncArguments(
                    source, sourcePath, target, targetPath, syncType,
                    dryRun: false,
                    backupFolderName: folder,
                    settings: runSettings).ToList();
                arguments.AddRange(compareArguments);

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

                // Its speed is kept to the schedule's limits as they change during the run: the
                // hours, a connection that turns metered, the computer left alone. rclone followed
                // only a timetable by itself. A scheduled run is a process of its own, so it has the
                // limit to itself rather than sharing it with the window's transfers.
                var control = new RcloneRemoteControl();
                control.AddArgumentsOnFreePort(arguments);

                var rclone = AppSettings.ResolveRcloneExecutable();

                // Nothing that names a place by a one-letter location name, which rclone would read
                // as a drive of this computer.
                try
                {
                    RcloneGuard.CheckArguments(arguments, rootConfirmed: true);
                }
                catch (RcloneGuardException refused)
                {
                    logger?.LogWarning("Scheduled run {Task}: refused: {Reason}", taskName, refused.Message);
                    AppendToLog(logPath, "DriveSync: " + refused.Message);
                    return 2;
                }

                // Where this run's own lines start in the log, so what it deleted can be read
                // back afterwards from those lines alone.
                long logStart = 0;
                try
                {
                    logStart = File.Exists(logPath) ? new FileInfo(logPath).Length : 0;
                }
                catch (IOException)
                {
                    // Read from the start instead; at worst an earlier run's deletions are listed twice.
                }

                logger?.LogInformation(
                    "Scheduled run {Task}: {Rclone} {Arguments}", taskName, rclone, CommandLog.Of(arguments));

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

                control.AddEnvironment(process.StartInfo);

                process.Start();

                // A schedule with a speed of its own keeps to it alone; otherwise it shares the
                // application's limit with whatever else DriveSync is moving, in the window too.
                var ownSpeed = settings.TryGetValue(OwnSettingsKey, out var own) && own == "1" &&
                               settings.TryGetValue(BandwidthKey, out var speed) &&
                               !string.Equals(speed, BandwidthAsApp, StringComparison.Ordinal);

                using (BandwidthCoordinator.Join(
                           control,
                           "schedule",
                           ownSpeed ? () => SettingsFor(settings) : null,
                           RemoteKinds.ForTransfer($"{source}:{sourcePath}", $"{target}:{targetPath}")))
                {
                    await process.WaitForExitAsync();
                }

                logger?.LogInformation(
                    "Scheduled run {Task} finished with exit code {Code}", taskName, process.ExitCode);

                // What it deleted or set aside, into the list of deleted files, however it ended.
                DeletionLog.RecordSync(
                    ReadFrom(logPath, logStart),
                    DeletionJob.SchedulePrefix + taskName,
                    source, sourcePath, target, targetPath, syncType);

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

        /// <summary>
        /// One run of a schedule that uses rsync, with the guards a run from the window has: the
        /// limit on deletions, kept copies and the list of what it deleted. What rsync says goes into
        /// the schedule's log as it is, where the history reads it like rclone's.
        /// </summary>
        private static async Task<int> RunRsyncAsync(
            string taskName,
            string source,
            string sourcePath,
            string target,
            string targetPath,
            SyncType syncType,
            bool snapshots,
            string folder,
            AppSettings runSettings,
            string logPath,
            IRcloneService rcloneService,
            ILogger? logger)
        {
            var job = new RsyncJob
            {
                SourceRemote = source,
                SourcePath = sourcePath,
                TargetRemote = target,
                TargetPath = targetPath,
                Mode = syncType,
                Snapshots = snapshots,
                KeptFolderName = folder,
                Settings = runSettings
            };

            AppendToLog(logPath, "DriveSync: " + Localization.LocalizationManager.Instance[
                snapshots ? "ScheduledRunRsyncSnapshot" : "ScheduledRunRsync"]);

            try
            {
                var said = await RsyncSync.RunAsync(
                    rcloneService, job, null, System.Threading.CancellationToken.None,
                    rootConfirmed: true, DeletionJob.SchedulePrefix + taskName, taskName);

                AppendRaw(logPath, said);
                ScheduleRecords.NoteSuccess(taskName);
                await rcloneService.PruneKeptFiles(target);
                return 0;
            }
            catch (RunLimitReachedException limit)
            {
                AppendRaw(logPath, limit.Log);
                AppendToLog(logPath, "DriveSync: " + Localization.LocalizationManager.Instance["ScheduledRunStoppedAtTime"]);
                ScheduleRecords.NoteSuccess(taskName);
                await rcloneService.PruneKeptFiles(target);
                return 0;
            }
            catch (RsyncException failed)
            {
                logger?.LogWarning("Scheduled run {Task}: rsync ended with {Code}: {Reason}", taskName, failed.ExitCode, failed.Message);
                AppendRaw(logPath, failed.Log);
                AppendToLog(logPath, "DriveSync: " + failed.Message);
                return failed.StoppedByDeleteLimit ? 2 : 1;
            }
            catch (Exception ex) when (ex is RcloneGuardException or InvalidOperationException)
            {
                logger?.LogWarning("Scheduled run {Task}: not run: {Reason}", taskName, ex.Message);
                AppendToLog(logPath, "DriveSync: " + ex.Message);
                return 2;
            }
        }

        /// <summary>Text into a schedule's log as it is, rsync's own lines that the history reads.</summary>
        private static void AppendRaw(string path, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            try
            {
                File.AppendAllText(path, text.EndsWith("\n", StringComparison.Ordinal) ? text : text + Environment.NewLine);
            }
            catch
            {
                // The run is recorded regardless.
            }
        }

        /// <summary>The text a log file gained from a given length on; all of it when that cannot be had.</summary>
        private static string ReadFrom(string path, long start)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (start > 0 && start <= stream.Length)
                {
                    stream.Seek(start, SeekOrigin.Begin);
                }

                using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
                return reader.ReadToEnd();
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// What a two way sync would remove, from a trial run that changes nothing, each as its
        /// side and path; null when the trial run could not say, which leaves the real run to go
        /// ahead under rclone's own safeguard.
        /// </summary>
        private static async Task<IReadOnlyList<string>?> TwoWayRemovalsAsync(
            IRcloneService rcloneService,
            string source,
            string sourcePath,
            string target,
            string targetPath,
            AppSettings runSettings,
            ILogger? logger)
        {
            try
            {
                var arguments = rcloneService.BuildSyncArguments(
                    source, sourcePath, target, targetPath, SyncType.TwoWay,
                    dryRun: true,
                    settings: runSettings).ToList();
                arguments.Add("-v");
                RcloneGuard.CheckArguments(arguments);

                var rclone = AppSettings.ResolveRcloneExecutable();
                using var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = rclone,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = System.Text.Encoding.UTF8,
                        StandardErrorEncoding = System.Text.Encoding.UTF8,
                        WorkingDirectory = Path.GetDirectoryName(rclone) ?? string.Empty
                    }
                };

                foreach (var argument in arguments)
                {
                    process.StartInfo.ArgumentList.Add(argument);
                }

                process.Start();
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();
                var said = await output + Environment.NewLine + await errors;

                if (process.ExitCode != 0)
                {
                    logger?.LogInformation(
                        "Trial run before a scheduled two way sync ended with {Code}; the run goes ahead", process.ExitCode);
                    return null;
                }

                var preview = SyncChanges.FromTwoWayLog(
                    said,
                    RcloneService.KeepsReplaced(runSettings, source, sourcePath),
                    RcloneService.KeepsReplaced(runSettings, target, targetPath));

                return preview.Changes
                    .Where(change => change.Kind is SyncChangeKind.Deleted or SyncChangeKind.SetAside)
                    .Select(change => string.IsNullOrEmpty(change.Label) ? change.Path : change.Label + ": " + change.Path)
                    .ToList();
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not count what a scheduled two way sync would delete; the run goes ahead");
                return null;
            }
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
