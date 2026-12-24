// Ported from the WPF app's SettingsWindow: the same five panels, saved the same way.
using DriveSync.WinUI.Views;
using DriveSync.WinUI.Views.SettingsPanels;
using DriveSync.WPF;
using DriveSync.WPF.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DriveSync.WinUI.Pages
{
    public sealed partial class SettingsPage : Page
    {
        private readonly ILogger? _logger = App.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger<SettingsPage>();
        private readonly LocalizationManager _text = LocalizationManager.Instance;

        private readonly GeneralSettingsPanel _generalPanel = new();
        private readonly InterfaceSettingsPanel _interfacePanel = new();
        private readonly SyncSettingsPanel _syncPanel = new();
        private readonly PerformanceSettingsPanel _performancePanel = new();
        private readonly AdvancedSettingsPanel _advancedPanel = new();

        private AppSettings _settings = AppSettings.Load();

        public SettingsPage()
        {
            InitializeComponent();

            // Settings brought in from a file replace what the panels were showing.
            _generalPanel.Imported += (_, _) =>
            {
                _settings = AppSettings.Load();
                Load();
                App.Main.AfterSettingsSaved();
            };

            Load();
            Show(0);
        }

        private UserControl[] Panels => new UserControl[] { _generalPanel, _interfacePanel, _syncPanel, _performancePanel, _advancedPanel };

        private async void Load()
        {
            try
            {
                foreach (var panel in Panels.OfType<ISettingsPanel>())
                {
                    panel.LoadSettings(_settings);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error loading settings into panels");
                await ThemedMessageBox.ShowAsync(
                    _text["SettingsLoadFailed"],
                    _text["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void Show(int index)
        {
            var panels = Panels;
            PanelHost.Content = panels[Math.Clamp(index, 0, panels.Length - 1)];
        }

        private void Sections_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) =>
            Show(sender.Items.IndexOf(sender.SelectedItem));

        private void Select(int index)
        {
            if (index >= 0 && index < Sections.Items.Count)
            {
                Sections.SelectedItem = Sections.Items[index];
            }
        }

        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _logger?.LogInformation("Saving settings...");

                // The default as it stood before this save, so the sync screen's mode is only
                // touched when the default really changed.
                var previousDefault = AppSettings.ParseSyncMode(AppSettings.Load().DefaultSyncMode);
                var previousLanguage = _text.CurrentLanguage;

                // A page that would save something rclone cannot use says so, and stays on screen.
                var panels = Panels;
                for (var index = 0; index < panels.Length; index++)
                {
                    if (panels[index] is IValidatingSettingsPanel checking && checking.Validate() is string problem)
                    {
                        Select(index);
                        await ThemedMessageBox.ShowAsync(
                            problem,
                            _text["ApplicationSettings"],
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        return;
                    }
                }

                foreach (var panel in panels.OfType<ISettingsPanel>())
                {
                    panel.SaveSettings(_settings);
                }

                // Kept with what DriveSync noted for itself while the page was open.
                _settings.SaveChosen();

                // The settings only mean something once Windows has been told.
                // Not from a test profile, which leaves Windows alone.
                if (!AppFolders.IsTestProfile)
                {
                    DriveSync.WPF.Services.StartupRegistration.Apply(_settings.LaunchAtStartup, null);
                    DriveSync.WPF.Services.ExplorerMenu.Apply(_settings.ExplorerMenu, null);
                }

                // The icon beside the clock shows or goes at once, not at the next start.
                App.Tray?.Reconsider();

                // A new default applies at once, as the choice on the sync screen. Only a new one,
                // and never while a run is in progress, which goes on in the mode it started in.
                var newDefault = AppSettings.ParseSyncMode(_settings.DefaultSyncMode);
                var main = App.Main;
                if (newDefault != previousDefault && !main.IsSyncing)
                {
                    main.SelectedSyncMode = main.AvailableSyncModes.FirstOrDefault(x => x.Value == newDefault)
                                            ?? main.SelectedSyncMode;
                }

                // The theme, and the rclone that runs.
                main.AfterSettingsSaved();

                _logger?.LogInformation("Settings saved successfully");
                SavedText.Text = _text["SettingsSaved"];

                // Every word on screen was read when it was made; the window is made again.
                if (_text.CurrentLanguage != previousLanguage)
                {
                    App.Reopen("Settings");
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error saving settings");
                await ThemedMessageBox.ShowAsync(
                    string.Format(_text["SettingsSaveFailed"], ex.Message),
                    _text["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        /// <summary>Puts back what is saved, letting go of the changes made here.</summary>
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            _logger?.LogInformation("Settings changes cancelled");
            _settings = AppSettings.Load();
            Load();
            SavedText.Text = string.Empty;
        }

        private async void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            var result = await ThemedMessageBox.ShowAsync(
                _text["ConfirmReset"],
                _text["Reset"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                // The defaults on the panels; nothing is saved until Save.
                _settings = new AppSettings();
                Load();
                SavedText.Text = string.Empty;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error resetting settings");
                await ThemedMessageBox.ShowAsync(
                    _text["SettingsResetFailed"],
                    _text["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}
