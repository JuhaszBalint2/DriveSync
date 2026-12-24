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

        public static InfoBarSeverity Severity(bool attention) => attention ? InfoBarSeverity.Warning : InfoBarSeverity.Success;

        private static Brush Theme(string key) => (Brush)Application.Current.Resources[key];

        /// <summary>An outcome's colour, always beside its icon and its word, never alone.</summary>
        public static Brush RunBrush(bool failed, bool cancelled) =>
            Theme(failed ? "SystemFillColorCriticalBrush" : cancelled ? "TextFillColorTertiaryBrush" : "SystemFillColorSuccessBrush");

        public static Brush JobBrush(bool? succeeded) =>
            Theme(succeeded switch { true => "SystemFillColorSuccessBrush", false => "SystemFillColorCriticalBrush", _ => "TextFillColorTertiaryBrush" });
    }
}
