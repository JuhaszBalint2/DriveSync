using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using Microsoft.Extensions.Logging;
using Wpf.Ui.Controls;
using TaskSched = Microsoft.Win32.TaskScheduler;

namespace DriveSync.WPF.ViewModels
{
    /// <summary>A day's column in the statistics: its height as a share of the tallest, and what it stands for.</summary>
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

    /// <summary>One finished run as a row of a list.</summary>
    public sealed class RunRow
    {
        public string When { get; init; } = string.Empty;
        public string What { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public string Outcome { get; init; } = string.Empty;
        public SymbolRegular Symbol { get; init; }
        public bool IsFailed { get; init; }
        public bool IsCancelled { get; init; }
        public string Data { get; init; } = string.Empty;
    }

    /// <summary>One schedule as the home page shows it.</summary>
    public sealed class HomeSchedule
    {
        public string Name { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public string NextRun { get; init; } = string.Empty;
        public string LastResult { get; init; } = string.Empty;
        public bool IsProblem { get; init; }
        public bool IsEnabled { get; init; }
    }

    /// <summary>One thing the command palette can do.</summary>
    public sealed class PaletteItem
    {
        public string Title { get; init; } = string.Empty;
        public string Subtitle { get; init; } = string.Empty;
        public SymbolRegular Symbol { get; init; }
        public Action Run { get; init; } = () => { };

        /// <summary>The words it is found by, without accents and in lower case.</summary>
        public string Words { get; init; } = string.Empty;
    }

    /// <summary>
    /// The window around the sync screen: the pages beside it (home and statistics), the pane that
    /// moves between them, and the command palette, Windows 11's way of finding anything by typing.
    /// </summary>
    public partial class MainViewModel
    {
        public const string PageHome = "Home";
        public const string PageSync = "Sync";
        public const string PageStatistics = "Statistics";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsHomePage))]
        [NotifyPropertyChangedFor(nameof(IsSyncPage))]
        [NotifyPropertyChangedFor(nameof(IsStatisticsPage))]
        private string _currentPage = PageHome;

        public bool IsHomePage => CurrentPage == PageHome;
        public bool IsSyncPage => CurrentPage == PageSync;
        public bool IsStatisticsPage => CurrentPage == PageStatistics;

        partial void OnCurrentPageChanged(string value)
        {
            if (value == PageHome)
            {
                RefreshHomeSoon();
            }
            else if (value == PageStatistics)
            {
                _ = RefreshStatisticsAsync();
            }
        }

        [RelayCommand]
        private void ShowPage(string? page)
        {
            if (page is PageHome or PageSync or PageStatistics)
            {
                CurrentPage = page;
            }
        }

        /// <summary>Opens a saved job on the sync screen, to look at or change before running it.</summary>
        [RelayCommand]
        private void OpenJob(SavedJob? job)
        {
            if (job == null)
            {
                return;
            }

            LoadJobCommand.Execute(job);
            CurrentPage = PageSync;
        }

        private static CultureInfo Culture => FriendlyTime.Culture;

        private static string Text(string key) => LocalizationManager.Instance[key];

        private static string When(DateTime utc) => FriendlyTime.When(utc);

        private static string Duration(double seconds) => FriendlyTime.Duration(seconds);

        /// <summary>"location:folder" as a person reads it: the location, and the folder's last name.</summary>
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
            var folder = place.Substring(colon + 1).Trim('/');
            var last = folder.Split('/').LastOrDefault(p => p.Length > 0);
            return string.IsNullOrEmpty(last) ? remote : remote + " › " + last;
        }

        private RunRow Row(RunRecord run)
        {
            var failed = run.Outcome == RunRecord.Failed;
            var cancelled = run.Outcome == RunRecord.Cancelled;

            var from = Place(run.Source).Trim(':');
            var to = Place(run.Target).Trim(':');
            var what = run.Kind != RunRecord.Manual && !string.IsNullOrEmpty(run.Name)
                ? DescribeScheduleName(run.Name)
                : from.Length > 0 || to.Length > 0
                    ? from + "  →  " + to
                    : Text("RunUnnamed");

            return new RunRow
            {
                When = When(run.EndedUtc),
                What = what,
                Detail = (run.Kind == RunRecord.Scheduled ? Text("RunKindScheduled") : Text("RunKindManual")) +
                         (run.Seconds > 0 ? " · " + Duration(run.Seconds) : string.Empty) +
                         (run.Files > 0 ? " · " + string.Format(Culture, Text("RunFiles"), run.Files) : string.Empty),
                Outcome = Text(failed ? "RunOutcomeFailed" : cancelled ? "RunOutcomeCancelled" : "RunOutcomeSucceeded"),
                Symbol = failed ? SymbolRegular.ErrorCircle24 : cancelled ? SymbolRegular.DismissCircle24 : SymbolRegular.CheckmarkCircle24,
                IsFailed = failed,
                IsCancelled = cancelled,
                Data = run.Bytes > 0 ? RemoteEntry.FormatSize(run.Bytes) : string.Empty
            };
        }

        /// <summary>"DriveSync_Mirror_OneDrive_to_Google_Drive" read back as words.</summary>
        private static string DescribeScheduleName(string name) =>
            name.StartsWith("DriveSync_", StringComparison.OrdinalIgnoreCase)
                ? name.Substring("DriveSync_".Length).Replace('_', ' ')
                : name;

        // ================================================================== home

        [ObservableProperty]
        private string _homeHeadline = string.Empty;

        [ObservableProperty]
        private string _homeDetail = string.Empty;

        [ObservableProperty]
        private bool _homeNeedsAttention;

        [ObservableProperty]
        private string _homeWeekRuns = "–";

        [ObservableProperty]
        private string _homeWeekData = "–";

        [ObservableProperty]
        private string _homeWeekSuccess = "–";

        [ObservableProperty]
        private bool _homeWeekHadFailures;

        [ObservableProperty]
        private string _homeNextRun = "–";

        [ObservableProperty]
        private string _homeNextRunDetail = string.Empty;

        [ObservableProperty]
        private bool _hasHomeSchedules;

        [ObservableProperty]
        private bool _hasRecentRuns;

        public ObservableCollection<HomeSchedule> HomeSchedules { get; } = new ObservableCollection<HomeSchedule>();

        public ObservableCollection<RunRow> RecentRuns { get; } = new ObservableCollection<RunRow>();

        private DispatcherTimer? _homeRefresh;

        /// <summary>Reads the home page again shortly, once however many times it is asked for meanwhile.</summary>
        public void RefreshHomeSoon()
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                return;
            }

            dispatcher.BeginInvoke(() =>
            {
                if (_homeRefresh == null)
                {
                    _homeRefresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                    _homeRefresh.Tick += async (_, _) =>
                    {
                        _homeRefresh.Stop();
                        await RefreshHomeAsync();
                    };
                }

                _homeRefresh.Stop();
                _homeRefresh.Start();
            });
        }

        private async Task RefreshHomeAsync()
        {
            List<RunRecord> week;
            List<HomeSchedule> schedules;
            IReadOnlyList<OverdueSchedule> overdue;

            try
            {
                (week, schedules, overdue) = await Task.Run(() =>
                    (RunLedger.Since(DateTime.UtcNow.AddDays(-7)), ReadSchedules(), OverdueSchedules.Find(DateTime.UtcNow)));
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Could not read what the home page shows");
                return;
            }

            var syncs = week.Where(r => r.IsSync).ToList();
            var failedRuns = syncs.Count(r => r.Outcome == RunRecord.Failed);
            var finished = syncs.Count(r => r.Outcome != RunRecord.Cancelled);

            HomeWeekRuns = syncs.Count.ToString(Culture);
            HomeWeekData = RemoteEntry.FormatSize(syncs.Sum(r => r.Bytes));
            HomeWeekSuccess = finished == 0
                ? "–"
                : string.Format(Culture, "{0:0}%", 100.0 * (finished - failedRuns) / finished);
            HomeWeekHadFailures = failedRuns > 0;

            HomeSchedules.Clear();
            foreach (var schedule in schedules)
            {
                HomeSchedules.Add(schedule);
            }

            HasHomeSchedules = HomeSchedules.Count > 0;

            var next = schedules.Where(s => s.IsEnabled && !string.IsNullOrEmpty(s.NextRun)).FirstOrDefault();
            HomeNextRun = next?.NextRun ?? "–";
            HomeNextRunDetail = next?.Description ?? Text(schedules.Count == 0 ? "HomeNoSchedules" : "HomeNoNextRun");

            RecentRuns.Clear();
            foreach (var run in week.Where(r => r.IsSync).OrderByDescending(r => r.EndedUtc).Take(6))
            {
                RecentRuns.Add(Row(run));
            }

            HasRecentRuns = RecentRuns.Count > 0;

            // What needs a look: jobs whose last run failed, schedules that have fallen behind, and
            // runs of the week that failed, whatever started them.
            var failedJobs = SavedJobs.Where(j => j.LastRunSucceeded == false).Select(j => j.Name).ToList();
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
            else if (SavedJobs.Count == 0 && schedules.Count == 0 && syncs.Count == 0)
            {
                HomeHeadline = Text("HomeNothingYet");
                HomeDetail = Text("HomeNothingYetDetail");
            }
            else
            {
                HomeHeadline = Text("HomeAllWell");
                HomeDetail = syncs.Count == 0
                    ? Text("HomeAllWellNoRuns")
                    : string.Format(Culture, Text("HomeAllWellDetail"), syncs.Count, RemoteEntry.FormatSize(syncs.Sum(r => r.Bytes)));
            }
        }

        /// <summary>DriveSync's schedules, soonest next run first. Only read; nothing is changed.</summary>
        private static List<HomeSchedule> ReadSchedules()
        {
            var found = new List<(DateTime Next, HomeSchedule Schedule)>();

            using var service = new TaskSched.TaskService();
            var records = ScheduleRecords.ReadAll();

            foreach (var task in service.RootFolder.AllTasks.Where(t => t.Name.StartsWith("DriveSync_", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var action = task.Definition.Actions.OfType<TaskSched.ExecAction>().FirstOrDefault();
                    if (action == null || !ScheduledRun.IsOurAction(action))
                    {
                        continue;
                    }

                    var next = task.Enabled ? task.NextRunTime : DateTime.MinValue;
                    records.TryGetValue(task.Name, out var record);

                    string last;
                    var problem = false;
                    if (task.LastRunTime <= new DateTime(2000, 1, 1))
                    {
                        last = Text("ScheduleNeverRan");
                    }
                    else if (task.LastTaskResult == 0)
                    {
                        last = string.Format(Text("ScheduleLastSucceeded"), When(task.LastRunTime.ToUniversalTime()));
                    }
                    else
                    {
                        problem = true;
                        last = string.Format(Text("ScheduleLastFailed"), When(task.LastRunTime.ToUniversalTime()));
                    }

                    found.Add((next <= new DateTime(2000, 1, 1) ? DateTime.MaxValue : next, new HomeSchedule
                    {
                        Name = task.Name,
                        Description = OverdueSchedules.Describe(task),
                        NextRun = !task.Enabled
                            ? Text("ScheduleOff")
                            : next <= new DateTime(2000, 1, 1) ? string.Empty : When(next.ToUniversalTime()),
                        LastResult = last,
                        IsProblem = problem,
                        IsEnabled = task.Enabled
                    }));
                }
                catch (Exception)
                {
                    // A task that cannot be read is left out of the list, not the rest.
                }
            }

            return found.OrderBy(f => f.Next).Select(f => f.Schedule).ToList();
        }

        // ============================================================ statistics

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsStats7))]
        [NotifyPropertyChangedFor(nameof(IsStats30))]
        [NotifyPropertyChangedFor(nameof(IsStats90))]
        [NotifyPropertyChangedFor(nameof(IsStats365))]
        private int _statsRangeDays = 30;

        public bool IsStats7 => StatsRangeDays == 7;
        public bool IsStats30 => StatsRangeDays == 30;
        public bool IsStats90 => StatsRangeDays == 90;
        public bool IsStats365 => StatsRangeDays == 365;

        [ObservableProperty]
        private string _statsTotalData = "–";

        [ObservableProperty]
        private string _statsRunCount = "–";

        [ObservableProperty]
        private string _statsSuccessRate = "–";

        [ObservableProperty]
        private string _statsSuccessDetail = string.Empty;

        [ObservableProperty]
        private bool _statsHadFailures;

        [ObservableProperty]
        private string _statsAverageTime = "–";

        [ObservableProperty]
        private string _statsAxisTop = string.Empty;

        [ObservableProperty]
        private string _statsAxisMiddle = string.Empty;

        [ObservableProperty]
        private bool _hasStats;

        [ObservableProperty]
        private string _statsChartCaption = string.Empty;

        public ObservableCollection<ChartBar> StatsDays { get; } = new ObservableCollection<ChartBar>();

        public ObservableCollection<RankBar> StatsTargets { get; } = new ObservableCollection<RankBar>();

        public ObservableCollection<RunRow> StatsRuns { get; } = new ObservableCollection<RunRow>();

        [RelayCommand]
        private async Task SetStatsRange(string? days)
        {
            if (int.TryParse(days, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value is 7 or 30 or 90 or 365)
            {
                StatsRangeDays = value;
                await RefreshStatisticsAsync();
            }
        }

        private async Task RefreshStatisticsAsync()
        {
            var days = StatsRangeDays;
            var from = DateTime.Today.AddDays(-(days - 1));
            List<RunRecord> runs;

            try
            {
                runs = await Task.Run(() => RunLedger.Since(from.ToUniversalTime()).Where(r => r.IsSync).ToList());
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Could not read the record of runs");
                return;
            }

            HasStats = runs.Count > 0;

            var failed = runs.Count(r => r.Outcome == RunRecord.Failed);
            var finished = runs.Count(r => r.Outcome != RunRecord.Cancelled);
            StatsTotalData = RemoteEntry.FormatSize(runs.Sum(r => r.Bytes));
            StatsRunCount = runs.Count.ToString("N0", Culture);
            StatsSuccessRate = finished == 0 ? "–" : string.Format(Culture, "{0:0}%", 100.0 * (finished - failed) / finished);
            StatsSuccessDetail = failed == 0
                ? Text("StatsNoFailures")
                : string.Format(Culture, Text(failed == 1 ? "StatsOneFailure" : "StatsFailures"), failed);
            StatsHadFailures = failed > 0;
            var timed = runs.Where(r => r.Seconds > 0).ToList();
            StatsAverageTime = timed.Count == 0 ? "–" : Duration(timed.Average(r => r.Seconds));

            // Data moved per day, every day of the range, the empty ones included; per week over a
            // year, where days would be columns too thin to see or to point at.
            var bucket = days > 90 ? 7 : 1;
            var buckets = (days + bucket - 1) / bucket;
            var perDay = runs
                .GroupBy(r => from.AddDays((int)((r.EndedUtc.ToLocalTime().Date - from).TotalDays) / bucket * bucket))
                .ToDictionary(g => g.Key, g => (Bytes: g.Sum(r => r.Bytes), Count: g.Count()));
            var largest = perDay.Count == 0 ? 0 : perDay.Values.Max(v => v.Bytes);
            var (axisTop, unit, unitName) = NiceAxis(largest);
            StatsAxisTop = axisTop == 0 ? string.Empty : FormatAxis(axisTop, unit, unitName);
            StatsAxisMiddle = axisTop == 0 ? string.Empty : FormatAxis(axisTop / 2, unit, unitName);

            var labelEvery = days <= 7 ? 1 : days <= 30 ? 5 : days <= 90 ? 15 : 8;
            StatsDays.Clear();
            for (var i = 0; i < buckets; i++)
            {
                var day = from.AddDays(i * bucket);
                perDay.TryGetValue(day, out var value);
                StatsDays.Add(new ChartBar
                {
                    Ratio = axisTop <= 0 ? 0 : Math.Min(1, value.Bytes / axisTop),
                    Label = (buckets - 1 - i) % labelEvery == 0 ? day.ToString(days <= 7 ? "ddd" : "MMM d", Culture) : string.Empty,
                    Tip = (bucket == 1
                              ? day.ToString("D", Culture)
                              : string.Format(Culture, Text("StatsWeekOf"), day.ToString("MMM d", Culture))) + Environment.NewLine +
                          (value.Count == 0
                              ? Text("StatsDayNoRuns")
                              : string.Format(Culture, Text("StatsDayTip"), RemoteEntry.FormatSize(value.Bytes), value.Count))
                });
            }

            StatsChartCaption = string.Format(Culture, Text(bucket == 1 ? "StatsChartCaption" : "StatsChartCaptionWeeks"), days);

            // Where the most went: by the location written to.
            var byTarget = runs
                .Where(r => r.Bytes > 0)
                .GroupBy(r => TargetName(r.Target), StringComparer.OrdinalIgnoreCase)
                .Select(g => (Name: g.Key, Bytes: g.Sum(r => r.Bytes)))
                .OrderByDescending(g => g.Bytes)
                .Take(6)
                .ToList();
            var most = byTarget.Count == 0 ? 1 : Math.Max(1, byTarget[0].Bytes);
            StatsTargets.Clear();
            foreach (var target in byTarget)
            {
                StatsTargets.Add(new RankBar
                {
                    Name = target.Name,
                    Ratio = (double)target.Bytes / most,
                    Value = RemoteEntry.FormatSize(target.Bytes)
                });
            }

            StatsRuns.Clear();
            foreach (var run in runs.OrderByDescending(r => r.EndedUtc).Take(50))
            {
                StatsRuns.Add(Row(run));
            }
        }

        /// <summary>
        /// The place a run wrote to, by name: the location's, or for a folder on this computer
        /// named by its path, the drive's. Told apart without regard to capitals, as rclone does.
        /// </summary>
        internal static string TargetName(string target)
        {
            var trimmed = (target ?? string.Empty).Trim();
            if (Regex.IsMatch(trimmed, @"^[A-Za-z]:[\\/]"))
            {
                return trimmed.Substring(0, 2).ToUpperInvariant() + "\\";
            }

            var name = trimmed.Split(':')[0].Trim();
            return name.Length == 0 ? Text("StatsOtherPlace") : name;
        }

        /// <summary>
        /// The top of the axis: the largest day rounded up to 1, 2 or 5 of a unit, or 10 of it,
        /// so the lines across the chart fall on round figures.
        /// </summary>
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

        private static string FormatAxis(double bytes, double unit, string name) =>
            (bytes / unit).ToString("0.#", Culture) + " " + name;

        // ======================================================= command palette

        [ObservableProperty]
        private bool _isPaletteOpen;

        [ObservableProperty]
        private string _paletteQuery = string.Empty;

        [ObservableProperty]
        private PaletteItem? _selectedPaletteItem;

        public ObservableCollection<PaletteItem> PaletteResults { get; } = new ObservableCollection<PaletteItem>();

        private List<PaletteItem> _paletteItems = new List<PaletteItem>();

        [RelayCommand]
        private void OpenPalette()
        {
            _paletteItems = BuildPaletteItems();
            PaletteQuery = string.Empty;
            FilterPalette();
            IsPaletteOpen = true;
        }

        [RelayCommand]
        private void ClosePalette() => IsPaletteOpen = false;

        [RelayCommand]
        private void RunPaletteItem(PaletteItem? item)
        {
            item ??= SelectedPaletteItem ?? PaletteResults.FirstOrDefault();
            if (item == null)
            {
                return;
            }

            IsPaletteOpen = false;

            try
            {
                item.Run();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "The command palette could not do {Title}", item.Title);
            }
        }

        /// <summary>Moves the highlight up or down the results, as the arrow keys do.</summary>
        public void MovePaletteSelection(int by)
        {
            if (PaletteResults.Count == 0)
            {
                return;
            }

            var at = SelectedPaletteItem == null ? -1 : PaletteResults.IndexOf(SelectedPaletteItem);
            SelectedPaletteItem = PaletteResults[Math.Clamp(at + by, 0, PaletteResults.Count - 1)];
        }

        partial void OnPaletteQueryChanged(string value) => FilterPalette();

        private void FilterPalette()
        {
            var words = Fold(PaletteQuery).Split(' ', StringSplitOptions.RemoveEmptyEntries);

            PaletteResults.Clear();
            foreach (var item in _paletteItems.Where(i => words.All(w => i.Words.Contains(w, StringComparison.Ordinal))).Take(40))
            {
                PaletteResults.Add(item);
            }

            SelectedPaletteItem = PaletteResults.FirstOrDefault();
        }

        /// <summary>Lower case and without accents, so "utemezes" finds "Ütemezések".</summary>
        private static string Fold(string? text)
        {
            var decomposed = (text ?? string.Empty).ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var kept = new StringBuilder(decomposed.Length);
            foreach (var c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    kept.Append(c);
                }
            }

            return kept.ToString();
        }

        private List<PaletteItem> BuildPaletteItems()
        {
            var items = new List<PaletteItem>();

            void Add(string title, string subtitle, SymbolRegular symbol, Action run) =>
                items.Add(new PaletteItem
                {
                    Title = title,
                    Subtitle = subtitle,
                    Symbol = symbol,
                    Run = run,
                    Words = Fold(title + " " + subtitle)
                });

            void AddIf(bool can, string title, string subtitle, SymbolRegular symbol, Action run)
            {
                if (can)
                {
                    Add(title, subtitle, symbol, run);
                }
            }

            var page = Text("PaletteKindPage");
            var window = Text("PaletteKindWindow");
            var action = Text("PaletteKindAction");

            Add(Text("NavHome"), page, SymbolRegular.Home24, () => CurrentPage = PageHome);
            Add(Text("NavSync"), page, SymbolRegular.ArrowSync24, () => CurrentPage = PageSync);
            Add(Text("NavStatistics"), page, SymbolRegular.DataHistogram24, () => CurrentPage = PageStatistics);

            AddIf(SyncCommand.CanExecute(null) && !IsSyncing && IsValid, Text("SyncNow"), action, SymbolRegular.Play24,
                () => { CurrentPage = PageSync; SyncCommand.Execute(null); });
            AddIf(DryRunCommand.CanExecute(null) && !IsSyncing && IsValid, Text("PaletteDryRun"), action, SymbolRegular.Eye24,
                () => { CurrentPage = PageSync; DryRunCommand.Execute(null); });
            AddIf(VerifyCommand.CanExecute(null) && !IsSyncing && IsValid, Text("PaletteVerify"), action, SymbolRegular.ShieldCheckmark24,
                () => { CurrentPage = PageSync; VerifyCommand.Execute(null); });
            AddIf(SaveJobCommand.CanExecute(null) && IsValid, Text("PaletteSaveJob"), action, SymbolRegular.Add24,
                () => SaveJobCommand.Execute(null));
            AddIf(ScheduleSyncCommand.CanExecute(null) && IsValid, Text("PaletteSchedule"), action, SymbolRegular.CalendarClock24,
                () => ScheduleSyncCommand.Execute(null));
            AddIf(SavedJobs.Count > 1 && !IsSyncing, Text("PaletteRunAll"), action, SymbolRegular.ArrowSyncCircle24,
                () => { CurrentPage = PageSync; RunAllJobsCommand.Execute(null); });

            foreach (var job in SavedJobs.ToList())
            {
                var what = Place(job.SourceRemote + ":" + job.SourcePath) + "  →  " + Place(job.TargetRemote + ":" + job.TargetPath);
                AddIf(!IsSyncing, string.Format(Text("PaletteRunJob"), job.Name), what, SymbolRegular.Play24,
                    () => { CurrentPage = PageSync; RunJobCommand.Execute(job); });
                Add(string.Format(Text("PaletteOpenJob"), job.Name), what, SymbolRegular.Open24, () => OpenJob(job));
            }

            foreach (var choice in RemoteChoices.ToList())
            {
                AddIf(!IsSyncing, string.Format(Text("PaletteCopyFrom"), choice.Name), Text("PaletteKindLocation"), SymbolRegular.CloudArrowUp24,
                    () => { CurrentPage = PageSync; PickSourceCommand.Execute(choice); });
                AddIf(!IsSyncing, string.Format(Text("PaletteCopyTo"), choice.Name), Text("PaletteKindLocation"), SymbolRegular.Folder24,
                    () => { CurrentPage = PageSync; PickTargetCommand.Execute(choice); });
            }

            Add(Text("ManageSchedules"), window, SymbolRegular.CalendarLtr24, () => OpenScheduledTasksCommand.Execute(null));
            Add(Text("ManageRemotes"), window, SymbolRegular.Storage24, () => OpenRemoteManagerCommand.Execute(null));
            Add(Text("NavHistory"), window, SymbolRegular.History24, () => OpenSyncHistoryListCommand.Execute(null));
            Add(Text("NavRestore"), window, SymbolRegular.ArrowCounterclockwise24, () => OpenRestoreCommand.Execute(null));
            Add(Text("NavDeletions"), window, SymbolRegular.Delete24, () => OpenDeletionLogCommand.Execute(null));
            Add(Text("Settings"), window, SymbolRegular.Settings24, () => OpenSettingsCommand.Execute(null));

            return items;
        }

        // ========================================================== weekly report

        private DispatcherTimer? _reportTimer;

        /// <summary>
        /// Looks, now and every few hours while DriveSync is open, whether a week has gone by since
        /// the last weekly report, and sends one if it has. DriveSync is often left open by the clock
        /// for days, which is why it is not only looked at on starting.
        /// </summary>
        public void StartWeeklyReports()
        {
            if (_reportTimer != null)
            {
                return;
            }

            _reportTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(3) };
            _reportTimer.Tick += async (_, _) => await WeeklyReport.SendIfDueAsync(_notificationService, _logger);
            _reportTimer.Start();

            // A minute in, so starting DriveSync is not slowed by it.
            var first = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            first.Tick += async (_, _) =>
            {
                first.Stop();
                await WeeklyReport.SendIfDueAsync(_notificationService, _logger);
            };
            first.Start();
        }
    }
}
