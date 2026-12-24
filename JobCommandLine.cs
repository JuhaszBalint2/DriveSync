using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Runs a saved job from a shortcut or another program: DriveSync.exe --run-job "Photos backup".
    ///
    /// The job runs in DriveSync's window, the way its ▶ button runs it, with every question a run
    /// from the window asks. When DriveSync is open already, the job's name is passed to it through
    /// a pipe of this Windows account, and that copy runs it; otherwise this start opens the window
    /// and runs it once the locations are known.
    /// </summary>
    public static class JobCommandLine
    {
        public const string Argument = "--run-job";

        /// <summary>The job named after --run-job, by its name or its id.</summary>
        public static bool TryGetJob(IReadOnlyList<string> arguments, out string job)
        {
            job = string.Empty;
            for (var i = 0; arguments != null && i < arguments.Count - 1; i++)
            {
                if (string.Equals(arguments[i], Argument, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(arguments[i + 1]))
                {
                    job = arguments[i + 1].Trim();
                    return true;
                }
            }

            return false;
        }

        /// <summary>The saved job a name from the command line means: its id, or else its name, ignoring case.</summary>
        public static SavedJob? Find(IEnumerable<SavedJob> jobs, string wanted)
        {
            var list = jobs?.ToList() ?? new List<SavedJob>();
            var text = (wanted ?? string.Empty).Trim();

            return list.FirstOrDefault(j => string.Equals(j.Id, text, StringComparison.OrdinalIgnoreCase))
                   ?? list.FirstOrDefault(j => string.Equals(j.Name?.Trim(), text, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The pipe's name, one per Windows account, so another account's start cannot reach it.</summary>
        internal static string PipeName
        {
            get
            {
                string who;
                try
                {
                    who = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
                }
                catch
                {
                    who = Environment.UserName;
                }

                return "DriveSync.RunJob." + who + DriveSync.WPF.AppFolders.SignalSuffix;
            }
        }

        private static CancellationTokenSource? _listening;

        /// <summary>
        /// Takes job names from later starts while DriveSync runs, each handed to
        /// <paramref name="received"/> on whatever thread the pipe answered on.
        /// </summary>
        public static void Listen(Action<string> received, string? pipeName = null)
        {
            _listening?.Cancel();
            var stop = new CancellationTokenSource();
            _listening = stop;
            var name = pipeName ?? PipeName;

            _ = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        using var server = new NamedPipeServerStream(
                            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                        await server.WaitForConnectionAsync(stop.Token);

                        using var reader = new StreamReader(server, Encoding.UTF8, false, 1024, leaveOpen: true);
                        var line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5), stop.Token);

                        // Answered, so the start that sent it knows it arrived and can end.
                        var answer = Encoding.UTF8.GetBytes("OK\n");
                        await server.WriteAsync(answer, stop.Token);
                        await server.FlushAsync(stop.Token);

                        if (!string.IsNullOrWhiteSpace(line))
                        {
                            received(line.Trim());
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        Serilog.Log.Debug(ex, "A start asking for a job could not be heard");
                        try
                        {
                            await Task.Delay(500, stop.Token);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                    }
                }
            });
        }

        public static void StopListening()
        {
            _listening?.Cancel();
            _listening = null;
        }

        /// <summary>
        /// Hands a job's name to the DriveSync already running. True once it said it has it; false
        /// when nothing answered, and this start should run the job itself.
        /// </summary>
        public static bool HandOver(string job, string? pipeName = null)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", pipeName ?? PipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
                client.Connect(3000);

                var bytes = Encoding.UTF8.GetBytes(job.Replace('\n', ' ').Replace('\r', ' ') + "\n");
                client.Write(bytes, 0, bytes.Length);
                client.Flush();

                using var reader = new StreamReader(client, Encoding.UTF8, false, 64, leaveOpen: true);
                var answer = reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
                return string.Equals(answer?.Trim(), "OK", StringComparison.Ordinal);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ------------------------------------------------------------------ shortcuts

        /// <summary>A file name made of a job's name: anything Windows does not allow in one taken out.</summary>
        public static string ShortcutFileName(string jobName)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string((jobName ?? string.Empty).Select(c => invalid.Contains(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
            if (cleaned.Length == 0)
            {
                cleaned = "DriveSync job";
            }

            return cleaned + ".lnk";
        }

        /// <summary>
        /// Makes a shortcut that runs the job, in <paramref name="folder"/>. Never over a file that is
        /// there already: one of the same name is refused with an <see cref="IOException"/>. Returns
        /// the shortcut's path.
        /// </summary>
        public static string CreateShortcut(SavedJob job, string folder, string executable)
        {
            var path = Path.Combine(folder, ShortcutFileName(job.Name));
            if (File.Exists(path) || Directory.Exists(path))
            {
                throw new IOException("ShortcutExists:" + path);
            }

            var link = (IShellLinkW)new ShellLink();
            link.SetPath(executable);
            link.SetArguments(Argument + " \"" + job.Id + "\"");
            link.SetWorkingDirectory(Path.GetDirectoryName(executable) ?? string.Empty);
            link.SetDescription(job.Name);
            link.SetIconLocation(executable, 0);

            // Saved under a name of its own first and then moved to the one wanted, which refuses a
            // file that appeared meanwhile: no shortcut is ever written over anything.
            var temporary = Path.Combine(folder, "." + Guid.NewGuid().ToString("N") + ".lnk");
            ((IPersistFile)link).Save(temporary, true);
            File.Move(temporary, path, overwrite: false);
            return path;
        }

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr findData, int flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int showCmd);
            void SetShowCmd(int showCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
            void Resolve(IntPtr hwnd, int flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("0000010b-0000-0000-C000-000000000046")]
        private interface IPersistFile
        {
            void GetClassID(out Guid classId);
            [PreserveSig]
            int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName);
        }
    }
}
