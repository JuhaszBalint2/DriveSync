using DriveSync.WinUI.ViewModels;
using DriveSync.WPF.Services;
using Microsoft.UI.Xaml;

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

        public App()
        {
            InitializeComponent();
        }

        protected override async void OnLaunched(LaunchActivatedEventArgs args)
        {
            var arguments = Environment.GetCommandLineArgs();
            var snapshot = Value(arguments, "--snapshot");

            // The look-only mode reads a record of runs of its own, never the real one.
            var ledger = Value(arguments, "--ledger");
            if (snapshot != null)
            {
                RunLedger.PathOverride = ledger ?? Path.Combine(snapshot, "runs.jsonl");
            }

            Window = new MainWindow();

            // Windows' own questions about the Recycle Bin sit in front of this window.
            RecycleBin.OwnerWindowProvider = () => WinRT.Interop.WindowNative.GetWindowHandle(Window);

            Window.Activate();

            if (snapshot != null)
            {
                try
                {
                    await Window.SnapshotAsync(snapshot);
                }
                finally
                {
                    Environment.Exit(0);
                }
            }
        }

        /// <summary>Makes the window again on the given page, as after the language changes.</summary>
        public static void Reopen(string page)
        {
            var old = Window;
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
