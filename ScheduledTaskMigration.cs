using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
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
    /// Moves scheduled syncs left behind by older versions onto the direct call to rclone.
    ///
    /// Those versions registered the task as a shell command: Windows started PowerShell, and
    /// PowerShell started rclone. Nothing ships that way any more, but a task registered
    /// before the change keeps whatever command line it was created with for as long as it
    /// exists. Recreating them by hand would mean losing their schedules, so they are rewritten
    /// in place instead: same name, same triggers, same times, a different action.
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

            var shellAction = definition.Actions
                .OfType<TaskSched.ExecAction>()
                .FirstOrDefault(a =>
                    !string.IsNullOrEmpty(a.Path) &&
                    a.Path.IndexOf("powershell", StringComparison.OrdinalIgnoreCase) >= 0);

            if (shellAction == null)
            {
                // Already calling rclone itself, or doing something else entirely.
                return false;
            }

            var transfer = ReadTransfer(shellAction.Arguments);

            if (transfer == null)
            {
                logger?.LogWarning(
                    "{Task} runs through a shell but its command could not be read, so it was left alone",
                    task.Name);
                return false;
            }

            var rclonePath = AppSettings.ResolveRcloneExecutable();

            var arguments = rcloneService.BuildSyncArguments(
                transfer.Value.SourceRemote,
                transfer.Value.SourcePath,
                transfer.Value.TargetRemote,
                transfer.Value.TargetPath,
                transfer.Value.SyncType,
                dryRun: false,
                backupFolderName: task.Name).ToList();

            arguments.Add("--log-file");
            arguments.Add(ScheduledLogPath(task.Name));
            arguments.Add("--log-level");
            arguments.Add("INFO");
            arguments.Add("--stats");
            arguments.Add("1m");
            arguments.Add("--stats-one-line");

            definition.Actions.Clear();
            definition.Actions.Add(new TaskSched.ExecAction(
                rclonePath,
                WindowsCommandLine.For(arguments),
                System.IO.Path.GetDirectoryName(rclonePath)));

            // Keeps the name, the triggers and every other setting exactly as they were.
            task.RegisterChanges();

            // Schedules from before records were kept have none; this one now does.
            _ = rcloneService.RecordKeptDestination(
                arguments,
                transfer.Value.SourceRemote,
                transfer.Value.SourcePath,
                transfer.Value.TargetRemote,
                transfer.Value.TargetPath,
                transfer.Value.SyncType);

            logger?.LogInformation("{Task} now starts rclone directly", task.Name);

            return true;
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
