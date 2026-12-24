using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Runs "rclone serve http" for a single remote on the loopback interface.
    ///
    /// This exists so ffmpeg can range-read a remote video instead of downloading it:
    /// pulling one frame out of a 625 MiB file costs a few MiB rather than the whole file.
    /// The listener is bound to 127.0.0.1 only, is read-only, and serves under an
    /// unguessable random path prefix generated fresh for each process, so nothing else on
    /// the machine can browse the remote through it: without the prefix every request 404s.
    ///
    /// The prefix is used instead of basic auth because WPF's media stack refuses URLs that
    /// carry credentials (it fails with 0xC00D11D2), and the same URL has to serve both
    /// ffmpeg and in-app playback.
    /// </summary>
    public sealed class RcloneHttpServer : IDisposable
    {
        private static string RcloneExecutable => AppSettings.ResolveRcloneExecutable();
        private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(15);

        private readonly string _remote;
        private readonly ILogger _logger;
        private readonly SemaphoreSlim _startGate = new SemaphoreSlim(1, 1);

        private Process? _process;
        private int _port;
        private string _pathToken = string.Empty;
        private bool _disposed;
        private readonly StringBuilder _startupErrors = new StringBuilder();

        public RcloneHttpServer(string remote, ILogger logger)
        {
            _remote = remote;
            _logger = logger;
        }

        public bool IsRunning
        {
            get
            {
                // Read once: Dispose can clear or dispose the process at any moment.
                var process = _process;
                try
                {
                    return process != null && !process.HasExited;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Starts the server if needed and returns an authenticated loopback URL for a
        /// remote-relative path, or null when the server could not be started.
        /// </summary>
        public async Task<string?> GetUrlAsync(string path, CancellationToken cancellationToken)
        {
            if (!await EnsureStartedAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            var builder = new StringBuilder("http://127.0.0.1:")
                .Append(_port)
                .Append('/')
                .Append(_pathToken)
                .Append('/');

            // Escape each segment separately so the slashes stay as separators.
            var segments = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < segments.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append('/');
                }
                builder.Append(Uri.EscapeDataString(segments[i]));
            }

            return builder.ToString();
        }

        private async Task<bool> EnsureStartedAsync(CancellationToken cancellationToken)
        {
            if (IsRunning)
            {
                return true;
            }

            await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (IsRunning)
                {
                    return true;
                }

                if (_disposed)
                {
                    return false;
                }

                StopProcess();

                _port = GetFreeLoopbackPort();
                _pathToken = GeneratePathToken();

                var process = new Process();
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = RcloneExecutable,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                var serveArguments = new[]
                {
                    "serve", "http", _remote + ":",
                    "--addr", "127.0.0.1:" + _port,
                    "--baseurl", "/" + _pathToken,
                    "--read-only"
                };

                // A location with a one-letter name would be served as the drive of that letter.
                RcloneGuard.CheckArguments(serveArguments);

                foreach (var argument in serveArguments)
                {
                    process.StartInfo.ArgumentList.Add(argument);
                }

                _startupErrors.Clear();

                process.Start();

                // Drain the pipes so a chatty rclone can never fill a buffer and block,
                // but keep stderr: it is the only explanation when a start fails.
                process.OutputDataReceived += (_, _) => { };
                process.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data != null)
                    {
                        lock (_startupErrors)
                        {
                            if (_startupErrors.Length < 4000)
                            {
                                _startupErrors.AppendLine(e.Data);
                            }
                        }
                    }
                };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                _process = process;

                if (await WaitForListenerAsync(_port, process, cancellationToken).ConfigureAwait(false))
                {
                    _logger.LogDebug("Preview server for {Remote} listening on 127.0.0.1:{Port}", _remote, _port);
                    return true;
                }

                string details;
                lock (_startupErrors)
                {
                    details = _startupErrors.ToString().Trim();
                }

                _logger.LogWarning(
                    "Preview server for {Remote} did not start; video thumbnails are unavailable. rclone said: {Details}",
                    _remote,
                    string.IsNullOrEmpty(details) ? "(no output)" : details);
                StopProcess();
                return false;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not start the preview server for {Remote}", _remote);
                StopProcess();
                return false;
            }
            finally
            {
                _startGate.Release();
            }
        }

        private static async Task<bool> WaitForListenerAsync(
            int port,
            Process process,
            CancellationToken cancellationToken)
        {
            var deadline = DateTime.UtcNow + StartupTimeout;

            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (process.HasExited)
                {
                    return false;
                }

                try
                {
                    using var client = new TcpClient();
                    await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken).ConfigureAwait(false);
                    return true;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (SocketException)
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);
                }
            }

            return false;
        }

        /// <summary>
        /// Asks the OS for an unused loopback port by binding to port 0 and releasing it.
        /// </summary>
        private static int GetFreeLoopbackPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }

        /// <summary>
        /// A 32-character random path segment. Anything requested outside it is refused,
        /// which is what keeps other local processes out of the served remote.
        /// </summary>
        private static string GeneratePathToken()
        {
            var bytes = RandomNumberGenerator.GetBytes(16);
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private void StopProcess()
        {
            var process = _process;
            _process = null;
            _pathToken = string.Empty;

            if (process == null)
            {
                return;
            }

            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(3000);
                }
            }
            catch
            {
                // Already gone.
            }
            finally
            {
                process.Dispose();
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            StopProcess();
            _startGate.Dispose();
        }
    }
}
