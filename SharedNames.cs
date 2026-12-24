using System;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// The named locks and signals DriveSync's own processes share, made so that any of them
    /// can open what another made.
    ///
    /// Windows gives an object made by a program running as administrator only to
    /// administrators, and one made by the same person without those rights to that person.
    /// DriveSync runs with the person's own rights now, but it can still be started as an
    /// administrator, and tasks from an earlier version do just that until they are changed.
    /// A lock made by such a copy refused the ordinary one: saving the settings failed with
    /// "access denied", and the copy already open could not be brought forward, so a second
    /// whole one opened beside it. Each is made here for the person, whoever makes it.
    /// </summary>
    public static class SharedNames
    {
        /// <summary>
        /// A lock shared between DriveSync's processes. Should the one there refuse even so, made
        /// by an older copy, a lock of this process's own stands in, so the work goes on as it
        /// would with the lock held, guarded only within this process.
        /// </summary>
        public static Mutex Mutex(string name, bool initiallyOwned, out bool createdNew)
        {
            try
            {
                return MutexAcl.Create(initiallyOwned, name, out createdNew, MutexRules());
            }
            catch (UnauthorizedAccessException)
            {
                createdNew = false;
                return new Mutex(initiallyOwned);
            }
        }

        public static Mutex Mutex(string name) => Mutex(name, false, out _);

        /// <summary>A signal shared between DriveSync's processes; null if one there refuses.</summary>
        public static EventWaitHandle? Signal(string name, EventResetMode mode)
        {
            try
            {
                return EventWaitHandleAcl.Create(false, mode, name, out _, SignalRules());
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static MutexSecurity MutexRules()
        {
            var rules = new MutexSecurity();
            foreach (var who in Allowed())
            {
                rules.AddAccessRule(new MutexAccessRule(who, MutexRights.FullControl, AccessControlType.Allow));
            }

            return rules;
        }

        private static EventWaitHandleSecurity SignalRules()
        {
            var rules = new EventWaitHandleSecurity();
            foreach (var who in Allowed())
            {
                rules.AddAccessRule(new EventWaitHandleAccessRule(who, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            }

            return rules;
        }

        /// <summary>The person, with or without administrator rights, and Windows itself.</summary>
        private static SecurityIdentifier[] Allowed()
        {
            using var identity = WindowsIdentity.GetCurrent();
            var user = identity.User ?? new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
            return new[]
            {
                user,
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)
            };
        }
    }
}
