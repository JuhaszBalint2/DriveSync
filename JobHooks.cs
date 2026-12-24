using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// What happens around one run of a saved job or a schedule: waking a NAS first, a command
    /// before and one after, and putting the computer to sleep or shutting it down at the end.
    ///
    /// Not for following a folder as it changes: that runs after every change, and a command,
    /// let alone shutting down, after every saved file is never what is meant.
    /// </summary>
    public sealed class JobHooks
    {
        /// <summary>The network card address of a computer or NAS to wake first, or empty.</summary>
        public string WakeMac { get; set; } = string.Empty;

        /// <summary>
        /// A name or address that answers once the woken machine is up. The run waits for it, up
        /// to <see cref="WakeWaitSeconds"/>; empty to wait that long without asking.
        /// </summary>
        public string WakeHost { get; set; } = string.Empty;

        public int WakeWaitSeconds { get; set; } = 60;

        /// <summary>A command run before the sync, through the Windows command prompt, or empty.</summary>
        public string BeforeCommand { get; set; } = string.Empty;

        /// <summary>Whether the sync is left out when the command before it fails.</summary>
        public bool StopIfBeforeFails { get; set; } = true;

        /// <summary>A command run after the sync, however it ended, or empty.</summary>
        public string AfterCommand { get; set; } = string.Empty;

        /// <summary>The command after only when the sync succeeded.</summary>
        public bool AfterOnlyOnSuccess { get; set; }

        /// <summary>"", "sleep", "hibernate" or "shutdown", once everything else is done.</summary>
        public string AfterPower { get; set; } = string.Empty;

        public static readonly string[] PowerChoices = { string.Empty, "sleep", "hibernate", "shutdown" };

        /// <summary>Whether anything at all is to happen around a run.</summary>
        public bool IsEmpty =>
            string.IsNullOrWhiteSpace(WakeMac) &&
            string.IsNullOrWhiteSpace(BeforeCommand) &&
            string.IsNullOrWhiteSpace(AfterCommand) &&
            string.IsNullOrEmpty(AfterPower);

        /// <summary>The same, tidied: anything unknown or out of range back to what is safe.</summary>
        public JobHooks Cleaned()
        {
            return new JobHooks
            {
                WakeMac = (WakeMac ?? string.Empty).Trim(),
                WakeHost = (WakeHost ?? string.Empty).Trim(),
                WakeWaitSeconds = Math.Clamp(WakeWaitSeconds, 0, 900),
                BeforeCommand = (BeforeCommand ?? string.Empty).Trim(),
                StopIfBeforeFails = StopIfBeforeFails,
                AfterCommand = (AfterCommand ?? string.Empty).Trim(),
                AfterOnlyOnSuccess = AfterOnlyOnSuccess,
                AfterPower = PowerChoices.Contains(AfterPower ?? string.Empty, StringComparer.Ordinal) ? AfterPower ?? string.Empty : string.Empty
            };
        }

        public string ToJson() => JsonSerializer.Serialize(Cleaned());

        /// <summary>Read back from <see cref="ToJson"/>; nothing to do when it cannot be read.</summary>
        public static JobHooks FromJson(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new JobHooks();
            }

            try
            {
                return (JsonSerializer.Deserialize<JobHooks>(json) ?? new JobHooks()).Cleaned();
            }
            catch (JsonException)
            {
                return new JobHooks();
            }
        }

        /// <summary>
        /// The six bytes of a network card address written as "AA:BB:CC:DD:EE:FF",
        /// "AA-BB-CC-DD-EE-FF" or "AABBCCDDEEFF"; null when it is none of these.
        /// </summary>
        public static byte[]? ParseMac(string? text)
        {
            var hex = new string((text ?? string.Empty).Where(c => c != ':' && c != '-' && c != '.' && !char.IsWhiteSpace(c)).ToArray());
            if (hex.Length != 12)
            {
                return null;
            }

            var bytes = new byte[6];
            for (var i = 0; i < 6; i++)
            {
                if (!byte.TryParse(hex.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
                {
                    return null;
                }
            }

            return bytes;
        }

        /// <summary>
        /// The packet that wakes a machine: six bytes of 0xFF, then its address sixteen times.
        /// </summary>
        public static byte[] MagicPacket(byte[] mac)
        {
            var packet = new byte[6 + 16 * 6];
            for (var i = 0; i < 6; i++)
            {
                packet[i] = 0xFF;
            }

            for (var i = 0; i < 16; i++)
            {
                Buffer.BlockCopy(mac, 0, packet, 6 + i * 6, 6);
            }

            return packet;
        }
    }

    /// <summary>Carries out a run's <see cref="JobHooks"/>.</summary>
    public static class JobHookRunner
    {
        /// <summary>How long a command may run before it is no longer waited for.</summary>
        internal static TimeSpan CommandTimeout = TimeSpan.FromMinutes(30);

        /// <summary>Where the wake-up packet is sent. Tests point it at this computer.</summary>
        internal static IPEndPoint[] WakeTargets =
        {
            new IPEndPoint(IPAddress.Broadcast, 9),
            new IPEndPoint(IPAddress.Broadcast, 7)
        };

        /// <summary>
        /// What puts the computer to sleep or shuts it down. Tests replace it, so that nothing
        /// they run can ever turn this computer off.
        /// </summary>
        internal static Func<string, bool> PowerAction = PerformPowerAction;

        /// <summary>
        /// Wakes the machine and runs the command before. False when the run should not go ahead:
        /// the command failed and that was to stop it. What was done is said in <paramref name="said"/>.
        /// </summary>
        public static async Task<(bool Proceed, string Said)> BeforeAsync(
            JobHooks? hooks, string jobName, CancellationToken cancellationToken)
        {
            var said = new StringBuilder();
            if (hooks == null || hooks.IsEmpty)
            {
                return (true, string.Empty);
            }

            hooks = hooks.Cleaned();
            var text = LocalizationManager.Instance;

            if (hooks.WakeMac.Length > 0)
            {
                var mac = JobHooks.ParseMac(hooks.WakeMac);
                if (mac == null)
                {
                    said.AppendLine(string.Format(text["HookWakeBadMac"], hooks.WakeMac));
                }
                else
                {
                    var woke = await WakeAsync(mac, hooks.WakeHost, hooks.WakeWaitSeconds, cancellationToken);
                    said.AppendLine(woke);
                }
            }

            if (hooks.BeforeCommand.Length > 0)
            {
                var (code, output) = await RunCommandAsync(hooks.BeforeCommand, jobName, null, cancellationToken);
                said.AppendLine(DescribeCommand(text["HookBeforeRan"], code, output));

                if (code != 0 && hooks.StopIfBeforeFails)
                {
                    said.AppendLine(text["HookBeforeStopped"]);
                    return (false, said.ToString().TrimEnd());
                }
            }

            return (true, said.ToString().TrimEnd());
        }

        /// <summary>
        /// The command after, then sleep or shut down. <paramref name="countdown"/>, where there is
        /// someone to ask, shows that the computer is about to go and lets it be stopped; it answers
        /// false to stop. Not given, the run waits a minute instead and goes ahead.
        /// </summary>
        public static async Task<string> AfterAsync(
            JobHooks? hooks,
            string jobName,
            bool succeeded,
            bool cancelledByUser,
            Func<string, Task<bool>>? countdown,
            CancellationToken cancellationToken)
        {
            if (hooks == null || hooks.IsEmpty)
            {
                return string.Empty;
            }

            hooks = hooks.Cleaned();
            var text = LocalizationManager.Instance;
            var said = new StringBuilder();

            if (hooks.AfterCommand.Length > 0 && (succeeded || !hooks.AfterOnlyOnSuccess))
            {
                var (code, output) = await RunCommandAsync(
                    hooks.AfterCommand, jobName, succeeded ? "success" : cancelledByUser ? "cancelled" : "failed", cancellationToken);
                said.AppendLine(DescribeCommand(text["HookAfterRan"], code, output));
            }

            // Not after a run the user stopped: they are at the computer, and stopped it for a reason.
            if (hooks.AfterPower.Length > 0 && !cancelledByUser)
            {
                var what = text["HookPower_" + hooks.AfterPower];
                var go = countdown != null
                    ? await countdown(what)
                    : await WaitAMinute(cancellationToken);

                if (!go)
                {
                    said.AppendLine(string.Format(text["HookPowerStopped"], what));
                }
                else if (PowerAction(hooks.AfterPower))
                {
                    said.AppendLine(string.Format(text["HookPowerDone"], what));
                }
                else
                {
                    said.AppendLine(string.Format(text["HookPowerFailed"], what));
                }
            }

            return said.ToString().TrimEnd();
        }

        private static async Task<bool> WaitAMinute(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(60), cancellationToken);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        private static string DescribeCommand(string format, int code, string output)
        {
            var line = string.Format(format, code);
            var shown = output.Trim();
            if (shown.Length > 600)
            {
                shown = shown.Substring(shown.Length - 600);
            }

            return shown.Length == 0 ? line : line + Environment.NewLine + shown;
        }

        /// <summary>
        /// Sends the wake-up packet, then waits for the machine to answer, or the time given when
        /// there is nothing to ask. Says how it went.
        /// </summary>
        public static async Task<string> WakeAsync(byte[] mac, string host, int waitSeconds, CancellationToken cancellationToken)
        {
            var text = LocalizationManager.Instance;
            var packet = JobHooks.MagicPacket(mac);
            var macText = string.Join(":", mac.Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

            try
            {
                using var udp = new UdpClient();
                udp.EnableBroadcast = true;

                // Three times over a couple of seconds: a single packet is easily lost, and a
                // machine that is already awake ignores the rest.
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    foreach (var target in WakeTargets)
                    {
                        await udp.SendAsync(packet, packet.Length, target);
                    }

                    await Task.Delay(500, cancellationToken);
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                return string.Format(text["HookWakeFailed"], macText, ex.Message);
            }

            if (waitSeconds <= 0)
            {
                return string.Format(text["HookWakeSent"], macText);
            }

            if (string.IsNullOrWhiteSpace(host))
            {
                await Task.Delay(TimeSpan.FromSeconds(waitSeconds), cancellationToken);
                return string.Format(text["HookWakeSentWaited"], macText, waitSeconds);
            }

            var until = DateTime.UtcNow.AddSeconds(waitSeconds);
            using var ping = new Ping();
            while (DateTime.UtcNow < until)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var reply = await ping.SendPingAsync(host.Trim(), 1500);
                    if (reply.Status == IPStatus.Success)
                    {
                        return string.Format(text["HookWakeAnswered"], host.Trim());
                    }
                }
                catch (PingException)
                {
                    // Not known on the network yet; asked again.
                }

                await Task.Delay(2000, cancellationToken);
            }

            return string.Format(text["HookWakeNoAnswer"], host.Trim(), waitSeconds);
        }

        /// <summary>
        /// Runs a command the way the Windows command prompt would, with no window, and waits for it,
        /// up to <see cref="CommandTimeout"/>. The job's name, and after a run how it ended, are given
        /// to it as DRIVESYNC_JOB and DRIVESYNC_RESULT. A command still going at the time limit is left
        /// running and counts as failed. Returns its exit code, -1 when it could not be started or was
        /// not waited for to the end, and what it printed.
        /// </summary>
        public static async Task<(int Code, string Output)> RunCommandAsync(
            string command, string jobName, string? result, CancellationToken cancellationToken)
        {
            var output = new StringBuilder();
            // Windows' own, never the one ComSpec names: any program can set ComSpec for this
            // user without administrator rights, and DriveSync can be started as one.
            var shell = System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe");

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = shell,
                    // /s with the whole command in quotes: cmd takes away only the outer pair, so
                    // the command keeps every quote of its own.
                    Arguments = "/d /s /c \"" + command + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                }
            };

            process.StartInfo.Environment["DRIVESYNC_JOB"] = jobName ?? string.Empty;
            if (result != null)
            {
                process.StartInfo.Environment["DRIVESYNC_RESULT"] = result;
            }

            process.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };

            var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => ended.TrySetResult();

            try
            {
                process.Start();
            }
            catch (Exception ex)
            {
                return (-1, ex.Message);
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            // Waited for until the command itself ends, not until all its output has closed: a
            // program it starts and leaves running, a helper or a VPN, holds that output open, and
            // the run used to wait the whole time limit for it and then count the command as failed.
            try
            {
                if (!process.HasExited)
                {
                    await ended.Task.WaitAsync(CommandTimeout, cancellationToken);
                }
            }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
            {
                // Left running: it is the user's own command, and only they know whether ending it
                // part way would do harm.
                lock (output)
                {
                    output.AppendLine(LocalizationManager.Instance["HookCommandNotWaited"]);
                    return (-1, output.ToString());
                }
            }

            // What it printed is read to its end, for a moment only, for the same reason.
            try
            {
                using var drain = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await process.WaitForExitAsync(drain.Token);
            }
            catch (OperationCanceledException)
            {
                // Something it started still holds its output; what came so far is kept.
            }

            lock (output)
            {
                return (process.ExitCode, output.ToString());
            }
        }

        [DllImport("powrprof.dll", SetLastError = true)]
        private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

        /// <summary>Puts the computer to sleep, hibernates it, or starts Windows' own shutdown.</summary>
        private static bool PerformPowerAction(string action)
        {
            try
            {
                switch (action)
                {
                    case "sleep":
                        return SetSuspendState(false, false, false);

                    case "hibernate":
                        return SetSuspendState(true, false, false);

                    case "shutdown":
                        // Windows' own shutdown, a minute from now with its own notice, which
                        // "shutdown /a" still stops. Programs with unsaved work are asked, not forced.
                        using (var process = Process.Start(new ProcessStartInfo
                        {
                            FileName = System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"),
                            Arguments = "/s /t 60 /c \"DriveSync\"",
                            UseShellExecute = false,
                            CreateNoWindow = true
                        }))
                        {
                            process?.WaitForExit(10000);
                            return process != null && process.ExitCode == 0;
                        }

                    default:
                        return false;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
