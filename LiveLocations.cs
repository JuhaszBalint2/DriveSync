using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using Microsoft.Win32;
using Serilog;

namespace DriveSync.WPF.Services
{
    public enum LiveKind
    {
        /// <summary>The location opened as a folder on this computer.</summary>
        Folder,

        /// <summary>The location offered to other devices on the network.</summary>
        Share
    }

    public enum ShareProtocol
    {
        /// <summary>Browsed in any web browser.</summary>
        Http,

        /// <summary>Opened as a network drive, by Windows, macOS and many phone apps.</summary>
        WebDav,

        /// <summary>Found by televisions and media players by themselves; always read only.</summary>
        Dlna
    }

    /// <summary>One location kept open by an rclone that runs for as long as it stays open.</summary>
    public sealed class LiveLocation
    {
        internal LiveLocation(string remote, LiveKind kind, ShareProtocol protocol, bool readOnly)
        {
            Remote = remote;
            Kind = kind;
            Protocol = protocol;
            ReadOnly = readOnly;
        }

        public string Remote { get; }

        public LiveKind Kind { get; }

        public ShareProtocol Protocol { get; }

        public bool ReadOnly { get; }

        /// <summary>The folder it is open at, or the address it is shared at.</summary>
        public string Where { get; internal set; } = string.Empty;

        /// <summary>The user name others need, for a share that asks for one.</summary>
        public string? User { get; internal set; }

        /// <summary>The password others need, for a share that asks for one.</summary>
        public string? Password { get; internal set; }

        /// <summary>The address and port a share listens on.</summary>
        public IPAddress? Address { get; internal set; }

        public int Port { get; internal set; }

        internal Process? Process { get; set; }

        internal RcloneRemoteControl Control { get; } = new RcloneRemoteControl();

        /// <summary>Its place in the speed limit shared by everything DriveSync moves.</summary>
        internal BandwidthMember? Bandwidth { get; set; }

        internal Queue<string> RecentLines { get; } = new Queue<string>();

        /// <summary>Set once stopping has been asked for, so its ending is not taken for a failure.</summary>
        internal bool Stopping { get; set; }
    }

    /// <summary>
    /// Locations opened as a folder on this computer, and locations shared with other devices
    /// on the network. Each is an rclone that keeps running until it is stopped here, or until
    /// the application ends, which stops them all.
    /// </summary>
    public static class LiveLocations
    {
        private static readonly object Gate = new object();
        private static readonly List<LiveLocation> Live = new List<LiveLocation>();

        /// <summary>Raised whenever one opens or closes, on whichever thread that happened.</summary>
        public static event EventHandler? Changed;

        public static IReadOnlyList<LiveLocation> All
        {
            get
            {
                lock (Gate)
                {
                    return Live.ToList();
                }
            }
        }

        public static LiveLocation? Find(string remote, LiveKind kind)
        {
            lock (Gate)
            {
                return Live.FirstOrDefault(l =>
                    l.Kind == kind && string.Equals(l.Remote, remote, StringComparison.OrdinalIgnoreCase));
            }
        }

        // ------------------------------------------------------------------ opened as a folder

        /// <summary>
        /// Whether WinFsp is installed. rclone needs it to show a location as a folder on
        /// Windows, and cannot install it itself.
        /// </summary>
        public static bool WinFspInstalled()
        {
            try
            {
                foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                {
                    using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                    using var key = root.OpenSubKey(@"SOFTWARE\WinFsp");
                    if (key?.GetValue("InstallDir") is string dir && Directory.Exists(dir))
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not read whether WinFsp is installed");
            }

            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            return File.Exists(Path.Combine(programFiles, "WinFsp", "bin", "winfsp-x64.dll"));
        }

        public const string WinFspDownload = "https://winfsp.dev/rel/";

        /// <summary>
        /// Where a location is opened: a folder of its own in the user's home folder.
        ///
        /// A folder rather than a drive letter on purpose. This application can be started as
        /// administrator, and Windows keeps a drive letter made by such a program out of sight
        /// of the ordinary Explorer, so a drive letter would open nowhere anyone could see.
        /// A folder is part of the file system itself and is seen by everything.
        /// </summary>
        public static string FolderFor(string remote)
        {
            var safe = new string(remote.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim();
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "DriveSync",
                string.IsNullOrEmpty(safe) ? "location" : safe);
        }

        public static async Task<LiveLocation> OpenAsFolderAsync(string remote, CancellationToken cancellationToken)
        {
            var existing = Find(remote, LiveKind.Folder);
            if (existing != null)
            {
                return existing;
            }

            var folder = FolderFor(remote);
            var parent = Path.GetDirectoryName(folder)!;
            Directory.CreateDirectory(parent);

            // rclone creates the folder itself and needs it not to exist yet. One left behind,
            // empty, or as the link a stopped rclone did not take away, is cleared; one with
            // anything in it is never touched.
            if (Directory.Exists(folder))
            {
                var info = new DirectoryInfo(folder);
                var isLink = info.Attributes.HasFlag(FileAttributes.ReparsePoint);

                if (!isLink && info.EnumerateFileSystemInfos().Any())
                {
                    throw new InvalidOperationException(string.Format(
                        Localization.LocalizationManager.Instance["FolderAlreadyHasFiles"], folder));
                }

                Directory.Delete(folder, false);
            }

            var live = new LiveLocation(remote, LiveKind.Folder, ShareProtocol.Http, readOnly: false)
            {
                Where = folder
            };

            var arguments = new List<string>
            {
                "mount", remote + ":", folder,

                // Files written through the folder are kept on this computer until they have
                // been uploaded, which ordinary programs, Office among them, need in order to
                // save at all. Anything not yet uploaded when it closes is uploaded the next
                // time it is opened.
                "--vfs-cache-mode", "writes",
                "--volname", remote,
                "-v"
            };

            AddBandwidthLimit(arguments, remote);

            await StartAsync(
                live,
                arguments,
                new Dictionary<string, string>(),
                line => line.IndexOf("has been started", StringComparison.OrdinalIgnoreCase) >= 0,
                () => Task.FromResult(Directory.Exists(folder)),
                TimeSpan.FromSeconds(30),
                cancellationToken);

            return live;
        }

        /// <summary>
        /// How many files written through an open folder are still waiting to be uploaded, or
        /// null when rclone could not be asked.
        /// </summary>
        public static async Task<int?> PendingUploadsAsync(LiveLocation live, CancellationToken cancellationToken)
        {
            using var answer = await live.Control.CallAsync("vfs/stats", null, cancellationToken);

            if (answer == null ||
                !answer.RootElement.TryGetProperty("diskCache", out var cache) ||
                cache.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var inProgress = RcloneRemoteControl.Number(cache, "uploadsInProgress") ?? 0;
            var queued = RcloneRemoteControl.Number(cache, "uploadsQueued") ?? 0;
            return (int)(inProgress + queued);
        }

        // ------------------------------------------------------------------ shared on the network

        /// <summary>
        /// This computer's addresses on a home or office network, the one with a way out to the
        /// internet first. Only private addresses: a share is never offered on an address the
        /// internet could reach.
        /// </summary>
        public static IReadOnlyList<IPAddress> NetworkAddresses()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                                n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                                n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                    .SelectMany(n =>
                    {
                        var properties = n.GetIPProperties();
                        var routed = properties.GatewayAddresses.Any(g =>
                            g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));

                        return properties.UnicastAddresses
                            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a.Address))
                            .Select(a => (Address: a.Address, Routed: routed));
                    })
                    .OrderByDescending(a => a.Routed)
                    .Select(a => a.Address)
                    .Distinct()
                    .ToList();
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not list this computer's network addresses");
                return Array.Empty<IPAddress>();
            }
        }

        private static bool IsPrivate(IPAddress address)
        {
            var b = address.GetAddressBytes();
            return b[0] == 10 ||
                   (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                   (b[0] == 192 && b[1] == 168);
        }

        public static async Task<LiveLocation> ShareAsync(
            string remote,
            ShareProtocol protocol,
            bool readOnly,
            IPAddress address,
            CancellationToken cancellationToken,
            int? preferredPort = null,
            string? password = null)
        {
            var existing = Find(remote, LiveKind.Share);
            if (existing != null)
            {
                return existing;
            }

            if (!IsPrivate(address))
            {
                throw new InvalidOperationException("Only a private network address can be shared on.");
            }

            // A port people can write down where it is free; any free one where it is not. One
            // shared on before, reopened, keeps its port if it can, so the address other devices
            // saved still works.
            var preferred = preferredPort is > 0 and < 65536 ? preferredPort.Value : protocol switch
            {
                ShareProtocol.Http => 8080,
                ShareProtocol.WebDav => 8081,
                _ => 7879
            };

            // Checked before rclone starts, because readiness is judged by the port answering,
            // and a port some other program holds would answer for rclone.
            var port = IsFree(address, preferred) ? preferred : FreePort(address);

            try
            {
                return await ShareOnPortAsync(remote, protocol, readOnly, address, port, password, cancellationToken);
            }
            catch (RcloneEndedException)
            {
                // Most likely the port was taken. A port found free just now settles that, and
                // if the trouble was something else, this second try reports it.
                return await ShareOnPortAsync(remote, protocol, readOnly, address, FreePort(address), password, cancellationToken);
            }
        }

        /// <summary>Whether a port can be listened on at that address right now.</summary>
        private static bool IsFree(IPAddress address, int port)
        {
            try
            {
                var listener = new TcpListener(address, port) { ExclusiveAddressUse = true };
                listener.Start();
                listener.Stop();
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }

        /// <summary>A port nothing is using on that address at this moment.</summary>
        private static int FreePort(IPAddress address)
        {
            var listener = new TcpListener(address, 0);
            listener.Start();

            try
            {
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }

        /// <summary>
        /// Whether something answers on a port yet. This is how a share is known to be ready:
        /// rclone's own announcement differs between versions, and one of them makes none at
        /// all for a browser share.
        /// </summary>
        private static async Task<bool> AnswersOn(IPAddress address, int port)
        {
            try
            {
                using var client = new TcpClient(address.AddressFamily);
                using var wait = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
                await client.ConnectAsync(address, port, wait.Token);
                return client.Connected;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static async Task<LiveLocation> ShareOnPortAsync(
            string remote,
            ShareProtocol protocol,
            bool readOnly,
            IPAddress address,
            int port,
            string? password,
            CancellationToken cancellationToken)
        {
            // DLNA has no means of asking for a password and never changes anything.
            var live = new LiveLocation(remote, LiveKind.Share, protocol, protocol == ShareProtocol.Dlna || readOnly)
            {
                Where = "http://" + address + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/",
                Address = address,
                Port = port
            };

            var arguments = new List<string>
            {
                "serve",
                protocol switch { ShareProtocol.WebDav => "webdav", ShareProtocol.Dlna => "dlna", _ => "http" },
                remote + ":",
                "--addr", address + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "-v"
            };

            AddBandwidthLimit(arguments, remote);

            var environment = new Dictionary<string, string>();

            if (protocol == ShareProtocol.Dlna)
            {
                arguments.Add("--name");
                arguments.Add("DriveSync - " + remote);
            }
            else
            {
                live.User = "drivesync";

                // Reopened, it keeps the password the other devices already know.
                live.Password = string.IsNullOrWhiteSpace(password) ? MakePassword() : password;

                // Given to rclone through its environment, so the password is not on its
                // command line, which other programs on the computer can read.
                environment["RCLONE_USER"] = live.User;
                environment["RCLONE_PASS"] = live.Password;

                if (live.ReadOnly)
                {
                    arguments.Add("--read-only");
                }
                else
                {
                    // Lets programs on the other end save files the way they save to a disk.
                    arguments.Add("--vfs-cache-mode");
                    arguments.Add("writes");
                }
            }

            // Either sign will do: the announcement, where this version of rclone makes one, or
            // the port answering, which every version does once it is ready.
            var started = new Regex(@"(?:Server started on \[|Serving HTTP on )(?:https?://)?(\d+\.\d+\.\d+\.\d+:\d+)");

            await StartAsync(
                live,
                arguments,
                environment,
                line => started.IsMatch(line),
                () => AnswersOn(address, port),
                TimeSpan.FromSeconds(20),
                cancellationToken);

            return live;
        }

        /// <summary>
        /// The speed limits from the settings, as for a sync: an open folder or a share moves
        /// files too, and used to do it at full speed whatever the limits said. This is what it
        /// starts with; from then on the coordinator keeps it to its share as the settings change.
        /// </summary>
        private static void AddBandwidthLimit(List<string> arguments, string remote)
        {
            try
            {
                var settings = AppSettings.Load();

                // In the form this location takes: none for a disk in this computer, upload and
                // download apart for cloud storage.
                var limit = Bandwidth.StartingArgument(settings, RemoteKinds.ForLocation(remote));
                if (!string.IsNullOrWhiteSpace(limit))
                {
                    arguments.Add("--bwlimit");
                    arguments.Add(limit);
                }

                // Bigger pieces for large uploads through an open folder too, when asked for.
                if (settings.FasterLargeUploads)
                {
                    arguments.AddRange(new[] { "--drive-chunk-size", "64M", "--onedrive-chunk-size", "50M", "--dropbox-chunk-size", "128M" });
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not read the speed limits");
            }
        }

        /// <summary>Easy to read aloud and to type: no letters that look like one another.</summary>
        private static string MakePassword()
        {
            const string alphabet = "abcdefghjkmnpqrstuvwxyz23456789";
            var bytes = RandomNumberGenerator.GetBytes(12);
            var text = new StringBuilder();

            for (var i = 0; i < bytes.Length; i++)
            {
                if (i > 0 && i % 4 == 0)
                {
                    text.Append('-');
                }

                text.Append(alphabet[bytes[i] % alphabet.Length]);
            }

            return text.ToString();
        }

        // ------------------------------------------------------------------ the rclone behind each

        private sealed class RcloneEndedException : InvalidOperationException
        {
            public RcloneEndedException(string message) : base(message)
            {
            }
        }

        private static async Task StartAsync(
            LiveLocation live,
            List<string> arguments,
            IDictionary<string, string> environment,
            Func<string, bool> readyLine,
            Func<Task<bool>>? readyCheck,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            live.Control.AddArguments(arguments);

            // A share or an opened folder of a location with a one-letter name would be of the drive
            // of that letter, which rclone reads it as; never started.
            RcloneGuard.CheckArguments(arguments);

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

            foreach (var pair in environment)
            {
                startInfo.Environment[pair.Key] = pair.Value;
            }

            live.Control.AddEnvironment(startInfo);

            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };

            void OnLine(string? line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    return;
                }

                live.Control.Notice(line);

                lock (live.RecentLines)
                {
                    live.RecentLines.Enqueue(line);
                    while (live.RecentLines.Count > 40)
                    {
                        live.RecentLines.Dequeue();
                    }
                }

                if (readyLine(line))
                {
                    ready.TrySetResult(true);
                }
            }

            process.OutputDataReceived += (_, e) => OnLine(e.Data);
            process.ErrorDataReceived += (_, e) => OnLine(e.Data);

            process.Exited += (_, _) =>
            {
                ready.TrySetResult(false);

                // What it held of the speed limit goes back to the rest.
                live.Bandwidth?.Dispose();
                live.Bandwidth = null;

                bool removed;
                lock (Gate)
                {
                    removed = Live.Remove(live);
                }

                if (removed)
                {
                    if (!live.Stopping)
                    {
                        Log.Warning("{Kind} for {Remote} ended by itself: {Reason}", live.Kind, live.Remote, LastWords(live));
                    }

                    Changed?.Invoke(null, EventArgs.Empty);
                }
            };

            Log.Information("Starting {Kind} for {Remote}: rclone {Arguments}", live.Kind, live.Remote, CommandLog.Of(arguments));

            process.Start();
            live.Process = process;

            // Held to its share of the limit while it moves files, and to the settings as they change.
            live.Bandwidth = BandwidthCoordinator.Join(
                live.Control, live.Kind == LiveKind.Folder ? "open folder" : "share", use: RemoteKinds.ForLocation(live.Remote));

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            var deadline = DateTime.UtcNow + timeout;

            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (ready.Task.IsCompleted)
                    {
                        if (ready.Task.Result)
                        {
                            break;
                        }

                        throw new RcloneEndedException(LastWords(live));
                    }

                    // Only while rclone is still there to have answered: an rclone that could not
                    // start has ended by the time anything else answers in its place.
                    if (readyCheck != null && await readyCheck() && !process.HasExited)
                    {
                        break;
                    }

                    if (process.HasExited)
                    {
                        throw new RcloneEndedException(LastWords(live));
                    }

                    if (DateTime.UtcNow > deadline)
                    {
                        throw new TimeoutException(
                            Localization.LocalizationManager.Instance["LiveStartTimedOut"] + " " + LastWords(live));
                    }

                    await Task.WhenAny(ready.Task, Task.Delay(250, cancellationToken));
                }
            }
            catch
            {
                live.Stopping = true;
                Kill(process);

                // Everything rclone said, for the log; the message shown keeps to one line.
                string said;
                lock (live.RecentLines)
                {
                    said = string.Join(Environment.NewLine, live.RecentLines);
                }

                Log.Warning("{Kind} for {Remote} did not start. rclone said:{NewLine}{Output}",
                    live.Kind, live.Remote, Environment.NewLine, said);
                throw;
            }

            lock (Gate)
            {
                Live.Add(live);
            }

            // Ended between answering and being added: its "ended" notice found nothing to take
            // out, and it would have stayed listed as open for good.
            if (process.HasExited)
            {
                lock (Gate)
                {
                    Live.Remove(live);
                }

                throw new RcloneEndedException(LastWords(live));
            }

            // Noted, so it is opened again the next time DriveSync starts.
            Remember(live);

            Changed?.Invoke(null, EventArgs.Empty);
        }

        // ------------------------------------------------------------------ opened again at start

        /// <summary>One location that was open or shared, as written down for next time.</summary>
        private sealed class Remembered
        {
            public string Remote { get; set; } = string.Empty;
            public LiveKind Kind { get; set; }
            public ShareProtocol Protocol { get; set; }
            public bool ReadOnly { get; set; }
            public string? Address { get; set; }
            public int Port { get; set; }

            /// <summary>The share's password, readable only by this Windows account on this computer.</summary>
            public string? ProtectedPassword { get; set; }
        }

        private static readonly object RememberedGate = new object();

        private static string RememberedFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "live-locations.json");

        private static readonly byte[] PasswordEntropy = Encoding.UTF8.GetBytes("DriveSync.LiveLocations.v1");

        private static List<Remembered> ReadRemembered()
        {
            try
            {
                return File.Exists(RememberedFile)
                    ? JsonSerializer.Deserialize<List<Remembered>>(File.ReadAllText(RememberedFile)) ?? new List<Remembered>()
                    : new List<Remembered>();
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not read which locations were open");
                return new List<Remembered>();
            }
        }

        private static void WriteRemembered(List<Remembered> entries)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RememberedFile)!);

                if (entries.Count == 0)
                {
                    File.Delete(RememberedFile);
                    return;
                }

                var temporary = RememberedFile + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporary, RememberedFile, overwrite: true);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not write down which locations are open");
            }
        }

        private static void Remember(LiveLocation live)
        {
            string? protectedPassword = null;

            if (!string.IsNullOrEmpty(live.Password))
            {
                try
                {
                    protectedPassword = Convert.ToBase64String(ProtectedData.Protect(
                        Encoding.UTF8.GetBytes(live.Password), PasswordEntropy, DataProtectionScope.CurrentUser));
                }
                catch (Exception ex)
                {
                    // Reopened with a new password instead; the share itself is unaffected.
                    Log.Debug(ex, "Could not keep the share's password for next time");
                }
            }

            lock (RememberedGate)
            {
                var entries = ReadRemembered();
                entries.RemoveAll(e => e.Kind == live.Kind && string.Equals(e.Remote, live.Remote, StringComparison.OrdinalIgnoreCase));
                entries.Add(new Remembered
                {
                    Remote = live.Remote,
                    Kind = live.Kind,
                    Protocol = live.Protocol,
                    ReadOnly = live.ReadOnly,
                    Address = live.Address?.ToString(),
                    Port = live.Port,
                    ProtectedPassword = protectedPassword
                });
                WriteRemembered(entries);
            }
        }

        private static void Forget(string remote, LiveKind kind)
        {
            lock (RememberedGate)
            {
                var entries = ReadRemembered();
                if (entries.RemoveAll(e => e.Kind == kind && string.Equals(e.Remote, remote, StringComparison.OrdinalIgnoreCase)) > 0)
                {
                    WriteRemembered(entries);
                }
            }
        }

        /// <summary>Lets go of everything noted for a location, as it is removed altogether.</summary>
        public static void ForgetLocation(string remote)
        {
            Forget(remote, LiveKind.Folder);
            Forget(remote, LiveKind.Share);
        }

        private static string? Unprotect(string? protectedPassword)
        {
            if (string.IsNullOrEmpty(protectedPassword))
            {
                return null;
            }

            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(protectedPassword), PasswordEntropy, DataProtectionScope.CurrentUser));
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Opens again what was open or shared when DriveSync last closed. Each is tried a few
        /// times, since at sign in the network may not be up yet; one that still will not open
        /// is reported and let go of, so it is not tried at every start from then on.
        /// </summary>
        /// <param name="remotes">The locations that exist now; one removed meanwhile is let go of.</param>
        /// <param name="couldNotReopen">Told the location and why, for each that could not be opened.</param>
        public static async Task ReopenRememberedAsync(
            IReadOnlyCollection<string> remotes,
            Action<string, string> couldNotReopen,
            CancellationToken cancellationToken)
        {
            List<Remembered> entries;
            lock (RememberedGate)
            {
                entries = ReadRemembered();
            }

            foreach (var entry in entries)
            {
                if (!remotes.Contains(entry.Remote, StringComparer.OrdinalIgnoreCase))
                {
                    Log.Information("{Remote} no longer exists, so it is not opened again", entry.Remote);
                    Forget(entry.Remote, entry.Kind);
                    continue;
                }

                if (Find(entry.Remote, entry.Kind) != null)
                {
                    continue;
                }

                for (var attempt = 1; ; attempt++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    try
                    {
                        if (entry.Kind == LiveKind.Folder)
                        {
                            if (!WinFspInstalled())
                            {
                                throw new InvalidOperationException(Localization.LocalizationManager.Instance["ReopenNeedsWinFsp"]);
                            }

                            await OpenAsFolderAsync(entry.Remote, cancellationToken);
                        }
                        else
                        {
                            // The same address if this computer still has it; its first home
                            // network address if it has moved, as a laptop on another network has.
                            var addresses = NetworkAddresses();
                            var address = addresses.FirstOrDefault(a => a.ToString() == entry.Address) ?? addresses.FirstOrDefault();

                            if (address == null)
                            {
                                throw new InvalidOperationException(Localization.LocalizationManager.Instance["ShareNoNetwork"]);
                            }

                            await ShareAsync(
                                entry.Remote,
                                entry.Protocol,
                                entry.ReadOnly,
                                address,
                                cancellationToken,
                                entry.Port,
                                Unprotect(entry.ProtectedPassword));
                        }

                        Log.Information("Opened {Remote} again as a {Kind}", entry.Remote, entry.Kind);
                        break;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex) when (attempt < 3)
                    {
                        Log.Information(ex, "Could not open {Remote} again yet (attempt {Attempt})", entry.Remote, attempt);
                        await Task.Delay(TimeSpan.FromSeconds(30 * attempt), cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "Could not open {Remote} again; letting it go", entry.Remote);
                        Forget(entry.Remote, entry.Kind);
                        couldNotReopen(entry.Remote, ex.Message.Split('\n')[0].Trim());
                        break;
                    }
                }
            }
        }

        /// <summary>What rclone last said, as the reason it stopped or could not start.</summary>
        private static string LastWords(LiveLocation live)
        {
            string text;
            lock (live.RecentLines)
            {
                text = string.Join("\n", live.RecentLines);
            }

            var line = RcloneService.MostTellingLine(text);
            return string.IsNullOrWhiteSpace(line) ? "rclone ended without saying why." : line;
        }

        /// <summary>
        /// Stops one: rclone is asked to finish, which closes a folder properly, and is ended
        /// outright only if it has not within a few seconds.
        /// </summary>
        /// <param name="uploadWait">
        /// How long to wait first for files saved into it to finish uploading. rclone holds a
        /// saved file for a few seconds before it uploads it, and one stopped in that time
        /// leaves the file on this computer until the same location is next opened or shared;
        /// checked against rclone 1.70.3, where a file put through a share and stopped at once
        /// had not reached the storage.
        /// </param>
        /// <param name="forget">
        /// Whether it stays closed from now on. True when the user stops it; false as the
        /// application ends, so it is opened again the next time DriveSync starts.
        /// </param>
        public static async Task StopAsync(LiveLocation live, TimeSpan? uploadWait = null, bool forget = true)
        {
            live.Stopping = true;
            var process = live.Process;

            if (forget)
            {
                Forget(live.Remote, live.Kind);
            }

            try
            {
                if (!live.ReadOnly && uploadWait.HasValue && uploadWait.Value > TimeSpan.Zero)
                {
                    var until = DateTime.UtcNow + uploadWait.Value;

                    while (DateTime.UtcNow < until && process != null && !process.HasExited)
                    {
                        var pending = await PendingUploadsAsync(live, CancellationToken.None);
                        if (pending == null || pending == 0)
                        {
                            break;
                        }

                        await Task.Delay(500);
                    }
                }

                using var answer = await live.Control.CallAsync("core/quit", null, CancellationToken.None);

                if (process != null && !process.HasExited)
                {
                    using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    try
                    {
                        await process.WaitForExitAsync(wait.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        // Did not finish in time; ended below.
                    }
                }
            }
            finally
            {
                if (process != null)
                {
                    Kill(process);
                }

                bool removed;
                lock (Gate)
                {
                    removed = Live.Remove(live);
                }

                if (removed)
                {
                    Changed?.Invoke(null, EventArgs.Empty);
                }
            }
        }

#if DRIVESYNC_CORE
        /// <summary>
        /// How the WinUI app asks whether to wait for uploads still under way before stopping:
        /// true to wait, false to stop now, null not to stop at all.
        /// </summary>
        public static Func<string, string, Task<bool?>>? AskStillUploading { get; set; }

#endif
        /// <summary>
        /// Stops one at the user's request. If files saved into it have not finished uploading,
        /// the user is asked first: wait for them, stop now and let them finish the next time
        /// the location is opened or shared, or not stop at all. False when the user chose not to.
        /// </summary>
        public static async Task<bool> StopAskingAboutUploadsAsync(LiveLocation live, Action<string>? report)
        {
            var pending = live.ReadOnly ? 0 : await PendingUploadsAsync(live, CancellationToken.None) ?? 0;
            TimeSpan? uploadWait = null;

#if DRIVESYNC_CORE
            if (pending > 0)
            {
                // Asked by the app: true to wait for the uploads, false to stop now, null not to stop.
                var answer = AskStillUploading == null
                    ? false
                    : await AskStillUploading(
                        string.Format(Localization.LocalizationManager.Instance["StillUploadingQuestion"], pending, live.Remote),
                        live.Remote);

                if (answer == null)
                {
                    return false;
                }

                if (answer == true)
                {
                    uploadWait = TimeSpan.FromMinutes(30);
                    report?.Invoke(string.Format(Localization.LocalizationManager.Instance["WaitingForUploads"], live.Remote));
                }
            }
#else
            if (pending > 0)
            {
                var answer = Views.ThemedMessageBox.Show(
                    string.Format(Localization.LocalizationManager.Instance["StillUploadingQuestion"], pending, live.Remote),
                    live.Remote,
                    System.Windows.MessageBoxButton.YesNoCancel,
                    System.Windows.MessageBoxImage.Warning);

                if (answer == System.Windows.MessageBoxResult.Cancel || answer == System.Windows.MessageBoxResult.None)
                {
                    return false;
                }

                if (answer == System.Windows.MessageBoxResult.Yes)
                {
                    uploadWait = TimeSpan.FromMinutes(30);
                    report?.Invoke(string.Format(Localization.LocalizationManager.Instance["WaitingForUploads"], live.Remote));
                }
            }

#endif

            await StopAsync(live, uploadWait);
            return true;
        }

        /// <summary>
        /// How many saved files are still waiting to be uploaded across everything open or
        /// shared, asked from the window's thread with a short limit. Zero when nothing is
        /// writable, and when rclone could not be asked in time.
        /// </summary>
        public static int PendingUploadsNow(TimeSpan limit)
        {
            var writable = All.Where(l => !l.ReadOnly).ToList();
            if (writable.Count == 0)
            {
                return 0;
            }

            try
            {
                var asking = Task.Run(async () =>
                {
                    var total = 0;
                    foreach (var live in writable)
                    {
                        total += await PendingUploadsAsync(live, CancellationToken.None) ?? 0;
                    }

                    return total;
                });

                return asking.Wait(limit) ? asking.Result : 0;
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not ask about uploads still waiting");
                return 0;
            }
        }

        /// <summary>
        /// Stops every one, for the application ending. Waits a little for them to finish
        /// properly, never long: the application is on its way out.
        /// </summary>
        public static void StopAll(TimeSpan wait)
        {
            var all = All;
            if (all.Count == 0)
            {
                return;
            }

            try
            {
                // On the thread pool: this is called from the window's thread as the application
                // closes, and waiting there for work that wants to come back to that same thread
                // would only run out the clock. Uploads still waiting get most of the time; the
                // user has been told about any that remain and chose to quit.
                var uploadWait = TimeSpan.FromTicks(wait.Ticks * 2 / 3);
                Task.Run(() => Task.WhenAll(all.Select(live => StopAsync(live, uploadWait, forget: false)))).Wait(wait);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Not everything opened or shared stopped cleanly");
            }

            foreach (var live in all)
            {
                if (live.Process != null)
                {
                    Kill(live.Process);
                }
            }
        }

        private static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Already gone.
            }
        }
    }
}
