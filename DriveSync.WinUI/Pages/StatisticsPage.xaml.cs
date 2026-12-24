using DriveSync.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DriveSync.WinUI.Pages
{
    /// <summary>What DriveSync has done over a period.</summary>
    public sealed partial class StatisticsPage : Page
    {
        public OverviewViewModel Model => App.Overview;

        public StatisticsPage()
        {
            InitializeComponent();
            Model.ChartChanged += (_, _) => DrawChart();
            Loaded += async (_, _) => await Model.RefreshStatisticsAsync();
        }

        public static string OutcomeGlyph(bool failures) => failures ? Glyphs.Failed : Glyphs.Succeeded;

        public static Brush OutcomeBrush(bool failures) =>
            (Brush)Application.Current.Resources[failures ? "SystemFillColorCriticalBrush" : "SystemFillColorSuccessBrush"];

        private async void Range_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
        {
            if (sender.SelectedItem?.Tag is string tag && int.TryParse(tag, out var days) && days != Model.RangeDays)
            {
                Model.RangeDays = days;
                await Model.RefreshStatisticsAsync();
            }
        }

        /// <summary>
        /// One column per day, all from the same baseline: at most 24 pixels wide, rounded where the
        /// data ends and square at the base, in the accent. The whole height of each is what the
        /// pointer finds, and says the day and its figure.
        /// </summary>
        private void DrawChart()
        {
            Columns.Children.Clear();
            Columns.ColumnDefinitions.Clear();
            Labels.Children.Clear();
            Labels.ColumnDefinitions.Clear();

            var accent = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
            var index = 0;

            foreach (var bar in Model.Days)
            {
                Columns.ColumnDefinitions.Add(new ColumnDefinition());
                Labels.ColumnDefinitions.Add(new ColumnDefinition());

                var hit = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
                ToolTipService.SetToolTip(hit, bar.Tip);
                if (bar.Ratio > 0)
                {
                    hit.Children.Add(new Border
                    {
                        VerticalAlignment = VerticalAlignment.Bottom,
                        MaxWidth = 24,
                        Margin = new Thickness(1, 0, 1, 0),
                        CornerRadius = new CornerRadius(4, 4, 0, 0),
                        Background = accent,
                        Height = Math.Max(2, bar.Ratio * 180)
                    });
                }

                Grid.SetColumn(hit, index);
                Columns.Children.Add(hit);

                if (bar.Label.Length > 0)
                {
                    // Wider than its column, so centred on it and allowed past its edges.
                    var label = new TextBlock
                    {
                        Text = bar.Label,
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        HorizontalTextAlignment = TextAlignment.Center,
                        Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                        TextWrapping = TextWrapping.NoWrap
                    };
                    var holder = new Canvas { Width = 0, HorizontalAlignment = HorizontalAlignment.Center };
                    label.Width = 70;
                    Canvas.SetLeft(label, -35);
                    holder.Children.Add(label);
                    Grid.SetColumn(holder, index);
                    Labels.Children.Add(holder);
                }

                index++;
            }
        }
    }
}
