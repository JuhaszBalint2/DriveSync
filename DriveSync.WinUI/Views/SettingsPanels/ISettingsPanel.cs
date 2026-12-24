// Ported from the WPF app's ISettingsPanel.cs.
using DriveSync.WinUI.Views;

using DriveSync.WPF;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;

namespace DriveSync.WinUI.Views.SettingsPanels
{
    public interface ISettingsPanel
    {
        void LoadSettings(AppSettings settings);
        void SaveSettings(AppSettings settings);
    }
}