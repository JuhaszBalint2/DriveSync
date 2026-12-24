using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using TaskSched = Microsoft.Win32.TaskScheduler;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// What the uninstaller asks DriveSync to take away before its files go: everything outside
    /// its own folder that would otherwise point at a program no longer there.
    ///
    /// The "Sync with DriveSync" entry on Explorer's folder menu would stay and do nothing when
    /// clicked, and the task that starts DriveSync at sign in would fail at every sign in. A
    /// schedule would fail at every run, so they go too, unless the uninstaller was told to keep
    /// them, as for someone reinstalling: a new installation points kept schedules at itself
    /// the first time it starts.
    ///
    /// The user's settings, jobs, logs and rclone's own settings, with every sign in, are left
    /// alone: they are the user's, and a later installation picks them up again.
    /// </summary>
    public static class UninstallCleanup
    {
        /// <summary>The argument the uninstaller starts DriveSync with.</summary>
        public const string Argument = "--uninstall-cleanup";

        /// <summary>Leave the schedules in place.</summary>
        public const string KeepSchedulesArgument = "--keep-schedules";

        public static bool Requested(IReadOnlyList<string> arguments) =>
            arguments != null && arguments.Any(a => string.Equals(a, Argument, StringComparison.OrdinalIgnoreCase));

        /// <summary>Carries it out. Always 0: nothing here may stop the uninstall.</summary>
        public static int Run(IReadOnlyList<string> arguments, ILogger? logger)
        {
            Try(() => ExplorerMenu.Apply(false, logger), "the Explorer menu entry", logger);
            Try(() => StartupRegistration.Apply(false, logger), "the task that starts DriveSync at sign in", logger);

            var keep = arguments != null &&
                       arguments.Any(a => string.Equals(a, KeepSchedulesArgument, StringComparison.OrdinalIgnoreCase));

            if (!keep)
            {
                Try(() => RemoveSchedules(logger), "the schedules", logger);
            }

            return 0;
        }

        /// <summary>
        /// The schedules this application carries out: tasks that start DriveSync for a sync or
        /// a check. Not other tasks sharing the name, such as an older version's helpers, and
        /// not schedules from before that start rclone directly, which go on working without
        /// DriveSync.
        /// </summary>
        public static IReadOnlyList<TaskSched.Task> OurSchedules(TaskSched.TaskService service) =>
            service.RootFolder.AllTasks
                .Where(task => task.Name.StartsWith("DriveSync_", StringComparison.OrdinalIgnoreCase) && StartsDriveSync(task))
                .ToList();

        private static bool StartsDriveSync(TaskSched.Task task)
        {
            try
            {
                return task.Definition.Actions.OfType<TaskSched.ExecAction>().Any(ScheduledRun.IsOurAction);
            }
            catch
            {
                return false;
            }
        }

        private static void RemoveSchedules(ILogger? logger)
        {
            using var service = new TaskSched.TaskService();

            foreach (var task in OurSchedules(service))
            {
                try
                {
                    task.Folder.DeleteTask(task.Name, false);
                    logger?.LogInformation("Removed the schedule {Task} while uninstalling", task.Name);
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Could not remove the schedule {Task} while uninstalling", task.Name);
                }
            }
        }

        private static void Try(Action action, string what, ILogger? logger)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not remove {What} while uninstalling", what);
            }
        }
    }
}
