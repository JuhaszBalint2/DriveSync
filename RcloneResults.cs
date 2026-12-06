using System;
using System.Collections.Generic;

namespace DriveSync.Infrastructure.Services
{
    /// <summary>How much room a storage location has, as rclone reports it.</summary>
    public sealed class RemoteSpace
    {
        /// <summary>Null where the provider does not say; not every backend reports all of these.</summary>
        public long? Total { get; set; }

        public long? Used { get; set; }

        public long? Free { get; set; }

        public long? Trashed { get; set; }

        public bool HasAnything => Total.HasValue || Used.HasValue || Free.HasValue;

        /// <summary>
        /// Free room, worked out from the total and what is used when the provider does not
        /// state it outright. Backends differ in which of these three they report, and there
        /// is no reason to show nothing when two of them are enough to know the third.
        /// </summary>
        public long? FreeOrDerived =>
            Free ?? (Total.HasValue && Used.HasValue && Total > Used ? Total - Used : null);
    }

    /// <summary>
    /// The result of comparing two places file by file. Counted from rclone's own summary
    /// rather than inferred from the exit code, which only says "something differed".
    /// </summary>
    public sealed class CheckOutcome
    {
        public int Matching { get; set; }

        public int Differences { get; set; }

        public int Missing { get; set; }

        public int Errors { get; set; }

        /// <summary>
        /// How many files only their sizes could be compared for, because the two places keep
        /// no kind of checksum in common. rclone counts these among the matching files.
        /// </summary>
        public int Unhashed { get; set; }

        /// <summary>rclone found no kind of checksum both places keep, and compared sizes alone.</summary>
        public bool NoCommonHash { get; set; }

        /// <summary>rclone reported counts at all, as against failing before it compared anything.</summary>
        public bool Compared { get; set; }

        /// <summary>The contents of every file were compared, not only their sizes.</summary>
        public bool ContentCompared { get; set; }

        /// <summary>True when every file is present at both ends and identical.</summary>
        public bool Identical => Differences == 0 && Missing == 0 && Errors == 0;

        /// <summary>rclone's own last word, kept for when the counts do not tell the story.</summary>
        public string Detail { get; set; } = string.Empty;
    }

    /// <summary>Turns a count of bytes into something worth showing a person.</summary>
    public static class ByteSize
    {
        private static readonly string[] Units = { "B", "KB", "MB", "GB", "TB", "PB" };

        public static string Format(long bytes)
        {
            if (bytes <= 0)
            {
                return "0 B";
            }

            double value = bytes;
            var unit = 0;

            while (value >= 1024 && unit < Units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            // Whole numbers once the figure is large enough that a decimal adds nothing.
            var format = unit == 0 || value >= 100 ? "0" : "0.0";
            return value.ToString(format, System.Globalization.CultureInfo.CurrentCulture) + " " + Units[unit];
        }
    }

    /// <summary>One folder and how much its contents add up to.</summary>
    public sealed class FolderUsage
    {
        public string Name { get; set; } = string.Empty;

        public long Bytes { get; set; }

        public int Files { get; set; }
    }

    /// <summary>A set of files stored under the same name, as rclone's duplicate check reports.</summary>
    public sealed class DuplicateSet
    {
        public string Name { get; set; } = string.Empty;

        public List<string> Copies { get; set; } = new List<string>();
    }

    /// <summary>What a restore did with the versions that were in the way.</summary>
    public sealed class RestoreOutcome
    {
        /// <summary>
        /// The folder, beside the other kept folders, that now holds the versions a restore
        /// replaced. Empty when nothing had to be moved aside.
        /// </summary>
        public string SetAsideFolder { get; set; } = string.Empty;

        /// <summary>How many files were moved there.</summary>
        public int SetAsideFiles { get; set; }
    }

    /// <summary>
    /// Where the files in one folder of kept files came from.
    ///
    /// Written beside the kept folders, on the storage itself, so it goes wherever the files
    /// go: it survives reinstalling the application, and it exists for scheduled runs, which
    /// Windows starts without the application being there to remember anything.
    /// </summary>
    public sealed class KeptRecord
    {
        /// <summary>The location the sync was writing to, which is where the files belong.</summary>
        public string DestinationRemote { get; set; } = string.Empty;

        /// <summary>The folder within that location.</summary>
        public string DestinationPath { get; set; } = string.Empty;

        public string SourceRemote { get; set; } = string.Empty;

        public string SourcePath { get; set; } = string.Empty;

        /// <summary>What wrote the folder: a sync mode, or a restore.</summary>
        public string Mode { get; set; } = string.Empty;

        /// <summary>The schedule that ran the sync, when a schedule did.</summary>
        public string ScheduleName { get; set; } = string.Empty;

        public DateTime Created { get; set; }
    }

    /// <summary>
    /// A file that changed in both places between two two-way syncs.
    ///
    /// rclone keeps both versions rather than choose: the original name disappears from both
    /// sides, and each side ends up holding both copies, named with ".conflict1" for the first
    /// place's version and ".conflict2" for the second's.
    /// </summary>
    public sealed class TwoWayConflict
    {
        /// <summary>The file's own path, relative to the places being synced.</summary>
        public string Path { get; set; } = string.Empty;

        public long FirstSize { get; set; }

        public DateTimeOffset? FirstModified { get; set; }

        public long SecondSize { get; set; }

        public DateTimeOffset? SecondModified { get; set; }
    }

    /// <summary>How a download from a web address went.</summary>
    public sealed class UrlCopyResult
    {
        /// <summary>The name the file was saved under, when it was saved.</summary>
        public string? FileName { get; set; }

        /// <summary>Neither the address nor the web server gave the file a name to save it under.</summary>
        public bool NeedsName { get; set; }

        /// <summary>Something by that name is already there, and was left as it was.</summary>
        public bool NameTaken { get; set; }

        /// <summary>Why it failed otherwise, in rclone's words.</summary>
        public string? Error { get; set; }

        public bool Succeeded => !string.IsNullOrEmpty(FileName) && Error == null && !NeedsName && !NameTaken;
    }

    /// <summary>What a provider keeps of files that are no longer in place.</summary>
    public enum ProviderHistoryKind
    {
        /// <summary>Nothing this application can read back.</summary>
        None,

        /// <summary>Deleted files wait in a trash until it is emptied (Google Drive).</summary>
        Trash,

        /// <summary>Earlier versions of files are kept beside the current one (B2, S3).</summary>
        Versions
    }

    /// <summary>One deleted file, or one earlier version of a file, that the provider still holds.</summary>
    public sealed class ProviderHistoryItem
    {
        /// <summary>Where rclone lists it, relative to the folder asked about.</summary>
        public string ListedPath { get; set; } = string.Empty;

        /// <summary>Where it belongs, relative to the same folder.</summary>
        public string OriginalPath { get; set; } = string.Empty;

        public long Size { get; set; }

        /// <summary>When the file was last changed, as the provider reports it.</summary>
        public DateTimeOffset? Modified { get; set; }

        /// <summary>For an earlier version, when it was replaced by a newer one.</summary>
        public DateTimeOffset? VersionTime { get; set; }
    }

    /// <summary>
    /// One kind of storage rclone can reach, as rclone itself names and describes it.
    ///
    /// This is what fills the list of what can be added. rclone knows a great many more kinds
    /// than this application has ever had wording of its own for, and there is no reason for
    /// the ones it has not to be offered.
    /// </summary>
    public sealed class BackendKind
    {
        /// <summary>The name used in a config file, such as "azureblob".</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>rclone's own description, such as "Microsoft Azure Blob Storage".</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>True for kinds rclone keeps out of its own list, being superseded.</summary>
        public bool Hidden { get; set; }
    }

    /// <summary>One setting of an rclone storage type, as rclone itself describes it.</summary>
    public sealed class BackendOption
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>rclone's own explanation. English only: rclone is not translated.</summary>
        public string Help { get; set; } = string.Empty;

        public bool Required { get; set; }

        /// <summary>Stored obscured by rclone, so never shown back.</summary>
        public bool IsPassword { get; set; }

        /// <summary>Private, though stored as typed: keys, tokens and the like.</summary>
        public bool Sensitive { get; set; }

        public bool Advanced { get; set; }

        public bool Hidden { get; set; }

        /// <summary>rclone's name for the kind of value: string, bool, int, SizeSuffix...</summary>
        public string Type { get; set; } = string.Empty;

        public string DefaultText { get; set; } = string.Empty;

        /// <summary>Suggested values, with rclone's explanation of each.</summary>
        public List<KeyValuePair<string, string>> Examples { get; set; } = new List<KeyValuePair<string, string>>();

        /// <summary>True when only the suggested values are allowed.</summary>
        public bool Exclusive { get; set; }
    }

    /// <summary>
    /// A run that stopped where the settings said it should: at the amount of data or the length
    /// of time one run may take. What it did is done, and the next run carries on from there.
    /// </summary>
    public sealed class RunLimitReachedException : System.Exception
    {
        public RunLimitReachedException(bool byTime, string log)
            : base(byTime ? "Stopped at the time limit set for a run." : "Stopped at the data limit set for a run.")
        {
            ByTime = byTime;
            Log = log ?? string.Empty;
        }

        /// <summary>True for the time limit, false for the data limit.</summary>
        public bool ByTime { get; }

        /// <summary>What rclone said up to the moment it stopped.</summary>
        public string Log { get; }
    }
}
