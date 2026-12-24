using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace DriveSync.WPF.Services
{
    /// <summary>The accent colour the user chose in Windows, with the shades Windows derives from it.</summary>
    public sealed class AccentPalette
    {
        public Color Accent { get; init; }
        public Color Light1 { get; init; }
        public Color Light2 { get; init; }
        public Color Light3 { get; init; }
        public Color Dark1 { get; init; }
        public Color Dark2 { get; init; }
        public Color Dark3 { get; init; }

        /// <summary>Windows' own blue, used when no accent can be read.</summary>
        public static AccentPalette WindowsBlue { get; } = new AccentPalette
        {
            Accent = Color.FromRgb(0x00, 0x78, 0xD4),
            Light1 = Color.FromRgb(0x00, 0x91, 0xF8),
            Light2 = Color.FromRgb(0x4C, 0xC2, 0xFF),
            Light3 = Color.FromRgb(0x99, 0xEB, 0xFF),
            Dark1 = Color.FromRgb(0x00, 0x5F, 0xB8),
            Dark2 = Color.FromRgb(0x00, 0x48, 0x9C),
            Dark3 = Color.FromRgb(0x00, 0x31, 0x79)
        };

        /// <summary>Shades worked out from a single colour, when Windows offers only that.</summary>
        public static AccentPalette From(Color accent) => new AccentPalette
        {
            Accent = accent,
            Light1 = SystemAppearance.Mix(accent, Colors.White, 0.20),
            Light2 = SystemAppearance.Mix(accent, Colors.White, 0.40),
            Light3 = SystemAppearance.Mix(accent, Colors.White, 0.60),
            Dark1 = SystemAppearance.Mix(accent, Colors.Black, 0.20),
            Dark2 = SystemAppearance.Mix(accent, Colors.Black, 0.40),
            Dark3 = SystemAppearance.Mix(accent, Colors.Black, 0.60)
        };
    }

    /// <summary>
    /// Takes the application's colours from Windows, so it looks like it belongs on the machine
    /// it runs on. It uses the accent the user chose under Personalisation, in the shades
    /// Windows itself uses for each theme, and draws the title bar the way Windows is set to
    /// draw title bars.
    ///
    /// The accent fills buttons and marks what is selected. Windows 11 fills with a darker shade
    /// of the accent on a light window and a lighter shade on a dark window, so the same accent
    /// reads well on both. This does the same, puts white or black text on top (whichever reads
    /// better), and checks that the result is legible before using it, since an accent can be
    /// any colour at all.
    /// </summary>
    public static class SystemAppearance
    {
        // Each theme's window background, which the accent has to stand out against. These
        // match the values in LightTheme.xaml and DarkTheme.xaml.
        private static readonly Color LightBackground = Color.FromRgb(0xF3, 0xF3, 0xF3);
        private static readonly Color DarkBackground = Color.FromRgb(0x20, 0x20, 0x20);
        private static readonly Color LightSurface = Colors.White;
        private static readonly Color DarkSurface = Color.FromRgb(0x2B, 0x2B, 0x2B);
        private static readonly Color LightText = Color.FromRgb(0x1B, 0x1B, 0x1B);
        private static readonly Color DarkText = Colors.White;
        private static readonly Color LightSecondaryText = Color.FromRgb(0x5F, 0x5F, 0x5F);
        private static readonly Color DarkSecondaryText = Color.FromRgb(0xC5, 0xC5, 0xC5);

        /// <summary>
        /// The accent and its shades, as Windows gives them to its own apps. Null when they
        /// cannot be read, for example on an older Windows or in a restricted session.
        /// </summary>
        public static AccentPalette? ReadPalette()
        {
            try
            {
                var settings = new global::Windows.UI.ViewManagement.UISettings();

                Color Read(global::Windows.UI.ViewManagement.UIColorType type)
                {
                    var c = settings.GetColorValue(type);
                    return Color.FromRgb(c.R, c.G, c.B);
                }

                return new AccentPalette
                {
                    Accent = Read(global::Windows.UI.ViewManagement.UIColorType.Accent),
                    Light1 = Read(global::Windows.UI.ViewManagement.UIColorType.AccentLight1),
                    Light2 = Read(global::Windows.UI.ViewManagement.UIColorType.AccentLight2),
                    Light3 = Read(global::Windows.UI.ViewManagement.UIColorType.AccentLight3),
                    Dark1 = Read(global::Windows.UI.ViewManagement.UIColorType.AccentDark1),
                    Dark2 = Read(global::Windows.UI.ViewManagement.UIColorType.AccentDark2),
                    Dark3 = Read(global::Windows.UI.ViewManagement.UIColorType.AccentDark3)
                };
            }
            catch (Exception)
            {
                var single = ReadAccent();
                return single.HasValue ? AccentPalette.From(single.Value) : null;
            }
        }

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
        /// Whether Windows shows the accent colour on title bars and window borders (the
        /// setting under Personalisation, Colours). Windows 11 turns this off by default.
        /// </summary>
        public static bool AccentOnTitleBars()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\DWM");
                return key?.GetValue("ColorPrevalence") is int on && on == 1;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Reads the colours from Windows and applies them to the theme now showing.</summary>
        public static void ApplyAccent(bool darkTheme)
        {
            var palette = ReadPalette() ?? AccentPalette.WindowsBlue;

            // Windows paints accented title bars in the colour it stores in the registry.
            var titleBarAccent = ReadAccent() ?? palette.Accent;

            ApplyPalette(darkTheme, palette, AccentOnTitleBars(), titleBarAccent);
            _applied = Signature();
        }

        /// <summary>What Windows was set to when the colours were last applied.</summary>
        private static string? _applied;

        /// <summary>
        /// Light or dark, the accent, and whether title bars show it, as Windows has them now.
        /// Read from the registry, which is quick enough to ask each time a window comes to the
        /// front.
        /// </summary>
        public static string Signature()
        {
            try
            {
                using var dwm = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\DWM");
                using var personalize = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");

                return string.Join("|",
                    dwm?.GetValue("AccentColor")?.ToString() ?? "-",
                    dwm?.GetValue("ColorPrevalence")?.ToString() ?? "-",
                    personalize?.GetValue("AppsUseLightTheme")?.ToString() ?? "-");
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// Whether Windows' colours have changed since they were last applied. Windows announces
        /// a change to every program, but the notice can be missed, for one by a program running
        /// as administrator, so the application also asks whenever it is brought to the front.
        /// </summary>
        public static bool ChangedSinceApplied() =>
            _applied != null && !string.Equals(_applied, Signature(), StringComparison.Ordinal);

        /// <summary>
        /// Writes the accent colours into the application's own resources. They go there, not
        /// into a theme dictionary, on purpose: a dictionary's own entries win over its merged
        /// ones, so these survive the theme being swapped underneath. Every key is written for
        /// both themes, so nothing is left over from the theme that was showing before.
        /// </summary>
        public static void ApplyPalette(bool darkTheme, AccentPalette palette, bool accentTitleBar, Color titleBarAccent)
        {
            var resources = Application.Current?.Resources;
            if (resources == null)
            {
                return;
            }

            var colours = Colours(darkTheme, palette, accentTitleBar, titleBarAccent);
            foreach (var (key, color) in colours)
            {
                resources[key] = color;
            }

            ApplyToFluent(resources, darkTheme, palette, colours);
        }

        /// <summary>
        /// The same accent for the Fluent controls, WPF-UI's, that DriveSync's own take: the very
        /// colour chosen in Windows wherever it stands out enough, and the text on it in whichever
        /// of white or black reads. Left to itself WPF-UI fills with a lighter or darker shade in
        /// each theme and puts black text on every accent in the dark one, which on Windows' own
        /// blue does not read. Measured: in the light theme its fills take the primary shade and
        /// accent text the secondary; in the dark theme buttons take the secondary, toggles and
        /// check boxes the primary, and accent text the secondary too.
        /// </summary>
        private static void ApplyToFluent(
            ResourceDictionary resources, bool darkTheme, AccentPalette palette, (string Key, Color Color)[] colours)
        {
            Color Of(string key) => colours.First(c => c.Key == key).Color;

            var fill = Of("AccentColor");
            var text = Of("AccentTextColor");
            var onFill = Of("AccentOnColor");

            try
            {
                Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(palette.Accent, fill, darkTheme ? fill : text, text);

                resources["AccentTextFillColorPrimaryBrush"] = new SolidColorBrush(text);
                resources["TextOnAccentFillColorPrimary"] = onFill;
                resources["TextOnAccentFillColorPrimaryBrush"] = new SolidColorBrush(onFill);
                resources["AccentButtonForeground"] = new SolidColorBrush(onFill);
                resources["AccentButtonForegroundPointerOver"] = new SolidColorBrush(onFill);
            }
            catch (Exception)
            {
                // The Fluent controls keep the accent they had; DriveSync's own have theirs.
            }
        }

        /// <summary>Works out the colours without touching the application, so they can be checked.</summary>
        public static (string Key, Color Color)[] Colours(bool darkTheme, AccentPalette palette, bool accentTitleBar, Color titleBarAccent)
        {
            var background = darkTheme ? DarkBackground : LightBackground;
            var surface = darkTheme ? DarkSurface : LightSurface;

            // Buttons are filled with the very colour chosen in Windows, so the accent on screen is
            // the one the user picked. Windows 11's own apps fill with a lighter or darker shade
            // of it instead, which for a muted accent looked like another colour altogether; that
            // shade, and then the next, is used only when the accent itself would not stand out
            // against the window and the cards on it (3:1, as for any control).
            var fill = Legible(
                darkTheme
                    ? new[] { palette.Accent, palette.Light1, palette.Light2, palette.Light3 }
                    : new[] { palette.Accent, palette.Dark1, palette.Dark2 },
                darkTheme, background, surface, 3.0);

            // Text in the accent, such as links, needs more contrast than a button does (4.5:1),
            // so it gets a shade of its own when the button colour falls short, as in Windows.
            var text = Legible(
                darkTheme
                    ? new[] { fill, palette.Light1, palette.Light2, palette.Light3 }
                    : new[] { fill, palette.Dark1, palette.Dark2, palette.Dark3 },
                darkTheme, background, surface, 4.5);

            var onFill = Readable(fill);

            // Hover and press shade the button away from its text colour: darker under white
            // text, lighter under black. Fading toward the window instead, as Windows does, made
            // the text fade below a readable contrast on mid-tone accents such as orange.
            var away = onFill == Colors.White ? Colors.Black : Colors.White;

            // Selected items get a light tint of the accent. A strong tint, from a very pale
            // accent on a dark window, is weakened until the grey secondary text on it still
            // reads.
            var plainText = darkTheme ? DarkText : LightText;
            var secondaryText = darkTheme ? DarkSecondaryText : LightSecondaryText;
            var selected = surface;
            foreach (var share in darkTheme ? new[] { 0.80, 0.85, 0.90, 0.95 } : new[] { 0.86, 0.90, 0.94 })
            {
                selected = Mix(fill, surface, share);
                if (Contrast(secondaryText, selected) >= 4.5 && Contrast(plainText, selected) >= 7.0)
                {
                    break;
                }
            }

            var titleBar = accentTitleBar ? titleBarAccent : background;
            var titleText = accentTitleBar ? Readable(titleBar) : plainText;

            return new[]
            {
                ("AccentColor", fill),
                ("AccentTextColor", text),
                ("AccentHoverColor", Mix(fill, away, 0.10)),
                ("AccentPressedColor", Mix(fill, away, 0.20)),
                ("AccentOnColor", onFill),

                // Icons take the accent too.
                ("IconColor", fill),
                ("ListItemSelectedColor", selected),

                ("PrimaryColor", titleBar),
                ("TitleBarTextColor", titleText),
                ("TitleBarHoverColor", Color.FromArgb(0x1A, titleText.R, titleText.G, titleText.B)),
                ("TitleBarPressedColor", Color.FromArgb(0x30, titleText.R, titleText.G, titleText.B)),
                ("WindowBorderColor", accentTitleBar
                    ? titleBar
                    : (darkTheme ? Color.FromRgb(0x40, 0x40, 0x40) : Color.FromRgb(0xC8, 0xC8, 0xC8)))
            };
        }

        /// <summary>
        /// The first of the given shades with at least the given contrast against both the
        /// window and the cards on it. If none has it, the last is taken further toward white
        /// (on a dark window) or black (on a light one) until it does, which always ends.
        /// </summary>
        private static Color Legible(Color[] shades, bool darkTheme, Color background, Color surface, double ratio)
        {
            bool Enough(Color c) => Math.Min(Contrast(c, background), Contrast(c, surface)) >= ratio;

            foreach (var shade in shades)
            {
                if (Enough(shade))
                {
                    return shade;
                }
            }

            var colour = shades[^1];
            var towards = darkTheme ? Colors.White : Colors.Black;
            for (var step = 0; step < 20 && !Enough(colour); step++)
            {
                colour = Mix(colour, towards, 0.15);
            }

            return colour;
        }

        /// <summary>
        /// White when white reads well on the given colour (4.5:1), as Windows puts white on its
        /// accents; otherwise whichever of white or black reads better. Choosing on contrast alone
        /// put black on Windows' own blue, which white suits as well and Windows itself uses.
        /// </summary>
        public static Color Readable(Color on) =>
            Contrast(Colors.White, on) >= 4.5 || Contrast(Colors.White, on) >= Contrast(Colors.Black, on)
                ? Colors.White
                : Colors.Black;

        /// <summary>The WCAG contrast ratio between two colours, from 1 to 21.</summary>
        public static double Contrast(Color a, Color b)
        {
            var la = RelativeLuminance(a);
            var lb = RelativeLuminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        private static double RelativeLuminance(Color c)
        {
            static double Channel(byte v)
            {
                var s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }

        internal static Color Mix(Color color, Color towards, double amount) =>
            Color.FromRgb(
                (byte)Math.Round(color.R + (towards.R - color.R) * amount),
                (byte)Math.Round(color.G + (towards.G - color.G) * amount),
                (byte)Math.Round(color.B + (towards.B - color.B) * amount));
    }
}
