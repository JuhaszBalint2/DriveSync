using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Folders on this computer, and showing them in Windows Explorer.
    ///
    /// A folder on this computer is stored the same way as any other location, as something
    /// rclone can reach, which is what makes one side of a sync interchangeable with the other.
    /// The path is still a real path, though, and once someone is looking at their own
    /// Documents folder inside this application the obvious next thing to want is to open it
    /// where they normally work with it.
    /// </summary>
    public static class LocalPlaces
    {
        /// <summary>
        /// Where a location lives on this computer, or null if it does not live here. The path
        /// is not checked for existence; whoever is about to open it should do that.
        /// </summary>
        public static async Task<string?> PathOf(
            IRcloneService rcloneService,
            string? remoteName,
            string? pathWithin,
            CancellationToken cancellationToken = default)
        {
            if (rcloneService == null || string.IsNullOrWhiteSpace(remoteName))
            {
                return null;
            }

            Dictionary<string, string> config;

            try
            {
                config = await rcloneService.GetRemoteConfig(remoteName.TrimEnd(':'), cancellationToken);
            }
            catch (Exception)
            {
                return null;
            }

            if (config == null ||
                !config.TryGetValue("type", out var type) ||
                !RemoteDefinitions.IsLocalFolder(type, config) ||
                !config.TryGetValue("remote", out var root) ||
                string.IsNullOrWhiteSpace(root))
            {
                return null;
            }

            return Join(root, pathWithin);
        }

        /// <summary>
        /// A path below a folder on this computer. rclone names things below a location with
        /// forward slashes whatever the storage, so they become Windows separators here.
        /// </summary>
        public static string Join(string root, string? pathWithin)
        {
            var full = root.TrimEnd('\\', '/');

            if (!string.IsNullOrWhiteSpace(pathWithin))
            {
                full += "\\" + pathWithin.Trim('/', '\\').Replace('/', '\\');
            }

            return full;
        }

        /// <summary>
        /// A name from a location made into one file or folder name on this computer, changed the
        /// way rclone itself changes it when it copies a whole folder here. Other storage allows
        /// names that Windows does not: Google Drive, S3 and SFTP servers take a backslash or a
        /// colon in a name, and a name made only of dots. Put beside a folder as it stood, such
        /// a name was read as a path, and "..\..\x" or "C:\Windows\x" sent a download out of the
        /// folder that was chosen for it, to anywhere on the computer.
        /// </summary>
        public static string FileNameFor(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "_";
            }

            if (name == "." || name == "..")
            {
                return new string('\uFF0E', name.Length);
            }

            var built = new System.Text.StringBuilder(name.Length);

            foreach (var c in name)
            {
                built.Append(c switch
                {
                    '/' => '\uFF0F',
                    '\\' => '\uFF3C',
                    ':' => '\uFF1A',
                    '*' => '\uFF0A',
                    '?' => '\uFF1F',
                    '"' => '\uFF02',
                    '<' => '\uFF1C',
                    '>' => '\uFF1E',
                    '|' => '\uFF5C',
                    < ' ' => (char)(0x2400 + c),
                    _ => c
                });
            }

            // Windows drops a space or a dot at the end of a name, which would make it another
            // name; rclone keeps the last one by changing it, and so does this.
            var last = built[built.Length - 1];
            if (last == ' ')
            {
                built[built.Length - 1] = '\u2420';
            }
            else if (last == '.')
            {
                built[built.Length - 1] = '\uFF0E';
            }

            return built.ToString();
        }

        /// <summary>
        /// Where something of that name goes inside a folder on this computer: always directly
        /// in that folder, whatever the name says. Throws rather than give any other place.
        /// </summary>
        public static string ChildPath(string folder, string name)
        {
            var parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            var child = Path.GetFullPath(Path.Combine(parent + "\\", FileNameFor(name)));
            var childParent = Path.GetDirectoryName(child);

            if (childParent == null ||
                !string.Equals(Path.TrimEndingDirectorySeparator(childParent), parent, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException(string.Format(
                    Localization.LocalizationManager.Instance["DownloadNameOutside"], name, folder));
            }

            return child;
        }

        /// <summary>
        /// Opens a folder in Windows Explorer, or opens a file's folder with the file already
        /// highlighted. Returns false when there is nothing at that path any more, which is
        /// worth saying rather than opening a window on some unrelated folder, and which is
        /// what Explorer does when handed a path that has gone.
        /// </summary>
        public static bool Show(string? fullPath, ILogger? logger = null)
        {
            if (string.IsNullOrWhiteSpace(fullPath))
            {
                return false;
            }

            var isFile = File.Exists(fullPath);

            if (!isFile && !Directory.Exists(fullPath))
            {
                return false;
            }

            try
            {
                // Explorer is asked by name rather than by handing the path to the shell: a
                // folder opens as a window either way, but only this form can also single out
                // one file inside it.
                var arguments = isFile
                    ? "/select,\"" + fullPath + "\""
                    : "\"" + fullPath + "\"";

                // Named in full: a bare name is looked for in the current folder too, where
                // anything called explorer.exe would run, as an administrator if DriveSync is one.
                var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

                using var process = Process.Start(new ProcessStartInfo(explorer, arguments)
                {
                    UseShellExecute = true
                });

                return true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not show {Path} in Explorer", fullPath);
                return false;
            }
        }
    }
}
