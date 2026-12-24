// The WPF app's start (App.OnStartup) and end (OnExit), for the WinUI app: the same steps in the
// same order, with the same named signals, so the two apps share one "already open" rule.
using System.Diagnostics;
using System.Runtime.InteropServices;
using DriveSync.Infrastructure.Services;
using DriveSync.WinUI.Views;
using DriveSync.WPF;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Serilog;

namespace DriveSync.WinUI
{
    public partial class App
    {
        // One window's worth of DriveSync per signed in user, whichever of the two apps it is: the
        // same names as the WPF app's, so starting either brings forward the one already open.
        // A test profile has signals of its own, so a test never brings forward, or is handed
        // over to, the DriveSync the person is using.
        private static readonly string InstanceMutexName = @"Local\DriveSync.Window" + AppFolders.SignalSuffix;
        private static readonly string ShowSignalName = @"Local\DriveSync.Window.Show" + AppFolders.SignalSuffix;
        private static readonly string ShownSignalName = @"Local\DriveSync.Window.Shown" + AppFolders.SignalSuffix;

        private static Mutex? _instanceMutex;
        private static EventWaitHandle? _showSignal;
        private static EventWaitHandle? _shownSignal;
        private static RegisteredWaitHandle? _showWait;

        private readonly CancellationTokenSource _closing = new();
        private bool _exitConfirmed;
        private bool _reopening;
        private bool _ended;

        /// <summary>The icon in the notification area, while there is one.</summary>
        public static TrayPresence? Tray { get; private set; }

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);

        private const int AnyProcess = -1;

        private static Microsoft.Extensions.Logging.ILogger? LoggerFor(string name) =>
            ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger(name);

        /// <summary>Ends the process with this code, the log written out first.</summary>
        private static void End(int code)
        {
            Log.Information("DriveSync exiting ({Code})", code);
            Log.CloseAndFlush();
            Environment.Exit(code);
        }

        /// <summary>Everything the WPF app's start did, in its order. Arguments without the program's own path.</summary>
        private async Task StartAsync(string[] args)
        {
            // Started by the uninstaller, to take away what would point at a removed program.
            if (UninstallCleanup.Requested(args))
            {
                IsBackgroundRun = true;
                End(UninstallCleanup.Run(args, LoggerFor("Uninstall")));
                return;
            }

            // Started, with Windows' permission, only to take administrator rights away from the
            // tasks an older version made.
            if (TaskRights.Requested(args))
            {
                IsBackgroundRun = true;
                End(await TaskRights.RunLoweringAsync(ServiceProvider.GetRequiredService<IRcloneService>(), LoggerFor("TaskRights")));
                return;
            }

            // Before any rclone is started: a password on rclone's settings is needed by every one.
            ConfigPassword.ApplyToProcess();

            // Started by Windows for a schedule: no window, the run, and rclone's answer as the
            // process's, which Windows keeps as the run's result.
            if (ScheduledRun.TryGetTaskName(args, out var scheduledTask))
            {
                IsBackgroundRun = true;
                var runLogger = LoggerFor("ScheduledRun");

                await LocalSnapshot.CleanUpLeftoversAsync();

                var runLogPath = ScheduledTaskMigration.ScheduledLogPath(scheduledTask);
                var runLogBefore = File.Exists(runLogPath) ? new FileInfo(runLogPath).Length : 0;
                var runStartedUtc = DateTime.UtcNow;

                var exitCode = await ScheduledRun.RunAsync(scheduledTask, ServiceProvider.GetRequiredService<IRcloneService>(), runLogger);
                RunLedger.RecordScheduled(scheduledTask, exitCode, runLogPath, runLogBefore, runStartedUtc);

                End(exitCode);
                return;
            }

            // Started from "Sync with DriveSync" in Explorer, or to run a saved job.
            ExplorerMenu.TryGetFolder(args, out var explorerFolder);
            JobCommandLine.TryGetJob(args, out var commandJob);

            var logger = ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger<App>();

            // Already open, perhaps only beside the clock: that window comes forward instead.
            var copyOpen = Mutex.TryOpenExisting(InstanceMutexName, out var openCopy);
            openCopy?.Dispose();

            if (commandJob.Length > 0 && copyOpen && JobCommandLine.HandOver(commandJob))
            {
                logger.LogInformation("Handed the job {Job} to the DriveSync already open", commandJob);
                HandOverToRunningCopy(logger, null);
                End(0);
                return;
            }

            if (HandOverToRunningCopy(logger, explorerFolder))
            {
                End(0);
                return;
            }

            ListenForAnotherStart();

            // The rclone it runs: downloaded at a first start, or a newer one offered.
            if (!await PrepareRcloneAsync(logger))
            {
                End(0);
                return;
            }

            // A test profile leaves Windows alone: the schedules, the start at sign in and Explorer's
            // menu are the person's, not the test's.
            var testProfile = AppFolders.IsTestProfile;
            if (testProfile)
            {
                logger.LogInformation("Running with the test profile; Windows' schedules, start and menu are left alone");
            }

            // Old schedules that started a shell command are rewritten to start DriveSync.
            if (!testProfile)
            try
            {
                var moved = ScheduledTaskMigration.Run(ServiceProvider.GetRequiredService<IRcloneService>(), logger);
                if (moved > 0)
                {
                    logger.LogInformation("{Count} scheduled sync(s) now start rclone directly", moved);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not review the scheduled syncs");
            }

            // Tasks an older version made still start DriveSync as an administrator.
            var stillRaised = testProfile ? new List<string>() : TaskRights.Lower(logger);

            // rclone's settings protected by a password DriveSync does not hold: asked for now.
            try
            {
                if (await ConfigPassword.StatusAsync() == ConfigProtection.Locked)
                {
                    logger.LogWarning("rclone's settings are protected by a password DriveSync does not have");
                    await ConfigUnlockPrompt.AskAsync(null);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not tell whether rclone's settings can be read");
            }

            var settings = AppSettings.Load();

            // Kept in step with the settings at every start, which also repairs them when the
            // application has been moved since they were switched on.
            if (!testProfile)
            {
                StartupRegistration.Apply(settings.LaunchAtStartup, logger);
                ExplorerMenu.Apply(settings.ExplorerMenu, logger);
            }
            _ = LocalSnapshot.CleanUpLeftoversAsync();

            // The questions the engine asks while it works.
            LiveLocations.AskStillUploading = AskStillUploadingAsync;

            OpenWindow();

            var main = Main;

            if (stillRaised.Count > 0)
            {
                Ui.Dispatcher.BeginInvoke(() => _ = OfferToLowerAsync(stillRaised, logger));
            }

            main.RefreshHomeSoon();
            main.StartWeeklyReports();

            if (!string.IsNullOrEmpty(explorerFolder))
            {
                main.OpenFolderFromExplorer(explorerFolder);
            }

            foreach (var left in ExplorerMenu.TakeLeftFolders())
            {
                main.OpenFolderFromExplorer(left);
            }

            JobCommandLine.Listen(job => Ui.Dispatcher.BeginInvoke(() => main.RunJobFromCommandLine(job)));
            if (commandJob.Length > 0)
            {
                main.RunJobFromCommandLine(commandJob);
            }

            if (settings.ReopenLiveLocations)
            {
                _ = ReopenLiveLocationsAsync(logger);
            }
        }

        /// <summary>The window, with the icon beside the clock, the drives listened for, and the way out.</summary>
        private void OpenWindow()
        {
            Window = new MainWindow();
            var main = Main;
            RecycleBin.OwnerWindowProvider = () => WinRT.Interop.WindowNative.GetWindowHandle(Window);

            Window.AppWindow.Closing += OnWindowClosing;
            Window.Closed += OnWindowClosed;
            Window.Activate();

            Tray?.Dispose();
            Tray = new TrayPresence(Window, main, ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger<TrayPresence>());

            // Jobs to run when a drive is plugged in.
            main.ListenForDrives(Window);

            // The run on the taskbar button, and a clean stop when Windows signs out.
            Window.FollowRuns(main);
        }

        /// <summary>
        /// Closing: put away beside the clock while the icon is there; otherwise asked first when a
        /// sync or an upload would be cut off, and then closed for good.
        /// </summary>
        private async void OnWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            Log.Information("The window is being closed");
            Window?.KeepPlace();

            if (Tray?.PutAwayInsteadOfClosing() == true)
            {
                args.Cancel = true;
                return;
            }

            if (_exitConfirmed)
            {
                return;
            }

            args.Cancel = true;
            if (await Main.ConfirmStopBeforeExit())
            {
                _exitConfirmed = true;
                Window?.Close();
            }
        }

        private void OnWindowClosed(object sender, Microsoft.UI.Xaml.WindowEventArgs args)
        {
            Log.Information("The window closed (reopening: {Reopening})", _reopening);
            if (!_reopening)
            {
                EndOfApplication();
            }
        }

        /// <summary>The WPF app's OnExit: what runs stops with the application, then the log is written out.</summary>
        private void EndOfApplication()
        {
            if (_ended)
            {
                return;
            }

            _ended = true;
            _closing.Cancel();

            // Whatever is still running goes with the application rather than carrying on unseen.
            try
            {
                Main.StopForExit();
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not stop what was running");
            }

            LiveLocations.StopAll(TimeSpan.FromSeconds(6));

            _showWait?.Unregister(null);
            _showWait = null;
            JobCommandLine.StopListening();

            // A sign in still waiting for the browser would hold the port every later one needs.
            RcloneService.ClearAbandonedSignIn();

            Tray?.Dispose();
            Tray = null;

            Log.Information("DriveSync exiting");
            Log.CloseAndFlush();
            Current.Exit();
        }

        /// <summary>Makes the window again on the given page, as after the language changes.</summary>
        public static void Reopen(string page)
        {
            if (Current is not App app || Window == null)
            {
                return;
            }

            var old = Window;
            app._reopening = true;
            try
            {
                old.AppWindow.Closing -= app.OnWindowClosing;
                old.Closed -= app.OnWindowClosed;
                app.OpenWindow();
                Window!.Go(page);
                old.Close();
            }
            finally
            {
                app._reopening = false;
            }
        }

        private static async Task<bool?> AskStillUploadingAsync(string question, string remote)
        {
            var answer = await ThemedMessageBox.ShowAsync(question, remote, MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            return answer switch
            {
                MessageBoxResult.Yes => true,
                MessageBoxResult.No => false,
                _ => null
            };
        }

        // ------------------------------------------------------------------ rclone

        /// <summary>
        /// Whether to go on: false only when there is no rclone and none could be had. A newer one
        /// is offered; GitHub being slow or out of reach never holds the start up.
        /// </summary>
        private static async Task<bool> PrepareRcloneAsync(Microsoft.Extensions.Logging.ILogger logger)
        {
            var rcloneManager = ServiceProvider.GetRequiredService<RcloneManager>();
            var versionService = ServiceProvider.GetRequiredService<IRcloneVersionService>();
            var updateDeclined = false;

            try
            {
                logger.LogInformation("Checking for rclone updates...");

                var isUpdateAvailable = false;
                var latestVersion = string.Empty;
                var currentVersion = string.Empty;

                var checkTask = versionService.CheckForUpdate();
                var finished = await Task.WhenAny(checkTask, Task.Delay(TimeSpan.FromSeconds(10)));

                if (finished == checkTask && !checkTask.IsFaulted)
                {
                    var checkResult = await checkTask;
                    isUpdateAvailable = checkResult.IsUpdateAvailable;
                    latestVersion = checkResult.LatestVersion;
                    currentVersion = checkResult.CurrentVersion;
                }
                else
                {
                    _ = checkTask.ContinueWith(
                        task => logger.LogWarning(task.Exception, "Could not check for a newer rclone"),
                        TaskContinuationOptions.OnlyOnFaulted);
                    logger.LogWarning("No answer about newer rclone versions in time; starting without it");
                }

                var baseDirectory = Path.Combine(
                    DriveSync.WPF.AppFolders.LocalAppData, "DriveSync", "RcloneVersions");

                var currentVersionExists = !string.IsNullOrEmpty(currentVersion) &&
                                           File.Exists(Path.Combine(baseDirectory, $"v{currentVersion}", "rclone.exe"));
                var latestVersionExists = !string.IsNullOrEmpty(latestVersion) &&
                                          File.Exists(Path.Combine(baseDirectory, $"v{latestVersion}", "rclone.exe"));
                var managedVersionExists = currentVersionExists || latestVersionExists;

                // An installed, working rclone is enough to start with.
                var rcloneIsUsable = managedVersionExists;
                if (!rcloneIsUsable)
                {
                    var rcloneService = ServiceProvider.GetService<IRcloneService>();
                    rcloneIsUsable = rcloneService != null && await rcloneService.ValidateRcloneInstallation();
                }

                var needToDownload = !rcloneIsUsable || (isUpdateAvailable && managedVersionExists);

                if (needToDownload)
                {
                    var updateWindow = new UpdateAvailableWindow(currentVersion, latestVersion);
                    var result = await updateWindow.ShowDialogAsync();

                    if (updateWindow.Declined)
                    {
                        // No rclone at all leaves nothing to run, as the window said.
                        if (updateWindow.IsInitialInstall && !rcloneIsUsable)
                        {
                            return false;
                        }

                        updateDeclined = true;
                    }
                    else if (result != true && !currentVersionExists && !latestVersionExists)
                    {
                        logger.LogInformation("No local version available, trying to download second latest version");
                        var availableReleases = await versionService.GetAvailableReleases(5);

                        if (availableReleases.Count > 1)
                        {
                            var fallback = new UpdateAvailableWindow(currentVersion, availableReleases[1], true);
                            if (await fallback.ShowDialogAsync() != true)
                            {
                                await ThemedMessageBox.ShowAsync(
                                    LocalizationManager.Instance["RcloneDownloadFailedRetried"],
                                    LocalizationManager.Instance["UnexpectedErrorTitle"],
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Error);
                                return false;
                            }
                        }
                        else
                        {
                            await ThemedMessageBox.ShowAsync(
                                LocalizationManager.Instance["RcloneDownloadFailed"],
                                LocalizationManager.Instance["UnexpectedErrorTitle"],
                                MessageBoxButton.OK,
                                MessageBoxImage.Error);
                            return false;
                        }
                    }
                }

                try
                {
                    await rcloneManager.InitializeAsync(allowDownload: !updateDeclined);
                }
                catch (Exception ex)
                {
                    // Not needed to sync anything: the installed rclone runs.
                    logger.LogWarning(ex, "Could not prepare the managed copy of rclone; continuing with the installed one");
                }

                return true;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error during startup");
                await ThemedMessageBox.ShowAsync(
                    string.Format(LocalizationManager.Instance["StartupFailed"], ex.Message),
                    LocalizationManager.Instance["UnexpectedErrorTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return false;
            }
        }

        // ------------------------------------------------------------------ one window

        /// <summary>
        /// True when a copy of DriveSync is already open and has come forward in place of this
        /// one. False in every other case, including any failure along the way.
        /// </summary>
        private static bool HandOverToRunningCopy(Microsoft.Extensions.Logging.ILogger logger, string? folder)
        {
            try
            {
                _instanceMutex = SharedNames.Mutex(InstanceMutexName, true, out var createdNew);

                if (createdNew)
                {
                    _showSignal = SharedNames.Signal(ShowSignalName, EventResetMode.AutoReset)
                                  ?? new EventWaitHandle(false, EventResetMode.AutoReset);
                    _shownSignal = SharedNames.Signal(ShownSignalName, EventResetMode.AutoReset)
                                   ?? new EventWaitHandle(false, EventResetMode.AutoReset);
                    return false;
                }

                _instanceMutex.Dispose();
                _instanceMutex = null;

                if (!EventWaitHandle.TryOpenExisting(ShowSignalName, out var show) ||
                    !EventWaitHandle.TryOpenExisting(ShownSignalName, out var shown))
                {
                    return false;
                }

                using (show)
                using (shown)
                {
                    if (!string.IsNullOrEmpty(folder))
                    {
                        ExplorerMenu.LeaveForRunningCopy(folder);
                    }

                    AllowSetForegroundWindow(AnyProcess);

                    show.Set();
                    var answered = shown.WaitOne(TimeSpan.FromSeconds(5));

                    logger.LogInformation(answered
                        ? "DriveSync is already open; brought that window forward instead"
                        : "Another DriveSync did not answer; opening this one as well");

                    if (!answered && !string.IsNullOrEmpty(folder))
                    {
                        ExplorerMenu.TakeLeftFolders();
                    }

                    return answered;
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not check for a DriveSync that is already open");
                return false;
            }
        }

        /// <summary>Brings the window forward when another start of DriveSync asks for it.</summary>
        private static void ListenForAnotherStart()
        {
            if (_showSignal == null)
            {
                return;
            }

            _showWait = ThreadPool.RegisterWaitForSingleObject(
                _showSignal,
                (_, _) => Ui.Dispatcher.BeginInvoke(() =>
                {
                    var window = Window;
                    if (window == null)
                    {
                        return;
                    }

                    try
                    {
                        window.AppWindow.Show();
                        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
                        {
                            presenter.Restore();
                        }

                        window.Activate();
                        _shownSignal?.Set();

                        foreach (var folder in ExplorerMenu.TakeLeftFolders())
                        {
                            Main.OpenFolderFromExplorer(folder);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "Could not bring the window forward for another start");
                    }
                }),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }

        /// <summary>What was open as a folder or shared when DriveSync last closed.</summary>
        private async Task ReopenLiveLocationsAsync(Microsoft.Extensions.Logging.ILogger logger)
        {
            try
            {
                var rcloneService = ServiceProvider.GetRequiredService<IRcloneService>();
                var remotes = (await rcloneService.ListRemotes()).Select(r => r.TrimEnd(':')).ToList();
                var notifications = ServiceProvider.GetService<NotificationService>();

                await LiveLocations.ReopenRememberedAsync(
                    remotes,
                    (remote, reason) => notifications?.ShowNotice(
                        LocalizationManager.Instance["ReopenFailedTitle"],
                        string.Format(LocalizationManager.Instance["ReopenFailed"], remote, reason)),
                    _closing.Token);
            }
            catch (OperationCanceledException)
            {
                // Closing meanwhile.
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not open again what was open when DriveSync last closed");
            }
        }

        /// <summary>
        /// Asks to put right the tasks this process could not, at most once a week if the answer
        /// was no, and does it with a start of DriveSync that Windows asks to allow.
        /// </summary>
        private static async Task OfferToLowerAsync(IReadOnlyCollection<string> raised, Microsoft.Extensions.Logging.ILogger? logger)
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
            var answer = await ThemedMessageBox.ShowAsync(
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
                using var process = Process.Start(new ProcessStartInfo(ScheduledRun.CurrentExecutable, TaskRights.Argument)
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
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                // Windows' question was answered no.
                AppSettings.Update(s => s.TaskRightsDeclinedUtc = DateTime.UtcNow);
                return;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not start DriveSync to lower its tasks' rights");
            }

            var still = TaskRights.StillRaised();
            if (still.Count > 0)
            {
                await ThemedMessageBox.ShowAsync(
                    string.Format(text["TaskRightsNotChanged"], string.Join(", ", still.Take(6))),
                    text["TaskRightsTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
    }
}
