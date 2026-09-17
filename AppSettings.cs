using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace DriveSync.WPF
{
    public class AppSettings
    {
        private const string SettingsFileName = "appsettings.json";

        /// <summary>
        /// Settings live with the app's other user data. They used to be written next to the
        /// executable, which is not writable under Program Files, so saving threw and the
        /// user's choices were lost on restart.
        /// </summary>
        private static readonly string SettingsFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            SettingsFileName);

        /// <summary>The previous location, still read once so existing settings carry over.</summary>
        private static readonly string LegacySettingsFile = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, SettingsFileName);

        // Application Configuration
        public string RcloneExecutablePath { get; set; } = "rclone";
        public string DefaultSyncMode { get; set; } = "Mirror";
        // Start when the user signs in to Windows; carried out by a sign in task, since the
        // application asks for administrator rights and Windows will not start such a
        // program from its ordinary startup list.
        public bool LaunchAtStartup { get; set; } = false;
        public bool MinimizeToTray { get; set; } = false;

        /// <summary>Whether sync outcomes are announced as Windows toast notifications.</summary>
        public bool ShowNotifications { get; set; } = true;

        /// <summary>
        /// Watermark for scheduled run reporting. Runs older than this have already been
        /// announced, so the same failure is not repeated on every launch.
        /// </summary>
        public DateTime LastScheduledCheckUtc { get; set; } = DateTime.MinValue;

        // Interface Configuration
        public string Theme { get; set; } = "Light";
        public bool UseSystemTheme { get; set; } = true;
        public string Language { get; set; } = "English";

        // Sync Behavior Settings
        public bool DeleteEmptyDirs { get; set; } = false;
        public bool IgnoreExisting { get; set; } = false;
        // Off by default on purpose. This asks rclone to decide whether a file changed
        // from its size alone, which is weaker than its usual size-and-time comparison and
        // can miss an edit that leaves the size unchanged.
        public bool CompareSize { get; set; } = false;
        public string[] ExcludedPaths { get; set; } = Array.Empty<string>();

        // Ready made exclusions, so the common cases need no pattern typed by hand: the
        // files Windows and macOS scatter through folders, and the temporary and lock files
        // programs leave while a document is open.
        public bool ExcludeSystemFiles { get; set; } = true;
        public bool ExcludeTemporaryFiles { get; set; } = true;

        // Files larger than this are left out. 0 means no limit.
        public int MaxFileSizeMb { get; set; } = 0;
        public string[] IncludedPaths { get; set; } = Array.Empty<string>();

        // Transfer Security Settings
        // How many files a mirror may remove before it stops instead. Without a cap, a
        // source that fails to mount reads as empty and the mirror faithfully empties the
        // destination to match. 0 means no limit, which is rclone's own behaviour.
        public int MaxDeleteLimit { get; set; } = 100;

        // Move whatever a sync would have overwritten or deleted into a dated folder
        // instead, so a mirror can be undone.
        public bool BackupReplacedFiles { get; set; } = false;

        // How many days kept files are held before they are removed to make room. Every
        // sync that keeps files makes a folder of its own, and on a cloud account those
        // folders count against the same quota as everything else. 0 keeps them for ever.
        public int KeepReplacedDays { get; set; } = 30;

        // Pairs of places that have had their first two way sync, so a schedule may carry on
        // from there. The first run needs the user's answer; later ones do not.
        public List<string> TwoWayBaselines { get; set; } = new List<string>();

        /// <summary>How a pair of places is written in <see cref="TwoWayBaselines"/>.</summary>
        public static string TwoWayPair(string sourceRemote, string sourcePath, string targetRemote, string targetPath) =>
            $"{sourceRemote}:{(sourcePath ?? string.Empty).Trim('/')}|{targetRemote}:{(targetPath ?? string.Empty).Trim('/')}";

        // Leave a file alone when the copy at the destination is the newer one.
        public bool NeverOverwriteNewer { get; set; } = false;

        // Recognise a file that was only renamed or moved and move it at the far end,
        // rather than uploading the same contents again.
        public bool TrackRenames { get; set; } = false;

        // Tolerance when comparing modification times, in seconds. Network shares often
        // record times a second or two out, which otherwise makes every sync copy files
        // that never changed. 0 leaves rclone's exact comparison alone.
        public int ModifyWindowSeconds { get; set; } = 0;

        public bool Checksum { get; set; } = false;
        public bool IgnoreTimes { get; set; } = false;
        public bool CreateEmptyDirs { get; set; } = true;


        // Rclone-specific Transfer Configuration
        public int MaxTransfers { get; set; } = 4;
        public int CheckerThreads { get; set; } = 8;
        public int BufferSize { get; set; } = 16;
        public bool UseMmap { get; set; } = true;
        public int RetryCount { get; set; } = 3;
        public int ConnectTimeout { get; set; } = 60;
        public bool FastList { get; set; } = true;
        /// <summary>
        /// Off by default to match rclone. Turning it on changes how modification times are
        /// compared, which can force a one-off re-transfer of everything.
        /// </summary>
        public bool UseServerModTime { get; set; } = false;

        public bool NoTraverse { get; set; } = false;


        // Bandwidth Configuration
        public int BandwidthLimit { get; set; } = 0;
        public string CutoffMode { get; set; } = "hard";

        /// <summary>
        /// A timetable of speed limits, in rclone's own notation, for example
        /// "08:00,512k 19:00,off". Empty means the single limit above applies at all times.
        /// </summary>
        public string BandwidthSchedule { get; set; } = string.Empty;

        public string GetEffectiveTheme()
        {
            if (UseSystemTheme)
            {
                return DetectSystemTheme();
            }
            return Theme;
        }

        /// <summary>
        /// The rclone to run: the path from Settings when one is given, otherwise the bare
        /// name for Windows to resolve from the system path.
        ///
        /// Read through here rather than hardcoded in each caller, because the path the user
        /// typed into Settings used to be saved and then ignored by everything that actually
        /// launched rclone.
        /// </summary>
        public static string ResolveRcloneExecutable()
        {
            try
            {
                var configured = Load().RcloneExecutablePath;
                return string.IsNullOrWhiteSpace(configured) ? "rclone" : configured.Trim();
            }
            catch (Exception)
            {
                return "rclone";
            }
        }

        /// <summary>
        /// Keeps a settings file that could not be read, instead of letting the next save
        /// write over it. The defaults returned after a failure are indistinguishable from
        /// a fresh install, so without this a damaged file takes every setting with it and
        /// leaves nothing behind to show what happened.
        /// </summary>
        private static void PreserveUnreadableSettings()
        {
            try
            {
                if (!File.Exists(SettingsFile))
                {
                    return;
                }

                var kept = SettingsFile + ".unreadable";
                File.Copy(SettingsFile, kept, overwrite: true);
                Console.WriteLine($"Kept the unreadable settings file as {kept}");
            }
            catch (Exception)
            {
                // Nothing more can be done here, and the defaults still load.
            }
        }

        public static string DetectSystemTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object appsUseLightTheme = key.GetValue("AppsUseLightTheme");
                        return appsUseLightTheme?.ToString() == "0" ? "Dark" : "Light";
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error detecting system theme: {ex.Message}");
            }
            return "Light";
        }

        public static AppSettings Load()
        {
            try
            {
                var sourceFile = File.Exists(SettingsFile) ? SettingsFile : LegacySettingsFile;

                if (File.Exists(sourceFile))
                {
                    string json = File.ReadAllText(sourceFile);

                    // A file holding literal "null" deserialises to null, which used to throw
                    // and silently reset every setting by way of the catch below.
                    var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();

                    if (settings.UseSystemTheme)
                    {
                        settings.Theme = DetectSystemTheme();
                    }

                    settings.ValidateAndFixSettings();
                    return settings;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading settings: {ex.Message}");
                PreserveUnreadableSettings();
            }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                ValidateAndFixSettings();
                string directory = Path.GetDirectoryName(SettingsFile);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string json = JsonSerializer.Serialize(this, new JsonSerializerOptions
                {
                    WriteIndented = true
                });

                // Written beside the real file and then swapped in, so a reader always
                // sees one whole version. Writing straight over it meant an interrupted
                // save left half a file, which the next start could not read.
                var temporary = SettingsFile + ".tmp";
                File.WriteAllText(temporary, json);

                if (File.Exists(SettingsFile))
                {
                    File.Replace(temporary, SettingsFile, null);
                }
                else
                {
                    File.Move(temporary, SettingsFile);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving settings: {ex.Message}");
                throw;
            }
        }

        private void ValidateAndFixSettings()
        {
            // Transfer settings validation
            MaxTransfers = Math.Max(1, Math.Min(MaxTransfers, 32));
            CheckerThreads = Math.Max(1, Math.Min(CheckerThreads, 64));
            BufferSize = Math.Max(1, Math.Min(BufferSize, 1024));
            RetryCount = Math.Max(0, Math.Min(RetryCount, 100));
            ConnectTimeout = Math.Max(1, Math.Min(ConnectTimeout, 3600));

            MaxDeleteLimit = Math.Max(0, Math.Min(MaxDeleteLimit, 100000));
            ModifyWindowSeconds = Math.Max(0, Math.Min(ModifyWindowSeconds, 60));

            // Bandwidth settings validation
            BandwidthLimit = Math.Max(0, BandwidthLimit);
            CutoffMode = CutoffMode.ToLower() == "soft" ? "soft" : "hard";

            KeepReplacedDays = Math.Clamp(KeepReplacedDays, 0, 3650);
            MaxFileSizeMb = Math.Max(0, MaxFileSizeMb);

            // Array validations
            TwoWayBaselines ??= new List<string>();
            ExcludedPaths ??= Array.Empty<string>();
            IncludedPaths ??= Array.Empty<string>();
        }
    }
}