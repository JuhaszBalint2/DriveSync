// Ported from the WPF app's UpdateAvailableWindow: the same steps, words and answers.
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace DriveSync.WinUI.Views
{
    public sealed partial class UpdateAvailableView : UserControl
    {
        private readonly IRcloneVersionService _versionService;
        private readonly RcloneManager _rcloneManager;
        private readonly ILogger? _logger;
        private readonly string _currentVersion;
        private readonly string _targetVersion;
        private readonly bool _isInitialInstall;
        private readonly bool _isFallbackVersion;
        private readonly DispatcherTimer _countdownTimer = new() { Interval = TimeSpan.FromSeconds(1) };
        private int _remainingSeconds = 5;
        private bool _finished;
        private bool _warning;

        public ModalWindow? Host { get; set; }

        /// <summary>The user closed the window rather than let the download run.</summary>
        public bool Declined { get; private set; }

        /// <summary>Whether this was the first installation, with no rclone to fall back on.</summary>
        public bool IsInitialInstall => _isInitialInstall;

        private static bool English => LocalizationManager.Instance.CurrentLanguage == AppLanguage.English;

        public UpdateAvailableView(string currentVersion, string targetVersion, bool isFallbackVersion = false)
        {
            InitializeComponent();

            _versionService = App.ServiceProvider.GetRequiredService<IRcloneVersionService>();
            _rcloneManager = App.ServiceProvider.GetRequiredService<RcloneManager>();
            _logger = App.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger<UpdateAvailableView>();

            _currentVersion = currentVersion;
            _targetVersion = targetVersion;
            _isFallbackVersion = isFallbackVersion;
            _isInitialInstall = string.IsNullOrEmpty(currentVersion) || currentVersion == "0.0.0" || !VersionExists(currentVersion);

            var icon = Path.Combine(AppContext.BaseDirectory, "DriveSync.ico");
            if (File.Exists(icon))
            {
                Logo.Source = new BitmapImage(new Uri(icon));
            }

            ShowWords();
            LocalizationManager.Instance.PropertyChanged += (_, e) =>
            {
                if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == "CurrentLanguage")
                {
                    DispatcherQueue.TryEnqueue(ShowWords);
                }
            };

            // First a countdown, then the choice of language, then the download.
            _countdownTimer.Tick += (_, _) =>
            {
                _remainingSeconds--;
                if (_remainingSeconds <= 0)
                {
                    _countdownTimer.Stop();
                    LocalizationPanel.Visibility = Visibility.Visible;
                    UpdatePanel.Visibility = Visibility.Collapsed;
                }
                else
                {
                    ShowCountdown();
                }
            };
            ShowCountdown();
            _countdownTimer.Start();
        }

        private void ShowCountdown() =>
            CountdownTextBlock.Text = $"Choose language / Válasszon nyelvet ({_remainingSeconds} sec)";

        private void ShowWords()
        {
            LanguageSwitchButton.Content = English ? "Magyar" : "English";
            SubtitleTextBlock.Text = English
                ? "Please wait while DriveSync prepares the update..."
                : "Kérjük várjon, amíg a DriveSync előkészíti a frissítést...";

            if (DownloadProgressBar.IsIndeterminate)
            {
                UpdateMessageText.Text = _isInitialInstall
                    ? (English ? $"Rclone needs to be installed.\nDownloading version: {_targetVersion}"
                               : $"Rclone telepítése szükséges.\nVerziós letöltése: {_targetVersion}")
                    : _isFallbackVersion
                        ? (English ? $"Latest version download failed. Trying alternative version.\nDownloading version: {_targetVersion}"
                                   : $"A legújabb verzió letöltése sikertelen. Alternatív verzió próbálása.\nVerziós letöltése: {_targetVersion}")
                        : (English ? $"Updating rclone\nCurrent Version: {_currentVersion}\nLatest Version: {_targetVersion}"
                                   : $"Rclone frissítése\nJelenlegi verzió: {_currentVersion}\nLegújabb verzió: {_targetVersion}");
            }
        }

        private static bool VersionExists(string version) =>
            !string.IsNullOrEmpty(version) && File.Exists(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DriveSync", "RcloneVersions", $"v{version}", "rclone.exe"));

        private void LanguageSwitchButton_Click(object sender, RoutedEventArgs e) =>
            LocalizationManager.Instance.CurrentLanguage = English ? AppLanguage.Hungarian : AppLanguage.English;

        private async void LanguageButton_Click(object sender, RoutedEventArgs e)
        {
            LocalizationManager.Instance.CurrentLanguage =
                (sender as FrameworkElement)?.Tag as string == "Hungarian" ? AppLanguage.Hungarian : AppLanguage.English;

            LocalizationPanel.Visibility = Visibility.Collapsed;
            UpdatePanel.Visibility = Visibility.Visible;
            CountdownTextBlock.Visibility = Visibility.Collapsed;

            await DownloadAsync();
        }

        private async void CloseButton_Click(object sender, RoutedEventArgs e) => await WarnAndCloseAsync();

        /// <summary>
        /// Closing says what follows, then the window closes without the download. Nothing on
        /// disk is touched: a declined update leaves the installed rclone working; only a first
        /// installation leaves nothing to run, and DriveSync then ends.
        /// </summary>
        public async Task WarnAndCloseAsync()
        {
            if (_finished || _warning)
            {
                return;
            }

            _warning = true;
            var message = _isInitialInstall
                ? (English ? "DriveSync cannot work until rclone is installed, so it will close."
                           : "A DriveSync nem tud működni, amíg az rclone nincs telepítve, ezért bezárul.")
                : (English ? $"The update is skipped. DriveSync carries on with rclone {_currentVersion}."
                           : $"A frissítés elmarad. A DriveSync az rclone {_currentVersion} verzióval folytatja.");

            var countdown = new TextBlock { Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] };
            var body = new StackPanel { Spacing = 12 };
            body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
            body.Children.Add(countdown);

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "DriveSync",
                Content = body,
                CloseButtonText = "OK",
                DefaultButton = ContentDialogButton.Close,
                RequestedTheme = ActualTheme
            };

            var seconds = 4;
            void Say() => countdown.Text = English ? $"Closing in {seconds} seconds..." : $"Bezárás {seconds} másodperc múlva...";
            Say();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                seconds--;
                Say();
                if (seconds <= 0)
                {
                    timer.Stop();
                    dialog.Hide();
                }
            };
            timer.Start();

            try
            {
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "The closing warning could not be shown");
            }

            timer.Stop();

            if (!_finished)
            {
                _logger?.LogInformation(_isInitialInstall
                    ? "rclone installation closed before it finished; DriveSync ends"
                    : "rclone update declined; carrying on with the installed version");
                Declined = true;
                Finish(false);
            }
        }

        private void Finish(bool succeeded)
        {
            if (_finished)
            {
                return;
            }

            _finished = true;
            _countdownTimer.Stop();
            if (Host != null)
            {
                Host.DialogResult = succeeded;
            }
        }

        private void Say(string english, string hungarian) => UpdateMessageText.Text = English ? english : hungarian;

        private async Task DownloadAsync()
        {
            try
            {
                _logger?.LogInformation("Starting {Kind} of version {Version} (Fallback: {Fallback})",
                    _isInitialInstall ? "installation" : "update", _targetVersion, _isFallbackVersion);

                DownloadProgressBar.IsIndeterminate = false;
                DownloadProgressBar.Value = 0;

                var baseDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriveSync", "RcloneVersions");
                Directory.CreateDirectory(baseDirectory);

                var downloadPath = Path.Combine(baseDirectory, $"rclone-v{_targetVersion}-windows-amd64.zip");

                var progress = new Progress<double>(p =>
                {
                    DownloadProgressBar.Value = p;
                    Say($"Downloading: {p:F1}%", $"Letöltés: {p:F1}%");
                });

                var downloaded = _isFallbackVersion
                    ? await _versionService.DownloadSpecificVersion(_targetVersion, downloadPath, progress)
                    : await _versionService.DownloadLatestRclone(downloadPath, progress);

                if (_finished)
                {
                    return;
                }

                if (!downloaded)
                {
                    _logger?.LogWarning("Download failed");
                    await ThemedMessageBox.ShowAsync(
                        English ? "Failed to download the required files. Please check your internet connection and try again."
                                : "A szükséges fájlok letöltése sikertelen. Kérjük, ellenőrizze az internetkapcsolatot és próbálja újra.",
                        English ? "Download Error" : "Letöltési hiba",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                    Finish(false);
                    return;
                }

                DownloadProgressBar.Value = 100;
                Say("Verifying downloaded files...", "Letöltött fájlok ellenőrzése...");

                if (!await Task.Run(() => _versionService.ValidateRcloneFile(downloadPath)))
                {
                    throw new Exception("File validation failed");
                }

                Say("Initializing rclone manager...", "Rclone kezelő inicializálása...");

                if (await _rcloneManager.ReinitializeAsync())
                {
                    _logger?.LogInformation("Installation/Update successful!");
                    Say("Initialization complete!", "Inicializálás befejezve!");
                    Finish(true);
                    return;
                }

                _logger?.LogWarning("Reinitialization failed");
                await ThemedMessageBox.ShowAsync(
                    English ? "The download was successful but failed to initialize. Please try restarting the application."
                            : "A letöltés sikeres volt, de az inicializálás sikertelen. Kérjük, indítsa újra az alkalmazást.",
                    English ? "Initialization Error" : "Inicializálási hiba",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                Finish(false);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error during download");
                if (!_finished)
                {
                    await ThemedMessageBox.ShowAsync(
                        English ? $"An error occurred during download: {ex.Message}" : $"Hiba történt a letöltés során: {ex.Message}",
                        English ? "Download Error" : "Letöltési hiba",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                    Finish(false);
                }
            }
        }
    }

    /// <summary>The rclone download as a window of its own, before the main window exists.</summary>
    public sealed class UpdateAvailableWindow : ModalWindow
    {
        private readonly UpdateAvailableView _view;

        public UpdateAvailableWindow(string currentVersion, string targetVersion, bool isFallbackVersion = false)
        {
            _view = new UpdateAvailableView(currentVersion, targetVersion, isFallbackVersion) { Host = this };
            Content = _view;
            Title = "DriveSync";
            SizeTo(520, 330);

            // The title bar's own close asks as the window's close button does.
            AppWindow.Closing += async (_, args) =>
            {
                args.Cancel = true;
                await _view.WarnAndCloseAsync();
            };
        }

        public bool Declined => _view.Declined;

        public bool IsInitialInstall => _view.IsInitialInstall;
    }
}
