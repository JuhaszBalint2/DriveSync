using System;
using System.Windows;
using System.Windows.Controls;
using DriveSync.WPF.Views.SettingsPanels;
using Microsoft.Extensions.Logging;
using DriveSync.WPF.Localization;
using System.Linq;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace DriveSync.WPF.Views
{
    public partial class SettingsWindow : ModernWindowBase
    {
        private readonly ILogger<SettingsWindow> _logger;
        private AppSettings _settings;
        private readonly LocalizationManager _localizationManager;

        // Settings panels
        private readonly GeneralSettingsPanel _generalPanel;
        private readonly InterfaceSettingsPanel _interfacePanel;
        private readonly SyncSettingsPanel _syncPanel;
        private readonly PerformanceSettingsPanel _performancePanel;
        private readonly AdvancedSettingsPanel _advancedPanel;

        // Track currently displayed panel
        private UserControl _currentPanel;

        public SettingsWindow(ILogger<SettingsWindow> logger)
        {
            InitializeComponent();
            _logger = logger;
            _settings = AppSettings.Load();
            _localizationManager = LocalizationManager.Instance;

            // Initialize all panels
            _generalPanel = new GeneralSettingsPanel();
            _interfacePanel = new InterfaceSettingsPanel();
            _syncPanel = new SyncSettingsPanel();
            _performancePanel = new PerformanceSettingsPanel();
            _advancedPanel = new AdvancedSettingsPanel();

            // Apply current theme
            ApplyCurrentTheme();

            LoadPanelSettings();
            InitializeNavigation();
        }

        private void ApplyCurrentTheme()
        {
            var settings = AppSettings.Load();
            string effectiveTheme = settings.GetEffectiveTheme();

            // Remove existing theme dictionaries
            var appResources = Application.Current.Resources.MergedDictionaries;
            var existingThemes = appResources
                .Where(d => d.Source != null &&
                    (d.Source.ToString().Contains("LightTheme.xaml") ||
                     d.Source.ToString().Contains("DarkTheme.xaml")))
                .ToList();

            foreach (var theme in existingThemes)
            {
                appResources.Remove(theme);
            }

            // Load the appropriate theme, deciding dark the same way the main window does.
            bool dark = effectiveTheme.Equals("Dark", StringComparison.OrdinalIgnoreCase) ||
                        effectiveTheme.Equals("Sötét", StringComparison.OrdinalIgnoreCase);
            string themePath = dark
                ? "pack://application:,,,/Themes/DarkTheme.xaml"
                : "pack://application:,,,/Themes/LightTheme.xaml";

            var newTheme = new ResourceDictionary { Source = new Uri(themePath, UriKind.Absolute) };
            appResources.Add(newTheme);

            // The accent's shades, the selection tint and the title bar differ between light and
            // dark, and live outside the theme dictionary, so they are worked out again for the
            // theme just put in place.
            DriveSync.WPF.Services.SystemAppearance.ApplyAccent(dark);
        }

        private void LoadPanelSettings()
        {
            try
            {
                _generalPanel.LoadSettings(_settings);
                _interfacePanel.LoadSettings(_settings);
                _syncPanel.LoadSettings(_settings);
                _performancePanel.LoadSettings(_settings);
                _advancedPanel.LoadSettings(_settings);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading settings into panels");
                ThemedMessageBox.Show(
                    _localizationManager["SettingsLoadFailed"],
                    _localizationManager["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void InitializeNavigation()
        {
            // Select first item by default
            if (SettingsNavigation.Items.Count > 0)
            {
                SettingsNavigation.SelectedIndex = 0;
            }

            // Set window title
            Title = _localizationManager["ApplicationSettings"];
        }

        private void SettingsNavigation_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_currentPanel != null)
            {
                SettingsPanels.Children.Remove(_currentPanel);
            }

            // Get the selected item
            var listBoxItem = SettingsNavigation.SelectedItem as ListBoxItem;
            if (listBoxItem == null) return;

            // Find the text content in the Grid's TextBlock
            var textBlock = listBoxItem.Content as TextBlock;
            string selectedText = textBlock?.Text ?? string.Empty;

            // Determine localization key based on the selected panel
            string localizationKey = selectedText switch
            {
                var s when s == _localizationManager["PanelGeneral"] => "PanelGeneral",
                var s when s == _localizationManager["PanelInterface"] => "PanelInterface",
                var s when s == _localizationManager["PanelSync"] => "PanelSync",
                var s when s == _localizationManager["PanelPerformance"] => "PanelPerformance",
                var s when s == _localizationManager["PanelAdvanced"] => "PanelAdvanced",
                _ => "ApplicationSettings"
            };

            // Update header
            SettingsHeader.Text = _localizationManager[localizationKey];

            // Determine which panel to show based on selection
            // These indexes are positions in the navigation list beside them. A panel for
            // settings that were never wired up sat at index 2 without a navigation entry of
            // its own, which shifted every panel below it: choosing Sync opened that panel,
            // Performance opened Sync, and Advanced could not be reached at all.
            _currentPanel = SettingsNavigation.SelectedIndex switch
            {
                0 => _generalPanel,
                1 => _interfacePanel,
                2 => _syncPanel,
                3 => _performancePanel,
                4 => _advancedPanel,
                _ => _generalPanel
            };

            if (_currentPanel != null)
            {
                SettingsPanels.Children.Add(_currentPanel);
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _logger.LogInformation("Saving settings...");

                // The default as it stood before this save, so the main screen's mode is only
                // touched when the default really changed. Read from disk rather than from
                // _settings, which "Reset" may have replaced.
                var previousDefault = AppSettings.ParseSyncMode(AppSettings.Load().DefaultSyncMode);

                // A page that would save something rclone cannot use says so, and the window stays
                // open on it, rather than every sync failing afterwards for a reason seen nowhere.
                var pages = new (object Panel, int Index)[]
                {
                    (_generalPanel, 0), (_interfacePanel, 1), (_syncPanel, 2), (_performancePanel, 3), (_advancedPanel, 4)
                };

                foreach (var (panel, index) in pages)
                {
                    if (panel is SettingsPanels.IValidatingSettingsPanel checking && checking.Validate() is string problem)
                    {
                        SettingsNavigation.SelectedIndex = index;
                        ThemedMessageBox.Show(
                            problem,
                            _localizationManager["ApplicationSettings"],
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        return;
                    }
                }

                // Save settings from all panels
                _generalPanel.SaveSettings(_settings);
                _interfacePanel.SaveSettings(_settings);
                _syncPanel.SaveSettings(_settings);
                _performancePanel.SaveSettings(_settings);
                _advancedPanel.SaveSettings(_settings);

                // Save to file
                _settings.Save();

                // The setting only means something once Windows has been told.
                DriveSync.WPF.Services.StartupRegistration.Apply(_settings.LaunchAtStartup, null);
                DriveSync.WPF.Services.ExplorerMenu.Apply(_settings.ExplorerMenu, null);

                // Likewise the icon beside the clock: turning it on or off should show or hide
                // it now, not at the next start.
                App.Tray?.Reconsider();

                // Apply theme changes
                ApplyCurrentTheme();

                // A new default applies at once, as the choice on the main screen. Only a new
                // one: saving to change the theme or a limit used to reset whatever mode had
                // been picked for the job on screen, and since every default was being stored
                // as Mirror, it quietly switched that job to the mode that deletes files.
                // Never while a run is in progress, which goes on in the mode it started in.
                var newDefault = AppSettings.ParseSyncMode(_settings.DefaultSyncMode);
                var mainViewModel = App.ServiceProvider.GetService<MainViewModel>();

                if (mainViewModel != null && newDefault != previousDefault && !mainViewModel.IsSyncing)
                {
                    mainViewModel.SelectedSyncMode =
                        mainViewModel.AvailableSyncModes.FirstOrDefault(x => x.Value == newDefault)
                        ?? mainViewModel.SelectedSyncMode;
                }

                _logger.LogInformation("Settings saved successfully");

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving settings");
                ThemedMessageBox.Show(
                    string.Format(_localizationManager["SettingsSaveFailed"], ex.Message),
                    _localizationManager["Error"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            _logger.LogInformation("Settings changes cancelled");
            DialogResult = false;
            Close();
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            var result = ThemedMessageBox.Show(
                _localizationManager["ConfirmReset"],
                _localizationManager["Reset"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    _logger.LogInformation("Resetting settings to defaults...");

                    _settings = new AppSettings();
                    LoadPanelSettings();
                    ApplyCurrentTheme();

                    _logger.LogInformation("Settings reset successfully");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error resetting settings");
                    ThemedMessageBox.Show(
                        _localizationManager["SettingsResetFailed"],
                        _localizationManager["Error"],
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            _logger.LogInformation("Settings window closed");
        }
    }
}