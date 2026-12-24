using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DriveSync.WPF.ViewModels
{
    /// <summary>The browser's notices on the window's thread, as WinUI's compiled bindings need them.</summary>
    public partial class DirectoryBrowserViewModel
    {
        protected override void OnPropertyChanged(PropertyChangedEventArgs e)
        {
            if (DriveSync.WinUI.Views.Ui.Dispatcher.CheckAccess())
            {
                base.OnPropertyChanged(e);
            }
            else
            {
                DriveSync.WinUI.Views.Ui.Dispatcher.BeginInvoke(() => base.OnPropertyChanged(e));
            }
        }
    }

    public partial class BrowserItem
    {
        protected override void OnPropertyChanged(PropertyChangedEventArgs e)
        {
            if (DriveSync.WinUI.Views.Ui.Dispatcher.CheckAccess())
            {
                base.OnPropertyChanged(e);
            }
            else
            {
                DriveSync.WinUI.Views.Ui.Dispatcher.BeginInvoke(() => base.OnPropertyChanged(e));
            }
        }
    }
}
