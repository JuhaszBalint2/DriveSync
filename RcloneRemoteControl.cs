using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DriveSync.Infrastructure.Services
{
    /// <summary>
    /// Talks to one rclone that was started with its remote control switched on: for exact
    /// progress during a sync, and to ask an opened or shared location what it is doing and
    /// to end it cleanly.
    ///
    /// rclone is told to listen on a port of its own choosing on this computer only, and says
    /// which in its output, so two of them can never collide over a port. It is given a user
    /// name and a password made up for that one process, through its environment rather than
    /// its command line, and refuses anything that does not carry them: without them any
    /// program on the computer could have told it to delete files.
    /// </summary>
    public sealed class RcloneRemoteControl
    {
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        /// <summary>The line rclone writes once it is listening, with the address in it.</summary>
        private static readonly Regex ServingLine = new Regex(
            @"Serving remote control on (http://127\.0\.0\.1:\d+/)", RegexOptions.Compiled);

        private volatile string? _address;

        public RcloneRemoteControl()
        {
            User = "drivesync";
            Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        }

        public string User { get; }

        public string Password { get; }

        /// <summary>Where rclone is listening, once it has said so; null until then.</summary>
        public string? Address => _address;

        public bool IsReady => _address != null;

        /// <summary>The arguments that switch the remote control on.</summary>
        public void AddArguments(IList<string> arguments)
        {
            arguments.Add("--rc");
            arguments.Add("--rc-addr");
            arguments.Add("127.0.0.1:0");
        }

        /// <summary>
        /// The same, on a port chosen here rather than by rclone, for an rclone whose output goes
        /// to a log file and so never says where it listens. The port is free when chosen; rclone
        /// answers on it once it has started, and calls before then simply get no answer.
        /// </summary>
        public void AddArgumentsOnFreePort(IList<string> arguments)
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            arguments.Add("--rc");
            arguments.Add("--rc-addr");
            arguments.Add("127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture));

            _address = "http://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
        }

        /// <summary>Whether a line of rclone's output is only it saying where it listens.</summary>
        public static bool IsServingLine(string? line) => line != null && ServingLine.IsMatch(line);

        /// <summary>The credentials, given to that one process only.</summary>
        public void AddEnvironment(ProcessStartInfo startInfo)
        {
            startInfo.Environment["RCLONE_RC_USER"] = User;
            startInfo.Environment["RCLONE_RC_PASS"] = Password;
        }

        /// <summary>
        /// Looks at a line of rclone's output for the address it listens on. True the one time it
        /// is found.
        /// </summary>
        public bool Notice(string? line)
        {
            if (_address != null || string.IsNullOrEmpty(line))
            {
                return false;
            }

            var match = ServingLine.Match(line);
            if (!match.Success)
            {
                return false;
            }

            _address = match.Groups[1].Value;
            return true;
        }

        /// <summary>
        /// Calls one remote control command and returns rclone's answer, or null when rclone is
        /// not listening yet, has gone, or refused. Never throws for any of those: every caller
        /// treats an answer as a bonus and goes on without one.
        /// </summary>
        public async Task<JsonDocument?> CallAsync(
            string command, object? parameters, CancellationToken cancellationToken)
        {
            var address = _address;
            if (address == null)
            {
                return null;
            }

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, address + command)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(parameters ?? new Dictionary<string, object>()),
                        Encoding.UTF8,
                        "application/json")
                };

                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(User + ":" + Password)));

                using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return JsonDocument.Parse(body);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // Not listening yet, gone already, or a timeout: no answer this time.
                return null;
            }
        }

        /// <summary>A number from rclone's answer, or null when it is missing or not a number.</summary>
        public static double? Number(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetDouble(out var number)
                ? number
                : null;
    }
}
