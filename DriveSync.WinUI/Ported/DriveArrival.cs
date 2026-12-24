// Ported from the WPF app's DriveArrival.cs: the same notices, from a WinUI window.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DriveSync.WPF.Services
{
    /// <summary>A drive of this computer as a job can be tied to it.</summary>
    public sealed record DriveIdentity(char Letter, string Serial, string Label)
    {
        /// <summary>"Backup (E:)", or "E:" when the drive has no name.</summary>
        public string Display => string.IsNullOrWhiteSpace(Label)
            ? Letter + ":"
            : Label + " (" + Letter + ":)";
    }

    /// <summary>
    /// Tells when a drive is plugged in, from the notice Windows sends every window, and which
    /// drive it is by its serial number. The serial number is the drive's own: another stick
    /// given the same letter has another, so a job tied to a backup drive never runs onto it.
    /// </summary>
    public sealed class DriveArrival : IDisposable
    {
        private const int WmDeviceChange = 0x0219;
        private const int DbtDeviceArrival = 0x8000;
        private const int DbtDevtypVolume = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        private struct DevBroadcastVolume
        {
            public int Size;
            public int DeviceType;
            public int Reserved;
            public int UnitMask;
            public short Flags;
        }

        /// <summary>Raised with the letters of the drives just connected.</summary>
        public event Action<IReadOnlyList<char>>? Arrived;

        private SubclassProc? _proc;
        private IntPtr _window;

        private delegate IntPtr SubclassProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, IntPtr id, IntPtr data);

        [DllImport("comctl32.dll")]
        private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, IntPtr id, IntPtr data);

        [DllImport("comctl32.dll")]
        private static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc proc, IntPtr id);

        [DllImport("comctl32.dll")]
        private static extern IntPtr DefSubclassProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// Listens on a window's notices; the window may be hidden, but must stay open. A WinUI
        /// window is listened to by subclassing it, as it has no hook of WPF's kind.
        /// </summary>
        public void Attach(IntPtr window)
        {
            _proc = (hwnd, message, wParam, lParam, _, _) =>
            {
                var handled = false;
                Hook(hwnd, message, wParam, lParam, ref handled);
                return DefSubclassProc(hwnd, message, wParam, lParam);
            };
            _window = window;
            SetWindowSubclass(window, _proc, (IntPtr)0x4453, IntPtr.Zero);
        }

        private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == WmDeviceChange && wParam.ToInt64() == DbtDeviceArrival && lParam != IntPtr.Zero)
            {
                try
                {
                    var header = Marshal.PtrToStructure<DevBroadcastVolume>(lParam);
                    if (header.DeviceType == DbtDevtypVolume)
                    {
                        var letters = LettersOf(header.UnitMask);
                        if (letters.Count > 0)
                        {
                            Arrived?.Invoke(letters);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Serilog.Log.Debug(ex, "Could not read a notice about a drive");
                }
            }

            return IntPtr.Zero;
        }

        /// <summary>The drive letters set in a mask of drives, bit 0 being A.</summary>
        public static IReadOnlyList<char> LettersOf(int mask)
        {
            var letters = new List<char>();
            for (var bit = 0; bit < 26; bit++)
            {
                if ((mask & (1 << bit)) != 0)
                {
                    letters.Add((char)('A' + bit));
                }
            }

            return letters;
        }

        public void Dispose()
        {
            if (_proc != null && _window != IntPtr.Zero)
            {
                RemoveWindowSubclass(_window, _proc, (IntPtr)0x4453);
            }

            _window = IntPtr.Zero;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumeInformationW(
            string rootPathName,
            StringBuilder? volumeNameBuffer,
            int volumeNameSize,
            out uint volumeSerialNumber,
            out uint maximumComponentLength,
            out uint fileSystemFlags,
            StringBuilder? fileSystemNameBuffer,
            int fileSystemNameSize);

        /// <summary>Which drive is at this letter now; null when there is none, or it cannot be read.</summary>
        public static DriveIdentity? Identify(char letter)
        {
            var root = char.ToUpperInvariant(letter) + ":\\";
            var name = new StringBuilder(261);

            if (!GetVolumeInformationW(root, name, name.Capacity, out var serial, out _, out _, null, 0))
            {
                return null;
            }

            return new DriveIdentity(
                char.ToUpperInvariant(letter),
                serial.ToString("X8", CultureInfo.InvariantCulture),
                name.ToString());
        }

        /// <summary>The drive letter a folder of this computer is on, or null for a network path.</summary>
        public static char? LetterOf(string? path)
        {
            var text = (path ?? string.Empty).Trim();
            return text.Length >= 2 && text[1] == ':' && char.IsLetter(text[0])
                ? char.ToUpperInvariant(text[0])
                : null;
        }

        /// <summary>
        /// The drives a job's two places are on, in order, each once: what a job can be set to run
        /// for. The drive Windows runs from is left out: it never comes and goes.
        /// </summary>
        public static IReadOnlyList<DriveIdentity> DrivesOf(IEnumerable<string?> roots)
        {
            var system = LetterOf(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            var found = new List<DriveIdentity>();

            foreach (var letter in roots.Select(LetterOf).Where(l => l != null && l != system).Select(l => l!.Value).Distinct())
            {
                var drive = Identify(letter);
                if (drive != null)
                {
                    found.Add(drive);
                }
            }

            return found;
        }

        /// <summary>
        /// Whether a job tied to the drive <paramref name="serial"/> is to run now that
        /// <paramref name="arrived"/> has come in, with its places at <paramref name="roots"/>.
        /// It must be that very drive, and one of the job's places must be on the letter it came in
        /// at: the same drive given another letter this time would leave the job pointing elsewhere.
        /// </summary>
        public static bool Matches(string serial, DriveIdentity arrived, IEnumerable<string?> roots, out bool wrongLetter)
        {
            wrongLetter = false;
            if (string.IsNullOrEmpty(serial) || arrived == null ||
                !string.Equals(serial, arrived.Serial, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (roots.Select(LetterOf).Any(l => l == arrived.Letter))
            {
                return true;
            }

            wrongLetter = true;
            return false;
        }
    }
}
