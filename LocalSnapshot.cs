using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using Microsoft.Extensions.Logging;
using Serilog;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// A Windows snapshot (Volume Shadow Copy) of the drive a sync reads from, so files other
    /// programs hold open can be copied as they stood when the sync began.
    ///
    /// Without it, rclone cannot read a file another program has locked, and the files people
    /// most want backed up are often exactly those: an Outlook mailbox, a database, a virtual
    /// machine's disk. Windows can freeze a moment of the whole drive for a backup to read
    /// from; this takes one, makes it reachable through a folder link, and points rclone at
    /// the same folder inside it.
    ///
    /// Everything about it is optional. Taking a snapshot needs administrator rights, an NTFS
    /// or ReFS drive and the Volume Shadow Copy service; when any of that is missing the sync
    /// simply reads the files in place, as it always did, and the log says why.
    /// </summary>
    public sealed class LocalSnapshot : IAsyncDisposable
    {
        private readonly string _id;
        private readonly string _link;
        private readonly string _volume;

        private LocalSnapshot(string id, string link, string volume)
        {
            _id = id;
            _link = link;
            _volume = volume;
        }

        private static string DataDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync");

        private static string LinksDirectory => Path.Combine(DataDirectory, "Snapshots");

        /// <summary>The snapshots taken and not yet removed, so a run cut short leaves none behind for good.</summary>
        private static string LedgerFile => Path.Combine(DataDirectory, "snapshots.json");

        private static readonly object LedgerGate = new object();

        /// <summary>
        /// Held while the list of snapshots in use is read and written again, across every
        /// DriveSync process: a scheduled run and the window taking a snapshot at the same moment
        /// each wrote back the list as it read it, and one snapshot went unrecorded, never to be
        /// tidied away.
        /// </summary>
        private static IDisposable LedgerLock() => new LedgerHold();

        private sealed class LedgerHold : IDisposable
        {
            private readonly Mutex _gate = SharedNames.Mutex(@"Local\DriveSync.Snapshots");
            private readonly bool _held;

            public LedgerHold()
            {
                Monitor.Enter(LedgerGate);
                try
                {
                    _held = _gate.WaitOne(TimeSpan.FromSeconds(10));
                }
                catch (AbandonedMutexException)
                {
                    _held = true;
                }
            }

            public void Dispose()
            {
                try
                {
                    if (_held)
                    {
                        _gate.ReleaseMutex();
                    }
                }
                finally
                {
                    _gate.Dispose();
                    Monitor.Exit(LedgerGate);
                }
            }
        }

        private sealed class LedgerEntry
        {
            public string Id { get; set; } = string.Empty;
            public string Link { get; set; } = string.Empty;
            public int ProcessId { get; set; }
            public DateTime ProcessStartUtc { get; set; }
        }

        /// <summary>
        /// The snapshot to read a sync's source from, or null when the sync should read the files
        /// in place: the setting is off, the sync would change its source, the source is not a
        /// folder on this computer, or the snapshot could not be taken.
        /// </summary>
        public static async Task<(LocalSnapshot Snapshot, string SourcePath)?> ForSyncAsync(
            IRcloneService rcloneService,
            AppSettings? settings,
            string sourceRemote,
            string sourcePath,
            SyncType syncType,
            Microsoft.Extensions.Logging.ILogger? logger,
            CancellationToken cancellationToken)
        {
            // A snapshot can only be read. Moving files out of it, or a two way sync writing
            // back into it, would fail on every file.
            if (settings == null || !settings.CopyFilesInUse ||
                (syncType != SyncType.Backup && syncType != SyncType.Mirror))
            {
                return null;
            }

            try
            {
                var configs = await rcloneService.GetAllRemoteConfigs(cancellationToken);
                if (!configs.TryGetValue(sourceRemote, out var config) ||
                    !config.TryGetValue("type", out var type) ||
                    !RemoteDefinitions.IsLocalFolder(type, config))
                {
                    return null;
                }

                var folder = LocalPathOf(config["remote"], sourcePath);
                if (folder == null)
                {
                    return null;
                }

                var snapshot = await TryCreateAsync(folder, logger, cancellationToken);
                if (snapshot == null)
                {
                    return null;
                }

                return (snapshot, snapshot.Translate(folder));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not prepare a snapshot of {Remote}; reading the files in place", sourceRemote);
                return null;
            }
        }

        /// <summary>The folder on this computer a path inside a local folder location stands for.</summary>
        public static string? LocalPathOf(string root, string path)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                return null;
            }

            var inside = (path ?? string.Empty).Replace('/', '\\').Trim('\\');

            try
            {
                return Path.GetFullPath(inside.Length == 0 ? root : Path.Combine(root, inside));
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Puts the snapshot's copy of the source in place of the source among a sync's
        /// arguments. Only the source itself is replaced: the destination, the filters and
        /// where replaced files are kept all stay as they are.
        /// </summary>
        public static bool ReplaceSource(List<string> arguments, string sourceRemote, string sourcePath, string snapshotPath)
        {
            var original = $"{sourceRemote}:{sourcePath}";

            // A one way sync's arguments start with the command, the source and the destination.
            if (arguments.Count < 3 || !string.Equals(arguments[1], original, StringComparison.Ordinal))
            {
                return false;
            }

            arguments[1] = snapshotPath;
            return true;
        }

        /// <summary>Where a file of the drive is found inside the snapshot.</summary>
        public string Translate(string localPath)
        {
            var full = Path.GetFullPath(localPath);
            var inside = full.Substring(_volume.Length).TrimStart('\\');
            return inside.Length == 0 ? _link + "\\" : Path.Combine(_link, inside);
        }

        private static bool IsElevated()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        private static async Task<LocalSnapshot?> TryCreateAsync(
            string folder,
            Microsoft.Extensions.Logging.ILogger? logger,
            CancellationToken cancellationToken)
        {
            var volume = Path.GetPathRoot(folder);

            // A drive letter only: a network share or a path Windows cannot snapshot is read in place.
            if (string.IsNullOrEmpty(volume) || volume.Length != 3 || volume[1] != ':')
            {
                logger?.LogInformation("{Folder} is not on a drive of this computer; reading the files in place", folder);
                return null;
            }

            if (!IsElevated())
            {
                logger?.LogInformation("Copying files in use needs administrator rights; reading the files in place");
                return null;
            }

            try
            {
                var drive = new DriveInfo(volume);
                if (drive.DriveType != DriveType.Fixed ||
                    !(string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(drive.DriveFormat, "ReFS", StringComparison.OrdinalIgnoreCase)))
                {
                    logger?.LogInformation(
                        "{Volume} is a {Type} {Format} drive, which Windows cannot snapshot; reading the files in place",
                        volume, drive.DriveType, drive.DriveFormat);
                    return null;
                }
            }
            catch (Exception ex)
            {
                logger?.LogInformation(ex, "Could not tell what kind of drive {Volume} is; reading the files in place", volume);
                return null;
            }

            logger?.LogInformation("Taking a snapshot of {Volume} so files in use can be copied", volume);

            var script =
                "$ErrorActionPreference = 'Stop'\n" +
                "$r = Invoke-CimMethod -ClassName Win32_ShadowCopy -MethodName Create -Arguments @{ Volume = '" + volume + "'; Context = 'ClientAccessible' }\n" +
                "if ($r.ReturnValue -ne 0) { Write-Output ('RESULT ' + $r.ReturnValue); exit 3 }\n" +
                "$s = Get-CimInstance -ClassName Win32_ShadowCopy -Filter (\"ID='\" + $r.ShadowID + \"'\")\n" +
                "Write-Output ('ID ' + $r.ShadowID)\n" +
                "Write-Output ('DEVICE ' + $s.DeviceObject)\n";

            var (exitCode, output) = await RunPowerShellAsync(script, TimeSpan.FromMinutes(3), cancellationToken);

            var id = Regex.Match(output, @"^ID (\{[0-9A-Fa-f\-]+\})\s*$", RegexOptions.Multiline).Groups[1].Value;
            var device = Regex.Match(output, @"^DEVICE (\\\\\?\\GLOBALROOT\\Device\\\S+)\s*$", RegexOptions.Multiline).Groups[1].Value;

            if (exitCode != 0 || id.Length == 0 || device.Length == 0)
            {
                if (id.Length > 0)
                {
                    // Taken but not usable; not left behind.
                    await DeleteShadowAsync(id);
                }

                logger?.LogWarning(
                    "Windows did not take a snapshot of {Volume} (exit {Code}): {Output}; reading the files in place",
                    volume, exitCode, output.Trim());
                return null;
            }

            Directory.CreateDirectory(LinksDirectory);
            var link = Path.Combine(LinksDirectory, "snapshot-" + Guid.NewGuid().ToString("N").Substring(0, 12));

            // Noted before the link is made, so whatever happens next can be cleared away later.
            AddToLedger(new LedgerEntry { Id = id, Link = link });

            // The trailing backslash matters: without it the link points at the device itself,
            // which cannot be listed as a folder.
            if (!CreateSymbolicLink(link, device.TrimEnd('\\') + "\\", SymbolicLinkFlagDirectory))
            {
                var error = Marshal.GetLastWin32Error();
                logger?.LogWarning("Could not link to the snapshot of {Volume} (error {Error}); reading the files in place", volume, error);
                await RemoveAsync(id, link);
                return null;
            }

            logger?.LogInformation("Snapshot {Id} of {Volume} is reachable at {Link}", id, volume, link);
            return new LocalSnapshot(id, link, volume);
        }

        public async ValueTask DisposeAsync()
        {
            await RemoveAsync(_id, _link);
        }

        private static async Task RemoveAsync(string id, string link)
        {
            try
            {
                // Only ever the link itself: deleting it without recursion removes the link and
                // never anything it points at.
                var info = new DirectoryInfo(link);
                if (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    info.Delete(false);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not remove the link to snapshot {Id}", id);
            }

            if (await DeleteShadowAsync(id))
            {
                RemoveFromLedger(id);
            }
        }

        private static async Task<bool> DeleteShadowAsync(string id)
        {
            if (!Regex.IsMatch(id, @"^\{[0-9A-Fa-f\-]+\}$"))
            {
                return false;
            }

            var script =
                "$ErrorActionPreference = 'Stop'\n" +
                "Get-CimInstance -ClassName Win32_ShadowCopy -Filter \"ID='" + id + "'\" | Remove-CimInstance\n" +
                "Write-Output 'DONE'\n";

            var (exitCode, output) = await RunPowerShellAsync(script, TimeSpan.FromMinutes(1), CancellationToken.None);

            if (exitCode == 0 && output.Contains("DONE", StringComparison.Ordinal))
            {
                Log.Information("Removed snapshot {Id}", id);
                return true;
            }

            Log.Warning("Could not remove snapshot {Id} (exit {Code}): {Output}", id, exitCode, output.Trim());
            return false;
        }

        /// <summary>
        /// Removes snapshots a run took and could not remove itself, because it was ended part
        /// way or the computer went off. Only those whose run has ended: a scheduled run may be
        /// reading from its snapshot at this very moment.
        /// </summary>
        public static async Task CleanUpLeftoversAsync()
        {
            List<LedgerEntry> leftovers;

            using (LedgerLock())
            {
                leftovers = ReadLedger().Where(e => !IsStillRunning(e)).ToList();
            }

            foreach (var entry in leftovers)
            {
                Log.Information("Removing snapshot {Id} left behind by an earlier run", entry.Id);
                await RemoveAsync(entry.Id, entry.Link);
            }
        }

        private static bool IsStillRunning(LedgerEntry entry)
        {
            try
            {
                using var process = Process.GetProcessById(entry.ProcessId);
                return Math.Abs((process.StartTime.ToUniversalTime() - entry.ProcessStartUtc).TotalSeconds) < 2;
            }
            catch
            {
                return false;
            }
        }

        private static List<LedgerEntry> ReadLedger()
        {
            try
            {
                return File.Exists(LedgerFile)
                    ? JsonSerializer.Deserialize<List<LedgerEntry>>(File.ReadAllText(LedgerFile)) ?? new List<LedgerEntry>()
                    : new List<LedgerEntry>();
            }
            catch
            {
                return new List<LedgerEntry>();
            }
        }

        private static void WriteLedger(List<LedgerEntry> entries)
        {
            try
            {
                Directory.CreateDirectory(DataDirectory);

                if (entries.Count == 0)
                {
                    File.Delete(LedgerFile);
                    return;
                }

                // Whole or not at all: written beside it and swapped in, so a run ended part way
                // through cannot leave a half file, which reads as no snapshots to tidy up.
                var temporary = LedgerFile + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(entries));
                File.Move(temporary, LedgerFile, overwrite: true);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not write down the snapshots in use");
            }
        }

        private static void AddToLedger(LedgerEntry entry)
        {
            using var current = Process.GetCurrentProcess();
            entry.ProcessId = current.Id;
            entry.ProcessStartUtc = current.StartTime.ToUniversalTime();

            using (LedgerLock())
            {
                var entries = ReadLedger();
                entries.Add(entry);
                WriteLedger(entries);
            }
        }

        private static void RemoveFromLedger(string id)
        {
            using (LedgerLock())
            {
                var entries = ReadLedger();
                entries.RemoveAll(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
                WriteLedger(entries);
            }
        }

        private static async Task<(int ExitCode, string Output)> RunPowerShellAsync(
            string script,
            TimeSpan limit,
            CancellationToken cancellationToken)
        {
            var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

            var startInfo = new ProcessStartInfo
            {
                FileName = File.Exists(powershell) ? powershell : "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-EncodedCommand");
            startInfo.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));

            using var process = new Process { StartInfo = startInfo };

            try
            {
                process.Start();
            }
            catch (Exception ex)
            {
                return (-1, ex.Message);
            }

            var reading = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(limit);

            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Already gone.
                }

                cancellationToken.ThrowIfCancellationRequested();
                return (-1, "Timed out");
            }

            return (process.ExitCode, await reading + await errors);
        }

        private const int SymbolicLinkFlagDirectory = 0x1;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool CreateSymbolicLink(string lpSymlinkFileName, string lpTargetFileName, int dwFlags);
    }
}
