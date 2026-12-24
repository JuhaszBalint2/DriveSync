using System;
using System.IO;

namespace DriveSync.WPF
{
    /// <summary>
    /// Where DriveSync keeps its own data: the per-user local application data folder, as always.
    ///
    /// Set DRIVESYNC_TEST_PROFILE to a folder and DriveSync keeps everything there instead, and
    /// leaves Windows alone: no start at sign in, no Explorer menu, no schedule changed or made,
    /// and its "already open" signals are its own. That is how DriveSync is tried out by an
    /// automated test without touching the settings, jobs, locations or schedules of the person
    /// using the computer. Without the variable nothing here differs from before.
    /// </summary>
    public static class AppFolders
    {
        private static readonly string? Profile = ReadProfile();

        private static string? ReadProfile()
        {
            try
            {
                var value = Environment.GetEnvironmentVariable("DRIVESYNC_TEST_PROFILE");
                return string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value.Trim());
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>True while running with a test profile.</summary>
        public static bool IsTestProfile => Profile != null;

        /// <summary>The local application data folder, or the test profile's stand-in for it.</summary>
        public static string LocalAppData =>
            Profile != null
                ? Path.Combine(Profile, "Local")
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        /// <summary>Added to the names of DriveSync's shared signals, so a test never reaches the real one.</summary>
        public static string SignalSuffix => Profile != null ? ".Test" : string.Empty;
    }
}
