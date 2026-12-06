using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// Asks for one short piece of text: the name for a new folder, or a new name for
    /// something that already exists.
    ///
    /// It exists because the application had no way to ask a question whose answer is not
    /// yes or no, and naming things is the commonest such question there is. It carries the
    /// application's own chrome for the same reason the message boxes do: a plain Windows
    /// prompt in the middle of this window looks like something else entirely has happened.
    /// </summary>
    public partial class TextPromptDialog : ModernWindowBase
    {
        /// <summary>Characters no common storage will accept in a name.</summary>
        private static readonly char[] Forbidden = { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };

        private readonly Func<string, string?>? _complain;

        /// <summary>What the user typed, once they have accepted.</summary>
        public string Answer { get; private set; } = string.Empty;

        /// <param name="complain">
        /// Returns a reason the answer will not do, or null when it is acceptable. Used to
        /// say "there is already something called that" before the operation is attempted
        /// rather than after it has failed.
        /// </param>
        /// <param name="isName">
        /// True when the answer names a file or folder, and so may not hold the characters
        /// Windows and most storage refuse in a name. False for anything else, a web address
        /// for one, which is all slashes and colons; only <paramref name="complain"/> checks it.
        /// </param>
        public TextPromptDialog(
            string heading,
            string acceptLabel,
            string initialValue = "",
            string explanation = "",
            Func<string, string?>? complain = null,
            bool isName = true)
        {
            InitializeComponent();

            _complain = complain;
            _isName = isName;

            Title = heading;
            Heading.Text = heading;
            AcceptButton.Content = acceptLabel;
            Entry.Text = initialValue ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(explanation))
            {
                Explanation.Text = explanation;
                Explanation.Visibility = Visibility.Visible;
            }

            Loaded += (_, _) =>
            {
                Entry.Focus();

                // A name usually keeps its extension, so the part being changed is selected
                // and the extension is left alone unless the user goes for it.
                var stop = Entry.Text.LastIndexOf('.');
                Entry.Select(0, stop > 0 ? stop : Entry.Text.Length);
            };
        }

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

        private void Accept_Click(object sender, RoutedEventArgs e)
        {
            var typed = Entry.Text?.Trim() ?? string.Empty;

            var reason = Check(typed);

            if (reason != null)
            {
                Complaint.Text = reason;
                Complaint.Visibility = Visibility.Visible;
                Entry.Focus();
                return;
            }

            Answer = typed;
            DialogResult = true;
            Close();
        }

        private readonly bool _isName;

        private string? Check(string typed)
        {
            if (string.IsNullOrWhiteSpace(typed))
            {
                return LocalizationManager.Instance[_isName ? "NameCannotBeEmpty" : "PromptCannotBeEmpty"];
            }

            if (!_isName)
            {
                return _complain?.Invoke(typed);
            }

            if (typed.IndexOfAny(Forbidden) >= 0)
            {
                return string.Format(
                    LocalizationManager.Instance["NameHasForbiddenCharacters"],
                    string.Join(" ", Forbidden));
            }

            if (typed == "." || typed == "..")
            {
                return LocalizationManager.Instance["NameCannotBeEmpty"];
            }

            return _complain?.Invoke(typed);
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
