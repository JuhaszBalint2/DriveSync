using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Once a week, what DriveSync did: how many runs, how much they moved, which failed, and which
    /// schedules have fallen behind. A Windows notification always, when it is switched on; the
    /// email and web address set up for alerts as well, when asked for.
    ///
    /// A backup that quietly stopped is the thing nobody notices until the day it is needed. A
    /// failure raises an alert when it happens; this is the reminder that comes when nothing at
    /// all has happened, which raises nothing.
    /// </summary>
    public static class WeeklyReport
    {
        public sealed class Report
        {
            public string Title { get; init; } = string.Empty;
            public string Summary { get; init; } = string.Empty;
            public string Body { get; init; } = string.Empty;
            public bool AnyFailed { get; init; }
        }

        private static string Text(string key) => LocalizationManager.Instance[key];

        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

        /// <summary>
        /// Sends the report if a week has gone by since the last. The first time there is no last,
        /// the week starts counting now instead, so the first report covers a whole week.
        /// Never throws.
        /// </summary>
        public static async Task SendIfDueAsync(NotificationService? notifications, ILogger? logger)
        {
            if (!await Gate.WaitAsync(0))
            {
                return;
            }

            try
            {
                var settings = AppSettings.Load();
                if (!settings.WeeklyReport)
                {
                    return;
                }

                if (settings.LastWeeklyReportUtc == DateTime.MinValue)
                {
                    AppSettings.Update(s => s.LastWeeklyReportUtc = DateTime.UtcNow);
                    return;
                }

                if (DateTime.UtcNow - settings.LastWeeklyReportUtc < TimeSpan.FromDays(7))
                {
                    return;
                }

                // Noted first: a report that cannot be sent is not tried again every few hours.
                AppSettings.Update(s => s.LastWeeklyReportUtc = DateTime.UtcNow);
                await SendAsync(settings, notifications, logger);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not send the weekly report");
            }
            finally
            {
                Gate.Release();
            }
        }

        /// <summary>Sends this week's report now, as the button in Settings does. Returns what could not be sent.</summary>
        public static async Task<IReadOnlyList<string>> SendAsync(AppSettings settings, NotificationService? notifications, ILogger? logger)
        {
            var report = await Task.Run(() => Build(DateTime.UtcNow.AddDays(-7)));

            notifications?.ShowNotice(report.Title, report.Summary);

            if (settings.WeeklyReportByAlert && (Alerts.HasEmail(settings) || Alerts.HasWebhook(settings)))
            {
                var problems = await Alerts.SendAsync(settings, report.Title, report.Body, report.AnyFailed, CancellationToken.None);
                foreach (var problem in problems)
                {
                    logger?.LogWarning("The weekly report could not be sent: {Problem}", problem);
                }

                return problems;
            }

            return Array.Empty<string>();
        }

        /// <summary>The report of the runs since the given moment. Reads only.</summary>
        public static Report Build(DateTime fromUtc)
        {
            var culture = FriendlyTime.Culture;
            var runs = RunLedger.Since(fromUtc).Where(r => r.IsSync).ToList();
            var failed = runs.Where(r => r.Outcome == RunRecord.Failed).ToList();
            var bytes = runs.Sum(r => r.Bytes);

            IReadOnlyList<OverdueSchedule> behind;
            try
            {
                behind = OverdueSchedules.Find(DateTime.UtcNow);
            }
            catch (Exception)
            {
                behind = Array.Empty<OverdueSchedule>();
            }

            string summary;
            if (runs.Count == 0)
            {
                summary = Text("WeeklyNoRuns");
            }
            else if (failed.Count == 0)
            {
                summary = string.Format(culture, Text("WeeklyAllWell"), runs.Count, RemoteEntry.FormatSize(bytes));
            }
            else
            {
                summary = string.Format(culture, Text("WeeklySomeFailed"), runs.Count, RemoteEntry.FormatSize(bytes), failed.Count);
            }

            if (behind.Count > 0)
            {
                summary += " " + (behind.Count == 1
                    ? Text("WeeklyOneBehind")
                    : string.Format(culture, Text("WeeklyManyBehind"), behind.Count));
            }

            var body = new StringBuilder();
            body.AppendLine(string.Format(culture, Text("WeeklyPeriod"),
                fromUtc.ToLocalTime().ToString("D", culture), DateTime.Now.ToString("D", culture)));
            body.AppendLine();
            body.AppendLine(summary);

            if (runs.Count > 0)
            {
                body.AppendLine();
                body.AppendLine(string.Format(culture, Text("WeeklyFigures"),
                    runs.Count(r => r.Outcome == RunRecord.Succeeded),
                    failed.Count,
                    runs.Count(r => r.Outcome == RunRecord.Cancelled),
                    runs.Sum(r => r.Files).ToString("N0", culture),
                    RemoteEntry.FormatSize(bytes)));
            }

            if (failed.Count > 0)
            {
                body.AppendLine();
                body.AppendLine(Text("WeeklyFailedHeading"));
                foreach (var run in failed.OrderByDescending(r => r.EndedUtc).Take(10))
                {
                    body.AppendLine("  • " + FriendlyTime.When(run.EndedUtc) + ": " + run.Source + " → " + run.Target);
                }
            }

            if (behind.Count > 0)
            {
                body.AppendLine();
                body.AppendLine(Text("WeeklyBehindHeading"));
                foreach (var schedule in behind.Take(10))
                {
                    body.AppendLine("  • " + schedule.Description + " (" + (schedule.LastSuccess.HasValue
                        ? string.Format(culture, Text("OverdueLastCompleted"),
                            FriendlyTime.When(schedule.LastSuccess.Value.ToUniversalTime()),
                            Math.Max(0, (int)(DateTime.Now - schedule.LastSuccess.Value).TotalDays)).TrimEnd('.')
                        : Text("OverdueNeverCompleted").TrimEnd('.')) + ")");
                }
            }

            var byTarget = runs.Where(r => r.Bytes > 0)
                .GroupBy(r => ViewModels.MainViewModel.TargetName(r.Target), StringComparer.OrdinalIgnoreCase)
                .Select(g => (Name: g.Key, Bytes: g.Sum(r => r.Bytes)))
                .OrderByDescending(g => g.Bytes)
                .Take(5)
                .ToList();
            if (byTarget.Count > 0)
            {
                body.AppendLine();
                body.AppendLine(Text("WeeklyByTargetHeading"));
                foreach (var target in byTarget)
                {
                    body.AppendLine("  • " + target.Name + ": " + RemoteEntry.FormatSize(target.Bytes));
                }
            }

            return new Report
            {
                Title = Text("WeeklyTitle"),
                Summary = summary,
                Body = body.ToString().TrimEnd(),
                AnyFailed = failed.Count > 0 || behind.Count > 0
            };
        }
    }
}
