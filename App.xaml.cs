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

            // Before any window exists, so that no icon is ever drawn without the guard.
            IconSafety.Install();

            // Started by Windows for a schedule. Nothing of the window is wanted: not the
            // update check, not the theme, not the task migration, which only a person
            // opening the application should trigger. The run is carried out and the
            // application ends with rclone's exit code, which Windows keeps as the result.
            if (ScheduledRun.TryGetTaskName(e.Args, out var scheduledTask))
            {
                IsBackgroundRun = true;
                ShutdownMode = ShutdownMode.OnExplicitShutdown;

                var runLogger = ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger("ScheduledRun");
                var exitCode = await ScheduledRun.RunAsync(
                    scheduledTask, ServiceProvider.GetService<IRcloneService>(), runLogger);

                Shutdown(exitCode);
                return;
            }

            // Set shutdown mode before any windows are shown
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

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

                if (needToDownload)
                {
                    logger.LogInformation($"Download needed: {(isUpdateAvailable ? "Update available" : "No local version found")}");

                    // Show blocking update window
                    var updateWindow = new UpdateAvailableWindow(currentVersion, latestVersion);
                    updateWindow.Owner = null; // No owner since MainWindow isn't created yet
                    bool? result = updateWindow.ShowDialog();

                    logger.LogInformation($"Update dialog result: {result}");

                    if (result != true)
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
                                        "Failed to download required files after multiple attempts. Please check your internet connection and try again.",
                                        "Critical Error",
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
                                    "Failed to download required files. Please check your internet connection and try again.",
                                    "Critical Error",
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
                    await rcloneManager.InitializeAsync();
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

                var settings = AppSettings.Load();

                // Kept in step with the setting at every start, which also repairs it when the
                // application has been moved since it was switched on.
                StartupRegistration.Apply(settings.LaunchAtStartup, logger);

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

                // Show main window
                mainWindow?.Show();

                // Beside the clock, if that was asked for. After the window exists, because it
                // is the window it puts away and brings back.
                if (mainWindow != null)
                {
                    Tray = new TrayPresence(
                        mainWindow,
                        mainViewModel,
                        ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger<TrayPresence>());
                }


                // After showing the main window, set shutdown mode to close when main window closes
                ShutdownMode = ShutdownMode.OnMainWindowClose;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error during startup");
                ThemedMessageBox.Show(
                    $"A critical error occurred during startup: {ex.Message}\n\n" +
                    "The application will now close.",
                    "Startup Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
                Shutdown();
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

        protected override void OnExit(ExitEventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;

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