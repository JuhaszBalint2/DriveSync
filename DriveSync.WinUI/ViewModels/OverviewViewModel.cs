using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using TaskSched = Microsoft.Win32.TaskScheduler;

namespace DriveSync.WinUI.ViewModels
{
    /// <summary>Glyphs of Segoe Fluent Icons, Windows 11's own icon font.</summary>
    public static class Glyphs
    {
        public const string Succeeded = "\uE930";   // CompletedSolid
        public const string Failed = "\uEA39";      // ErrorBadge
        public const string Cancelled = "\uE711";   // Cancel
        public const string NotRun = "\uEA3A";      // StatusCircleRing
        public const string Warning = "\uE7BA";     // Warning
        public const string Calendar = "\uE787";    // Calendar
    }

    /// <summary>One finished run as a row of a list.</summary>
    public sealed class RunRow
    {
        public string When { get; init; } = string.Empty;
        public string What { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public string Outcome { get; init; } = string.Empty;
        public string Glyph { get; init; } = Glyphs.Succeeded;
        public bool IsFailed { get; init; }
        public bool IsCancelled { get; init; }
        public string Data { get; init; } = string.Empty;
        public string Line => Outcome + " · " + When + (Detail.Length > 0 ? " · " + Detail : string.Empty);
    }

    /// <summary>One saved job as the home page shows it.</summary>
    public sealed class JobRow
    {
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string Route { get; init; } = string.Empty;
        public string FullRoute { get; init; } = string.Empty;
        public string LastRun { get; init; } = string.Empty;
        public string Glyph { get; init; } = Glyphs.NotRun;
        public bool? Succeeded { get; init; }
    }

    /// <summary>One schedule as the home page shows it.</summary>
    public sealed class ScheduleRow
    {
        public string Description { get; init; } = string.Empty;
        public string NextRun { get; init; } = string.Empty;
        public string LastResult { get; init; } = string.Empty;
        public bool IsProblem { get; init; }
        public bool IsEnabled { get; init; }
        public string NextLine => L("HomeNextLabel") + " " + NextRun;

        private static string L(string key) => LocalizationManager.Instance[key];
    }

    /// <summary>A column of the chart: its height as a share of the axis, and what it stands for.</summary>
    public sealed class ChartBar
    {
        public double Ratio { get; init; }
        public string Label { get; init; } = string.Empty;
        public string Tip { get; init; } = string.Empty;
    }

    /// <summary>One row of a ranked list: a name, its bar as a share of the largest, and its figure.</summary>
    public sealed class RankBar
    {
        public string Name { get; init; } = string.Empty;
        public double Ratio { get; init; }
        public string Value { get; init; } = string.Empty;
    }

    /// <summary>
    /// The home page and the statistics, read from what DriveSync keeps: the record of runs, the
    /// saved jobs, the schedules and their records. Only ever read; nothing here changes anything.
    /// The same figures, worked out the same way, as the WPF app's MainViewModel.Shell.
    /// </summary>
    public sealed partial class OverviewViewModel : ObservableObject
    {
        private static string Text(string key) => LocalizationManager.Instance[key];

        private static CultureInfo Culture => FriendlyTime.Culture;

        // ================================================================== home

        [ObservableProperty] private string _homeHeadline = string.Empty;
        [ObservableProperty] private string _homeDetail = string.Empty;
        [ObservableProperty] private bool _homeNeedsAttention;
        [ObservableProperty] private string _weekRuns = "–";
        [ObservableProperty] private string _weekData = "–";
        [ObservableProperty] private string _weekSuccess = "–";
        [ObservableProperty] private bool _weekHadFailures;
        [ObservableProperty] private string _nextRun = "–";
        [ObservableProperty] private string _nextRunDetail = string.Empty;

        public ObservableCollection<JobRow> Jobs { get; } = new();
        public ObservableCollection<ScheduleRow> Schedules { get; } = new();
        public ObservableCollection<RunRow> RecentRuns { get; } = new();

        public async Task RefreshHomeAsync()
        {
            var (week, jobs, schedules, overdue) = await Task.Run(() =>
                (RunLedger.Since(DateTime.UtcNow.AddDays(-7)),
                 Safe(() => SavedJobStore.Load(), new List<SavedJob>()),
                 Safe(ReadSchedules, new List<ScheduleRow>()),
                 Safe(() => OverdueSchedules.Find(DateTime.UtcNow), (IReadOnlyList<OverdueSchedule>)Array.Empty<OverdueSchedule>())));

            var syncs = week.Where(r => r.IsSync).ToList();
            var failedRuns = syncs.Count(r => r.Outcome == RunRecord.Failed);
            var finished = syncs.Count(r => r.Outcome != RunRecord.Cancelled);
            var bytes = syncs.Sum(r => r.Bytes);

            WeekRuns = syncs.Count.ToString(Culture);
            WeekData = RemoteEntry.FormatSize(bytes);
            WeekSuccess = finished == 0 ? "–" : string.Format(Culture, "{0:0}%", 100.0 * (finished - failedRuns) / finished);
            WeekHadFailures = failedRuns > 0;

            Jobs.Clear();
            foreach (var job in jobs)
            {
                Jobs.Add(new JobRow
                {
                    Id = job.Id,
                    Name = job.Name,
                    Route = job.ShortRoute,
                    FullRoute = job.Route,
                    LastRun = job.LastRunUtc is DateTime at
                        ? string.Format(Text("HomeLastRun"), FriendlyTime.When(DateTime.SpecifyKind(at, DateTimeKind.Utc)))
                        : Text("HomeNeverRun"),
                    Glyph = job.LastRunSucceeded switch { true => Glyphs.Succeeded, false => Glyphs.Failed, _ => Glyphs.NotRun },
                    Succeeded = job.LastRunSucceeded
                });
            }

            Schedules.Clear();
            foreach (var schedule in schedules)
            {
                Schedules.Add(schedule);
            }

            var next = schedules.FirstOrDefault(s => s.IsEnabled && !string.IsNullOrEmpty(s.NextRun));
            NextRun = next?.NextRun ?? "–";
            NextRunDetail = next?.Description ?? Text(schedules.Count == 0 ? "HomeNoSchedules" : "HomeNoNextRun");

            RecentRuns.Clear();
            foreach (var run in syncs.OrderByDescending(r => r.EndedUtc).Take(6))
            {
                RecentRuns.Add(Row(run));
            }

            var failedJobs = jobs.Where(j => j.LastRunSucceeded == false).Select(j => j.Name).ToList();
            var attention = failedJobs.Count + overdue.Count + (failedRuns > 0 ? 1 : 0);
            HomeNeedsAttention = attention > 0;

            if (attention > 0)
            {
                HomeHeadline = attention == 1 ? Text("HomeAttentionOne") : string.Format(Culture, Text("HomeAttentionMany"), attention);
                var parts = new List<string>();
                parts.AddRange(failedJobs.Take(2).Select(name => string.Format(Text("HomeJobFailed"), name)));
                parts.AddRange(overdue.Take(2).Select(o => string.Format(Text("HomeScheduleBehind"), o.Description)));
                if (failedRuns > 0)
                {
                    parts.Add(string.Format(Culture, Text(failedRuns == 1 ? "HomeRunFailedOne" : "HomeRunsFailed"), failedRuns));
                }

                HomeDetail = string.Join("  ·  ", parts);
            }
            else if (jobs.Count == 0 && schedules.Count == 0 && syncs.Count == 0)
            {
                HomeHeadline = Text("HomeNothingYet");
                HomeDetail = Text("HomeNothingYetDetail");
            }
            else
            {
                HomeHeadline = Text("HomeAllWell");
                HomeDetail = syncs.Count == 0
                    ? Text("HomeAllWellNoRuns")
                    : string.Format(Culture, Text("HomeAllWellDetail"), syncs.Count, RemoteEntry.FormatSize(bytes));
            }
        }

        private static T Safe<T>(Func<T> read, T otherwise)
        {
            try
            {
                return read();
            }
            catch (Exception)
            {
                return otherwise;
            }
        }

        /// <summary>DriveSync's schedules, soonest next run first. Only read.</summary>
        private static List<ScheduleRow> ReadSchedules()
        {
            var found = new List<(DateTime Next, ScheduleRow Row)>();
            using var service = new TaskSched.TaskService();

            foreach (var task in service.RootFolder.AllTasks.Where(t => t.Name.StartsWith("DriveSync_", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var action = task.Definition.Actions.OfType<TaskSched.ExecAction>().FirstOrDefault();
                    if (action == null || !ScheduledRun.IsOurAction(action))
                    {
                        continue;
                    }

                    var never = new DateTime(2000, 1, 1);
                    var next = task.Enabled ? task.NextRunTime : DateTime.MinValue;
                    string last;
                    var problem = false;

                    if (task.LastRunTime <= never)
                    {
                        last = Text("ScheduleNeverRan");
                    }
                    else if (task.LastTaskResult == 0)
                    {
                        last = string.Format(Text("ScheduleLastSucceeded"), FriendlyTime.When(task.LastRunTime.ToUniversalTime()));
                    }
                    else
                    {
                        problem = true;
                        last = string.Format(Text("ScheduleLastFailed"), FriendlyTime.When(task.LastRunTime.ToUniversalTime()));
                    }

                    found.Add((next <= never ? DateTime.MaxValue : next, new ScheduleRow
                    {
                        Description = OverdueSchedules.Describe(task),
                        NextRun = !task.Enabled ? Text("ScheduleOff") : next <= never ? string.Empty : FriendlyTime.When(next.ToUniversalTime()),
                        LastResult = last,
                        IsProblem = problem,
                        IsEnabled = task.Enabled
                    }));
                }
                catch (Exception)
                {
                    // A task that cannot be read is left out, not the rest.
                }
            }

            return found.OrderBy(f => f.Next).Select(f => f.Row).ToList();
        }

        private static string Place(string place)
        {
            if (string.IsNullOrEmpty(place))
            {
                return string.Empty;
            }

            var colon = place.IndexOf(':');
            if (colon < 0)
            {
                return place;
            }

            var remote = place.Substring(0, colon);
            var last = place.Substring(colon + 1).Trim('/').Split('/').LastOrDefault(p => p.Length > 0);
            return string.IsNullOrEmpty(last) ? remote : remote + " › " + last;
        }

        private static RunRow Row(RunRecord run)
        {
            var failed = run.Outcome == RunRecord.Failed;
            var cancelled = run.Outcome == RunRecord.Cancelled;
            var from = Place(run.Source).Trim(':');
            var to = Place(run.Target).Trim(':');
            var what = run.Kind != RunRecord.Manual && !string.IsNullOrEmpty(run.Name)
                ? (run.Name.StartsWith("DriveSync_", StringComparison.OrdinalIgnoreCase) ? run.Name.Substring(10).Replace('_', ' ') : run.Name)
                : from.Length > 0 || to.Length > 0 ? from + "  →  " + to : Text("RunUnnamed");

            return new RunRow
            {
                When = FriendlyTime.When(run.EndedUtc),
                What = what,
                Detail = (run.Kind == RunRecord.Scheduled ? Text("RunKindScheduled") : Text("RunKindManual")) +
                         (run.Seconds > 0 ? " · " + FriendlyTime.Duration(run.Seconds) : string.Empty) +
                         (run.Files > 0 ? " · " + string.Format(Culture, Text("RunFiles"), run.Files) : string.Empty),
                Outcome = Text(failed ? "RunOutcomeFailed" : cancelled ? "RunOutcomeCancelled" : "RunOutcomeSucceeded"),
                Glyph = failed ? Glyphs.Failed : cancelled ? Glyphs.Cancelled : Glyphs.Succeeded,
                IsFailed = failed,
                IsCancelled = cancelled,
                Data = run.Bytes > 0 ? RemoteEntry.FormatSize(run.Bytes) : string.Empty
            };
        }

        // ============================================================ statistics

        [ObservableProperty] private int _rangeDays = 30;
        [ObservableProperty] private string _totalData = "–";
        [ObservableProperty] private string _runCount = "–";
        [ObservableProperty] private string _successRate = "–";
        [ObservableProperty] private string _successDetail = string.Empty;
        [ObservableProperty] private bool _hadFailures;
        [ObservableProperty] private string _averageTime = "–";
        [ObservableProperty] private string _axisTop = string.Empty;
        [ObservableProperty] private string _axisMiddle = string.Empty;
        [ObservableProperty] private bool _hasStats;
        [ObservableProperty] private string _chartCaption = string.Empty;

        public ObservableCollection<ChartBar> Days { get; } = new();
        public ObservableCollection<RankBar> Targets { get; } = new();
        public ObservableCollection<RunRow> Runs { get; } = new();

        /// <summary>The chart is made again in one go once the columns are in place.</summary>
        public event EventHandler? ChartChanged;

        public async Task RefreshStatisticsAsync()
        {
            var days = RangeDays;
            var from = DateTime.Today.AddDays(-(days - 1));
            var runs = await Task.Run(() => RunLedger.Since(from.ToUniversalTime()).Where(r => r.IsSync).ToList());

            HasStats = runs.Count > 0;

            var failed = runs.Count(r => r.Outcome == RunRecord.Failed);
            var finished = runs.Count(r => r.Outcome != RunRecord.Cancelled);
            TotalData = RemoteEntry.FormatSize(runs.Sum(r => r.Bytes));
            RunCount = runs.Count.ToString("N0", Culture);
            SuccessRate = finished == 0 ? "–" : string.Format(Culture, "{0:0}%", 100.0 * (finished - failed) / finished);
            SuccessDetail = failed == 0 ? Text("StatsNoFailures") : string.Format(Culture, Text(failed == 1 ? "StatsOneFailure" : "StatsFailures"), failed);
            HadFailures = failed > 0;
            var timed = runs.Where(r => r.Seconds > 0).ToList();
            AverageTime = timed.Count == 0 ? "–" : FriendlyTime.Duration(timed.Average(r => r.Seconds));

            // Per day, every day of the range; per week over a year, where days are too thin to point at.
            var bucket = days > 90 ? 7 : 1;
            var buckets = (days + bucket - 1) / bucket;
            var perBucket = runs
                .GroupBy(r => from.AddDays((int)((r.EndedUtc.ToLocalTime().Date - from).TotalDays) / bucket * bucket))
                .ToDictionary(g => g.Key, g => (Bytes: g.Sum(r => r.Bytes), Count: g.Count()));
            var largest = perBucket.Count == 0 ? 0 : perBucket.Values.Max(v => v.Bytes);
            var (top, unit, unitName) = NiceAxis(largest);
            AxisTop = top == 0 ? string.Empty : Axis(top, unit, unitName);
            AxisMiddle = top == 0 ? string.Empty : Axis(top / 2, unit, unitName);

            var labelEvery = days <= 7 ? 1 : days <= 30 ? 5 : days <= 90 ? 15 : 8;
            Days.Clear();
            for (var i = 0; i < buckets; i++)
            {
                var day = from.AddDays(i * bucket);
                perBucket.TryGetValue(day, out var value);
                Days.Add(new ChartBar
                {
                    Ratio = top <= 0 ? 0 : Math.Min(1, value.Bytes / top),
                    Label = (buckets - 1 - i) % labelEvery == 0 ? day.ToString(days <= 7 ? "ddd" : "MMM d", Culture) : string.Empty,
                    Tip = (bucket == 1 ? day.ToString("D", Culture) : string.Format(Culture, Text("StatsWeekOf"), day.ToString("MMM d", Culture))) +
                          Environment.NewLine +
                          (value.Count == 0 ? Text("StatsDayNoRuns") : string.Format(Culture, Text("StatsDayTip"), RemoteEntry.FormatSize(value.Bytes), value.Count))
                });
            }

            ChartCaption = string.Format(Culture, Text(bucket == 1 ? "StatsChartCaption" : "StatsChartCaptionWeeks"), days);

            var byTarget = runs.Where(r => r.Bytes > 0)
                .GroupBy(r => RunPlaces.TargetName(r.Target), StringComparer.OrdinalIgnoreCase)
                .Select(g => (Name: g.Key, Bytes: g.Sum(r => r.Bytes)))
                .OrderByDescending(g => g.Bytes)
                .Take(6)
                .ToList();
            var most = byTarget.Count == 0 ? 1 : Math.Max(1, byTarget[0].Bytes);
            Targets.Clear();
            foreach (var target in byTarget)
            {
                Targets.Add(new RankBar { Name = target.Name, Ratio = (double)target.Bytes / most, Value = RemoteEntry.FormatSize(target.Bytes) });
            }

            Runs.Clear();
            foreach (var run in runs.OrderByDescending(r => r.EndedUtc).Take(50))
            {
                Runs.Add(Row(run));
            }

            ChartChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The axis' top: the largest rounded up to 1, 2 or 5 of a unit, or 10 of it.</summary>
        private static (double Top, double Unit, string Name) NiceAxis(long largest)
        {
            if (largest <= 0)
            {
                return (0, 1, "B");
            }

            string[] names = { "B", "KB", "MB", "GB", "TB", "PB" };
            var unit = 1.0;
            var index = 0;
            while (largest / unit >= 1024 && index < names.Length - 1)
            {
                unit *= 1024;
                index++;
            }

            var value = largest / unit;
            var magnitude = Math.Pow(10, Math.Floor(Math.Log10(value)));
            var step = value / magnitude;
            var nice = step <= 1 ? 1 : step <= 2 ? 2 : step <= 5 ? 5 : 10;
            return (nice * magnitude * unit, unit, names[index]);
        }

        private static string Axis(double bytes, double unit, string name) => (bytes / unit).ToString("0.#", Culture) + " " + name;
    }
}
