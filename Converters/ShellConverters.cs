using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;

namespace DriveSync.WPF.Converters
{
    /// <summary>A share from 0 to 1 as a length: the parameter is the length the whole of it is.</summary>
    public sealed class RatioToLengthConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var ratio = value is double d ? d : 0;
            var whole = double.TryParse(parameter?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) ? w : 100;

            // A day with anything at all stays visible, however small beside the largest.
            return ratio <= 0 ? 0.0 : Math.Max(2.0, Math.Min(1, ratio) * whole);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    /// <summary>When a saved job last ran, as people say it, or that it has not.</summary>
    public sealed class LastRunConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is DateTime utc
                ? string.Format(LocalizationManager.Instance["HomeLastRun"], FriendlyTime.When(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))
                : LocalizationManager.Instance["HomeNeverRun"];

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    /// <summary>Shown when a count is above nothing, as a "Run all" only when there is anything to run.</summary>
    public sealed class NonZeroToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is int count && count > 0 ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// A share from 0 to 1 as the width of a column of a grid, so a bar takes that share of the
    /// row; with "rest" as the parameter, the width of what is left beside it.
    /// </summary>
    public sealed class RatioToGridLengthConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var ratio = Math.Clamp(value is double d ? d : 0, 0, 1);
            var rest = string.Equals(parameter as string, "rest", StringComparison.OrdinalIgnoreCase);
            return new GridLength(rest ? 1 - ratio : ratio, GridUnitType.Star);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
