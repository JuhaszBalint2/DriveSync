using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Takes the application's accent from Windows, so it looks like it belongs on the
    /// machine it is running on instead of carrying a colour of its own.
    ///
    /// Light and dark already follow the system setting; this does the same for the colour
    /// the user picked in Windows under Personalisation, and derives the hover, pressed and
    /// on-accent text colours from it so everything stays legible whichever colour that is.
    /// </summary>
    public static class SystemAppearance
    {
        // Used when Windows has no accent recorded, which happens on a fresh profile.
        private static readonly Color DarkFallback = Color.FromRgb(0x77, 0x88, 0x99);
        private static readonly Color LightFallback = Color.FromRgb(0x00, 0x78, 0xD4);

        /// <summary>The colour the user chose in Windows, or null if it cannot be read.</summary>
        public static Color? ReadAccent()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\DWM");

                if (key?.GetValue("AccentColor") is int stored)
                {
                    // Windows records this as ABGR, not ARGB.
                    var value = unchecked((uint)stored);
                    return Color.FromRgb(
                        (byte)(value & 0xFF),
                        (byte)((value >> 8) & 0xFF),
                        (byte)((value >> 16) & 0xFF));
                }
            }
            catch (Exception)
            {
                // An unreadable registry is not worth failing over; the fallback is fine.
            }

            return null;
        }

        /// <summary>
        /// Writes the accent colours into the application's own resources. They are set
        /// there rather than in a theme dictionary on purpose: a dictionary's own entries
        /// win over its merged ones, so these survive the theme being swapped underneath.
        /// Every key is written in both branches, so nothing is left behind from the theme
        /// that was showing before.
        /// </summary>
        public static void ApplyAccent(bool darkTheme)
        {
            var resources = Application.Current?.Resources;
            if (resources == null)
            {
                return;
            }

            var accent = ReadAccent() ?? (darkTheme ? DarkFallback : LightFallback);

            // A very dark accent disappears against a dark window, and a very light one
            // against a light window, so it is nudged just far enough to stay visible.
            if (darkTheme && Luminance(accent) < 0.30)
            {
                accent = Mix(accent, Colors.White, 0.30);
            }
            else if (!darkTheme && Luminance(accent) > 0.62)
            {
                accent = Mix(accent, Colors.Black, 0.30);
            }

            resources["AccentColor"] = accent;
            resources["AccentHoverColor"] = darkTheme
                ? Mix(accent, Colors.White, 0.14)
                : Mix(accent, Colors.Black, 0.12);
            resources["AccentPressedColor"] = Mix(accent, Colors.Black, darkTheme ? 0.10 : 0.24);

            // Text placed on top of the accent, chosen by how bright the accent is.
            resources["AccentOnColor"] = Luminance(accent) < 0.55
                ? Colors.White
                : Color.FromRgb(0x10, 0x14, 0x18);

            // On a dark window icons read better in the text colour than in the accent.
            resources["IconColor"] = darkTheme ? Color.FromRgb(0xEC, 0xEE, 0xF1) : accent;

            // The title bar carries white text, so it stays a deep colour in both themes.
            resources["PrimaryColor"] = darkTheme ? Color.FromRgb(0x17, 0x19, 0x1C) : accent;
        }

        private static double Luminance(Color color) =>
            (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;

        private static Color Mix(Color color, Color towards, double amount) =>
            Color.FromRgb(
                (byte)Math.Round(color.R + (towards.R - color.R) * amount),
                (byte)Math.Round(color.G + (towards.G - color.G) * amount),
                (byte)Math.Round(color.B + (towards.B - color.B) * amount));
    }
}
