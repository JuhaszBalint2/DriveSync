using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DriveSync.WPF.Localization;
using Serilog;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Says how a run that nobody was watching went, somewhere other than this computer: by email,
    /// or as a message to a phone or a chat through a web address (ntfy, Discord, Slack, or
    /// anything that takes a plain POST).
    ///
    /// For runs nobody started by hand: schedules and checks, folders followed as they change,
    /// jobs started when a drive is plugged in or from a shortcut. A sync started from the window
    /// has someone in front of it already.
    /// </summary>
    public static class Alerts
    {
        public const string WhenOff = "";
        public const string WhenFailures = "failures";
        public const string WhenAlways = "always";

        /// <summary>The web address messages are posted to in tests, in place of anything real.</summary>
        internal static HttpMessageHandler? HandlerOverride;

        /// <summary>Whether alerts are set up at all, and for this outcome.</summary>
        public static bool Wanted(AppSettings settings, bool failed) =>
            settings != null &&
            (settings.AlertWhen == WhenAlways || (settings.AlertWhen == WhenFailures && failed)) &&
            (HasEmail(settings) || HasWebhook(settings));

        public static bool HasEmail(AppSettings settings) =>
            !string.IsNullOrWhiteSpace(settings.AlertEmailTo) && !string.IsNullOrWhiteSpace(settings.AlertSmtpHost);

        public static bool HasWebhook(AppSettings settings) =>
            Uri.TryCreate((settings.AlertWebhookUrl ?? string.Empty).Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

        /// <summary>
        /// Sends an alert, if the settings ask for one for this outcome. Never throws: a run is not
        /// to fail because its alert could not be sent. Each failure is logged.
        /// </summary>
        public static async Task SendIfWantedAsync(string title, string body, bool failed)
        {
            try
            {
                var settings = AppSettings.Load();
                if (!Wanted(settings, failed))
                {
                    return;
                }

                var problems = await SendAsync(settings, title, body, failed, CancellationToken.None);
                foreach (var problem in problems)
                {
                    Log.Warning("Could not send an alert: {Problem}", problem);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not send an alert");
            }
        }

        /// <summary>
        /// Sends to every place set up, whatever the outcome setting says, and returns what went
        /// wrong, empty when everything arrived. Used by the test button as it is.
        /// </summary>
        public static async Task<IReadOnlyList<string>> SendAsync(
            AppSettings settings, string title, string body, bool failed, CancellationToken cancellationToken)
        {
            var problems = new List<string>();
            var text = LocalizationManager.Instance;
            var fullBody = body + Environment.NewLine + Environment.NewLine +
                           string.Format(text["AlertSentBy"], Environment.MachineName, DateTime.Now.ToString("g", System.Globalization.CultureInfo.CurrentCulture));

            if (HasWebhook(settings))
            {
                try
                {
                    await PostAsync(settings.AlertWebhookUrl.Trim(), title, fullBody, failed, cancellationToken);
                }
                catch (Exception ex)
                {
                    problems.Add(string.Format(text["AlertWebhookFailed"], FirstLine(ex)));
                }
            }

            if (HasEmail(settings))
            {
                try
                {
                    await MailAsync(settings, title, fullBody, cancellationToken);
                }
                catch (Exception ex)
                {
                    problems.Add(string.Format(text["AlertEmailFailed"], FirstLine(ex)));
                }
            }

            return problems;
        }

        private static string FirstLine(Exception ex)
        {
            var inner = ex;
            while (inner.InnerException != null && inner is not HttpRequestException { StatusCode: not null })
            {
                inner = inner.InnerException;
            }

            return (inner.Message ?? string.Empty).Split('\n')[0].Trim();
        }

        /// <summary>
        /// How a message is posted to a web address, by what the address is: Discord and Slack
        /// take JSON of their own; anything else, ntfy included, the text itself, with the title
        /// as a header ntfy shows and others ignore.
        /// </summary>
        internal static HttpRequestMessage BuildRequest(string url, string title, string body, bool failed)
        {
            var uri = new Uri(url);
            var host = uri.Host.ToLowerInvariant();
            var request = new HttpRequestMessage(HttpMethod.Post, uri);

            if (host.EndsWith("discord.com", StringComparison.Ordinal) || host.EndsWith("discordapp.com", StringComparison.Ordinal))
            {
                request.Content = new StringContent(
                    JsonSerializer.Serialize(new { content = Limit("**" + title + "**\n" + body, 1900) }),
                    Encoding.UTF8, "application/json");
            }
            else if (host.EndsWith("hooks.slack.com", StringComparison.Ordinal))
            {
                request.Content = new StringContent(
                    JsonSerializer.Serialize(new { text = "*" + title + "*\n" + body }),
                    Encoding.UTF8, "application/json");
            }
            else
            {
                request.Content = new StringContent(body, Encoding.UTF8, "text/plain");

                // A header may only carry ASCII; ntfy reads an encoded one as written.
                request.Headers.TryAddWithoutValidation("Title", HeaderSafe(title));
                if (failed)
                {
                    request.Headers.TryAddWithoutValidation("Priority", "high");
                    request.Headers.TryAddWithoutValidation("Tags", "warning");
                }
            }

            return request;
        }

        private static string Limit(string text, int most) =>
            text.Length <= most ? text : text.Substring(0, most - 1) + "…";

        /// <summary>
        /// A title as a header can hold it: plain ASCII as it is, anything else in the encoded form
        /// mail and ntfy both understand.
        /// </summary>
        internal static string HeaderSafe(string title)
        {
            foreach (var c in title)
            {
                if (c > 126 || c < 32)
                {
                    return "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(title)) + "?=";
                }
            }

            return title;
        }

        private static async Task PostAsync(string url, string title, string body, bool failed, CancellationToken cancellationToken)
        {
            using var client = HandlerOverride != null
                ? new HttpClient(HandlerOverride, disposeHandler: false)
                : new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(30);

            using var request = BuildRequest(url, title, body, failed);
            using var response = await client.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
        }

        private static async Task MailAsync(AppSettings settings, string title, string body, CancellationToken cancellationToken)
        {
            // Windows' own mail sending only makes a connection secure once it has begun, as on
            // port 587. Port 465 is secure from the first byte, and there it waited half a minute
            // and then said only that it had timed out.
            if (settings.AlertSmtpPort == 465)
            {
                throw new InvalidOperationException(LocalizationManager.Instance["AlertSmtpPort465"]);
            }

            // Sent from the address given, else the sign-in name when it is an address, else the
            // first one it goes to. It used to take the whole list of those, which with two of
            // them was no address at all, and nothing was sent.
            var firstTo = settings.AlertEmailTo
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(address => address.Trim())
                .FirstOrDefault(address => address.Length > 0) ?? string.Empty;

            var from = !string.IsNullOrWhiteSpace(settings.AlertSmtpFrom)
                ? settings.AlertSmtpFrom
                : !string.IsNullOrWhiteSpace(settings.AlertSmtpUser) && settings.AlertSmtpUser.Contains('@')
                    ? settings.AlertSmtpUser
                    : firstTo;

            using var message = new MailMessage
            {
                From = new MailAddress(from.Trim(), "DriveSync"),
                Subject = title,
                Body = body,
                SubjectEncoding = Encoding.UTF8,
                BodyEncoding = Encoding.UTF8
            };

            foreach (var address in settings.AlertEmailTo.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                message.To.Add(address.Trim());
            }

            using var client = new SmtpClient(settings.AlertSmtpHost.Trim(), settings.AlertSmtpPort > 0 ? settings.AlertSmtpPort : 587)
            {
                EnableSsl = settings.AlertSmtpSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 30000
            };

            if (!string.IsNullOrWhiteSpace(settings.AlertSmtpUser))
            {
                client.Credentials = new NetworkCredential(settings.AlertSmtpUser.Trim(), ReadPassword(settings));
            }

            await client.SendMailAsync(message, cancellationToken);
        }

        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DriveSync.Alerts");

        /// <summary>The mail password, kept encrypted for this Windows account only.</summary>
        public static string ReadPassword(AppSettings settings)
        {
            if (string.IsNullOrEmpty(settings?.AlertSmtpPasswordProtected))
            {
                return string.Empty;
            }

            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(settings.AlertSmtpPasswordProtected), Entropy, DataProtectionScope.CurrentUser));
            }
            catch (Exception)
            {
                // Kept by another Windows account, or brought from another computer.
                return string.Empty;
            }
        }

        public static void StorePassword(AppSettings settings, string password)
        {
            settings.AlertSmtpPasswordProtected = string.IsNullOrEmpty(password)
                ? string.Empty
                : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), Entropy, DataProtectionScope.CurrentUser));
        }

        // ------------------------------------------------------------------ wording

        /// <summary>The alert for a run, its title and its text.</summary>
        public static (string Title, string Body) Describe(string what, bool failed, string detail)
        {
            var text = LocalizationManager.Instance;
            var title = string.Format(text[failed ? "AlertTitleFailed" : "AlertTitleDone"], what);
            var body = string.IsNullOrWhiteSpace(detail) ? title : detail.Trim();
            return (title, body);
        }

        /// <summary>The last lines of a log, enough to see why a run ended as it did.</summary>
        public static string Tail(string? log, int lines = 12)
        {
            if (string.IsNullOrWhiteSpace(log))
            {
                return string.Empty;
            }

            var all = log.Replace("\r", string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var start = Math.Max(0, all.Length - lines);
            var tail = string.Join(Environment.NewLine, all, start, all.Length - start);
            return tail.Length > 3000 ? tail.Substring(tail.Length - 3000) : tail;
        }
    }
}
