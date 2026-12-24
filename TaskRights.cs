using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
#if !DRIVESYNC_CORE
using System.Windows;
#endif
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
#if !DRIVESYNC_CORE
using DriveSync.WPF.Views;
#endif
using Microsoft.Extensions.Logging;
using TaskSched = Microsoft.Win32.TaskScheduler;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// The rights DriveSync's tasks start it with: those of the person, not an administrator's.
    ///
    /// DriveSync used to run as an administrator always, its start at sign in and every
    /// schedule included, without a prompt. Yet what it runs comes from places any program the
    /// person runs can change without those rights: its copy of rclone in the user's own
    /// folder, the programs and commands in its settings, rclone's settings. Anything running
    /// as the person could have had itself run as an administrator that way, at the next sign
    /// in, without a word. It now runs as the person does, and so do its tasks.
    ///
    /// Tasks made by an older version keep starting it as an administrator until they are
    /// changed, and changing one of those takes an administrator. When DriveSync happens to be
    /// running as one, it puts them right itself; otherwise it asks once, and a start of its own
    /// with <see cref="Argument"/> does it, which Windows asks the person to allow.
    /// </summary>
    public static class TaskRights
    {
        /// <summary>The run level every task of DriveSync's is given.</summary>
        public const TaskSched.TaskRunLevel Level = TaskSched.TaskRunLevel.LUA;

        /// <summary>A start that only lowers the tasks' rights and ends.</summary>
        public const string Argument = "--lower-task-rights";

        private const string SchedulePrefix = "DriveSync_";

        public static bool Requested(IReadOnlyList<string>? arguments) =>
            arguments != null && arguments.Any(a => string.Equals(a, Argument, StringComparison.OrdinalIgnoreCase));

        public static bool IsElevated()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>DriveSync's own tasks still set to start it as an administrator.</summary>
        public static List<string> StillRaised()
        {
            try
            {
                using var service = new TaskSched.TaskService();
                return service.RootFolder.AllTasks
                    .Where(t => IsOurs(t) && t.Definition.Principal.RunLevel == TaskSched.TaskRunLevel.Highest)
                    .Select(t => t.Name)
                    .ToList();
            }
            catch (Exception)
            {
                return new List<string>();
            }
        }

        /// <summary>
        /// Lowers every task of DriveSync's that is still raised, as far as this process may.
        /// Returns those it could not change. Never throws.
        /// </summary>
        public static List<string> Lower(ILogger? logger)
        {
            var left = new List<string>();

            try
            {
                using var service = new TaskSched.TaskService();

                foreach (var task in service.RootFolder.AllTasks.Where(IsOurs).ToList())
                {
                    try
                    {
                        if (task.Definition.Principal.RunLevel != TaskSched.TaskRunLevel.Highest)
                        {
                            continue;
                        }

                        task.Definition.Principal.RunLevel = Level;

                        // Keeps the name, the triggers and every other setting as they were.
                        task.RegisterChanges();
                        logger?.LogInformation("{Task} now starts DriveSync without administrator rights", task.Name);
                    }
                    catch (Exception ex)
                    {
                        left.Add(task.Name);
                        logger?.LogDebug(ex, "{Task} could not be changed from here", task.Name);
                    }
                }
            }
            catch (Exception ex)
            {
                logger?.LogDebug(ex, "Could not look over the scheduled tasks");
            }

            return left;
        }

        /// <summary>
        /// What a start with <see cref="Argument"/> does, as an administrator: the older tasks
        /// moved onto the current way of running, then every one lowered. Snapshots of a drive
        /// that an earlier run could not remove go too, since removing one takes an
        /// administrator, and nothing of DriveSync's runs as one from now on. The exit code is
        /// how many tasks could not be lowered.
        /// </summary>
        public static async Task<int> RunLoweringAsync(IRcloneService? rcloneService, ILogger? logger)
        {
            try
            {
                ScheduledTaskMigration.Run(rcloneService!, logger!);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not move the older scheduled syncs on");
            }

            var left = Lower(logger).Count;

            try
            {
                await LocalSnapshot.CleanUpLeftoversAsync();
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not remove snapshots left by earlier runs");
            }

            return left;
        }

#if !DRIVESYNC_CORE
        /// <summary>
        /// Asks to put right the tasks this process could not, at most once a week if the
        /// answer was no, and does it with a start of DriveSync that Windows asks to allow.
        /// </summary>
        public static async Task OfferToLowerAsync(IReadOnlyCollection<string> raised, ILogger? logger)
        {
            if (raised.Count == 0)
            {
                return;
            }

            var settings = AppSettings.Load();
            if (DateTime.UtcNow - settings.TaskRightsDeclinedUtc < TimeSpan.FromDays(7))
            {
                return;
            }

            var text = LocalizationManager.Instance;
            var answer = ThemedMessageBox.Show(
                string.Format(text["TaskRightsQuestion"], raised.Count, string.Join(", ", raised.Take(6))),
                text["TaskRightsTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (answer != MessageBoxResult.Yes)
            {
                AppSettings.Update(s => s.TaskRightsDeclinedUtc = DateTime.UtcNow);
                return;
            }

            try
            {
                using var process = Process.Start(new ProcessStartInfo(ScheduledRun.CurrentExecutable, Argument)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = Path.GetDirectoryName(ScheduledRun.CurrentExecutable) ?? string.Empty
                });

                if (process != null)
                {
                    await Task.Run(() => process.WaitForExit(120000));
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                // Windows' question was answered no.
                AppSettings.Update(s => s.TaskRightsDeclinedUtc = DateTime.UtcNow);
                return;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not start DriveSync to lower its tasks' rights");
            }

            var still = StillRaised();
            if (still.Count > 0)
            {
                ThemedMessageBox.Show(
                    string.Format(text["TaskRightsNotChanged"], string.Join(", ", still.Take(6))),
                    text["TaskRightsTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

#endif

        /// <summary>
        /// The start at sign in, and the schedules: those named as DriveSync names them whose
        /// action is DriveSync's own, or the older kinds of action the migration moves on.
        /// Another program's task that happens to carry the prefix is never touched.
        /// </summary>
        private static bool IsOurs(TaskSched.Task task)
        {
            try
            {
                var action = task.Definition.Actions.OfType<TaskSched.ExecAction>().FirstOrDefault();
                if (action == null || string.IsNullOrWhiteSpace(action.Path))
                {
                    return false;
                }

                if (string.Equals(task.Name, StartupRegistration.TaskName, StringComparison.OrdinalIgnoreCase))
                {
                    return string.Equals(
                        Path.GetFileName(action.Path.Trim().Trim('"')),
                        Path.GetFileName(ScheduledRun.CurrentExecutable),
                        StringComparison.OrdinalIgnoreCase);
                }

                if (!task.Name.StartsWith(SchedulePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                var program = Path.GetFileNameWithoutExtension(action.Path.Trim().Trim('"'));
                return ScheduledRun.IsOurAction(action) ||
                       program.Equals("powershell", StringComparison.OrdinalIgnoreCase) ||
                       program.Equals("pwsh", StringComparison.OrdinalIgnoreCase) ||
                       program.Equals("rclone", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }
}
