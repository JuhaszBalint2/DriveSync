using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DriveSync.Infrastructure.Services
{
    /// <summary>What a folder looked like next to a checksum list made of it earlier.</summary>
    public sealed class ChecksumReport
    {
        /// <summary>Files whose contents are as they were when the list was made.</summary>
        public int Matching { get; set; }

        /// <summary>Files still there whose contents are not what the list says.</summary>
        public List<string> Changed { get; } = new List<string>();

        /// <summary>Files on the list that are no longer there.</summary>
        public List<string> Gone { get; } = new List<string>();

        /// <summary>Files there now that the list does not name.</summary>
        public List<string> NotListed { get; } = new List<string>();

        /// <summary>Files that could not be read or given a checksum.</summary>
        public List<string> Unreadable { get; } = new List<string>();

        public bool AllMatch => Changed.Count == 0 && Gone.Count == 0 && NotListed.Count == 0 && Unreadable.Count == 0;
    }

    /// <summary>
    /// The tools rclone offers for a folder that DriveSync used no other way: checksum lists, archives
    /// and a list of files to open in a spreadsheet. None of them removes or replaces anything: what
    /// they write is a new file or a new folder, and they refuse a name that is taken.
    /// </summary>
    public partial class RcloneService
    {
        /// <summary>The kinds of checksum rclone can work out, by the names it gives them.</summary>
        public static readonly IReadOnlyList<string> KnownHashKinds = new[]
        {
            "md5", "sha1", "whirlpool", "crc32", "sha256", "sha512", "blake3", "xxh3", "xxh128",
            "crc32c", "dropbox", "hidrive", "mailru", "quickxor"
        };

        /// <summary>The kinds of checksum a location keeps for its files, as rclone names them.</summary>
        public async Task<IReadOnlyList<string>> GetHashKinds(string remote, CancellationToken cancellationToken = default)
        {
            var output = await ExecuteCommand(new[] { "backend", "features", remote + ":" }, cancellationToken);
            return ReadHashKinds(output);
        }

        /// <summary>The "Hashes" rclone backend features lists.</summary>
        internal static IReadOnlyList<string> ReadHashKinds(string featuresJson)
        {
            var start = featuresJson.IndexOf('{');
            var end = featuresJson.LastIndexOf('}');
            if (start < 0 || end <= start)
            {
                return Array.Empty<string>();
            }

            using var document = JsonDocument.Parse(featuresJson.Substring(start, end - start + 1));
            if (!document.RootElement.TryGetProperty("Hashes", out var hashes) || hashes.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<string>();
            }

            return hashes.EnumerateArray()
                         .Select(h => h.GetString() ?? string.Empty)
                         .Where(h => h.Length > 0)
                         .ToList();
        }

        /// <summary>
        /// The kind of checksum to make a list with: one the location keeps, so nothing has to be
        /// read, preferring those other places keep too; SHA-256 read from the files when it keeps none.
        /// </summary>
        public static (string Kind, bool Download) ChooseHashKind(IReadOnlyCollection<string> kept)
        {
            foreach (var preferred in new[] { "sha256", "sha1", "md5" })
            {
                if (kept.Contains(preferred, StringComparer.OrdinalIgnoreCase))
                {
                    return (preferred, false);
                }
            }

            var other = kept.FirstOrDefault(k => KnownHashKinds.Contains(k, StringComparer.OrdinalIgnoreCase));
            return other != null ? (other.ToLowerInvariant(), false) : ("sha256", true);
        }

        /// <summary>
        /// The kind of checksum a list holds: what its file name ends in, when that names one, or
        /// else what the length of its first checksum says. Null when it does not look like one.
        /// </summary>
        public static string? HashKindOfList(string listFile, string firstLine)
        {
            var extension = Path.GetExtension(listFile).TrimStart('.').ToLowerInvariant();
            if (KnownHashKinds.Contains(extension))
            {
                return extension;
            }

            var hash = (firstLine ?? string.Empty).Trim().Split(' ', '\t').FirstOrDefault() ?? string.Empty;
            if (hash.Length == 0 || !hash.All(Uri.IsHexDigit))
            {
                return null;
            }

            return hash.Length switch
            {
                32 => "md5",
                40 => "sha1",
                64 => "sha256",
                128 => "sha512",
                8 => "crc32",
                _ => null
            };
        }

        /// <summary>
        /// Writes the checksum of every file under the path to a new file on this computer, one
        /// "checksum  path" line each, as sha256sum and its kind write them. Refuses a file that exists.
        /// Returns how many files it lists.
        /// </summary>
        public async Task<int> WriteChecksumList(
            string remote,
            string path,
            string hashKind,
            bool download,
            string listFile,
            CancellationToken cancellationToken = default)
        {
            if (File.Exists(listFile) || Directory.Exists(listFile))
            {
                throw new IOException(string.Format(DriveSync.WPF.Localization.LocalizationManager.Instance["ToolFileExists"], listFile));
            }

            var arguments = new List<string> { "hashsum", hashKind, BuildRemotePath(remote, path) };
            if (download)
            {
                arguments.Add("--download");
            }

            var output = await ExecuteCommand(arguments, cancellationToken);
            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            // CreateNew: a file that appeared meanwhile is left as it is.
            using (var stream = new FileStream(listFile, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                foreach (var line in lines)
                {
                    await writer.WriteAsync(line + "\n");
                }
            }

            return lines.Length;
        }

        /// <summary>
        /// Compares the files under the path with a checksum list made earlier, without changing
        /// anything. With download, every file is read to work its checksum out, for a location that
        /// does not keep the kind the list holds.
        /// </summary>
        public async Task<ChecksumReport> CheckAgainstChecksumList(
            string remote,
            string path,
            string hashKind,
            string listFile,
            bool download,
            CancellationToken cancellationToken = default)
        {
            var arguments = new List<string>
            {
                "checksum", hashKind, listFile, BuildRemotePath(remote, path),
                "--combined", "-"
            };

            if (download)
            {
                arguments.Add("--download");
            }

            // rclone ends with a failure whenever anything differs, so what it printed is read either way.
            var printed = new StringBuilder();
            string output;
            string? failure = null;

            try
            {
                output = await ExecuteCommand(arguments, cancellationToken, outputOnFailure: printed);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is not DriveSync.WPF.Services.RcloneGuardException)
            {
                output = printed.ToString();
                failure = ex.Message;
            }

            var report = ReadChecksumReport(output);
            var listedAnything = report.Matching + report.Changed.Count + report.Gone.Count +
                                 report.NotListed.Count + report.Unreadable.Count > 0;

            if (failure != null && !listedAnything)
            {
                // It failed before it compared anything: the list could not be read, or the folder not reached.
                throw new Exception(failure);
            }

            return report;
        }

        /// <summary>Reads what rclone checksum --combined said, one "symbol path" line per file.</summary>
        internal static ChecksumReport ReadChecksumReport(string combined)
        {
            var report = new ChecksumReport();

            foreach (var raw in combined.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (raw.Length < 3 || raw[1] != ' ')
                {
                    continue;
                }

                var file = raw.Substring(2);
                switch (raw[0])
                {
                    case '=':
                        report.Matching++;
                        break;
                    case '*':
                        report.Changed.Add(file);
                        break;
                    case '+':
                        // On the list (rclone's source) and not in the folder.
                        report.Gone.Add(file);
                        break;
                    case '-':
                        // In the folder and not on the list.
                        report.NotListed.Add(file);
                        break;
                    case '!':
                        report.Unreadable.Add(file);
                        break;
                }
            }

            return report;
        }

        /// <summary>
        /// Packs a folder into a new archive on this computer, its kind (ZIP, tar.gz and the rest)
        /// taken from the file name. What is in the folder sits at the top of the archive, as Windows
        /// makes them, so unpacking it into a folder named after it puts the folder back as it was.
        /// Refuses a file that exists.
        /// </summary>
        public async Task CreateArchive(
            string remote,
            string folder,
            string archiveFile,
            CancellationToken cancellationToken = default)
        {
            if (File.Exists(archiveFile) || Directory.Exists(archiveFile))
            {
                throw new IOException(string.Format(DriveSync.WPF.Localization.LocalizationManager.Instance["ToolFileExists"], archiveFile));
            }

            var source = BuildRemotePath(remote, (folder ?? string.Empty).Trim('/'));

            var arguments = new List<string> { "archive", "create", source, archiveFile };
            AppendBandwidthArgument(arguments, null, DriveSync.WPF.Services.RemoteKinds.ForTransfer(source, archiveFile));

            await ExecuteCommand(arguments, cancellationToken);
        }

        /// <summary>The file name endings rclone can unpack.</summary>
        public static readonly IReadOnlyList<string> ArchiveEndings = new[]
        {
            ".tar.gz", ".tgz", ".taz", ".tar.bz2", ".tb2", ".tbz", ".tbz2", ".tz2", ".tar.lz", ".tar.lz4",
            ".tar.xz", ".txz", ".tar.zst", ".tzst", ".tar.br", ".tar.sz", ".tar.mz", ".zip", ".tar"
        };

        /// <summary>The ending that makes a file an archive rclone can unpack, or null.</summary>
        public static string? ArchiveEnding(string fileName) =>
            ArchiveEndings.FirstOrDefault(e => fileName.EndsWith(e, StringComparison.OrdinalIgnoreCase) && fileName.Length > e.Length);

        /// <summary>
        /// A name for the folder an archive unpacks into, beside it: its own name without the
        /// ending, numbered when that is taken.
        /// </summary>
        public static string UnpackFolderName(string archiveName, IEnumerable<string> taken)
        {
            var ending = ArchiveEnding(archiveName) ?? Path.GetExtension(archiveName);
            var stem = archiveName.Substring(0, archiveName.Length - ending.Length).Trim();
            if (stem.Length == 0)
            {
                stem = archiveName;
            }

            var names = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
            var candidate = stem;
            for (var n = 2; names.Contains(candidate); n++)
            {
                candidate = $"{stem} ({n})";
            }

            return candidate;
        }

        /// <summary>
        /// Unpacks an archive into a new folder beside it, on the same location, and returns the
        /// folder's name. Never into a folder that is there already, where it could replace files.
        /// </summary>
        public async Task<string> ExtractArchive(
            string remote,
            string archivePath,
            CancellationToken cancellationToken = default)
        {
            var trimmed = (archivePath ?? string.Empty).Trim('/');
            var parent = RemoteEntry.ParentPath(trimmed).Trim('/');
            var archiveName = trimmed.Substring(trimmed.LastIndexOf('/') + 1);

            var present = await ListEntries(remote, parent, false, cancellationToken);
            var folderName = UnpackFolderName(archiveName, present.Select(p => p.Name));
            var destination = BuildRemotePath(remote, RemoteEntry.CombinePath(parent, folderName));
            var source = BuildRemotePath(remote, trimmed);

            var arguments = new List<string> { "archive", "extract", source, destination };
            AppendBandwidthArgument(arguments, null, DriveSync.WPF.Services.RemoteKinds.ForTransfer(source, destination));

            await ExecuteCommand(arguments, cancellationToken);
            return folderName;
        }

        /// <summary>
        /// Writes every file under the path to a new CSV file on this computer, with its size and
        /// when it was last changed, for a spreadsheet. Refuses a file that exists. Returns how many
        /// files it lists.
        /// </summary>
        public async Task<int> ExportFileList(
            string remote,
            string path,
            string csvFile,
            CancellationToken cancellationToken = default)
        {
            if (File.Exists(csvFile) || Directory.Exists(csvFile))
            {
                throw new IOException(string.Format(DriveSync.WPF.Localization.LocalizationManager.Instance["ToolFileExists"], csvFile));
            }

            var output = await ExecuteCommand(
                new[]
                {
                    "lsf", BuildRemotePath(remote, path), "-R", "--files-only",
                    "--format", "pst", "--csv", "--time-format", "2006-01-02 15:04:05"
                },
                cancellationToken);

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            // With a byte order mark, so Excel reads accented names as they are.
            using (var stream = new FileStream(csvFile, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(true)))
            {
                await writer.WriteAsync(DriveSync.WPF.Localization.LocalizationManager.Instance["FileListCsvHeader"] + "\r\n");
                foreach (var line in lines)
                {
                    await writer.WriteAsync(line + "\r\n");
                }
            }

            return lines.Length;
        }

        /// <summary>
        /// Puts one moment of a copy kept as dated folders back together, in a new folder beside
        /// them named "Restored …": that moment's changes folder, then the full copy it was compared
        /// with for every file the changes do not have. Neither folder is touched, and nothing in the
        /// new one is ever written twice. Returns the new folder's name.
        /// </summary>
        public async Task<string> AssembleDatedCopy(
            string remote,
            string parentPath,
            string changesFolder,
            CancellationToken cancellationToken = default)
        {
            var parent = (parentPath ?? string.Empty).Trim('/');
            var when = DriveSync.WPF.Services.RcloneIncremental.StampOf(changesFolder, DriveSync.WPF.Services.RcloneIncremental.ChangesPrefix)
                       ?? throw new InvalidOperationException(DriveSync.WPF.Localization.LocalizationManager.Instance["DatedNotChanges"]);

            var present = (await ListEntries(remote, parent, false, cancellationToken)).Select(e => e.Name).ToList();
            var full = DriveSync.WPF.Services.RcloneIncremental.FullFor(present, when)
                       ?? throw new InvalidOperationException(DriveSync.WPF.Localization.LocalizationManager.Instance["DatedNoFull"]);

            var restored = UnpackFolderName(
                "Restored " + changesFolder.Substring(DriveSync.WPF.Services.RcloneIncremental.ChangesPrefix.Length) + ".zip",
                present);
            var destination = BuildRemotePath(remote, RemoteEntry.CombinePath(parent, restored));

            // The changes first, into a folder that does not exist yet; then the full copy, which
            // adds only what is not there already.
            var changes = new List<string> { "copy", BuildRemotePath(remote, RemoteEntry.CombinePath(parent, changesFolder)), destination };
            AppendBandwidthArgument(changes, null, DriveSync.WPF.Services.RemoteKinds.ForTransfer(changes[1], destination));
            await ExecuteCommand(changes, cancellationToken);

            var rest = new List<string> { "copy", BuildRemotePath(remote, RemoteEntry.CombinePath(parent, full)), destination, "--ignore-existing" };
            AppendBandwidthArgument(rest, null, DriveSync.WPF.Services.RemoteKinds.ForTransfer(rest[1], destination));
            await ExecuteCommand(rest, cancellationToken);

            return restored;
        }
    }
}
