// Ported from the WPF app's PasswordPromptDialog and ConfigUnlockPrompt: the same checks.
using DriveSync.WPF.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace DriveSync.WinUI.Views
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
        public static async Task<bool> AskAsync(Window? owner)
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

            if (owner != null && owner.AppWindow.IsVisible)
            {
                dialog.Owner = owner;
            }

            return await dialog.ShowDialogAsync() == true;
        }
    }

    /// <summary>
    /// Asks for a password, without showing it. Asks for it twice when a new one is being
    /// chosen. An optional check can refuse an answer and say why, with the dialog still open
    /// so the user can try again, which is how a wrong password for locked settings is handled.
    /// </summary>
    public sealed partial class PasswordPromptView : UserControl
    {
        private readonly bool _confirm;
        private readonly Func<string, Task<string?>>? _check;
        private bool _closed;

        public string Password { get; private set; } = string.Empty;

        public ModalWindow? Host { get; set; }

        public PasswordPromptView(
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

            Confirm.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;

            Loaded += (_, _) => Entry.Focus(FocusState.Programmatic);
        }

        public void Closing() => _closed = true;

        private void Entry_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                Accept_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Escape)
            {
                Cancel_Click(sender, e);
                e.Handled = true;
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

                // Closed while the password was being checked: the answer has been given.
                if (_closed)
                {
                    return;
                }
            }

            if (reason != null)
            {
                Complaint.Text = reason;
                Complaint.Visibility = Visibility.Visible;
                Entry.Focus(FocusState.Programmatic);
                Entry.SelectAll();
                return;
            }

            Password = typed;
            if (Host != null)
            {
                Host.DialogResult = true;
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (_closed)
            {
                return;
            }

            if (Host != null)
            {
                Host.DialogResult = false;
            }
        }
    }

    /// <summary>The password question as a window of its own.</summary>
    public sealed class PasswordPromptDialog : ModalWindow
    {
        private readonly PasswordPromptView _view;

        public PasswordPromptDialog(
            string heading,
            string acceptLabel,
            string explanation,
            bool confirm,
            Func<string, Task<string?>>? check = null,
            string? cancelLabel = null)
        {
            _view = new PasswordPromptView(heading, acceptLabel, explanation, confirm, check, cancelLabel) { Host = this };
            Content = _view;
            Title = heading;
            SizeTo(480, confirm ? 420 : 340);
            Closed += (_, _) => _view.Closing();
        }

        public string Password => _view.Password;
    }
}
