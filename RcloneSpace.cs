using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DriveSync.Infrastructure.Services
{
    /// <summary>
    /// One folder in a breakdown of what takes up space: everything under it added up, the files
    /// directly in it, and the folders in it.
    /// </summary>
    public sealed class SpaceNode
    {
        public string Name { get; init; } = string.Empty;
        public SpaceNode? Parent { get; init; }

        /// <summary>Everything under this folder, at any depth.</summary>
        public long Bytes { get; set; }
        public long Files { get; set; }

        /// <summary>The files directly in this folder, in none of its folders.</summary>
        public long OwnBytes { get; set; }
        public long OwnFiles { get; set; }

        public Dictionary<string, SpaceNode> Children { get; } = new Dictionary<string, SpaceNode>(StringComparer.Ordinal);

        /// <summary>The path from the top of the breakdown, "" for the top itself.</summary>
        public string Path => Parent == null ? string.Empty
            : Parent.Parent == null ? Name
            : Parent.Path + "/" + Name;

        /// <summary>Adds one file at a path relative to this folder.</summary>
        public void Add(string relativePath, long size)
        {
            size = Math.Max(0, size);
            var parts = (relativePath ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
            var node = this;
            node.Bytes += size;
            node.Files++;

            for (var i = 0; i < parts.Length - 1; i++)
            {
                if (!node.Children.TryGetValue(parts[i], out var child))
                {
                    child = new SpaceNode { Name = parts[i], Parent = node };
                    node.Children[parts[i]] = child;
                }

                node = child;
                node.Bytes += size;
                node.Files++;
            }

            node.OwnBytes += size;
            node.OwnFiles++;
        }

        /// <summary>The folder at a path below this one, or null.</summary>
        public SpaceNode? Find(string relativePath)
        {
            var node = this;
            foreach (var part in (relativePath ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!node.Children.TryGetValue(part, out var child))
                {
                    return null;
                }

                node = child;
            }

            return node;
        }
    }

    public partial class RcloneService
    {
        /// <summary>
        /// Adds up a folder at every depth from one listing, read as rclone writes it rather than
        /// held as one piece, so a location with millions of files does not need their whole list
        /// in memory at once. Reads only; reports how many files it has counted as it goes.
        /// </summary>
        public async Task<SpaceNode> ScanSpace(
            string remote, string path, IProgress<long>? progress, CancellationToken cancellationToken = default)
        {
            var arguments = new List<string>
            {
                "lsjson", BuildRemotePath(remote, path),
                "--recursive", "--files-only", "--no-modtime", "--no-mimetype", "--fast-list"
            };

            DriveSync.WPF.Services.RcloneGuard.CheckArguments(arguments, false);

            var root = new SpaceNode { Name = string.IsNullOrEmpty(path) ? remote : path.Trim('/').Split('/').Last() };
            var errors = new StringBuilder();

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = RcloneExecutable,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                }
            };

            foreach (var argument in arguments)
            {
                process.StartInfo.ArgumentList.Add(argument);
            }

            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null)
                {
                    lock (errors)
                    {
                        if (errors.Length < 20000)
                        {
                            errors.AppendLine(e.Data);
                        }
                    }
                }
            };

            process.Start();
            using var cancelling = cancellationToken.Register(() => TryKillProcess(process));
            process.BeginErrorReadLine();

            var counted = 0L;
            var lastReported = DateTime.UtcNow;

            while (true)
            {
                var line = await process.StandardOutput.ReadLineAsync(cancellationToken);
                if (line == null)
                {
                    break;
                }

                if (AddListingLine(root, line))
                {
                    counted++;
                    if (DateTime.UtcNow - lastReported > TimeSpan.FromMilliseconds(250))
                    {
                        lastReported = DateTime.UtcNow;
                        progress?.Report(counted);
                    }
                }
            }

            await process.WaitForExitAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(counted);

            if (process.ExitCode != 0)
            {
                string said;
                lock (errors)
                {
                    said = errors.ToString();
                }

                throw new Exception("Command failed: " + Explain(said));
            }

            return root;
        }

        /// <summary>
        /// One line of rclone's listing, one file as a JSON object with a comma after it, added to
        /// the breakdown. False for the brackets around the list and anything else that is not a file.
        /// </summary>
        internal static bool AddListingLine(SpaceNode root, string line)
        {
            var text = (line ?? string.Empty).Trim();
            if (text.EndsWith(",", StringComparison.Ordinal))
            {
                text = text.Substring(0, text.Length - 1);
            }

            if (!text.StartsWith("{", StringComparison.Ordinal))
            {
                return false;
            }

            try
            {
                using var document = JsonDocument.Parse(text);
                var item = document.RootElement;
                if (item.TryGetProperty("IsDir", out var isDir) && isDir.ValueKind == JsonValueKind.True)
                {
                    return false;
                }

                var itemPath = item.TryGetProperty("Path", out var p) ? p.GetString() ?? string.Empty : string.Empty;
                var size = item.TryGetProperty("Size", out var s) && s.TryGetInt64(out var bytes) ? bytes : 0;
                if (itemPath.Length == 0)
                {
                    return false;
                }

                root.Add(itemPath, size);
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }
}
