using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views
{
    public class ModernWindowBase : Window
    {
        public static RoutedCommand DragMoveCommand { get; } = new RoutedCommand();
        public static RoutedCommand MinimizeCommand { get; } = new RoutedCommand();
        public static RoutedCommand MaximizeRestoreCommand { get; } = new RoutedCommand();
        public static RoutedCommand CloseCommand { get; } = new RoutedCommand();

        /// <summary>Returns to the application's main screen from anywhere.</summary>
        public static RoutedCommand HomeCommand { get; } = new RoutedCommand();

        public ModernWindowBase()
        {
            // Set the window style when creating new instance
            Style = (Style)FindResource("ModernWindowStyle");

            CommandBindings.Add(new CommandBinding(DragMoveCommand, OnDragMove));
            CommandBindings.Add(new CommandBinding(MinimizeCommand, OnMinimizeButtonClick));
            CommandBindings.Add(new CommandBinding(MaximizeRestoreCommand, OnMaximizeRestoreButtonClick));
            CommandBindings.Add(new CommandBinding(CloseCommand, OnCloseButtonClick));
            CommandBindings.Add(new CommandBinding(HomeCommand, OnHome));

            // Alt+Home is the familiar "go home" gesture and does not clash with typing.
            InputBindings.Add(new KeyBinding(HomeCommand, Key.Home, ModifierKeys.Alt));
        }

        /// <summary>
        /// The main screen itself has nowhere to go, so it hides the button by overriding this.
        /// </summary>
        protected virtual bool ShowsHomeButton => true;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            if (GetTemplateChild("HomeButton") is Button home)
            {
                home.Visibility = ShowsHomeButton ? Visibility.Visible : Visibility.Collapsed;
                home.ToolTip = LocalizationManager.Instance["BackToMainScreen"];
            }
        }

        /// <summary>
        /// Unwinds the whole stack of dialogs rather than just this one: closing a single
        /// dialog only reveals the one underneath, which is not the same as getting home.
        /// Each window's Owner is captured before it closes, because closing clears it.
        /// DialogResult is deliberately left unset, so callers written as
        /// "if (dialog.ShowDialog() == true)" treat the trip home as a cancellation.
        /// </summary>
        private void OnHome(object sender, ExecutedRoutedEventArgs e)
        {
            var main = Application.Current?.MainWindow;
            if (main == null || ReferenceEquals(this, main))
            {
                return;
            }

            // Closing the innermost window each time, rather than walking Owner: not every
            // dialog in the app sets an Owner, and an owner chain that breaks halfway would
            // strand the user in a dialog. The guard stops a pathological loop.
            for (var guard = 0; guard < 32; guard++)
            {
                var innermost = Application.Current.Windows
                    .OfType<Window>()
                    .LastOrDefault(w => !ReferenceEquals(w, main) && w.IsVisible);

                if (innermost == null)
                {
                    break;
                }

                try
                {
                    innermost.Close();
                }
                catch
                {
                    // Already closing; stop rather than spin.
                    break;
                }
            }

            if (main.WindowState == WindowState.Minimized)
            {
                main.WindowState = WindowState.Normal;
            }
            main.Activate();
        }

        private void OnDragMove(object sender, ExecutedRoutedEventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                // Calculate restore position when dragging a maximized window
                var point = PointToScreen(Mouse.GetPosition(this));
                var width = RestoreBounds.Width;
                var height = RestoreBounds.Height;
                var left = point.X - (width * 0.5);
                var top = point.Y;
                WindowState = WindowState.Normal;
                Left = left;
                Top = top;
            }
            DragMove();
        }

        private void OnMinimizeButtonClick(object sender, ExecutedRoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void OnMaximizeRestoreButtonClick(object sender, ExecutedRoutedEventArgs e)
        {
            ToggleWindowState();
        }

        private void OnCloseButtonClick(object sender, ExecutedRoutedEventArgs e)
        {
            Close();
        }

        private void ToggleWindowState()
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }
}