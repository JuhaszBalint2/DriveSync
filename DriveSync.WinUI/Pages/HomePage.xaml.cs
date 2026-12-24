using DriveSync.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DriveSync.WinUI.Pages
{
    /// <summary>The first page: whether everything is as it should be.</summary>
    public sealed partial class HomePage : Page
    {
        public OverviewViewModel Model => App.Overview;

        public HomePage()
        {
            InitializeComponent();
            Loaded += async (_, _) => await Model.RefreshHomeAsync();
        }

        private static DriveSync.WPF.Services.SavedJob? JobOf(object sender) =>
            (sender as FrameworkElement)?.Tag is string id
                ? App.Main.SavedJobs.FirstOrDefault(j => string.Equals(j.Id, id, StringComparison.Ordinal))
                : null;

        /// <summary>A job opened on the sync screen, to look at or change before running it.</summary>
        private void OpenJob_Click(object sender, RoutedEventArgs e)
        {
            if (JobOf(sender) is { } job)
            {
                App.Main.OpenJob(job);
            }
        }

        /// <summary>Run now: the sync screen shows its progress and its Cancel.</summary>
        private void RunJob_Click(object sender, RoutedEventArgs e)
        {
            if (JobOf(sender) is { } job && App.Main.IsIdle)
            {
                App.Window?.Go("Sync");
                Helpers.Commands.Run(App.Main, "RunJob", job);
            }
        }

        private void RunAll_Click(object sender, RoutedEventArgs e)
        {
            if (App.Main.IsIdle)
            {
                App.Window?.Go("Sync");
                Helpers.Commands.Run(App.Main, "RunAllJobs");
            }
        }

        private void Schedules_Click(object sender, RoutedEventArgs e) => App.Window?.Go("Schedules");

        private void Statistics_Click(object sender, RoutedEventArgs e) => App.Window?.Go("Statistics");

        public static InfoBarSeverity Severity(bool attention) => attention ? InfoBarSeverity.Warning : InfoBarSeverity.Success;

        private static Brush Theme(string key) => (Brush)Application.Current.Resources[key];

        /// <summary>An outcome's colour, always beside its icon and its word, never alone.</summary>
        public static Brush RunBrush(bool failed, bool cancelled) =>
            Theme(failed ? "SystemFillColorCriticalBrush" : cancelled ? "TextFillColorTertiaryBrush" : "SystemFillColorSuccessBrush");

        public static Brush JobBrush(bool? succeeded) =>
            Theme(succeeded switch { true => "SystemFillColorSuccessBrush", false => "SystemFillColorCriticalBrush", _ => "TextFillColorTertiaryBrush" });
    }
}
