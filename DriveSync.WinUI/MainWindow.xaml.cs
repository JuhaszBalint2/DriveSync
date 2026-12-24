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
        public string Glyph { get; init; } = "\uE8A7";
        public Action Run { get; init; } = () => { };

        /// <summary>The words it is found by, without accents and in lower case.</summary>
        public string Words { get; init; } = string.Empty;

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
            ReturnToPlace();
            ApplyTheme();

            // Ctrl+K to the search box, Ctrl+1, 2, 3 to the pages, as WinUI apps number them.
            AddKey(VirtualKey.K, () => Search.Focus(FocusState.Keyboard));
            AddKey(VirtualKey.Number1, () => Go("Home"));
            AddKey(VirtualKey.Number2, () => Go("Sync"));
            AddKey(VirtualKey.Number3, () => Go("Statistics"));
            AddKey((VirtualKey)188 /* comma */, () => Go("Settings"));

            // WinUI words its own Settings entry in Windows' language; DriveSync's own is used.
            Nav.Loaded += (_, _) =>
            {
                if (Nav.SettingsItem is NavigationViewItem settings)
                {
                    settings.Content = L.T("Settings");
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(settings, L.T("Settings"));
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

        /// <summary>
        /// Where the window's place is kept between starts. A file of its own: the WPF app keeps
        /// its place in its own units, and the two read each other's wrongly on a scaled screen.
        /// </summary>
        private static string PlaceFile => Path.Combine(
            DriveSync.WPF.AppFolders.LocalAppData, "DriveSync", "window-winui.json");

        private sealed class SavedPlace
        {
            public int X { get; set; }
            public int Y { get; set; }
            public int Width { get; set; }
            public int Height { get; set; }
        }

        /// <summary>
        /// Opens the window where it was left, at the size it was left, if all of it is still on a
        /// screen: a monitor unplugged since would otherwise open it where nobody can see it.
        /// </summary>
        private void ReturnToPlace()
        {
            try
            {
                if (!File.Exists(PlaceFile))
                {
                    return;
                }

                var saved = System.Text.Json.JsonSerializer.Deserialize<SavedPlace>(File.ReadAllText(PlaceFile));
                if (saved == null || saved.Width < 400 || saved.Height < 300)
                {
                    return;
                }

                var area = DisplayArea.GetFromRect(new RectInt32(saved.X, saved.Y, saved.Width, saved.Height), DisplayAreaFallback.None);
                if (area == null)
                {
                    return;
                }

                var work = area.WorkArea;
                if (saved.X < work.X || saved.Y < work.Y ||
                    saved.X + saved.Width > work.X + work.Width || saved.Y + saved.Height > work.Y + work.Height)
                {
                    return;
                }

                AppWindow.MoveAndResize(new RectInt32(saved.X, saved.Y, saved.Width, saved.Height));
            }
            catch (Exception ex)
            {
                Serilog.Log.Debug(ex, "Could not open the window where it was left");
            }
        }

        /// <summary>Keeps the window's place for next time, unless it is minimised or full screen.</summary>
        public void KeepPlace()
        {
            try
            {
                if (AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Restored } || !AppWindow.IsVisible)
                {
                    return;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(PlaceFile)!);
                File.WriteAllText(PlaceFile, System.Text.Json.JsonSerializer.Serialize(new SavedPlace
                {
                    X = AppWindow.Position.X,
                    Y = AppWindow.Position.Y,
                    Width = AppWindow.Size.Width,
                    Height = AppWindow.Size.Height
                }));
            }
            catch (Exception ex)
            {
                Serilog.Log.Debug(ex, "Could not keep the window's place for next time");
            }
        }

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

        /// <summary>
        /// Everything the search box can take you to or do, as the WPF app's command palette had
        /// it: the pages, the actions on the job on screen, each saved job, and each location.
        /// </summary>
        private List<SearchItem> Everything()
        {
            var items = new List<SearchItem>();
            var page = L.T("PaletteKindPage");
            var window = L.T("PaletteKindWindow");
            var action = L.T("PaletteKindAction");

            void Add(string title, string kind, string glyph, Action run, bool can = true)
            {
                if (can)
                {
                    items.Add(new SearchItem { Title = title, Kind = kind, Glyph = glyph, Run = run, Words = Fold(title + " " + kind) });
                }
            }

            Add(L.T("NavHome"), page, "\uE80F", () => Go("Home"));
            Add(L.T("NavSync"), page, "\uE895", () => Go("Sync"));
            Add(L.T("NavStatistics"), page, "\uE9D2", () => Go("Statistics"));

            var main = App.Main;
            var free = !main.IsSyncing && main.IsValid;
            void OnSync(string command, object? parameter = null)
            {
                Go("Sync");
                Commands.Run(main, command, parameter);
            }

            Add(L.T("SyncNow"), action, "\uF5B0", () => OnSync("Sync"), free);
            Add(L.T("PaletteDryRun"), action, "\uE7B3", () => OnSync("DryRun"), free);
            Add(L.T("PaletteVerify"), action, "\uE9D5", () => OnSync("Verify"), free);
            Add(L.T("PaletteSaveJob"), action, "\uE710", () => Commands.Run(main, "SaveJob"), main.IsValid);
            Add(L.T("PaletteSchedule"), action, "\uE787", () => Commands.Run(main, "ScheduleSync"), main.IsValid);
            Add(L.T("PaletteRunAll"), action, "\uE895", () => OnSync("RunAllJobs"), main.SavedJobs.Count > 1 && !main.IsSyncing);

            foreach (var job in main.SavedJobs.ToList())
            {
                var route = job.Route;
                Add(string.Format(L.T("PaletteRunJob"), job.Name), route, "\uF5B0", () => OnSync("RunJob", job), !main.IsSyncing);
                Add(string.Format(L.T("PaletteOpenJob"), job.Name), route, "\uE8A7", () => main.OpenJob(job));
            }

            foreach (var choice in main.RemoteChoices.ToList())
            {
                Add(string.Format(L.T("PaletteCopyFrom"), choice.Name), L.T("PaletteKindLocation"), "\uE898", () => OnSync("PickSource", choice), !main.IsSyncing);
                Add(string.Format(L.T("PaletteCopyTo"), choice.Name), L.T("PaletteKindLocation"), "\uE896", () => OnSync("PickTarget", choice), !main.IsSyncing);
            }

            Add(L.T("ManageSchedules"), window, "\uE787", () => Go("Schedules"));
            Add(L.T("ManageRemotes"), window, "\uEDA2", () => Go("Storage"));
            Add(L.T("NavHistory"), window, "\uE81C", () => Go("History"));
            Add(L.T("NavRestore"), window, "\uE777", () => Go("Restore"));
            Add(L.T("NavDeletions"), window, "\uE74D", () => Go("Deletions"));
            Add(L.T("Settings"), window, "\uE713", () => Go("Settings"));
            return items;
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
                .Where(i => words.All(w => i.Words.Contains(w, StringComparison.Ordinal)))
                .Take(40)
                .ToList();
        }

        /// <summary>
        /// Highlighting a suggestion with the arrow keys only shows it in the box: nothing is done
        /// until Enter or a click, or browsing the list would start a sync.
        /// </summary>
        private void Search_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
        }

        private void Search_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            var item = args.ChosenSuggestion as SearchItem ?? (sender.ItemsSource as IEnumerable<SearchItem>)?.FirstOrDefault();
            if (item == null)
            {
                return;
            }

            sender.Text = string.Empty;
            sender.ItemsSource = null;

            try
            {
                item.Run();
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "The search box could not do {Title}", item.Title);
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
