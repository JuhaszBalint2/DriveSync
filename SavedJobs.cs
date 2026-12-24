using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using Serilog;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// A sync the user has named and kept, so it can be run again with one click instead of
    /// choosing the source, the destination, both folders and the mode every time.
    /// </summary>
    public partial class SavedJob : ObservableObject
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Detail))]
        private string _name = string.Empty;

        public string SourceRemote { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public string TargetRemote { get; set; } = string.Empty;
        public string TargetPath { get; set; } = string.Empty;

        /// <summary>The mode, by its name in <see cref="SyncType"/>.</summary>
        public string Mode { get; set; } = nameof(SyncType.Backup);

        /// <summary>Run with rsync instead of rclone, where rsync can reach both places.</summary>
        public bool UseRsync { get; set; }

        /// <summary>
        /// Each run into a new dated folder: with rsync a whole snapshot, unchanged files as hard
        /// links to the last; with rclone, for a copy, a full copy now and then and the changes in
        /// between.
        /// </summary>
        public bool Snapshots { get; set; }

        /// <summary>
        /// Copies new and changed files over shortly after they change, while DriveSync is
        /// running. Only for a job whose source is a folder on this computer, in a mode that
        /// leaves the source alone.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Detail))]
        private bool _watchForChanges;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Detail))]
        private DateTime? _lastRunUtc;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Detail))]
        private bool? _lastRunSucceeded;

        /// <summary>What happens before and after each run of this job; nothing when empty.</summary>
        public JobHooks Hooks { get; set; } = new JobHooks();

        /// <summary>
        /// Runs the job by itself when the drive with this serial number is connected, while
        /// DriveSync is running. Empty for never. The serial number belongs to the drive, so another
        /// stick that happens to get the same letter does not set it off.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Detail))]
        private string _runOnDriveSerial = string.Empty;

        /// <summary>The drive's name and letter as they were when this was set, to show.</summary>
        public string RunOnDriveLabel { get; set; } = string.Empty;

        /// <summary>Why watching is not happening although it was asked for, or empty.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Detail))]
        [property: JsonIgnore]
        private string _watchProblem = string.Empty;

        [JsonIgnore]
        public SyncType Type => Enum.TryParse<SyncType>(Mode, out var type) ? type : SyncType.Backup;

        /// <summary>
        /// Whether a scheduled check of this job means anything: a move empties its source, so
        /// there is nothing left there to check the destination against.
        /// </summary>
        // A job kept in dated folders has no one folder at the destination that should match the
        // source, so a check would report everything as different.
        [JsonIgnore]
        public bool CanBeChecked => Type != SyncType.Move && !Snapshots;

        /// <summary>Where it copies from and to, as a person reads it: "OneDrive › Photos  →  Backup".</summary>
        [JsonIgnore]
        public string ShortRoute => Short(SourceRemote, SourcePath) + "  \u2192  " + Short(TargetRemote, TargetPath);

        private static string Short(string remote, string path)
        {
            var last = (path ?? string.Empty).Trim('/').Split('/').LastOrDefault(p => p.Length > 0);
            return string.IsNullOrEmpty(last) ? remote : remote + " \u203A " + last;
        }

        /// <summary>Only modes that never change the source can follow it as it changes.</summary>
        [JsonIgnore]
        public bool ModeCanWatch => Type == SyncType.Backup || Type == SyncType.Mirror;

        [JsonIgnore]
        public string Route =>
            $"{SourceRemote}:{SourcePath.TrimStart('/')} → {TargetRemote}:{TargetPath.TrimStart('/')}";

        /// <summary>What the job does and how it last went, in one short line under its name.</summary>
        [JsonIgnore]
        public string Detail
        {
            get
            {
                var parts = new List<string> { ModeLabel(Type) };

                if (WatchForChanges)
                {
                    parts.Add(string.IsNullOrEmpty(WatchProblem)
                        ? LocalizationManager.Instance["JobWatching"]
                        : WatchProblem);
                }

                if (!string.IsNullOrEmpty(RunOnDriveSerial))
                {
                    parts.Add(string.Format(LocalizationManager.Instance["JobRunsOnDrive"], RunOnDriveLabel));
                }

                if (LastRunUtc is DateTime last)
                {
                    parts.Add(string.Format(
                        LocalizationManager.Instance[LastRunSucceeded == false ? "JobLastRunFailed" : "JobLastRun"],
                        last.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)));
                }

                return string.Join(" · ", parts);
            }
        }

        public static string ModeLabel(SyncType type) => LocalizationManager.Instance[type switch
        {
            SyncType.Mirror => "SyncModeOption1",
            SyncType.Move => "SyncModeOption3",
            SyncType.TwoWay => "SyncModeOption4",
            _ => "SyncModeOption2"
        }];

        public bool Matches(string sourceRemote, string sourcePath, string targetRemote, string targetPath, SyncType type) =>
            string.Equals(SourceRemote, sourceRemote, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(SourcePath.Trim('/'), (sourcePath ?? string.Empty).Trim('/'), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(TargetRemote, targetRemote, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(TargetPath.Trim('/'), (targetPath ?? string.Empty).Trim('/'), StringComparison.OrdinalIgnoreCase) &&
            Type == type;

        /// <summary>Shown again after the language changes.</summary>
        public void RefreshText() => OnPropertyChanged(nameof(Detail));
    }

    /// <summary>The saved jobs, kept in a file of their own beside the settings.</summary>
    public static class SavedJobStore
    {
        public static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "jobs.json");

        public static List<SavedJob> Load()
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    return new List<SavedJob>();
                }

                var jobs = (JsonSerializer.Deserialize<List<SavedJob>>(File.ReadAllText(FilePath)) ?? new List<SavedJob>())
                    .Where(j => j != null &&
                                !string.IsNullOrWhiteSpace(j.SourceRemote) &&
                                !string.IsNullOrWhiteSpace(j.TargetRemote))
                    .ToList();

                // Saved by a version without them.
                foreach (var job in jobs)
                {
                    job.Hooks = (job.Hooks ?? new JobHooks()).Cleaned();
                    job.RunOnDriveSerial ??= string.Empty;
                    job.RunOnDriveLabel ??= string.Empty;
                }

                return jobs;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not read the saved jobs");

                // Kept aside rather than overwritten by the next save, so they can be recovered.
                try
                {
                    // Under a name of its own each time, so a later failure cannot write over the
                    // copy of an earlier one.
                    File.Copy(
                        FilePath,
                        FilePath + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture),
                        overwrite: false);
                }
                catch
                {
                    // Nothing more to be done.
                }

                return new List<SavedJob>();
            }
        }

        public static void Save(IEnumerable<SavedJob> jobs)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

                var temporary = FilePath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(jobs.ToList(), new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporary, FilePath, overwrite: true);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not save the jobs");
            }
        }
    }
}
