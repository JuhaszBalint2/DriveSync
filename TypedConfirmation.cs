using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// A question that is answered by typing a word, for the deletions that cannot be taken back
    /// or that take a great deal at once: the whole of a drive or a location, more files than the
    /// deletion limit allows, or something that cannot go to the Recycle Bin. A yes is one click
    /// and is given without reading; typing the name of the thing is not.
    /// </summary>
    public static class TypedConfirmation
    {
        /// <returns>True only when exactly <paramref name="expected"/> was typed and accepted.</returns>
        public static bool Ask(string heading, string explanation, string expected, string acceptLabel)
        {
            var word = (expected ?? string.Empty).Trim();
            if (word.Length == 0)
            {
                return false;
            }

            var dialog = new TextPromptDialog(
                heading,
                acceptLabel,
                string.Empty,
                explanation,
                complain: typed => string.Equals(Unquoted(typed), word, StringComparison.OrdinalIgnoreCase)
                    ? null
                    : string.Format(CultureInfo.CurrentCulture, LocalizationManager.Instance["TypeExactlyToConfirm"], word),
                isName: false);

            var application = Application.Current;
            var owner = application?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? application?.MainWindow;
            if (owner != null && !ReferenceEquals(owner, dialog))
            {
                dialog.Owner = owner;
            }

            return dialog.ShowDialog() == true;
        }

        /// <summary>
        /// What was typed, without quotation marks around it: the word is shown in quotes, and
        /// copying them along is not a reason to refuse.
        /// </summary>
        private static string Unquoted(string? typed) =>
            (typed ?? string.Empty).Trim().Trim('"', '\'', '“', '”', '„', '«', '»').Trim();
    }
}
