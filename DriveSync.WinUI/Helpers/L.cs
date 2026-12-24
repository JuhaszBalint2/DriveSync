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

        /// <summary>Shown when there is something: text not empty, or an object at all.</summary>
        public static Visibility Present(object? value) =>
            value is string text ? (string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible)
                : value != null ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>Shown when there is nothing.</summary>
        public static Visibility Absent(object? value) =>
            Present(value) == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

        public static bool Not(bool value) => !value;

        /// <summary>"Rclone v1.68.2", or nothing before the version is known.</summary>
        public static string Rclone(string? version) => string.IsNullOrWhiteSpace(version) ? string.Empty : "Rclone v" + version;

        /// <summary>A colour as a brush, for a provider's mark.</summary>
        public static Microsoft.UI.Xaml.Media.Brush Paint(Windows.UI.Color color) => new Microsoft.UI.Xaml.Media.SolidColorBrush(color);

        /// <summary>Whether a check box is ticked, for "enabled while that box is ticked".</summary>
        public static bool Ticked(bool? value) => value == true;

        public static bool Has(object? value) => Present(value) == Visibility.Visible;

        /// <summary>The Segoe Fluent Icons glyph for a kind of file.</summary>
        public static string KindGlyph(DriveSync.Infrastructure.Services.RemoteEntryKind kind) => kind switch
        {
            DriveSync.Infrastructure.Services.RemoteEntryKind.Folder => "\uE8B7",
            DriveSync.Infrastructure.Services.RemoteEntryKind.Image => "\uEB9F",
            DriveSync.Infrastructure.Services.RemoteEntryKind.Video => "\uE714",
            DriveSync.Infrastructure.Services.RemoteEntryKind.Audio => "\uE8D6",
            DriveSync.Infrastructure.Services.RemoteEntryKind.Document => "\uE8A5",
            DriveSync.Infrastructure.Services.RemoteEntryKind.Archive => "\uF012",
            DriveSync.Infrastructure.Services.RemoteEntryKind.Code => "\uE943",
            DriveSync.Infrastructure.Services.RemoteEntryKind.Text => "\uE8A5",
            _ => "\uE7C3"
        };

        /// <summary>A share from 0 to 1 as a column width, so a bar takes that share of its row.</summary>
        public static GridLength Share(double ratio) => new GridLength(Math.Clamp(ratio, 0, 1), GridUnitType.Star);

        /// <summary>What is left of the row beside <see cref="Share"/>.</summary>
        public static GridLength Rest(double ratio) => new GridLength(1 - Math.Clamp(ratio, 0, 1), GridUnitType.Star);
    }
}
