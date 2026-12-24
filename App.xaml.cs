using System;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using DriveSync.WPF.ViewModels;
using DriveSync.WPF.Views;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Serilog;
using Serilog.Events;

namespace DriveSync.WPF
{
    public partial class App : Application
    {
        public static IServiceProvider ServiceProvider { get; private set; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDPIAware();

        [DllImport("shcore.dll", SetLastError = true)]
        private static extern int SetProcessDpiAwareness(PROCESS_DPI_AWARENESS awareness);

        private enum PROCESS_DPI_AWARENESS
        {
            Process_DPI_Unaware = 0,
            Process_System_DPI_Aware = 1,
            Process_Per_Monitor_DPI_Aware = 2
        }

        public App()
        {
            if (Environment.OSVersion.Version >= new Version(6, 3, 0))
            {
                try
                {
                    SetProcessDpiAwareness(PROCESS_DPI_AWARENESS.Process_Per_Monitor_DPI_Aware);
                }
                catch (Exception)
                {
                    SetProcessDPIAware();
                }
            }
            else if (Environment.OSVersion.Version >= new Version(6, 0))
            {
                SetProcessDPIAware();
            }

            InitializeComponent();
            var serviceCollection = new ServiceCollection();
            ConfigureServices(serviceCollection);

            // Unhandled failures are the whole reason for having a log file.
            //
            // A fault in one corner of the interface used to take the whole application with
            // it: the window simply vanished, with no word to the person using it and no clue
            // where to look. Marking it handled keeps the window there. The work that faulted
            // is abandoned either way, so the difference is only whether anything is left to
            // carry on with, and for someone in the middle of organising their files that
            // difference is the whole thing.
            DispatcherUnhandledException += (_, args) =>
            {
                Log.Fatal(args.Exception, "Unhandled exception on the UI thread");

                // A scheduled run has nobody to show a message to and nothing to carry on
                // with. Letting it end is what makes Windows record the run as failed.
                if (IsBackgroundRun)
                {
                    return;
                }

                args.Handled = true;
                ReportUnexpectedFailure();
            };

            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                Log.Fatal(args.ExceptionObject as Exception, "Unhandled exception on a background thread");

            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                Log.Error(args.Exception, "Unobserved task exception");
                args.SetObserved();
            };
            ServiceProvider = serviceCollection.BuildServiceProvider();

            // Subscribed whatever the current preference is. The accent is followed even
            // when the user has pinned light or dark, and turning "follow the system" on
            // later then takes effect without restarting the application.
            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;

            // And asked again whenever DriveSync is brought to the front, in case Windows'
            // notice of a change never arrived: coming back from Windows' colour settings is
            // then enough for the new colours to show.
            Activated += App_Activated;
        }

        private void App_Activated(object? sender, EventArgs e)
        {
            try
            {
                if (DriveSync.WPF.Services.SystemAppearance.ChangedSinceApplied())
                {
                    var theme = AppSettings.Load().GetEffectiveTheme();
                    Log.Information("Windows' colours changed while DriveSync was in the background; applying the {Theme} theme", theme);
                    ServiceProvider?.GetService<MainViewModel>()?.ApplyTheme(theme);
                }
            }
            catch (Exception error)
            {
                Log.Warning(error, "Could not follow a change to Windows' colours");
            }
        }

        /// <summary>Where the rolling log files live, alongside the app's other user data.</summary>
        private static string LogDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "Logs");

        /// <summary>
        /// Builds the file logger. Console and Debug reach nobody in a released WinExe,
        /// so without this every LogError in the application went nowhere and failures
        /// left no trace to diagnose afterwards.
        /// </summary>
        private const string LogOutputTemplate =
            "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

        private static Serilog.ILogger CreateFileLogger()
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
            }
            catch
            {
                return Serilog.Core.Logger.None;
            }

            var logPath = Path.Combine(LogDirectory, "drivesync-.log");

            // Preferred: a shared handle (so a second instance can still log) with both
            // daily and size based rolling.
            try
            {
                return new LoggerConfiguration()
                    .MinimumLevel.Debug()
                    .WriteTo.File(
                        logPath,
                        restrictedToMinimumLevel: LogEventLevel.Debug,
                        outputTemplate: LogOutputTemplate,
                        rollingInterval: RollingInterval.Day,
                        retainedFileCountLimit: 14,
                        fileSizeLimitBytes: 10 * 1024 * 1024,
                        rollOnFileSizeLimit: true,
                        shared: true)
                    .CreateLogger();
            }
            catch
            {
                // Some sink option combinations are rejected at configuration time, and the
                // file may simply be locked. Neither is a reason to stop the app starting.
            }

            // Fallback: plain daily rolling, exclusive handle.
            try
            {
                return new LoggerConfiguration()
                    .MinimumLevel.Debug()
                    .WriteTo.File(
                        logPath,
                        restrictedToMinimumLevel: LogEventLevel.Debug,
                        outputTemplate: LogOutputTemplate,
                        rollingInterval: RollingInterval.Day,
                        retainedFileCountLimit: 14)
                    .CreateLogger();
            }
            catch
            {
                return Serilog.Core.Logger.None;
            }
        }

        private void ConfigureServices(ServiceCollection services)
        {
            Log.Logger = CreateFileLogger();

            services.AddLogging(builder =>
            {
                builder.AddConsole();
                builder.AddDebug();

                // dispose:false - the logger is closed explicitly in OnExit so the final
                // writes are flushed even when the provider is torn down late.
                builder.AddSerilog(Log.Logger, dispose: false);
                builder.SetMinimumLevel(LogLevel.Debug);
            });

            // Register RcloneVersionService first
            services.AddSingleton<IRcloneVersionService, RcloneVersionService>();

            // Then register RcloneManager that depends on it
            services.AddSingleton<RcloneManager>();

            // Register other services
            services.AddSingleton<IRcloneService, RcloneService>();
            services.AddSingleton<RemotePreviewCache>();
            services.AddSingleton<NotificationService>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<MainWindow>();
        }

        /// <summary>
        /// True when Windows started the application to carry out a schedule, with no window.
        /// </summary>
        public static bool IsBackgroundRun { get; private set; }

        // The window and its model once they exist, so the way out can stop a run without
        // asking the service provider, which would build them during a scheduled run.
        private MainWindow? _mainWindow;
        private MainViewModel? _mainViewModel;

        // One window's worth of DriveSync per signed in user. With the icon beside the clock,
        // closing the window only hides it, and starting DriveSync again used to open a second
        // copy, with a second icon and the chance of two syncs over the same files, instead of
        // bringing back the one already there. Scheduled runs are not affected: each is a
        // process of its own and never takes part in this.
        private const string InstanceMutexName = @"Local\DriveSync.Window";
        private const string ShowSignalName = @"Local\DriveSync.Window.Show";
        private const string ShownSignalName = @"Local\DriveSync.Window.Shown";

        private static Mutex? _instanceMutex;
        private static EventWaitHandle? _showSignal;
        private static EventWaitHandle? _shownSignal;
        private static RegisteredWaitHandle? _showWait;

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);

        private const int AnyProcess = -1;

        /// <summary>
        /// True when a copy of DriveSync is already open and has come forward in place of this
        /// one, which should then end. False in every other case, including any failure along
        /// the way: this copy then simply opens as it always has. A copy that is stuck, or still
        /// starting and has no window yet, does not answer, and this one opens rather than
        /// leaving the user with nothing.
        /// </summary>
        private static bool HandOverToRunningCopy(Microsoft.Extensions.Logging.ILogger logger, string? folder)
        {
            try
            {
                _instanceMutex = SharedNames.Mutex(InstanceMutexName, true, out var createdNew);

                if (createdNew)
                {
                    // Made so that a later start can open them whatever its rights; see SharedNames.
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
                    // A folder chosen in Explorer goes to the open copy with the request to come
                    // forward; the signal itself can carry nothing.
                    if (!string.IsNullOrEmpty(folder))
                    {
                        ExplorerMenu.LeaveForRunningCopy(folder);
                    }

                    // Lets the open copy put its window in front; otherwise Windows only flashes
                    // its button, since it was not the program the user just started.
                    AllowSetForegroundWindow(AnyProcess);

                    show.Set();
                    var answered = shown.WaitOne(TimeSpan.FromSeconds(5));

                    logger.LogInformation(
                        answered
                            ? "DriveSync is already open; brought that window forward instead"
                            : "Another DriveSync did not answer; opening this one as well");

                    if (!answered && !string.IsNullOrEmpty(folder))
                    {
                        // This copy opens instead and takes the folder itself.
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

        /// <summary>
        /// Brings the window forward when another start of DriveSync asks for it, and answers
        /// once it has. Not answered before the window exists, so a start during this copy's
        /// own startup opens normally rather than vanishing.
        /// </summary>
        private void ListenForAnotherStart()
        {
            if (_showSignal == null)
            {
                return;
            }

            _showWait = ThreadPool.RegisterWaitForSingleObject(
                _showSignal,
                (_, _) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    var window = _mainWindow;
                    if (window == null)
                    {
                        return;
                    }

                    try
                    {
                        window.Show();

                        if (window.WindowState == WindowState.Minimized)
                        {
                            window.WindowState = WindowState.Normal;
                        }

                        window.Activate();
                        _shownSignal?.Set();

                        // A folder chosen in Explorer by the start that asked.
                        foreach (var folder in ExplorerMenu.TakeLeftFolders())
                        {
                            _mainViewModel?.OpenFolderFromExplorer(folder);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "Could not bring the window forward for another start");
                    }
                })),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }

        /// <summary>
        /// The icon in the notification area, while there is one. Held here so that saving the
        /// settings can have it appear or disappear at once.
        /// </summary>
        public static TrayPresence? Tray { get; private set; }

        private bool _reportingFailure;
        private DateTime _lastFailureReport = DateTime.MinValue;

        /// <summary>
        /// Says that something went wrong, once.
        ///
        /// Held to one message at a time and one a minute, because a fault that repeats with
        /// every frame drawn would otherwise bury the screen under its own explanations, and
        /// the second dialog tells nobody anything the first one did not.
        /// </summary>
        private void ReportUnexpectedFailure()
        {
            if (_reportingFailure || DateTime.UtcNow - _lastFailureReport < TimeSpan.FromMinutes(1))
            {
                return;
            }

            _reportingFailure = true;

            try
            {
                ThemedMessageBox.Show(
                    LocalizationManager.Instance["UnexpectedErrorBody"],
                    LocalizationManager.Instance["UnexpectedErrorTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                // The report itself failing is not worth a second failure to report.
                Log.Error(ex, "Could not tell the user about the failure");
            }
            finally
            {
                _lastFailureReport = DateTime.UtcNow;
                _reportingFailure = false;
            }

            // Nothing left to use. Until the main window is up the application is set to keep
            // running until it is told to stop, so surviving a failure at that point would
            // leave a process with no window and no way to close it short of the task list.
            // Ending deliberately is the kinder outcome.
            if (!Windows.OfType<Window>().Any(w => w.IsVisible))
            {
                Log.Information("Nothing left on screen after the failure, so closing");
                Shutdown();
            }
        }

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Started by the uninstaller, to take away what would point at a removed program.
            // No window, no rclone, no taking part in the one-window rule.
            if (UninstallCleanup.Requested(e.Args))
            {
                IsBackgroundRun = true;
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var cleanupLogger = ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger("Uninstall");
                Shutdown(UninstallCleanup.Run(e.Args, cleanupLogger));
                return;
            }

            // Started, with Windows' permission, only to take administrator rights away from the
            // tasks an older version made. No window, and gone as soon as that is done.
            if (TaskRights.Requested(e.Args))
            {
                IsBackgroundRun = true;
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var rightsLogger = ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger("TaskRights");
                Shutdown(await TaskRights.RunLoweringAsync(ServiceProvider.GetService<IRcloneService>(), rightsLogger));
                return;
            }

            // Before any window exists, so that no icon is ever drawn without the guard.
            IconSafety.Install();

            // And so that no window is the first to ask for one of WPF-UI's accent brushes.
            FluentResources.Prepare();

            // Before any rclone is started, scheduled runs included: if rclone's settings are
            // protected by a password, every rclone from here needs it, and none may wait for
            // someone to type it.
            ConfigPassword.ApplyToProcess();

            // Started by Windows for a schedule. Nothing of the window is wanted: not the
            // update check, not the theme, not the task migration, which only a person
            // opening the application should trigger. The run is carried out and the
            // application ends with rclone's exit code, which Windows keeps as the result.
            if (ScheduledRun.TryGetTaskName(e.Args, out var scheduledTask))
            {
                IsBackgroundRun = true;
                ShutdownMode = ShutdownMode.OnExplicitShutdown;

                var runLogger = ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger("ScheduledRun");

                // Snapshots an earlier run took and could not remove, ended part way.
                await LocalSnapshot.CleanUpLeftoversAsync();

                // Where this run's own lines begin in the schedule's log, for the record of runs.
                var runLogPath = ScheduledTaskMigration.ScheduledLogPath(scheduledTask);
                var runLogBefore = File.Exists(runLogPath) ? new FileInfo(runLogPath).Length : 0;
                var runStartedUtc = DateTime.UtcNow;

                var exitCode = await ScheduledRun.RunAsync(
                    scheduledTask, ServiceProvider.GetService<IRcloneService>(), runLogger);

                RunLedger.RecordScheduled(scheduledTask, exitCode, runLogPath, runLogBefore, runStartedUtc);

                Shutdown(exitCode);
                return;
            }

            // Set shutdown mode before any windows are shown
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // Started from "Sync with DriveSync" in Explorer, for this folder.
            ExplorerMenu.TryGetFolder(e.Args, out var explorerFolder);

            // Started from a shortcut or another program to run a saved job. A DriveSync already
            // open is handed the job and runs it; otherwise this start runs it once it is open.
            JobCommandLine.TryGetJob(e.Args, out var commandJob);

            // Already open, perhaps only beside the clock: that window comes forward instead.
            var startupLogger = ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger<App>();
            // Asked only when a copy is open: otherwise nothing answers, and waiting for an answer
            // only delays this start by the seconds the question is given.
            var copyOpen = Mutex.TryOpenExisting(InstanceMutexName, out var openCopy);
            openCopy?.Dispose();

            if (commandJob.Length > 0 && copyOpen && JobCommandLine.HandOver(commandJob))
            {
                startupLogger?.LogInformation("Handed the job {Job} to the DriveSync already open", commandJob);
                if (startupLogger != null)
                {
                    HandOverToRunningCopy(startupLogger, null);
                }

                Shutdown();
                return;
            }

            if (startupLogger != null && HandOverToRunningCopy(startupLogger, explorerFolder))
            {
                if (commandJob.Length > 0)
                {
                    // Open, but it did not take the job: said rather than lost without a word.
                    ThemedMessageBox.Show(
                        string.Format(LocalizationManager.Instance["JobCommandNotHandedOver"], commandJob),
                        LocalizationManager.Instance["ApplicationTitle"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }

                Shutdown();
                return;
            }

            ListenForAnotherStart();

            if (Environment.OSVersion.Version >= new Version(10, 0, 15063))
            {
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.Default;
            }

            var rcloneManager = ServiceProvider.GetService<RcloneManager>();
            var versionService = ServiceProvider.GetService<IRcloneVersionService>();
            var logger = ServiceProvider.GetService<ILoggerFactory>().CreateLogger<App>();

            try
            {
                // Asking GitHub which rclone is newest is a convenience, not something the
                // application needs in order to run. It is given a short budget here and is
                // never allowed to fail the start.
                //
                // It used to be awaited outright, with two consequences. When GitHub could
                // not be reached the exception travelled up and ended startup with a
                // "Startup Error" box and nothing else, even though rclone was installed and
                // every local feature would have worked. And when GitHub was merely slow the
                // window waited behind this client's five minute timeout before appearing.
                logger.LogInformation("Checking for rclone updates...");

                bool isUpdateAvailable = false;
                string latestVersion = string.Empty;
                string currentVersion = string.Empty;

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
                    // Observed on purpose, so a failure here cannot come back later as an
                    // unhandled exception from a task nobody was waiting on.
                    _ = checkTask.ContinueWith(
                        task => logger.LogWarning(task.Exception, "Could not check for a newer rclone"),
                        TaskContinuationOptions.OnlyOnFaulted);

                    logger.LogWarning("No answer about newer rclone versions in time; starting without it");
                }

                // Check if the current version exists locally
                string baseDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DriveSync",
                    "RcloneVersions"
                );

                // Check paths for both current and latest versions
                string currentVersionPath = !string.IsNullOrEmpty(currentVersion)
                    ? Path.Combine(baseDirectory, $"v{currentVersion}", "rclone.exe")
                    : string.Empty;

                string latestVersionPath = !string.IsNullOrEmpty(latestVersion)
                    ? Path.Combine(baseDirectory, $"v{latestVersion}", "rclone.exe")
                    : string.Empty;

                bool currentVersionExists = !string.IsNullOrEmpty(currentVersionPath) && File.Exists(currentVersionPath);
                bool latestVersionExists = !string.IsNullOrEmpty(latestVersionPath) && File.Exists(latestVersionPath);

                logger.LogInformation($"Version check: Current: {currentVersion} (exists: {currentVersionExists}), " +
                                    $"Latest: {latestVersion} (exists: {latestVersionExists})");

                // Whether this folder holds a copy of rclone that the application put there.
                bool managedVersionExists = currentVersionExists || latestVersionExists;

                // The application does not actually run the copies in that folder: it runs
                // whichever rclone the system path resolves, so an installed, working rclone
                // is enough to start with. Without this check an empty folder blocked every
                // start behind a download, and a download that failed ended startup in
                // "Critical Error" and a shutdown, even though rclone was installed and
                // working the whole time.
                bool rcloneIsUsable = managedVersionExists;

                if (!rcloneIsUsable)
                {
                    var rcloneService = ServiceProvider.GetService<IRcloneService>();
                    rcloneIsUsable = rcloneService != null && await rcloneService.ValidateRcloneInstallation();
                    logger.LogInformation(
                        $"No managed copy of rclone; the one on the system path is usable: {rcloneIsUsable}");
                }

                // Download only when there is no usable rclone at all, or when the
                // application is managing rclone itself and a newer version exists.
                bool needToDownload = !rcloneIsUsable || (isUpdateAvailable && managedVersionExists);
                var updateDeclined = false;

                if (needToDownload)
                {
                    logger.LogInformation($"Download needed: {(isUpdateAvailable ? "Update available" : "No local version found")}");

                    // Show blocking update window
                    var updateWindow = new UpdateAvailableWindow(currentVersion, latestVersion);
                    updateWindow.Owner = null; // No owner since MainWindow isn't created yet
                    bool? result = updateWindow.ShowDialog();

                    logger.LogInformation($"Update dialog result: {result}");

                    if (updateWindow.Declined)
                    {
                        // Closed by the user. With no rclone at all there is nothing to run, so
                        // DriveSync ends, as the window said it would. Otherwise it carries on
                        // with the rclone it has, and nothing is downloaded behind the answer.
                        if (updateWindow.IsInitialInstall && !rcloneIsUsable)
                        {
                            Shutdown();
                            return;
                        }

                        updateDeclined = true;
                    }
                    else if (result != true)
                    {
                        logger.LogWarning("Download was not successful");
                        // If we have no version at all and download failed, try to get the second latest version
                        if (!currentVersionExists && !latestVersionExists)
                        {
                            logger.LogInformation("No local version available, trying to download second latest version");

                            // Get available releases
                            var availableReleases = await versionService.GetAvailableReleases(5);

                            if (availableReleases.Count > 1)
                            {
                                string secondLatestVersion = availableReleases[1]; // Index 1 is the second latest
                                logger.LogInformation($"Attempting to download version {secondLatestVersion}");

                                // Show blocking update window for second latest version
                                var fallbackUpdateWindow = new UpdateAvailableWindow(currentVersion, secondLatestVersion, true);
                                fallbackUpdateWindow.Owner = null;
                                bool? fallbackResult = fallbackUpdateWindow.ShowDialog();

                                if (fallbackResult != true)
                                {
                                    logger.LogError("Failed to download both latest and second latest versions, application will now exit");
                                    ThemedMessageBox.Show(
                                        LocalizationManager.Instance["RcloneDownloadFailedRetried"],
                                        LocalizationManager.Instance["UnexpectedErrorTitle"],
                                        MessageBoxButton.OK,
                                        MessageBoxImage.Error
                                    );
                                    Shutdown();
                                    return;
                                }
                            }
                            else
                            {
                                logger.LogError("No alternative versions available, application will now exit");
                                ThemedMessageBox.Show(
                                    LocalizationManager.Instance["RcloneDownloadFailed"],
                                    LocalizationManager.Instance["UnexpectedErrorTitle"],
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Error
                                );
                                Shutdown();
                                return;
                            }
                        }
                    }
                }
                else
                {
                    logger.LogInformation("No download needed, using existing version");
                }

                // Continue with normal startup
                logger.LogInformation("Initializing rclone manager...");

                try
                {
                    await rcloneManager.InitializeAsync(allowDownload: !updateDeclined);
                }
                catch (Exception ex)
                {
                    // This keeps the application's own copies of rclone in order and asks
                    // GitHub about releases to do it. Neither is needed to sync anything:
                    // the application runs the rclone that is installed. Letting it throw
                    // meant an unreachable GitHub stopped the application from opening.
                    logger.LogWarning(ex,
                        "Could not prepare the managed copy of rclone; continuing with the installed one");
                }

                // Scheduled syncs made by older versions were registered as shell commands.
                // Nothing ships that way any more, but a task keeps the command line it was
                // created with, so any left over are rewritten to start rclone directly.
                // Ordinarily there are none and this costs one look at the task list.
                try
                {
                    var moved = ScheduledTaskMigration.Run(
                        ServiceProvider.GetService<IRcloneService>(), logger);

                    if (moved > 0)
                    {
                        logger.LogInformation(
                            "{Count} scheduled sync(s) now start rclone directly", moved);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Could not review the scheduled syncs");
                }

                // Tasks an older version made still start DriveSync as an administrator. Put
                // right here as far as this process may: all of them when it is one, as it is when
                // such a task started it. The rest are asked about once the window is up.
                var stillRaised = TaskRights.Lower(logger);

                // rclone's settings protected by a password this application does not hold:
                // protected outside it, or with the one kept here lost. Asked for now, before
                // the window lists the locations, since without it none of them can be read.
                // Leaving it for later is allowed; the settings offer the same question again.
                try
                {
                    if (await ConfigPassword.StatusAsync() == ConfigProtection.Locked)
                    {
                        logger.LogWarning("rclone's settings are protected by a password DriveSync does not have");
                        ConfigUnlockPrompt.Ask(null);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Could not tell whether rclone's settings can be read");
                }

                var settings = AppSettings.Load();

                // Kept in step with the setting at every start, which also repairs it when the
                // application has been moved since it was switched on.
                StartupRegistration.Apply(settings.LaunchAtStartup, logger);
                ExplorerMenu.Apply(settings.ExplorerMenu, logger);

                // Snapshots of the drive a sync was cut off from removing. Not awaited: nothing
                // here needs them gone first, and the window should not wait on it.
                _ = LocalSnapshot.CleanUpLeftoversAsync();

                var mainViewModel = ServiceProvider.GetService<MainViewModel>();

                if (mainViewModel != null)
                {
                    // Apply theme settings
                    string themeToApply = settings.UseSystemTheme ?
                        AppSettings.DetectSystemTheme() :
                        settings.Theme;

                    logger.LogInformation($"Applying theme: {themeToApply}");
                    mainViewModel.ApplyTheme(themeToApply);
                }

                // Show the main window
                logger.LogInformation("Starting main window...");
                var mainWindow = ServiceProvider.GetService<MainWindow>();
                MainWindow = mainWindow;
                _mainWindow = mainWindow;
                _mainViewModel = mainViewModel;

                // Show main window
                mainWindow?.Show();

                if (stillRaised.Count > 0)
                {
                    _ = Dispatcher.InvokeAsync(
                        () => TaskRights.OfferToLowerAsync(stillRaised, logger),
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                }

                // Beside the clock, if that was asked for. After the window exists, because it
                // is the window it puts away and brings back.
                if (mainWindow != null)
                {
                    Tray = new TrayPresence(
                        mainWindow,
                        mainViewModel,
                        ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger<TrayPresence>());
                }

                // A folder chosen in Explorer, by this start or one that arrived while it began.
                if (mainViewModel != null)
                {
                    // The home page's figures, and the weekly report while DriveSync stays open.
                    mainViewModel.RefreshHomeSoon();
                    mainViewModel.StartWeeklyReports();

                    if (!string.IsNullOrEmpty(explorerFolder))
                    {
                        mainViewModel.OpenFolderFromExplorer(explorerFolder);
                    }

                    foreach (var left in ExplorerMenu.TakeLeftFolders())
                    {
                        mainViewModel.OpenFolderFromExplorer(left);
                    }

                    // Jobs to run when a drive is plugged in, and jobs asked for by later starts.
                    if (mainWindow != null)
                    {
                        mainViewModel.ListenForDrives(mainWindow);
                    }

                    var model = mainViewModel;
                    JobCommandLine.Listen(job => Dispatcher.InvokeAsync(() => model.RunJobFromCommandLine(job)));

                    if (commandJob.Length > 0)
                    {
                        mainViewModel.RunJobFromCommandLine(commandJob);
                    }
                }

                // What was open as a folder or shared when DriveSync last closed.
                if (settings.ReopenLiveLocations)
                {
                    _ = ReopenLiveLocationsAsync(logger);
                }


                // After showing the main window, set shutdown mode to close when main window closes
                ShutdownMode = ShutdownMode.OnMainWindowClose;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error during startup");
                ThemedMessageBox.Show(
                    string.Format(LocalizationManager.Instance["StartupFailed"], ex.Message),
                    LocalizationManager.Instance["UnexpectedErrorTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
                Shutdown();
            }
        }

        // Ends work begun at start that is still going when the application closes.
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();

        private async Task ReopenLiveLocationsAsync(Microsoft.Extensions.Logging.ILogger logger)
        {
            try
            {
                var rcloneService = ServiceProvider.GetService<IRcloneService>();
                if (rcloneService == null)
                {
                    return;
                }

                var remotes = (await rcloneService.ListRemotes())
                    .Select(r => r.TrimEnd(':'))
                    .ToList();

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
                // The locations could not be read, a locked configuration for one; what was open
                // stays noted for the next start.
                logger.LogWarning(ex, "Could not open again what was open when DriveSync last closed");
            }
        }

        private string ExtractVersionFromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "unknown";

            var match = Regex.Match(path, @"v(\d+\.\d+\.\d+)");
            return match.Success ? match.Groups[1].Value : "unknown";
        }

        /// <summary>
        /// Keeps the window looking like the rest of Windows while it is open.
        ///
        /// Switching Windows between light and dark, or picking a different accent, is
        /// broadcast as a settings change carrying "ImmersiveColorSet", which arrives here
        /// as <see cref="UserPreferenceCategory.General"/>. This used to listen only for
        /// <see cref="UserPreferenceCategory.Color"/>, which is the older system colour
        /// notification that a theme switch does not raise, so the window kept whatever
        /// appearance it had started with until it was restarted.
        /// </summary>
        private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General &&
                e.Category != UserPreferenceCategory.Color)
            {
                return;
            }

            Dispatcher.Invoke(() =>
            {
                try
                {
                    var mainViewModel = ServiceProvider.GetService<MainViewModel>();

                    // Re-applying the effective theme also re-reads the accent from Windows,
                    // so a change to the accent alone is followed too, whether or not the
                    // user is letting the system decide light and dark.
                    var theme = AppSettings.Load().GetEffectiveTheme();

                    Log.Information(
                        "System appearance changed ({Category}); applying the {Theme} theme",
                        e.Category, theme);

                    mainViewModel?.ApplyTheme(theme);
                }
                catch (Exception error)
                {
                    Log.Warning(error, "Could not follow the system appearance change");
                }
            });
        }

        /// <summary>
        /// Windows is signing out or shutting down. Nobody is there to answer a question, and
        /// the run ends with the session either way, so it is stopped now, cleanly, rather than
        /// cut off; the window then closes without asking.
        /// </summary>
        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            _mainViewModel?.StopForExit();
            base.OnSessionEnding(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
            Activated -= App_Activated;

            // Nothing more is to be opened again now that everything is about to close.
            _closing.Cancel();

            // Whatever is still running goes with the application rather than carrying on with
            // no window: a sync left behind used to go on copying, and a mirror deleting.
            _mainViewModel?.StopForExit();

            // Locations opened as folders or shared go with it too, each asked to finish properly
            // first: an open folder left behind would go on with no way to close it.
            if (!IsBackgroundRun)
            {
                LiveLocations.StopAll(TimeSpan.FromSeconds(6));
            }

            _showWait?.Unregister(null);
            _showWait = null;
            JobCommandLine.StopListening();

            // A sign in still waiting for the browser would otherwise keep running after the
            // window is gone, holding the port every later sign in needs.
            //
            // Not for a scheduled run, which never starts a sign in. The one waiting on that
            // port then belongs to the application the user has open, and ending a scheduled
            // run would otherwise cut off the sign in they are in the middle of.
            if (!IsBackgroundRun)
            {
                RcloneService.ClearAbandonedSignIn();
            }

            // Windows leaves an icon behind in the notification area when the program that put
            // it there ends without taking it away.
            Tray?.Dispose();
            Tray = null;

            Log.Information("DriveSync exiting");
            Log.CloseAndFlush();

            base.OnExit(e);
        }
    }
}