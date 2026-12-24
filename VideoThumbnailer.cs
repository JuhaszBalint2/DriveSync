using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Pulls a representative still frame out of a video with ffmpeg, the same idea
    /// Explorer's video thumbnail handler uses. The input is an HTTP URL served by
    /// <see cref="RcloneHttpServer"/>, so ffmpeg range-reads only the bytes it needs to
    /// decode one frame instead of transferring the whole file.
    ///
    /// When ffmpeg is not installed this degrades quietly: videos keep their type icon.
    /// </summary>
    public sealed class VideoThumbnailer
    {
        private const string FfmpegExecutable = "ffmpeg";
        private static readonly TimeSpan ExtractTimeout = TimeSpan.FromSeconds(45);

        /// <summary>Where to seek before grabbing a frame; the fallback handles short clips.</summary>
        private static readonly int[] SeekSecondsAttempts = { 10, 0 };

        private readonly ILogger _logger;
        private readonly SemaphoreSlim _extractGate = new SemaphoreSlim(2, 2);
        private int _availability; // 0 = not probed, 1 = available, 2 = missing

        public VideoThumbnailer(ILogger logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// True when ffmpeg can be launched. Probed once and remembered, so a machine
        /// without ffmpeg pays the cost a single time.
        /// </summary>
        public bool IsAvailable
        {
            get
            {
                if (_availability != 0)
                {
                    return _availability == 1;
                }

                var available = ProbeFfmpeg();
                Interlocked.CompareExchange(ref _availability, available ? 1 : 2, 0);

                if (!available)
                {
                    _logger.LogInformation(
                        "ffmpeg was not found on PATH, so video thumbnails are disabled");
                }

                return available;
            }
        }

        /// <summary>
        /// Writes a JPEG still from <paramref name="url"/> to <paramref name="destinationFile"/>.
        /// Returns false when no frame could be produced.
        /// </summary>
        public async Task<bool> ExtractFrameAsync(
            string url,
            string destinationFile,
            int width,
            CancellationToken cancellationToken)
        {
            if (!IsAvailable)
            {
                return false;
            }

            var directory = Path.GetDirectoryName(destinationFile);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await _extractGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                foreach (var seekSeconds in SeekSecondsAttempts)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (await RunFfmpegAsync(url, destinationFile, width, seekSeconds, cancellationToken)
                            .ConfigureAwait(false)
                        && HasContent(destinationFile))
                    {
                        return true;
                    }

                    // A seek past the end of a short clip produces nothing; try from the start.
                    Delete(destinationFile);
                }

                return false;
            }
            catch (OperationCanceledException)
            {
                Delete(destinationFile);
                throw;
            }
            finally
            {
                _extractGate.Release();
            }
        }

        private async Task<bool> RunFfmpegAsync(
            string url,
            string destinationFile,
            int width,
            int seekSeconds,
            CancellationToken cancellationToken)
        {
            var arguments = new List<string>
            {
                "-nostdin",
                "-loglevel", "error"
            };

            arguments.Add("-ss");
            arguments.Add(seekSeconds.ToString(CultureInfo.InvariantCulture));
            arguments.Add("-i");
            arguments.Add(url);
            arguments.Add("-an");
            arguments.Add("-sn");
            // The thumbnail filter scores a batch of frames and keeps the most
            // representative one, which avoids landing on a black or title frame.
            arguments.Add("-vf");
            arguments.Add("thumbnail=n=20,scale=" + width.ToString(CultureInfo.InvariantCulture) + ":-1");
            arguments.Add("-frames:v");
            arguments.Add("1");

            // JPEG holds full range brightness, and ffmpeg refuses to write one from video
            // that is tagged as limited range: it stops with "Non full-range YUV is
            // non-standard" and produces nothing. Most video from a camera or a phone is
            // tagged that way, so asking for the full range JPEG format outright, and letting
            // ffmpeg convert, is what makes those files get a picture at all.
            arguments.Add("-pix_fmt");
            arguments.Add("yuvj420p");

            arguments.Add("-f");
            arguments.Add("image2");
            arguments.Add("-y");
            arguments.Add(destinationFile);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ExtractTimeout);

            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = FfmpegExecutable,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            foreach (var argument in arguments)
            {
                process.StartInfo.ArgumentList.Add(argument);
            }

            var error = new StringBuilder();
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null)
                {
                    error.AppendLine(e.Data);
                }
            };

            try
            {
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);

                if (process.ExitCode == 0)
                {
                    return true;
                }

                _logger.LogDebug("ffmpeg exited with {Code}: {Error}", process.ExitCode, error.ToString().Trim());
                return false;
            }
            catch (OperationCanceledException)
            {
                Kill(process);

                // A timeout is a failed frame, not a cancelled browse.
                if (!cancellationToken.IsCancellationRequested)
                {
                    _logger.LogDebug("ffmpeg timed out after {Seconds}s", ExtractTimeout.TotalSeconds);
                    return false;
                }

                throw;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "ffmpeg could not be run");
                return false;
            }
        }

        private static bool ProbeFfmpeg()
        {
            try
            {
                using var process = new Process();
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = FfmpegExecutable,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                process.StartInfo.ArgumentList.Add("-version");

                process.Start();
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();

                // Bounded: reading to the end first waited for ffmpeg however long it took.
                if (!process.WaitForExit(5000))
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                    return false;
                }

                Task.WaitAll(new Task[] { output, errors }, 2000);
                return process.ExitCode == 0;
            }
            catch
            {
                // Win32Exception when the executable is not on PATH.
                return false;
            }
        }

        private static bool HasContent(string file)
        {
            try
            {
                var info = new FileInfo(file);
                return info.Exists && info.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static void Delete(string file)
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch
            {
                // Picked up by the next cache trim.
            }
        }

        private static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Already exited.
            }
        }
    }
}
