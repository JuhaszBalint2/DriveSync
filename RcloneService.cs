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


    public class RcloneService : IRcloneService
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
                var fullPath = string.IsNullOrEmpty(path) ? remote + ":" : $"{remote}:{path}";
                var output = await ExecuteCommand($"lsf {fullPath} --dirs-only");
                return output.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to list directories for {remote}:{path}");
                throw;
            }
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
            CancellationToken cancellationToken = default)
        {
            await ExecuteCommand(
                new[] { isDirectory ? "purge" : "deletefile", BuildRemotePath(remote, path) },
                cancellationToken);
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
                if (_backendOptions == null)
                {
                    var json = await ExecuteCommand(new[] { "config", "providers" }, cancellationToken);
                    _backendOptions = ParseBackendOptions(json);
                }
            }
            finally
            {
                BackendOptionsGate.Release();
            }

            return _backendOptions.TryGetValue(type, out var options) ? options : null;
        }

        private static Dictionary<string, List<BackendOption>> ParseBackendOptions(string json)
        {
            var byType = new Dictionary<string, List<BackendOption>>(StringComparer.OrdinalIgnoreCase);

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
        private async Task<string> ExecuteCommand(
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken)
        {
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
                await process.WaitForExitAsync(cancellationToken);

                if (process.ExitCode != 0)
                {
                    throw new Exception("Command failed: " + Explain(error.ToString()));
                }
                return output.ToString().TrimEnd();
            }
            catch (OperationCanceledException)
            {
                TryKillProcess(process);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to execute rclone command: {string.Join(" ", arguments)}");
                throw;
            }
        }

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
                        FileName = "netstat",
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
                    if (line.IndexOf(":" + SignInCallbackPort, StringComparison.Ordinal) < 0 ||
                        line.IndexOf("LISTENING", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    var columns = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

                    if (columns.Length > 0 && int.TryParse(columns[columns.Length - 1], out int processId))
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
            CancellationToken cancellationToken = default)
        {
            var outcome = new CheckOutcome();
            string output;

            try
            {
                output = await ExecuteCommand(
                    new[]
                    {
                        "check",
                        $"{sourceRemote}:{sourcePath}",
                        $"{targetRemote}:{targetPath}",
                        "--checkers", "8"
                    },
                    cancellationToken);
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

            foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var matching = Regex.Match(line, @"(\d+) matching files");
                if (matching.Success) outcome.Matching = int.Parse(matching.Groups[1].Value, CultureInfo.InvariantCulture);

                var differences = Regex.Match(line, @"(\d+) differences found");
                if (differences.Success) outcome.Differences = int.Parse(differences.Groups[1].Value, CultureInfo.InvariantCulture);

                var missing = Regex.Match(line, @"(\d+) files missing");
                if (missing.Success) outcome.Missing += int.Parse(missing.Groups[1].Value, CultureInfo.InvariantCulture);

                var errors = Regex.Match(line, @"(\d+) errors while checking");
                if (errors.Success) outcome.Errors = int.Parse(errors.Groups[1].Value, CultureInfo.InvariantCulture);
            }

            outcome.Detail = FirstLine(output);
            return outcome;
        }

        /// <summary>A link anyone can open. Not every provider offers them.</summary>
        public async Task<string?> CreateShareLink(
            string remote, string path, CancellationToken cancellationToken = default)
        {
            try
            {
                var output = await ExecuteCommand(
                    new[] { "link", $"{remote}:{path}" }, cancellationToken);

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

        /// <summary>Empties the provider's recycle bin, on providers that keep one.</summary>
        public async Task EmptyTrash(string remote, CancellationToken cancellationToken = default)
        {
            await ExecuteCommand(new[] { "cleanup", remote + ":" }, cancellationToken);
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
        private void AppendSettingsArguments(List<string> arguments, SyncType syncType, AppSettings? settings = null)
        {
            // A broken settings file must not stop a sync; rclone's defaults apply instead.
            settings ??= LoadSettingsOrNull();
            if (settings == null)
            {
                return;
            }

            // Concurrency and buffering. AppSettings clamps these to sane ranges, and the
            // shipped defaults are rclone's own, so passing them always is a no-op until
            // the user changes something.
            arguments.Add("--transfers");
            arguments.Add(settings.MaxTransfers.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--checkers");
            arguments.Add(settings.CheckerThreads.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--buffer-size");
            arguments.Add(settings.BufferSize.ToString(CultureInfo.InvariantCulture) + "M");
            arguments.Add("--retries");
            arguments.Add(settings.RetryCount.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--contimeout");
            arguments.Add(settings.ConnectTimeout.ToString(CultureInfo.InvariantCulture) + "s");

            // A timetable, where one is set, replaces the single limit: rclone takes either
            // one figure or a series of times, never both.
            if (!string.IsNullOrWhiteSpace(settings.BandwidthSchedule))
            {
                arguments.Add("--bwlimit");
                arguments.Add(settings.BandwidthSchedule.Trim());
            }
            else if (settings.BandwidthLimit > 0)
            {
                arguments.Add("--bwlimit");
                arguments.Add(settings.BandwidthLimit.ToString(CultureInfo.InvariantCulture) + "M");
            }

            if (!string.Equals(settings.CutoffMode, "hard", StringComparison.OrdinalIgnoreCase))
            {
                arguments.Add("--cutoff-mode");
                arguments.Add(settings.CutoffMode.ToLowerInvariant());
            }

            // rclone defaults every one of these to off, so they appear only when switched on.
            if (settings.UseMmap) arguments.Add("--use-mmap");
            if (settings.FastList) arguments.Add("--fast-list");
            if (settings.UseServerModTime) arguments.Add("--use-server-modtime");
            if (settings.CompareSize) arguments.Add("--size-only");
            if (settings.NeverOverwriteNewer) arguments.Add("--update");
            if (settings.TrackRenames) arguments.Add("--track-renames");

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

            if (settings.Checksum) arguments.Add("--checksum");
            if (settings.IgnoreTimes) arguments.Add("--ignore-times");
            if (settings.IgnoreExisting) arguments.Add("--ignore-existing");
            if (settings.NoTraverse) arguments.Add("--no-traverse");
            if (settings.CreateEmptyDirs) arguments.Add("--create-empty-src-dirs");

            // --delete-empty-src-dirs exists only on "rclone move". Passing it to sync or
            // copy makes rclone reject the entire command, which would break every sync.
            if (settings.DeleteEmptyDirs && syncType == SyncType.Move)
            {
                arguments.Add("--delete-empty-src-dirs");
            }

            AppendFilterArguments(arguments, settings);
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

            if (!settings.BackupReplacedFiles || syncType == SyncType.Backup)
            {
                // A copy never removes or replaces anything, so there is nothing to keep.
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

        private static void AppendFilterArguments(List<string> arguments, AppSettings settings)
        {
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
            try
            {
                var at = syncArguments.ToList().IndexOf("--backup-dir");
                if (at < 0 || at + 1 >= syncArguments.Count)
                {
                    return;
                }

                var marker = ":" + ReplacedFolderName + "/";
                var value = syncArguments[at + 1];
                var start = value.IndexOf(marker, StringComparison.Ordinal);
                if (start < 0)
                {
                    return;
                }

                await WriteKeptRecord(
                    targetRemote,
                    value.Substring(start + marker.Length),
                    new KeptRecord
                    {
                        DestinationRemote = targetRemote,
                        DestinationPath = (targetPath ?? string.Empty).Trim('/'),
                        SourceRemote = sourceRemote,
                        SourcePath = (sourcePath ?? string.Empty).Trim('/'),
                        Mode = syncType.ToString(),
                        ScheduleName = scheduleName ?? string.Empty,
                        Created = DateTime.Now
                    });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not record where kept files on {Remote} belong", targetRemote);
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

            await ExecuteCommand(
                new[] { "purge", BuildRemotePath(remote, $"{ReplacedFolderName}/{folderName}") },
                cancellationToken);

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

                if (settings.KeepReplacedDays <= 0 || string.IsNullOrWhiteSpace(remote))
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

            AppendTransportArguments(arguments);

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
        private void AppendTransportArguments(List<string> arguments, AppSettings? settings = null)
        {
            settings ??= LoadSettingsOrNull();
            if (settings == null)
            {
                return;
            }

            arguments.Add("--transfers");
            arguments.Add(settings.MaxTransfers.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--checkers");
            arguments.Add(settings.CheckerThreads.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--retries");
            arguments.Add(settings.RetryCount.ToString(CultureInfo.InvariantCulture));
            arguments.Add("--contimeout");
            arguments.Add(settings.ConnectTimeout.ToString(CultureInfo.InvariantCulture) + "s");

            if (!string.IsNullOrWhiteSpace(settings.BandwidthSchedule))
            {
                arguments.Add("--bwlimit");
                arguments.Add(settings.BandwidthSchedule.Trim());
            }
            else if (settings.BandwidthLimit > 0)
            {
                arguments.Add("--bwlimit");
                arguments.Add(settings.BandwidthLimit.ToString(CultureInfo.InvariantCulture) + "M");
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
                    $"{sourceRemote}:{sourcePath}",
                    $"{targetRemote}:{targetPath}",
                    dryRun,
                    twoWayFirstRun,
                    settings,
                    twoWayForce);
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

            AppendSettingsArguments(arguments, syncType, settings);
            AppendBackupDirArgument(arguments, syncType, targetRemote, targetPath, backupFolderName, settings);

            return arguments;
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
            string firstPath,
            string secondPath,
            bool dryRun,
            bool firstRun,
            AppSettings? settings,
            bool force = false)
        {
            var arguments = new List<string> { "bisync", firstPath, secondPath };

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

            AppendTransportArguments(arguments, settings);

            if (settings != null)
            {
                AppendFilterArguments(arguments, settings);
            }

            return arguments;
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

                await ExecuteCommand(
                    new[] { "deletefile", BuildRemotePath(remote, basePath + drop) },
                    cancellationToken);
            }
        }

        public static bool NeedsTwoWayFirstRun(string message) =>
            !string.IsNullOrEmpty(message) &&
            message.IndexOf("--resync", StringComparison.OrdinalIgnoreCase) >= 0;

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
            bool twoWayForce = false)
        {
            var sourceFullPath = $"{sourceRemote}:{sourcePath}";
            var targetFullPath = $"{targetRemote}:{targetPath}";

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

            // Written before the sync starts, so a run that is interrupted part way still says
            // where the files it managed to set aside belong. A trial run sets nothing aside.
            if (!dryRun)
            {
                await RecordKeptDestination(
                    arguments, sourceRemote, sourcePath, targetRemote, targetPath, syncType);
            }

            // Only this run reports progress as it goes; a scheduled one has nobody to report
            // to and writes a log instead.
            arguments.Add("--progress");
            arguments.Add("--stats-one-line");
            arguments.Add("--stats");
            arguments.Add("1s");
            arguments.Add("-vv");

            _logger.LogInformation(
                "Starting {Verb} with command: rclone {Arguments}",
                commandVerb,
                string.Join(" ", arguments));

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

            process.OutputDataReceived += (sender, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data))
                    return;
                fullLog.AppendLine(e.Data);
                _logger.LogDebug("rclone output: {line}", e.Data);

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
            };

            process.ErrorDataReceived += (sender, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data))
                    return;
                fullLog.AppendLine(e.Data);
                _logger.LogDebug("rclone error: {line}", e.Data);
                ProcessProgressOutput(e.Data, syncProgress, progress, syncType);
                errorBuilder.AppendLine(e.Data);
            };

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

                while (!process.HasExited)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    // Periodically refresh the scanning message to ensure it's visible
                    if (syncProgress.IsScanning && !operationStarted &&
                        (DateTime.Now - lastUpdateTime).TotalMilliseconds > 500)
                    {
                        syncProgress.CurrentOperation = LocalizationManager.Instance["ScanningOperation"];
                        syncProgress.CurrentFile = scanningMessage;
                        progress.Report(syncProgress.Snapshot());
                        lastUpdateTime = DateTime.Now;
                    }

                    await Task.Delay(100, cancellationToken);
                }

                if (process.ExitCode != 0)
                {
                    var errorMessage = errorBuilder.ToString();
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
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                _logger.LogError(ex, $"Failed to execute {commandVerb} from {sourceFullPath} to {targetFullPath}");
                throw;
            }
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
                _logger.LogError(ex, $"Failed to execute rclone command: {arguments}");
                throw;
            }
        }

        private void ProcessProgressOutput(string line, SyncProgress progressObj, IProgress<SyncProgress> reporter, SyncType syncType)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(line))
                    return;

                _logger.LogDebug("=== START PROCESSING LINE ===");
                _logger.LogDebug("Raw input line: {line}", line);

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
                        if (scanPercentMatch.Success && double.TryParse(scanPercentMatch.Groups[1].Value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double scanPercent))
                        {
                            progressObj.PercentComplete = Math.Min(100, Math.Max(0, scanPercent));
                            _logger.LogDebug("Progress Update - Percentage: {percent}%", scanPercent);
                            reporter?.Report(progressObj.Snapshot());
                        }

                        // Update speed and time remaining if available
                        var scanStatsRegex = new Regex(@"(?:Transferred:.*?\s+)?\(*\s*([\d\.]+\s*\w+/s)\s*\)?(?:.*ETA[:\s]*([\dhms]+))?", RegexOptions.IgnoreCase);
                        var scanStatsMatch = scanStatsRegex.Match(line);
                        if (scanStatsMatch.Success)
                        {
                            bool statsUpdated = false;
                            if (scanStatsMatch.Groups[1].Success && !string.IsNullOrWhiteSpace(scanStatsMatch.Groups[1].Value))
                            {
                                progressObj.Speed = scanStatsMatch.Groups[1].Value.Trim();
                                _logger.LogDebug("Speed Updated: {speed}", progressObj.Speed);
                                statsUpdated = true;
                            }
                            if (scanStatsMatch.Groups[2].Success && !string.IsNullOrWhiteSpace(scanStatsMatch.Groups[2].Value))
                            {
                                progressObj.TimeRemaining = scanStatsMatch.Groups[2].Value.Trim();
                                _logger.LogDebug("Time Remaining Updated: {timeRemaining}", progressObj.TimeRemaining);
                                statsUpdated = true;
                            }
                            if (statsUpdated)
                            {
                                reporter?.Report(progressObj.Snapshot());
                            }
                        }

                        _logger.LogDebug("=== END PROCESSING LINE (SCANNING) ===\n");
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
                    _logger.LogDebug("Global move operation detected");
                    reporter?.Report(progressObj.Snapshot());
                    return;
                }

                // For Move sync type, we need to handle operations differently
                if (syncType == SyncType.Move)
                {
                    // Process copy operations as part of move
                    var copyRegex = new Regex(@"INFO\s+:\s+([^:]+):\s*Copied", RegexOptions.IgnoreCase);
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
                    var deletionRegex = new Regex(@"(\d{4}/\d{2}/\d{2}\s+\d{2}:\d{2}:\d{2})\s+INFO\s+:\s+([^:]+):\s*Deleted", RegexOptions.IgnoreCase);
                    var deletionMatch = deletionRegex.Match(line);
                    if (deletionMatch.Success)
                    {
                        string timestamp = deletionMatch.Groups[1].Value;
                        string filename = deletionMatch.Groups[2].Value.Trim();

                        // For Move sync type, always show as Move operation
                        progressObj.CurrentOperation = LocalizationManager.Instance["MoveOperation"];
                        CreateFileOperation(progressObj, "MoveOperation", filename, DateTime.Parse(timestamp));
                        _logger.LogDebug("Move operation deletion detected: {filename}", filename);
                        reporter?.Report(progressObj.Snapshot());
                        return;
                    }
                }
                else
                {
                    // Process copy operations
                    var copyRegex = new Regex(@"INFO\s+:\s+([^:]+):\s*Copied", RegexOptions.IgnoreCase);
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
                    var deletionRegex = new Regex(@"(\d{4}/\d{2}/\d{2}\s+\d{2}:\d{2}:\d{2})\s+INFO\s+:\s+([^:]+):\s*Deleted", RegexOptions.IgnoreCase);
                    var deletionMatch = deletionRegex.Match(line);
                    if (deletionMatch.Success)
                    {
                        string timestamp = deletionMatch.Groups[1].Value;
                        string filename = deletionMatch.Groups[2].Value.Trim();

                        progressObj.CurrentOperation = LocalizationManager.Instance["DeleteOperation"];
                        CreateFileOperation(progressObj, "DeleteOperation", filename, DateTime.Parse(timestamp));
                        _logger.LogDebug("Delete operation detected: {filename}", filename);

                        reporter?.Report(progressObj.Snapshot());
                        return;
                    }
                }

                // Update percentage if available (for non-scanning mode)
                var operationPercentRegex = new Regex(@"(?i)(\d+(?:\.\d+)?)\s*%");
                var operationPercentMatch = operationPercentRegex.Match(line);
                if (operationPercentMatch.Success && double.TryParse(operationPercentMatch.Groups[1].Value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double operationPercent))
                {
                    progressObj.PercentComplete = Math.Min(100, Math.Max(0, operationPercent));
                    _logger.LogDebug("Progress Update - Percentage: {percent}%", operationPercent);
                    reporter?.Report(progressObj.Snapshot());
                }

                // Update speed and time remaining if available (for non-scanning mode)
                var operationStatsRegex = new Regex(@"(?:Transferred:.*?\s+)?\(*\s*([\d\.]+\s*\w+/s)\s*\)?(?:.*ETA[:\s]*([\dhms]+))?", RegexOptions.IgnoreCase);
                var operationStatsMatch = operationStatsRegex.Match(line);
                if (operationStatsMatch.Success)
                {
                    bool statsUpdated = false;
                    if (operationStatsMatch.Groups[1].Success && !string.IsNullOrWhiteSpace(operationStatsMatch.Groups[1].Value))
                    {
                        progressObj.Speed = operationStatsMatch.Groups[1].Value.Trim();
                        _logger.LogDebug("Speed Updated: {speed}", progressObj.Speed);
                        statsUpdated = true;
                    }
                    if (operationStatsMatch.Groups[2].Success && !string.IsNullOrWhiteSpace(operationStatsMatch.Groups[2].Value))
                    {
                        progressObj.TimeRemaining = operationStatsMatch.Groups[2].Value.Trim();
                        _logger.LogDebug("Time Remaining Updated: {timeRemaining}", progressObj.TimeRemaining);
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
                    _logger.LogDebug("Move operation completed - nothing to transfer");
                    progressObj.PercentComplete = 100;
                    progressObj.CurrentOperation = LocalizationManager.Instance["SyncComplete"];
                    progressObj.CurrentFile = LocalizationManager.Instance["SyncCompletedSuccess"];
                    progressObj.Speed = LocalizationManager.Instance["ZeroSpeed"];
                    progressObj.TimeRemaining = "-";
                    reporter?.Report(progressObj.Snapshot());
                }

                _logger.LogDebug("=== END PROCESSING LINE ===\n");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing progress output: {line}", line);
            }
        }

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

                // For other operations, create JSON string for icon mapping
                string opKey = GetOperationKey(operation);
                string json = $"{{\"Operation\":\"{opKey}\",\"Filename\":\"{filename}\",\"Timestamp\":\"{timestamp:yyyy/MM/dd HH:mm:ss}\"}}";
                progressObj.CurrentFile = json;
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