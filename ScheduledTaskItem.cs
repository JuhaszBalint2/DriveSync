using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.WPF.Localization;
using ScheduledTask = Microsoft.Win32.TaskScheduler.Task;
using TaskState = Microsoft.Win32.TaskScheduler.TaskState;

namespace DriveSync.WPF.ViewModels
{
    /// <summary>
    /// One scheduled sync as shown in the management list. Reads everything it needs from
    /// the Windows task up front so the list does not keep the TaskService alive.
    /// </summary>
    public partial class ScheduledTaskItem : ObservableObject
    {
        // Task Scheduler reports these as the "last result" of a task.
        private const int ResultSuccess = 0;
        private const int ResultRunning = 0x00041301;
        private const int ResultNeverRun = 0x00041303;
        private const int ResultTerminated = 0x00041306;

        private ScheduledTaskItem(string name)
        {
            Name = name;
        }

        /// <summary>The Windows task name, used to find it again for run/delete.</summary>
        public string Name { get; }

        /// <summary>The readable summary stored on the task when it was created.</summary>
        public string Description { get; private set; } = string.Empty;

        public string NextRunText { get; private set; } = "-";
        public string LastRunText { get; private set; } = "-";
        public string LastResultText { get; private set; } = string.Empty;
        public string StateText { get; private set; } = string.Empty;

        /// <summary>Drives the warning colour on the result line.</summary>
        public bool LastRunFailed { get; private set; }

        public bool IsRunning { get; private set; }

        /// <summary>A check of two places rather than a sync.</summary>
        public bool IsCheck { get; private set; }

        [ObservableProperty]
        private bool isEnabled;

        public static ScheduledTaskItem FromTask(ScheduledTask task)
        {
            var item = new ScheduledTaskItem(task.Name);

            var description = string.Empty;
            try
            {
                description = task.Definition.RegistrationInfo.Description ?? string.Empty;
            }
            catch
            {
                // A task we cannot read the definition of still deserves a row.
            }

            item.Description = string.IsNullOrWhiteSpace(description) ? task.Name : description;
            item.NextRunText = FormatNextRun(task);
            item.LastRunText = FormatLastRun(task);

            var state = SafeState(task);
            item.IsRunning = state == TaskState.Running;
            item.StateText = StateLabel(state);
            item.IsEnabled = state != TaskState.Disabled;

            var result = SafeResult(task);
            item.LastResultText = ResultLabel(result);
            item.LastRunFailed = result != ResultSuccess
                                 && result != ResultRunning
                                 && result != ResultNeverRun;

            // A run that chose not to sync ends without an error too, and is not a success.
            var skipped = result == ResultSuccess &&
                DriveSync.WPF.Services.ScheduleRecords.LastRunWasSkipped(
                    DriveSync.WPF.Services.ScheduleRecords.Read(task.Name), SafeLastRun(task));

            if (skipped)
            {
                item.LastResultText = LocalizationManager.Instance["TaskResultSkippedMetered"];
            }

            // A check says what it found in words, not as a failure code: finding differences is
            // its job, and the number is in its record.
            if (DriveSync.WPF.Services.ScheduledRun.IsCheckSchedule(task))
            {
                item.IsCheck = true;
                var record = DriveSync.WPF.Services.ScheduleRecords.Read(task.Name);

                if (result == DriveSync.WPF.Services.ScheduledRun.CheckMatched && !skipped)
                {
                    item.LastResultText = LocalizationManager.Instance["CheckResultMatched"];
                }
                else if (result == DriveSync.WPF.Services.ScheduledRun.CheckFoundDifferences)
                {
                    item.LastResultText = string.Format(
                        LocalizationManager.Instance["CheckResultDifferences"], record?.LastCheckProblems ?? 0);
                }
                else if (result == DriveSync.WPF.Services.ScheduledRun.CheckCouldNotCompare)
                {
                    item.LastResultText = LocalizationManager.Instance["CheckResultCouldNotCompare"];
                }
            }

            return item;
        }

        private static DateTime SafeLastRun(ScheduledTask task)
        {
            try { return task.LastRunTime; }
            catch { return DateTime.MinValue; }
        }

        private static TaskState SafeState(ScheduledTask task)
        {
            try { return task.State; }
            catch { return TaskState.Unknown; }
        }

        private static int SafeResult(ScheduledTask task)
        {
            try { return task.LastTaskResult; }
            catch { return ResultNeverRun; }
        }

        /// <summary>
        /// A task with no upcoming trigger reports a sentinel date, or throws on some
        /// systems, so both are treated as "nothing scheduled".
        /// </summary>
        private static string FormatNextRun(ScheduledTask task)
        {
            try
            {
                var next = task.NextRunTime;
                return next > new DateTime(2000, 1, 1)
                    ? next.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture)
                    : "-";
            }
            catch
            {
                return "-";
            }
        }

        /// <summary>A task that has never run reports 1999-11-30.</summary>
        private static string FormatLastRun(ScheduledTask task)
        {
            try
            {
                var last = task.LastRunTime;
                return last > new DateTime(2000, 1, 1)
                    ? last.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture)
                    : "-";
            }
            catch
            {
                return "-";
            }
        }

        private static string StateLabel(TaskState state)
        {
            var key = state switch
            {
                TaskState.Running => "TaskStateRunning",
                TaskState.Disabled => "TaskStateDisabled",
                TaskState.Queued => "TaskStateQueued",
                TaskState.Ready => "TaskStateReady",
                _ => "TaskStateUnknown"
            };
            return LocalizationManager.Instance[key];
        }

        private static string ResultLabel(int result)
        {
            return result switch
            {
                ResultSuccess => LocalizationManager.Instance["TaskResultSuccess"],
                ResultRunning => LocalizationManager.Instance["TaskStateRunning"],
                ResultNeverRun => LocalizationManager.Instance["TaskResultNeverRun"],
                ResultTerminated => LocalizationManager.Instance["TaskResultTerminated"],
                _ => string.Format(
                    LocalizationManager.Instance["TaskResultFailed"],
                    "0x" + result.ToString("X8", CultureInfo.InvariantCulture))
            };
        }
    }
}
