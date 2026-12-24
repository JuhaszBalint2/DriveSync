using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using DriveSync.Infrastructure.Services;
using Microsoft.Extensions.Logging;
using TaskSched = Microsoft.Win32.TaskScheduler;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// One command line from a list of arguments, quoted the way Windows itself takes them
    /// apart again.
    ///
    /// Task Scheduler stores a single string, and every Windows program splits that string by
    /// the same rules: an argument containing a space is wrapped in quotes, a quote within it
    /// is escaped with a backslash, and backslashes are doubled only where they run up against
    /// a quote. Following those rules exactly is what lets a folder called "Bob's Files", one
    /// with accented letters, or one ending in a backslash survive the trip — which is the job
    /// a shell used to be doing here.
    /// </summary>
    public static class WindowsCommandLine
    {
        public static string For(IEnumerable<string> arguments) =>
            string.Join(" ", arguments.Select(Quote));

        public static string Quote(string argument)
        {
            argument ??= string.Empty;

            if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
            {
                return argument;
            }

            var quoted = new StringBuilder("\"");
            var backslashes = 0;

            foreach (var character in argument)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (character == '"')
                {
                    // Every backslash before a quote is doubled, and the quote escaped.
                    quoted.Append('\\', backslashes * 2 + 1).Append('"');
                    backslashes = 0;
                    continue;
                }

                quoted.Append('\\', backslashes).Append(character);
                backslashes = 0;
            }

            // Backslashes at the very end would otherwise escape the closing quote.
            quoted.Append('\\', backslashes * 2).Append('"');

            return quoted.ToString();
        }
    }

    /// <summary>
    /// Moves scheduled syncs left behind by older versions onto the current way of running.
    ///
    /// A schedule is now carried out by this application, started by Windows with the
    /// schedule's name. Two older kinds exist: a shell command that started rclone, and a
    /// direct call to rclone with everything fixed in the command line. A task keeps whatever
    /// action it was created with for as long as it exists, and recreating them by hand would
    /// lose their schedules, so they are rewritten in place: same name, same triggers, same
    /// times, a different action. Tasks already in the current form are only touched when the
    /// application has moved, so their action points at a copy that is no longer there.
    ///
    /// It runs at every start and does nothing when there is nothing to do, so a machine that
    /// has already been seen, or was never affected, pays only one look at the task list.
    /// </summary>
    public static class ScheduledTaskMigration
    {
        private const string TaskNamePrefix = "DriveSync_";

        /// <summary>How many tasks were moved across. Zero is the ordinary answer.</summary>
        public static int Run(IRcloneService rcloneService, ILogger logger)
        {
            var moved = 0;

            try
            {
                using var service = new TaskSched.TaskService();

                var ours = service.RootFolder.AllTasks
                    .Where(t => t.Name.StartsWith(TaskNamePrefix, StringComparison.OrdinalIgnoreCase));

                foreach (var task in ours)
                {
                    try
                    {
                        if (Rewrite(task, rcloneService, logger))
                        {
                            moved++;
                        }
                    }
                    catch (Exception ex)
                    {
                        // One task that cannot be read or written must not stop the others,
                        // and a task left as it was still runs; it is only still using a shell.
                        logger?.LogWarning(ex, "Could not move {Task} off the shell", task.Name);
                    }
                }
            }
            catch (Exception ex)
            {
                logger?.LogDebug(ex, "Could not look over the scheduled tasks");
            }

            return moved;
        }

        private static bool Rewrite(TaskSched.Task task, IRcloneService rcloneService, ILogger logger)
        {
            var definition = task.Definition;

            var action = definition.Actions.OfType<TaskSched.ExecAction>().FirstOrDefault();
            if (action == null || string.IsNullOrWhiteSpace(action.Path))
            {
                return false;
            }

            var program = Path.GetFileNameWithoutExtension(action.Path.Trim().Trim('"'));
            var isShell = program.Equals("powershell", StringComparison.OrdinalIgnoreCase) ||
                          program.Equals("pwsh", StringComparison.OrdinalIgnoreCase);
            var isRclone = program.Equals("rclone", StringComparison.OrdinalIgnoreCase);
            var isOurs = ScheduledRun.IsOurAction(action);

            if (!isShell && !isRclone && !isOurs)
            {
                // Something else that happens to carry the prefix. Left exactly as it is.
                return false;
            }

            if (isOurs)
            {
                var samePlace = string.Equals(
                    SafeFullPath(action.Path),
                    SafeFullPath(ScheduledRun.CurrentExecutable),
                    StringComparison.OrdinalIgnoreCase);

                // Pointed at this copy only when the one it names is gone, which is what a moved
                // installation looks like. Another copy that is still there, an installed one
                // beside one being tried out, used to have every schedule taken from it whenever
                // the other started, and back again the next time it did.
                var namedCopyThere = File.Exists(action.Path.Trim().Trim('"'));

                // Left starting the copy it names. Its run level is TaskRights' to put right,
                // which can ask for the permission changing an older task takes.
                if (samePlace || namedCopyThere)
                {
                    return false;
                }
            }
            else if (ScheduledRun.ReadSettings(task) == null)
            {
                // No record of what the schedule is for, so it is read back out of the old
                // command. A command this application did not write is left alone rather than
                // guessed at.
                var transfer = isShell ? ReadTransfer(action.Arguments) : ReadRcloneTransfer(action.Arguments);

                if (transfer == null)
                {
                    logger?.LogWarning(
                        "{Task} uses an older command that could not be read, so it was left alone",
                        task.Name);
                    return false;
                }

                // Marked as partial: enough to run, not enough to reopen the form, which
                // would otherwise show default times and put them on a schedule that has its own.
                definition.Data = JsonSerializer.Serialize(new Dictionary<string, string>
                {
                    ["source"] = transfer.Value.SourceRemote,
                    ["sourcePath"] = transfer.Value.SourcePath,
                    ["target"] = transfer.Value.TargetRemote,
                    ["targetPath"] = transfer.Value.TargetPath,
                    ["mode"] = transfer.Value.SyncType.ToString(),
                    ["partial"] = "1"
                });
            }

            definition.Actions.Clear();
            definition.Actions.Add(ScheduledRun.ActionFor(task.Name));

            // With the person's own rights, as the application now runs; see TaskRights.
            definition.Principal.RunLevel = TaskRights.Level;

            // Keeps the name, the triggers and every other setting exactly as they were.
            task.RegisterChanges();

            logger?.LogInformation("{Task} is now carried out by the application", task.Name);

            return true;
        }

        private static string SafeFullPath(string path)
        {
            try
            {
                return Path.GetFullPath(path.Trim().Trim('"'));
            }
            catch
            {
                return path ?? string.Empty;
            }
        }

        public static string ScheduledLogPath(string taskName) => System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriveSync",
            "Logs",
            "ScheduledSync-" + taskName + ".log");

        private readonly record struct Transfer(
            string SourceRemote,
            string SourcePath,
            string TargetRemote,
            string TargetPath,
            SyncType SyncType);

        /// <summary>
        /// What an older task was actually transferring, read back out of the shell command
        /// it was registered with. Null when the command is not one this application wrote,
        /// in which case the task is left exactly as it is.
        /// </summary>
        private static Transfer? ReadTransfer(string arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments))
            {
                return null;
            }

            var script = ScriptFrom(arguments);

            if (script == null)
            {
                return null;
            }

            var words = ReadWords(script);

            // & 'rclone.exe' <verb> 'source:path' 'target:path' --log-file ...
            var verbAt = words.FindIndex(w =>
                w == "sync" || w == "copy" || w == "move");

            if (verbAt < 0 || words.Count < verbAt + 3)
            {
                return null;
            }

            var source = SplitRemote(words[verbAt + 1]);
            var target = SplitRemote(words[verbAt + 2]);

            if (source == null || target == null)
            {
                return null;
            }

            var syncType = words[verbAt] switch
            {
                "copy" => SyncType.Backup,
                "move" => SyncType.Move,
                _ => SyncType.Mirror
            };

            return new Transfer(
                source.Value.Remote, source.Value.Path,
                target.Value.Remote, target.Value.Path,
                syncType);
        }

        /// <summary>
        /// What a task that called rclone directly was transferring. Its command line was
        /// written with the Windows quoting rules, so it is split with the Windows function
        /// that applies them, which is the one exact inverse there is.
        /// </summary>
        private static Transfer? ReadRcloneTransfer(string arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments))
            {
                return null;
            }

            var words = SplitCommandLine(arguments);

            var verbAt = words.FindIndex(w =>
                w == "sync" || w == "copy" || w == "move" || w == "bisync");

            if (verbAt < 0 || words.Count < verbAt + 3)
            {
                return null;
            }

            var source = SplitRemote(words[verbAt + 1]);
            var target = SplitRemote(words[verbAt + 2]);

            if (source == null || target == null)
            {
                return null;
            }

            var syncType = words[verbAt] switch
            {
                "copy" => SyncType.Backup,
                "move" => SyncType.Move,
                "bisync" => SyncType.TwoWay,
                _ => SyncType.Mirror
            };

            return new Transfer(
                source.Value.Remote, source.Value.Path,
                target.Value.Remote, target.Value.Path,
                syncType);
        }

        [DllImport("shell32.dll", SetLastError = true)]
        private static extern IntPtr CommandLineToArgvW(
            [MarshalAs(UnmanagedType.LPWStr)] string commandLine, out int count);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        private static List<string> SplitCommandLine(string arguments)
        {
            var words = new List<string>();

            // The first word of a command line is read by different rules, as a program
            // name, so a stand-in is put there and dropped.
            var list = CommandLineToArgvW("x " + arguments, out var count);
            if (list == IntPtr.Zero)
            {
                return words;
            }

            try
            {
                for (var i = 1; i < count; i++)
                {
                    words.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, i * IntPtr.Size)) ?? string.Empty);
                }
            }
            finally
            {
                LocalFree(list);
            }

            return words;
        }

        /// <summary>
        /// The command the shell was asked to run. Older builds passed it as text after
        /// -Command; older ones still passed it base64 encoded, which is read here only so
        /// those tasks can be moved off it too.
        /// </summary>
        private static string ScriptFrom(string arguments)
        {
            const string encoded = "-EncodedCommand ";
            var at = arguments.IndexOf(encoded, StringComparison.OrdinalIgnoreCase);

            if (at >= 0)
            {
                var payload = arguments.Substring(at + encoded.Length).Trim();
                var end = payload.IndexOf(' ');

                if (end > 0)
                {
                    payload = payload.Substring(0, end);
                }

                try
                {
                    return Encoding.Unicode.GetString(Convert.FromBase64String(payload));
                }
                catch
                {
                    return null;
                }
            }

            const string command = "-Command ";
            at = arguments.IndexOf(command, StringComparison.OrdinalIgnoreCase);

            return at < 0 ? null : arguments.Substring(at + command.Length);
        }

        /// <summary>
        /// The words of the old command. A quoted word keeps its spaces, and a doubled
        /// apostrophe inside one is a single apostrophe, which is how it was written.
        /// </summary>
        private static List<string> ReadWords(string script)
        {
            var words = new List<string>();
            var current = new StringBuilder();
            var quoted = false;
            var started = false;

            for (var i = 0; i < script.Length; i++)
            {
                var character = script[i];

                if (character == '\'')
                {
                    if (quoted && i + 1 < script.Length && script[i + 1] == '\'')
                    {
                        current.Append('\'');
                        i++;
                        continue;
                    }

                    quoted = !quoted;
                    started = true;
                    continue;
                }

                if (character == ' ' && !quoted)
                {
                    if (current.Length > 0 || started)
                    {
                        words.Add(current.ToString());
                        current.Clear();
                        started = false;
                    }

                    continue;
                }

                current.Append(character);
            }

            if (current.Length > 0 || started)
            {
                words.Add(current.ToString());
            }

            return words;
        }

        private static (string Remote, string Path)? SplitRemote(string operand)
        {
            if (string.IsNullOrWhiteSpace(operand))
            {
                return null;
            }

            var colon = operand.IndexOf(':');

            return colon <= 0
                ? null
                : (operand.Substring(0, colon), operand.Substring(colon + 1));
        }
    }
}
