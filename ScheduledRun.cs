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
                var data = task?.Definition?.Data;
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

        /// <summary>
        /// The settings a run uses: the user's, with the schedule's own choices laid over them
        /// when the schedule has its own. Only the three a schedule can differ in are taken
        /// from it; everything else, how many transfers or how much bandwidth, stays shared.
        /// </summary>
        public static AppSettings SettingsFor(IReadOnlyDictionary<string, string> state)
        {
            var settings = AppSettings.Load();

            if (state == null ||
                !state.TryGetValue(OwnSettingsKey, out var own) || own != "1")
            {
                return settings;
            }

            if (state.TryGetValue(KeepReplacedKey, out var keep))
            {
                settings.BackupReplacedFiles = keep == "1";
            }

            if (state.TryGetValue(MaxDeleteKey, out var limit) &&
                int.TryParse(limit, NumberStyles.Integer, CultureInfo.InvariantCulture, out var max) && max >= 0)
            {
                settings.MaxDeleteLimit = max;
            }

            if (state.TryGetValue(ExcludedKey, out var excluded))
            {
                settings.ExcludedPaths = SplitList(excluded);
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

                var logPath = ScheduledTaskMigration.ScheduledLogPath(taskName);
                Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);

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

                // Awaited here, unlike after a sync from the window: this process ends as soon
                // as the run does, and would take an unfinished tidy-up with it.
                await rcloneService.PruneKeptFiles(target);

                return process.ExitCode;
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Scheduled run {Task} could not be carried out", taskName);
                return 1;
            }
        }
    }
}
