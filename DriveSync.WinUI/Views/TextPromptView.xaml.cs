// Ported from the WPF app's TextPromptDialog: the same checks on the answer.
using DriveSync.WPF.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace DriveSync.WinUI.Views
{
    /// <summary>Asks for one short piece of text: a name, a new name, a web address.</summary>
    public sealed partial class TextPromptView : Microsoft.UI.Xaml.Controls.UserControl
    {
        /// <summary>Characters no common storage will accept in a name.</summary>
        private static readonly char[] Forbidden = { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };

        private readonly Func<string, string?>? _complain;
        private readonly bool _isName;

        /// <summary>What the user typed, once they have accepted.</summary>
        public string Answer { get; private set; } = string.Empty;

        /// <summary>The window the view sits in, which takes the answer.</summary>
        public ModalWindow? Host { get; set; }

        public string Heading_ { get; private set; } = string.Empty;

        public TextPromptView(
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

            Heading_ = heading;
            Heading.Text = heading;
            AcceptButton.Content = acceptLabel;
            Entry.Text = initialValue ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(explanation))
            {
                Explanation.Text = explanation;
                Explanation.Visibility = Visibility.Visible;
            }

            Root.Loaded += (_, _) =>
            {
                Entry.Focus(FocusState.Programmatic);

                // A name usually keeps its extension, so the part being changed is selected.
                var stop = Entry.Text.LastIndexOf('.');
                Entry.Select(0, stop > 0 ? stop : Entry.Text.Length);
            };
        }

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

        private void Accept_Click(object sender, RoutedEventArgs e)
        {
            var typed = Entry.Text?.Trim() ?? string.Empty;
            var reason = Check(typed);

            if (reason != null)
            {
                Complaint.Text = reason;
                Complaint.Visibility = Visibility.Visible;
                Entry.Focus(FocusState.Programmatic);
                return;
            }

            Answer = typed;
            if (Host != null) Host.DialogResult = true;
        }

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
                return string.Format(LocalizationManager.Instance["NameHasForbiddenCharacters"], string.Join(" ", Forbidden));
            }

            if (typed == "." || typed == "..")
            {
                return LocalizationManager.Instance["NameCannotBeEmpty"];
            }

            return _complain?.Invoke(typed);
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (Host != null) Host.DialogResult = false;
        }
    }
}

namespace DriveSync.WinUI.Views
{
    /// <summary>The text prompt as a window of its own, as the WPF app has it.</summary>
    public sealed class TextPromptDialog : ModalWindow
    {
        private readonly TextPromptView _view;

        public TextPromptDialog(
            string heading,
            string acceptLabel,
            string initialValue = "",
            string explanation = "",
            Func<string, string?>? complain = null,
            bool isName = true)
        {
            _view = new TextPromptView(heading, acceptLabel, initialValue, explanation, complain, isName) { Host = this };
            Content = _view;
            Title = heading;
            SizeTo(460, string.IsNullOrWhiteSpace(explanation) ? 250 : 300);
        }

        /// <summary>What the user typed, once they have accepted.</summary>
        public string Answer => _view.Answer;
    }
}
