// The WPF app's progress converters (JsonOperationConverter, JsonFilenameConverter,
// JsonTimestampConverter, SyncOperationIconConverter) as functions compiled bindings call.
// Each reads a file being worked on through ProgressLine first, and only then looks for the
// scanning message, so a file whose name holds "Scanning for changes" is not shown as the scan.
using System.Text.Json;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;

namespace DriveSync.WinUI.Helpers
{
    public static class ProgressText
    {
        private static string Now => DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss");

        private static bool IsScanning(string text) =>
            text.Equals(LocalizationManager.Instance["ScanningForChanges"], StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Változások keresése", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Scanning for changes", StringComparison.OrdinalIgnoreCase);

        private static string? Field(string text, string name)
        {
            if (!text.StartsWith("{", StringComparison.Ordinal) || !text.EndsWith("}", StringComparison.Ordinal))
            {
                return null;
            }

            try
            {
                var obj = JsonSerializer.Deserialize<JsonElement>(text);
                return obj.TryGetProperty(name, out var element) ? element.GetString() ?? string.Empty : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>What is being done: "Copying", "Deleting", or the scan.</summary>
        public static string Operation(string? line)
        {
            if (ProgressLine.TryRead(line, out _, out var operation, out _, out _))
            {
                return operation;
            }

            if (line == null)
            {
                return string.Empty;
            }

            if (IsScanning(line))
            {
                return LocalizationManager.Instance["ScanningOperation"];
            }

            return Field(line, "Operation") ?? line;
        }

        /// <summary>The file it is being done to.</summary>
        public static string FileName(string? line)
        {
            if (ProgressLine.TryRead(line, out _, out _, out var filename, out _))
            {
                return filename;
            }

            if (line == null)
            {
                return string.Empty;
            }

            if (IsScanning(line))
            {
                return line;
            }

            return Field(line, "Filename") ?? line;
        }

        /// <summary>When: the file's time, or now while scanning.</summary>
        public static string Timestamp(string? line)
        {
            if (ProgressLine.TryRead(line, out _, out _, out _, out var timestamp))
            {
                return timestamp;
            }

            if (line == null || IsScanning(line))
            {
                return Now;
            }

            var field = Field(line, "Timestamp");
            return string.IsNullOrEmpty(field) ? Now : field;
        }

        private const string Copy = "\uE8C8";
        private const string Move = "\uE8DE";
        private const string Delete = "\uE74D";
        private const string Skip = "\uE711";
        private const string Search = "\uE721";
        private const string Unknown = "\uE9CE";

        /// <summary>
        /// The Segoe Fluent Icons mark for the work: from the kind of work, never from words in
        /// the file's name, which used to make "Deleted scenes.mp4" look like a deletion.
        /// </summary>
        public static string Glyph(string? line)
        {
            if (line != null && ProgressLine.TryRead(line, out var kind, out var operationText, out _, out _))
            {
                switch (kind)
                {
                    case ProgressLine.Copy: return Copy;
                    case ProgressLine.Move: return Move;
                    case ProgressLine.Delete: return Delete;
                    case ProgressLine.Skip: return Skip;
                    case ProgressLine.Check: return Search;
                }

                return ByWords(operationText.ToUpperInvariant()) ?? Unknown;
            }

            if (string.IsNullOrEmpty(line))
            {
                return Unknown;
            }

            if (IsScanning(line) ||
                line.Contains("SCANNING", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("KERESÉS", StringComparison.OrdinalIgnoreCase))
            {
                return Search;
            }

            var operation = Field(line, "Operation");
            if (operation != null)
            {
                return ByWords(operation.ToUpperInvariant()) ?? Unknown;
            }

            var upper = line.ToUpperInvariant();
            if (upper.Contains("SCAN") || upper.Contains("KERES"))
            {
                return Search;
            }

            return ByWords(upper) ?? Unknown;
        }

        private static string? ByWords(string words)
        {
            if (words.Contains("COPY") || words.Contains("MÁSOLÁS")) return Copy;
            if (words.Contains("DELET") || words.Contains("TÖRLÉS")) return Delete;
            if (words.Contains("SKIP") || words.Contains("KIHAGYÁS")) return Skip;
            if (words.Contains("MOV") || words.Contains("ÁTHELYEZÉS")) return Move;
            return null;
        }
    }
}
