using System.Diagnostics;
using DriveSync.WinUI.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace DriveSync.WinUI.Pages
{
    /// <summary>A part of DriveSync not yet made in WinUI: said so, with the way to it in the WPF app.</summary>
    public sealed partial class PortingPage : Page
    {
        public PortingPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            var key = e.Parameter as string switch
            {
                "Sync" => "NavSync",
                "Schedules" => "ManageSchedules",
                "Storage" => "ManageRemotes",
                "History" => "NavHistory",
                "Restore" => "NavRestore",
                "Deletions" => "NavDeletions",
                _ => "ApplicationTitle"
            };
            Heading.Text = L.T(key);
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            if (!OpenClassic())
            {
                Problem.Text = L.T("WinUIClassicNotFound");
            }
        }

        /// <summary>
        /// Starts the WPF DriveSync: the installed one, or the one built beside this. True if one
        /// was found. Opened as any program is, with the person's own rights.
        /// </summary>
        public static bool OpenClassic()
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DriveSync", "DriveSync.exe"),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "DriveSync.exe")),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\..\..\..\bin\Debug\net8.0-windows10.0.17763.0\DriveSync.exe"))
            };

            var found = candidates.FirstOrDefault(File.Exists);
            if (found == null)
            {
                return false;
            }

            Process.Start(new ProcessStartInfo(found) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(found)! });
            return true;
        }
    }
}
