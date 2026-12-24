// Ported from the WPF app's RsyncServersWindow: the same checks, the same saving.
using System.Globalization;
using DriveSync.WPF;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DriveSync.WinUI.Views
{
    /// <summary>
    /// The rsync servers DriveSync can sync with: each a module on a server that runs rsync as a
    /// service, rsync://host/module. They are offered among the storage locations, and any sync
    /// with one runs with rsync.
    /// </summary>
    public sealed partial class RsyncServersView : UserControl
    {
        /// <summary>The name of the server being changed, or null for a new one.</summary>
        private string? _editing;

        public ModalWindow? Host { get; set; }

        public RsyncServersView()
        {
            InitializeComponent();
            Loaded += (_, _) => Reload(null);
        }

        private void Reload(string? select)
        {
            var servers = RsyncServers.All().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            ServerList.ItemsSource = servers;
            NoServersText.Visibility = servers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            var chosen = select == null ? null : servers.FirstOrDefault(s => string.Equals(s.Name, select, StringComparison.OrdinalIgnoreCase));
            if (chosen != null)
            {
                ServerList.SelectedItem = chosen;
            }
            else
            {
                Show(null);
            }
        }

        private void Show(RsyncServer? server)
        {
            _editing = server?.Name;
            NameBox.Text = server?.Name ?? string.Empty;
            HostBox.Text = server?.Host ?? string.Empty;
            PortBox.Text = (server?.Port ?? 873).ToString(CultureInfo.InvariantCulture);
            ModuleBox.Text = server?.Module ?? string.Empty;
            UserBox.Text = server?.User ?? string.Empty;
            PasswordBox.Password = string.Empty;
            ForgetButton.IsEnabled = server != null;
            ResultText.Text = server == null ? string.Empty : server.Address;
        }

        private void ServerList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            Show(ServerList.SelectedItem as RsyncServer);

        private void New_Click(object sender, RoutedEventArgs e)
        {
            ServerList.SelectedItem = null;
            Show(null);
            NameBox.Focus(FocusState.Programmatic);
        }

        /// <summary>The server as the form describes it, or null with the reason shown.</summary>
        private RsyncServer? FromForm()
        {
            var name = NameBox.Text.Trim();
            var host = HostBox.Text.Trim();
            var module = ModuleBox.Text.Trim().Trim('/');

            string? problem = null;
            if (name.Length == 0 || name.IndexOfAny(new[] { ':', '/', '\\' }) >= 0)
            {
                problem = LocalizationManager.Instance["RsyncServerNameInvalid"];
            }
            else if (host.Length == 0 || host.Contains(' ') || host.Contains('/'))
            {
                problem = LocalizationManager.Instance["RsyncServerHostInvalid"];
            }
            else if (module.Length == 0)
            {
                problem = LocalizationManager.Instance["RsyncServerModuleInvalid"];
            }
            else if (!int.TryParse(PortBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) || port < 1 || port > 65535)
            {
                problem = LocalizationManager.Instance["RsyncServerPortInvalid"];
            }
            else if (_editing == null && RsyncServers.All().Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                problem = LocalizationManager.Instance["NameAlreadyUsed"];
            }

            if (problem != null)
            {
                ResultText.Text = problem;
                return null;
            }

            var server = new RsyncServer
            {
                Name = name,
                Host = host,
                Port = int.Parse(PortBox.Text.Trim(), CultureInfo.InvariantCulture),
                Module = module,
                User = UserBox.Text.Trim()
            };

            // An empty box keeps the password already saved, which is never shown.
            if (PasswordBox.Password.Length > 0)
            {
                server.Password = PasswordBox.Password;
            }
            else if (_editing != null)
            {
                server.ProtectedPassword = RsyncServers.All()
                    .FirstOrDefault(s => string.Equals(s.Name, _editing, StringComparison.OrdinalIgnoreCase))?.ProtectedPassword ?? string.Empty;
            }

            return server;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var server = FromForm();
            if (server == null)
            {
                return;
            }

            try
            {
                RsyncServers.Save(server, _editing);
                Reload(server.Name);
                ResultText.Text = string.Format(LocalizationManager.Instance["RsyncServerSaved"], RsyncServers.LocationName(server));
            }
            catch (Exception ex)
            {
                ResultText.Text = ex.Message;
            }
        }

        private async void Test_Click(object sender, RoutedEventArgs e)
        {
            var server = FromForm();
            if (server == null)
            {
                return;
            }

            var rsync = await RsyncServersWindow.EnsureRsyncAsync(Host, text => ResultText.Text = text);
            if (rsync == null)
            {
                return;
            }

            ResultText.Text = LocalizationManager.Instance["RsyncServerTesting"];
            var place = new RsyncPlace(RsyncPlaceKind.Daemon, server.Address, server.Address, string.Empty, null, null, server.Password);

            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var entries = await RsyncRunner.ListAsync(rsync, place, timeout.Token);
                ResultText.Text = string.Format(LocalizationManager.Instance["RsyncServerWorks"], server.Address, entries.Count);
            }
            catch (Exception ex)
            {
                ResultText.Text = string.Format(LocalizationManager.Instance["RsyncServerFailed"], ex.Message);
            }
        }

        private async void Forget_Click(object sender, RoutedEventArgs e)
        {
            if (_editing == null)
            {
                return;
            }

            if (await ThemedMessageBox.ShowAsync(
                    string.Format(LocalizationManager.Instance["RsyncServerForgetQuestion"], _editing),
                    LocalizationManager.Instance["RsyncServersTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            RsyncServers.Forget(_editing);
            Reload(null);
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Host?.Close();
    }

    /// <summary>The rsync servers as a window of their own, and the question of getting rsync.</summary>
    public sealed class RsyncServersWindow : ModalWindow
    {
        public RsyncServersWindow()
        {
            Content = new RsyncServersView { Host = this };
            Title = LocalizationManager.Instance["RsyncServersTitle"];
            Resizable = true;
            SizeTo(760, 680);
        }

        /// <summary>
        /// rsync, downloading it first with the user's agreement when DriveSync has none yet.
        /// Null when there is none and the user did not want it, or the download failed.
        /// </summary>
        public static async Task<string?> EnsureRsyncAsync(Window? owner, Action<string> report)
        {
            AppSettings settings;
            try
            {
                settings = AppSettings.Load();
            }
            catch (Exception)
            {
                settings = new AppSettings();
            }

            var rsync = RsyncSetup.Resolve(settings);
            if (rsync != null)
            {
                return rsync;
            }

            if (!string.IsNullOrWhiteSpace(settings.RsyncExecutablePath))
            {
                report(string.Format(LocalizationManager.Instance["RsyncOwnMissing"], settings.RsyncExecutablePath));
                return null;
            }

            if (await ThemedMessageBox.ShowAsync(
                    string.Format(LocalizationManager.Instance["RsyncInstallQuestion"], RsyncSetup.Version),
                    LocalizationManager.Instance["RsyncInstallTitle"],
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return null;
            }

            try
            {
                var progress = new Progress<string>(report);
                rsync = await RsyncSetup.InstallAsync(progress, CancellationToken.None);
                report(string.Format(LocalizationManager.Instance["RsyncInstalled"], RsyncSetup.Version));
                return rsync;
            }
            catch (Exception ex)
            {
                report(string.Format(LocalizationManager.Instance["RsyncInstallFailed"], ex.Message));
                return null;
            }
        }
    }
}
