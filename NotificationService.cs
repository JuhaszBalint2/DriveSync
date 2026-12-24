using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Toolkit.Uwp.Notifications;
using Microsoft.Win32.TaskScheduler;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Shows Windows toast notifications for sync outcomes.
    ///
    /// A scheduled sync runs rclone directly, with DriveSync closed, so nothing can be
    /// raised at the moment it finishes. Instead <see cref="ReportScheduledFailures"/>
    /// looks at what the schedules did while the app was away and reports anything that
    /// failed, which is the question a backup tool actually needs to answer.
    /// </summary>
    public class NotificationService
    {
        private const string TaskNamePrefix = "DriveSync_";
        private const int ResultSuccess = 0;
        private const int ResultRunning = 0x00041301;
        private const int ResultNeverRun = 0x00041303;

        private readonly ILogger<NotificationService> _logger;

        public NotificationService(ILogger<NotificationService> logger)
        {
            _logger = logger;
        }

        private static bool Enabled
        {
            get
            {
                try
                {
                    return AppSettings.Load().ShowNotifications;
                }
                catch
                {
                    return true;
                }
            }
        }

        public void ShowSyncSucceeded(string detail)
        {
            Show(LocalizationManager.Instance["NotifySyncCompleteTitle"], detail);
        }

        public void ShowSyncFailed(string detail)
        {
            Show(LocalizationManager.Instance["NotifySyncFailedTitle"], detail);
        }

        /// <summary>Anything else worth a notification, with its own heading.</summary>
        public void ShowNotice(string title, string message)
        {
            Show(title, message);
        }

        /// <summary>
        /// Reports scheduled runs that failed since the last time this ran. The watermark
        /// is stored in settings so the same failure is not announced on every launch.
        /// </summary>
        public void ReportScheduledFailures()
        {
            if (!Enabled)
            {
                return;
            }

            try
            {
                var settings = AppSettings.Load();
                var since = settings.LastScheduledCheckUtc;
                var failures = new List<string>();
                var checksWithDifferences = new List<string>();
                var newest = since;

                using (var service = new TaskService())
                {
                    // Sync schedules only. A helper task sharing the name, such as an older
                    // version's wake-up task, was reported as a failed sync every time it ended
                    // with a code of its own.
                    var ours = service.RootFolder.AllTasks
                        .Where(t => t.Name.StartsWith(TaskNamePrefix, StringComparison.OrdinalIgnoreCase) &&
                                    ScheduledRun.IsSyncSchedule(t));

                    foreach (var task in ours)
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
                            continue;
                        }

                        // 1999-11-30 is what Task Scheduler reports for "never run".
                        if (lastRun <= new DateTime(2000, 1, 1))
                        {
                            continue;
                        }

                        var lastRunUtc = lastRun.ToUniversalTime();
                        if (lastRunUtc > newest)
                        {
                            newest = lastRunUtc;
                        }

                        if (lastRunUtc <= since)
                        {
                            continue;
                        }

                        // A check that found differences is told as what it is, not as a failure.
                        if (result == ScheduledRun.CheckFoundDifferences && ScheduledRun.IsCheckSchedule(task))
                        {
                            checksWithDifferences.Add(DescribeTask(task));
                        }
                        else if (result != ResultSuccess && result != ResultRunning && result != ResultNeverRun)
                        {
                            failures.Add(DescribeTask(task));
                        }
                    }
                }

                if (newest > since)
                {
                    // Only this one setting, on the settings as they are now: saving the whole copy
                    // read at the start put back anything saved meanwhile.
                    AppSettings.Update(fresh =>
                    {
                        if (newest > fresh.LastScheduledCheckUtc)
                        {
                            fresh.LastScheduledCheckUtc = newest;
                        }
                    });
                }

                if (checksWithDifferences.Count > 0)
                {
                    Show(
                        LocalizationManager.Instance["NotifyCheckDifferencesTitle"],
                        string.Format(
                            LocalizationManager.Instance["NotifyCheckDifferencesBody"],
                            checksWithDifferences.Count,
                            string.Join(", ", checksWithDifferences.Take(3))));
                }

                if (failures.Count == 0)
                {
                    return;
                }

                Show(
                    LocalizationManager.Instance["NotifyScheduledFailedTitle"],
                    string.Format(
                        LocalizationManager.Instance["NotifyScheduledFailedBody"],
                        failures.Count,
                        string.Join(", ", failures.Take(3))));
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not check scheduled task results");
            }
        }

        private static string DescribeTask(Microsoft.Win32.TaskScheduler.Task task)
        {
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

        private void Show(string title, string message)
        {
            if (!Enabled)
            {
                return;
            }

            try
            {
                new ToastContentBuilder()
                    .AddText(title)
                    .AddText(message)
                    .Show();
            }
            catch (Exception ex)
            {
                // Toasts need the app to be registered with Windows, which can fail on
                // locked-down machines. Never let that surface as an application error.
                _logger.LogDebug(ex, "Could not show a toast notification");
            }
        }
    }
}
