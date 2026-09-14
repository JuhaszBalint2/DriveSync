using System;
using System.Collections.Generic;

namespace DriveSync.Infrastructure.Services
{
    /// <summary>
    /// Broad classification of a remote entry, used to pick an icon and to decide
    /// whether a thumbnail or a text preview can be produced for it.
    /// </summary>
    public enum RemoteEntryKind
    {
        Folder,
        Image,
        Video,
        Audio,
        Document,
        Archive,
        Code,
        Text,
        Other
    }

    /// <summary>
    /// One file or folder returned by "rclone lsjson". Paths are always relative to
    /// the root of the remote, using forward slashes, with no leading slash.
    /// </summary>
    public class RemoteEntry
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>Path relative to the remote root, e.g. "SysImgs/2024/photo.jpg".</summary>
        public string Path { get; set; } = string.Empty;

        public long Size { get; set; }

        public DateTimeOffset? ModTime { get; set; }

        public bool IsDir { get; set; }

        public string MimeType { get; set; } = string.Empty;

        public RemoteEntryKind Kind => IsDir ? RemoteEntryKind.Folder : Classify(Name, MimeType);

        public string Extension
        {
            get
            {
                var dot = Name.LastIndexOf('.');
                return dot > 0 && dot < Name.Length - 1
                    ? Name.Substring(dot + 1).ToLowerInvariant()
                    : string.Empty;
            }
        }

        /// <summary>True when we can decode this locally into a bitmap thumbnail.</summary>
        public bool SupportsThumbnail => Kind == RemoteEntryKind.Image && Size > 0;

        /// <summary>
        /// True when a still frame can be extracted from this video. There is deliberately
        /// no size limit: frames are pulled over a range-reading HTTP stream, so a 600 MB
        /// film costs a few MB, not a full download.
        /// </summary>
        public bool SupportsVideoThumbnail => Kind == RemoteEntryKind.Video && Size != 0;

        /// <summary>True when the browser can show real content rather than a type icon.</summary>
        public bool SupportsContentThumbnail => SupportsThumbnail || SupportsVideoThumbnail;

        /// <summary>True when showing the first few KB as plain text is meaningful.</summary>
        public bool SupportsTextPreview =>
            Kind == RemoteEntryKind.Text || Kind == RemoteEntryKind.Code;

        private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "jpg", "jpeg", "jpe", "jfif", "png", "gif", "bmp", "tif", "tiff", "ico",
            "wdp", "jxr", "webp", "heic", "heif", "avif", "dib"
        };

        private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "mp4", "mkv", "avi", "mov", "wmv", "flv", "webm", "m4v", "mpg", "mpeg", "ts", "m2ts"
        };

        private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "mp3", "flac", "wav", "aac", "ogg", "oga", "m4a", "wma", "opus", "aiff"
        };

        private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "pdf", "doc", "docx", "odt", "rtf", "xls", "xlsx", "ods", "csv",
            "ppt", "pptx", "odp", "epub", "mobi"
        };

        private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "zip", "rar", "7z", "tar", "gz", "bz2", "xz", "iso", "cab", "tgz"
        };

        private static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "cs", "xaml", "xml", "json", "yml", "yaml", "js", "ts", "jsx", "tsx", "py", "java",
            "c", "h", "cpp", "hpp", "go", "rs", "rb", "php", "sh", "ps1", "bat", "cmd", "sql",
            "html", "htm", "css", "scss", "toml", "ini", "conf", "config", "gradle", "vb"
        };

        private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "txt", "log", "md", "markdown", "nfo", "srt", "vtt", "sub", "lrc", "gitignore", "env"
        };

        /// <summary>
        /// Classifies by file extension first (cheap and reliable), falling back to the
        /// MIME type rclone reported for backends that expose one.
        /// </summary>
        public static RemoteEntryKind Classify(string name, string mimeType)
        {
            var dot = name.LastIndexOf('.');
            var ext = dot > 0 && dot < name.Length - 1 ? name.Substring(dot + 1) : string.Empty;

            if (ImageExtensions.Contains(ext)) return RemoteEntryKind.Image;
            if (VideoExtensions.Contains(ext)) return RemoteEntryKind.Video;
            if (AudioExtensions.Contains(ext)) return RemoteEntryKind.Audio;
            if (DocumentExtensions.Contains(ext)) return RemoteEntryKind.Document;
            if (ArchiveExtensions.Contains(ext)) return RemoteEntryKind.Archive;
            if (CodeExtensions.Contains(ext)) return RemoteEntryKind.Code;
            if (TextExtensions.Contains(ext)) return RemoteEntryKind.Text;

            if (!string.IsNullOrEmpty(mimeType))
            {
                if (mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return RemoteEntryKind.Image;
                if (mimeType.StartsWith("video/", StringComparison.OrdinalIgnoreCase)) return RemoteEntryKind.Video;
                if (mimeType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)) return RemoteEntryKind.Audio;
                if (mimeType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)) return RemoteEntryKind.Text;
                if (mimeType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase)) return RemoteEntryKind.Document;
            }

            return RemoteEntryKind.Other;
        }

        /// <summary>Joins a parent path and a child name into a remote-relative path.</summary>
        public static string CombinePath(string parent, string name)
        {
            if (string.IsNullOrEmpty(parent)) return name.Trim('/');
            return parent.TrimEnd('/') + "/" + name.Trim('/');
        }

        /// <summary>Returns the parent of a remote-relative path, or "" at the root.</summary>
        public static string ParentPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            var trimmed = path.TrimEnd('/');
            var slash = trimmed.LastIndexOf('/');
            return slash < 0 ? string.Empty : trimmed.Substring(0, slash);
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 0) return "-";
            if (bytes < 1024) return bytes + " B";

            string[] units = { "KB", "MB", "GB", "TB", "PB" };
            double value = bytes / 1024.0;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            return value < 10
                ? string.Format("{0:0.0} {1}", value, units[unit])
                : string.Format("{0:0} {1}", value, units[unit]);
        }
    }
}
