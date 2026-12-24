// Ported from the WPF app's InterfaceSettingsPanel.xaml.cs.
using System;
using Microsoft.UI.Xaml.Controls;
using DriveSync.WPF.Localization;
using DriveSync.WPF.ViewModels;

using DriveSync.WinUI.Views;

using DriveSync.WPF;
using DriveSync.WPF.Services;

namespace DriveSync.WinUI.Views.SettingsPanels
{
    public partial class InterfaceSettingsPanel : UserControl, ISettingsPanel
    {
        public InterfaceSettingsPanel()
        {
            InitializeComponent();
            Loaded += (_, _) => ShowAccent();
        }

        /// <summary>The accent Windows reports now, as a swatch and its value.</summary>
        private void ShowAccent()
        {
            try
            {
                // The accent Windows itself reports, as Windows 11's own settings show it.
                var accent = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
                AccentSwatch.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(accent);
                AccentValueText.Text = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
            }
            catch (Exception)
            {
                AccentValueText.Text = string.Empty;
            }
        }

        public void LoadSettings(AppSettings settings)
        {
            // Theme settings
            if (settings.UseSystemTheme)
            {
                ThemeCombo.SelectedIndex = 0; // System
            }
            else
            {
                ThemeCombo.SelectedIndex = settings.Theme == "Light" ? 1 : 2;
            }

            // Font size

            // Language
            LanguageCombo.SelectedIndex = LocalizationManager.Instance.CurrentLanguage == AppLanguage.Hungarian ? 1 : 0;
        }

        public void SaveSettings(AppSettings settings)
        {
            // Theme settings
            settings.UseSystemTheme = ThemeCombo.SelectedIndex == 0;
            settings.Theme = ThemeCombo.SelectedIndex switch
            {
                0 => AppSettings.DetectSystemTheme(),
                1 => "Light",
                _ => "Dark"
            };

            // Font size

            // Language
            LocalizationManager.Instance.CurrentLanguage = LanguageCombo.SelectedIndex == 0
                ? AppLanguage.English
                : AppLanguage.Hungarian;
        }
    }
}