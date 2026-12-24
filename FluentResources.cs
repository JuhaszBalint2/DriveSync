using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Readies WPF-UI's accent brushes before any window asks for one.
    ///
    /// WPF-UI builds the brushes in its Accent.xaml from the theme's colours, which live in
    /// another of its dictionaries. The first time any of those brushes is asked for, that
    /// lookup fails ("Cannot find resource named 'AccentFillColorDisabled'"), and the second
    /// time it succeeds. Asked for first by a window being laid out, the failure is an
    /// exception in the middle of drawing it: the main window's sync button, unavailable until a
    /// source and a destination are chosen, asked for exactly such a brush. Each is asked for
    /// here once, and again if that fails, so every one is ready before anything is drawn.
    /// </summary>
    public static class FluentResources
    {
        public static void Prepare()
        {
            var app = Application.Current;
            if (app == null)
            {
                return;
            }

            try
            {
                foreach (var dictionary in All(app.Resources))
                {
                    var source = dictionary.Source?.OriginalString;
                    if (source == null || !source.EndsWith("/Accent.xaml", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    foreach (var key in dictionary.Keys.Cast<object>().ToList())
                    {
                        for (var attempt = 0; attempt < 2; attempt++)
                        {
                            try
                            {
                                app.FindResource(key);
                                break;
                            }
                            catch (Exception)
                            {
                                // The first time is the one that fails; the next succeeds.
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Nothing here may stop the application from starting.
            }
        }

        private static IEnumerable<ResourceDictionary> All(ResourceDictionary dictionary)
        {
            yield return dictionary;

            foreach (var merged in dictionary.MergedDictionaries)
            {
                foreach (var inner in All(merged))
                {
                    yield return inner;
                }
            }
        }
    }
}
