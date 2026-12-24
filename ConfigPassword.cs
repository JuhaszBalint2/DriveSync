using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using Serilog;

namespace DriveSync.WPF.Services
{
    /// <summary>Whether rclone's settings file is protected by a password, and whether it can be read.</summary>
    public enum ConfigProtection
    {
        /// <summary>Not known: rclone could not be asked.</summary>
        Unknown,

        /// <summary>Stored as plain text, as rclone keeps it by default.</summary>
        NotProtected,

        /// <summary>Protected, and this application holds the password.</summary>
        Protected,

        /// <summary>Protected, but this application does not hold the right password.</summary>
        Locked
    }

    /// <summary>
    /// Protects rclone's settings file, which holds the sign in of every storage location, with
    /// a password.
    ///
    /// rclone encrypts the file itself. The password has to reach every rclone this application
    /// starts, scheduled runs included, which happen with nobody there to type it, so it is kept
    /// for this Windows user alone with Windows' own data protection and handed to rclone in
    /// its environment. A copy of the settings file taken off this computer, or read by another
    /// account, is of no use without it.
    ///
    /// Changing the protection is done so that no mistake can leave the user locked out: the
    /// file is copied first, the new password is proved by actually reading the file with it,
    /// and the copy is put back if that fails.
    /// </summary>
    public static class ConfigPassword
    {
        private static string StoredPasswordFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "config-password.bin");

        // Mixed into the protection so the stored bytes mean nothing to any other program that
        // also uses Windows' data protection for this user.
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DriveSync rclone configuration password");

        /// <summary>
        /// Readies this process for rclone: the stored password, if there is one, goes into the
        /// environment every rclone started from here inherits. And rclone is told never to ask
        /// for a password on its own; with no window of its own to ask in, it would wait for an
        /// answer that cannot come.
        /// </summary>
        public static void ApplyToProcess()
        {
            Environment.SetEnvironmentVariable("RCLONE_ASK_PASSWORD", "false");

            var stored = ReadStored();
            Environment.SetEnvironmentVariable("RCLONE_CONFIG_PASS", string.IsNullOrEmpty(stored) ? null : stored);
        }

        public static bool HasStoredPassword => File.Exists(StoredPasswordFile);

        private static string? ReadStored()
        {
            try
            {
                if (!File.Exists(StoredPasswordFile))
                {
                    return null;
                }

                var plain = ProtectedData.Unprotect(
                    File.ReadAllBytes(StoredPasswordFile), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception ex)
            {
                // Written by another Windows account, or damaged. Treated as none; the status
                // then shows the settings as locked and the password is asked for again.
                Log.Warning(ex, "The stored rclone configuration password could not be read");
                return null;
            }
        }

        private static void Store(string password)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StoredPasswordFile)!);

            var protectedBytes = ProtectedData.Protect(
                Encoding.UTF8.GetBytes(password), Entropy, DataProtectionScope.CurrentUser);

            var temporary = StoredPasswordFile + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            File.WriteAllBytes(temporary, protectedBytes);
            File.Move(temporary, StoredPasswordFile, overwrite: true);
        }

        private static void Forget()
        {
            try
            {
                File.Delete(StoredPasswordFile);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not delete the stored rclone configuration password");
            }
        }

        /// <summary>
        /// Whether the settings are protected, asked of rclone. Its check answers 0 for a file
        /// it can read with the password it was given, 2 for one that is not protected at all,
        /// and 1 when it cannot read it; that was checked against rclone 1.70.3 and 1.75.1.
        /// </summary>
        public static async Task<ConfigProtection> StatusAsync()
        {
            var result = await RunAsync(new[] { "config", "encryption", "check" }, null, ReadStored());

            return result.ExitCode switch
            {
                0 => ConfigProtection.Protected,
                2 => ConfigProtection.NotProtected,
                1 => ConfigProtection.Locked,
                _ => ConfigProtection.Unknown
            };
        }

        /// <summary>
        /// Protects the settings with a password, or changes the one protecting them. Returns
        /// null when done, or why not.
        /// </summary>
        public static async Task<string?> SetAsync(string password)
        {
            if (string.IsNullOrEmpty(password))
            {
                return Localization.LocalizationManager.Instance["ConfigPasswordEmpty"];
            }

            if (password.Contains('\n') || password.Contains('\r'))
            {
                return Localization.LocalizationManager.Instance["ConfigPasswordOneLine"];
            }

            var file = await ConfigFileAsync();
            if (file == null || !File.Exists(file))
            {
                return Localization.LocalizationManager.Instance["ConfigFileNotFound"];
            }

            var backup = BackupNameFor(file);
            File.Copy(file, backup, overwrite: true);
            var safe = true;

            try
            {
                // rclone asks for the new password twice, the way it would at a keyboard; the
                // one it has now, if any, it takes from the environment.
                var set = await RunAsync(
                    new[] { "config", "encryption", "set" },
                    new[]
                    {
                        ("Enter NEW configuration password", password),
                        ("Confirm NEW configuration password", password)
                    },
                    ReadStored());

                // Proved by reading the file with it, not taken on trust.
                var proof = await RunAsync(new[] { "config", "encryption", "check" }, null, password);

                if (set.ExitCode != 0 || proof.ExitCode != 0)
                {
                    safe = PutBack(backup, file);
                    Log.Warning("Protecting the rclone configuration failed and was undone: {Output}", set.Output);
                    return RcloneService.MostTellingLine(set.Output);
                }

                Store(password);
                ApplyToProcess();
                return null;
            }
            catch (Exception ex)
            {
                safe = PutBack(backup, file);
                Log.Error(ex, "Protecting the rclone configuration failed and was undone");
                return ex.Message;
            }
            finally
            {
                // The copy may be the unprotected file, which is what is being got rid of. Kept
                // only if it could not be put back, when it is the one good copy there is.
                LetGoOfBackup(backup, safe);
            }
        }

        /// <summary>
        /// A name for the copy taken before the settings file is changed, never one already used.
        /// It used to be the same every time, written over: a copy kept because an earlier change
        /// could not be undone, the one good copy there was, went with the next attempt.
        /// </summary>
        private static string BackupNameFor(string file)
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
            var name = file + ".drivesync-backup-" + stamp;
            for (var n = 2; File.Exists(name); n++)
            {
                name = file + ".drivesync-backup-" + stamp + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return name;
        }
        /// <summary>Puts the copy back over the settings file. False if that failed.</summary>
        private static bool PutBack(string backup, string file)
        {
            try
            {
                File.Copy(backup, file, overwrite: true);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Could not put the rclone configuration back from {Backup}", backup);
                return false;
            }
        }

        private static void LetGoOfBackup(string backup, bool safe)
        {
            if (safe)
            {
                TryDelete(backup);
            }
            else
            {
                Log.Error("The rclone configuration could not be restored; its copy is kept at {Backup}", backup);
            }
        }

        /// <summary>Takes the password off the settings. Returns null when done, or why not.</summary>
        public static async Task<string?> RemoveAsync()
        {
            var file = await ConfigFileAsync();
            if (file == null || !File.Exists(file))
            {
                return Localization.LocalizationManager.Instance["ConfigFileNotFound"];
            }

            var backup = BackupNameFor(file);
            File.Copy(file, backup, overwrite: true);
            var safe = true;

            try
            {
                var removed = await RunAsync(new[] { "config", "encryption", "remove" }, null, ReadStored());
                var proof = await RunAsync(new[] { "config", "encryption", "check" }, null, null);

                // 2 is rclone saying the file is not protected, which is what was wanted.
                if (removed.ExitCode != 0 || proof.ExitCode != 2)
                {
                    safe = PutBack(backup, file);
                    Log.Warning("Removing the rclone configuration password failed and was undone: {Output}", removed.Output);
                    return RcloneService.MostTellingLine(removed.Output);
                }

                Forget();
                ApplyToProcess();
                return null;
            }
            catch (Exception ex)
            {
                safe = PutBack(backup, file);
                Log.Error(ex, "Removing the rclone configuration password failed and was undone");
                return ex.Message;
            }
            finally
            {
                LetGoOfBackup(backup, safe);
            }
        }

        /// <summary>
        /// Takes a password the user typed for settings this application cannot read, and keeps
        /// it if it opens them. True when it did.
        /// </summary>
        public static async Task<bool> UnlockAsync(string password)
        {
            if (string.IsNullOrEmpty(password))
            {
                return false;
            }

            var proof = await RunAsync(new[] { "config", "encryption", "check" }, null, password);
            if (proof.ExitCode != 0)
            {
                return false;
            }

            Store(password);
            ApplyToProcess();
            return true;
        }

        /// <summary>
        /// Adds locations, written the way rclone writes them in its settings file, to the
        /// settings, which keep their password if they have one. Returns null when done, or why
        /// not; on any failure the settings are put back exactly as they were.
        ///
        /// Written into the file rather than created through rclone, because creating a location
        /// through rclone runs its whole setup, and for several providers that means asking the
        /// provider questions with the account, which is not wanted while moving a finished one.
        /// A protected file is taken out of its protection for the moment it takes, with the
        /// password this application holds, and protected again with the same one.
        /// </summary>
        public static async Task<string?> AddSectionsAsync(string sections)
        {
            var status = await StatusAsync();

            if (status == ConfigProtection.Locked)
            {
                return Localization.LocalizationManager.Instance["ImportConfigLocked"];
            }

            if (status == ConfigProtection.Unknown)
            {
                return Localization.LocalizationManager.Instance["ConfigFileNotFound"];
            }

            var file = await ConfigFileAsync();
            if (string.IsNullOrEmpty(file))
            {
                return Localization.LocalizationManager.Instance["ConfigFileNotFound"];
            }

            var existed = File.Exists(file);
            var backup = BackupNameFor(file);
            var password = status == ConfigProtection.Protected ? ReadStored() : null;
            var safe = true;

            if (existed)
            {
                File.Copy(file, backup, overwrite: true);
            }

            try
            {
                if (status == ConfigProtection.Protected)
                {
                    var removed = await RunAsync(new[] { "config", "encryption", "remove" }, null, password);
                    var plain = await RunAsync(new[] { "config", "encryption", "check" }, null, null);

                    if (removed.ExitCode != 0 || plain.ExitCode != 2)
                    {
                        safe = !existed || PutBack(backup, file);
                        return RcloneService.MostTellingLine(removed.Output);
                    }
                }

                Directory.CreateDirectory(Path.GetDirectoryName(file)!);

                var current = File.Exists(file) ? File.ReadAllText(file) : string.Empty;
                var joined = current.TrimEnd() + (current.Trim().Length > 0 ? "\n\n" : string.Empty) + sections.Trim() + "\n";
                File.WriteAllText(file, joined, new UTF8Encoding(false));

                if (status == ConfigProtection.Protected && !string.IsNullOrEmpty(password))
                {
                    var set = await RunAsync(
                        new[] { "config", "encryption", "set" },
                        new[]
                        {
                            ("Enter NEW configuration password", password),
                            ("Confirm NEW configuration password", password)
                        },
                        null);

                    var proof = await RunAsync(new[] { "config", "encryption", "check" }, null, password);

                    if (set.ExitCode != 0 || proof.ExitCode != 0)
                    {
                        safe = !existed || PutBack(backup, file);
                        return RcloneService.MostTellingLine(set.Output);
                    }
                }

                return null;
            }
            catch (Exception ex)
            {
                safe = !existed || PutBack(backup, file);
                Log.Error(ex, "Adding locations to the rclone configuration failed and was undone");
                return ex.Message;
            }
            finally
            {
                if (existed)
                {
                    LetGoOfBackup(backup, safe);
                }
            }
        }

        /// <summary>Where rclone keeps its settings, as rclone itself reports it.</summary>
        private static async Task<string?> ConfigFileAsync()
        {
            var result = await RunAsync(new[] { "config", "file" }, null, null);

            return result.Output
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .LastOrDefault(l => l.EndsWith(".conf", StringComparison.OrdinalIgnoreCase) || File.Exists(l));
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not delete {Path}", path);
            }
        }

        private sealed class RunResult
        {
            public int ExitCode { get; set; } = -1;

            public string Output { get; set; } = string.Empty;
        }

        /// <summary>
        /// Runs rclone with the password it should use given in its environment, not left to
        /// whatever this process holds.
        ///
        /// Where rclone asks for something, each answer is typed only once its question has
        /// appeared, the way a person at a keyboard would. Handing it everything at once does not
        /// work with every version: rclone 1.70.3 reads all of it while taking the first answer,
        /// then finds nothing left for the second and fails, which was checked.
        /// </summary>
        /// <param name="answers">Each question, by a piece of its wording, with the line to answer it.</param>
        private static async Task<RunResult> RunAsync(
            IEnumerable<string> arguments,
            IReadOnlyList<(string Question, string Answer)>? answers,
            string? password)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = AppSettings.ResolveRcloneExecutable(),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,

                    // Without a byte order mark, which would otherwise become part of the
                    // first answer, and so of the password.
                    StandardInputEncoding = new UTF8Encoding(false)
                };

                foreach (var argument in arguments)
                {
                    startInfo.ArgumentList.Add(argument);
                }

                startInfo.Environment["RCLONE_ASK_PASSWORD"] = "false";

                if (string.IsNullOrEmpty(password))
                {
                    startInfo.Environment.Remove("RCLONE_CONFIG_PASS");
                }
                else
                {
                    startInfo.Environment["RCLONE_CONFIG_PASS"] = password;
                }

                var said = new StringBuilder();

                using var process = new Process { StartInfo = startInfo };
                process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (said) said.AppendLine(e.Data); };
                process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (said) said.AppendLine(e.Data); };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                string SaidSoFar()
                {
                    lock (said)
                    {
                        return said.ToString();
                    }
                }

                foreach (var (question, answer) in answers ?? Array.Empty<(string, string)>())
                {
                    var asked = DateTime.UtcNow + TimeSpan.FromSeconds(20);

                    while (!process.HasExited &&
                           DateTime.UtcNow < asked &&
                           SaidSoFar().IndexOf(question, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        await Task.Delay(50);
                    }

                    if (process.HasExited || SaidSoFar().IndexOf(question, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        // Not asked as expected: answering anyway could hand the password to a
                        // different question. Nothing more is typed, and the run ends below.
                        break;
                    }

                    await process.StandardInput.WriteAsync(answer + "\n");
                    await process.StandardInput.FlushAsync();
                }

                process.StandardInput.Close();

                using var limit = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(60));
                try
                {
                    await process.WaitForExitAsync(limit.Token);
                }
                catch (OperationCanceledException)
                {
                    process.Kill(entireProcessTree: true);
                    return new RunResult { ExitCode = -1, Output = SaidSoFar() };
                }

                return new RunResult
                {
                    ExitCode = process.ExitCode,
                    Output = SaidSoFar()
                };
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not run rclone {Arguments}", CommandLog.Of(arguments));
                return new RunResult { ExitCode = -1, Output = ex.Message };
            }
        }
    }
}
