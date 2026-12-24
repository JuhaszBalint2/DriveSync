using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Follows the source folders of saved jobs that are set to sync when files change, and
    /// copies what changed shortly after it does, for as long as DriveSync is running.
    ///
    /// Always a copy, whatever the job's own mode: new and changed files go across, and
    /// nothing is ever deleted at the destination in the background. A mirror's deletions are
    /// carried over the next time the job is run in full, where they are seen and confirmed.
    /// Two way and move jobs are not followed at all: a two way sync run on every save would
    /// churn its record of both sides, and a move would carry a file off as soon as it was saved.
    /// </summary>
    public sealed class JobWatcher : IDisposable
    {
        /// <summary>How long a folder has to be quiet before its changes are copied.</summary>
        private static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(10);

        /// <summary>The longest a folder that never stops changing waits before a copy anyway.</summary>
        private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(2);

        private readonly IRcloneService _rcloneService;
        private readonly ILogger _logger;
        private readonly object _gate = new object();
        private readonly Dictionary<string, Watched> _watched = new Dictionary<string, Watched>(StringComparer.Ordinal);
        private readonly SemaphoreSlim _oneAtATime = new SemaphoreSlim(1, 1);
        private readonly Timer _timer;

        private readonly CancellationTokenSource _stopping = new CancellationTokenSource();
        private CancellationTokenSource? _currentRun;
        private bool _heldForWindow;
        private bool _disposed;

        /// <summary>A watched run finished: the job's id, whether it succeeded, and why not.</summary>
        public event Action<string, bool, string?>? JobRan;

        public JobWatcher(IRcloneService rcloneService, ILogger logger)
        {
            _rcloneService = rcloneService;
            _logger = logger;
            _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        }

        private sealed class Watched
        {
            public Watched(SavedJob job, string folder, FileSystemWatcher watcher)
            {
                Job = job;
                Folder = folder;
                Watcher = watcher;
            }

            public SavedJob Job { get; set; }
            public string Folder { get; }
            public FileSystemWatcher Watcher { get; }
            public DateTime? FirstChangeUtc { get; set; }
            public DateTime? LastChangeUtc { get; set; }
            public bool Running { get; set; }
        }

        /// <summary>
        /// Follows exactly these jobs from now on: the ones asked to be watched whose source is a
        /// folder on this computer. Returns, for each job asked to be watched that cannot be, why.
        /// </summary>
        /// <param name="localRoots">Each local folder location's name and where it is.</param>
        public IReadOnlyDictionary<string, string> Watch(
            IEnumerable<SavedJob> jobs,
            IReadOnlyDictionary<string, string> localRoots)
        {
            var problems = new Dictionary<string, string>(StringComparer.Ordinal);
            var wanted = new Dictionary<string, (SavedJob Job, string Folder)>(StringComparer.Ordinal);

            foreach (var job in jobs.Where(j => j.WatchForChanges))
            {
                if (!job.ModeCanWatch)
                {
                    problems[job.Id] = LocalizationManager.Instance["JobWatchWrongMode"];
                    continue;
                }

                // Each run of such a job goes into a new dated folder; copies made in between
                // would land loose beside those folders, outside any of them.
                if (job.Snapshots)
                {
                    problems[job.Id] = LocalizationManager.Instance["JobWatchDated"];
                    continue;
                }

                // Copies made while watching are made with rclone, which cannot reach an rsync server.
                if (RsyncServers.IsServerName(job.TargetRemote))
                {
                    problems[job.Id] = LocalizationManager.Instance["JobWatchRsyncServer"];
                    continue;
                }

                if (!localRoots.TryGetValue(job.SourceRemote, out var root))
                {
                    problems[job.Id] = LocalizationManager.Instance["JobWatchNotLocal"];
                    continue;
                }

                var folder = LocalSnapshot.LocalPathOf(root, job.SourcePath);
                if (folder == null || !Directory.Exists(folder))
                {
                    problems[job.Id] = LocalizationManager.Instance["JobWatchFolderMissing"];
                    continue;
                }

                wanted[job.Id] = (job, folder);
            }

            lock (_gate)
            {
                if (_disposed)
                {
                    return problems;
                }

                // Stopped following what is no longer wanted, or now lives somewhere else.
                foreach (var id in _watched.Keys.ToList())
                {
                    if (!wanted.TryGetValue(id, out var want) ||
                        !string.Equals(want.Folder, _watched[id].Folder, StringComparison.OrdinalIgnoreCase))
                    {
                        _watched[id].Watcher.Dispose();
                        _watched.Remove(id);
                    }
                }

                foreach (var (id, want) in wanted)
                {
                    if (_watched.TryGetValue(id, out var existing))
                    {
                        // Same folder; the job's other details may have changed.
                        existing.Job = want.Job;
                        continue;
                    }

                    try
                    {
                        var watcher = new FileSystemWatcher(want.Folder)
                        {
                            IncludeSubdirectories = true,
                            InternalBufferSize = 64 * 1024,
                            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                                           NotifyFilters.LastWrite | NotifyFilters.Size
                        };

                        var watched = new Watched(want.Job, want.Folder, watcher);

                        void Changed(object? sender, EventArgs e) => NoteChange(watched);

                        watcher.Changed += Changed;
                        watcher.Created += Changed;
                        watcher.Renamed += Changed;
                        watcher.Deleted += Changed;

                        // Too many changes at once to list: something changed, which is all
                        // that is needed to know a copy is due.
                        watcher.Error += Changed;

                        watcher.EnableRaisingEvents = true;
                        _watched[id] = watched;

                        _logger.LogInformation("Watching {Folder} for the job {Job}", want.Folder, want.Job.Name);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Could not watch {Folder} for the job {Job}", want.Folder, want.Job.Name);
                        problems[id] = LocalizationManager.Instance["JobWatchFolderMissing"];
                    }
                }
            }

            return problems;
        }

        private void NoteChange(Watched watched)
        {
            lock (_gate)
            {
                var now = DateTime.UtcNow;
                watched.FirstChangeUtc ??= now;
                watched.LastChangeUtc = now;
            }
        }

        /// <summary>
        /// Holds back while the window runs a sync of its own, so two rclones never write to the
        /// same place at once; a copy already under way is stopped and done again afterwards.
        /// </summary>
        public void HoldForWindow(bool hold)
        {
            CancellationTokenSource? toStop = null;

            lock (_gate)
            {
                _heldForWindow = hold;

                if (hold)
                {
                    toStop = _currentRun;
                }
            }

            try
            {
                toStop?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Finished in the meantime.
            }
        }

        private void Tick()
        {
            Watched? due = null;
            CancellationToken token;

            lock (_gate)
            {
                if (_disposed || _heldForWindow || _currentRun != null)
                {
                    return;
                }

                var now = DateTime.UtcNow;

                due = _watched.Values.FirstOrDefault(w =>
                    !w.Running &&
                    w.LastChangeUtc is DateTime last &&
                    (now - last >= QuietPeriod || (w.FirstChangeUtc is DateTime first && now - first >= LongestWait)));

                if (due == null)
                {
                    return;
                }

                // Changes from here on call for another copy after this one.
                due.FirstChangeUtc = null;
                due.LastChangeUtc = null;
                due.Running = true;
                _currentRun = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
                token = _currentRun.Token;
            }

            _ = RunAsync(due, token);
        }

        private async Task RunAsync(Watched watched, CancellationToken cancellationToken)
        {
            var job = watched.Job;
            bool succeeded = false;
            string? problem = null;
            var interrupted = false;

            await _oneAtATime.WaitAsync();

            try
            {
                var settings = AppSettings.Load();

                // Always a copy: see the class summary.
                var arguments = _rcloneService.BuildSyncArguments(
                    job.SourceRemote, job.SourcePath, job.TargetRemote, job.TargetPath,
                    SyncType.Backup,
                    dryRun: false,
                    settings: settings).ToList();

                // A copy keeps what it writes over when that is switched on, so where those files
                // belong is written down first, as for any other sync.
                await _rcloneService.RecordKeptDestination(
                    arguments, job.SourceRemote, job.SourcePath, job.TargetRemote, job.TargetPath, SyncType.Backup);

                await using var snapshot = await ScheduledRun.UseSnapshotAsync(
                    _rcloneService, settings, arguments, job.SourceRemote, job.SourcePath, SyncType.Backup, _logger);

                var logPath = LogPathFor(job);
                Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
                TrimLog(logPath);

                arguments.Add("--log-file");
                arguments.Add(logPath);
                arguments.Add("--log-level");
                arguments.Add("INFO");

                // Shares the speed limit with whatever else DriveSync is moving.
                var control = new RcloneRemoteControl();
                control.AddArgumentsOnFreePort(arguments);

                // Nothing that names a place by a one-letter location name, which rclone would read
                // as a drive of this computer. Refused here shows as the job's problem.
                RcloneGuard.CheckArguments(arguments);

                _logger.LogInformation("Copying changes for the job {Job}: rclone {Arguments}", job.Name, CommandLog.Of(arguments));

                using var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = AppSettings.ResolveRcloneExecutable(),
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }
                };

                foreach (var argument in arguments)
                {
                    process.StartInfo.ArgumentList.Add(argument);
                }

                control.AddEnvironment(process.StartInfo);

                process.Start();

                using var bandwidth = BandwidthCoordinator.Join(
                    control,
                    "watched folder",
                    use: RemoteKinds.ForTransfer($"{job.SourceRemote}:{job.SourcePath}", $"{job.TargetRemote}:{job.TargetPath}"));

                using (cancellationToken.Register(() =>
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill(entireProcessTree: true);
                        }
                    }
                    catch
                    {
                        // Already gone.
                    }
                }))
                {
                    await process.WaitForExitAsync(CancellationToken.None);
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    interrupted = true;
                    return;
                }

                // Stopping at a run's data or time limit is doing what was asked; the rest is
                // copied by the next run.
                succeeded = process.ExitCode == 0 || Bandwidth.StoppedAtLimit(process.ExitCode);

                if (!succeeded)
                {
                    problem = LastProblemIn(logPath);
                }

                _logger.LogInformation("Changes for the job {Job} copied with exit code {Code}", job.Name, process.ExitCode);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not copy the changes for the job {Job}", job.Name);
                problem = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                _oneAtATime.Release();

                lock (_gate)
                {
                    watched.Running = false;

                    // Stopped for the window or for closing: what changed is still to be copied.
                    if (interrupted)
                    {
                        watched.FirstChangeUtc ??= DateTime.UtcNow;
                        watched.LastChangeUtc ??= DateTime.UtcNow;
                    }

                    _currentRun?.Dispose();
                    _currentRun = null;
                }
            }

            if (!interrupted)
            {
                JobRan?.Invoke(job.Id, succeeded, problem);

                // Kept files older than the retention setting go, as after any other sync.
                _ = _rcloneService.PruneKeptFiles(job.TargetRemote);
            }
        }

        private static string LogPathFor(SavedJob job) => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "Logs",
            "Watched-" + job.Id + ".log");

        /// <summary>Keeps a watched job's log from growing for ever; only its recent end is of use.</summary>
        private static void TrimLog(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 5L * 1024 * 1024)
                {
                    var text = File.ReadAllText(path);
                    File.WriteAllText(path, text.Substring(text.Length - 1024 * 1024));
                }
            }
            catch
            {
                // Left as it is.
            }
        }

        private static string? LastProblemIn(string logPath)
        {
            try
            {
                var lines = File.ReadAllLines(logPath);
                var error = lines.LastOrDefault(l => l.Contains(" ERROR ", StringComparison.Ordinal) ||
                                                     l.Contains("ERROR :", StringComparison.Ordinal));
                return error == null ? null : RcloneService.MostTellingLine(error).Trim();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Stops following everything, and any copy under way, as DriveSync closes.</summary>
        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;

                foreach (var watched in _watched.Values)
                {
                    watched.Watcher.Dispose();
                }

                _watched.Clear();
            }

            _timer.Dispose();

            try
            {
                _stopping.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already stopped.
            }
        }
    }
}
