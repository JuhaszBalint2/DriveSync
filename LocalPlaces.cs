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

                using var process = Process.Start(new ProcessStartInfo("explorer.exe", arguments)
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
