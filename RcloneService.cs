using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.WPF.Localization;
using Microsoft.Extensions.Logging;
using DriveSync.WPF;

namespace DriveSync.Infrastructure.Services
{
    public class SyncProgress
    {
        private string GetThemeColor(string colorType)
        {
            var settings = AppSettings.Load();
            string theme = settings.GetEffectiveTheme();

            return (theme, colorType) switch
            {
                // Dark Theme Colors
                ("Dark", "Speed") => "#FFFFFF",    // White for all elements in Dark Theme
                ("Dark", "ETA") => "#FFFFFF",      // White
                ("Dark", "File") => "#FFFFFF",     // White
                ("Dark", "Date") => "#FFFFFF",     // White

                // Light Theme Colors
                ("Light", "Speed") => "#0078D4",   // Primary color (blue)
                ("Light", "ETA") => "#0078D4",     // Primary color (blue)
                ("Light", "File") => "#0078D4",    // Primary color (blue)
                ("Light", "Date") => "#0078D4",    // Primary color (blue)

                _ => "#757575"  // Fallback neutral color
            };
        }

        public string SpeedColor => GetThemeColor("Speed");
        public string ETAColor => GetThemeColor("ETA");
        public string FileColor => GetThemeColor("File");
        public string DateColor => GetThemeColor("Date");

        public double PercentComplete { get; set; }
        public string Speed { get; set; }
        public string TimeRemaining { get; set; }
        public string CurrentFile { get; set; }
        public string CurrentOperation { get; set; }
        public bool IsScanning { get; set; } = false; // New property to track scanning state

        /// <summary>
        /// True once rclone's remote control has given exact figures. From then on the
        /// percentage, speed and time left come only from there, not from the printed lines.
        /// Not copied into a snapshot: it only matters to whoever fills this in.
        /// </summary>
        public bool StatsFromRc { get; set; }

        /// <summary>
        /// Progress is raised from rclone's output threads while this same instance keeps
        /// being mutated, and IProgress delivery to the UI thread is asynchronous. Reporting
        /// a copy stops the UI from rendering a half-updated mix of two states.
        /// </summary>
        public SyncProgress Snapshot() => new SyncProgress
        {
            PercentComplete = PercentComplete,
            Speed = Speed,
            TimeRemaining = TimeRemaining,
            CurrentFile = CurrentFile,
            CurrentOperation = CurrentOperation,
            IsScanning = IsScanning
        };
    }


    public partial class RcloneService : IRcloneService
    {
        private readonly ILogger<RcloneService> _logger;
        private static string RcloneExecutable => AppSettings.ResolveRcloneExecutable();

        // Operation type constants remain unchanged.
        private const string OP_CHECK = "CHECK";
        private const string OP_COPY = "COPY";
        private const string OP_DELETE = "DELETE";
        private const string OP_SKIP = "SKIP";
        private const string OP_MOVE = "MOVE";

        public RcloneService(ILogger<RcloneService> logger)
        {
            _logger = logger;
        }

        public async Task<bool> ValidateRcloneInstallation()
        {
            try
            {
                var result = await ExecuteCommand("version");
                return result.Contains("rclone");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to validate rclone installation");
                return false;
            }
        }

        public async Task<string[]> ListRemotes()
        {
            try
            {
                var output = await ExecuteCommand("listremotes");
                return output.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to list remotes");
                throw;
            }
        }

        public async Task<string[]> ListDirectories(string remote, string path = "")
        {
            try
            {
                if (DriveSync.WPF.Services.RsyncServers.IsServerName(remote))
                {
                    return (await ListRsyncServer(remote, path, foldersOnly: true, CancellationToken.None))
                        .Select(e => e.Name + "/")
                        .ToArray();
                }

                // As arguments of their own, so a name with a space stays one argument, and checked
                // like every other command. It used to be one line of text split at every space.
                var output = await ExecuteCommand(new[] { "lsf", BuildRemotePath(remote, path), "--dirs-only" }, CancellationToken.None);
                return output.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to list directories for {remote}:{path}");
                throw;
            }
        }

        /// <summary>What is in a folder of an rsync server, asked of rsync.</summary>
        private static async Task<RemoteEntry[]> ListRsyncServer(
            string remote, string path, bool foldersOnly, CancellationToken cancellationToken)
        {
            var settings = AppSettings.Load();
            var rsync = DriveSync.WPF.Services.RsyncSetup.Resolve(settings)
                        ?? throw new InvalidOperationException(LocalizationManager.Instance["RsyncNotInstalled"]);
            var place = DriveSync.WPF.Services.RsyncPlaces.Resolve(remote, path, settings.ConnectTimeout, out var whyNot)
                        ?? throw new InvalidOperationException(whyNot);

            var entries = await DriveSync.WPF.Services.RsyncRunner.ListAsync(rsync, place, cancellationToken);
            return entries.Where(e => !foldersOnly || e.IsDir).ToArray();
        }

        /// <summary>
        /// Builds the "remote:path" argument rclone expects. The result is passed through
        /// ArgumentList, so names containing spaces need no manual quoting.
        /// </summary>
        private static string BuildRemotePath(string remote, string path)
        {
            var clean = (path ?? string.Empty).Replace('\\', '/').Trim('/');
            return string.IsNullOrEmpty(clean) ? remote + ":" : remote + ":" + clean;
        }

        public async Task<RemoteEntry[]> ListEntries(
            string remote,
            string path = "",
            bool foldersOnly = false,
            CancellationToken cancellationToken = default)
        {
            // An rsync server is listed by rsync, so it can be browsed and picked from like any
            // other location; nothing else in the browser is offered for it.
            if (DriveSync.WPF.Services.RsyncServers.IsServerName(remote))
            {
                return await ListRsyncServer(remote, path, foldersOnly, cancellationToken);
            }

            var arguments = new List<string> { "lsjson", BuildRemotePath(remote, path) };
            if (foldersOnly)
            {
                arguments.Add("--dirs-only");
            }

            try
            {
                var json = await ExecuteCommand(arguments, cancellationToken);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return Array.Empty<RemoteEntry>();
                }

                var raw = JsonSerializer.Deserialize<List<LsJsonEntry>>(json, LsJsonOptions)
                          ?? new List<LsJsonEntry>();

                var basePath = (path ?? string.Empty).Replace('\\', '/').Trim('/');
                var entries = new List<RemoteEntry>(raw.Count);
                foreach (var item in raw)
                {
                    if (string.IsNullOrEmpty(item.Name))
                    {
                        continue;
                    }

                    entries.Add(new RemoteEntry
                    {
                        Name = item.Name,
                        Path = RemoteEntry.CombinePath(basePath, item.Name),
                        Size = item.Size,
                        ModTime = ParseRcloneTime(item.ModTime),
                        IsDir = item.IsDir,
                        MimeType = item.MimeType ?? string.Empty
                    });
                }

                return entries.ToArray();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, $"Could not parse lsjson output for {remote}:{path}");
                throw new Exception($"Unexpected output from rclone while listing {remote}:{path}", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to list entries for {remote}:{path}");
                throw;
            }
        }

        /// <summary>
        /// Removes an entry. A file goes with "deletefile", which removes exactly the one
        /// named; a folder goes with "purge", which removes the folder and its contents in
        /// one operation rather than walking it. Using "delete" for either would empty a
        /// folder of files and leave the folder itself behind.
        /// </summary>
        public async Task DeleteEntry(
            string remote,
            string path,
            bool isDirectory,
            CancellationToken cancellationToken = default,
            DriveSync.WPF.Services.DeletionDetails? details = null)
        {
            details ??= new DriveSync.WPF.Services.DeletionDetails();

            // The whole of a location, or of a drive, only ever when the user typed its name.
            if (!details.RootConfirmed && DriveSync.WPF.Services.RcloneGuard.IsRoot(remote, path))
            {
                throw new DriveSync.WPF.Services.RcloneGuardException(string.Format(
                    CultureInfo.CurrentCulture, LocalizationManager.Instance["GuardRootDelete"], BuildRemotePath(remote, path)));
            }

            // On this computer it goes to the Recycle Bin, as from Windows Explorer. rclone's own
            // deletion is final, and on a drive that tells the disk which space is free nothing
            // deleted that way can be brought back a minute later.
            if (!KnowsKindOf(remote))
            {
                // rclone's settings could not be read, and unread every location counts as cloud
                // storage: a folder on this computer was then deleted for good, past the Recycle
                // Bin and without the question that guards that. Nothing is deleted on a guess.
                throw new IOException(string.Format(
                    CultureInfo.CurrentCulture, LocalizationManager.Instance["DeleteKindUnknown"], BuildRemotePath(remote, path)));
            }

            var isLocal = DriveSync.WPF.Services.RemoteKinds.IsLocal(remote);
            var onThisComputer = isLocal
                ? DriveSync.WPF.Services.RemoteKinds.WindowsPathOf(remote, path)
                : null;

            if (isLocal && onThisComputer == null && !details.PermanentConfirmed)
            {
                // On this computer, but not one folder DriveSync can name, as with disks pooled
                // into one location: the Recycle Bin cannot be given it, so deleting it for good
                // is asked for by name, as on a drive with no Recycle Bin.
                throw new DriveSync.WPF.Services.NoRecycleBinException(
                    BuildRemotePath(remote, path), LocalizationManager.Instance["NoRecycleBinNoFolder"]);
            }

            if (onThisComputer != null && !details.PermanentConfirmed)
            {
                if (!File.Exists(onThisComputer) && !Directory.Exists(onThisComputer))
                {
                    throw new IOException(string.Format(
                        CultureInfo.CurrentCulture, LocalizationManager.Instance["DeleteNotFoundOnDisk"], onThisComputer));
                }

                var outcome = await DriveSync.WPF.Services.RecycleBin.SendAsync(onThisComputer, details.Interactive);

                switch (outcome)
                {
                    case DriveSync.WPF.Services.RecycleOutcome.Recycled:
                        RecordDeletion(details, remote, path, DriveSync.WPF.Services.DeletionHow.Recycled);
                        return;

                    case DriveSync.WPF.Services.RecycleOutcome.Declined:
                        throw new OperationCanceledException();

                    default:
                        // Nothing done: deleting it for good is for the user to decide.
                        throw new DriveSync.WPF.Services.NoRecycleBinException(
                            onThisComputer, LocalizationManager.Instance["NoRecycleBinReason"]);
                }
            }

            await ExecuteCommand(
                new[] { isDirectory ? "purge" : "deletefile", BuildRemotePath(remote, path) },
                cancellationToken,
                rootConfirmed: details.RootConfirmed);

            RecordDeletion(details, remote, path, DriveSync.WPF.Services.DeletionHow.Deleted);
        }

        /// <summary>
        /// Whether rclone's settings say what kind of storage a location is. Read again once when
        /// they do not, since the last read may simply have failed; what was known is kept.
        /// </summary>
        private static bool KnowsKindOf(string remote)
        {
            if (DriveSync.WPF.Services.RemoteKinds.Knows(remote))
            {
                return true;
            }

            DriveSync.WPF.Services.RemoteKinds.ReadAgain();
            return DriveSync.WPF.Services.RemoteKinds.Knows(remote);
        }

        private static void RecordDeletion(
            DriveSync.WPF.Services.DeletionDetails details, string remote, string path, string how)
        {
            DriveSync.WPF.Services.DeletionLog.Append(new DriveSync.WPF.Services.DeletionRecord(
                DateTime.UtcNow,
                details.Job,
                (remote ?? string.Empty).TrimEnd(':'),
                DriveSync.WPF.Services.DeletionLog.JoinPath(null, path),
                details.Bytes,
                details.Files,
                how));
        }

        /// <summary>
        /// How many files a place holds and how large they are together, asked of rclone. For a
        /// file, one and its size. Used before a folder is deleted, to hold it to the limit on
        /// deletions and to list it with its size.
        /// </summary>
        public async Task<(long Files, long Bytes)> CountFiles(
            string remote, string path, CancellationToken cancellationToken = default)
        {
            var output = await ExecuteCommand(new[] { "size", "--json", BuildRemotePath(remote, path) }, cancellationToken);

            using var document = JsonDocument.Parse(output);
            var root = document.RootElement;
            var files = root.TryGetProperty("count", out var count) ? count.GetInt64() : 0;
            var bytes = root.TryGetProperty("bytes", out var size) ? size.GetInt64() : 0;
            return (files, bytes);
        }

        /// <summary>
        /// Renames in place, which for rclone means moving an entry to the same folder under
        /// a different name. On storage with no rename of its own this is a copy and a
        /// delete, which rclone handles; there is nothing useful this application can add.
        /// </summary>
        /// <summary>
        /// Finds entries by name below a folder.
        ///
        /// rclone's include rule narrows the files it returns but still returns every
        /// folder, since it has to look inside them, so the names are checked here as well.
        /// The text is escaped before it goes into the rule: a name like "draft [v2]" would
        /// otherwise be read as a pattern and find nothing.
        /// </summary>
        public async Task<RemoteEntry[]> SearchEntries(
            string remote, string path, string text, CancellationToken cancellationToken = default)
        {
            var needle = (text ?? string.Empty).Trim();
            if (needle.Length == 0)
            {
                return Array.Empty<RemoteEntry>();
            }

            var escaped = new StringBuilder();
            foreach (var character in needle)
            {
                if ("\\*?[]{}".IndexOf(character) >= 0)
                {
                    escaped.Append('\\');
                }

                escaped.Append(character);
            }

            var json = await ExecuteCommand(
                new[]
                {
                    "lsjson", BuildRemotePath(remote, path),
                    "--recursive",
                    "--include", "*" + escaped + "*",
                    "--ignore-case"
                },
                cancellationToken);

            if (string.IsNullOrWhiteSpace(json))
            {
                return Array.Empty<RemoteEntry>();
            }

            var raw = JsonSerializer.Deserialize<List<LsJsonEntry>>(json, LsJsonOptions)
                      ?? new List<LsJsonEntry>();

            var basePath = (path ?? string.Empty).Replace('\\', '/').Trim('/');

            return raw
                .Where(item => !string.IsNullOrEmpty(item.Name) &&
                               item.Name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(item => new RemoteEntry
                {
                    Name = item.Name,
                    Path = RemoteEntry.CombinePath(basePath, string.IsNullOrEmpty(item.Path) ? item.Name : item.Path),
                    Size = item.Size,
                    ModTime = ParseRcloneTime(item.ModTime),
                    IsDir = item.IsDir,
                    MimeType = item.MimeType ?? string.Empty
                })
                .ToArray();
        }

        /// <summary>
        /// Moves or copies within a location. A folder goes with move or copy, which place
        /// its contents in a folder of the same name; moving one also removes the emptied
        /// folders it leaves, which move otherwise keeps. A file goes with moveto or copyto,
        /// which write exactly the name given.
        /// </summary>
        public async Task TransferWithin(
            string remote,
            string path,
            bool isDirectory,
            string destinationFolder,
            bool move,
            CancellationToken cancellationToken = default)
        {
            var name = path.TrimEnd('/');
            var slash = name.LastIndexOf('/');
            if (slash >= 0)
            {
                name = name.Substring(slash + 1);
            }

            var destination = RemoteEntry.CombinePath((destinationFolder ?? string.Empty).Trim('/'), name);

            var arguments = new List<string>
            {
                isDirectory ? (move ? "move" : "copy") : (move ? "moveto" : "copyto"),
                BuildRemotePath(remote, path),
                BuildRemotePath(remote, destination)
            };

            if (isDirectory && move)
            {
                arguments.Add("--delete-empty-src-dirs");
            }

            await ExecuteCommand(arguments, cancellationToken);
        }

        // rclone's description of every storage type it supports. It does not change while
        // the application runs, and reading it takes a noticeable moment, so it is read once.
        private static Dictionary<string, List<BackendOption>>? _backendOptions;
        private static List<BackendKind>? _backendKinds;
        private static readonly SemaphoreSlim BackendOptionsGate = new SemaphoreSlim(1, 1);

        /// <summary>
        /// The settings of a storage type, from rclone's own description of it.
        ///
        /// This is what lets a location of a kind this application has no form for be edited
        /// all the same: rclone knows the name of every setting, what it means, whether it is
        /// a password and which values it accepts, for every type it supports.
        /// </summary>
        public async Task<IReadOnlyList<BackendOption>?> GetBackendOptions(
            string type, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(type))
            {
                return null;
            }

            await BackendOptionsGate.WaitAsync(cancellationToken);
            try
            {
                await ReadProvidersOnce(cancellationToken);
            }
            finally
            {
                BackendOptionsGate.Release();
            }

            return _backendOptions!.TryGetValue(type, out var options) ? options : null;
        }

        public async Task<IReadOnlyList<BackendKind>> ListBackends(
            CancellationToken cancellationToken = default)
        {
            await BackendOptionsGate.WaitAsync(cancellationToken);
            try
            {
                await ReadProvidersOnce(cancellationToken);
            }
            catch (Exception ex)
            {
                // The list of kinds is an offer, not something the application needs in order
                // to run: the kinds it has wording of its own for are offered regardless.
                _logger.LogWarning(ex, "Could not ask rclone which kinds of storage it supports");
                return Array.Empty<BackendKind>();
            }
            finally
            {
                BackendOptionsGate.Release();
            }

            return _backendKinds ?? (IReadOnlyList<BackendKind>)Array.Empty<BackendKind>();
        }

        /// <summary>
        /// Asks rclone to describe every kind of storage it can reach, once for the life of the
        /// application. The answer is long, around a megabyte of JSON, and never changes while
        /// rclone does not.
        /// </summary>
        private async Task ReadProvidersOnce(CancellationToken cancellationToken)
        {
            if (_backendOptions != null)
            {
                return;
            }

            var json = await ExecuteCommand(new[] { "config", "providers" }, cancellationToken);
            _backendOptions = ParseBackendOptions(json, out var kinds);
            _backendKinds = kinds;
        }

        private static Dictionary<string, List<BackendOption>> ParseBackendOptions(
            string json, out List<BackendKind> kinds)
        {
            var byType = new Dictionary<string, List<BackendOption>>(StringComparer.OrdinalIgnoreCase);
            kinds = new List<BackendKind>();

            var start = json.IndexOf('[');
            var end = json.LastIndexOf(']');
            if (start < 0 || end <= start)
            {
                return byType;
            }

            using var document = JsonDocument.Parse(json.Substring(start, end - start + 1));

            static string Text(JsonElement element, string name) =>
                element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString() ?? string.Empty
                    : string.Empty;

            static bool Flag(JsonElement element, string name) =>
                element.TryGetProperty(name, out var value) &&
                (value.ValueKind == JsonValueKind.True ||
                 (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number != 0));

            foreach (var backend in document.RootElement.EnumerateArray())
            {
                var options = new List<BackendOption>();

                if (backend.TryGetProperty("Options", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in list.EnumerateArray())
                    {
                        var option = new BackendOption
                        {
                            Name = Text(item, "Name"),
                            Help = Text(item, "Help"),
                            Required = Flag(item, "Required"),
                            IsPassword = Flag(item, "IsPassword"),
                            Sensitive = Flag(item, "Sensitive"),
                            Advanced = Flag(item, "Advanced"),
                            Hidden = Flag(item, "Hide"),
                            Type = Text(item, "Type"),
                            DefaultText = Text(item, "DefaultStr"),
                            Exclusive = Flag(item, "Exclusive")
                        };

                        if (item.TryGetProperty("Examples", out var examples) && examples.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var example in examples.EnumerateArray())
                            {
                                option.Examples.Add(new KeyValuePair<string, string>(
                                    Text(example, "Value"), Text(example, "Help")));
                            }
                        }

                        if (option.Name.Length > 0)
                        {
                            options.Add(option);
                        }
                    }
                }

                var kind = new BackendKind
                {
                    Name = Text(backend, "Name"),
                    Description = Text(backend, "Description"),
                    Hidden = Flag(backend, "Hide")
                };

                if (kind.Name.Length > 0)
                {
                    kinds.Add(kind);
                }

                // A type can be known by its name, its prefix, and older aliases.
                var names = new List<string> { Text(backend, "Name"), Text(backend, "Prefix") };
                if (backend.TryGetProperty("Aliases", out var aliases) && aliases.ValueKind == JsonValueKind.Array)
                {
                    names.AddRange(aliases.EnumerateArray()
                        .Where(a => a.ValueKind == JsonValueKind.String)
                        .Select(a => a.GetString() ?? string.Empty));
                }

                foreach (var name in names.Where(n => n.Length > 0))
                {
                    byType.TryAdd(name, options);
                }
            }

            return byType;
        }

        public async Task RenameEntry(
            string remote,
            string path,
            string newName,
            CancellationToken cancellationToken = default)
        {
            var parent = RemoteEntry.ParentPath(path);
            var destination = string.IsNullOrEmpty(parent) ? newName : parent + "/" + newName;

            await ExecuteCommand(
                new[]
                {
                    "moveto",
                    BuildRemotePath(remote, path),
                    BuildRemotePath(remote, destination)
                },
                cancellationToken);
        }

        public async Task CreateFolder(
            string remote,
            string path,
            CancellationToken cancellationToken = default)
        {
            await ExecuteCommand(
                new[] { "mkdir", BuildRemotePath(remote, path) },
                cancellationToken);
        }

        /// <summary>
        /// Copies an entry onto this computer. A folder is copied with "copy", which fills
        /// the destination folder with its contents; a single file with "copyto", which
        /// writes exactly the file named rather than putting it inside a folder of that name.
        /// </summary>
        public async Task DownloadTo(
            string remote,
            string path,
            bool isDirectory,
            string destination,
            CancellationToken cancellationToken = default)
        {
            if (isDirectory)
            {
                Directory.CreateDirectory(destination);
            }
            else
            {
                var directory = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }
            }

            await ExecuteCommand(
                new[]
                {
                    isDirectory ? "copy" : "copyto",
                    BuildRemotePath(remote, path),
                    destination
                },
                cancellationToken);
        }

        /// <summary>Copies something from this computer into a folder of a location.</summary>
        public async Task UploadFrom(
            string localPath,
            bool isDirectory,
            string remote,
            string targetFolder,
            CancellationToken cancellationToken = default)
        {
            var name = isDirectory
                ? new DirectoryInfo(localPath.TrimEnd('\\', '/')).Name
                : Path.GetFileName(localPath);

            var destination = string.IsNullOrEmpty(targetFolder)
                ? name
                : targetFolder.TrimEnd('/') + "/" + name;

            await ExecuteCommand(
                new[]
                {
                    isDirectory ? "copy" : "copyto",
                    localPath,
                    BuildRemotePath(remote, destination)
                },
                cancellationToken);
        }

        public async Task DownloadFile(
            string remote,
            string path,
            string destinationFile,
            CancellationToken cancellationToken = default)
        {
            var directory = Path.GetDirectoryName(destinationFile);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Previews should fail fast rather than sit through rclone's default retry budget.
            var arguments = new List<string>
            {
                "copyto",
                BuildRemotePath(remote, path),
                destinationFile,
                "--retries", "1",
                "--low-level-retries", "2"
            };

            await ExecuteCommand(arguments, cancellationToken);
        }

        public async Task<string> ReadTextHead(
            string remote,
            string path,
            int maxBytes,
            CancellationToken cancellationToken = default)
        {
            var arguments = new List<string>
            {
                "cat",
                BuildRemotePath(remote, path),
                "--head", maxBytes.ToString(CultureInfo.InvariantCulture),
                "--retries", "1",
                "--low-level-retries", "2"
            };

            return await ExecuteCommand(arguments, cancellationToken);
        }

        private static readonly JsonSerializerOptions LsJsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        // rclone reports timestamps with up to nanosecond precision, which is more
        // fractional digits than DateTimeOffset.Parse accepts, so the tail is trimmed.
        private static readonly Regex ExcessFractionRegex =
            new Regex(@"(\.\d{7})\d+", RegexOptions.Compiled);

        private static DateTimeOffset? ParseRcloneTime(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var normalized = ExcessFractionRegex.Replace(value, "$1");
            return DateTimeOffset.TryParse(
                normalized,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed)
                ? parsed
                : (DateTimeOffset?)null;
        }

        // rclone prints numbers the same way everywhere, with a dot for the decimal
        // point. Reading them with the machine's own format fails outright where the
        // separator is a comma, as it is on a Hungarian system, so the progress these
        // lines carry would simply never be applied.

        /// <summary>Shape of a single element of "rclone lsjson" output.</summary>
        private class LsJsonEntry
        {
            public string Name { get; set; } = string.Empty;
            public string Path { get; set; } = string.Empty;
            public long Size { get; set; }
            public string MimeType { get; set; } = string.Empty;
            public string ModTime { get; set; } = string.Empty;
            public bool IsDir { get; set; }
        }

        /// <summary>
        /// Runs rclone with an argument list rather than a single command line, so paths
        /// containing spaces are passed through intact, and supports cancellation.
        /// </summary>
        /// <param name="withMessages">
        /// Returns what rclone said on its error stream as well, after what it printed. That is
        /// where it reports its own summaries, such as how many files a check found matching.
        /// </param>
        /// <param name="outputOnFailure">
        /// Given what rclone printed when it ends with a failure, for a command such as checksum that
        /// ends that way whenever it found a difference, and printed what it found.
        /// </param>
        private async Task<string> ExecuteCommand(
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken,
            bool withMessages = false,
            bool rootConfirmed = false,
            StringBuilder? outputOnFailure = null)
        {
            arguments = WithBandwidthLimit(arguments);

            // Nothing that names a place by a one-letter location name, which rclone reads as a
            // drive, and nothing that deletes the whole of a location or a drive unless the user
            // confirmed exactly that.
            DriveSync.WPF.Services.RcloneGuard.CheckArguments(arguments, rootConfirmed);

            // A command that moves file contents, an upload from the folder browser or a restore,
            // shares the speed limit with everything else DriveSync is moving, by way of its remote
            // control. On its own it used to take the whole limit beside a running sync.
            RcloneRemoteControl? control = null;
            if (arguments.Count > 0 && TransferVerbs.Contains(arguments[0]))
            {
                control = new RcloneRemoteControl();
                var withControl = arguments.ToList();
                control.AddArguments(withControl);
                arguments = withControl;
            }

            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = RcloneExecutable,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            foreach (var argument in arguments)
            {
                process.StartInfo.ArgumentList.Add(argument);
            }

            control?.AddEnvironment(process.StartInfo);

            var output = new StringBuilder();
            var error = new StringBuilder();

            process.OutputDataReceived += (sender, e) =>
            {
                if (e.Data != null)
                {
                    output.AppendLine(e.Data);
                }
            };
            process.ErrorDataReceived += (sender, e) =>
            {
                if (e.Data != null)
                {
                    // Where its remote control listens is for the coordinator, not part of what
                    // the command said.
                    if (control != null && (control.Notice(e.Data) || RcloneRemoteControl.IsServingLine(e.Data)))
                    {
                        return;
                    }

                    error.AppendLine(e.Data);
                }
            };

            try
            {
                process.Start();

                using var bandwidth = control == null
                    ? null
                    : DriveSync.WPF.Services.BandwidthCoordinator.Join(control, arguments[0], use: TransferUse(arguments));

                // Ended the moment the work is cancelled, on the cancelling thread, as a sync is.
                // Killing it only in the handler below waited for a continuation that never runs
                // when the cancelling is the application closing, and left rclone behind.
                using var cancellationKill = cancellationToken.Register(() => TryKillProcess(process));

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                await process.WaitForExitAsync(cancellationToken);

                if (process.ExitCode != 0)
                {
                    outputOnFailure?.Append(output);
                    throw new Exception("Command failed: " + Explain(error.ToString()));
                }

                return withMessages
                    ? (output.ToString().TrimEnd() + Environment.NewLine + error.ToString()).Trim()
                    : output.ToString().TrimEnd();
            }
            catch (OperationCanceledException)
            {
                TryKillProcess(process);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to execute rclone command: {Arguments}", CommandLog.Of(arguments));
                throw;
            }
        }

        /// <summary>The rclone commands that move file contents, and so are bound by the speed limits.</summary>
        private static readonly HashSet<string> TransferVerbs = new HashSet<string>(StringComparer.Ordinal)
        {
            "copy", "copyto", "move", "moveto", "copyurl"
        };

        /// <summary>
        /// The command with the speed limits added, when it moves file contents and has none of
        /// its own: uploads and downloads from the folder browser, copies and moves within a
        /// location, a download from a link, and a restore. They used to run at full speed
        /// whatever the settings said, which only syncs obeyed.
        /// </summary>
        private IReadOnlyList<string> WithBandwidthLimit(IReadOnlyList<string> arguments)
        {
            if (arguments.Count == 0 || !TransferVerbs.Contains(arguments[0]))
            {
                return arguments;
            }

            var withLimit = arguments.ToList();
            var settings = LoadSettingsOrNull();

            if (!withLimit.Contains("--bwlimit"))
            {
                AppendBandwidthArgument(withLimit, settings, TransferUse(withLimit));
            }

            AppendUploadTuning(withLimit, settings);
            return withLimit;
        }

        /// <summary>The form of limit a transfer command takes, from the two places it names.</summary>
        private static DriveSync.WPF.Services.BandwidthUse TransferUse(IReadOnlyList<string> arguments) =>
            arguments.Count >= 3
                ? DriveSync.WPF.Services.RemoteKinds.ForTransfer(arguments[1], arguments[2])
                : DriveSync.WPF.Services.BandwidthUse.Network;

        private static void TryKillProcess(Process process)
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
                // The process already exited on its own; nothing to clean up.
            }
        }

        /// <summary>Name and backend type of a configured remote.</summary>
        public async Task<RemoteInfo[]> ListRemoteDetails(CancellationToken cancellationToken = default)
        {
            try
            {
                var output = await ExecuteCommand(new[] { "listremotes", "--long" }, cancellationToken);
                var remotes = new List<RemoteInfo>();

                foreach (var line in output.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    // "Name:<spaces>type"
                    var colon = line.IndexOf(':');
                    if (colon <= 0)
                    {
                        continue;
                    }

                    var name = line.Substring(0, colon).Trim();
                    var type = line.Substring(colon + 1).Trim();
                    if (name.Length > 0)
                    {
                        remotes.Add(new RemoteInfo { Name = name, Type = type });
                    }
                }

                return remotes.ToArray();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to list remote details");
                throw;
            }
        }

        /// <summary>
        /// Creates a remote. Values for password style fields are handed over in the clear
        /// and rclone obscures them on the way into its config, which is what --obscure does;
        /// they are passed through ArgumentList so no shell ever sees them.
        /// </summary>
        /// <param name="attachToSignedInAccount">
        /// For providers that record which of the account's storage areas to open, points
        /// the new remote at the one belonging to the account that just signed in.
        /// </param>
        public async Task CreateRemote(
            string name,
            string type,
            IDictionary<string, string> options,
            bool attachToSignedInAccount = false,
            CancellationToken cancellationToken = default)
        {
            // rclone would read "f:" as drive F: whatever is stored under the name "f".
            if (DriveSync.WPF.Services.RcloneGuard.IsDriveLetterName(name))
            {
                throw new DriveSync.WPF.Services.RcloneGuardException(string.Format(
                    CultureInfo.CurrentCulture, LocalizationManager.Instance["RemoteNameDriveLetter"], name.Trim().ToUpperInvariant()));
            }

            var arguments = new List<string> { "config", "create", name, type };

            foreach (var option in options)
            {
                if (string.IsNullOrWhiteSpace(option.Value))
                {
                    continue;
                }
                arguments.Add(option.Key + "=" + option.Value);
            }

            arguments.Add("--obscure");

            if (attachToSignedInAccount)
            {
                // Stops rclone reopening the browser for a token that was just obtained.
                arguments.Add("config_refresh_token=false");
            }

            // --non-interactive stops rclone waiting on a prompt no one can answer.
            arguments.Add("--non-interactive");

            await ExecuteCommand(arguments, cancellationToken);

            if (attachToSignedInAccount)
            {
                await AttachToSignedInAccount(name, type, cancellationToken);
            }
        }

        /// <summary>
        /// Points a remote at the storage belonging to the account that has just signed in.
        ///
        /// OneDrive records which drive it opens, and that drive belongs to whichever
        /// account was signed in when it was recorded, so after signing in with a different
        /// account the location still points at the previous account's drive.
        ///
        /// rclone can be left to answer that question itself, but it must not be: asked
        /// which drive to use it takes the first one the account offers, and an account can
        /// offer several. On this user's account the first is a hidden system drive whose
        /// root cannot be read at all, which rclone then retries indefinitely, so the
        /// command never returns and the drive it chose would have been the wrong one.
        ///
        /// "me" is the signed in account's own drive, whoever that is. It is applied only
        /// when the recorded drive no longer works, and only kept when it does work, so a
        /// location that is already correct is never altered.
        /// </summary>
        private async Task AttachToSignedInAccount(
            string name,
            string type,
            CancellationToken cancellationToken)
        {
            if (!string.Equals(type, "onedrive", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var config = await GetRemoteConfig(name, cancellationToken);
            config.TryGetValue("drive_id", out var previous);

            // A location with no drive recorded cannot be opened at all, so there is nothing
            // to weigh up and nothing to lose by setting one.
            if (string.IsNullOrEmpty(previous))
            {
                await SetDriveId(name, "me", cancellationToken);
                return;
            }

            if (await CanReachRemote(name, cancellationToken))
            {
                return;
            }

            await SetDriveId(name, "me", cancellationToken);

            if (await CanReachRemote(name, cancellationToken))
            {
                _logger.LogInformation("{Remote} now opens the signed in account's own drive", name);
                return;
            }

            // Neither works, so the account is the problem rather than the drive. Put back
            // what was recorded instead of leaving a value of this application's choosing.
            await SetDriveId(name, previous, cancellationToken);
        }

        private async Task SetDriveId(string name, string driveId, CancellationToken cancellationToken)
        {
            await ExecuteCommand(
                new[] { "config", "update", name, "drive_id=" + driveId, "--non-interactive" },
                cancellationToken);
        }

        /// <summary>
        /// Whether a remote can actually be read.
        ///
        /// Asked twice, because rclone does not retry a failure to open the location itself:
        /// unlike a failure part way through a transfer, a moment of failing DNS is reported
        /// as unreachable immediately. This answer decides whether a working location's
        /// settings get rewritten, so one unlucky moment should not be enough to decide it.
        /// </summary>
        private async Task<bool> CanReachRemote(string name, CancellationToken cancellationToken)
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (attempt > 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
                }

                using var probe = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                probe.CancelAfter(TimeSpan.FromSeconds(60));

                try
                {
                    await ExecuteCommand(new[] { "lsf", name + ":", "--max-depth", "1" }, probe.Token);
                    return true;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    // Unreachable for now; the loop decides whether that was a one off.
                }
            }

            return false;
        }

        /// <summary>
        /// Signs out of a remote by emptying the credentials it has stored. The location
        /// itself stays configured, so a different account can be signed in afterwards.
        ///
        /// This cannot be done with rclone's "config disconnect", which asks the backend to
        /// revoke its token at the provider: hardly any backend implements that, and the
        /// ones the app offers answer "doesn't support Disconnect" instead of signing out.
        /// It is still worth attempting, since where it does work the token stops being
        /// valid at the provider as well, but the sign out cannot depend on it.
        /// </summary>
        public async Task SignOutRemote(
            string name,
            IEnumerable<string> keysToClear,
            CancellationToken cancellationToken = default)
        {
            var keys = keysToClear.ToArray();
            if (keys.Length == 0)
            {
                return;
            }

            try
            {
                using var revoke = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                revoke.CancelAfter(TimeSpan.FromSeconds(20));
                await ExecuteCommand(new[] { "config", "disconnect", name + ":" }, revoke.Token);
            }
            catch (Exception ex)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _logger.LogDebug(ex, "{Remote} could not revoke its sign in at the provider", name);
            }

            var arguments = new List<string> { "config", "update", name };

            foreach (var key in keys)
            {
                arguments.Add(key + "=");
            }

            // --no-obscure is what makes this work. Obscuring is applied to password fields
            // by default, and obscuring an empty string produces a value rather than none,
            // so the password would still count as set and the sign out would do nothing.
            arguments.Add("--no-obscure");
            arguments.Add("--non-interactive");

            await ExecuteCommand(arguments, cancellationToken);
        }

        /// <summary>Changes settings on an existing remote, leaving anything not supplied alone.</summary>
        public async Task UpdateRemote(
            string name,
            IDictionary<string, string> options,
            CancellationToken cancellationToken = default)
        {
            var arguments = new List<string> { "config", "update", name };

            foreach (var option in options)
            {
                if (string.IsNullOrWhiteSpace(option.Value))
                {
                    continue;
                }
                arguments.Add(option.Key + "=" + option.Value);
            }

            arguments.Add("--obscure");
            arguments.Add("--non-interactive");

            await ExecuteCommand(arguments, cancellationToken);
        }

        /// <summary>
        /// Settings of every configured remote.
        ///
        /// Read from "config dump" rather than "config show" because show masks password
        /// fields as "*** ENCRYPTED ***", which would make a password that has been cleared
        /// impossible to tell apart from one that is still set.
        /// </summary>
        public async Task<Dictionary<string, Dictionary<string, string>>> GetAllRemoteConfigs(
            CancellationToken cancellationToken = default)
        {
            var output = await ExecuteCommand(new[] { "config", "dump" }, cancellationToken);
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

            var start = output.IndexOf('{');
            var end = output.LastIndexOf('}');
            if (start < 0 || end <= start)
            {
                return result;
            }

            using var document = JsonDocument.Parse(output.Substring(start, end - start + 1));

            foreach (var remote in document.RootElement.EnumerateObject())
            {
                var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (var option in remote.Value.EnumerateObject())
                {
                    settings[option.Name] = option.Value.ValueKind == JsonValueKind.String
                        ? option.Value.GetString() ?? string.Empty
                        : option.Value.ToString();
                }

                result[remote.Name] = settings;
            }

            return result;
        }

        /// <summary>Current settings of one remote, for pre-filling an edit form.</summary>
        public async Task<Dictionary<string, string>> GetRemoteConfig(
            string name,
            CancellationToken cancellationToken = default)
        {
            var all = await GetAllRemoteConfigs(cancellationToken);

            return all.TryGetValue(name, out var settings)
                ? settings
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Runs the provider's sign in flow and returns the resulting token.
        ///
        /// rclone opens the account page in the default browser, serves a local callback and
        /// prints the token when the user has approved access. Driving it this way keeps the
        /// whole exchange inside the application: there is no prompt for anyone to answer and
        /// nothing for the user to copy anywhere.
        /// </summary>
        /// <summary>The fixed port rclone listens on for the provider's reply.</summary>
        private const int SignInCallbackPort = 53682;

        /// <summary>
        /// Ends a sign in left running from an earlier attempt.
        ///
        /// rclone receives the provider's reply on one fixed port, which cannot be changed
        /// because the address is registered with the provider. A sign in that was never
        /// finished, because the browser was closed or this application was, keeps that port
        /// for as long as it runs, and every later sign in then fails before it starts with
        /// "Only one usage of each socket address". Nothing frees it on its own, and because
        /// this application runs elevated its leftovers cannot be ended from an ordinary
        /// session either, so it has to clear them itself.
        /// </summary>
        public static void ClearAbandonedSignIn(ILogger logger = null)
        {
            foreach (var processId in ProcessesHoldingSignInPort())
            {
                try
                {
                    using var process = Process.GetProcessById(processId);

                    // Only ever rclone, and only because it is holding rclone's own sign in
                    // port. Anything else on that port is somebody else's business.
                    if (!process.ProcessName.Equals("rclone", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                    logger?.LogInformation(
                        "Closed a sign in left running from earlier (process {ProcessId})", processId);
                }
                catch (Exception ex)
                {
                    logger?.LogDebug(ex, "Could not close the earlier sign in ({ProcessId})", processId);
                }
            }
        }

        private static IEnumerable<int> ProcessesHoldingSignInPort()
        {
            var holders = new List<int>();

            try
            {
                using var netstat = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        // From Windows' own folder: a bare name is looked for in the current
                        // folder as well, and DriveSync can be started as an administrator.
                        FileName = Path.Combine(Environment.SystemDirectory, "NETSTAT.EXE"),
                        Arguments = "-ano -p tcp",
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }
                };

                netstat.Start();
                var output = netstat.StandardOutput.ReadToEnd();
                netstat.WaitForExit(5000);

                foreach (var line in output.Split('\n'))
                {
                    // "TCP  127.0.0.1:53682  0.0.0.0:0  LISTENING  1234". The state is in the
                    // language of Windows ("FIGYELÉS" in Hungarian), so it is told by the addresses
                    // instead: this port as the local one, and no other end, which is listening.
                    var columns = line.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    if (columns.Length < 5 ||
                        !columns[0].Equals("TCP", StringComparison.OrdinalIgnoreCase) ||
                        !columns[1].EndsWith(":" + SignInCallbackPort, StringComparison.Ordinal) ||
                        !columns[2].EndsWith(":0", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (int.TryParse(columns[columns.Length - 1], out int processId))
                    {
                        holders.Add(processId);
                    }
                }
            }
            catch (Exception)
            {
                // Without this list the sign in simply proceeds and may fail on the port,
                // which is no worse than before.
            }

            return holders;
        }

        public async Task<string> AuthorizeRemote(
            string type,
            string? clientId = null,
            string? clientSecret = null,
            CancellationToken cancellationToken = default)
        {
            // An unfinished sign in from earlier still holds the port this one needs.
            ClearAbandonedSignIn(_logger);

            var arguments = new List<string> { "authorize", type };

            // A remote set up against the user's own application registration has to be
            // reauthorised against that same one, or the provider refuses the request.
            if (!string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret))
            {
                arguments.Add(clientId!);
                arguments.Add(clientSecret!);
            }

            // Signing in happens at the user's pace in a browser, so the wait is long, but
            // it is not unbounded: an abandoned sign in would leave rclone running forever.
            using var signIn = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            signIn.CancelAfter(TimeSpan.FromMinutes(5));

            var output = await ExecuteCommand(arguments, signIn.Token);

            // The token is the JSON object in the output; rclone frames it with paste markers
            // that are meant for a human, so the braces are the reliable landmark.
            var start = output.IndexOf('{');
            var end = output.LastIndexOf('}');

            if (start < 0 || end <= start)
            {
                throw new Exception("The sign in did not return an access token.");
            }

            return output.Substring(start, end - start + 1);
        }

        /// <summary>
        /// How much room a location has. rclone reports this as JSON in bytes, and a backend
        /// that cannot say simply leaves a figure out, so every field is optional here.
        /// </summary>
        public async Task<RemoteSpace?> GetSpace(string remote, CancellationToken cancellationToken = default)
        {
            // An rsync server says nothing about its space.
            if (DriveSync.WPF.Services.RsyncServers.IsServerName(remote))
            {
                return null;
            }

            try
            {
                using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                bounded.CancelAfter(TimeSpan.FromSeconds(45));

                var output = await ExecuteCommand(
                    new[] { "about", remote + ":", "--json" }, bounded.Token);

                var start = output.IndexOf('{');
                var end = output.LastIndexOf('}');
                if (start < 0 || end <= start)
                {
                    return null;
                }

                using var document = JsonDocument.Parse(output.Substring(start, end - start + 1));
                var root = document.RootElement;

                long? Read(string name) =>
                    root.TryGetProperty(name, out var value) && value.TryGetInt64(out var number)
                        ? number
                        : (long?)null;

                var space = new RemoteSpace
                {
                    Total = Read("total"),
                    Used = Read("used"),
                    Free = Read("free"),
                    Trashed = Read("trashed")
                };

                return space.HasAnything ? space : null;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Plenty of backends have no notion of a quota. That is not a failure.
                _logger.LogDebug(ex, "No space information for {Remote}", remote);
                return null;
            }
        }

        /// <summary>
        /// Compares two places and reports what differs, without writing anything.
        ///
        /// The counts come from rclone's own summary lines rather than from the exit code,
        /// which only distinguishes "everything matched" from "something did not".
        /// </summary>
        public async Task<CheckOutcome> CompareDirectories(
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            CancellationToken cancellationToken = default,
            bool download = false,
            bool oneWay = false,
            AppSettings? settings = null,
            string? reportFile = null)
        {
            var source = $"{sourceRemote}:{sourcePath}";
            var target = $"{targetRemote}:{targetPath}";

            // Plain "check" compares checksums, and an encrypted location has none it can
            // compare with the files it came from: rclone then compares sizes alone, says so
            // only in passing, and a file changed without changing size reads as matching.
            // Tried against rclone 1.70.3: a byte changed in a file kept on an encrypted
            // location passed "check" and was caught by "cryptcheck", which encrypts each
            // file the same way and compares what the provider holds.
            if (!download)
            {
                var encrypted = await EncryptedSidesAsync(sourceRemote, targetRemote, cancellationToken);

                if (encrypted.Source != encrypted.Target)
                {
                    // rclone wants the encrypted side second; a check finds what is missing
                    // on either side, so the order changes nothing else.
                    // A one way check needs the source first, so it is only made this way round
                    // when the encrypted side is the destination, as it is for a backup.
                    if (!oneWay || encrypted.Target)
                    {
                        var crypt = await RunCheckAsync(
                            "cryptcheck",
                            encrypted.Target ? source : target,
                            encrypted.Target ? target : source,
                            IsRootPath(sourcePath) || IsRootPath(targetPath),
                            withDownload: false,
                            cancellationToken,
                            oneWay,
                            settings,
                            reportFile);

                        // Used only if it actually compared: a provider beneath the encryption
                        // that keeps no checksums of its own leaves cryptcheck nothing to compare,
                        // and the ordinary check below at least says so plainly.
                        if (crypt.Compared && crypt.Unhashed == 0 && !crypt.NoCommonHash)
                        {
                            // Run the other way round when the source is the encrypted side, so in
                            // its list "only in the first" and "only in the second" are the
                            // destination's and the source's: turned back, or a check reported
                            // what was missing at the destination as what was only there.
                            if (!encrypted.Target && !string.IsNullOrWhiteSpace(reportFile))
                            {
                                SwapSidesInReport(reportFile);
                            }

                            crypt.ContentCompared = true;
                            return crypt;
                        }
                    }
                }
            }

            var outcome = await RunCheckAsync(
                "check",
                source,
                target,
                IsRootPath(sourcePath) || IsRootPath(targetPath),
                download,
                cancellationToken,
                oneWay,
                settings,
                reportFile);

            outcome.ContentCompared = download || (!outcome.NoCommonHash && outcome.Unhashed == 0);
            return outcome;
        }

        /// <summary>
        /// Turns a comparison's list of differences the other way round: "+" (only in the first
        /// place given) and "-" (only in the second) swap; the rest stay. The list is a temporary
        /// file of DriveSync's own.
        /// </summary>
        internal static void SwapSidesInReport(string reportFile)
        {
            try
            {
                if (!File.Exists(reportFile))
                {
                    return;
                }

                var lines = File.ReadAllLines(reportFile)
                    .Select(line => line.Length >= 2 && line[1] == ' ' && (line[0] == '+' || line[0] == '-')
                        ? (line[0] == '+' ? "-" : "+") + line.Substring(1)
                        : line)
                    .ToArray();

                File.WriteAllLines(reportFile, lines);
            }
            catch (IOException)
            {
                // Left as it was; the counts are right either way.
            }
        }

        /// <summary>Whether each side is an encrypted location, directly or through a shortcut to one.</summary>
        private async Task<(bool Source, bool Target)> EncryptedSidesAsync(
            string sourceRemote,
            string targetRemote,
            CancellationToken cancellationToken)
        {
            try
            {
                var configs = await GetAllRemoteConfigs(cancellationToken);

                bool Encrypted(string remote, int depth)
                {
                    if (depth > 5 || !configs.TryGetValue(remote, out var config) ||
                        !config.TryGetValue("type", out var type))
                    {
                        return false;
                    }

                    if (string.Equals(type, "crypt", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    // A shortcut into an encrypted location is that location as far as rclone is
                    // concerned; one into a folder on this computer is not encrypted.
                    if (string.Equals(type, "alias", StringComparison.OrdinalIgnoreCase) &&
                        !DriveSync.WPF.Services.RemoteDefinitions.IsLocalFolder(type, config) &&
                        config.TryGetValue("remote", out var inner))
                    {
                        var colon = inner.IndexOf(':');
                        return colon > 0 && Encrypted(inner.Substring(0, colon), depth + 1);
                    }

                    return false;
                }

                return (Encrypted(sourceRemote, 0), Encrypted(targetRemote, 0));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not tell whether either place is encrypted");
                return (false, false);
            }
        }

        private async Task<CheckOutcome> RunCheckAsync(
            string verb,
            string first,
            string second,
            bool atRoot,
            bool withDownload,
            CancellationToken cancellationToken,
            bool oneWay = false,
            AppSettings? settings = null,
            string? reportFile = null)
        {
            var outcome = new CheckOutcome();
            string output;

            // Checked with the same filters a sync uses. Without them every file a sync leaves
            // out on purpose, a temporary file, one over the size limit, one older than the age
            // limit, the folder of kept files, was reported as a difference, and a backup that
            // was exactly right read as one that was not.
            var arguments = new List<string>
            {
                verb,
                first,
                second,
                "--checkers", "8"
            };

            if (withDownload)
            {
                // Reads every file from both sides and compares the contents themselves: slow,
                // and the only way to compare places that share no kind of checksum.
                arguments.Add("--download");
            }

            if (oneWay)
            {
                // Only what the source holds: a file kept only at the destination, as a copy
                // leaves them, is not a fault in the backup.
                arguments.Add("--one-way");
            }

            if (!string.IsNullOrWhiteSpace(reportFile))
            {
                // One line per file, saying what was found, for a list of the differences.
                arguments.Add("--combined");
                arguments.Add(reportFile);
            }

            if (atRoot)
            {
                arguments.Add("--filter");
                arguments.Add("- /" + ReplacedFolderName + "/**");
            }

            // A schedule's own filters when it has them, so a check leaves out what its sync does.
            settings ??= LoadSettingsOrNull();
            if (settings != null)
            {
                AppendFilterArguments(arguments, settings, oneWay: true);
                AppendAgeArguments(arguments, settings);
            }

            try
            {
                // rclone reports its counts on its error stream, which a run that found
                // everything matching would otherwise drop: the window then said every check
                // that passed had found "0 files" identical.
                output = await ExecuteCommand(arguments, cancellationToken, withMessages: true);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // A difference is reported as a failure, so its text is the result here.
                output = ex.Message;
            }

            ReadCheckOutput(output, outcome);
            return outcome;
        }

        /// <summary>Reads the counts out of what rclone check or cryptcheck said.</summary>
        public static void ReadCheckOutput(string output, CheckOutcome outcome)
        {
            foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var matching = Regex.Match(line, @"(\d+) matching files");
                if (matching.Success)
                {
                    outcome.Matching = int.Parse(matching.Groups[1].Value, CultureInfo.InvariantCulture);
                    outcome.Compared = true;
                }

                var differences = Regex.Match(line, @"(\d+) differences found");
                if (differences.Success)
                {
                    outcome.Differences = int.Parse(differences.Groups[1].Value, CultureInfo.InvariantCulture);
                    outcome.Compared = true;
                }

                var missing = Regex.Match(line, @"(\d+) files missing");
                if (missing.Success) outcome.Missing += int.Parse(missing.Groups[1].Value, CultureInfo.InvariantCulture);

                var errors = Regex.Match(line, @"(\d+) errors while checking");
                if (errors.Success) outcome.Errors = int.Parse(errors.Groups[1].Value, CultureInfo.InvariantCulture);

                // Files only their sizes could be compared for: rclone says so, and then counts
                // them among the matching ones.
                var unhashed = Regex.Match(line, @"(\d+) hashes could not be checked");
                if (unhashed.Success) outcome.Unhashed = int.Parse(unhashed.Groups[1].Value, CultureInfo.InvariantCulture);

                if (line.IndexOf("No common hash found", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    outcome.NoCommonHash = true;
                }
            }

            outcome.Detail = FirstLine(output);
        }

        /// <summary>A link anyone can open. Not every provider offers them.</summary>
        public async Task<string?> CreateShareLink(
            string remote,
            string path,
            CancellationToken cancellationToken = default,
            string? expire = null)
        {
            try
            {
                var arguments = new List<string> { "link", $"{remote}:{path}" };

                if (!string.IsNullOrWhiteSpace(expire))
                {
                    // Honoured by the providers that can limit a link's life; the others hand
                    // back a link that does not expire, which the caller says plainly.
                    arguments.Add("--expire");
                    arguments.Add(expire.Trim());
                }

                var output = await ExecuteCommand(arguments, cancellationToken);

                var link = output
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault(l => l.StartsWith("http", StringComparison.OrdinalIgnoreCase));

                return link?.Trim();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No share link available for {Remote}:{Path}", remote, path);
                return null;
            }
        }

        public async Task<UrlCopyResult> CopyFromUrl(
            string remote,
            string folder,
            string url,
            string? fileName,
            CancellationToken cancellationToken = default)
        {
            // One attempt: a missing name or a page that is not there does not improve by being
            // asked again, and rclone's usual three tries made each refusal take three times as
            // long to arrive.
            var common = new[] { "--no-clobber", "--retries", "1" };

            async Task<UrlCopyResult> Attempt(IEnumerable<string> arguments, string? knownName)
            {
                try
                {
                    var output = await ExecuteCommand(arguments.Concat(common).ToList(), cancellationToken);

                    var printed = output
                        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(l => l.Trim())
                        .LastOrDefault(l => l.Length > 0);

                    return new UrlCopyResult { FileName = knownName ?? printed ?? string.Empty };
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    var message = ex.Message;

                    if (message.IndexOf("already exist", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return new UrlCopyResult { NameTaken = true, FileName = knownName };
                    }

                    if (message.IndexOf("name wasn't found in url", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        message.IndexOf("filename not found in the Content-Disposition", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return new UrlCopyResult { NeedsName = true };
                    }

                    return new UrlCopyResult
                    {
                        Error = MostTellingLine(message.Replace("Command failed:", string.Empty)).Trim()
                    };
                }
            }

            if (!string.IsNullOrWhiteSpace(fileName))
            {
                var destination = string.IsNullOrEmpty(folder?.Trim('/'))
                    ? fileName.Trim()
                    : folder!.Trim('/') + "/" + fileName.Trim();

                return await Attempt(
                    new[] { "copyurl", url, BuildRemotePath(remote, destination) },
                    fileName.Trim());
            }

            // The name in the address first. Asking the web server instead is the fallback, not
            // the rule: with --header-filename rclone fails outright when the server does not
            // name the file, which most addresses that end in a file name do not need it to.
            var byAddress = await Attempt(
                new[] { "copyurl", url, BuildRemotePath(remote, folder ?? string.Empty), "--auto-filename", "--print-filename" },
                null);

            if (!byAddress.NeedsName)
            {
                return byAddress;
            }

            return await Attempt(
                new[]
                {
                    "copyurl", url, BuildRemotePath(remote, folder ?? string.Empty),
                    "--auto-filename", "--header-filename", "--print-filename"
                },
                null);
        }

        public async Task<ProviderHistoryKind> GetProviderHistoryKind(
            string remote, CancellationToken cancellationToken = default)
        {
            try
            {
                var config = await GetRemoteConfig(remote, cancellationToken);

                if (!config.TryGetValue("type", out var type))
                {
                    return ProviderHistoryKind.None;
                }

                return type.ToLowerInvariant() switch
                {
                    "drive" => ProviderHistoryKind.Trash,
                    "b2" => ProviderHistoryKind.Versions,
                    "s3" => ProviderHistoryKind.Versions,
                    _ => ProviderHistoryKind.None
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not tell what {Remote} keeps of earlier files", remote);
                return ProviderHistoryKind.None;
            }
        }

        /// <summary>
        /// The location seen through the provider's history: its trash, or its earlier versions.
        ///
        /// Given as a connection string, "remote,option=true:path", which rclone reads as the
        /// same location with one setting changed for this command only. The setting is not
        /// written to the configuration, and the location's own view is not affected.
        /// </summary>
        private static string HistoryPath(string remote, ProviderHistoryKind kind, string path)
        {
            var option = kind == ProviderHistoryKind.Trash ? "trashed_only" : "versions";
            return BuildRemotePath(remote + "," + option + "=true", path);
        }

        // How rclone names an earlier version: the moment it was replaced, put before the
        // extension, as in "report-v2025-03-01-142500-000.pdf".
        private static readonly Regex VersionName = new Regex(
            @"^(?<base>.+)-v(?<at>\d{4}-\d{2}-\d{2}-\d{6}-\d{3})(?<ext>\.[^./]*)?$",
            RegexOptions.Compiled);

        public async Task<IReadOnlyList<ProviderHistoryItem>> ListProviderHistory(
            string remote,
            string folder,
            ProviderHistoryKind kind,
            CancellationToken cancellationToken = default)
        {
            if (kind == ProviderHistoryKind.None)
            {
                return Array.Empty<ProviderHistoryItem>();
            }

            var output = await ExecuteCommand(
                new[] { "lsjson", HistoryPath(remote, kind, folder), "--recursive", "--files-only" },
                cancellationToken);

            var start = output.IndexOf('[');
            var end = output.LastIndexOf(']');
            if (start < 0 || end <= start)
            {
                return Array.Empty<ProviderHistoryItem>();
            }

            var entries = JsonSerializer.Deserialize<List<LsJsonEntry>>(
                output.Substring(start, end - start + 1), LsJsonOptions) ?? new List<LsJsonEntry>();

            var items = new List<ProviderHistoryItem>();

            foreach (var entry in entries)
            {
                // The folder of kept files is this application's own, not something deleted.
                if (entry.Path.StartsWith(ReplacedFolderName + "/", StringComparison.Ordinal))
                {
                    continue;
                }

                var item = new ProviderHistoryItem
                {
                    ListedPath = entry.Path,
                    OriginalPath = entry.Path,
                    Size = entry.Size,
                    Modified = ParseRcloneTime(entry.ModTime)
                };

                if (kind == ProviderHistoryKind.Versions)
                {
                    // Listed with versions shown, the current files appear too, under their own
                    // names. Only the earlier versions are history.
                    var slash = entry.Path.LastIndexOf('/');
                    var directory = slash >= 0 ? entry.Path.Substring(0, slash + 1) : string.Empty;
                    var match = VersionName.Match(slash >= 0 ? entry.Path.Substring(slash + 1) : entry.Path);

                    if (!match.Success)
                    {
                        continue;
                    }

                    item.OriginalPath = directory + match.Groups["base"].Value + match.Groups["ext"].Value;

                    if (DateTime.TryParseExact(
                            match.Groups["at"].Value,
                            "yyyy-MM-dd-HHmmss-fff",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                            out var replaced))
                    {
                        item.VersionTime = new DateTimeOffset(replaced, TimeSpan.Zero);
                    }
                }

                items.Add(item);
            }

            return items
                .OrderBy(i => i.OriginalPath, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(i => i.VersionTime ?? i.Modified)
                .ToList();
        }

        public async Task<string> RestoreFromProviderHistory(
            string remote,
            string folder,
            ProviderHistoryItem item,
            ProviderHistoryKind kind,
            CancellationToken cancellationToken = default)
        {
            string Under(string relative) =>
                string.IsNullOrEmpty(folder?.Trim('/')) ? relative : folder!.Trim('/') + "/" + relative;

            var source = HistoryPath(remote, kind, Under(item.ListedPath));
            var target = Under(item.OriginalPath);

            if (kind == ProviderHistoryKind.Trash)
            {
                // A deleted file comes back beside whatever now has its name, never over it:
                // that file may be the newer work.
                var slash = target.LastIndexOf('/');
                var directory = slash >= 0 ? target.Substring(0, slash + 1) : string.Empty;
                var name = slash >= 0 ? target.Substring(slash + 1) : target;
                var dot = name.LastIndexOf('.');
                var stem = dot > 0 ? name.Substring(0, dot) : name;
                var extension = dot > 0 ? name.Substring(dot) : string.Empty;

                var candidate = target;
                for (var attempt = 1; await EntryExists(remote, candidate, cancellationToken); attempt++)
                {
                    if (attempt > 50)
                    {
                        throw new InvalidOperationException("No free name to restore " + target + " under");
                    }

                    var label = LocalizationManager.Instance["RestoredSuffix"];
                    candidate = directory + stem + (attempt == 1
                        ? $" ({label})"
                        : $" ({label} {attempt.ToString(CultureInfo.InvariantCulture)})") + extension;
                }

                target = candidate;
            }

            // An earlier version is copied over the current file, which becomes an earlier
            // version in its turn; nothing is lost on storage that keeps versions.
            await ExecuteCommand(
                new[] { "copyto", source, BuildRemotePath(remote, target) },
                cancellationToken);

            return target;
        }

        /// <summary>Whether anything is at a path, asked without listing the folder around it.</summary>
        private async Task<bool> EntryExists(string remote, string path, CancellationToken cancellationToken)
        {
            try
            {
                var output = await ExecuteCommand(
                    new[] { "lsjson", "--stat", BuildRemotePath(remote, path) }, cancellationToken);

                return output.TrimStart().StartsWith("{", StringComparison.Ordinal);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                // "object not found" and "directory not found" both mean it is free.
                return false;
            }

            // Anything else, the connection dropping for one, says nothing about whether the name
            // is taken, and is passed on: taken for free, the restore wrote over what had it.
        }

        /// <summary>Empties the provider's recycle bin, on providers that keep one.</summary>
        public async Task EmptyTrash(string remote, CancellationToken cancellationToken = default)
        {
            await ExecuteCommand(new[] { "cleanup", remote + ":" }, cancellationToken);

            // What was in the bin is not known file by file, so it is listed as the bin itself.
            RecordDeletion(
                new DriveSync.WPF.Services.DeletionDetails { Job = DriveSync.WPF.Services.DeletionJob.EmptyTrash },
                remote, string.Empty, DriveSync.WPF.Services.DeletionHow.Deleted);
        }

        /// <summary>
        /// Reports files kept under the same name in the same folder, which some providers
        /// allow. Listing only: nothing is renamed or removed, because deciding which copy
        /// to keep is the user's call and not a side effect of looking.
        /// </summary>
        public async Task<IReadOnlyList<DuplicateSet>> FindDuplicates(
            string remote, string path, CancellationToken cancellationToken = default)
        {
            var output = await ExecuteCommand(
                new[] { "dedupe", "--dedupe-mode", "list", $"{remote}:{path}" },
                cancellationToken);

            var sets = new List<DuplicateSet>();
            DuplicateSet? current = null;

            foreach (var raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.TrimEnd();

                // rclone prints the name, then its copies indented beneath it.
                if (line.StartsWith("  ", StringComparison.Ordinal) && current != null)
                {
                    current.Copies.Add(line.Trim());
                    continue;
                }

                var name = line.Trim().TrimEnd(':');
                if (string.IsNullOrWhiteSpace(name) || name.Contains("NOTICE") || name.Contains("ERROR"))
                {
                    continue;
                }

                current = new DuplicateSet { Name = name };
                sets.Add(current);
            }

            return sets.Where(s => s.Copies.Count > 1).ToList();
        }

        /// <summary>
        /// What each folder directly under this path adds up to, largest first. Built from a
        /// single recursive listing, so it costs one pass rather than one call per folder.
        /// </summary>
        public async Task<IReadOnlyList<FolderUsage>> GetFolderUsage(
            string remote, string path, CancellationToken cancellationToken = default)
        {
            var arguments = new List<string>
            {
                "lsjson", BuildRemotePath(remote, path),
                "--recursive", "--files-only", "--no-modtime"
            };

            var output = await ExecuteCommand(arguments, cancellationToken);

            var start = output.IndexOf('[');
            var end = output.LastIndexOf(']');
            if (start < 0 || end <= start)
            {
                return new List<FolderUsage>();
            }

            var totals = new Dictionary<string, FolderUsage>(StringComparer.OrdinalIgnoreCase);

            using var document = JsonDocument.Parse(output.Substring(start, end - start + 1));
            foreach (var element in document.RootElement.EnumerateArray())
            {
                var itemPath = element.TryGetProperty("Path", out var p) ? p.GetString() ?? string.Empty : string.Empty;
                var size = element.TryGetProperty("Size", out var s) && s.TryGetInt64(out var bytes) ? bytes : 0;

                var separator = itemPath.IndexOf('/');
                var folder = separator > 0 ? itemPath.Substring(0, separator) : string.Empty;

                if (!totals.TryGetValue(folder, out var usage))
                {
                    usage = new FolderUsage { Name = folder };
                    totals[folder] = usage;
                }

                usage.Bytes += size > 0 ? size : 0;
                usage.Files++;
            }

            return totals.Values.OrderByDescending(u => u.Bytes).ToList();
        }

        public async Task DeleteRemote(string name, CancellationToken cancellationToken = default)
        {
            await ExecuteCommand(new[] { "config", "delete", name }, cancellationToken);
        }

        /// <summary>
        /// Checks that a remote can actually be reached, which is how an expired OAuth token
        /// is surfaced before the user tries to sync with it.
        /// </summary>
        public async Task<string?> TestRemote(string name, CancellationToken cancellationToken = default)
        {
            try
            {
                await ExecuteCommand(
                    new[] { "lsf", name + ":", "--max-depth", "1", "--retries", "1", "--low-level-retries", "1" },
                    cancellationToken);
                return null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return FirstLine(ex.Message);
            }
        }

        /// <summary>
        /// Attaches an account to a remote, replacing whichever one it used before. rclone
        /// opens the provider's page in the default browser; the account approved there is
        /// the one the location then uses, which is how a different account is picked.
        ///
        /// Only the token is written here, and --non-interactive makes rclone stop rather
        /// than carry on into the questions it would otherwise ask about the account. What
        /// those questions would change is handled afterwards, and deliberately not by
        /// rclone's own default answers.
        /// </summary>
        public async Task SignInRemote(string name, string type, CancellationToken cancellationToken = default)
        {
            var existing = await GetRemoteConfig(name, cancellationToken);
            existing.TryGetValue("client_id", out var clientId);
            existing.TryGetValue("client_secret", out var clientSecret);

            var token = await AuthorizeRemote(type, clientId, clientSecret, cancellationToken);

            await ExecuteCommand(
                new[]
                {
                    "config", "update", name,
                    "token=" + token,
                    "config_refresh_token=false",
                    "--non-interactive"
                },
                cancellationToken);

            await AttachToSignedInAccount(name, type, cancellationToken);
        }

        /// <summary>
        /// Picks the line of rclone's output that says what went wrong. Its first line is
        /// often a NOTICE about something else entirely, so reporting that one told the user
        /// to check a redirect URL when the real problem was a port already in use.
        /// </summary>
        private static readonly Regex LogPrefix = new Regex(
            @"^\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2}\s+[A-Z]+\s*:\s*", RegexOptions.Compiled);

        private static readonly Regex ColourCodes = new Regex(@"\x1b\[[0-9;]*m", RegexOptions.Compiled);

        /// <summary>
        /// The one line of rclone's output that says what went wrong, without its timestamp,
        /// level or colouring.
        ///
        /// A sync from the window runs with rclone's fullest output, whose first line is only
        /// the version and the command. Taking the first line, as the failure message used to,
        /// told the user "rclone: Version v1.75.1 starting with parameters" instead of, for
        /// instance, that every file had changed. rclone ends a failed run with a summary line,
        /// "Failed to ... last error was ...", which is preferred; then the first error.
        /// </summary>
        public static string MostTellingLine(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
            {
                return string.Empty;
            }

            var lines = output
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => ColourCodes.Replace(l, string.Empty).Trim())
                .Where(l => l.Length > 0)
                .ToList();

            if (lines.Count == 0)
            {
                return string.Empty;
            }

            bool IsQuiet(string l) => l.Contains(" DEBUG ") || l.Contains(" INFO ");

            var chosen =
                lines.FirstOrDefault(l => l.IndexOf("Fatal error", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? lines.LastOrDefault(l => !IsQuiet(l) && l.IndexOf("Failed to", StringComparison.Ordinal) >= 0)
                ?? lines.FirstOrDefault(l => l.Contains(" ERROR ") || l.Contains("ERROR :"))
                ?? lines.FirstOrDefault(l => l.IndexOf("Failed to", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? lines.FirstOrDefault(l => !IsQuiet(l))
                ?? lines[0];

            chosen = LogPrefix.Replace(chosen, string.Empty);

            var marker = chosen.IndexOf("Fatal error:", StringComparison.OrdinalIgnoreCase);
            if (marker >= 0)
            {
                chosen = chosen.Substring(marker + "Fatal error:".Length);
            }

            return chosen.Trim();
        }

        private static string Explain(string errorOutput) => MostTellingLine(errorOutput);

        private static string FirstLine(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return string.Empty;
            }

            var line = message
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?
                .Trim() ?? message.Trim();

            return line.Length > 240 ? line.Substring(0, 240) + "..." : line;
        }

        /// <summary>
        /// Translates the user's saved settings into rclone flags.
        ///
        /// Only values that differ from rclone's own defaults produce a flag, so a default
        /// configuration issues exactly the command it did before these settings were
        /// honoured. Settings with no unambiguous rclone equivalent are deliberately left
        /// out rather than guessed at, because the wrong flag changes what a sync does to
        /// the user's files. Preserving permissions and timestamps fell in that group and
        /// the settings for them have been removed instead of being left to look useful.
        /// </summary>
        private void AppendSettingsArguments(
            List<string> arguments, SyncType syncType, AppSettings? settings = null, DriveSync.WPF.Services.BandwidthUse use = default)
        {
            // A broken settings file must not stop a sync; rclone's defaults apply instead.
            settings ??= LoadSettingsOrNull();
            if (settings == null)
            {
                return;
            }

            // Concurrency, buffering, retrying and speed: the same for every command.
            AppendTransportArguments(arguments, settings, use);

            // rclone defaults every one of these to off, so they appear only when switched on.
            if (settings.UseServerModTime) arguments.Add("--use-server-modtime");

            // How a changed file is told apart: by size and time unless one of these is chosen.
            if (settings.CompareSize) arguments.Add("--size-only");
            else if (settings.Checksum) arguments.Add("--checksum");

            if (settings.NeverOverwriteNewer) arguments.Add("--update");

            // Following renames is something only a mirror does; with a copy or a move rclone
            // ignores it and says so as an error in the log of every run.
            if (settings.TrackRenames && syncType == SyncType.Mirror) arguments.Add("--track-renames");

            if (settings.ModifyWindowSeconds > 0)
            {
                arguments.Add("--modify-window");
                arguments.Add(settings.ModifyWindowSeconds.ToString(CultureInfo.InvariantCulture) + "s");
            }

            // Only a mirror removes files at the destination, so the cap belongs to it.
            if (settings.MaxDeleteLimit > 0 && syncType == SyncType.Mirror)
            {
                arguments.Add("--max-delete");
                arguments.Add(settings.MaxDeleteLimit.ToString(CultureInfo.InvariantCulture));
            }

            // --ignore-times is never passed: it makes every run transfer every file again, and
            // it used to be read from a setting labelled as if it compared modification times.
            if (settings.IgnoreExisting) arguments.Add("--ignore-existing");

            // Not listing the destination is for a copy or a move of a few files into a large
            // place; a mirror has to list it to know what to delete, and rclone, ignoring it
            // there, logged an error on every mirror.
            if (settings.NoTraverse && syncType != SyncType.Mirror) arguments.Add("--no-traverse");
            if (settings.CreateEmptyDirs) arguments.Add("--create-empty-src-dirs");

            // --delete-empty-src-dirs exists only on "rclone move". Passing it to sync or
            // copy makes rclone reject the entire command, which would break every sync.
            if (settings.DeleteEmptyDirs && syncType == SyncType.Move)
            {
                arguments.Add("--delete-empty-src-dirs");
            }

            AppendMoreOptions(arguments, settings, oneWay: true);
            AppendFilterArguments(arguments, settings, oneWay: true);
        }

        /// <summary>
        /// The rest of what rclone can do that the settings ask for. A two way sync gets only
        /// those that do not change which files it sees or what it would do with them, since it
        /// compares each run with its own record of the last.
        /// </summary>
        internal static void AppendMoreOptions(List<string> arguments, AppSettings settings, bool oneWay)
        {
            if (settings.PreserveMetadata) arguments.Add("--metadata");

            switch (settings.LinkHandling)
            {
                case "follow": arguments.Add("--copy-links"); break;
                case "keep": arguments.Add("--links"); break;
                case "skip": arguments.Add("--skip-links"); break;
            }

            if (settings.ServerSideAcrossAccounts) arguments.Add("--server-side-across-configs");

            switch (settings.GoogleDocsAs)
            {
                case "office": arguments.Add("--drive-export-formats"); arguments.Add("docx,xlsx,pptx,svg"); break;
                case "open": arguments.Add("--drive-export-formats"); arguments.Add("odt,ods,odp,svg"); break;
                case "pdf": arguments.Add("--drive-export-formats"); arguments.Add("pdf"); break;
                case "skip": arguments.Add("--drive-skip-gdocs"); break;
            }

            if (settings.SkipDriveShortcuts) arguments.Add("--drive-skip-shortcuts");

            if (!oneWay)
            {
                return;
            }

            var order = settings.TransferOrder switch
            {
                "smallest" => "size,ascending",
                "largest" => "size,descending",
                "newest" => "modtime,descending",
                "oldest" => "modtime,ascending",
                _ => null
            };

            if (order != null)
            {
                arguments.Add("--order-by");
                arguments.Add(order);
            }

            if (settings.NeverChangeExisting) arguments.Add("--immutable");
            if (settings.FixNameCase) arguments.Add("--fix-case");
        }

        /// <summary>
        /// Sends whatever a sync would overwrite or delete to a dated folder instead.
        ///
        /// The folder has to sit outside the part of the remote being written to, or rclone
        /// refuses the whole command, so it is placed at the root of the destination remote.
        /// A destination that is itself the root therefore has nowhere safe to put it, and
        /// the sync runs without the backup rather than failing.
        /// </summary>
        private void AppendBackupDirArgument(
            List<string> arguments,
            SyncType syncType,
            string targetRemote,
            string targetPath,
            string? folderName = null,
            AppSettings? settings = null)
        {
            settings ??= LoadSettingsOrNull();
            if (settings == null)
            {
                return;
            }

            // A copy is included: it removes nothing, but it does write over a file at the
            // destination that changed at the source, and that older version was lost. A two way
            // sync keeps its files with arguments of its own; see BuildTwoWayArguments.
            // A folder on this computer keeps them whatever the setting says: deleted there by
            // rclone, a file is gone for good, and on some drives within the minute.
            var keepHere = settings.BackupReplacedFiles || DriveSync.WPF.Services.RemoteKinds.IsLocal(targetRemote);
            if (!keepHere || syncType == SyncType.TwoWay)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(targetPath) || targetPath.Trim() == "/")
            {
                _logger.LogWarning(
                    "Keeping replaced files was requested, but {Remote} is being written to at its root, " +
                    "so there is nowhere outside the sync to put them; continuing without it",
                    targetRemote);
                return;
            }

            // A run started by hand files what it replaced under today's date. A scheduled
            // run cannot: the arguments of a scheduled task are fixed when it is created, so
            // a date written there would be the date it was set up, for ever. Those runs are
            // filed under the name of the schedule instead, which is at least as easy to
            // recognise in the restore window.
            // One folder per run, to the second. A folder per day collected the files of every
            // sync that wrote to this location that day, whichever folder each was writing to,
            // and a restore then put all of them into the one place the user chose.
            var folder = folderName ?? DateTime.Now.ToString(RunFolderFormat, CultureInfo.InvariantCulture);

            arguments.Add("--backup-dir");
            arguments.Add($"{targetRemote}:{ReplacedFolderName}/{folder}");
        }

        /// <summary>Where replaced files are kept, at the root of the destination remote.</summary>
        public const string ReplacedFolderName = "DriveSync replaced files";

        /// <summary>
        /// The ending that marks a kept folder as the versions a restore moved out of the
        /// way, as opposed to the ones a sync did. The date in front of it is the moment of
        /// the restore, so these sort among the others by when they happened.
        /// </summary>
        public const string BeforeRestoreSuffix = " before-restore";

        /// <summary>How the folder of a run started by hand is named: the moment it started.</summary>
        public const string RunFolderFormat = "yyyy-MM-dd HH-mm-ss";

        /// <summary>
        /// Where the records of where kept files came from are written, inside the kept files'
        /// folder. The leading dot keeps it out of the list of restore points.
        /// </summary>
        public const string KeptRecordsFolder = ".records";

        /// <summary>
        /// The user's own rules about which files to leave out or keep to, written as rclone
        /// filter rules in a fixed order.
        ///
        /// rclone applies the first rule that matches, but the order in which it reads
        /// separate --include and --exclude flags is not defined; it says so in the log, as an
        /// error, whenever both are given. That made the rule protecting the kept files
        /// unreliable: an include rule such as "*.txt" could claim a kept text file first, and
        /// a mirror into the root then deleted it. As filter rules the order is exactly as
        /// written, the protection first. An include rule still means "only these", which is
        /// what rclone's own --include adds silently at the end and what is written out here.
        /// </summary>
        /// <summary>Files operating systems leave in folders, which nobody means to sync.</summary>
        private static readonly string[] SystemFilePatterns =
        {
            "Thumbs.db", "desktop.ini", ".DS_Store", "$RECYCLE.BIN/**", "System Volume Information/**"
        };

        /// <summary>Files programs keep while a document is open, and throw away afterwards.</summary>
        private static readonly string[] TemporaryFilePatterns =
        {
            // The last of these is what a transfer stopped part way leaves behind: rclone writes
            // to "name.1a2b3c4d.partial" and renames it once the whole file has arrived. Carrying
            // on with the run clears it up, but one that is paused and never carried on would
            // otherwise leave it to be taken for a file in its own right by a later sync.
            "*.tmp", "~$*", ".~lock.*#", "*.partial"
        };

        private static void AppendFilterArguments(List<string> arguments, AppSettings settings, bool oneWay)
        {
            // A folder marked with a file of the chosen name is left out. One way syncs and checks
            // only: a two way sync looks for the marker on each side apart, so marking a folder on
            // one side made it look deleted there, and the other side's copy was deleted to match.
            if (oneWay && !string.IsNullOrWhiteSpace(settings.ExcludeIfPresent))
            {
                arguments.Add("--exclude-if-present");
                arguments.Add(settings.ExcludeIfPresent.Trim());
            }

            // The ready made exclusions go first among the user's rules, as rules of their
            // own, so a pattern typed by hand cannot bring them back in by accident.
            var presets = (settings.ExcludeSystemFiles ? SystemFilePatterns : Array.Empty<string>())
                .Concat(settings.ExcludeTemporaryFiles ? TemporaryFilePatterns : Array.Empty<string>());

            foreach (var pattern in presets)
            {
                arguments.Add("--filter");
                arguments.Add("- " + pattern);
            }

            if (settings.MaxFileSizeMb > 0)
            {
                // A size limit is a filter too: a file left out for its size is neither
                // copied nor, in a mirror, deleted at the destination.
                arguments.Add("--max-size");
                arguments.Add(settings.MaxFileSizeMb.ToString(CultureInfo.InvariantCulture) + "M");
            }

            if (settings.MinFileSizeKb > 0)
            {
                // The same holds for the smallest size: a file left out is not deleted either.
                arguments.Add("--min-size");
                arguments.Add(settings.MinFileSizeKb.ToString(CultureInfo.InvariantCulture) + "K");
            }

            foreach (var pattern in settings.ExcludedPaths.Where(p => !string.IsNullOrWhiteSpace(p)))
            {
                arguments.Add("--filter");
                arguments.Add("- " + pattern.Trim());
            }

            var includes = settings.IncludedPaths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();

            foreach (var pattern in includes)
            {
                arguments.Add("--filter");
                arguments.Add("+ " + pattern.Trim());
            }

            if (includes.Count > 0)
            {
                arguments.Add("--filter");
                arguments.Add("- **");
            }
        }

        private AppSettings? LoadSettingsOrNull()
        {
            try
            {
                return AppSettings.Load();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not load settings; running with rclone defaults");
                return null;
            }
        }

        private static bool IsRootPath(string path) =>
            string.IsNullOrWhiteSpace(path) || path.Trim().Trim('/').Length == 0;

        /// <summary>
        /// Whether a run deletes across the whole of a location or a drive: a mirror into one, or
        /// a two way sync with either side one.
        /// </summary>
        public static bool CoversWholePlace(
            SyncType syncType, string sourceRemote, string sourcePath, string targetRemote, string targetPath) =>
            syncType switch
            {
                SyncType.Mirror => DriveSync.WPF.Services.RcloneGuard.IsRoot(targetRemote, targetPath),
                SyncType.TwoWay => DriveSync.WPF.Services.RcloneGuard.IsRoot(sourceRemote, sourcePath) ||
                                   DriveSync.WPF.Services.RcloneGuard.IsRoot(targetRemote, targetPath),
                _ => false
            };

        /// <summary>
        /// Whether what a sync replaces or deletes at this place is kept aside rather than lost:
        /// when the setting says so, and always for a folder on this computer, where nothing
        /// else would bring it back. Not at a location's top level, which has no room outside
        /// the sync to keep it in.
        /// </summary>
        public static bool KeepsReplaced(AppSettings? settings, string remote, string path) =>
            !IsRootPath(path) &&
            ((settings?.BackupReplacedFiles ?? false) || DriveSync.WPF.Services.RemoteKinds.IsLocal(remote));

        /// <summary>
        /// Writes down where a sync is writing, if the sync is one that keeps what it replaces.
        ///
        /// Which folder the files are kept in is read back out of the arguments the sync is
        /// about to run with, so there is one place that decides it and nothing here that can
        /// drift from it.
        /// </summary>
        public async Task RecordKeptDestination(
            IReadOnlyList<string> syncArguments,
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            string? scheduleName = null)
        {
            // A one way sync keeps files at its destination. A two way sync keeps them on both
            // sides, and the files kept on the source side belong in the source folder: there the
            // source is where a restore puts them back, and the destination is where they came from.
            var list = syncArguments.ToList();

            await RecordKept(list, "--backup-dir", targetRemote, targetPath, sourceRemote, sourcePath);
            await RecordKept(list, "--backup-dir2", targetRemote, targetPath, sourceRemote, sourcePath);
            await RecordKept(list, "--backup-dir1", sourceRemote, sourcePath, targetRemote, targetPath);

            async Task RecordKept(
                List<string> arguments, string flag, string keptRemote, string keptPath, string otherRemote, string otherPath)
            {
                try
                {
                    var at = arguments.IndexOf(flag);
                    if (at < 0 || at + 1 >= arguments.Count)
                    {
                        return;
                    }

                    var marker = ":" + ReplacedFolderName + "/";
                    var value = arguments[at + 1];
                    var start = value.IndexOf(marker, StringComparison.Ordinal);
                    if (start < 0)
                    {
                        return;
                    }

                    await WriteKeptRecord(
                        keptRemote,
                        value.Substring(start + marker.Length),
                        new KeptRecord
                        {
                            DestinationRemote = keptRemote,
                            DestinationPath = (keptPath ?? string.Empty).Trim('/'),
                            SourceRemote = otherRemote,
                            SourcePath = (otherPath ?? string.Empty).Trim('/'),
                            Mode = syncType.ToString(),
                            ScheduleName = scheduleName ?? string.Empty,
                            Created = DateTime.Now
                        });
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not record where kept files on {Remote} belong", keptRemote);
                }
            }
        }

        private async Task WriteKeptRecord(string remote, string folderName, KeptRecord record)
        {
            var local = Path.Combine(Path.GetTempPath(), "DriveSync-record-" + Guid.NewGuid().ToString("N") + ".json");

            try
            {
                await File.WriteAllTextAsync(local, JsonSerializer.Serialize(record));

                await ExecuteCommand(
                    new[]
                    {
                        "copyto",
                        local,
                        BuildRemotePath(remote, $"{ReplacedFolderName}/{KeptRecordsFolder}/{folderName}.json")
                    },
                    CancellationToken.None);
            }
            finally
            {
                try
                {
                    File.Delete(local);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Could not remove the temporary record {Path}", local);
                }
            }
        }

        /// <summary>
        /// When a folder of kept files was made, read from its name: a run's folder carries
        /// the moment it started, a restore's the moment of the restore, and an older daily
        /// folder its day, counted from the end of that day so it is never removed early.
        /// Null for a name that carries no date.
        /// </summary>
        public static DateTime? KeptFolderTime(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            var bare = name.EndsWith(BeforeRestoreSuffix, StringComparison.Ordinal)
                ? name.Substring(0, name.Length - BeforeRestoreSuffix.Length)
                : name;

            if (DateTime.TryParseExact(bare, RunFolderFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
            {
                return at;
            }

            if (DateTime.TryParseExact(bare, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                return day.AddDays(1);
            }

            return null;
        }

        public async Task DeleteKeptFolder(string remote, string folderName, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(folderName) || folderName.StartsWith(".", StringComparison.Ordinal) ||
                folderName.Contains('/'))
            {
                // Only ever one restore point, never the records or anything above it.
                throw new ArgumentException("Not a folder of kept files: " + folderName, nameof(folderName));
            }

            await RemoveAsync(
                remote, $"{ReplacedFolderName}/{folderName}", isDirectory: true,
                DriveSync.WPF.Services.DeletionJob.KeptCleanup, interactive: false, cancellationToken);

            try
            {
                await ExecuteCommand(
                    new[]
                    {
                        "deletefile",
                        BuildRemotePath(remote, $"{ReplacedFolderName}/{KeptRecordsFolder}/{folderName}.json")
                    },
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Older folders have no record; nothing to remove.
                _logger.LogDebug(ex, "No record to remove for {Folder}", folderName);
            }
        }

        public async Task<IReadOnlyList<string>> FindKeptFoldersOlderThan(
            string remote, int days, CancellationToken cancellationToken = default)
        {
            var old = new List<string>();

            if (days <= 0)
            {
                return old;
            }

            RemoteEntry[] entries;
            try
            {
                entries = await ListEntries(remote, ReplacedFolderName, true, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Nothing kept on this location, or it cannot be read; either way nothing to remove.
                _logger.LogDebug(ex, "No kept files to look over on {Remote}", remote);
                return old;
            }

            var cutoff = DateTime.Now.AddDays(-days);

            foreach (var entry in entries.Where(e => e.IsDir && !e.Name.StartsWith(".", StringComparison.Ordinal)))
            {
                var made = KeptFolderTime(entry.Name);

                if (made == null)
                {
                    // A schedule's folder from before each run had its own: its age is only
                    // known if its record says when it was written.
                    var record = await ReadKeptRecord(remote, entry.Name, cancellationToken);
                    if (record != null && record.Created > DateTime.MinValue)
                    {
                        made = record.Created;
                    }
                }

                if (made != null && made < cutoff)
                {
                    old.Add(entry.Name);
                }
            }

            return old;
        }

        /// <summary>
        /// Keeps the kept files within the user's retention setting.
        ///
        /// Run after every sync that could have added to them, on the location the sync wrote
        /// to. Without it every sync with "keep replaced files" on left a folder behind for
        /// good, and a nightly schedule filled the account a little more each night with
        /// nothing in the application to say why.
        /// </summary>
        public async Task<int> PruneKeptFiles(string remote, CancellationToken cancellationToken = default)
        {
            try
            {
                var settings = AppSettings.Load();

                // Nothing is kept on an rsync server, so there is nothing to tidy there.
                if (string.IsNullOrWhiteSpace(remote) || DriveSync.WPF.Services.RsyncServers.IsServerName(remote))
                {
                    return 0;
                }

                await PruneOrphanRecords(remote, cancellationToken);

                if (settings.KeepReplacedDays <= 0)
                {
                    return 0;
                }

                var removed = 0;

                foreach (var folder in await FindKeptFoldersOlderThan(remote, settings.KeepReplacedDays, cancellationToken))
                {
                    try
                    {
                        await DeleteKeptFolder(remote, folder, cancellationToken);
                        removed++;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogWarning(ex, "Could not remove the old kept folder {Folder} on {Remote}", folder, remote);
                    }
                }

                if (removed > 0)
                {
                    _logger.LogInformation(
                        "Removed {Count} kept folder(s) older than {Days} days on {Remote}",
                        removed, settings.KeepReplacedDays, remote);
                }

                return removed;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not tidy the kept files on {Remote}", remote);
                return 0;
            }
        }

        /// <summary>
        /// Removes the records of runs that, in the end, replaced nothing. A record is written
        /// before a run starts, since a run cut short must still say where its files belong, so
        /// a run that kept nothing left its record behind with no folder, one more after every
        /// such run. Only records more than a day old go, so a run still going keeps its own.
        /// </summary>
        private async Task PruneOrphanRecords(string remote, CancellationToken cancellationToken)
        {
            try
            {
                RemoteEntry[] records;
                try
                {
                    records = await ListEntries(remote, $"{ReplacedFolderName}/{KeptRecordsFolder}", false, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    return;
                }

                var folders = (await ListEntries(remote, ReplacedFolderName, true, cancellationToken))
                    .Where(e => e.IsDir)
                    .Select(e => e.Name)
                    .ToHashSet(StringComparer.Ordinal);

                var cutoff = DateTime.Now.AddDays(-1);

                foreach (var record in records.Where(e => !e.IsDir && e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
                {
                    var folder = record.Name.Substring(0, record.Name.Length - ".json".Length);
                    var made = KeptFolderTime(folder);

                    if (folders.Contains(folder) || made == null || made > cutoff)
                    {
                        continue;
                    }

                    await ExecuteCommand(
                        new[] { "deletefile", BuildRemotePath(remote, $"{ReplacedFolderName}/{KeptRecordsFolder}/{record.Name}") },
                        cancellationToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "Could not tidy the records of kept files on {Remote}", remote);
            }
        }

        public async Task<KeptRecord?> ReadKeptRecord(
            string remote,
            string folderName,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var text = await ExecuteCommand(
                    new[]
                    {
                        "cat",
                        BuildRemotePath(remote, $"{ReplacedFolderName}/{KeptRecordsFolder}/{folderName}.json")
                    },
                    cancellationToken);

                var start = text.IndexOf('{');
                var end = text.LastIndexOf('}');

                return start < 0 || end <= start
                    ? null
                    : JsonSerializer.Deserialize<KeptRecord>(text.Substring(start, end - start + 1));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Folders made before records were kept have none, which is ordinary.
                _logger.LogDebug(ex, "No record for {Folder} on {Remote}", folderName, remote);
                return null;
            }
        }

        /// <summary>
        /// Puts kept files back.
        ///
        /// This is deliberately not a sync with the user's settings, which is what it used to
        /// be. Two of those settings exist to stop a newer file being overwritten, and a
        /// restore is precisely the act of putting an older file over a newer one: with
        /// either of them on, it skipped every replaced file and still reported success.
        /// Only the settings about how to transfer are passed.
        ///
        /// And it does not simply overwrite. The current version of anything being replaced
        /// is moved into a folder of its own beside the kept ones first, so a restore that
        /// turns out to be wrong can be undone from the same window. Without that, the one
        /// window meant for getting files back was the one place a file could be lost for good.
        /// </summary>
        public async Task<RestoreOutcome> RestoreKeptFiles(
            string remote,
            string keptPath,
            string destinationPath,
            CancellationToken cancellationToken = default)
        {
            var setAside = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)
                           + BeforeRestoreSuffix;
            var setAsidePath = ReplacedFolderName + "/" + setAside;

            var arguments = new List<string>
            {
                "copy",
                BuildRemotePath(remote, keptPath),
                BuildRemotePath(remote, destinationPath),
                "--backup-dir",
                BuildRemotePath(remote, setAsidePath)
            };

            // Into the top of a location the folder of kept files lies inside the destination,
            // and rclone refuses the restore ("destination and parameter to --backup-dir mustn't
            // overlap") unless that folder is left out, which it should be anyway.
            if (IsRootPath(destinationPath))
            {
                arguments.Add("--filter");
                arguments.Add("- /" + ReplacedFolderName + "/**");
            }

            AppendTransportArguments(
                arguments, null,
                DriveSync.WPF.Services.RemoteKinds.ForTransfer(BuildRemotePath(remote, keptPath), BuildRemotePath(remote, destinationPath)));

            _logger.LogInformation(
                "Restoring {Kept} into {Destination} on {Remote}", keptPath, destinationPath, remote);

            await ExecuteCommand(arguments, cancellationToken);

            // rclone only creates the folder if something actually had to be moved, so its
            // absence simply means nothing was in the way.
            var outcome = new RestoreOutcome();
            try
            {
                var moved = await GetFolderUsage(remote, setAsidePath, cancellationToken);
                outcome.SetAsideFiles = moved.Sum(u => u.Files);
                outcome.SetAsideFolder = outcome.SetAsideFiles > 0 ? setAside : string.Empty;

                if (outcome.SetAsideFiles > 0)
                {
                    // What a restore moved aside belongs where the restore wrote, so undoing
                    // it can put those files straight back without asking where.
                    await WriteKeptRecord(remote, setAside, new KeptRecord
                    {
                        DestinationRemote = remote,
                        DestinationPath = destinationPath.Trim('/'),
                        SourceRemote = remote,
                        SourcePath = keptPath,
                        Mode = "Restore",
                        Created = DateTime.Now
                    });
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "Nothing was moved aside by the restore");
            }

            return outcome;
        }

        /// <summary>
        /// The settings that say how to move data rather than what to move: how many files
        /// at once, how hard to retry, how much bandwidth to use. These mean the same to every
        /// rclone command, unlike the ones that decide what counts as changed.
        /// </summary>
        private void AppendTransportArguments(
            List<string> arguments, AppSettings? settings = null, DriveSync.WPF.Services.BandwidthUse use = default)
        {
            settings ??= LoadSettingsOrNull();
            if (settings == null)
            {
                return;
            }

            // AppSettings clamps these to sane ranges, and the shipped defaults are rclone's own,
            // so passing them always changes nothing until the user does. Two way syncs and
            // restores are given them as well: the buffer, memory mapping, fast listing and the
            // retry settings used to reach one way syncs only.
            arguments.Add("--transfers");
            arguments.Add(settings.MaxTransfers.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--checkers");
            arguments.Add(settings.CheckerThreads.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--buffer-size");
            arguments.Add(settings.BufferSize.ToString(CultureInfo.InvariantCulture) + "M");
            arguments.Add("--retries");
            arguments.Add(settings.RetryCount.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--low-level-retries");
            arguments.Add(settings.LowLevelRetries.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--contimeout");
            arguments.Add(settings.ConnectTimeout.ToString(CultureInfo.InvariantCulture) + "s");
            arguments.Add("--timeout");
            arguments.Add(settings.IdleTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + "s");
            arguments.Add("--multi-thread-streams");
            arguments.Add(settings.MultiThreadStreams.ToString(CultureInfo.InvariantCulture));

            if (settings.TpsLimit > 0)
            {
                arguments.Add("--tpslimit");
                arguments.Add(settings.TpsLimit.ToString(CultureInfo.InvariantCulture));
            }

            if (settings.UseMmap) arguments.Add("--use-mmap");
            if (settings.FastList) arguments.Add("--fast-list");

            AppendUploadTuning(arguments, settings);
            AppendBandwidthArgument(arguments, settings, use);
        }

        /// <summary>
        /// Bigger pieces for large uploads to Google Drive, OneDrive and Dropbox, when asked for:
        /// rclone's own are small, which costs a request per piece. Each is held in memory while it
        /// is sent, for each file sent at once. Given to every transfer; each provider reads its own.
        /// </summary>
        private static void AppendUploadTuning(List<string> arguments, AppSettings? settings)
        {
            if (settings?.FasterLargeUploads != true || arguments.Contains("--drive-chunk-size"))
            {
                return;
            }

            arguments.Add("--drive-chunk-size");
            arguments.Add("64M");

            // OneDrive takes multiples of 320 KiB: 50 MiB is 160 of them.
            arguments.Add("--onedrive-chunk-size");
            arguments.Add("50M");

            // Dropbox takes less than 150 MiB.
            arguments.Add("--dropbox-chunk-size");
            arguments.Add("128M");
        }

        /// <summary>
        /// The speed limits, as the settings set them: upload and download apart, perhaps only
        /// during certain hours, a limit of their own on a metered connection, or a timetable
        /// written out by hand. Everything that moves files is given it, not only syncs: an
        /// upload from the folder browser, an open folder and a share used to ignore the limits.
        /// </summary>
        private void AppendBandwidthArgument(
            List<string> arguments, AppSettings? settings = null, DriveSync.WPF.Services.BandwidthUse use = default)
        {
            settings ??= LoadSettingsOrNull();

            // In the form this transfer takes: none between disks in this computer, which a limit
            // used to slow as much as an upload; upload and download apart for cloud storage.
            var limit = DriveSync.WPF.Services.Bandwidth.StartingArgument(settings, use);
            if (!string.IsNullOrWhiteSpace(limit))
            {
                arguments.Add("--bwlimit");
                arguments.Add(limit);
            }
        }

        /// <summary>
        /// Everything rclone needs to carry out one transfer, the user's settings included.
        ///
        /// This is public because a scheduled sync is run by Windows, not by this
        /// application, and it has to be given the same arguments. Without them a sync
        /// running while nobody is watching had none of the safeguards of one started by
        /// hand: no limit on how much it could delete, no copy kept of what it replaced,
        /// none of the bandwidth or transfer settings. The unattended run is the one where
        /// those matter most.
        /// </summary>
        public IReadOnlyList<string> BuildSyncArguments(
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            bool dryRun = false,
            string? backupFolderName = null,
            bool twoWayFirstRun = false,
            AppSettings? settings = null,
            bool twoWayForce = false)
        {
            // A schedule can bring settings of its own; anything else uses the user's.
            settings ??= LoadSettingsOrNull();

            if (syncType == SyncType.TwoWay)
            {
                return BuildTwoWayArguments(
                    sourceRemote,
                    sourcePath,
                    targetRemote,
                    targetPath,
                    dryRun,
                    twoWayFirstRun,
                    settings,
                    twoWayForce,
                    backupFolderName);
            }

            var commandVerb = syncType switch
            {
                SyncType.Mirror => "sync",
                SyncType.Backup => "copy",
                SyncType.Move => "move",
                _ => "sync"
            };

            var arguments = new List<string>
            {
                commandVerb,
                $"{sourceRemote}:{sourcePath}",
                $"{targetRemote}:{targetPath}"
            };

            if (dryRun)
            {
                // rclone reports everything it would have done and changes nothing.
                arguments.Add("--dry-run");
            }

            // The kept files live at the root of a location. A mirror into that root saw them
            // as something the source did not have and deleted every one of them, the copies
            // of other syncs included; a sync out of the root copied them along as ordinary
            // files. Excluding the folder leaves it alone in both directions. It goes first,
            // because rclone applies the first rule that matches and the user's own include
            // rules could otherwise claim those files before this one is reached.
            if (IsRootPath(sourcePath) || IsRootPath(targetPath))
            {
                arguments.Add("--filter");
                arguments.Add("- /" + ReplacedFolderName + "/**");
            }

            AppendSettingsArguments(
                arguments, syncType, settings,
                DriveSync.WPF.Services.RemoteKinds.ForTransfer($"{sourceRemote}:{sourcePath}", $"{targetRemote}:{targetPath}"));

            if (settings != null)
            {
                AppendAgeArguments(arguments, settings);
            }

            // How much one run may move, or for how long. One way runs only: a two way sync cut
            // short would have to compare everything again. A trial run moves nothing.
            if (!dryRun)
            {
                arguments.AddRange(DriveSync.WPF.Services.Bandwidth.RunLimitArguments(settings));
            }

            AppendBackupDirArgument(arguments, syncType, targetRemote, targetPath, backupFolderName, settings);

            return arguments;
        }

        /// <summary>
        /// The age limits, for one way syncs and checks only.
        ///
        /// Not for a two way sync: bisync compares each listing with the one it kept from last
        /// time, and a file that merely aged out of the window between runs would look to it as
        /// though it had been deleted.
        /// </summary>
        private static void AppendAgeArguments(List<string> arguments, AppSettings settings)
        {
            if (settings.MaxAgeDays > 0)
            {
                arguments.Add("--max-age");
                arguments.Add(settings.MaxAgeDays.ToString(CultureInfo.InvariantCulture) + "d");
            }

            if (settings.MinAgeMinutes > 0)
            {
                arguments.Add("--min-age");
                arguments.Add(settings.MinAgeMinutes.ToString(CultureInfo.InvariantCulture) + "m");
            }
        }

        /// <summary>
        /// What rclone is asked for a two way sync, which is deliberately not the same set of
        /// settings as a one way one.
        ///
        /// bisync is a different command with its own rules. Keeping replaced files is
        /// expressed differently there, and its limit on deletions is a percentage rather
        /// than a count, so passing this application's number would read as a percentage and
        /// quietly remove the protection instead of applying it. Only the settings that mean
        /// the same thing to bisync are passed, and its own safeguards are left in place.
        /// </summary>
        private List<string> BuildTwoWayArguments(
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            bool dryRun,
            bool firstRun,
            AppSettings? settings,
            bool force = false,
            string? backupFolderName = null)
        {
            var arguments = new List<string>
            {
                "bisync",
                $"{sourceRemote}:{sourcePath}",
                $"{targetRemote}:{targetPath}"
            };

            if (force)
            {
                // Goes past rclone's refusal when every file on one side changed, which it
                // treats as a sign that something is wrong. Only ever after the user has been
                // told that and said to go on.
                arguments.Add("--force");
            }

            if (dryRun)
            {
                arguments.Add("--dry-run");
            }

            if (firstRun)
            {
                // Makes the two sides match and writes down the result, so that from then on
                // rclone can tell a file that was added from one that was deleted. It is
                // asked for explicitly, by the user, once per pair of places.
                arguments.Add("--resync");
            }

            // The kept files at the root of a location are left alone, as by a one way sync: a two
            // way sync of a whole location used to carry them across to the other side. A new
            // rule like this one was checked not to make an existing pair delete anything.
            if (IsRootPath(sourcePath) || IsRootPath(targetPath))
            {
                arguments.Add("--filter");
                arguments.Add("- /" + ReplacedFolderName + "/**");
            }

            AppendTransportArguments(
                arguments, settings,
                DriveSync.WPF.Services.RemoteKinds.ForTransfer($"{sourceRemote}:{sourcePath}", $"{targetRemote}:{targetPath}"));

            if (settings != null)
            {
                // Network drives that record times a second or two out made unchanged files look
                // changed to a two way sync as much as to a one way one.
                if (settings.ModifyWindowSeconds > 0)
                {
                    arguments.Add("--modify-window");
                    arguments.Add(settings.ModifyWindowSeconds.ToString(CultureInfo.InvariantCulture) + "s");
                }

                AppendMoreOptions(arguments, settings, oneWay: false);
                AppendFilterArguments(arguments, settings, oneWay: false);
                AppendConflictArguments(arguments, settings);
                AppendTwoWayBackupArguments(
                    arguments, sourceRemote, sourcePath, targetRemote, targetPath, backupFolderName, settings);
            }

            return arguments;
        }

        /// <summary>
        /// Keeps what a two way sync overwrites or deletes, on each side, in the same dated folder
        /// at the root of that location as a one way sync uses. "Keep replaced files" used to leave
        /// two way syncs out without saying so. A side being synced at its root has nowhere
        /// outside the sync to put them, and goes without, as a one way sync does.
        /// </summary>
        private void AppendTwoWayBackupArguments(
            List<string> arguments,
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            string? folderName,
            AppSettings settings)
        {
            // Each side on this computer keeps them whatever the setting says, as a one way sync does.
            var keepAtSource = settings.BackupReplacedFiles || DriveSync.WPF.Services.RemoteKinds.IsLocal(sourceRemote);
            var keepAtTarget = settings.BackupReplacedFiles || DriveSync.WPF.Services.RemoteKinds.IsLocal(targetRemote);

            if (!keepAtSource && !keepAtTarget)
            {
                return;
            }

            var folder = folderName ?? DateTime.Now.ToString(RunFolderFormat, CultureInfo.InvariantCulture);

            if (keepAtSource && !IsRootPath(sourcePath))
            {
                arguments.Add("--backup-dir1");
                arguments.Add($"{sourceRemote}:{ReplacedFolderName}/{folder}");
            }

            if (keepAtTarget && !IsRootPath(targetPath))
            {
                arguments.Add("--backup-dir2");
                arguments.Add($"{targetRemote}:{ReplacedFolderName}/{folder}");
            }

            if ((keepAtSource && IsRootPath(sourcePath)) || (keepAtTarget && IsRootPath(targetPath)))
            {
                _logger.LogWarning(
                    "Keeping replaced files was requested, but a side of this two way sync is a location's root, " +
                    "so there is nowhere outside the sync to put that side's files; continuing without them there");
            }
        }

        /// <summary>
        /// How a file changed on both sides is settled, when the user has chosen a rule.
        ///
        /// Without one, rclone keeps both versions as name.conflict1 and name.conflict2 and the
        /// application asks which to keep. With one, the winner keeps the name and the other
        /// version is either kept beside it, as name.conflict1, or deleted. When the rule finds
        /// no winner, two versions changed at the very same moment, rclone keeps both whatever
        /// was asked, so they still arrive as a pair to be settled by hand; that was checked
        /// against rclone 1.75.1, and is why the suffix is left at rclone's own.
        /// </summary>
        private static void AppendConflictArguments(List<string> arguments, AppSettings settings)
        {
            var rule = settings.TwoWayConflictRule;

            if (string.IsNullOrEmpty(rule) ||
                string.Equals(rule, "none", StringComparison.Ordinal) ||
                Array.IndexOf(AppSettings.TwoWayConflictRules, rule) < 0)
            {
                return;
            }

            arguments.Add("--conflict-resolve");
            arguments.Add(rule);
            arguments.Add("--conflict-loser");
            arguments.Add(settings.TwoWayKeepLoser ? "num" : "delete");
        }

        /// <summary>
        /// Whether a two way sync stopped because it has never been run for these two places
        /// and has no record of their previous state to compare against.
        /// </summary>
        /// <summary>
        /// Whether a two way sync stopped because every file on one side had changed, which
        /// rclone refuses to act on without being told to.
        /// </summary>
        public static bool TwoWayAllChanged(string message) =>
            !string.IsNullOrEmpty(message) &&
            message.IndexOf("all files were changed", StringComparison.OrdinalIgnoreCase) >= 0;

        private static readonly Regex ConflictName = new Regex(@"^(.*)\.conflict(\d+)$", RegexOptions.Compiled);

        public async Task<IReadOnlyList<TwoWayConflict>> FindTwoWayConflicts(
            string remote, string path, CancellationToken cancellationToken = default)
        {
            // Listed after the run rather than read out of its output, because how rclone
            // words the rename differs between kinds of storage and the files do not.
            var output = await ExecuteCommand(
                new[]
                {
                    "lsjson", BuildRemotePath(remote, path),
                    "--recursive", "--files-only",
                    "--include", "*.conflict[0-9]*"
                },
                cancellationToken);

            var start = output.IndexOf('[');
            var end = output.LastIndexOf(']');
            if (start < 0 || end <= start)
            {
                return Array.Empty<TwoWayConflict>();
            }

            var versions = new Dictionary<string, Dictionary<string, (long Size, DateTimeOffset? Modified)>>(StringComparer.Ordinal);

            using var document = JsonDocument.Parse(output.Substring(start, end - start + 1));
            foreach (var element in document.RootElement.EnumerateArray())
            {
                var itemPath = element.TryGetProperty("Path", out var p) ? p.GetString() ?? string.Empty : string.Empty;
                var match = ConflictName.Match(itemPath);
                if (!match.Success)
                {
                    continue;
                }

                var size = element.TryGetProperty("Size", out var s) && s.TryGetInt64(out var bytes) ? bytes : 0;
                DateTimeOffset? modified = element.TryGetProperty("ModTime", out var m) &&
                                           DateTimeOffset.TryParse(m.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)
                    ? when
                    : null;

                if (!versions.TryGetValue(match.Groups[1].Value, out var byNumber))
                {
                    byNumber = new Dictionary<string, (long, DateTimeOffset?)>();
                    versions[match.Groups[1].Value] = byNumber;
                }

                byNumber[match.Groups[2].Value] = (size, modified);
            }

            // Only the pairs rclone makes for one conflict can be settled here. Anything
            // numbered otherwise, from a conflict on top of an unsettled one, is left as it is.
            return versions
                .Where(v => v.Value.ContainsKey("1") && v.Value.ContainsKey("2"))
                .OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase)
                .Select(v => new TwoWayConflict
                {
                    Path = v.Key,
                    FirstSize = v.Value["1"].Size,
                    FirstModified = v.Value["1"].Modified,
                    SecondSize = v.Value["2"].Size,
                    SecondModified = v.Value["2"].Modified
                })
                .ToList();
        }

        public async Task ResolveTwoWayConflict(
            string firstRemote,
            string firstPath,
            string secondRemote,
            string secondPath,
            string conflictPath,
            bool keepFirst,
            CancellationToken cancellationToken = default)
        {
            var keep = keepFirst ? ".conflict1" : ".conflict2";
            var drop = keepFirst ? ".conflict2" : ".conflict1";

            // The same change on both sides, so the next two way sync finds them already
            // alike and has nothing to decide.
            foreach (var (remote, root) in new[] { (firstRemote, firstPath), (secondRemote, secondPath) })
            {
                var basePath = string.IsNullOrEmpty(root?.Trim('/'))
                    ? conflictPath
                    : root!.Trim('/') + "/" + conflictPath;

                await ExecuteCommand(
                    new[] { "moveto", BuildRemotePath(remote, basePath + keep), BuildRemotePath(remote, basePath) },
                    cancellationToken);

                await RemoveAsync(
                    remote, basePath + drop, isDirectory: false,
                    DriveSync.WPF.Services.DeletionJob.Conflict, interactive: true, cancellationToken);
            }
        }

        /// <summary>
        /// Removes something DriveSync itself decided to remove, an old folder of kept files or the
        /// losing version of a conflict, and lists it. On this computer by way of the Recycle Bin
        /// when the drive has one; otherwise as before, with rclone.
        /// </summary>
        private async Task RemoveAsync(
            string remote,
            string path,
            bool isDirectory,
            string job,
            bool interactive,
            CancellationToken cancellationToken)
        {
            long? bytes = null;
            int? files = null;

            try
            {
                var counted = await CountFiles(remote, path, cancellationToken);
                bytes = counted.Bytes;
                files = isDirectory ? (int)Math.Min(int.MaxValue, counted.Files) : null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "Could not count what is about to be removed at {Remote}:{Path}", remote, path);
            }

            var details = new DriveSync.WPF.Services.DeletionDetails { Job = job, Bytes = bytes, Files = files, Interactive = interactive };

            // Read again first if the last read of rclone's settings did not have it, so a folder
            // on this computer is not taken for cloud storage and removed past the Recycle Bin.
            KnowsKindOf(remote);

            var onThisComputer = DriveSync.WPF.Services.RemoteKinds.IsLocal(remote)
                ? DriveSync.WPF.Services.RemoteKinds.WindowsPathOf(remote, path)
                : null;

            if (onThisComputer != null && (File.Exists(onThisComputer) || Directory.Exists(onThisComputer)))
            {
                var outcome = await DriveSync.WPF.Services.RecycleBin.SendAsync(onThisComputer, interactive);
                if (outcome == DriveSync.WPF.Services.RecycleOutcome.Recycled)
                {
                    RecordDeletion(details, remote, path, DriveSync.WPF.Services.DeletionHow.Recycled);
                    return;
                }

                if (outcome == DriveSync.WPF.Services.RecycleOutcome.Declined)
                {
                    throw new OperationCanceledException();
                }
            }

            await ExecuteCommand(
                new[] { isDirectory ? "purge" : "deletefile", BuildRemotePath(remote, path) },
                cancellationToken);

            RecordDeletion(details, remote, path, DriveSync.WPF.Services.DeletionHow.Deleted);
        }

        public static bool NeedsTwoWayFirstRun(string message) =>
            !string.IsNullOrEmpty(message) &&
            message.IndexOf("--resync", StringComparison.OrdinalIgnoreCase) >= 0;

        public async Task<DriveSync.WPF.Services.SyncPreview> PreviewSync(
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            IProgress<SyncProgress> progress,
            CancellationToken cancellationToken,
            bool twoWayFirstRun = false)
        {
            // Kept files go to the root of each location, so a side synced at its root keeps none.
            // A folder on this computer always keeps them.
            var settings = LoadSettingsOrNull();
            var keptAtSource = KeepsReplaced(settings, sourceRemote, sourcePath);
            var keptAtTarget = KeepsReplaced(settings, targetRemote, targetPath);

            if (syncType == SyncType.TwoWay)
            {
                var twoWayLog = await SyncDirectories(
                    sourceRemote, sourcePath, targetRemote, targetPath, syncType, progress, cancellationToken,
                    dryRun: true, twoWayFirstRun: twoWayFirstRun);

                return DriveSync.WPF.Services.SyncChanges.FromTwoWayLog(twoWayLog, keptAtSource, keptAtTarget);
            }

            var report = Path.Combine(Path.GetTempPath(), "DriveSync-preview-" + Guid.NewGuid().ToString("N") + ".txt");

            try
            {
                var log = await SyncDirectories(
                    sourceRemote, sourcePath, targetRemote, targetPath, syncType, progress, cancellationToken,
                    dryRun: true, reportFile: report, ignoreDeleteLimit: true);

                var lines = File.Exists(report) ? await File.ReadAllLinesAsync(report, cancellationToken) : Array.Empty<string>();

                return DriveSync.WPF.Services.SyncChanges.FromReport(lines, syncType, keptAtTarget, log);
            }
            finally
            {
                try
                {
                    File.Delete(report);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Could not remove the trial run's list {Path}", report);
                }
            }
        }

        public async Task<string> SyncDirectories(
            string sourceRemote,
            string sourcePath,
            string targetRemote,
            string targetPath,
            SyncType syncType,
            IProgress<SyncProgress> progress,
            CancellationToken cancellationToken,
            bool dryRun = false,
            bool twoWayFirstRun = false,
            bool twoWayForce = false,
            string? reportFile = null,
            bool ignoreDeleteLimit = false,
            bool rootConfirmed = false,
            IReadOnlyList<string>? extraArguments = null)
        {
            var sourceFullPath = $"{sourceRemote}:{sourcePath}";
            var targetFullPath = $"{targetRemote}:{targetPath}";

            // A mirror deletes at its destination and a two way sync on both sides; over the whole
            // of a location or a drive, only once the user has typed its name. A trial run deletes
            // nothing and is always allowed.
            if (!dryRun && !rootConfirmed && CoversWholePlace(syncType, sourceRemote, sourcePath, targetRemote, targetPath))
            {
                throw new DriveSync.WPF.Services.RcloneGuardException(string.Format(
                    CultureInfo.CurrentCulture,
                    LocalizationManager.Instance["GuardRootSync"],
                    syncType == SyncType.TwoWay && DriveSync.WPF.Services.RcloneGuard.IsRoot(sourceRemote, sourcePath)
                        ? sourceFullPath
                        : targetFullPath));
            }

            var commandVerb = syncType switch
            {
                SyncType.Mirror => "sync",
                SyncType.Backup => "copy",
                SyncType.Move => "move",
                SyncType.TwoWay => "bisync",
                _ => "sync"
            };

            // Passed through ArgumentList rather than a hand-quoted command line: a path
            // ending in a backslash used to escape its own closing quote and merge into the
            // next argument, which could send the transfer somewhere else entirely.
            var arguments = BuildSyncArguments(
                sourceRemote, sourcePath, targetRemote, targetPath, syncType,
                dryRun, null, twoWayFirstRun, null, twoWayForce).ToList();

            // Such as the full copy a run into a dated folder leaves out what it already holds.
            if (extraArguments != null)
            {
                arguments.AddRange(extraArguments);
            }

            if (dryRun)
            {
                // A trial run that lists what it would do, one line per file. Two way syncs have
                // no such list; what they would do is read from what they say instead.
                if (!string.IsNullOrWhiteSpace(reportFile) && syncType != SyncType.TwoWay)
                {
                    arguments.Add("--combined");
                    arguments.Add(reportFile);
                }

                // Every file a mirror would delete, even past the limit on deletions, so the
                // list is whole; the real run still stops at the limit.
                if (ignoreDeleteLimit)
                {
                    var at = arguments.IndexOf("--max-delete");
                    if (at >= 0 && at + 1 < arguments.Count)
                    {
                        arguments.RemoveRange(at, 2);
                    }
                }
            }

            // Written before the sync starts, so a run that is interrupted part way still says
            // where the files it managed to set aside belong. A trial run sets nothing aside.
            if (!dryRun)
            {
                await RecordKeptDestination(
                    arguments, sourceRemote, sourcePath, targetRemote, targetPath, syncType);
            }

            // Files other programs hold open are read from a snapshot of the drive, when that
            // is switched on and a snapshot can be had; removed again once rclone has finished,
            // however the run ends. Not for a trial run, which reads nothing it would copy.
            var snapshotSettings = dryRun ? null : LoadSettingsOrNull();
            await using var snapshot = snapshotSettings == null
                ? null
                : await DriveSync.WPF.Services.ScheduledRun.UseSnapshotAsync(
                    this, snapshotSettings, arguments, sourceRemote, sourcePath, syncType, _logger);

            // Only this run reports progress as it goes; a scheduled one has nobody to report
            // to and writes a log instead.
            arguments.Add("--progress");
            arguments.Add("--stats-one-line");
            arguments.Add("--stats");
            arguments.Add("1s");

            // What each file came to is said at the ordinary level. The fullest level adds a line
            // for every file looked at and left alone: on 20,000 unchanged files it doubled
            // rclone's time and wrote 5 MB, all read here and kept in the history. It is needed
            // only to count files left alone because the destination's copy was newer.
            arguments.Add(!dryRun && (LoadSettingsOrNull()?.NeverOverwriteNewer ?? false) ? "-vv" : "-v");

            // Exact figures, asked of rclone itself while it runs, rather than read back out of
            // the text it prints: the percentage, speed and time left used to come from matching
            // any "%" in any line, which a file name could set off.
            var remoteControl = new RcloneRemoteControl();
            remoteControl.AddArguments(arguments);

            // Kept while it runs, so its speed can be changed without stopping it.
            _runningControl = remoteControl;

            // Checked as it will run, every flag added: no place named by a one-letter location
            // name, which rclone would read as a drive.
            DriveSync.WPF.Services.RcloneGuard.CheckArguments(arguments, rootConfirmed);

            _logger.LogInformation(
                "Starting {Verb} with command: rclone {Arguments}",
                commandVerb,
                CommandLog.Of(arguments));

            var fullLog = new StringBuilder();
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = RcloneExecutable,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            foreach (var argument in arguments)
            {
                process.StartInfo.ArgumentList.Add(argument);
            }

            remoteControl.AddEnvironment(process.StartInfo);

            // Create a constant for the scanning message
            string scanningMessage = LocalizationManager.Instance["ScanningForChanges"];

            // Initialize with explicit scanning state
            var syncProgress = new SyncProgress
            {
                PercentComplete = 0,
                CurrentOperation = LocalizationManager.Instance["ScanningOperation"],
                CurrentFile = scanningMessage, // Set this explicitly
                Speed = LocalizationManager.Instance["ZeroSpeed"],
                TimeRemaining = LocalizationManager.Instance["CalculatingProgress"],
                IsScanning = true
            };

            // Report initial state
            progress?.Report(syncProgress.Snapshot());

            var errorBuilder = new StringBuilder();
            bool operationStarted = false;
            DateTime lastUpdateTime = DateTime.Now;

            // rclone's two streams are read on two threads of their own, and the loop below
            // runs on a third. StringBuilder and the progress record are not safe to share
            // between them: lines from both streams at once could interleave inside the log or
            // throw from deep inside StringBuilder, ending a sync that was going fine.
            var gate = new object();

            process.OutputDataReceived += (sender, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data))
                    return;

                remoteControl.Notice(e.Data);

                lock (gate)
                {
                    fullLog.AppendLine(e.Data);

                    // Trace, not Debug: with -vv rclone writes a line for every file it looks
                    // at, and the application's own log keeps Debug, so a large sync used to
                    // copy itself into that log several times over.
                    _logger.LogTrace("rclone output: {line}", e.Data);

                    // Check for the start of actual file operations
                    if (syncProgress.IsScanning &&
                        (e.Data.Contains("Copied (new)", StringComparison.OrdinalIgnoreCase) ||
                         e.Data.Contains("Deleted", StringComparison.OrdinalIgnoreCase) ||
                         e.Data.Contains("Moved", StringComparison.OrdinalIgnoreCase)))
                    {
                        syncProgress.IsScanning = false;
                        operationStarted = true;
                    }

                    // Process the line
                    ProcessProgressOutput(e.Data, syncProgress, progress, syncType);
                }
            };

            process.ErrorDataReceived += (sender, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data))
                    return;

                // rclone says where its remote control listens on this stream.
                remoteControl.Notice(e.Data);

                lock (gate)
                {
                    fullLog.AppendLine(e.Data);
                    _logger.LogTrace("rclone error: {line}", e.Data);
                    ProcessProgressOutput(e.Data, syncProgress, progress, syncType);
                    errorBuilder.AppendLine(e.Data);
                }
            };

            // Stops the questions about progress once the run is over, whichever way it ends.
            using var followingStops = new CancellationTokenSource();

            // Held to its share of the speed limit for as long as it runs, alongside whatever
            // else DriveSync is moving, and to the limit the settings give at each moment.
            var bandwidth = DriveSync.WPF.Services.BandwidthCoordinator.Join(
                remoteControl,
                dryRun ? "trial run" : commandVerb,
                use: DriveSync.WPF.Services.RemoteKinds.ForTransfer(sourceFullPath, targetFullPath));
            _runningBandwidth = bandwidth;
            Task following = Task.CompletedTask;

            try
            {
                process.Start();

                // Disposing a Process only releases the handle, it does not end the
                // program. Without this, cancelling left rclone running: it carried on
                // copying and, in Mirror mode, carried on deleting at the destination
                // while the UI reported the sync as cancelled.
                using var cancellationKill = cancellationToken.Register(() => TryKillProcess(process));

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                following = Task.Run(() => FollowProgressAsync(
                    remoteControl, syncProgress, progress, gate, followingStops.Token));

                while (!process.HasExited)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    // Periodically refresh the scanning message to ensure it's visible
                    lock (gate)
                    {
                        if (syncProgress.IsScanning && !operationStarted &&
                            (DateTime.Now - lastUpdateTime).TotalMilliseconds > 500)
                        {
                            syncProgress.CurrentOperation = LocalizationManager.Instance["ScanningOperation"];
                            syncProgress.CurrentFile = scanningMessage;
                            progress.Report(syncProgress.Snapshot());
                            lastUpdateTime = DateTime.Now;
                        }
                    }

                    await Task.Delay(100, cancellationToken);
                }

                // rclone having exited does not mean its last lines have been read: the two
                // streams are drained on threads of their own, and the end of the output is
                // where rclone says what went wrong and sums up what it did. Without this wait
                // a failed sync could report an empty reason, and the summary of a finished
                // one could miss its last files.
                await process.WaitForExitAsync(cancellationToken);

                // Ended, and awaited, before the final figures go out, so a reading taken just
                // before rclone stopped cannot arrive after them and set the bar back.
                followingStops.Cancel();
                await following;

                string errorText;
                lock (gate)
                {
                    errorText = errorBuilder.ToString();
                }

                // Stopped where the settings said a run should stop, at its data or time limit.
                // Not a failure: what it did is done, and the next run carries on from there.
                if (DriveSync.WPF.Services.Bandwidth.StoppedAtLimit(process.ExitCode))
                {
                    _logger.LogInformation(
                        "{Verb} stopped at its {Limit} limit, as set", commandVerb,
                        process.ExitCode == DriveSync.WPF.Services.Bandwidth.ExitMaxDuration ? "time" : "data");

                    string log;
                    lock (gate)
                    {
                        log = fullLog.ToString();
                    }

                    throw new RunLimitReachedException(
                        process.ExitCode == DriveSync.WPF.Services.Bandwidth.ExitMaxDuration, log);
                }

                if (process.ExitCode != 0)
                {
                    var errorMessage = errorText;
                    _logger.LogError($"Rclone {commandVerb} failed with exit code {process.ExitCode}: {errorMessage}");
                    throw new Exception($"Sync failed: {errorMessage}");
                }

                syncProgress.PercentComplete = 100;
                syncProgress.CurrentOperation = LocalizationManager.Instance["SyncComplete"];
                syncProgress.CurrentFile = LocalizationManager.Instance["SyncCompletedSuccess"];
                syncProgress.Speed = LocalizationManager.Instance["ZeroSpeed"];
                syncProgress.TimeRemaining = "-";
                syncProgress.IsScanning = false;
                progress.Report(syncProgress.Snapshot());

                _logger.LogInformation($"Successfully executed {commandVerb} from {sourceFullPath} to {targetFullPath}");
                return fullLog.ToString();
            }
            catch (Exception ex) when (!(ex is OperationCanceledException) && !(ex is RunLimitReachedException))
            {
                _logger.LogError(ex, $"Failed to execute {commandVerb} from {sourceFullPath} to {targetFullPath}");
                throw;
            }
            finally
            {
                // On every way out, a failure or a cancellation included.
                followingStops.Cancel();
                bandwidth.Dispose();

                // What it deleted or set aside, into the list of deleted files, however the run
                // ended: one stopped part way has still deleted what it deleted.
                if (!dryRun)
                {
                    string said;
                    lock (gate)
                    {
                        said = fullLog.ToString();
                    }

                    DriveSync.WPF.Services.DeletionLog.RecordSync(
                        said,
                        DriveSync.WPF.Services.DeletionJob.ForSync(syncType),
                        sourceRemote, sourcePath, targetRemote, targetPath, syncType);
                }

                if (ReferenceEquals(_runningControl, remoteControl))
                {
                    _runningControl = null;
                }

                if (ReferenceEquals(_runningBandwidth, bandwidth))
                {
                    _runningBandwidth = null;
                }
            }
        }

        // The sync running now, if any, by the remote control it answers on.
        private volatile RcloneRemoteControl? _runningControl;

        private volatile DriveSync.WPF.Services.BandwidthMember? _runningBandwidth;

        /// <summary>The running sync's place in the shared speed limit, for showing what holds it back.</summary>
        public DriveSync.WPF.Services.BandwidthMember? RunningBandwidth => _runningBandwidth;

        public async Task<bool> SetRunningBandwidthAsync(string? rate, CancellationToken cancellationToken = default)
        {
            var bandwidth = _runningBandwidth;
            if (bandwidth == null)
            {
                return false;
            }

            // A speed for this run, or with none, back to the settings and their hours. Set
            // through the coordinator: set directly, it stopped rclone following its timetable
            // for the rest of the run, so a speed chosen at five to seven held all night.
            bandwidth.Pin(rate);
            await DriveSync.WPF.Services.BandwidthCoordinator.TickAsync();

            return bandwidth.Control.IsReady;
        }

        /// <summary>
        /// Asks a running sync for its figures once a second and puts them on the progress.
        ///
        /// The percentage is bytes done of bytes known about, or files done of files known about
        /// when nothing is being counted in bytes, as with moves the storage carries out itself.
        /// Once rclone has given a figure, the guesses read out of its printed lines stop
        /// competing with it. If rclone never answers, nothing changes and those lines carry on
        /// as before. Nothing here can fail a sync.
        /// </summary>
        private static async Task FollowProgressAsync(
            RcloneRemoteControl remoteControl,
            SyncProgress syncProgress,
            IProgress<SyncProgress>? progress,
            object gate,
            CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(1000, cancellationToken).ConfigureAwait(false);

                    using var answer = await remoteControl
                        .CallAsync("core/stats", null, cancellationToken)
                        .ConfigureAwait(false);

                    if (answer == null)
                    {
                        continue;
                    }

                    var root = answer.RootElement;
                    var bytes = RcloneRemoteControl.Number(root, "bytes");
                    var totalBytes = RcloneRemoteControl.Number(root, "totalBytes");
                    var transfers = RcloneRemoteControl.Number(root, "transfers");
                    var totalTransfers = RcloneRemoteControl.Number(root, "totalTransfers");
                    var speed = RcloneRemoteControl.Number(root, "speed");
                    var eta = RcloneRemoteControl.Number(root, "eta");

                    double? percent = null;

                    if (totalBytes > 0 && bytes.HasValue)
                    {
                        percent = bytes.Value / totalBytes.Value * 100;
                    }
                    else if (totalTransfers > 0 && transfers.HasValue)
                    {
                        percent = transfers.Value / totalTransfers.Value * 100;
                    }

                    lock (gate)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            return;
                        }

                        if (percent.HasValue)
                        {
                            syncProgress.StatsFromRc = true;
                            syncProgress.PercentComplete = Math.Round(Math.Clamp(percent.Value, 0, 100), 1);
                        }

                        if (!syncProgress.StatsFromRc)
                        {
                            continue;
                        }

                        if (speed.HasValue)
                        {
                            syncProgress.Speed = speed.Value > 0
                                ? ByteSize.Format((long)speed.Value) + "/s"
                                : LocalizationManager.Instance["ZeroSpeed"];
                        }

                        // rclone leaves the time out while it cannot yet tell.
                        if (eta.HasValue && eta.Value > 0)
                        {
                            syncProgress.TimeRemaining = FormatDuration(eta.Value);
                        }

                        progress?.Report(syncProgress.Snapshot());
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // The sync is over.
            }
            catch (Exception)
            {
                // Progress is only ever shown; a fault here must not reach the sync.
            }
        }

        /// <summary>A number of seconds the way rclone writes it: "45s", "3m12s", "1h4m0s".</summary>
        private static string FormatDuration(double seconds)
        {
            var span = TimeSpan.FromSeconds(Math.Round(seconds));

            if (span.TotalHours >= 1)
            {
                return ((int)span.TotalHours).ToString(CultureInfo.InvariantCulture) + "h" +
                       span.Minutes.ToString(CultureInfo.InvariantCulture) + "m" +
                       span.Seconds.ToString(CultureInfo.InvariantCulture) + "s";
            }

            return span.TotalMinutes >= 1
                ? span.Minutes.ToString(CultureInfo.InvariantCulture) + "m" +
                  span.Seconds.ToString(CultureInfo.InvariantCulture) + "s"
                : span.Seconds.ToString(CultureInfo.InvariantCulture) + "s";
        }

        private async Task<string> ExecuteCommand(string arguments)
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = RcloneExecutable,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            var output = new StringBuilder();
            var error = new StringBuilder();

            process.OutputDataReceived += (sender, e) =>
            {
                if (e.Data != null)
                {
                    output.AppendLine(e.Data);
                }
            };
            process.ErrorDataReceived += (sender, e) =>
            {
                if (e.Data != null)
                {
                    error.AppendLine(e.Data);
                }
            };

            try
            {
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                await process.WaitForExitAsync();

                if (process.ExitCode != 0)
                {
                    throw new Exception("Command failed: " + Explain(error.ToString()));
                }
                return output.ToString().TrimEnd();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to execute rclone command: {Arguments}", CommandLog.Of(arguments.Split(' ')));
                throw;
            }
        }

        private void ProcessProgressOutput(string line, SyncProgress progressObj, IProgress<SyncProgress> reporter, SyncType syncType)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(line))
                    return;

                _logger.LogTrace("=== START PROCESSING LINE ===");
                _logger.LogTrace("Raw input line: {line}", line);

                // If in scanning mode, maintain the scanning message for most log lines
                if (progressObj.IsScanning)
                {
                    // Don't change CurrentFile during scanning phase for most log lines
                    if (!line.Contains(" Copied ", StringComparison.OrdinalIgnoreCase) &&
                        !line.Contains(" Deleted ", StringComparison.OrdinalIgnoreCase) &&
                        !line.Contains(" Moved ", StringComparison.OrdinalIgnoreCase))
                    {
                        // Make sure CurrentFile is set to scanning message
                        if (progressObj.CurrentFile != LocalizationManager.Instance["ScanningForChanges"])
                        {
                            progressObj.CurrentFile = LocalizationManager.Instance["ScanningForChanges"];
                        }

                        // Update percentage if available
                        var scanPercentRegex = new Regex(@"(?i)(\d+(?:\.\d+)?)\s*%");
                        var scanPercentMatch = scanPercentRegex.Match(line);
                        if (!progressObj.StatsFromRc && scanPercentMatch.Success && double.TryParse(scanPercentMatch.Groups[1].Value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double scanPercent))
                        {
                            progressObj.PercentComplete = Math.Min(100, Math.Max(0, scanPercent));
                            _logger.LogTrace("Progress Update - Percentage: {percent}%", scanPercent);
                            reporter?.Report(progressObj.Snapshot());
                        }

                        // Update speed and time remaining if available
                        var scanStatsRegex = new Regex(@"(?:Transferred:.*?\s+)?\(*\s*([\d\.]+\s*\w+/s)\s*\)?(?:.*ETA[:\s]*([\dhms]+))?", RegexOptions.IgnoreCase);
                        var scanStatsMatch = scanStatsRegex.Match(line);
                        if (!progressObj.StatsFromRc && scanStatsMatch.Success)
                        {
                            bool statsUpdated = false;
                            if (scanStatsMatch.Groups[1].Success && !string.IsNullOrWhiteSpace(scanStatsMatch.Groups[1].Value))
                            {
                                progressObj.Speed = scanStatsMatch.Groups[1].Value.Trim();
                                _logger.LogTrace("Speed Updated: {speed}", progressObj.Speed);
                                statsUpdated = true;
                            }
                            if (scanStatsMatch.Groups[2].Success && !string.IsNullOrWhiteSpace(scanStatsMatch.Groups[2].Value))
                            {
                                progressObj.TimeRemaining = scanStatsMatch.Groups[2].Value.Trim();
                                _logger.LogTrace("Time Remaining Updated: {timeRemaining}", progressObj.TimeRemaining);
                                statsUpdated = true;
                            }
                            if (statsUpdated)
                            {
                                reporter?.Report(progressObj.Snapshot());
                            }
                        }

                        _logger.LogTrace("=== END PROCESSING LINE (SCANNING) ===\n");
                        return;
                    }
                    else
                    {
                        // Transition from scanning to operation phase
                        progressObj.IsScanning = false;
                    }
                }

                // Global move operation detection - for any sync type
                if (line.Contains("rclone move ", StringComparison.OrdinalIgnoreCase))
                {
                    progressObj.CurrentOperation = LocalizationManager.Instance["MoveOperation"];
                    CreateFileOperation(progressObj, "MoveOperation", "Directory move in progress", DateTime.Now);
                    _logger.LogTrace("Global move operation detected");
                    reporter?.Report(progressObj.Snapshot());
                    return;
                }

                // For Move sync type, we need to handle operations differently
                if (syncType == SyncType.Move)
                {
                    // Process copy operations as part of move
                    var copyRegex = new Regex(@"INFO\s+:\s+(.+?):\s*Copied", RegexOptions.IgnoreCase);
                    var copyMatch = copyRegex.Match(line);
                    if (copyMatch.Success)
                    {
                        string filename = copyMatch.Groups[1].Value.Trim();
                        // For Move sync type, always show as Move operation
                        progressObj.CurrentOperation = LocalizationManager.Instance["MoveOperation"];
                        CreateFileOperation(progressObj, "MoveOperation", filename, DateTime.Now);
                        reporter?.Report(progressObj.Snapshot());
                        return;
                    }

                    // Process delete operations as part of move
                    var deletionRegex = new Regex(@"(\d{4}/\d{2}/\d{2}\s+\d{2}:\d{2}:\d{2})\s+INFO\s+:\s+(.+?):\s*Deleted", RegexOptions.IgnoreCase);
                    var deletionMatch = deletionRegex.Match(line);
                    if (deletionMatch.Success)
                    {
                        string timestamp = deletionMatch.Groups[1].Value;
                        string filename = deletionMatch.Groups[2].Value.Trim();

                        // For Move sync type, always show as Move operation
                        progressObj.CurrentOperation = LocalizationManager.Instance["MoveOperation"];
                        CreateFileOperation(progressObj, "MoveOperation", filename, RcloneTime(timestamp));
                        _logger.LogTrace("Move operation deletion detected: {filename}", filename);
                        reporter?.Report(progressObj.Snapshot());
                        return;
                    }
                }
                else
                {
                    // Process copy operations
                    var copyRegex = new Regex(@"INFO\s+:\s+(.+?):\s*Copied", RegexOptions.IgnoreCase);
                    var copyMatch = copyRegex.Match(line);
                    if (copyMatch.Success)
                    {
                        string filename = copyMatch.Groups[1].Value.Trim();
                        progressObj.CurrentOperation = LocalizationManager.Instance["CopyOperation"];
                        CreateFileOperation(progressObj, "CopyOperation", filename, DateTime.Now);
                        reporter?.Report(progressObj.Snapshot());
                        return;
                    }

                    // Process delete operations
                    var deletionRegex = new Regex(@"(\d{4}/\d{2}/\d{2}\s+\d{2}:\d{2}:\d{2})\s+INFO\s+:\s+(.+?):\s*Deleted", RegexOptions.IgnoreCase);
                    var deletionMatch = deletionRegex.Match(line);
                    if (deletionMatch.Success)
                    {
                        string timestamp = deletionMatch.Groups[1].Value;
                        string filename = deletionMatch.Groups[2].Value.Trim();

                        progressObj.CurrentOperation = LocalizationManager.Instance["DeleteOperation"];
                        CreateFileOperation(progressObj, "DeleteOperation", filename, RcloneTime(timestamp));
                        _logger.LogTrace("Delete operation detected: {filename}", filename);

                        reporter?.Report(progressObj.Snapshot());
                        return;
                    }
                }

                // Update percentage if available (for non-scanning mode)
                var operationPercentRegex = new Regex(@"(?i)(\d+(?:\.\d+)?)\s*%");
                var operationPercentMatch = operationPercentRegex.Match(line);
                if (!progressObj.StatsFromRc && operationPercentMatch.Success && double.TryParse(operationPercentMatch.Groups[1].Value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double operationPercent))
                {
                    progressObj.PercentComplete = Math.Min(100, Math.Max(0, operationPercent));
                    _logger.LogTrace("Progress Update - Percentage: {percent}%", operationPercent);
                    reporter?.Report(progressObj.Snapshot());
                }

                // Update speed and time remaining if available (for non-scanning mode)
                var operationStatsRegex = new Regex(@"(?:Transferred:.*?\s+)?\(*\s*([\d\.]+\s*\w+/s)\s*\)?(?:.*ETA[:\s]*([\dhms]+))?", RegexOptions.IgnoreCase);
                var operationStatsMatch = operationStatsRegex.Match(line);
                if (!progressObj.StatsFromRc && operationStatsMatch.Success)
                {
                    bool statsUpdated = false;
                    if (operationStatsMatch.Groups[1].Success && !string.IsNullOrWhiteSpace(operationStatsMatch.Groups[1].Value))
                    {
                        progressObj.Speed = operationStatsMatch.Groups[1].Value.Trim();
                        _logger.LogTrace("Speed Updated: {speed}", progressObj.Speed);
                        statsUpdated = true;
                    }
                    if (operationStatsMatch.Groups[2].Success && !string.IsNullOrWhiteSpace(operationStatsMatch.Groups[2].Value))
                    {
                        progressObj.TimeRemaining = operationStatsMatch.Groups[2].Value.Trim();
                        _logger.LogTrace("Time Remaining Updated: {timeRemaining}", progressObj.TimeRemaining);
                        statsUpdated = true;
                    }
                    if (statsUpdated)
                    {
                        reporter?.Report(progressObj.Snapshot());
                    }
                }

                // Sync completion check
                if (line.Contains("There was nothing to transfer", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogTrace("Move operation completed - nothing to transfer");
                    progressObj.PercentComplete = 100;
                    progressObj.CurrentOperation = LocalizationManager.Instance["SyncComplete"];
                    progressObj.CurrentFile = LocalizationManager.Instance["SyncCompletedSuccess"];
                    progressObj.Speed = LocalizationManager.Instance["ZeroSpeed"];
                    progressObj.TimeRemaining = "-";
                    reporter?.Report(progressObj.Snapshot());
                }

                _logger.LogTrace("=== END PROCESSING LINE ===\n");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing progress output: {line}", line);
            }
        }

        /// <summary>
        /// The time on one of rclone's log lines, "2026/12/06 04:59:17". Read in rclone's own
        /// format rather than the computer's: with an Arabic regional format the general parse
        /// threw, inside the reader of rclone's output, which ended the application mid sync,
        /// and with a Thai or Persian one it gave a date centuries away.
        /// </summary>
        private static DateTime RcloneTime(string text) =>
            DateTime.TryParseExact(
                text?.Trim(),
                new[] { "yyyy/MM/dd HH:mm:ss", "yyyy/MM/dd HH:mm:ss.FFFFFF" },
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed)
                ? parsed
                : DateTime.Now;

        private void CreateFileOperation(SyncProgress progressObj, string operation, string filename, DateTime timestamp)
        {
            try
            {
                // Special case for scanning - use plain text without JSON
                if (progressObj.IsScanning ||
                    operation.Contains("Scanning", StringComparison.OrdinalIgnoreCase) ||
                    operation.Contains("KERESÉS", StringComparison.OrdinalIgnoreCase))
                {
                    progressObj.CurrentFile = LocalizationManager.Instance["ScanningForChanges"];
                    return;
                }

                // Written as one readable line whatever the file is called, with the kind of work
                // in no language, so the card can show it and the right mark for it.
                progressObj.CurrentFile = ProgressLine.For(operation, GetOperationKey(operation), filename, timestamp);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating file operation JSON");
                progressObj.CurrentFile = filename; // Fallback to just the filename
            }
        }

        private string GetOperationKey(string operation)
        {
            // Map the operation name to appropriate localized value
            return operation switch
            {
                "MoveOperation" => LocalizationManager.Instance["MoveOperation"],
                "CopyOperation" => LocalizationManager.Instance["CopyOperation"],
                "DeleteOperation" => LocalizationManager.Instance["DeleteOperation"],
                "SkipOperation" => LocalizationManager.Instance["SkipOperation"],
                _ => operation // Return the original value if not matched
            };
        }
    }
}