namespace DriveSync.WPF.ViewModels
{
    /// <summary>
    /// The taskbar button's progress, as the WPF app's view model states it. The WinUI window
    /// shows it on its taskbar button through Windows' own taskbar interface.
    /// </summary>
    public enum TaskbarItemProgressState
    {
        None,
        Indeterminate,
        Normal,
        Error,
        Paused
    }
}

namespace DriveSync.WinUI.Views
{
}
