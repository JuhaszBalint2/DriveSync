using DriveSync.WPF;
using DriveSync.WPF.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DriveSync.WinUI.Pages
{
    /// <summary>The settings made here so far: light or dark, and the language. The same settings the WPF app keeps.</summary>
    public sealed partial class SettingsPage : Page
    {
        private bool _ready;

        public SettingsPage()
        {
            InitializeComponent();

            var settings = AppSettings.Load();
            ThemeChoice.SelectedIndex = settings.UseSystemTheme ? 0 : string.Equals(settings.Theme, "Dark", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
            LanguageChoice.SelectedIndex = LocalizationManager.Instance.CurrentLanguage == AppLanguage.Hungarian ? 1 : 0;
            _ready = true;
        }

        private void Theme_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready || (ThemeChoice.SelectedItem as RadioButton)?.Tag is not string choice)
            {
                return;
            }

            AppSettings.Update(s =>
            {
                s.UseSystemTheme = choice == "System";
                if (choice != "System")
                {
                    s.Theme = choice;
                }
            });
            App.Window?.ApplyTheme();
        }

        private void Language_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready || (LanguageChoice.SelectedItem as ComboBoxItem)?.Tag is not string choice)
            {
                return;
            }

            var language = choice == "Hungarian" ? AppLanguage.Hungarian : AppLanguage.English;
            if (LocalizationManager.Instance.CurrentLanguage != language)
            {
                LocalizationManager.Instance.CurrentLanguage = language;

                // Every word on screen was read when it was made; the window is made again.
                App.Reopen("Settings");
            }
        }

        private void OpenClassic_Click(object sender, RoutedEventArgs e) => PortingPage.OpenClassic();
    }
}
