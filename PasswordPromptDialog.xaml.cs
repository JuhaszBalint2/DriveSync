using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// Asks for the password of rclone settings this application cannot read: protected
    /// somewhere else, or with the password kept here lost. Used at start and from the settings.
    /// </summary>
    public static class ConfigUnlockPrompt
    {
        /// <summary>
        /// Asks until the password opens the settings or the user gives up. True when it did;
        /// the password is then kept, so it is not asked for again.
        /// </summary>
        public static bool Ask(Window? owner)
        {
            var dialog = new PasswordPromptDialog(
                LocalizationManager.Instance["ConfigUnlockTitle"],
                LocalizationManager.Instance["ConfigPasswordUnlock"],
                LocalizationManager.Instance["ConfigUnlockExplain"],
                confirm: false,
                check: async password =>
                    await DriveSync.WPF.Services.ConfigPassword.UnlockAsync(password)
                        ? null
                        : LocalizationManager.Instance["ConfigPasswordWrong"],
                cancelLabel: LocalizationManager.Instance["ConfigUnlockLater"]);

            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return dialog.ShowDialog() == true;
        }
    }

    /// <summary>
    /// Asks for a password, without showing it. Asks for it twice when a new one is being
    /// chosen. An optional check can refuse an answer and say why, with the dialog still open
    /// so the user can try again, which is how a wrong password for locked settings is handled.
    /// </summary>
    public partial class PasswordPromptDialog : ModernWindowBase
    {
        private readonly bool _confirm;
        private readonly Func<string, Task<string?>>? _check;

        public string Password { get; private set; } = string.Empty;

        /// <param name="confirm">True when choosing a new password, which is then typed twice.</param>
        /// <param name="check">
        /// Given the password, returns why it will not do, or null to accept it. Runs before
        /// the dialog closes, so a refusal leaves the user where they can try again.
        /// </param>
        public PasswordPromptDialog(
            string heading,
            string acceptLabel,
            string explanation,
            bool confirm,
            Func<string, Task<string?>>? check = null,
            string? cancelLabel = null)
        {
            InitializeComponent();

            _confirm = confirm;
            _check = check;

            Title = heading;
            Heading.Text = heading;
            AcceptButton.Content = acceptLabel;

            if (!string.IsNullOrEmpty(cancelLabel))
            {
                CancelButton.Content = cancelLabel;
            }

            if (!string.IsNullOrWhiteSpace(explanation))
            {
                Explanation.Text = explanation;
                Explanation.Visibility = Visibility.Visible;
            }

            ConfirmPanel.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;

            Loaded += (_, _) => Entry.Focus();
            Closed += (_, _) => _closed = true;
        }

        private bool _closed;

        private void Entry_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                Accept_Click(sender, e);
            }
            else if (e.Key == Key.Escape)
            {
                Cancel_Click(sender, e);
            }
        }

        private async void Accept_Click(object sender, RoutedEventArgs e)
        {
            if (!AcceptButton.IsEnabled)
            {
                return;
            }

            var typed = Entry.Password;

            string? reason = null;

            if (string.IsNullOrEmpty(typed))
            {
                reason = LocalizationManager.Instance["ConfigPasswordEmpty"];
            }
            else if (_confirm && !string.Equals(typed, Confirm.Password, StringComparison.Ordinal))
            {
                reason = LocalizationManager.Instance["PasswordsDoNotMatch"];
            }

            if (reason == null && _check != null)
            {
                AcceptButton.IsEnabled = false;
                Complaint.Visibility = Visibility.Collapsed;

                try
                {
                    reason = await _check(typed);
                }
                catch (Exception ex)
                {
                    reason = ex.Message;
                }
                finally
                {
                    AcceptButton.IsEnabled = true;
                }

                // Closed while the password was being checked: the answer has been given, and
                // setting a closed window's result throws.
                if (_closed)
                {
                    return;
                }
            }

            if (reason != null)
            {
                Complaint.Text = reason;
                Complaint.Visibility = Visibility.Visible;
                Entry.Focus();
                Entry.SelectAll();
                return;
            }

            Password = typed;
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (_closed)
            {
                return;
            }

            DialogResult = false;
            Close();
        }
    }
}
