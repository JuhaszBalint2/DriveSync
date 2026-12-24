// Ported from the WPF app's GeneralSettingsPanel.xaml.cs.
using System;
using System.IO;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using DriveSync.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

using DriveSync.WinUI.Views;

using DriveSync.WPF;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;

namespace DriveSync.WinUI.Views.SettingsPanels
{
    public partial class GeneralSettingsPanel : UserControl, ISettingsPanel
    {
        private readonly RcloneManager _rcloneManager;

        /// <summary>Settings were brought in from a file: what the pages show is out of date.</summary>
        public event EventHandler? Imported;

        public GeneralSettingsPanel()
        {
            InitializeComponent();
            _rcloneManager = App.ServiceProvider.GetService<RcloneManager>();

            // A newly downloaded rclone changes which one runs when the choice is left to
            // DriveSync; the line saying so is brought up to date. The box itself is left alone:
            // it holds the user's choice, which a download used to overwrite.
            if (_rcloneManager != null)
            {
                _rcloneManager.RclonePathChanged += (sender, path) =>
                {
                    Ui.Dispatcher.Invoke(UpdateRcloneInUse);
                };
            }

            // Asked each time the panel is shown: it can change outside this window, and the
            // buttons offered depend on it.
            Loaded += async (_, _) => await RefreshConfigPasswordAsync();
        }

        private DriveSync.WPF.Services.ConfigProtection _protection = DriveSync.WPF.Services.ConfigProtection.Unknown;

        private static string Text(string key) => DriveSync.WPF.Localization.LocalizationManager.Instance[key];

        private async System.Threading.Tasks.Task RefreshConfigPasswordAsync()
        {
            try
            {
                ConfigPasswordStatus.Text = Text("ConfigPasswordChecking");
                SetConfigPasswordButton.IsEnabled = false;

                _protection = await DriveSync.WPF.Services.ConfigPassword.StatusAsync();

                ConfigPasswordStatus.Text = _protection switch
                {
                    DriveSync.WPF.Services.ConfigProtection.NotProtected => Text("ConfigNotProtected"),
                    DriveSync.WPF.Services.ConfigProtection.Protected => Text("ConfigProtected"),
                    DriveSync.WPF.Services.ConfigProtection.Locked => Text("ConfigLocked"),
                    _ => Text("ConfigProtectionUnknown")
                };

                var isProtected = _protection == DriveSync.WPF.Services.ConfigProtection.Protected;
                var isLocked = _protection == DriveSync.WPF.Services.ConfigProtection.Locked;

                SetConfigPasswordButton.Content = Text(isProtected ? "ConfigPasswordChange" : "ConfigPasswordSet");
                SetConfigPasswordButton.IsEnabled =
                    isProtected || _protection == DriveSync.WPF.Services.ConfigProtection.NotProtected;
                SetConfigPasswordButton.Visibility = isLocked ? Visibility.Collapsed : Visibility.Visible;
                UnlockConfigButton.Visibility = isLocked ? Visibility.Visible : Visibility.Collapsed;
                RemoveConfigPasswordButton.Visibility = isProtected ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "Could not tell whether the rclone configuration is protected");
                ConfigPasswordStatus.Text = Text("ConfigProtectionUnknown");
            }
        }

        private async void SetConfigPassword_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var changing = _protection == DriveSync.WPF.Services.ConfigProtection.Protected;

                var dialog = new PasswordPromptDialog(
                    Text(changing ? "ConfigPasswordChangeTitle" : "ConfigPasswordSetTitle"),
                    Text("ConfigPasswordSave"),
                    Text("ConfigPasswordSetExplain"),
                    confirm: true,
                    check: password => DriveSync.WPF.Services.ConfigPassword.SetAsync(password))
                {
                    Owner = Ui.Front
                };

                await dialog.ShowDialogAsync();
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Setting the rclone configuration password failed");
            }

            await RefreshConfigPasswordAsync();
        }

        private async void RemoveConfigPassword_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var answer = await ThemedMessageBox.ShowAsync(
                    Text("ConfigPasswordRemoveQuestion"),
                    Text("ConfigPasswordTitle"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (answer != MessageBoxResult.Yes)
                {
                    return;
                }

                RemoveConfigPasswordButton.IsEnabled = false;
                var reason = await DriveSync.WPF.Services.ConfigPassword.RemoveAsync();

                if (reason != null)
                {
                    await ThemedMessageBox.ShowAsync(
                        string.Format(Text("ConfigPasswordRemoveFailed"), reason),
                        Text("ConfigPasswordTitle"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Removing the rclone configuration password failed");
            }
            finally
            {
                RemoveConfigPasswordButton.IsEnabled = true;
            }

            await RefreshConfigPasswordAsync();
        }

        private async void UnlockConfig_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (await ConfigUnlockPrompt.AskAsync(Ui.Front))
                {
                    await RefreshConfigPasswordAsync();
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Unlocking the rclone configuration failed");
            }
        }

        // ------------------------------------------------------------------ moving to another computer

        private void SetTransferBusy(bool busy, string? status)
        {
            ExportButton.IsEnabled = !busy;
            ImportButton.IsEnabled = !busy;
            TransferStatus.Text = status ?? string.Empty;
            TransferStatus.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
        }

        private async void Export_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var owner = Ui.Front;

                // A password of the user's own choosing: the file holds every sign in.
                var prompt = new PasswordPromptDialog(
                    Text("TransferExportTitle"),
                    Text("TransferExportAction"),
                    Text("TransferExportExplain"),
                    confirm: true,
                    check: password => System.Threading.Tasks.Task.FromResult<string?>(
                        password.Length < 8 ? Text("TransferPasswordShort") : null))
                {
                    Owner = owner
                };

                if (await prompt.ShowDialogAsync() != true)
                {
                    return;
                }

                var dialog = new SaveFileDialog
                {
                    Title = Text("TransferExportTitle"),
                    Filter = Text("TransferFileFilter") + " (*" + DriveSync.WPF.Services.SettingsTransfer.FileExtension + ")|*" +
                             DriveSync.WPF.Services.SettingsTransfer.FileExtension,
                    FileName = "DriveSync " + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) +
                               DriveSync.WPF.Services.SettingsTransfer.FileExtension,
                    AddExtension = true,
                    OverwritePrompt = true
                };

                dialog.Owner = owner;
                if (await dialog.ShowDialogAsync() != true)
                {
                    return;
                }

                SetTransferBusy(true, Text("TransferExporting"));

                var problem = await DriveSync.WPF.Services.SettingsTransfer.ExportAsync(dialog.FileName, prompt.Password);

                SetTransferBusy(false, problem == null
                    ? string.Format(Text("TransferExported"), dialog.FileName)
                    : string.Format(Text("TransferExportFailed"), problem));
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Exporting failed");
                SetTransferBusy(false, string.Format(Text("TransferExportFailed"), ex.Message));
            }
        }

        private async void Import_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var owner = Ui.Front;

                var dialog = new OpenFileDialog
                {
                    Title = Text("TransferImportTitle"),
                    Filter = Text("TransferFileFilter") + " (*" + DriveSync.WPF.Services.SettingsTransfer.FileExtension + ")|*" +
                             DriveSync.WPF.Services.SettingsTransfer.FileExtension
                };

                dialog.Owner = owner;
                if (await dialog.ShowDialogAsync() != true)
                {
                    return;
                }

                var path = dialog.FileName;

                // The password is tried while the dialog is open, so a mistyped one is said there.
                var prompt = new PasswordPromptDialog(
                    Text("TransferImportTitle"),
                    Text("TransferImportAction"),
                    Text("TransferImportExplain"),
                    confirm: false,
                    check: password => System.Threading.Tasks.Task.Run<string?>(() =>
                    {
                        try
                        {
                            return DriveSync.WPF.Services.SettingsTransfer.PasswordOpens(path, password)
                                ? null
                                : Text("ImportWrongPassword");
                        }
                        catch (Exception ex)
                        {
                            return ex.Message;
                        }
                    }))
                {
                    Owner = owner
                };

                if (await prompt.ShowDialogAsync() != true)
                {
                    return;
                }

                if (await ThemedMessageBox.ShowAsync(
                        Text("TransferImportQuestion"),
                        Text("TransferImportTitle"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    return;
                }

                SetTransferBusy(true, Text("TransferImporting"));

                var rcloneService = App.ServiceProvider.GetService<IRcloneService>();
                var remotes = rcloneService == null
                    ? new System.Collections.Generic.List<string>()
                    : (await rcloneService.ListRemotes()).Select(r => r.TrimEnd(':')).ToList();

                var outcome = await DriveSync.WPF.Services.SettingsTransfer.ImportAsync(path, prompt.Password, remotes);

                // What the imported settings switch on or off outside this window.
                var imported = AppSettings.Load();
                DriveSync.WPF.Services.StartupRegistration.Apply(imported.LaunchAtStartup, null);
                DriveSync.WPF.Services.ExplorerMenu.Apply(imported.ExplorerMenu, null);

                if (outcome.Language.HasValue)
                {
                    DriveSync.WPF.Localization.LocalizationManager.Instance.CurrentLanguage = outcome.Language.Value;
                }

                App.ServiceProvider.GetService<DriveSync.WPF.ViewModels.MainViewModel>()?.ReloadAfterImport();

                var summary = string.Format(
                    Text("TransferImported"),
                    outcome.LocationsAdded.Count,
                    outcome.JobsAdded,
                    outcome.SchedulesAdded.Count);

                if (outcome.LocationsKept.Count > 0 || outcome.SchedulesKept.Count > 0)
                {
                    summary += Environment.NewLine + Environment.NewLine + string.Format(
                        Text("TransferKeptExisting"),
                        string.Join(", ", outcome.LocationsKept.Concat(outcome.SchedulesKept).Take(8)));
                }

                if (outcome.CommandsLeftOut.Count > 0)
                {
                    summary += Environment.NewLine + Environment.NewLine + string.Format(
                        Text("TransferCommandsLeftOut"), string.Join(", ", outcome.CommandsLeftOut.Take(8)));
                }

                if (outcome.LocationCommandsLeftOut.Count > 0)
                {
                    summary += Environment.NewLine + Environment.NewLine + string.Format(
                        Text("TransferLocationCommandsLeftOut"), string.Join(", ", outcome.LocationCommandsLeftOut.Take(8)));
                }

                if (outcome.Problems.Count > 0)
                {
                    summary += Environment.NewLine + Environment.NewLine + string.Format(
                        Text("TransferProblems"), string.Join(Environment.NewLine, outcome.Problems.Take(5)));
                }

                SetTransferBusy(false, null);

                await ThemedMessageBox.ShowAsync(
                    summary,
                    Text("TransferImportTitle"),
                    MessageBoxButton.OK,
                    outcome.Problems.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);

                // The settings on this page were read before the import, and saving them now would
                // put back what the import replaced: the page reads them again instead.
                Imported?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Importing failed");
                SetTransferBusy(false, string.Format(Text("TransferImportFailed"), ex.Message));
            }
        }

        // ------------------------------------------------------------------ which rclone runs

        private int _inUseRequest;

        private void RclonePathTextBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateRcloneInUse();

        /// <summary>Says which rclone runs with what is in the box now, and which version it is.</summary>
        private async void UpdateRcloneInUse()
        {
            if (RcloneInUseText == null || RclonePathTextBox == null)
            {
                return;
            }

            var typed = RclonePathTextBox.Text?.Trim() ?? string.Empty;
            var used = AppSettings.ResolveRcloneExecutable(typed);
            var request = ++_inUseRequest;

            var version = await System.Threading.Tasks.Task.Run(() => VersionOf(used));
            if (request != _inUseRequest)
            {
                // Something newer was typed meanwhile.
                return;
            }

            var where = string.Equals(used, "rclone", StringComparison.OrdinalIgnoreCase)
                ? Text("RcloneOnSystemPath")
                : used;

            var line = version == null
                ? string.Format(Text("RcloneInUseNoVersion"), where)
                : string.Format(Text("RcloneInUse"), where, version);

            // A program chosen by its full path that is not there is not run; say what is instead.
            if (!AppSettings.IsAutomaticRclone(typed) && Path.IsPathRooted(typed.Trim('"')) && !File.Exists(typed.Trim('"')))
            {
                line = Text("RcloneChosenMissing") + " " + line;
            }

            RcloneInUseText.Text = line;
        }

        /// <summary>The version of an rclone program, or null if it cannot be run.</summary>
        private static string? VersionOf(string executable)
        {
            try
            {
                // DriveSync's own copies live in a folder named for their version.
                var managed = AppSettings.ManagedRcloneExecutable();
                if (managed != null && string.Equals(executable, managed, StringComparison.OrdinalIgnoreCase))
                {
                    var folder = Path.GetFileName(Path.GetDirectoryName(managed)) ?? string.Empty;
                    if (folder.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                    {
                        return folder.Substring(1);
                    }
                }

                if (Path.IsPathRooted(executable) && !File.Exists(executable))
                {
                    return null;
                }

                using var process = new System.Diagnostics.Process
                {
                    StartInfo = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = executable,
                        Arguments = "version",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }
                };

                process.Start();

                // Read alongside the wait, not before it: any program can be chosen here, and one
                // that is not rclone and never ends would otherwise hold this page for good.
                var reading = process.StandardOutput.ReadToEndAsync();
                _ = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(5000) || !reading.Wait(2000))
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                    return null;
                }

                var output = reading.Result;
                var match = System.Text.RegularExpressions.Regex.Match(output, @"rclone\s+v(\S+)");
                return match.Success ? match.Groups[1].Value : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public void LoadSettings(AppSettings settings)
        {
            // The choice itself: empty when it is left to DriveSync. The line below the box says
            // which rclone that comes to.
            RclonePathTextBox.Text = AppSettings.IsAutomaticRclone(settings.RcloneExecutablePath)
                ? string.Empty
                : settings.RcloneExecutablePath.Trim();
            UpdateRcloneInUse();

            LaunchAtStartupCheckBox.IsChecked = settings.LaunchAtStartup;
            MinimizeToTrayCheckBox.IsChecked = settings.MinimizeToTray;
            ShowNotificationsCheckBox.IsChecked = settings.ShowNotifications;
            ReopenLiveLocationsCheckBox.IsChecked = settings.ReopenLiveLocations;
            ExplorerMenuCheckBox.IsChecked = settings.ExplorerMenu;

            LoadAlerts(settings);

            // The stored mode, whichever way it was written, picks the choice carrying it.
            var stored = AppSettings.ParseSyncMode(settings.DefaultSyncMode).ToString();

            DefaultSyncModeCombo.SelectedItem = DefaultSyncModeCombo.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag as string, stored, StringComparison.Ordinal))
                ?? DefaultSyncModeCombo.Items[0];
        }

        public void SaveSettings(AppSettings settings)
        {
            // Empty leaves the choice to DriveSync, stored as rclone's bare name as before.
            settings.RcloneExecutablePath = string.IsNullOrWhiteSpace(RclonePathTextBox.Text)
                ? "rclone"
                : RclonePathTextBox.Text.Trim();
            settings.LaunchAtStartup = LaunchAtStartupCheckBox.IsChecked.GetValueOrDefault();
            settings.MinimizeToTray = MinimizeToTrayCheckBox.IsChecked.GetValueOrDefault();
            settings.ShowNotifications = ShowNotificationsCheckBox.IsChecked.GetValueOrDefault(true);
            settings.ReopenLiveLocations = ReopenLiveLocationsCheckBox.IsChecked.GetValueOrDefault(true);
            settings.ExplorerMenu = ExplorerMenuCheckBox.IsChecked.GetValueOrDefault();

            // The mode itself, never its label: the label depends on the language and on its
            // wording, and matching it is what used to save every choice as Mirror.
            settings.DefaultSyncMode =
                (DefaultSyncModeCombo.SelectedItem as ComboBoxItem)?.Tag as string
                ?? nameof(SyncType.Backup);

            SaveAlerts(settings);
        }

        // ------------------------------------------------------------------ alerts

        private void LoadAlerts(AppSettings settings)
        {
            AlertWhenCombo.SelectedItem = AlertWhenCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals((string)i.Tag, settings.AlertWhen ?? string.Empty, StringComparison.Ordinal))
                ?? AlertWhenCombo.Items[0];
            AlertWebhookBox.Text = settings.AlertWebhookUrl;
            AlertEmailToBox.Text = settings.AlertEmailTo;
            SmtpHostBox.Text = settings.AlertSmtpHost;
            SmtpPortBox.Text = settings.AlertSmtpPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
            SmtpSslCheck.IsChecked = settings.AlertSmtpSsl;
            SmtpUserBox.Text = settings.AlertSmtpUser;
            SmtpFromBox.Text = settings.AlertSmtpFrom;
            WeeklyReportCheck.IsChecked = settings.WeeklyReport;
            WeeklyReportByAlertCheck.IsChecked = settings.WeeklyReportByAlert;

            // Never shown back; empty keeps the one stored.
            SmtpPasswordBox.Password = string.Empty;
            ToolTipService.SetToolTip(SmtpPasswordBox, string.IsNullOrEmpty(settings.AlertSmtpPasswordProtected)
                ? null
                : LocalizationManager.Instance["AlertsPasswordKept"]);
        }

        private void SaveAlerts(AppSettings settings)
        {
            settings.AlertWhen = (AlertWhenCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
            settings.AlertWebhookUrl = AlertWebhookBox.Text?.Trim() ?? string.Empty;
            settings.AlertEmailTo = AlertEmailToBox.Text?.Trim() ?? string.Empty;
            settings.AlertSmtpHost = SmtpHostBox.Text?.Trim() ?? string.Empty;
            settings.AlertSmtpPort = int.TryParse(SmtpPortBox.Text?.Trim(), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var port) ? port : 587;
            settings.AlertSmtpSsl = SmtpSslCheck.IsChecked == true;
            settings.AlertSmtpUser = SmtpUserBox.Text?.Trim() ?? string.Empty;
            settings.AlertSmtpFrom = SmtpFromBox.Text?.Trim() ?? string.Empty;
            settings.WeeklyReport = WeeklyReportCheck.IsChecked == true;
            settings.WeeklyReportByAlert = WeeklyReportByAlertCheck.IsChecked == true;

            if (SmtpPasswordBox.Password.Length > 0)
            {
                DriveSync.WPF.Services.Alerts.StorePassword(settings, SmtpPasswordBox.Password);
            }
            else if (settings.AlertSmtpUser.Length == 0)
            {
                // No account to sign in with, so no password either.
                settings.AlertSmtpPasswordProtected = string.Empty;
            }
        }

        /// <summary>Sends a test alert with what is on the page now, saved or not.</summary>
        private async void AlertTest_Click(object sender, RoutedEventArgs e)
        {
            var text = LocalizationManager.Instance;
            var trial = AppSettings.Load();
            SaveAlerts(trial);

            if (!DriveSync.WPF.Services.Alerts.HasEmail(trial) && !DriveSync.WPF.Services.Alerts.HasWebhook(trial))
            {
                AlertTestResult.Text = text["AlertsNothingSet"];
                return;
            }

            AlertTestButton.IsEnabled = false;
            AlertTestResult.Text = text["AlertsTesting"];

            try
            {
                var problems = await DriveSync.WPF.Services.Alerts.SendAsync(
                    trial, text["AlertTestTitle"], text["AlertTestBody"], failed: false, System.Threading.CancellationToken.None);
                AlertTestResult.Text = problems.Count == 0 ? text["AlertsTestSent"] : string.Join(Environment.NewLine, problems);
            }
            finally
            {
                AlertTestButton.IsEnabled = true;
            }
        }

        /// <summary>Sends the report of the last 7 days now, with what is on the page, saved or not.</summary>
        private async void WeeklyReportNow_Click(object sender, RoutedEventArgs e)
        {
            var text = LocalizationManager.Instance;
            var trial = AppSettings.Load();
            SaveAlerts(trial);
            trial.WeeklyReportByAlert = WeeklyReportByAlertCheck.IsChecked == true;

            WeeklyReportNowButton.IsEnabled = false;
            try
            {
                var notifications = App.ServiceProvider?.GetService<DriveSync.WPF.Services.NotificationService>();
                var problems = await DriveSync.WPF.Services.WeeklyReport.SendAsync(trial, notifications, null);
                WeeklyReportResult.Text = problems.Count == 0
                    ? text["WeeklyReportSent"]
                    : string.Format(text["WeeklyReportSendFailed"], string.Join(Environment.NewLine, problems));
            }
            catch (Exception ex)
            {
                WeeklyReportResult.Text = string.Format(text["WeeklyReportSendFailed"], ex.Message);
            }
            finally
            {
                WeeklyReportNowButton.IsEnabled = true;
            }
        }

        private async void BrowseRclone_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Executable files (*.exe)|*.exe|All files (*.*)|*.*",
                Title = DriveSync.WPF.Localization.LocalizationManager.Instance["SelectRcloneExecutable"]
            };

            // If the current path exists and is a valid file path, set it as the initial directory
            if (!string.IsNullOrWhiteSpace(RclonePathTextBox.Text) &&
                File.Exists(RclonePathTextBox.Text))
            {
                dialog.InitialDirectory = Path.GetDirectoryName(RclonePathTextBox.Text);
                dialog.FileName = Path.GetFileName(RclonePathTextBox.Text);
            }
            else
            {
                // Fallback to some default directories if the current path is invalid
                dialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            }

            if (await dialog.ShowDialogAsync() == true)
            {
                RclonePathTextBox.Text = dialog.FileName;
            }
        }
    }
}