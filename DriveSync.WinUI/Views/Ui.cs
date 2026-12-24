using System.Runtime.InteropServices;
using DriveSync.WPF.Localization;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace DriveSync.WinUI.Views
{
    /// <summary>The kinds of question a message asks, as the WPF app's message box has them.</summary>
    public enum MessageBoxButton
    {
        OK,
        OKCancel,
        YesNoCancel = 3,
        YesNo = 4
    }

    public enum MessageBoxImage
    {
        None = 0,
        Error = 16,
        Question = 32,
        Warning = 48,
        Information = 64
    }

    public enum MessageBoxResult
    {
        None = 0,
        OK = 1,
        Cancel = 2,
        Yes = 6,
        No = 7
    }

    /// <summary>
    /// What the ported view models reach for where they used WPF's Application.Current: the main
    /// window, the window in front, and the interface's thread.
    /// </summary>
    public static class Ui
    {
        private static readonly List<Window> Open = new();

        public static Window? MainWindow => App.Window;

        public static DispatcherQueue? Queue { get; set; }

        public static UiDispatcher Dispatcher { get; } = new UiDispatcher();

        /// <summary>The window in front: the last modal one still open, or the main window.</summary>
        public static Window? Front => Open.Count > 0 ? Open[^1] : MainWindow;

        internal static void Opened(Window window) => Open.Add(window);

        internal static void Closed(Window window) => Open.Remove(window);

        public static IntPtr Handle(Window? window) =>
            window == null ? IntPtr.Zero : WinRT.Interop.WindowNative.GetWindowHandle(window);

        /// <summary>Puts text on the clipboard, as WPF's Clipboard.SetText did.</summary>
        public static void CopyText(string text)
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(text ?? string.Empty);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            Windows.ApplicationModel.DataTransfer.Clipboard.Flush();
        }

        /// <summary>Gives a picker from Windows.Storage.Pickers the window it belongs to, as an unpackaged app must.</summary>
        public static T For<T>(T picker, Window? owner = null)
        {
            var handle = Handle(owner ?? Front);
            if (handle != IntPtr.Zero && picker != null)
            {
                WinRT.Interop.InitializeWithWindow.Initialize(picker, handle);
            }

            return picker;
        }
    }

    /// <summary>
    /// The interface thread, offered as WPF's Dispatcher offered it, so the ported code says what
    /// it did: CheckAccess, Invoke, InvokeAsync.
    /// </summary>
    public sealed class UiDispatcher
    {
        public bool CheckAccess() => Ui.Queue == null || Ui.Queue.HasThreadAccess;

        public void Invoke(Action action)
        {
            if (CheckAccess())
            {
                action();
                return;
            }

            using var done = new ManualResetEventSlim();
            Exception? failure = null;
            Ui.Queue!.TryEnqueue(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    done.Set();
                }
            });
            done.Wait();
            if (failure != null)
            {
                throw failure;
            }
        }

        public Task InvokeAsync(Action action)
        {
            if (CheckAccess())
            {
                action();
                return Task.CompletedTask;
            }

            var finished = new TaskCompletionSource();
            Ui.Queue!.TryEnqueue(() =>
            {
                try
                {
                    action();
                    finished.SetResult();
                }
                catch (Exception ex)
                {
                    finished.SetException(ex);
                }
            });
            return finished.Task;
        }

        public Task InvokeAsync(Func<Task> action)
        {
            var finished = new TaskCompletionSource();
            void Run()
            {
                action().ContinueWith(t =>
                {
                    if (t.IsFaulted)
                    {
                        finished.SetException(t.Exception!.InnerExceptions);
                    }
                    else
                    {
                        finished.SetResult();
                    }
                }, TaskScheduler.Default);
            }

            if (CheckAccess())
            {
                Run();
            }
            else
            {
                Ui.Queue!.TryEnqueue(Run);
            }

            return finished.Task;
        }

        public void BeginInvoke(Action action)
        {
            if (Ui.Queue == null)
            {
                action();
            }
            else
            {
                Ui.Queue.TryEnqueue(() => action());
            }
        }
    }

    /// <summary>
    /// A question or a notice, as Windows 11 asks them: WinUI's ContentDialog over the window in
    /// front. The buttons and their answers are the WPF message box's; Enter is the safe answer
    /// to a warning, so a question about deleting is never confirmed by a key pressed out of habit.
    /// One at a time per window, which is all WinUI allows: a second waits for the first.
    /// </summary>
    public static class ThemedMessageBox
    {
        private static readonly SemaphoreSlim OneAtATime = new(1, 1);

        private static string Word(string key, string fallback)
        {
            var word = LocalizationManager.Instance[key];
            return string.IsNullOrEmpty(word) || word == key ? fallback : word;
        }

        public static async Task<MessageBoxResult> ShowAsync(
            string message,
            string caption,
            MessageBoxButton button = MessageBoxButton.OK,
            MessageBoxImage icon = MessageBoxImage.None)
        {
            var window = Ui.Front;
            if (window?.Content?.XamlRoot == null)
            {
                return MessageBoxResult.None;
            }

            await OneAtATime.WaitAsync();
            try
            {
                var dialog = new ContentDialog
                {
                    XamlRoot = window.Content.XamlRoot,
                    Title = caption,
                    Content = Body(message, icon),
                    RequestedTheme = (window.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default
                };

                switch (button)
                {
                    case MessageBoxButton.OK:
                        dialog.CloseButtonText = Word("OK", "OK");
                        dialog.DefaultButton = ContentDialogButton.Close;
                        break;
                    case MessageBoxButton.OKCancel:
                        dialog.PrimaryButtonText = Word("OK", "OK");
                        dialog.CloseButtonText = Word("Cancel", "Cancel");
                        dialog.DefaultButton = icon == MessageBoxImage.Warning ? ContentDialogButton.Close : ContentDialogButton.Primary;
                        break;
                    case MessageBoxButton.YesNo:
                        dialog.PrimaryButtonText = Word("Yes", "Yes");
                        dialog.CloseButtonText = Word("No", "No");
                        dialog.DefaultButton = icon == MessageBoxImage.Warning ? ContentDialogButton.Close : ContentDialogButton.Primary;
                        break;
                    case MessageBoxButton.YesNoCancel:
                        dialog.PrimaryButtonText = Word("Yes", "Yes");
                        dialog.SecondaryButtonText = Word("No", "No");
                        dialog.CloseButtonText = Word("Cancel", "Cancel");
                        dialog.DefaultButton = icon == MessageBoxImage.Warning ? ContentDialogButton.Close : ContentDialogButton.Primary;
                        break;
                }

                var answer = await dialog.ShowAsync();
                return (button, answer) switch
                {
                    (MessageBoxButton.OK, _) => MessageBoxResult.OK,
                    (MessageBoxButton.OKCancel, ContentDialogResult.Primary) => MessageBoxResult.OK,
                    (MessageBoxButton.OKCancel, _) => MessageBoxResult.Cancel,
                    (MessageBoxButton.YesNo, ContentDialogResult.Primary) => MessageBoxResult.Yes,
                    (MessageBoxButton.YesNo, _) => MessageBoxResult.No,
                    (MessageBoxButton.YesNoCancel, ContentDialogResult.Primary) => MessageBoxResult.Yes,
                    (MessageBoxButton.YesNoCancel, ContentDialogResult.Secondary) => MessageBoxResult.No,
                    _ => MessageBoxResult.Cancel
                };
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "A message could not be shown: {Caption}", caption);
                return MessageBoxResult.None;
            }
            finally
            {
                OneAtATime.Release();
            }
        }

        private static UIElement Body(string message, MessageBoxImage icon)
        {
            var text = new TextBlock { Text = message ?? string.Empty, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            if (icon == MessageBoxImage.None)
            {
                return new ScrollViewer { Content = text, MaxHeight = 420 };
            }

            var (glyph, brush) = icon switch
            {
                MessageBoxImage.Error => ("\uEA39", "SystemFillColorCriticalBrush"),
                MessageBoxImage.Warning => ("\uE7BA", "SystemFillColorCautionBrush"),
                MessageBoxImage.Question => ("\uE9CE", "AccentFillColorDefaultBrush"),
                _ => ("\uE946", "AccentFillColorDefaultBrush")
            };

            var grid = new Grid { ColumnSpacing = 14 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var mark = new FontIcon { Glyph = glyph, FontSize = 28, VerticalAlignment = VerticalAlignment.Top };
            if (Application.Current.Resources.TryGetValue(brush, out var fill) && fill is Brush b)
            {
                mark.Foreground = b;
            }

            grid.Children.Add(mark);
            var scroll = new ScrollViewer { Content = text, MaxHeight = 420 };
            Grid.SetColumn(scroll, 1);
            grid.Children.Add(scroll);
            return grid;
        }
    }

    /// <summary>
    /// A window shown as WPF's ShowDialog showed one: in front of its owner, which takes no input
    /// until it closes, and centred over it. Setting <see cref="DialogResult"/> closes it, as in
    /// WPF, and is what <see cref="ShowDialogAsync"/> returns. Mica behind it, as every window of
    /// Windows 11's own.
    /// </summary>
    public class ModalWindow : Window
    {
        private readonly TaskCompletionSource<bool?> _closed = new();
        private bool? _result;
        private bool _closing;
        private bool _locked;

        public ModalWindow()
        {
            SystemBackdrop = new MicaBackdrop();
            if (AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.IsMinimizable = false;
                presenter.IsMaximizable = false;
            }

            var icon = Path.Combine(AppContext.BaseDirectory, "DriveSync.ico");
            if (File.Exists(icon))
            {
                AppWindow.SetIcon(icon);
            }

            Closed += (_, _) =>
            {
                _closing = true;
                Ui.Closed(this);
                var owner = Ui.Handle(Owner);
                if (owner != IntPtr.Zero && _locked)
                {
                    EnableWindow(owner, true);
                    SetForegroundWindow(owner);
                }

                _closed.TrySetResult(_result);
            };
        }

        /// <summary>The window it sits in front of, taking no input meanwhile. The main window when not given.</summary>
        public Window? Owner { get; set; }

        /// <summary>The answer; setting it closes the window, as in WPF.</summary>
        public bool? DialogResult
        {
            get => _result;
            set
            {
                _result = value;
                if (!_closing)
                {
                    Close();
                }
            }
        }

        /// <summary>Whether it may be made larger or smaller.</summary>
        public bool Resizable
        {
            get => (AppWindow.Presenter as OverlappedPresenter)?.IsResizable ?? false;
            set
            {
                if (AppWindow.Presenter is OverlappedPresenter presenter)
                {
                    presenter.IsResizable = value;
                    presenter.IsMaximizable = value;
                }
            }
        }

        /// <summary>The size it opens at, in the same units WPF used, made larger on a larger display.</summary>
        public void SizeTo(double width, double height)
        {
            var scale = Scale();
            AppWindow.Resize(new SizeInt32((int)(width * scale), (int)(height * scale)));
        }

        private double Scale()
        {
            try
            {
                var dpi = GetDpiForWindow(Ui.Handle(this));
                return (dpi == 0 ? 96 : dpi) / 96.0;
            }
            catch (Exception)
            {
                return 1;
            }
        }

        public Task<bool?> ShowDialogAsync()
        {
            var owner = PlaceOverOwner();

            Ui.Opened(this);
            Activate();

            if (owner != IntPtr.Zero)
            {
                // The owner takes no input until this closes.
                _locked = true;
                EnableWindow(owner, false);
            }

            return _closed.Task;
        }

        /// <summary>
        /// Shows it in front of its owner without locking the owner, as WPF's Show did: both can
        /// be used at once. Closes with the owner.
        /// </summary>
        public void ShowModeless()
        {
            PlaceOverOwner();
            Activate();
        }

        /// <summary>In front of the owner always, and centred over it. The owner's handle, or zero.</summary>
        private IntPtr PlaceOverOwner()
        {
            Owner ??= Ui.Front;
            var owner = Ui.Handle(Owner);
            var self = Ui.Handle(this);

            if (owner != IntPtr.Zero)
            {
                SetWindowLongPtr(self, -8 /* GWLP_HWNDPARENT */, owner);

                if (GetWindowRect(owner, out var area))
                {
                    var size = AppWindow.Size;
                    AppWindow.Move(new PointInt32(
                        area.Left + Math.Max(0, (area.Right - area.Left - size.Width) / 2),
                        area.Top + Math.Max(0, (area.Bottom - area.Top - size.Height) / 3)));
                }
            }

            return owner;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool EnableWindow(IntPtr hwnd, bool enable);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);
    }
}
