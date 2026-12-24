using DriveSync.Infrastructure.Services;
using DriveSync.WinUI.ViewModels;
using DriveSync.WPF.Services;
using DriveSync.WPF.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Serilog;
using Serilog.Events;

namespace DriveSync.WinUI
{
    /// <summary>
    /// DriveSync as a WinUI 3 app. It runs on the same engine as the WPF app; while it is being
    /// built, the screens not yet made here say so and open the WPF app for that.
    /// </summary>
    public partial class App : Application
    {
        public static MainWindow? Window { get; private set; }

        /// <summary>The home page's and the statistics' figures, kept while the app runs.</summary>
        public static OverviewViewModel Overview { get; } = new OverviewViewModel();

        /// <summary>The engine's services, the same ones the WPF app makes.</summary>
        public static IServiceProvider ServiceProvider { get; private set; } = null!;

        public App()
        {
            InitializeComponent();

            var services = new ServiceCollection();
            ConfigureServices(services);
            ServiceProvider = services.BuildServiceProvider();

            // A fault in one corner of the interface does not take the whole window with it.
            UnhandledException += (_, args) =>
            {
                Log.Fatal(args.Exception, "Unhandled exception on the UI thread");
                if (!IsBackgroundRun)
                {
                    args.Handled = true;
                }
            };

            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                Log.Fatal(args.ExceptionObject as Exception, "Unhandled exception on a background thread");

            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                Log.Error(args.Exception, "Unobserved task exception");
                args.SetObserved();
            };
        }

        /// <summary>True when Windows started the application to carry out a schedule, with no window.</summary>
        public static bool IsBackgroundRun { get; internal set; }

        /// <summary>Where the rolling log files live: the same folder as the WPF app's.</summary>
        private static string LogDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "Logs");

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

            // A shared handle, so the WPF app or a scheduled run can log at the same time.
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
                // Locked, or an option rejected; not a reason not to start.
            }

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

        private static void ConfigureServices(ServiceCollection services)
        {
            Log.Logger = CreateFileLogger();

            services.AddLogging(builder =>
            {
                builder.AddSerilog(Log.Logger, dispose: false);
                builder.SetMinimumLevel(LogLevel.Debug);
            });

            services.AddSingleton<IRcloneVersionService, RcloneVersionService>();
            services.AddSingleton<RcloneManager>();
            services.AddSingleton<IRcloneService, RcloneService>();
            services.AddSingleton<RemotePreviewCache>();
            services.AddSingleton<NotificationService>();
            services.AddSingleton<MainViewModel>();
        }

        /// <summary>The sync screen's model, made once and kept while the app runs.</summary>
        public static MainViewModel Main => ServiceProvider.GetRequiredService<MainViewModel>();

        protected override async void OnLaunched(LaunchActivatedEventArgs args)
        {
            var arguments = Environment.GetCommandLineArgs();
            var snapshot = Value(arguments, "--snapshot");

            // The look-only mode reads a record of runs of its own, never the real one.
            var ledger = Value(arguments, "--ledger");
            if (snapshot != null)
            {
                RunLedger.PathOverride = ledger ?? Path.Combine(snapshot, "runs.jsonl");

                // And the sync screen only reads: nothing followed, nothing told, nothing started.
                MainViewModel.LookOnly = true;
            }

            Views.Ui.Queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            Window = new MainWindow();

            // The sync screen's model, made on the window's thread as WinUI needs.
            _ = Main;

            // Windows' own questions about the Recycle Bin sit in front of this window.
            RecycleBin.OwnerWindowProvider = () => WinRT.Interop.WindowNative.GetWindowHandle(Window);

            Window.Activate();

            if (snapshot != null)
            {
                try
                {
                    var pages = Value(arguments, "--pages");
                    Window.Pages = pages?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    await Window.SnapshotAsync(snapshot);
                    Log.Information("Look-only pictures written to {Folder}", snapshot);
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Look-only pictures failed");
                }
                finally
                {
                    Log.Information("Look-only mode ending");
                    Log.CloseAndFlush();
                    Environment.Exit(0);
                }
            }
        }

        /// <summary>Makes the window again on the given page, as after the language changes.</summary>
        public static void Reopen(string page)
        {
            var old = Window;
            Views.Ui.Queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            Window = new MainWindow();
            Window.Activate();
            Window.Go(page);
            old?.Close();
        }

        private static string? Value(string[] arguments, string name)
        {
            var at = Array.FindIndex(arguments, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
            return at >= 0 && at + 1 < arguments.Length ? arguments[at + 1] : null;
        }
    }
}
