using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace DriveSync.WPF.Services
{
    /// <summary>What one end of a transfer is, as far as speed limits go.</summary>
    public enum EndpointKind
    {
        /// <summary>A disk in this computer, or a location that is one underneath.</summary>
        Local,

        /// <summary>Storage reached over HTTP, as every cloud provider is.</summary>
        Http,

        /// <summary>Storage over the network by other means: SFTP, FTP, a Windows share or network drive.</summary>
        OtherNetwork
    }

    /// <summary>
    /// Tells what kind of storage a place is, from rclone's settings: a disk in this computer,
    /// cloud storage, or another kind of network storage.
    ///
    /// rclone applies a single speed limit, or one with both upload and download limited, to
    /// everything a process moves, a copy between two disks in this computer included; a limit on
    /// one direction alone applies to HTTP only. Checked with rclone 1.76: under 4 MB/s, given as
    /// "4M" or as "4M:4M", a copy between two local folders took 6.1 seconds instead of 0.2. So
    /// the limit has to be given to each transfer in the form that fits what it moves data
    /// between, none at all between local disks, and this is what tells.
    /// </summary>
    public static class RemoteKinds
    {
        // Network storage rclone does not reach over HTTP.
        private static readonly HashSet<string> NotHttp = new(StringComparer.OrdinalIgnoreCase)
        {
            "sftp", "ftp", "smb", "storj", "tardigrade", "hdfs"
        };

        // Locations laid over another, which are whatever is underneath.
        private static readonly HashSet<string> Wrappers = new(StringComparer.OrdinalIgnoreCase)
        {
            "alias", "crypt", "compress", "chunker", "hasher", "cache"
        };

        private sealed record Remote(string Type, string? Underneath, string? Upstreams)
        {
            /// <summary>Every setting of the location as rclone keeps it, by name.</summary>
            public IReadOnlyDictionary<string, string> Values { get; init; } =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// A location's settings as rclone keeps them, such as the host and key of an SFTP
        /// location; empty when there is no such location. Passwords are as rclone stores them.
        /// </summary>
        public static IReadOnlyDictionary<string, string> SettingsOf(string? remote)
        {
            var name = (remote ?? string.Empty).Trim().TrimEnd(':');
            return name.Length > 0 && Remotes().TryGetValue(name, out var found)
                ? found.Values
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly object Gate = new();
        private static Dictionary<string, Remote>? _remotes;
        private static string? _readFrom;
        private static DateTime _readWhen;
        private static DateTime _fileWritten;

        /// <summary>What kind of storage a place is: "Photos:2024", "C:\Users\me", "\\nas\share".</summary>
        public static EndpointKind Of(string? endpoint) => Of(endpoint, 0);

        private static EndpointKind Of(string? endpoint, int depth)
        {
            var place = (endpoint ?? string.Empty).Trim().Trim('"');

            // Nothing to go on, or a chain of locations too deep to follow: treated as cloud
            // storage, which is what most locations are.
            if (place.Length == 0 || depth > 6)
            {
                return EndpointKind.Http;
            }

            if (place.StartsWith(@"\\", StringComparison.Ordinal) || place.StartsWith("//", StringComparison.Ordinal))
            {
                return EndpointKind.OtherNetwork;
            }

            if (place.Length >= 2 && char.IsLetter(place[0]) && place[1] == ':' &&
                (place.Length == 2 || place[2] == '\\' || place[2] == '/'))
            {
                return DriveKind(place[0]);
            }

            var colon = place.IndexOf(':');
            if (colon < 0)
            {
                // A path with no location named: a folder on this computer.
                return EndpointKind.Local;
            }

            if (colon == 0)
            {
                // A location described on the spot, ":type,option=...:path".
                var described = place.Substring(1).Split(',', ':')[0];
                return KindOfType(described, null, null, depth);
            }

            var name = place.Substring(0, colon);
            if (string.Equals(name, "http", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "https", StringComparison.OrdinalIgnoreCase))
            {
                return EndpointKind.Http;
            }

            return Remotes().TryGetValue(name, out var remote)
                ? KindOfType(remote.Type, remote.Underneath, remote.Upstreams, depth)
                : EndpointKind.Http;
        }

        private static EndpointKind KindOfType(string type, string? underneath, string? upstreams, int depth)
        {
            if (string.Equals(type, "local", StringComparison.OrdinalIgnoreCase))
            {
                return EndpointKind.Local;
            }

            if (NotHttp.Contains(type))
            {
                return EndpointKind.OtherNetwork;
            }

            if (Wrappers.Contains(type) && !string.IsNullOrWhiteSpace(underneath))
            {
                return Of(underneath, depth + 1);
            }

            // Several locations joined into one: local only if every part is, and the slower
            // limit wins if any part is other network storage.
            if (!string.IsNullOrWhiteSpace(upstreams))
            {
                var parts = upstreams
                    .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(part => part.Contains('=') ? part.Substring(part.IndexOf('=') + 1) : part)
                    .Select(part => part.EndsWith(":ro", StringComparison.Ordinal) || part.EndsWith(":nc", StringComparison.Ordinal) ||
                                    part.EndsWith(":writeback", StringComparison.Ordinal)
                        ? part.Substring(0, part.LastIndexOf(':'))
                        : part)
                    .Select(part => Of(part, depth + 1))
                    .ToList();

                if (parts.Count > 0 && parts.All(kind => kind == EndpointKind.Local))
                {
                    return EndpointKind.Local;
                }

                if (parts.Any(kind => kind == EndpointKind.OtherNetwork))
                {
                    return EndpointKind.OtherNetwork;
                }
            }

            return EndpointKind.Http;
        }

        private static EndpointKind DriveKind(char letter)
        {
            try
            {
                return new DriveInfo(letter + @":\").DriveType == DriveType.Network
                    ? EndpointKind.OtherNetwork
                    : EndpointKind.Local;
            }
            catch (Exception)
            {
                return EndpointKind.Local;
            }
        }

        /// <summary>
        /// The speed limit's form for a transfer between two places: none between two disks in
        /// this computer; upload and download apart, as rclone applies them to HTTP, when cloud
        /// storage is involved; and a single limit for other network storage, which the split
        /// form does not reach, in the direction the data goes.
        /// </summary>
        public static BandwidthUse ForTransfer(string? source, string? target)
        {
            var from = Of(source);
            var to = Of(target);

            if (from == EndpointKind.Local && to == EndpointKind.Local)
            {
                return BandwidthUse.Unlimited;
            }

            if (from == EndpointKind.OtherNetwork || to == EndpointKind.OtherNetwork)
            {
                // Data goes out to a destination that is not this computer: the upload limit.
                return new BandwidthUse(LimitForm.Total, to != EndpointKind.Local);
            }

            return BandwidthUse.Network;
        }

        /// <summary>Whether a location is on a disk in this computer, a network drive not included.</summary>
        public static bool IsLocal(string? remote) =>
            !string.IsNullOrWhiteSpace(remote) && Of(remote.TrimEnd(':') + ":") == EndpointKind.Local;

        /// <summary>
        /// The Windows path a place in a location stands for, when the location is a folder on a
        /// disk or a network share, which DriveSync stores as an alias of that path; an alias of
        /// such an alias is followed too. Null for anything else, storage that changes names on
        /// the way, such as encryption, included. Read from rclone's settings; nothing is checked
        /// on the disk.
        /// </summary>
        public static string? WindowsPathOf(string remote, string? path) => WindowsPathOf(remote, path, 0);

        private static string? WindowsPathOf(string remote, string? path, int depth)
        {
            var name = (remote ?? string.Empty).Trim().TrimEnd(':');
            if (name.Length == 0 || depth > 6 || !Remotes().TryGetValue(name, out var found))
            {
                return null;
            }

            // A location of rclone's own disk kind, set up outside DriveSync, is given whole paths:
            // "disk:D:/Photos". Without this it was known to be on this computer but not where,
            // and a deletion in it went past the Recycle Bin.
            if (string.Equals(found.Type, "local", StringComparison.OrdinalIgnoreCase))
            {
                var whole = (path ?? string.Empty).Trim();
                if (whole.StartsWith(@"\\", StringComparison.Ordinal) || whole.StartsWith("//", StringComparison.Ordinal))
                {
                    return whole.Replace('/', '\\');
                }

                whole = whole.Replace('\\', '/').TrimStart('/');
                return whole.Length >= 2 && char.IsLetter(whole[0]) && whole[1] == ':' &&
                       (whole.Length == 2 || whole[2] == '/')
                    ? LocalPlaces.Join(whole.Substring(0, 2) + "\\", whole.Substring(2))
                    : null;
            }

            if (!string.Equals(found.Type, "alias", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(found.Underneath))
            {
                return null;
            }

            var under = found.Underneath.Trim();
            var within = (path ?? string.Empty).Replace('\\', '/').Trim('/');

            var isDiskPath = under.Length > 2 && char.IsLetter(under[0]) && under[1] == ':' && (under[2] == '\\' || under[2] == '/');
            if (isDiskPath || under.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return LocalPlaces.Join(under, within);
            }

            var colon = under.IndexOf(':');
            if (colon <= 0)
            {
                return null;
            }

            var inner = under.Substring(colon + 1).Replace('\\', '/').Trim('/');
            return WindowsPathOf(
                under.Substring(0, colon),
                inner.Length == 0 ? within : within.Length == 0 ? inner : inner + "/" + within,
                depth + 1);
        }

        /// <summary>The form for an opened folder or a share of one location, used both ways.</summary>
        public static BandwidthUse ForLocation(string? remote) => Of((remote ?? string.Empty).TrimEnd(':') + ":") switch
        {
            EndpointKind.Local => BandwidthUse.Unlimited,
            EndpointKind.OtherNetwork => new BandwidthUse(LimitForm.Total, null),
            _ => BandwidthUse.Network
        };

        /// <summary>
        /// The locations in rclone's settings with their kinds, read through rclone so that a
        /// password-protected file is read too, and read again when the file changes.
        /// </summary>
        private static Dictionary<string, Remote> Remotes()
        {
            lock (Gate)
            {
                var path = ConfigPath();
                var written = SafeWriteTime(path);

                if (_remotes != null && string.Equals(_readFrom, path, StringComparison.OrdinalIgnoreCase) &&
                    written == _fileWritten && DateTime.UtcNow - _readWhen < TimeSpan.FromMinutes(10))
                {
                    return _remotes;
                }

                _remotes = ReadThroughRclone() ?? _remotes ?? new Dictionary<string, Remote>(StringComparer.OrdinalIgnoreCase);
                _readFrom = path;
                _fileWritten = written;
                _readWhen = DateTime.UtcNow;
                return _remotes;
            }
        }

        /// <summary>
        /// Whether rclone's settings, as last read, have a location of this name. False also when
        /// they could not be read, which is when every named location counts as cloud storage:
        /// a guess that must not decide whether a deletion is final.
        /// </summary>
        public static bool Knows(string? remote)
        {
            var name = (remote ?? string.Empty).Trim().TrimEnd(':');
            return name.Length > 0 && Remotes().ContainsKey(name);
        }

        /// <summary>
        /// Has the next question read rclone's settings again at once, keeping what was known
        /// should that fail, unlike <see cref="Forget"/>.
        /// </summary>
        public static void ReadAgain()
        {
            lock (Gate)
            {
                _readWhen = DateTime.MinValue;
            }
        }

        /// <summary>Forgets what was read, so the next question reads rclone's settings again.</summary>
        public static void Forget()
        {
            lock (Gate)
            {
                _remotes = null;
            }
        }

        private static string ConfigPath()
        {
            var set = Environment.GetEnvironmentVariable("RCLONE_CONFIG");
            return !string.IsNullOrWhiteSpace(set)
                ? set
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "rclone", "rclone.conf");
        }

        private static DateTime SafeWriteTime(string path)
        {
            try
            {
                return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            }
            catch (Exception)
            {
                return DateTime.MinValue;
            }
        }

        private static Dictionary<string, Remote>? ReadThroughRclone()
        {
            try
            {
                using var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = AppSettings.ResolveRcloneExecutable(),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8
                    }
                };

                process.StartInfo.ArgumentList.Add("config");
                process.StartInfo.ArgumentList.Add("dump");

                process.Start();
                var errors = process.StandardError.ReadToEndAsync();

                // Read alongside, not to the end first: reading to the end waited for rclone to
                // finish however long that took, and the ten second limit below never applied.
                var reading = process.StandardOutput.ReadToEndAsync();

                if (!process.WaitForExit(10000) || process.ExitCode != 0)
                {
                    try { process.Kill(); } catch { }
                    return null;
                }

                if (!reading.Wait(5000))
                {
                    return null;
                }

                var output = reading.Result;
                errors.Wait(2000);

                var remotes = new Dictionary<string, Remote>(StringComparer.OrdinalIgnoreCase);
                using var json = JsonDocument.Parse(output);

                foreach (var entry in json.RootElement.EnumerateObject())
                {
                    string? Text(string key) =>
                        entry.Value.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                            ? value.GetString()
                            : null;

                    var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (entry.Value.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var field in entry.Value.EnumerateObject())
                        {
                            if (field.Value.ValueKind == JsonValueKind.String)
                            {
                                values[field.Name] = field.Value.GetString() ?? string.Empty;
                            }
                        }
                    }

                    remotes[entry.Name] = new Remote(Text("type") ?? string.Empty, Text("remote"), Text("upstreams"))
                    {
                        Values = values
                    };
                }

                return remotes;
            }
            catch (Exception ex)
            {
                // Unread, every named location counts as cloud storage, which most are; a folder
                // given by its path still counts as a disk in this computer.
                Serilog.Log.Debug(ex, "Could not read the kinds of the storage locations");
                return null;
            }
        }
    }
}
