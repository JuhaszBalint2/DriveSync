using DriveSync.WinUI.Helpers;
using DriveSync.WinUI.Pages;
using DriveSync.WPF;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.System;

namespace DriveSync.WinUI
{
    /// <summary>One thing the search box can take you to or do.</summary>
    public sealed class SearchItem
    {
        public string Title { get; init; } = string.Empty;
        public string Kind { get; init; } = string.Empty;
        public string Tag { get; init; } = string.Empty;
        public override string ToString() => Title;
    }

    /// <summary>
    /// The window: WinUI's navigation view beside the page on screen, Mica behind both, and the
    /// title bar drawn into the window as Windows 11's apps have it.
    /// </summary>
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

            var icon = Path.Combine(AppContext.BaseDirectory, "DriveSync.ico");
            if (File.Exists(icon))
            {
                AppWindow.SetIcon(icon);
                TitleIcon.Source = new BitmapImage(new Uri(icon));
            }

            AppWindow.Resize(new SizeInt32(Scale(1240), Scale(800)));
            ApplyTheme();

            // Ctrl+K to the search box, Ctrl+1, 2, 3 to the pages, as WinUI apps number them.
            AddKey(VirtualKey.K, () => Search.Focus(FocusState.Keyboard));
            AddKey(VirtualKey.Number1, () => Go("Home"));
            AddKey(VirtualKey.Number2, () => Go("Sync"));
            AddKey(VirtualKey.Number3, () => Go("Statistics"));

            // WinUI words its own Settings entry in Windows' language; DriveSync's own is used.
            Nav.Loaded += (_, _) =>
            {
                if (Nav.SettingsItem is NavigationViewItem settings)
                {
                    settings.Content = L.T("Settings");
                }
            };

            Go("Home");
        }

        private int Scale(int value)
        {
            try
            {
                var dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
                return (int)(value * (dpi == 0 ? 96 : dpi) / 96.0);
            }
            catch (Exception)
            {
                return value;
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        private void AddKey(VirtualKey key, Action act)
        {
            var accelerator = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control };
            accelerator.Invoked += (_, e) =>
            {
                act();
                e.Handled = true;
            };
            Root.KeyboardAccelerators.Add(accelerator);
        }

        /// <summary>Light, dark or as Windows is, from the same setting the WPF app keeps.</summary>
        public void ApplyTheme()
        {
            try
            {
                var settings = AppSettings.Load();
                Root.RequestedTheme = settings.UseSystemTheme
                    ? ElementTheme.Default
                    : string.Equals(settings.Theme, "Dark", StringComparison.OrdinalIgnoreCase) ? ElementTheme.Dark : ElementTheme.Light;
            }
            catch (Exception)
            {
                Root.RequestedTheme = ElementTheme.Default;
            }

            var dark = Root.ActualTheme == ElementTheme.Dark ||
                       (Root.RequestedTheme == ElementTheme.Default && Application.Current.RequestedTheme == ApplicationTheme.Dark);
            AppWindow.TitleBar.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
            AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
            AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        }

        /// <summary>The tag of the page on screen: Home, Sync, Statistics, Settings and so on.</summary>
        public string CurrentTag { get; private set; } = "Home";

        /// <summary>Shows a page by the tag of its entry in the navigation pane.</summary>
        public void Go(string tag)
        {
            var item = Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (string)i.Tag == tag);
            if (tag == "Settings")
            {
                Nav.SelectedItem = Nav.SettingsItem;
            }
            else if (item != null)
            {
                Nav.SelectedItem = item;
            }
        }

        private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.IsSettingsSelected)
            {
                CurrentTag = "Settings";
                ContentFrame.Navigate(typeof(SettingsPage));
                return;
            }

            var tag = (args.SelectedItem as NavigationViewItem)?.Tag as string;
            if (tag != null)
            {
                CurrentTag = tag;
            }

            switch (tag)
            {
                case "Home":
                    ContentFrame.Navigate(typeof(HomePage));
                    break;
                case "Statistics":
                    ContentFrame.Navigate(typeof(StatisticsPage));
                    break;
                case "Sync":
                    ContentFrame.Navigate(typeof(SyncPage));
                    break;
                case "Schedules":
                    ContentFrame.Navigate(typeof(SchedulesPage));
                    break;
                case "History":
                    ContentFrame.Navigate(typeof(HistoryPage));
                    break;
                case "Deletions":
                    ContentFrame.Navigate(typeof(DeletionsPage));
                    break;
                case "Restore":
                    ContentFrame.Navigate(typeof(RestorePage));
                    break;
                case "Storage":
                    ContentFrame.Navigate(typeof(StoragePage));
                    break;
                case null:
                    break;
                default:
                    ContentFrame.Navigate(typeof(PortingPage), tag);
                    break;
            }
        }

        // ----------------------------------------------------------- search as command palette

        private List<SearchItem> Everything()
        {
            var page = L.T("PaletteKindPage");
            var window = L.T("PaletteKindWindow");
            return new List<SearchItem>
            {
                new() { Title = L.T("NavHome"), Kind = page, Tag = "Home" },
                new() { Title = L.T("NavSync"), Kind = page, Tag = "Sync" },
                new() { Title = L.T("NavStatistics"), Kind = page, Tag = "Statistics" },
                new() { Title = L.T("ManageSchedules"), Kind = window, Tag = "Schedules" },
                new() { Title = L.T("ManageRemotes"), Kind = window, Tag = "Storage" },
                new() { Title = L.T("NavHistory"), Kind = window, Tag = "History" },
                new() { Title = L.T("NavRestore"), Kind = window, Tag = "Restore" },
                new() { Title = L.T("NavDeletions"), Kind = window, Tag = "Deletions" },
                new() { Title = L.T("Settings"), Kind = window, Tag = "Settings" },
            };
        }

        private static string Fold(string text)
        {
            var decomposed = (text ?? string.Empty).ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
            return new string(decomposed.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        }

        private void Search_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
            {
                return;
            }

            var words = Fold(sender.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            sender.ItemsSource = Everything()
                .Where(i => words.All(w => Fold(i.Title + " " + i.Kind).Contains(w, StringComparison.Ordinal)))
                .ToList();
        }

        private void Search_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            if (args.SelectedItem is SearchItem item)
            {
                Go(item.Tag);
                sender.Text = string.Empty;
            }
        }

        private void Search_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            var item = args.ChosenSuggestion as SearchItem ?? (sender.ItemsSource as IEnumerable<SearchItem>)?.FirstOrDefault();
            if (item != null)
            {
                Go(item.Tag);
                sender.Text = string.Empty;
            }
        }

        // ----------------------------------------------------------- look-only mode

        /// <summary>
        /// Each page in each theme as a picture, for looking at the interface without using it,
        /// and then the end. Reads only; the record of runs it shows is the one it was given.
        /// </summary>
        /// <summary>Which pages the look-only mode draws; all of them when not given.</summary>
        public string[]? Pages { get; set; }

        public async Task SnapshotAsync(string folder)
        {
            Directory.CreateDirectory(folder);
            AppWindow.Move(new PointInt32(-20000, -20000));
            PictureBackground.Visibility = Visibility.Visible;

            foreach (var theme in new[] { ElementTheme.Light, ElementTheme.Dark })
            {
                Root.RequestedTheme = theme;
                foreach (var tag in Pages ?? new[] { "Home", "Statistics", "Sync", "Schedules", "History", "Deletions", "Settings" })
                {
                    Go(tag);
                    await Task.Delay(2500);
                    var bitmap = new RenderTargetBitmap();
                    await bitmap.RenderAsync(Root);
                    var pixels = await bitmap.GetPixelsAsync();
                    var file = Path.Combine(folder, tag + "-" + theme + ".png");
                    using (var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream())
                    {
                        var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, stream);
                        encoder.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
                            (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(pixels));
                        await encoder.FlushAsync();
                        stream.Seek(0);
                        var bytes = new byte[stream.Size];
                        using var reader = new Windows.Storage.Streams.DataReader(stream);
                        await reader.LoadAsync((uint)stream.Size);
                        reader.ReadBytes(bytes);
                        await File.WriteAllBytesAsync(file, bytes);
                    }
                }
            }
        }
    }
}
