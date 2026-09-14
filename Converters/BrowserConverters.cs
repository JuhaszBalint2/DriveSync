using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.ViewModels;

namespace DriveSync.WPF.Converters
{
    /// <summary>
    /// Maps a remote entry kind to the vector icon shown next to it in the browser.
    /// Geometries are parsed once and frozen so every row can share them.
    /// </summary>
    public class RemoteEntryKindToGeometryConverter : IValueConverter
    {
        private const string FolderPath =
            "M10,4H4C2.89,4 2,4.89 2,6V18A2,2 0 0,0 4,20H20A2,2 0 0,0 22,18V8C22,6.89 21.1,6 20,6H12L10,4Z";

        private const string ImagePath =
            "M8.5,13.5L11,16.5L14.5,12L19,18H5M21,19V5C21,3.89 20.1,3 19,3H5A2,2 0 0,0 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19Z";

        private const string VideoPath =
            "M17,10.5V7A1,1 0 0,0 16,6H4A1,1 0 0,0 3,7V17A1,1 0 0,0 4,18H16A1,1 0 0,0 17,17V13.5L21,17.5V6.5L17,10.5Z";

        private const string AudioPath =
            "M12,3V13.55C11.41,13.21 10.73,13 10,13C8.34,13 7,14.34 7,16C7,17.66 8.34,19 10,19C11.66,19 13,17.66 13,16V7H17V3H12Z";

        private const string DocumentPath =
            "M13,9H18.5L13,3.5V9M6,2H14L20,8V20A2,2 0 0,1 18,22H6C4.89,22 4,21.1 4,20V4C4,2.89 4.89,2 6,2M15,18V16H6V18H15M18,14V12H6V14H18Z";

        private const string ArchivePath =
            "M20,6H12L10,4H4A2,2 0 0,0 2,6V18A2,2 0 0,0 4,20H20A2,2 0 0,0 22,18V8A2,2 0 0,0 20,6M14,10H16V12H14V10M12,12H14V14H12V12M14,14H16V16H14V14M12,16H14V18H12V16Z";

        private const string CodePath =
            "M14.6,16.6L19.2,12L14.6,7.4L16,6L22,12L16,18L14.6,16.6M9.4,16.6L4.8,12L9.4,7.4L8,6L2,12L8,18L9.4,16.6Z";

        private const string TextPath =
            "M14,17H7V15H14M17,13H7V11H17M17,9H7V7H17M19,3H5C3.89,3 3,3.89 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5C21,3.89 20.1,3 19,3Z";

        private const string GenericFilePath =
            "M13,9V3.5L18.5,9M6,2C4.89,2 4,2.89 4,4V20A2,2 0 0,0 6,22H18A2,2 0 0,0 20,20V8L14,2H6Z";

        private static readonly Dictionary<RemoteEntryKind, Geometry> Icons = BuildIcons();

        private static Dictionary<RemoteEntryKind, Geometry> BuildIcons()
        {
            var source = new Dictionary<RemoteEntryKind, string>
            {
                { RemoteEntryKind.Folder, FolderPath },
                { RemoteEntryKind.Image, ImagePath },
                { RemoteEntryKind.Video, VideoPath },
                { RemoteEntryKind.Audio, AudioPath },
                { RemoteEntryKind.Document, DocumentPath },
                { RemoteEntryKind.Archive, ArchivePath },
                { RemoteEntryKind.Code, CodePath },
                { RemoteEntryKind.Text, TextPath },
                { RemoteEntryKind.Other, GenericFilePath }
            };

            var icons = new Dictionary<RemoteEntryKind, Geometry>(source.Count);
            foreach (var pair in source)
            {
                var geometry = Geometry.Parse(pair.Value);
                geometry.Freeze();
                icons[pair.Key] = geometry;
            }
            return icons;
        }

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is RemoteEntryKind kind && Icons.TryGetValue(kind, out var geometry))
            {
                return geometry;
            }
            return Icons[RemoteEntryKind.Other];
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>
    /// Collapses an element unless the bound value is "present": a non-empty string,
    /// a true boolean, or any non-null object. Pass "invert" as the parameter to flip it.
    /// </summary>
    public class PresentToVisibilityConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            var present = value switch
            {
                null => false,
                string text => !string.IsNullOrWhiteSpace(text),
                bool flag => flag,
                _ => true
            };

            if (parameter is string option &&
                option.Equals("invert", StringComparison.OrdinalIgnoreCase))
            {
                present = !present;
            }

            return present ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>Localized display name for a sort option in the browser toolbar.</summary>
    public class BrowserSortFieldConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not BrowserSortField field)
            {
                return string.Empty;
            }

            var key = field switch
            {
                BrowserSortField.Size => "BrowserSortSize",
                BrowserSortField.Modified => "BrowserSortModified",
                BrowserSortField.Type => "BrowserSortType",
                _ => "BrowserSortName"
            };

            return LocalizationManager.Instance[key];
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
