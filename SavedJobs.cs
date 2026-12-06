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

        /// <summary>Why watching is not happening although it was asked for, or empty.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Detail))]
        [property: JsonIgnore]
        private string _watchProblem = string.Empty;

        [JsonIgnore]
        public SyncType Type => Enum.TryParse<SyncType>(Mode, out var type) ? type : SyncType.Backup;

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

                return (JsonSerializer.Deserialize<List<SavedJob>>(File.ReadAllText(FilePath)) ?? new List<SavedJob>())
                    .Where(j => j != null &&
                                !string.IsNullOrWhiteSpace(j.SourceRemote) &&
                                !string.IsNullOrWhiteSpace(j.TargetRemote))
                    .ToList();
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not read the saved jobs");

                // Kept aside rather than overwritten by the next save, so they can be recovered.
                try
                {
                    File.Copy(FilePath, FilePath + ".unreadable", overwrite: true);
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

                var temporary = FilePath + ".tmp";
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
