using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DriveSync.WPF.ViewModels;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// The command palette. Typing filters, the arrow keys move through what is left, Enter does
    /// it, Escape or a click outside closes it. See CommandPalette.xaml.
    /// </summary>
    public partial class CommandPalette : UserControl
    {
        public CommandPalette()
        {
            InitializeComponent();

            // The box takes the typing as soon as the palette shows.
            IsVisibleChanged += (_, e) =>
            {
                if (e.NewValue is true)
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                    {
                        Query.Focus();
                        Keyboard.Focus(Query);
                        Query.SelectAll();
                    }));
                }
            };
        }

        private MainViewModel? Model => DataContext as MainViewModel;

        private void Query_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var model = Model;
            if (model == null)
            {
                return;
            }

            switch (e.Key)
            {
                case Key.Down:
                    model.MovePaletteSelection(1);
                    Reveal();
                    e.Handled = true;
                    break;
                case Key.Up:
                    model.MovePaletteSelection(-1);
                    Reveal();
                    e.Handled = true;
                    break;
                case Key.PageDown:
                    model.MovePaletteSelection(8);
                    Reveal();
                    e.Handled = true;
                    break;
                case Key.PageUp:
                    model.MovePaletteSelection(-8);
                    Reveal();
                    e.Handled = true;
                    break;
                case Key.Enter:
                    model.RunPaletteItemCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.Escape:
                    model.ClosePaletteCommand.Execute(null);
                    e.Handled = true;
                    break;
            }
        }

        private void Reveal()
        {
            if (Results.SelectedItem != null)
            {
                Results.ScrollIntoView(Results.SelectedItem);
            }
        }

        private void Results_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            // Only a click on an entry, not on the scroll bar beside them.
            if (e.OriginalSource is DependencyObject source &&
                ItemsControl.ContainerFromElement(Results, source) is ListBoxItem { DataContext: PaletteItem item })
            {
                Model?.RunPaletteItemCommand.Execute(item);
                e.Handled = true;
            }
        }

        private void Backdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Model?.ClosePaletteCommand.Execute(null);
            e.Handled = true;
        }
    }
}
