using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using Serilog;

// The coordinator's clock and its view of the connection and of the user are replaced in tests.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("logictest")]

namespace DriveSync.WPF.Services
{
    /// <summary>One running rclone whose speed the coordinator sets.</summary>
    public sealed class BandwidthMember : IDisposable
    {
        internal BandwidthMember(RcloneRemoteControl control, string kind, Func<AppSettings?>? settings, BandwidthUse use)
        {
            Control = control;
            Kind = kind;
            Settings = settings;
            Use = use;
        }

        public RcloneRemoteControl Control { get; }

        /// <summary>What it is, for the log: a sync, a share, a copy from the folder browser.</summary>
        public string Kind { get; }

        /// <summary>Limits of its own, as a schedule may have; null to follow the application's and share them.</summary>
        internal Func<AppSettings?>? Settings { get; }

        /// <summary>The form its limit takes: apart for cloud storage, single for other network storage, none for local disks.</summary>
        public BandwidthUse Use { get; }

        /// <summary>A speed chosen for this one run, as rclone writes it, or null to follow the settings.</summary>
        public string? Pinned { get; private set; }

        /// <summary>The rate last given to rclone, so the same one is not given again.</summary>
        internal string? LastSent { get; set; }

        internal double LastBytes { get; set; } = -1;

        /// <summary>Moving data now, as against open and waiting.</summary>
        public bool Active { get; internal set; }

        /// <summary>What it is held to now, in KiB/s, 0 for no limit.</summary>
        public int UploadKiB { get; internal set; }

        public int DownloadKiB { get; internal set; }

        /// <summary>How many other transfers are sharing the limit with it now, in any DriveSync process.</summary>
        public int SharedWith { get; internal set; }

        /// <summary>The limits are lifted because nobody is using the computer.</summary>
        public bool FullBecauseAway { get; internal set; }

        /// <summary>Holds this one transfer at a speed of its own until it ends; null to hand it back to the settings.</summary>
        public void Pin(string? rate)
        {
            Pinned = string.IsNullOrWhiteSpace(rate) ? null : rate.Trim();
        }

        public void Dispose() => BandwidthCoordinator.Leave(this);
    }

    /// <summary>
    /// Holds everything DriveSync moves at once to the one speed limit the settings give, and
    /// keeps it there while it runs.
    ///
    /// rclone limits only itself, so a sync, a share and a folder being watched each used to take
    /// the whole limit: three of them moved three times as much as was allowed. Here the limit is
    /// divided among those actually moving data, and handed out again every few seconds as they
    /// start and stop. Each rclone is told its share through its remote control. A scheduled run
    /// is a process of its own; the processes tell one another, through a small shared file, how
    /// many transfers each has moving, so the limit is shared across them as well.
    ///
    /// Setting a speed that way also ends rclone's own following of a timetable, which is why a
    /// speed chosen for one run used to freeze it at that speed past the end of the limited hours.
    /// From here the coordinator follows the timetable itself, and with it everything rclone
    /// could not: a connection that turns metered, limits changed in the settings, and the
    /// computer being left alone.
    /// </summary>
    public static class BandwidthCoordinator
    {
        /// <summary>How often the shares are worked out again.</summary>
        public static TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>Nobody is using the computer after this long without keyboard or mouse.</summary>
        public static readonly TimeSpan AwayAfter = TimeSpan.FromMinutes(5);

        // Replaceable for testing.
        internal static Func<DateTime> Now { get; set; } = () => DateTime.Now;
        internal static Func<bool> Metered { get; set; } = NetworkCost.IsMetered;
        internal static Func<bool> Away { get; set; } = () => UserPresence.IsAway(AwayAfter);
        internal static Func<AppSettings?> SettingsSource { get; set; } = ReadSettings;

        /// <summary>Where the DriveSync processes say how many transfers each has moving.</summary>
        internal static string SharePath { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriveSync", "bandwidth-share.json");

        private const string ShareMutexName = @"Local\DriveSync.BandwidthShare";

        private static readonly object Gate = new();
        private static readonly List<BandwidthMember> Members = new();
        private static readonly SemaphoreSlim Ticking = new(1, 1);
        private static Timer? _timer;

        /// <summary>
        /// Puts a running rclone under the coordinator until the returned member is disposed.
        /// </summary>
        /// <param name="settings">
        /// Whose limits it follows: the application's, read afresh each time so a change in the
        /// settings reaches it, unless a schedule brings limits of its own.
        /// </param>
        /// <param name="use">The form its limit takes, from the places it moves data between.</param>
        public static BandwidthMember Join(
            RcloneRemoteControl control, string kind, Func<AppSettings?>? settings = null, BandwidthUse use = default)
        {
            var member = new BandwidthMember(control, kind, settings, use);

            lock (Gate)
            {
                Members.Add(member);
                _timer ??= new Timer(_ => _ = TickAsync(waitIfBusy: false), null, Interval, Interval);
            }

            // A first share straight away, once rclone has had a moment to start listening, rather
            // than at the next regular look: until then it runs at the whole limit.
            _ = Task.Delay(TimeSpan.FromMilliseconds(1500)).ContinueWith(_ => TickAsync());

            return member;
        }

        internal static void Leave(BandwidthMember member)
        {
            bool none;

            lock (Gate)
            {
                if (!Members.Remove(member))
                {
                    return;
                }

                none = Members.Count == 0;
                if (none)
                {
                    _timer?.Dispose();
                    _timer = null;
                }
            }

            if (none)
            {
                // This process moves nothing now; the others share without it.
                Publish(0, remove: true);
            }

            // What it held goes back to the others straight away.
            _ = TickAsync();
        }

        public static IReadOnlyList<BandwidthMember> Current
        {
            get
            {
                lock (Gate)
                {
                    return Members.ToArray();
                }
            }
        }

        private static AppSettings? LoadSettings()
        {
            try
            {
                return SettingsSource();
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static AppSettings? ReadSettings() => AppSettings.Load();

        /// <summary>Works out every share again and tells each rclone whose share changed.</summary>
        /// <param name="waitIfBusy">
        /// Whether to wait for one already under way and then work everything out again, as a
        /// change asked for now must be: the one under way may have read things before it. The
        /// regular look skips instead, since the next will come round soon enough.
        /// </param>
        public static async Task TickAsync(bool waitIfBusy = true)
        {
            if (waitIfBusy)
            {
                await Ticking.WaitAsync().ConfigureAwait(false);
            }
            else if (!await Ticking.WaitAsync(0).ConfigureAwait(false))
            {
                return;
            }

            try
            {
                var members = Current;
                if (members.Count == 0)
                {
                    return;
                }

                await Task.WhenAll(members.Select(NoteActivityAsync)).ConfigureAwait(false);

                var now = Now();
                var metered = Safe(Metered);
                var away = Safe(Away);

                // Between disks in this computer nothing is limited, and nothing is taken from
                // the share of those that do use the connection.
                foreach (var member in members.Where(m => m.Use.Form == LimitForm.None))
                {
                    member.UploadKiB = 0;
                    member.DownloadKiB = 0;
                    member.SharedWith = 0;
                    member.FullBecauseAway = false;
                    await ApplyAsync(member, "off").ConfigureAwait(false);
                }

                var limited = members.Where(m => m.Use.Form != LimitForm.None).ToList();

                // Those following the application's settings share its one limit, read afresh so a
                // change in the settings reaches them.
                var sharing = limited.Where(m => m.Pinned == null && m.Settings == null).ToList();
                var (upload, download, full) = Bandwidth.LimitsNow(LoadSettings(), now, metered, away);

                // A speed chosen for one run comes out of what the others share, so together they
                // still keep to the limit. Full speed chosen for one run takes nothing from it.
                foreach (var member in limited.Where(m => m.Pinned != null))
                {
                    if (Bandwidth.TryParseRate(member.Pinned, out var pinnedUp, out var pinnedDown))
                    {
                        member.UploadKiB = pinnedUp;
                        member.DownloadKiB = pinnedDown;

                        if (pinnedUp > 0 && upload > 0)
                        {
                            upload = Math.Max(1, upload - pinnedUp);
                        }

                        if (pinnedDown > 0 && download > 0)
                        {
                            download = Math.Max(1, download - pinnedDown);
                        }
                    }

                    member.SharedWith = 0;
                    member.FullBecauseAway = false;
                    await ApplyAsync(member, Bandwidth.Format(member.UploadKiB, member.DownloadKiB, member.Use)).ConfigureAwait(false);
                }

                // How many share the limit: those moving data here, and in the other DriveSync
                // processes, a scheduled run's or the window's.
                var activeHere = sharing.Count(m => m.Active);
                var activeElsewhere = Publish(activeHere, remove: false);
                var active = activeHere + activeElsewhere;

                foreach (var member in sharing)
                {
                    // One that is waiting is given what it would have if it started now, so
                    // starting does not take more than its share for the few seconds before the
                    // next look.
                    var parts = member.Active ? Math.Max(1, active) : active + 1;

                    member.UploadKiB = Share(upload, parts);
                    member.DownloadKiB = Share(download, parts);
                    member.SharedWith = member.Active ? Math.Max(0, active - 1) : active;
                    member.FullBecauseAway = full;

                    await ApplyAsync(member, Bandwidth.Format(member.UploadKiB, member.DownloadKiB, member.Use)).ConfigureAwait(false);
                }

                // A schedule with limits of its own keeps them to itself.
                foreach (var member in limited.Where(m => m.Pinned == null && m.Settings != null))
                {
                    var (ownUp, ownDown, ownFull) = Bandwidth.LimitsNow(member.Settings!(), now, metered, away);

                    member.UploadKiB = ownUp;
                    member.DownloadKiB = ownDown;
                    member.SharedWith = 0;
                    member.FullBecauseAway = ownFull;

                    await ApplyAsync(member, Bandwidth.Format(ownUp, ownDown, member.Use)).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                // A failure here leaves each transfer at the speed it last had, which is safe.
                Log.Debug(ex, "Could not share out the speed limit");
            }
            finally
            {
                Ticking.Release();
            }
        }

        // No floor: one used to keep each transfer above 32 KiB/s, which let several of them
        // together go past a small limit.
        private static int Share(int kib, int parts) => kib <= 0 ? 0 : Math.Max(1, kib / Math.Max(1, parts));

        private static bool Safe(Func<bool> ask)
        {
            try
            {
                return ask();
            }
            catch (Exception)
            {
                return false;
            }
        }

        private sealed class ShareEntry
        {
            public int Active { get; set; }

            public DateTime Utc { get; set; }
        }

        /// <summary>
        /// Writes how many transfers this process has moving, and returns how many the other
        /// DriveSync processes have. An entry not renewed for a while, or from a process that has
        /// gone, no longer counts.
        /// </summary>
        private static int Publish(int activeHere, bool remove)
        {
            Mutex? gate = null;
            var held = false;

            try
            {
                gate = SharedNames.Mutex(ShareMutexName);

                try
                {
                    held = gate.WaitOne(TimeSpan.FromSeconds(2));
                }
                catch (AbandonedMutexException)
                {
                    held = true;
                }

                if (!held)
                {
                    return 0;
                }

                var all = new Dictionary<string, ShareEntry>();
                if (File.Exists(SharePath))
                {
                    try
                    {
                        all = JsonSerializer.Deserialize<Dictionary<string, ShareEntry>>(File.ReadAllText(SharePath)) ?? all;
                    }
                    catch (Exception)
                    {
                        // A damaged file is written afresh below.
                    }
                }

                var me = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
                var stale = DateTime.UtcNow - TimeSpan.FromTicks(Interval.Ticks * 4);

                foreach (var key in all.Keys.ToList())
                {
                    if (key == me || all[key].Utc < stale || !IsRunning(key))
                    {
                        all.Remove(key);
                    }
                }

                var elsewhere = all.Values.Sum(entry => Math.Max(0, entry.Active));

                if (!remove)
                {
                    all[me] = new ShareEntry { Active = activeHere, Utc = DateTime.UtcNow };
                }

                Directory.CreateDirectory(Path.GetDirectoryName(SharePath)!);
                if (all.Count == 0)
                {
                    File.Delete(SharePath);
                }
                else
                {
                    var temporary = SharePath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                    File.WriteAllText(temporary, JsonSerializer.Serialize(all));
                    File.Move(temporary, SharePath, overwrite: true);
                }

                return elsewhere;
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Could not share the speed limit with the other DriveSync processes");
                return 0;
            }
            finally
            {
                if (held)
                {
                    try { gate?.ReleaseMutex(); } catch { }
                }

                gate?.Dispose();
            }
        }

        private static bool IsRunning(string processId)
        {
            try
            {
                using var process = Process.GetProcessById(int.Parse(processId, CultureInfo.InvariantCulture));
                return !process.HasExited;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Whether a transfer is moving data: files in flight, or bytes counted since last time.</summary>
        private static async Task NoteActivityAsync(BandwidthMember member)
        {
            if (!member.Control.IsReady)
            {
                return;
            }

            using var answer = await member.Control.CallAsync("core/stats", null, CancellationToken.None).ConfigureAwait(false);
            if (answer == null)
            {
                return;
            }

            var root = answer.RootElement;
            var bytes = RcloneRemoteControl.Number(root, "bytes") ?? 0;
            var inFlight = root.TryGetProperty("transferring", out var transferring) &&
                           transferring.ValueKind == JsonValueKind.Array &&
                           transferring.GetArrayLength() > 0;

            member.Active = inFlight || (member.LastBytes >= 0 && bytes > member.LastBytes);
            member.LastBytes = bytes;
        }

        private static async Task ApplyAsync(BandwidthMember member, string rate)
        {
            if (!member.Control.IsReady || string.Equals(member.LastSent, rate, StringComparison.Ordinal))
            {
                return;
            }

            using var answer = await member.Control.CallAsync(
                "core/bwlimit", new Dictionary<string, string> { ["rate"] = rate }, CancellationToken.None).ConfigureAwait(false);

            // Not listening yet: tried again next time.
            if (answer != null && answer.RootElement.TryGetProperty("rate", out _))
            {
                member.LastSent = rate;
            }
        }

        /// <summary>
        /// What a transfer is held to, for the progress panel: "limit 1 MB/s up · shared by 2",
        /// or empty when nothing holds it back.
        /// </summary>
        public static string Describe(BandwidthMember? member)
        {
            if (member == null || member.Use.Form == LimitForm.None)
            {
                return string.Empty;
            }

            var text = LocalizationManager.Instance;
            var parts = new List<string>();

            // A single rate for other network storage: the one that applies.
            var upload = member.UploadKiB;
            var download = member.DownloadKiB;
            if (member.Use.Form == LimitForm.Total && Bandwidth.TryParseRate(
                    Bandwidth.Format(upload, download, member.Use), out var one, out _))
            {
                upload = one;
                download = one;
            }

            if (member.FullBecauseAway)
            {
                parts.Add(text["LimitNowAway"]);
            }
            else if (upload > 0 || download > 0)
            {
                parts.Add(upload == download
                    ? string.Format(text["LimitNowBoth"], Speed(upload))
                    : download <= 0
                        ? string.Format(text["LimitNowUp"], Speed(upload))
                        : upload <= 0
                            ? string.Format(text["LimitNowDown"], Speed(download))
                            : string.Format(text["LimitNowUpDown"], Speed(upload), Speed(download)));

                if (member.Pinned != null)
                {
                    parts.Add(text["LimitNowPinned"]);
                }
                else if (member.SharedWith > 0)
                {
                    parts.Add(string.Format(text["LimitNowShared"], member.SharedWith + 1));
                }
            }

            return parts.Count == 0 ? string.Empty : string.Join(" · ", parts);
        }

        private static string Speed(int kib) =>
            kib < 1024
                ? kib.ToString(CultureInfo.CurrentCulture) + " KB/s"
                : (kib / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " MB/s";
    }

    /// <summary>Whether somebody is using the computer.</summary>
    public static class UserPresence
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LastInputInfo
        {
            public uint Size;
            public uint Time;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LastInputInfo info);

        [DllImport("powrprof.dll")]
        private static extern uint CallNtPowerInformation(
            int level, IntPtr input, uint inputLength, out uint output, uint outputLength);

        private const int SystemExecutionState = 16;
        private const uint DisplayRequired = 0x2;

        /// <summary>How long since the keyboard or mouse was last touched.</summary>
        public static TimeSpan IdleFor()
        {
            var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
            if (!GetLastInputInfo(ref info))
            {
                return TimeSpan.Zero;
            }

            return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time));
        }

        /// <summary>
        /// Whether a program is keeping the screen on, as a video player does: someone may be
        /// watching without touching anything.
        /// </summary>
        public static bool SomethingKeepsDisplayOn()
        {
            try
            {
                return CallNtPowerInformation(SystemExecutionState, IntPtr.Zero, 0, out var state, sizeof(uint)) == 0 &&
                       (state & DisplayRequired) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Nobody has touched the keyboard or mouse for this long, and nothing is being watched.</summary>
        public static bool IsAway(TimeSpan after) => IdleFor() >= after && !SomethingKeepsDisplayOn();
    }
}
