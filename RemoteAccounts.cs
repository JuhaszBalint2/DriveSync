using System;
using System.Collections.Generic;
using System.Linq;

namespace DriveSync.WPF.Services
{
    /// <summary>What kind of account, if any, a storage location holds.</summary>
    public enum RemoteAccountKind
    {
        /// <summary>Nothing to sign out of: the location wraps another one, or is this PC.</summary>
        None,

        /// <summary>The account is attached by signing in through a browser.</summary>
        BrowserSignIn,

        /// <summary>The account is a user name and password typed into the form.</summary>
        Credentials
    }

    /// <summary>
    /// Works out how a location stores its account, so signing out can clear the right
    /// settings for any backend, including ones the app has no form for.
    ///
    /// rclone's own "config disconnect" is not usable for this: it asks the backend to
    /// revoke its token at the provider, and almost no backend implements it, so it
    /// answers "doesn't support Disconnect" for OneDrive, Google Drive and most others.
    /// Clearing the stored credentials works everywhere and leaves the location in place.
    /// </summary>
    public static class RemoteAccounts
    {
        /// <summary>
        /// Locations that wrap another location rather than holding an account of their own.
        /// crypt is the one that matters: the password it stores is the key to the data
        /// itself, so clearing it would leave everything stored through it unreadable.
        /// </summary>
        private static readonly HashSet<string> Wrappers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "crypt", "combine", "union", "alias", "chunker", "compress", "hasher", "local", "memory"
        };

        /// <summary>
        /// Settings that identify or authenticate the account. client_id and client_secret
        /// are deliberately absent: they belong to the application registration rather than
        /// to the person signed in, and clearing them would break a custom one.
        /// </summary>
        private static readonly string[] AccountKeys =
        {
            "token", "pass", "password", "user", "username", "account", "key", "key_pem", "key_file",
            "access_key_id", "secret_access_key"
        };

        /// <summary>The subset that is secret; emptying these is what signing out means.</summary>
        private static readonly string[] SecretKeys =
        {
            "token", "pass", "password", "key", "key_pem", "key_file",
            "secret_access_key"
        };

        public static RemoteAccountKind KindOf(string type, IReadOnlyDictionary<string, string> config)
        {
            if (string.IsNullOrWhiteSpace(type) || Wrappers.Contains(type))
            {
                return RemoteAccountKind.None;
            }

            if (config.ContainsKey("token"))
            {
                return RemoteAccountKind.BrowserSignIn;
            }

            if (AccountKeys.Any(config.ContainsKey))
            {
                return RemoteAccountKind.Credentials;
            }

            // Nothing was read back, which happens when the settings could not be listed at
            // all. Falling straight to None would quietly disable signing in and out for
            // every location, so what the application knows about the type decides instead.
            if (config.Count == 0)
            {
                var definition = RemoteDefinitions.All
                    .FirstOrDefault(d => string.Equals(d.Type, type, StringComparison.OrdinalIgnoreCase));

                if (definition != null)
                {
                    return definition.RequiresSignIn
                        ? RemoteAccountKind.BrowserSignIn
                        : definition.Fields.Length > 0
                            ? RemoteAccountKind.Credentials
                            : RemoteAccountKind.None;
                }
            }

            return RemoteAccountKind.None;
        }

        /// <summary>The settings signing out of this location should empty.</summary>
        public static IReadOnlyList<string> KeysToClear(string type, IReadOnlyDictionary<string, string> config)
        {
            return KindOf(type, config) == RemoteAccountKind.None
                ? Array.Empty<string>()
                : AccountKeys.Where(config.ContainsKey).ToArray();
        }

        /// <summary>
        /// True when the location is configured but has no account attached, which is the
        /// state signing out leaves it in. Reported in the list so the user sees why it
        /// cannot be reached, instead of an error from whichever provider it is.
        /// </summary>
        public static bool IsSignedOut(string type, IReadOnlyDictionary<string, string> config)
        {
            if (KindOf(type, config) == RemoteAccountKind.None)
            {
                return false;
            }

            var secrets = SecretKeys.Where(config.ContainsKey).ToArray();
            return secrets.Length > 0 && secrets.All(k => string.IsNullOrEmpty(config[k]));
        }
    }
}
