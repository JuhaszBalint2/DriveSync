using DriveSync.WPF.Localization;
using Microsoft.UI.Xaml;

namespace DriveSync.WinUI.Helpers
{
    /// <summary>
    /// DriveSync's own words, in its own language, for compiled bindings:
    /// Text="{x:Bind h:L.T('NavHome')}". The language is read when a page is made; changing it in
    /// Settings makes the pages again.
    /// </summary>
    public static class L
    {
        public static string T(string key) => LocalizationManager.Instance[key];

        public static string F(string key, object a) => string.Format(LocalizationManager.Instance[key], a);
    }

    /// <summary>Small conversions compiled bindings call, in place of WPF's converters.</summary>
    public static class Fn
    {
        public static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

        public static Visibility Hide(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

        public static Visibility Any(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;

        public static Visibility None(int count) => count > 0 ? Visibility.Collapsed : Visibility.Visible;

        /// <summary>A share from 0 to 1 as a column width, so a bar takes that share of its row.</summary>
        public static GridLength Share(double ratio) => new GridLength(Math.Clamp(ratio, 0, 1), GridUnitType.Star);

        /// <summary>What is left of the row beside <see cref="Share"/>.</summary>
        public static GridLength Rest(double ratio) => new GridLength(1 - Math.Clamp(ratio, 0, 1), GridUnitType.Star);
    }
}
