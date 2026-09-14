using System.Windows;
using System.Windows.Input;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// Borderless window that hosts the browser's preview container while it is enlarged.
    ///
    /// It does not build its own copy of the preview: the caller hands over the existing
    /// element tree, which keeps a playing video exactly where it was instead of
    /// reopening the stream from the start.
    /// </summary>
    public partial class FullScreenPreviewWindow : Window
    {
        public FullScreenPreviewWindow()
        {
            InitializeComponent();
        }

        /// <summary>Takes ownership of the preview element for as long as this window is open.</summary>
        public void SetContent(UIElement content)
        {
            Host.Child = content;
        }

        /// <summary>Releases the preview element so the caller can put it back.</summary>
        public void ClearContent()
        {
            Host.Child = null;
        }

        private void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || e.Key == Key.F11)
            {
                e.Handled = true;
                Close();
                return;
            }

            // This window is not part of the shared chrome, so it carries the home gesture
            // itself: leave full screen, then let the dialog underneath finish the trip.
            if (e.Key == Key.Home && Keyboard.Modifiers == ModifierKeys.Alt)
            {
                e.Handled = true;
                var owner = Owner;
                Close();

                if (owner != null && ModernWindowBase.HomeCommand.CanExecute(null, owner))
                {
                    ModernWindowBase.HomeCommand.Execute(null, owner);
                }
            }
        }

        private void Window_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // Only a double-click on the backdrop leaves; one on the video itself is
            // the player's own click-to-pause and is handled before it reaches here.
            if (!e.Handled)
            {
                Close();
            }
        }
    }
}
