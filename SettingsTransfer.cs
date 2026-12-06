using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using Serilog;
using TaskSched = Microsoft.Win32.TaskScheduler;

namespace DriveSync.WPF.Services
{
    /// <summary>What an import brought in, and what it left alone because it was already here.</summary>
    public sealed class ImportOutcome
    {
        public bool SettingsReplaced { get; set; }
        public List<string> LocationsAdded { get; } = new List<string>();
        public List<string> LocationsKept { get; } = new List<string>();
        public int JobsAdded { get; set; }
        public List<string> SchedulesAdded { get; } = new List<string>();
        public List<string> SchedulesKept { get; } = new List<string>();
        public List<string> Problems { get; } = new List<string>();

        /// <summary>The language the other computer used, to switch to once the import is done.</summary>
        public Localization.AppLanguage? Language { get; set; }
    }

    /// <summary>
    /// Moves DriveSync to another computer: its settings, the saved jobs, the storage accounts
    /// with their sign ins, and the schedules, in one file.
    ///
    /// The file holds what it takes to reach every account without signing in again, so it is
    /// never written in the clear: it is encrypted with a password the user chooses, with
    /// AES-GCM and a key drawn from that password slowly enough that guessing it is expensive.
    /// Without the password the file is of no use to anyone, and a wrong password is told
    /// apart from a damaged file.
    /// </summary>
    public static class SettingsTransfer
    {
        public const string FileExtension = ".drivesync";

        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("DSXFER1\0");
        private const int SaltLength = 16;
        private const int NonceLength = 12;
        private const int TagLength = 16;
        private const int KeyIterations = 600_000;

        private sealed class Bundle
        {
            public int Version { get; set; } = 1;
            public DateTime CreatedUtc { get; set; }
            public string? Settings { get; set; }
            public string? Jobs { get; set; }
            public string? RcloneConfig { get; set; }
            public List<ScheduleEntry> Schedules { get; set; } = new List<ScheduleEntry>();

            /// <summary>The language of the application, which it keeps apart from its other settings.</summary>
            public string? Language { get; set; }
        }

        private sealed class ScheduleEntry
        {
            public string Name { get; set; } = string.Empty;
            public string Xml { get; set; } = string.Empty;
        }

        // ------------------------------------------------------------------ writing

        /// <summary>
        /// Writes everything to the file, encrypted with the password. Returns null when done,
        /// or why not.
        /// </summary>
        public static async Task<string?> ExportAsync(string path, string password)
        {
            try
            {
                var bundle = new Bundle
                {
                    CreatedUtc = DateTime.UtcNow,
                    Language = Localization.LocalizationManager.Instance.CurrentLanguage.ToString()
                };

                if (File.Exists(AppSettings.SettingsFilePath))
                {
                    bundle.Settings = File.ReadAllText(AppSettings.SettingsFilePath);
                }

                if (File.Exists(SavedJobStore.FilePath))
                {
                    bundle.Jobs = File.ReadAllText(SavedJobStore.FilePath);
                }

                // As rclone reads it, which is in the clear even when the file on disk is
                // protected by a password: the new computer may well not use the same one.
                var (exitCode, config, errors) = await RunRcloneAsync("config", "show");
                if (exitCode != 0)
                {
                    return RcloneService.MostTellingLine(errors);
                }

                bundle.RcloneConfig = config;

                using (var service = new TaskSched.TaskService())
                {
                    foreach (var task in service.RootFolder.AllTasks
                                 .Where(t => t.Name.StartsWith("DriveSync_", StringComparison.OrdinalIgnoreCase)))
                    {
                        try
                        {
                            // Sync schedules only: another task sharing the name belongs to this
                            // computer, and an older version's helper starts a service the new
                            // computer does not have.
                            if (!ScheduledRun.IsSyncSchedule(task))
                            {
                                continue;
                            }

                            bundle.Schedules.Add(new ScheduleEntry { Name = task.Name, Xml = task.Definition.XmlText });
                        }
                        catch (Exception ex)
                        {
                            Log.Warning(ex, "Could not include the schedule {Task}", task.Name);
                        }
                    }
                }

                var plain = JsonSerializer.SerializeToUtf8Bytes(bundle);
                var sealedBytes = Seal(plain, password);

                var temporary = path + ".tmp";
                await File.WriteAllBytesAsync(temporary, sealedBytes);
                File.Move(temporary, path, overwrite: true);

                Log.Information("Exported settings, {Jobs} jobs and {Schedules} schedules to {Path}",
                    bundle.Jobs == null ? 0 : 1, bundle.Schedules.Count, path);
                return null;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Could not export to {Path}", path);
                return ex.Message;
            }
        }

        public static byte[] Seal(byte[] plain, string password)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltLength);
            var nonce = RandomNumberGenerator.GetBytes(NonceLength);
            var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, KeyIterations, HashAlgorithmName.SHA256, 32);

            var cipher = new byte[plain.Length];
            var tag = new byte[TagLength];

            using (var aes = new AesGcm(key, TagLength))
            {
                aes.Encrypt(nonce, plain, cipher, tag, Magic);
            }

            CryptographicOperations.ZeroMemory(key);

            return Magic.Concat(salt).Concat(nonce).Concat(tag).Concat(cipher).ToArray();
        }

        /// <summary>The contents, or null for a wrong password. Throws for a file that is not one of these.</summary>
        public static byte[]? Open(byte[] file, string password)
        {
            var header = Magic.Length + SaltLength + NonceLength + TagLength;

            if (file.Length < header || !file.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            {
                throw new InvalidDataException(Localization.LocalizationManager.Instance["ImportNotOurFile"]);
            }

            var salt = file.AsSpan(Magic.Length, SaltLength).ToArray();
            var nonce = file.AsSpan(Magic.Length + SaltLength, NonceLength).ToArray();
            var tag = file.AsSpan(Magic.Length + SaltLength + NonceLength, TagLength).ToArray();
            var cipher = file.AsSpan(header).ToArray();

            var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, KeyIterations, HashAlgorithmName.SHA256, 32);
            var plain = new byte[cipher.Length];

            try
            {
                using var aes = new AesGcm(key, TagLength);
                aes.Decrypt(nonce, cipher, tag, plain, Magic);
                return plain;
            }
            catch (AuthenticationTagMismatchException)
            {
                return null;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }

        // ------------------------------------------------------------------ reading

        /// <summary>True when the password opens the file; false when it does not. Throws for a file that is not one of these.</summary>
        public static bool PasswordOpens(string path, string password) => Open(File.ReadAllBytes(path), password) != null;

        /// <summary>
        /// Brings everything in the file onto this computer. Locations and schedules already
        /// here by the same name are left as they are; the settings are replaced; saved jobs are
        /// added beside the ones here.
        /// </summary>
        public static async Task<ImportOutcome> ImportAsync(string path, string password, IReadOnlyCollection<string> existingRemotes)
        {
            var outcome = new ImportOutcome();

            var plain = Open(await File.ReadAllBytesAsync(path), password)
                        ?? throw new InvalidDataException(Localization.LocalizationManager.Instance["ImportWrongPassword"]);

            var bundle = JsonSerializer.Deserialize<Bundle>(plain)
                         ?? throw new InvalidDataException(Localization.LocalizationManager.Instance["ImportNotOurFile"]);

            // Storage accounts first: the jobs and schedules that follow are about them.
            if (!string.IsNullOrWhiteSpace(bundle.RcloneConfig))
            {
                var toAdd = new StringBuilder();

                foreach (var (name, text) in Sections(bundle.RcloneConfig))
                {
                    if (existingRemotes.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        outcome.LocationsKept.Add(name);
                    }
                    else
                    {
                        outcome.LocationsAdded.Add(name);
                        toAdd.AppendLine(text.TrimEnd()).AppendLine();
                    }
                }

                if (toAdd.Length > 0)
                {
                    var problem = await ConfigPassword.AddSectionsAsync(toAdd.ToString());
                    if (problem != null)
                    {
                        outcome.Problems.Add(problem);
                        outcome.LocationsAdded.Clear();
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(bundle.Settings))
            {
                try
                {
                    ImportSettings(bundle.Settings);
                    outcome.SettingsReplaced = true;

                    if (Enum.TryParse<Localization.AppLanguage>(bundle.Language, out var language))
                    {
                        outcome.Language = language;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Could not bring the settings over");
                    outcome.Problems.Add(ex.Message);
                }
            }

            if (!string.IsNullOrWhiteSpace(bundle.Jobs))
            {
                try
                {
                    var here = SavedJobStore.Load();
                    var incoming = JsonSerializer.Deserialize<List<SavedJob>>(bundle.Jobs) ?? new List<SavedJob>();

                    foreach (var job in incoming.Where(j => j != null && !here.Any(h => h.Id == j.Id ||
                                 h.Matches(j.SourceRemote, j.SourcePath, j.TargetRemote, j.TargetPath, j.Type))))
                    {
                        // Run times belong to the other computer.
                        job.LastRunUtc = null;
                        job.LastRunSucceeded = null;
                        here.Add(job);
                        outcome.JobsAdded++;
                    }

                    SavedJobStore.Save(here);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Could not bring the saved jobs over");
                    outcome.Problems.Add(ex.Message);
                }
            }

            ImportSchedules(bundle.Schedules, outcome);
            return outcome;
        }

        /// <summary>
        /// The other computer's settings, less what only made sense there: an rclone program at
        /// a path that does not exist here, and which pairs had had their first two way sync,
        /// since the record rclone keeps of those stayed behind on the other computer.
        /// </summary>
        private static void ImportSettings(string json)
        {
            var incoming = JsonSerializer.Deserialize<AppSettings>(json) ?? throw new InvalidDataException("settings");

            if (!string.IsNullOrWhiteSpace(incoming.RcloneExecutablePath) &&
                Path.IsPathRooted(incoming.RcloneExecutablePath) &&
                !File.Exists(incoming.RcloneExecutablePath))
            {
                incoming.RcloneExecutablePath = AppSettings.Load().RcloneExecutablePath;
            }

            incoming.TwoWayBaselines = new List<string>();
            incoming.LastScheduledCheckUtc = DateTime.UtcNow;
            incoming.LastStaleNoticeUtc = DateTime.MinValue;
            incoming.Save();
        }

        /// <summary>The locations in rclone's settings text, each with its own lines.</summary>
        public static IEnumerable<(string Name, string Text)> Sections(string config)
        {
            string? name = null;
            var text = new StringBuilder();

            foreach (var raw in config.Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.TrimEnd();
                var header = Regex.Match(line, @"^\[(.+)\]$");

                if (header.Success)
                {
                    if (name != null)
                    {
                        yield return (name, text.ToString());
                    }

                    name = header.Groups[1].Value;
                    text.Clear();
                    text.Append(line).Append('\n');
                    continue;
                }

                // Comments and anything before the first location are not part of one.
                if (name == null || line.StartsWith(";", StringComparison.Ordinal) || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                if (line.Length > 0)
                {
                    text.Append(line).Append('\n');
                }
            }

            if (name != null)
            {
                yield return (name, text.ToString());
            }
        }

        /// <summary>
        /// The schedules, made again for this computer: started by this copy of DriveSync, run
        /// under this Windows account, and with any sign in trigger for this account. One with a
        /// name already used here is left as it is.
        /// </summary>
        private static void ImportSchedules(List<ScheduleEntry> schedules, ImportOutcome outcome)
        {
            if (schedules.Count == 0)
            {
                return;
            }

            using var service = new TaskSched.TaskService();
            var account = WindowsIdentity.GetCurrent().Name;

            foreach (var schedule in schedules)
            {
                if (string.IsNullOrWhiteSpace(schedule.Name) ||
                    !schedule.Name.StartsWith("DriveSync_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    if (service.GetTask(schedule.Name) != null)
                    {
                        outcome.SchedulesKept.Add(schedule.Name);
                        continue;
                    }

                    var definition = service.NewTask();
                    definition.XmlText = schedule.Xml;

                    // Started here by this application, which reads what to sync from the form
                    // kept with the schedule. One made by a version that kept no such form could
                    // only be guessed at, and is better made again.
                    if (ScheduledRun.ReadSettings(definition.Data) == null)
                    {
                        outcome.Problems.Add(schedule.Name + ": " + Localization.LocalizationManager.Instance["TransferScheduleTooOld"]);
                        continue;
                    }

                    definition.Principal.UserId = account;
                    definition.Principal.LogonType = TaskSched.TaskLogonType.InteractiveToken;
                    definition.Principal.RunLevel = TaskSched.TaskRunLevel.Highest;

                    foreach (var trigger in definition.Triggers.OfType<TaskSched.LogonTrigger>())
                    {
                        trigger.UserId = account;
                    }

                    definition.Actions.Clear();
                    definition.Actions.Add(ScheduledRun.ActionFor(schedule.Name));

                    Directory.CreateDirectory(Path.GetDirectoryName(ScheduledTaskMigration.ScheduledLogPath(schedule.Name))!);

                    service.RootFolder.RegisterTaskDefinition(
                        schedule.Name,
                        definition,
                        TaskSched.TaskCreation.Create,
                        null,
                        null,
                        TaskSched.TaskLogonType.InteractiveToken);

                    outcome.SchedulesAdded.Add(schedule.Name);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Could not make the schedule {Task} on this computer", schedule.Name);
                    outcome.Problems.Add(schedule.Name + ": " + ex.Message.Split('\n')[0].Trim());
                }
            }
        }

        /// <summary>rclone's standard output kept apart from what it says on its error stream.</summary>
        private static async Task<(int ExitCode, string Output, string Errors)> RunRcloneAsync(params string[] arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = AppSettings.ResolveRcloneExecutable(),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("rclone did not start");

            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            return (process.ExitCode, await output, await errors);
        }
    }
}
