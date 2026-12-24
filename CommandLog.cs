using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DriveSync.Infrastructure.Services
{
    /// <summary>
    /// A command line as it may be written to a log: with every password, key, secret and
    /// token left out. Adding or changing a location hands rclone its settings on the command
    /// line, the password among them before rclone obscures it, and a failed attempt used to
    /// write the whole line, the password in plain text, to a log file anyone at the computer
    /// can open and the log viewer shows.
    /// </summary>
    public static class CommandLog
    {
        private const string Hidden = "***";

        /// <summary>Names of settings and switches whose values are never written down.</summary>
        private static readonly Regex Secret = new Regex(
            "pass|secret|token|key|auth|bearer|cookie|session|credential|sas_url|account_?id|client_id",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>A setting inside a location written out in full, as in ":s3,secret_access_key=x:".</summary>
        private static readonly Regex InlineSetting = new Regex(
            @"([,:]\s*)([A-Za-z0-9_\-]+)=(""[^""]*""|'[^']*'|[^,:]*)", RegexOptions.Compiled);

        public static string Of(IEnumerable<string>? arguments)
        {
            if (arguments == null)
            {
                return string.Empty;
            }

            var list = arguments.ToList();

            // Everything given as name=value to "config" is a setting of a location, and any of
            // them can be one: rclone's own list of which are secret grows with each version.
            var isConfig = list.Count > 0 && string.Equals(list[0], "config", StringComparison.OrdinalIgnoreCase);

            var shown = new List<string>(list.Count);
            var hideNext = false;

            foreach (var argument in list)
            {
                if (hideNext)
                {
                    shown.Add(Hidden);
                    hideNext = false;
                    continue;
                }

                if (argument.StartsWith("-", StringComparison.Ordinal))
                {
                    var equals = argument.IndexOf('=');
                    var name = equals < 0 ? argument : argument.Substring(0, equals);

                    if (Secret.IsMatch(name))
                    {
                        if (equals < 0)
                        {
                            // A switch that takes its value as the next argument; one that takes
                            // none, like --obscure or --password-command's own name, loses nothing.
                            hideNext = TakesValue(name);
                            shown.Add(argument);
                        }
                        else
                        {
                            shown.Add(name + "=" + Hidden);
                        }

                        continue;
                    }

                    shown.Add(argument);
                    continue;
                }

                var at = argument.IndexOf('=');
                if (isConfig && at > 0)
                {
                    shown.Add(at == argument.Length - 1 ? argument : argument.Substring(0, at + 1) + Hidden);
                    continue;
                }

                shown.Add(InlineSetting.Replace(argument, m =>
                    Secret.IsMatch(m.Groups[2].Value) ? m.Groups[1].Value + m.Groups[2].Value + "=" + Hidden : m.Value));
            }

            return string.Join(" ", shown);
        }

        /// <summary>
        /// Whether a secret-sounding switch is followed by its value. The ones that are only
        /// on or off are named here; everything else is taken to have a value, which only ever
        /// hides one argument too many.
        /// </summary>
        private static bool TakesValue(string name) =>
            !(name.Equals("--obscure", StringComparison.OrdinalIgnoreCase) ||
              name.Equals("--no-obscure", StringComparison.OrdinalIgnoreCase) ||
              name.Equals("--ask-password", StringComparison.OrdinalIgnoreCase) ||
              name.EndsWith("-no-auth", StringComparison.OrdinalIgnoreCase) ||
              name.Equals("--auth-no-open-browser", StringComparison.OrdinalIgnoreCase));
    }
}
