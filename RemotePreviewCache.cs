using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#if !DRIVESYNC_CORE
using System.Windows.Media.Imaging;
#endif
using DriveSync.Infrastructure.Services;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Services
{
    /// <summary>
    /// Fetches remote files into a local cache so the directory browser can show image
    /// thumbnails and file previews. Downloads are throttled, size-capped and cancellable,
    /// so browsing a folder full of large files never floods the remote.
    /// </summary>
    public class RemotePreviewCache
    {
        /// <summary>Largest file we are willing to pull down just to render a preview.</summary>
        public const long MaxPreviewBytes = 32L * 1024 * 1024;

        /// <summary>How much of a text file the preview pane shows.</summary>
        public const int TextPreviewBytes = 64 * 1024;

        private const long MaxCacheBytes = 400L * 1024 * 1024;
        private const int MaxConcurrentDownloads = 3;

        /// <summary>
        /// Video frames are extracted once at this width and reused for both the grid
        /// tile and the larger preview, so a video is never probed twice.
        /// </summary>
        private const int VideoFrameWidth = 640;

        private readonly IRcloneService _rcloneService;
        private readonly ILogger<RemotePreviewCache> _logger;
        private readonly SemaphoreSlim _downloadGate = new SemaphoreSlim(MaxConcurrentDownloads, MaxConcurrentDownloads);
        /// <summary>
        /// How many decoded thumbnails are kept at once. Without a limit, browsing a folder
        /// of several thousand photos held every one of them in memory until the window was
        /// closed. Three hundred covers far more than fits on screen, so scrolling back up
        /// still finds its thumbnails ready.
        /// </summary>
        private const int MaxDecodedImages = 300;

        // A dictionary for the lookup and a list for the order they were last used, behind
        // one lock: decoding happens on background threads while the list draws on the UI
        // thread, and the two must agree on what is still in the cache.
#if !DRIVESYNC_CORE
        private readonly object _decodedLock = new object();
        private readonly Dictionary<string, BitmapSource> _decoded = new Dictionary<string, BitmapSource>();
        private readonly LinkedList<string> _decodedOrder = new LinkedList<string>();
#endif
        private readonly ConcurrentDictionary<string, RcloneHttpServer> _servers = new ConcurrentDictionary<string, RcloneHttpServer>();
        private readonly VideoThumbnailer _videoThumbnailer;
        private readonly string _cacheRoot;
        private int _trimStarted;

        public RemotePreviewCache(IRcloneService rcloneService, ILogger<RemotePreviewCache> logger)
        {
            _rcloneService = rcloneService;
            _logger = logger;

            _videoThumbnailer = new VideoThumbnailer(logger);

            _cacheRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DriveSync",
                "PreviewCache");

            // Never leave an orphaned "rclone serve" behind if the app is closed
            // while a browser dialog is still open.
            AppDomain.CurrentDomain.ProcessExit += (_, _) => StopServers();
        }

        /// <summary>False when ffmpeg is missing, in which case videos keep their type icon.</summary>
        public bool CanRenderVideoThumbnails => _videoThumbnailer.IsAvailable;

#if DRIVESYNC_CORE
        /// <summary>
        /// The file on this computer a picture of an entry can be drawn from: the image itself,
        /// or for a video a frame ffmpeg took from it. Null when there is none. The WinUI app
        /// decodes it itself, as a picture belongs to the window it is drawn in.
        /// </summary>
        public async Task<string?> GetImageFileAsync(
            string remote,
            RemoteEntry entry,
            CancellationToken cancellationToken)
        {
            if (!entry.SupportsContentThumbnail)
            {
                return null;
            }

            return entry.SupportsVideoThumbnail
                ? await EnsureVideoFrameAsync(remote, entry, cancellationToken).ConfigureAwait(false)
                : await EnsureLocalCopyAsync(remote, entry, cancellationToken).ConfigureAwait(false);
        }
#else
        /// <summary>
        /// Returns a frozen bitmap for an image entry, decoded at roughly
        /// <paramref name="decodePixelWidth"/> pixels wide, or null if it cannot be produced.
        /// Safe to call from any thread; the result is safe to bind to the UI.
        /// </summary>
        public async Task<BitmapSource?> GetImageAsync(
            string remote,
            RemoteEntry entry,
            int decodePixelWidth,
            CancellationToken cancellationToken)
        {
            if (!entry.SupportsContentThumbnail)
            {
                return null;
            }

            var key = BuildKey(remote, entry) + "|w" + decodePixelWidth;
            var alreadyDecoded = TakeDecoded(key);
            if (alreadyDecoded != null)
            {
                return alreadyDecoded;
            }

            // Images decode from the file itself; videos from a frame ffmpeg pulled out of them.
            var localFile = entry.SupportsVideoThumbnail
                ? await EnsureVideoFrameAsync(remote, entry, cancellationToken).ConfigureAwait(false)
                : await EnsureLocalCopyAsync(remote, entry, cancellationToken).ConfigureAwait(false);
            if (localFile == null)
            {
                return null;
            }

            var bitmap = await Task.Run(() => Decode(localFile, decodePixelWidth), cancellationToken).ConfigureAwait(false);
            if (bitmap != null)
            {
                StoreDecoded(key, bitmap);
            }
            return bitmap;
        }

        /// <summary>
        /// Returns a thumbnail already decoded, and marks it as the most recently used so
        /// that what the user is actually looking at is the last thing to be dropped.
        /// </summary>
        private BitmapSource? TakeDecoded(string key)
        {
            lock (_decodedLock)
            {
                if (!_decoded.TryGetValue(key, out var image))
                {
                    return null;
                }

                _decodedOrder.Remove(key);
                _decodedOrder.AddLast(key);
                return image;
            }
        }

        /// <summary>Keeps a decoded thumbnail, dropping the least recently used past the limit.</summary>
        private void StoreDecoded(string key, BitmapSource image)
        {
            lock (_decodedLock)
            {
                if (_decoded.ContainsKey(key))
                {
                    _decodedOrder.Remove(key);
                }

                _decoded[key] = image;
                _decodedOrder.AddLast(key);

                while (_decodedOrder.Count > MaxDecodedImages && _decodedOrder.First != null)
                {
                    var oldest = _decodedOrder.First.Value;
                    _decodedOrder.RemoveFirst();
                    _decoded.Remove(oldest);
                }
            }
        }

#endif

        /// <summary>
        /// Reads the beginning of a remote text file. Returns null when the entry is not
        /// previewable as text or the read fails.
        /// </summary>
        public async Task<string?> GetTextAsync(
            string remote,
            RemoteEntry entry,
            CancellationToken cancellationToken)
        {
            if (!entry.SupportsTextPreview)
            {
                return null;
            }

            await _downloadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await _rcloneService
                    .ReadTextHead(remote, entry.Path, TextPreviewBytes, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Text preview unavailable for {Remote}:{Path}", remote, entry.Path);
                return null;
            }
            finally
            {
                _downloadGate.Release();
            }
        }

        /// <summary>
        /// Ensures the remote file exists in the local cache and returns its path,
        /// or null if it is too large, unavailable, or the download failed.
        /// </summary>
        public async Task<string?> EnsureLocalCopyAsync(
            string remote,
            RemoteEntry entry,
            CancellationToken cancellationToken)
        {
            if (entry.IsDir || entry.Size <= 0 || entry.Size > MaxPreviewBytes)
            {
                return null;
            }

            var cacheFile = Path.Combine(_cacheRoot, BuildFileName(remote, entry));
            if (IsUsable(cacheFile))
            {
                Touch(cacheFile);
                return cacheFile;
            }

            await _downloadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Another queued caller may have fetched it while we waited for a slot.
                if (IsUsable(cacheFile))
                {
                    return cacheFile;
                }

                // A name of its own for each download: the grid and the preview pane can ask for
                // the same picture at once, and sharing one name, the second found its file
                // moved away by the first and showed nothing.
                var partialFile = cacheFile + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part";
                try
                {
                    await _rcloneService
                        .DownloadFile(remote, entry.Path, partialFile, cancellationToken)
                        .ConfigureAwait(false);

                    if (!IsUsable(partialFile))
                    {
                        Delete(partialFile);
                        return null;
                    }

                    return PutInPlace(partialFile, cacheFile);
                }
                catch
                {
                    Delete(partialFile);
                    throw;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Preview download failed for {Remote}:{Path}", remote, entry.Path);
                return null;
            }
            finally
            {
                _downloadGate.Release();
            }
        }

        /// <summary>
        /// Produces (and caches) a JPEG still for a video by range-reading it over a
        /// loopback rclone HTTP server, so only a few MB of a large file are transferred.
        /// </summary>
        private async Task<string?> EnsureVideoFrameAsync(
            string remote,
            RemoteEntry entry,
            CancellationToken cancellationToken)
        {
            if (!_videoThumbnailer.IsAvailable)
            {
                return null;
            }

            var frameFile = Path.Combine(_cacheRoot, BuildFileName(remote, entry, "frame.jpg"));
            if (IsUsable(frameFile))
            {
                Touch(frameFile);
                return frameFile;
            }

            var partialFile = frameFile + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part";
            try
            {
                var server = _servers.GetOrAdd(remote, name => new RcloneHttpServer(name, _logger));
                var url = await server.GetUrlAsync(entry.Path, cancellationToken).ConfigureAwait(false);
                if (url == null)
                {
                    return null;
                }

                var extracted = await _videoThumbnailer
                    .ExtractFrameAsync(url, partialFile, VideoFrameWidth, cancellationToken)
                    .ConfigureAwait(false);

                if (!extracted || !IsUsable(partialFile))
                {
                    Delete(partialFile);
                    return null;
                }

                return PutInPlace(partialFile, frameFile);
            }
            catch (OperationCanceledException)
            {
                Delete(partialFile);
                throw;
            }
            catch (Exception ex)
            {
                Delete(partialFile);
                _logger.LogDebug(ex, "Video thumbnail failed for {Remote}:{Path}", remote, entry.Path);
                return null;
            }
        }

        /// <summary>
        /// Returns a loopback URL the media player can stream from, or null when the
        /// preview server could not be started. Reuses the same server the thumbnails use,
        /// so nothing extra is launched and nothing is downloaded up front: the player
        /// range-reads exactly the part of the file it is playing.
        /// </summary>
        public async Task<string?> GetStreamUrlAsync(
            string remote,
            RemoteEntry entry,
            CancellationToken cancellationToken)
        {
            if (entry.IsDir)
            {
                return null;
            }

            try
            {
                var server = _servers.GetOrAdd(remote, name => new RcloneHttpServer(name, _logger));
                return await server.GetUrlAsync(entry.Path, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Stream URL unavailable for {Remote}:{Path}", remote, entry.Path);
                return null;
            }
        }

        /// <summary>
        /// Shuts down the loopback preview servers. Called when a browser dialog closes so
        /// no HTTP listener outlives the window that needed it.
        /// </summary>
        public void StopServers()
        {
            // The window is going: let the thumbnails go with it rather than waiting for
            // the collector to notice this cache is no longer reachable.
#if !DRIVESYNC_CORE
            lock (_decodedLock)
            {
                _decoded.Clear();
                _decodedOrder.Clear();
            }
#endif

            foreach (var remote in new List<string>(_servers.Keys))
            {
                if (_servers.TryRemove(remote, out var server))
                {
                    server.Dispose();
                }
            }
        }

        /// <summary>
        /// Drops the oldest cached files once the cache grows past its budget. Runs at most
        /// once per application session and never propagates failures to the caller.
        /// </summary>
        public void TrimInBackground()
        {
            if (Interlocked.Exchange(ref _trimStarted, 1) != 0)
            {
                return;
            }

            Task.Run(() =>
            {
                try
                {
                    if (!Directory.Exists(_cacheRoot))
                    {
                        return;
                    }

                    var files = new DirectoryInfo(_cacheRoot)
                        .GetFiles("*", SearchOption.TopDirectoryOnly)
                        .OrderBy(f => f.LastAccessTimeUtc)
                        .ToList();

                    var total = files.Sum(f => f.Length);
                    if (total <= MaxCacheBytes)
                    {
                        return;
                    }

                    var target = (long)(MaxCacheBytes * 0.8);
                    foreach (var file in files)
                    {
                        if (total <= target)
                        {
                            break;
                        }

                        var length = file.Length;
                        try
                        {
                            file.Delete();
                            total -= length;
                        }
                        catch
                        {
                            // In use by another preview; skip it.
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Preview cache trim failed");
                }
            });
        }

#if !DRIVESYNC_CORE
        private static BitmapSource? Decode(string file, int decodePixelWidth)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bitmap.DecodePixelWidth = decodePixelWidth;
                bitmap.UriSource = new Uri(file, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                // Corrupt, truncated, or a format WIC has no decoder for.
                return null;
            }
        }
#endif

        private static bool IsUsable(string file)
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

        private static void Touch(string file)
        {
            try
            {
                File.SetLastAccessTimeUtc(file, DateTime.UtcNow);
            }
            catch
            {
                // Access-time bookkeeping is best effort only.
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
                // Leftovers are picked up by the next trim.
            }
        }

        /// <summary>
        /// Puts a finished download in the cache under its name. When another request for the
        /// same file got there first, and its copy is in use being shown, that copy is used and
        /// this one let go: both are the same file.
        /// </summary>
        private static string? PutInPlace(string partialFile, string cacheFile)
        {
            try
            {
                File.Move(partialFile, cacheFile, overwrite: true);
                return cacheFile;
            }
            catch (IOException) when (IsUsable(cacheFile))
            {
                Delete(partialFile);
                return cacheFile;
            }
            catch (UnauthorizedAccessException) when (IsUsable(cacheFile))
            {
                Delete(partialFile);
                return cacheFile;
            }
        }

        /// <summary>
        /// Cache identity includes size and modification time, so an edited remote file
        /// produces a different entry instead of serving a stale preview.
        /// </summary>
        private static string BuildKey(string remote, RemoteEntry entry)
        {
            var stamp = entry.ModTime?.UtcTicks ?? 0;
            return remote + "|" + entry.Path + "|" + entry.Size + "|" + stamp;
        }

        private static string BuildFileName(string remote, RemoteEntry entry, string? variant = null)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(BuildKey(remote, entry)));
            var name = Convert.ToHexString(hash, 0, 16).ToLowerInvariant();

            if (!string.IsNullOrEmpty(variant))
            {
                return name + "." + variant;
            }

            var extension = entry.Extension;
            return string.IsNullOrEmpty(extension) ? name : name + "." + extension;
        }
    }
}
