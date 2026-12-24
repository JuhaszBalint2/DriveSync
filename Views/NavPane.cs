using System.Windows;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// Marks the entry of the navigation pane for the page on screen, as WinUI's navigation view
    /// does with a filled background and a short bar in the accent beside it.
    /// </summary>
    public static class NavPane
    {
        public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.RegisterAttached(
            "IsSelected", typeof(bool), typeof(NavPane), new FrameworkPropertyMetadata(false));

        public static bool GetIsSelected(DependencyObject element) => (bool)element.GetValue(IsSelectedProperty);

        public static void SetIsSelected(DependencyObject element, bool value) => element.SetValue(IsSelectedProperty, value);
    }
}
