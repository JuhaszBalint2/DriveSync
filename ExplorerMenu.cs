using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DriveSync.WPF.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// "Sync with DriveSync" on the right click menu of folders in Windows Explorer, which opens
    /// DriveSync with that folder as the source.
    ///
    /// Written for the signed in user only, under their own part of the registry, so it needs no
    /// administrator rights to add or take away and touches nobody else's menus. On Windows 11
    /// it is on the full menu, under "Show more options", where every program that has not been
    /// packaged for the Store puts its entries.
    /// </summary>
    public static class ExplorerMenu
    {
        /// <summary>The argument a start from the menu carries, followed by the folder.</summary>
        public const string Argument = "--open-folder";

        private const string VerbName = "DriveSync.Sync";

        // The folder itself, and the empty space inside an open folder.
        private static readonly string[] Places =
        {
            @"Software\Classes\Directory\shell\" + VerbName,
            @"Software\Classes\Directory\Background\shell\" + VerbName
        };

        /// <summary>The folder a start from the menu was for, if it was one.</summary>
        public static bool TryGetFolder(IReadOnlyList<string> arguments, out string folder)
        {
            folder = string.Empty;

            for (var i = 0; arguments != null && i < arguments.Count - 1; i++)
            {
                if (string.Equals(arguments[i], Argument, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(arguments[i + 1]))
                {
                    // A drive's root arrives as C:" once Windows has read the closing quote as
                    // escaped by the backslash before it.
                    folder = arguments[i + 1].Trim().Trim('"');
                    return folder.Length > 0;
                }
            }

            return false;
        }

        /// <summary>
        /// Puts the entry on the menu or takes it off, to match the setting. Done at every start
        /// as well, which points it at this copy of the application if it has been moved and
        /// words it in the language now chosen.
        /// </summary>
        public static void Apply(bool wanted, ILogger? logger)
        {
            try
            {
                if (!wanted)
                {
                    foreach (var place in Places)
                    {
                        Registry.CurrentUser.DeleteSubKeyTree(place, throwOnMissingSubKey: false);
                    }

                    return;
                }

                var executable = ScheduledRun.CurrentExecutable;
                if (!File.Exists(executable))
                {
                    return;
                }

                // Left with another copy of DriveSync that is still there: taken over only from one
                // that has gone. Every start of a second copy used to point the menu at itself.
                var named = NamedExecutable();
                if (named != null && File.Exists(named) &&
                    !string.Equals(Path.GetFullPath(named), Path.GetFullPath(executable), StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetFileName(named), Path.GetFileName(executable), StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var label = LocalizationManager.Instance["ExplorerMenuLabel"];

                foreach (var place in Places)
                {
                    using var verb = Registry.CurrentUser.CreateSubKey(place);
                    verb.SetValue(string.Empty, label);
                    verb.SetValue("Icon", "\"" + executable + "\",0");

                    using var command = verb.CreateSubKey("command");

                    // %V is the folder clicked, or the folder open when its empty space was.
                    command.SetValue(string.Empty, "\"" + executable + "\" " + Argument + " \"%V\"");
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not {Change} the Explorer menu entry", wanted ? "add" : "remove");
            }
        }

        /// <summary>The program the menu entry starts now, or null when there is no entry.</summary>
        private static string? NamedExecutable()
        {
            try
            {
                using var command = Registry.CurrentUser.OpenSubKey(Places[0] + @"\command");
                if (command?.GetValue(string.Empty) is not string value || !value.StartsWith("\"", StringComparison.Ordinal))
                {
                    return null;
                }

                var end = value.IndexOf('"', 1);
                return end > 1 ? value.Substring(1, end - 1) : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Whether the entry is on the menu now, pointing at this copy of the application.</summary>
        public static bool IsPresent()
        {
            try
            {
                using var command = Registry.CurrentUser.OpenSubKey(Places[0] + @"\command");
                return command?.GetValue(string.Empty) is string value &&
                       value.Contains(ScheduledRun.CurrentExecutable, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        // ------------------------------------------------------------------ handing over

        /// <summary>
        /// Where a second start leaves the folder it was asked to open, for the copy already
        /// running to pick up. The two talk only through a signal, which carries nothing, so the
        /// folder is left here first and the signal sent after.
        /// </summary>
        private static string HandoverDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "Handover");

        public static void LeaveForRunningCopy(string folder)
        {
            try
            {
                Directory.CreateDirectory(HandoverDirectory);
                // Named by the moment, so several folders chosen in quick succession are taken in
                // the order they were chosen; a file's own time is too coarse to tell them apart.
                var name = DateTime.UtcNow.Ticks.ToString("D19", System.Globalization.CultureInfo.InvariantCulture) +
                           "-" + Guid.NewGuid().ToString("N") + ".txt";
                File.WriteAllText(Path.Combine(HandoverDirectory, name), folder);
            }
            catch
            {
                // The window still comes forward; only the folder is lost.
            }
        }

        /// <summary>The folders left by other starts, oldest first, each taken only once.</summary>
        public static IReadOnlyList<string> TakeLeftFolders()
        {
            var folders = new List<string>();

            try
            {
                if (!Directory.Exists(HandoverDirectory))
                {
                    return folders;
                }

                foreach (var file in new DirectoryInfo(HandoverDirectory).GetFiles("*.txt").OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    try
                    {
                        // Left over from long ago, when nothing was running to take it: not acted on now.
                        if (DateTime.UtcNow - file.CreationTimeUtc < TimeSpan.FromMinutes(2))
                        {
                            var folder = File.ReadAllText(file.FullName).Trim();
                            if (folder.Length > 0)
                            {
                                folders.Add(folder);
                            }
                        }

                        file.Delete();
                    }
                    catch
                    {
                        // Being written still, or gone already.
                    }
                }
            }
            catch
            {
                // Nothing to take.
            }

            return folders;
        }
    }
}
