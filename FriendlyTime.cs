using System;
using System.Globalization;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Moments and durations as people say them, in DriveSync's own language rather than
    /// Windows': "Today 14:05", "Yesterday 09:00", "Dec 21, 14:05"; "3 min 12 s".
    /// </summary>
    public static class FriendlyTime
    {
        public static CultureInfo Culture =>
            CultureInfo.GetCultureInfo(LocalizationManager.Instance.CurrentLanguage == AppLanguage.Hungarian ? "hu-HU" : "en-GB");

        private static string Text(string key) => LocalizationManager.Instance[key];

        public static string When(DateTime utc)
        {
            var local = utc.Kind == DateTimeKind.Local ? utc : utc.ToLocalTime();
            var time = local.ToString("t", Culture);

            if (local.Date == DateTime.Today)
            {
                return string.Format(Text("WhenToday"), time);
            }

            if (local.Date == DateTime.Today.AddDays(-1))
            {
                return string.Format(Text("WhenYesterday"), time);
            }

            if (local.Date == DateTime.Today.AddDays(1))
            {
                return string.Format(Text("WhenTomorrow"), time);
            }

            return local.ToString(local.Year == DateTime.Today.Year ? "MMM d, " : "d MMM yyyy, ", Culture) + time;
        }

        public static string Duration(double seconds)
        {
            var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
            if (span.TotalHours >= 1)
            {
                return string.Format(Culture, Text("DurationHours"), (int)span.TotalHours, span.Minutes);
            }

            if (span.TotalMinutes >= 1)
            {
                return string.Format(Culture, Text("DurationMinutes"), span.Minutes, span.Seconds);
            }

            return string.Format(Culture, Text("DurationSeconds"), Math.Max(1, (int)Math.Round(span.TotalSeconds)));
        }
    }
}
