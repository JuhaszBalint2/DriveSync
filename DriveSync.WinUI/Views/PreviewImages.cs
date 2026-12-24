using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Services;
using Microsoft.UI.Xaml.Media.Imaging;

namespace DriveSync.WinUI.Views
{
    /// <summary>
    /// Pictures of remote files for WinUI: the engine fetches the file, or a frame of a video, and
    /// the picture is decoded here on the window's thread, as WinUI's pictures belong to it. The
    /// most recently looked at are kept, so scrolling back does not decode them again.
    /// </summary>
    public static class PreviewImages
    {
        private const int Kept = 300;
        private static readonly Dictionary<string, BitmapSource> Decoded = new();
        private static readonly LinkedList<string> Order = new();
        private static readonly object Gate = new();

        /// <summary>
        /// A picture of the entry about <paramref name="decodePixelWidth"/> pixels wide, or null when
        /// none can be made. May be called from any thread.
        /// </summary>
        public static async Task<BitmapSource?> GetImageAsync(
            this RemotePreviewCache cache,
            string remote,
            RemoteEntry entry,
            int decodePixelWidth,
            CancellationToken cancellationToken)
        {
            if (!entry.SupportsContentThumbnail)
            {
                return null;
            }

            var key = remote + "|" + entry.Path + "|" + entry.Size + "|" + entry.ModTime?.UtcTicks + "|w" + decodePixelWidth;
            lock (Gate)
            {
                if (Decoded.TryGetValue(key, out var known))
                {
                    Order.Remove(key);
                    Order.AddLast(key);
                    return known;
                }
            }

            var file = await cache.GetImageFileAsync(remote, entry, cancellationToken).ConfigureAwait(false);
            if (file == null)
            {
                return null;
            }

            byte[] bytes;
            try
            {
                // Read whole, so the cached file is never held open by a picture on screen.
                bytes = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                return null;
            }

            var made = new TaskCompletionSource<BitmapSource?>();
            void Decode()
            {
                _ = DecodeAsync(bytes, decodePixelWidth).ContinueWith(t =>
                    made.TrySetResult(t.IsCompletedSuccessfully ? t.Result : null), TaskScheduler.Default);
            }

            if (Ui.Queue == null || Ui.Queue.HasThreadAccess)
            {
                Decode();
            }
            else if (!Ui.Queue.TryEnqueue(Decode))
            {
                return null;
            }

            var bitmap = await made.Task.ConfigureAwait(false);
            if (bitmap != null)
            {
                lock (Gate)
                {
                    Decoded[key] = bitmap;
                    Order.Remove(key);
                    Order.AddLast(key);
                    while (Order.Count > Kept && Order.First != null)
                    {
                        Decoded.Remove(Order.First.Value);
                        Order.RemoveFirst();
                    }
                }
            }

            return bitmap;
        }

        private static async Task<BitmapSource?> DecodeAsync(byte[] bytes, int width)
        {
            try
            {
                var bitmap = new BitmapImage { DecodePixelWidth = width, DecodePixelType = DecodePixelType.Logical };
                using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                using (var writer = new Windows.Storage.Streams.DataWriter(stream.GetOutputStreamAt(0)))
                {
                    writer.WriteBytes(bytes);
                    await writer.StoreAsync();
                    await writer.FlushAsync();
                    writer.DetachStream();
                }

                stream.Seek(0);
                await bitmap.SetSourceAsync(stream);
                return bitmap;
            }
            catch (Exception)
            {
                // Corrupt, truncated, or a format Windows has no decoder for.
                return null;
            }
        }

        /// <summary>Forgets the pictures kept, as when the window that showed them closes.</summary>
        public static void Forget()
        {
            lock (Gate)
            {
                Decoded.Clear();
                Order.Clear();
            }
        }
    }
}
