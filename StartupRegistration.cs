using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using Microsoft.Extensions.Logging;
using TaskSched = Microsoft.Win32.TaskScheduler;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Starts the application when the user signs in to Windows, if they asked for that.
    ///
    /// A task that runs at sign in, rather than the Run key in the registry: the application
    /// used to ask for administrator rights, which Windows will not grant a program started
    /// from the Run key, and the task is what every existing installation already has. It now
    /// starts the application with the person's own rights; see <see cref="TaskRights"/>.
    ///
    /// Its name deliberately does not start with the prefix the schedules use, so it is never
    /// listed among them, read as a sync's result, or touched by the schedule migration.
    /// </summary>
    public static class StartupRegistration
    {
        public const string TaskName = "DriveSync-StartAtLogon";

        /// <summary>
        /// Makes the sign in task match the setting: present and pointing at this copy of the
        /// application when it is on, absent when it is off. Does nothing when it already
        /// matches, so it is cheap to call at every start, which is also how a moved
        /// installation repairs it. Never throws.
        /// </summary>
        public static void Apply(bool enabled, ILogger? logger)
        {
            try
            {
                using var service = new TaskSched.TaskService();
                var existing = service.GetTask(TaskName);

                if (!enabled)
                {
                    if (existing != null)
                    {
                        service.RootFolder.DeleteTask(TaskName, false);
                        logger?.LogInformation("No longer starting with Windows");
                    }

                    return;
                }

                var executable = ScheduledRun.CurrentExecutable;

                if (existing != null && Matches(existing, executable))
                {
                    return;
                }

                // Another copy of DriveSync that is still there keeps the task: only a copy that
                // has gone, a moved installation, is replaced by this one. Otherwise every start
                // of a second copy, one being tried out beside the installed one, took it over.
                if (existing != null && StartsCopyThatExists(existing))
                {
                    return;
                }

                var definition = service.NewTask();
                definition.RegistrationInfo.Description = "Starts DriveSync when you sign in to Windows.";
                definition.Principal.LogonType = TaskSched.TaskLogonType.InteractiveToken;
                definition.Principal.RunLevel = TaskRights.Level;

                definition.Triggers.Add(new TaskSched.LogonTrigger
                {
                    UserId = WindowsIdentity.GetCurrent().Name,

                    // A little after sign in, so the network is usually up by the time the
                    // application asks each location how much room it has.
                    Delay = TimeSpan.FromSeconds(20)
                });

                definition.Actions.Add(new TaskSched.ExecAction(
                    executable, null, Path.GetDirectoryName(executable)));

                // Task Scheduler's own defaults suit a job, not an application left open: it
                // would refuse to start on battery and end the application after three days.
                definition.Settings.DisallowStartIfOnBatteries = false;
                definition.Settings.StopIfGoingOnBatteries = false;
                definition.Settings.ExecutionTimeLimit = TimeSpan.Zero;
                definition.Settings.MultipleInstances = TaskSched.TaskInstancesPolicy.IgnoreNew;

                service.RootFolder.RegisterTaskDefinition(
                    TaskName,
                    definition,
                    TaskSched.TaskCreation.CreateOrUpdate,
                    null,
                    null,
                    TaskSched.TaskLogonType.InteractiveToken);

                logger?.LogInformation("Starting with Windows from {Executable}", executable);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not change whether the application starts with Windows");
            }
        }

        private static bool StartsCopyThatExists(TaskSched.Task task)
        {
            try
            {
                var path = task.Definition.Actions.OfType<TaskSched.ExecAction>().FirstOrDefault()?.Path?.Trim().Trim('"');
                return !string.IsNullOrEmpty(path) && File.Exists(path) &&
                       string.Equals(Path.GetFileName(path), Path.GetFileName(ScheduledRun.CurrentExecutable), StringComparison.OrdinalIgnoreCase) &&
                       !string.Equals(Path.GetFullPath(path), Path.GetFullPath(ScheduledRun.CurrentExecutable), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool Matches(TaskSched.Task task, string executable)
        {
            try
            {
                var action = task.Definition.Actions.OfType<TaskSched.ExecAction>().FirstOrDefault();

                return action != null &&
                       string.IsNullOrWhiteSpace(action.Arguments) &&
                       string.Equals(
                           Path.GetFullPath(action.Path.Trim().Trim('"')),
                           Path.GetFullPath(executable),
                           StringComparison.OrdinalIgnoreCase) &&
                       task.Definition.Principal.RunLevel == TaskRights.Level;
            }
            catch
            {
                return false;
            }
        }
    }
}
