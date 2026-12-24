using System;
using System.Globalization;
using System.Text.Json;
using DriveSync.WPF.Localization;

namespace DriveSync.Infrastructure.Services
{
    /// <summary>
    /// What is being done to which file, as a running sync reports it to the progress card: the
    /// kind of work, its words in the language showing, the file, and when.
    ///
    /// It is written in one place and read in one place. It used to be put together by hand,
    /// with the file's name pasted between quotes, so a name holding a quote or a backslash,
    /// which cloud storage allows, made it unreadable, and the card then showed the raw text.
    /// The kind of work was told apart again by looking for words such as "MOVE" in its
    /// translated name, which English never has ("Moving files"), so a move or a deletion was
    /// shown with a question mark; and a file whose name had "scanning" in it was shown as a
    /// scan. The kind is now carried as it is, in no language at all.
    /// </summary>
    public static class ProgressLine
    {
        public const string Copy = "CopyOperation";
        public const string Move = "MoveOperation";
        public const string Delete = "DeleteOperation";
        public const string Skip = "SkipOperation";
        public const string Check = "CheckOperation";

        private sealed class Line
        {
            public string Operation { get; set; } = string.Empty;
            public string Kind { get; set; } = string.Empty;
            public string Filename { get; set; } = string.Empty;
            public string Timestamp { get; set; } = string.Empty;
        }

        /// <summary>One line for a file, with the kind's words in the language showing.</summary>
        public static string For(string kind, string? filename, DateTime timestamp) =>
            For(kind, LocalizationManager.Instance[kind], filename, timestamp);

        public static string For(string kind, string operation, string? filename, DateTime timestamp) =>
            JsonSerializer.Serialize(new Line
            {
                Kind = kind ?? string.Empty,
                Operation = operation ?? string.Empty,
                Filename = filename ?? string.Empty,
                Timestamp = timestamp.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.CurrentCulture)
            });

        /// <summary>
        /// Reads a line written by <see cref="For(string, string?, DateTime)"/>. False for anything
        /// else, such as "Scanning for changes..." or another message shown in its place.
        /// </summary>
        public static bool TryRead(string? text, out string kind, out string operation, out string filename, out string timestamp)
        {
            kind = operation = filename = timestamp = string.Empty;

            if (string.IsNullOrEmpty(text) || text[0] != '{' || text[^1] != '}')
            {
                return false;
            }

            try
            {
                var line = JsonSerializer.Deserialize<Line>(text);
                if (line == null)
                {
                    return false;
                }

                kind = line.Kind ?? string.Empty;
                operation = line.Operation ?? string.Empty;
                filename = line.Filename ?? string.Empty;
                timestamp = line.Timestamp ?? string.Empty;
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        /// <summary>The line in words, for the status bar: "Copying files: photos/a.jpg", or the text itself.</summary>
        public static string Describe(string? text) =>
            TryRead(text, out _, out var operation, out var filename, out _)
                ? (string.IsNullOrEmpty(operation) ? filename : operation + ": " + filename)
                : text ?? string.Empty;
    }
}
