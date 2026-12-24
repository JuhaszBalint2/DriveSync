// The WPF app's sync screen, from MainWindow.xaml and its code behind, on WinUI's controls.
using System.ComponentModel;
using DriveSync.WinUI.Helpers;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using DriveSync.WPF.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;

namespace DriveSync.WinUI.Pages
{
    public sealed partial class SyncPage : Page
    {
        public MainViewModel VM { get; } = App.Main;

        private bool _syncing;

        public SyncPage()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += (_, _) => VM.PropertyChanged -= ModelChanged;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            VM.PropertyChanged -= ModelChanged;
            VM.PropertyChanged += ModelChanged;

            // The lists of a page just put on screen are closed, whatever the model last heard.
            VM.IsSourcePickerOpen = SourceFlyout.IsOpen;
            VM.IsTargetPickerOpen = TargetFlyout.IsOpen;
            BuildModes();
            ShowSpeed();
        }

        private void ModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(MainViewModel.SelectedSyncMode):
                    ShowMode();
                    break;
                case nameof(MainViewModel.AvailableSyncModes):
                    BuildModes();
                    break;
                case nameof(MainViewModel.IsIdle):
                    ShowModesEnabled();
                    break;
                case nameof(MainViewModel.SelectedSpeed):
                    ShowSpeed();
                    break;
                case nameof(MainViewModel.IsSourcePickerOpen):
                    Open(SourceFlyout, SourceChooser, VM.IsSourcePickerOpen);
                    break;
                case nameof(MainViewModel.IsTargetPickerOpen):
                    Open(TargetFlyout, TargetChooser, VM.IsTargetPickerOpen);
                    break;
            }
        }

        private void Command_Click(object sender, RoutedEventArgs e)
        {
            var command = (sender as FrameworkElement)?.Tag as string;

            // The choosers toggle. The model's idea of whether a list is open is set right
            // first, so a list that closed without telling it (or never got on screen) opens
            // on this click rather than only having the model's flag turned off.
            if (command == "OpenSourcePicker" && VM.IsSourcePickerOpen != SourceFlyout.IsOpen)
            {
                VM.IsSourcePickerOpen = SourceFlyout.IsOpen;
            }
            else if (command == "OpenTargetPicker" && VM.IsTargetPickerOpen != TargetFlyout.IsOpen)
            {
                VM.IsTargetPickerOpen = TargetFlyout.IsOpen;
            }

            Commands.Run(VM, command);
        }

        // ---------- the choosers ----------

        private static void Open(Flyout flyout, FrameworkElement at, bool open)
        {
            if (open && !flyout.IsOpen)
            {
                flyout.ShowAt(at);
            }
            else if (!open && flyout.IsOpen)
            {
                flyout.Hide();
            }
        }

        private void SourceFlyout_Closed(object? sender, object e) => VM.IsSourcePickerOpen = false;

        private void TargetFlyout_Closed(object? sender, object e) => VM.IsTargetPickerOpen = false;

        private void SourceChoice_Click(object sender, RoutedEventArgs e) =>
            Commands.Run(VM, "PickSource", (sender as FrameworkElement)?.Tag as RemotePresentation);

        private void TargetChoice_Click(object sender, RoutedEventArgs e) =>
            Commands.Run(VM, "PickTarget", (sender as FrameworkElement)?.Tag as RemotePresentation);

        /// <summary>
        /// A folder on this computer can also be opened in Explorer, from the right click menu.
        /// No menu opens for anywhere else, since it would hold nothing that can be used.
        /// </summary>
        private void SourceChooser_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            if (VM.IsSourceLocal)
            {
                ExplorerMenu("OpenSourceInExplorer").ShowAt(SourceChooser, new FlyoutShowOptions { Position = e.GetPosition(SourceChooser) });
                e.Handled = true;
            }
        }

        private void TargetChooser_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            if (VM.IsTargetLocal)
            {
                ExplorerMenu("OpenTargetInExplorer").ShowAt(TargetChooser, new FlyoutShowOptions { Position = e.GetPosition(TargetChooser) });
                e.Handled = true;
            }
        }

        private MenuFlyout ExplorerMenu(string command)
        {
            var menu = new MenuFlyout();
            var item = new MenuFlyoutItem { Text = LocalizationManager.Instance["OpenInExplorerAction"], Icon = new FontIcon { Glyph = "\uEC50" } };
            item.Click += (_, _) => Commands.Run(VM, command);
            menu.Items.Add(item);
            return menu;
        }

        // ---------- the modes ----------

        private readonly List<(SyncTypeOption Option, RadioButton Button, Border Card)> _modes = new();

        /// <summary>The cards, one per mode, made once the modes are known.</summary>
        private void BuildModes()
        {
            ModeGrid.Children.Clear();
            ModeGrid.ColumnDefinitions.Clear();
            _modes.Clear();

            var options = VM.AvailableSyncModes?.ToList() ?? new List<SyncTypeOption>();
            for (var i = 0; i < options.Count; i++)
            {
                var option = options[i];
                ModeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var title = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] };
                var description = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                    Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                };
                var warningText = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] };
                var warningRow = new Grid { ColumnSpacing = 6 };
                warningRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                warningRow.ColumnDefinitions.Add(new ColumnDefinition());
                warningRow.Children.Add(new FontIcon
                {
                    Glyph = "\uE7BA",
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 0, 0),
                    Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCautionBrush"]
                });
                Grid.SetColumn(warningText, 1);
                warningRow.Children.Add(warningText);
                var warning = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 4, 0, 0),
                    Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCautionBackgroundBrush"],
                    Child = warningRow
                };

                void Fill()
                {
                    title.Text = option.DisplayName ?? string.Empty;
                    description.Text = option.Description ?? string.Empty;
                    warningText.Text = option.Warning ?? string.Empty;
                    warning.Visibility = option.HasWarning ? Visibility.Visible : Visibility.Collapsed;
                }

                Fill();
                option.PropertyChanged += (_, _) => DispatcherQueue.TryEnqueue(Fill);

                var words = new StackPanel { Spacing = 4 };
                words.Children.Add(title);
                words.Children.Add(description);
                words.Children.Add(warning);

                var button = new RadioButton
                {
                    GroupName = "SyncMode",
                    Content = words,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsChecked = ReferenceEquals(option, VM.SelectedSyncMode),
                    IsEnabled = VM.IsIdle
                };
                AutomationProperties.SetName(button, option.DisplayName ?? string.Empty);
                button.Checked += (_, _) =>
                {
                    if (!_syncing && !ReferenceEquals(VM.SelectedSyncMode, option))
                    {
                        VM.SelectedSyncMode = option;
                    }

                    ShowMode();
                };

                var card = new Border
                {
                    Style = (Style)Application.Current.Resources["CardStyle"],
                    Padding = new Thickness(14, 10, 12, 12),
                    Child = button
                };
                card.Tapped += (_, _) =>
                {
                    if (button.IsEnabled)
                    {
                        button.IsChecked = true;
                    }
                };

                Grid.SetColumn(card, i);
                ModeGrid.Children.Add(card);
                _modes.Add((option, button, card));
            }

            ShowMode();
        }

        /// <summary>The chosen card ticked and outlined in the accent colour, the others plain.</summary>
        private void ShowMode()
        {
            _syncing = true;
            try
            {
                foreach (var (option, button, card) in _modes)
                {
                    var chosen = ReferenceEquals(option, VM.SelectedSyncMode);
                    if (button.IsChecked != chosen)
                    {
                        button.IsChecked = chosen;
                    }

                    card.BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[
                        chosen ? "AccentFillColorDefaultBrush" : "CardStrokeColorDefaultBrush"];
                    card.BorderThickness = new Thickness(chosen ? 2 : 1);
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        private void ShowModesEnabled()
        {
            foreach (var (_, button, _) in _modes)
            {
                button.IsEnabled = VM.IsIdle;
            }
        }

        // ---------- the speed of a running sync ----------

        private void ShowSpeed()
        {
            if (!ReferenceEquals(SpeedBox.SelectedItem, VM.SelectedSpeed))
            {
                _syncing = true;
                SpeedBox.SelectedItem = VM.SelectedSpeed;
                _syncing = false;
            }
        }

        private void SpeedBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_syncing && SpeedBox.SelectedItem is MainViewModel.SpeedChoice speed && !ReferenceEquals(speed, VM.SelectedSpeed))
            {
                VM.SelectedSpeed = speed;
            }
        }

        // ---------- the warning about schedules behind ----------

        private void Overdue_CloseButtonClick(InfoBar sender, object args) => Commands.Run(VM, "DismissOverdue");

        // ---------- saved jobs ----------

        private static SavedJob? JobOf(object sender) => (sender as FrameworkElement)?.Tag as SavedJob;

        private void LoadJob_Click(object sender, RoutedEventArgs e)
        {
            if (JobOf(sender) is { } job)
            {
                Commands.Run(VM, "LoadJob", job);
            }
        }

        private void RunJob_Click(object sender, RoutedEventArgs e)
        {
            if (JobOf(sender) is { } job)
            {
                Commands.Run(VM, "RunJob", job);
            }
        }

        /// <summary>A job's "…" button opens its menu on an ordinary click.</summary>
        private void JobMenu_Click(object sender, RoutedEventArgs e)
        {
            if (JobOf(sender) is not { } job || sender is not FrameworkElement button)
            {
                return;
            }

            var text = LocalizationManager.Instance;
            var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };

            MenuFlyoutItem Item(string key, string glyph, string command)
            {
                var item = new MenuFlyoutItem { Text = text[key], Icon = new FontIcon { Glyph = glyph } };
                item.Click += (_, _) => Commands.Run(VM, command, job);
                menu.Items.Add(item);
                return item;
            }

            Item("JobOptionsMenu", "\uE713", "OpenJobOptions").FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;

            var watch = new ToggleMenuFlyoutItem { Text = text["JobWatchMenu"], IsChecked = job.WatchForChanges };
            watch.Click += (_, _) => Commands.Run(VM, "ToggleWatchJob", job);
            menu.Items.Add(watch);

            Item("JobCheckMenu", "\uE9D5", "ScheduleJobCheck").IsEnabled = job.CanBeChecked;
            Item("RenameJobMenu", "\uE8AC", "RenameJob");
            menu.Items.Add(new MenuFlyoutSeparator());

            var delete = Item("DeleteJobMenu", "\uE74D", "DeleteJob");
            if (Application.Current.Resources.TryGetValue("SystemFillColorCriticalBrush", out var critical) &&
                critical is Microsoft.UI.Xaml.Media.Brush brush)
            {
                delete.Foreground = brush;
            }

            menu.ShowAt(button);
        }
    }
}
