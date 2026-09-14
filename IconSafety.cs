using System;
using System.Windows;
using FontAwesome.Sharp;
using Serilog;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Keeps an icon that has no font behind it from bringing down whatever was drawing it.
    ///
    /// The icon control answers every change of its Icon property by looking up the font that
    /// carries that glyph and assigning it. Nothing carries the "no icon" value, so it assigns
    /// nothing, and WPF refuses a font family of nothing with an exception. That is not a
    /// theoretical case: WPF resets a property to its default value while it takes a template
    /// apart, and it takes one apart for every row of a list when the list is emptied. The
    /// exception then surfaces in whatever code emptied the list. That is what happened here:
    /// refreshing the storage locations threw before a single location had been added, so the
    /// source and destination choosers were left with nothing to offer and the failure looked
    /// like it came from rclone.
    ///
    /// Coercing the empty value to a real glyph costs nothing, because every icon in the
    /// application is set explicitly, and it rules out the whole family of failures rather
    /// than only the place it happened to surface.
    /// </summary>
    internal static class IconSafety
    {
        private const IconChar Fallback = IconChar.FolderOpen;

        /// <summary>
        /// Has to run before the first icon is drawn, which means before any window exists.
        /// </summary>
        public static void Install()
        {
            try
            {
                IconBlock.IconProperty.OverrideMetadata(
                    typeof(IconBlock),
                    new FrameworkPropertyMetadata(Fallback) { CoerceValueCallback = CoerceIcon });
            }
            catch (Exception ex)
            {
                // Not worth refusing to start over. Without the guard the application behaves
                // as it did before, which is to say it is one template teardown away from an
                // exception, so that is written down rather than passed over in silence.
                Log.Warning(ex, "Could not install the icon guard");
            }
        }

        private static object CoerceIcon(DependencyObject d, object value) =>
            value is IconChar icon && icon == IconChar.None ? Fallback : value;
    }
}
