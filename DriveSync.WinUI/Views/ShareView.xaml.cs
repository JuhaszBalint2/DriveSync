// Ported from the WPF app's ShareWindow: the same sharing, the same questions.
using System;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using Microsoft.Extensions.Logging;

namespace DriveSync.WinUI.Views
{
    /// <summary>
    /// Shares one location with other devices on the network, and says how to reach it.
    ///
    /// It asks how the others will open it, a browser, a network drive or a television,
    /// because each of those wants a different kind of server; whether they may change
    /// anything, which they may not unless asked; and on which network, when the computer is
    /// on more than one. Once running, it shows the address, the user name and the password
    /// with a button to copy each.
    /// </summary>
    public sealed partial class ShareView : UserControl, INotifyPropertyChanged
    {
        private readonly string _remote;
        private readonly ILogger? _logger;

        private bool _isBusy;
        private string _statusMessage = string.Empty;
        private LiveLocation? _share;

        public ModalWindow? Host { get; set; }

        public ShareView(string remote, ILogger? logger)
        {
            InitializeComponent();

            _remote = remote;
            _logger = logger;

            Heading = string.Format(LocalizationManager.Instance["ShareHeading"], remote);

            foreach (var address in LiveLocations.NetworkAddresses())
            {
                AddressCombo.Items.Add(address);
            }

            if (AddressCombo.Items.Count > 0)
            {
                AddressCombo.SelectedIndex = 0;
            }
            else
            {
                StatusMessage = LocalizationManager.Instance["ShareNoNetwork"];
            }

            _share = LiveLocations.Find(remote, LiveKind.Share);
            Refresh();
        }

        public string Heading { get; }

        public bool IsShared => _share != null;

        public bool IsSetup => _share == null;

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                _isBusy = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(CanStart));
            }
        }

        public bool IsIdle => !_isBusy;

        public bool CanStart => !_isBusy && AddressCombo.Items.Count > 0;

        public string StatusMessage
        {
            get => _statusMessage;
            private set { _statusMessage = value; OnPropertyChanged(); }
        }

        public string AddressText => _share?.Where ?? string.Empty;

        public string UserText => _share?.User ?? string.Empty;

        public string PasswordText => _share?.Password ?? string.Empty;

        public bool HasCredentials => !string.IsNullOrEmpty(_share?.Password);

        /// <summary>What to do with the address on the other device, which depends on the kind.</summary>
        public string ConnectHint
        {
            get
            {
                if (_share == null)
                {
                    return string.Empty;
                }

                var key = _share.Protocol switch
                {
                    ShareProtocol.WebDav => "ShareConnectWebDav",
                    ShareProtocol.Dlna => "ShareConnectDlna",
                    _ => "ShareConnectHttp"
                };

                var hint = LocalizationManager.Instance[key];
                return _share.ReadOnly
                    ? hint + " " + LocalizationManager.Instance["ShareIsReadOnly"]
                    : hint + " " + LocalizationManager.Instance["ShareIsWritable"];
            }
        }

        private void Refresh()
        {
            foreach (var name in new[]
                     {
                         nameof(IsShared), nameof(IsSetup), nameof(AddressText), nameof(UserText),
                         nameof(PasswordText), nameof(HasCredentials), nameof(ConnectHint), nameof(CanStart)
                     })
            {
                OnPropertyChanged(name);
            }
        }

        private ShareProtocol ChosenProtocol =>
            WebDavChoice.IsChecked == true ? ShareProtocol.WebDav
            : DlnaChoice.IsChecked == true ? ShareProtocol.Dlna
            : ShareProtocol.Http;

        /// <summary>A television can only ever be shown things, so that choice is made for it.</summary>
        private void Protocol_Checked(object sender, RoutedEventArgs e)
        {
            if (ReadOnlyCheck == null)
            {
                return;
            }

            var dlna = DlnaChoice?.IsChecked == true;
            ReadOnlyCheck.IsEnabled = !dlna;

            if (dlna)
            {
                ReadOnlyCheck.IsChecked = true;
            }
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            if (AddressCombo.SelectedItem is not IPAddress address)
            {
                return;
            }

            IsBusy = true;
            StatusMessage = LocalizationManager.Instance["ShareStarting"];

            try
            {
                _share = await LiveLocations.ShareAsync(
                    _remote,
                    ChosenProtocol,
                    ReadOnlyCheck.IsChecked != false,
                    address,
                    CancellationToken.None);

                StatusMessage = LocalizationManager.Instance["ShareRunning"];
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not share {Remote}", _remote);
                StatusMessage = string.Format(
                    LocalizationManager.Instance["ShareFailed"], ex.Message.Split('\n')[0].Trim());
            }
            finally
            {
                IsBusy = false;
                Refresh();
            }
        }

        private async void Stop_Click(object sender, RoutedEventArgs e)
        {
            var share = _share;
            if (share == null)
            {
                return;
            }

            IsBusy = true;

            try
            {
                if (await LiveLocations.StopAskingAboutUploadsAsync(share, message => StatusMessage = message))
                {
                    _share = null;
                    StatusMessage = LocalizationManager.Instance["ShareStopped"];
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not stop sharing {Remote}", _remote);
                StatusMessage = ex.Message.Split('\n')[0].Trim();
            }
            finally
            {
                IsBusy = false;
                Refresh();
            }
        }

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            var text = ((sender as FrameworkElement)?.Tag as string) switch
            {
                "User" => UserText,
                "Password" => PasswordText,
                _ => AddressText
            };

            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            try
            {
                Ui.CopyText(text);
                StatusMessage = LocalizationManager.Instance["ShareCopied"];
            }
            catch (Exception ex)
            {
                // Another program holding the clipboard; the text is on screen to copy by hand.
                _logger?.LogDebug(ex, "Could not copy to the clipboard");
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Host?.Close();

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>Sharing a location, as a window of its own.</summary>
    public sealed class ShareWindow : ModalWindow
    {
        public ShareWindow(string remote, ILogger? logger)
        {
            var view = new ShareView(remote, logger) { Host = this };
            Content = view;
            Title = view.Heading;
            Resizable = true;
            SizeTo(620, 640);
        }
    }
}
