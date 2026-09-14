using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views
{
    public static class ThemedMessageBox
    {
        /// <summary>A resource from the running application, or a fallback if it is missing.</summary>
        private static T Resource<T>(string key, T fallback) where T : class =>
            Application.Current?.TryFindResource(key) as T ?? fallback;

        /// <summary>The word for a button, in the language the application is showing.</summary>
        private static string Word(string key) => LocalizationManager.Instance[key];

        /// <summary>
        /// Buttons take the application's own styles rather than colours of their own. They
        /// used to be painted here from hardcoded greys picked to match an older palette, so
        /// once the palette changed they matched nothing, and they were labelled in English
        /// whatever language the rest of the window was in.
        /// </summary>
        private static Button CreateButton(string content, Action clickAction, bool isPrimary = false, bool isCancel = false)
        {
            var button = new Button
            {
                Content = content,
                MinWidth = 96,
                Margin = new Thickness(8, 0, 0, 0),
                IsDefault = isPrimary,
                IsCancel = isCancel,
                Style = Resource<Style>(isPrimary ? "PrimaryActionStyle" : "QuietButtonStyle", null)
            };

            button.Click += (s, e) => clickAction();
            return button;
        }

        public static MessageBoxResult Show(string message, string caption, MessageBoxButton button = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.None)
        {
            var settings = AppSettings.Load();
            string effectiveTheme = settings.GetEffectiveTheme();

            var messageWindow = new Window
            {
                Width = 430,
                MinHeight = 170,
                // Grows with the message. At a fixed height a longer sentence, which is
                // usual once translated, was simply cut off.
                SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize
            };

            var mainBorder = new Border
            {
                Background = Resource<Brush>("SurfaceBrush", Brushes.White),
                BorderBrush = Resource<Brush>("BorderDefaultBrush", Brushes.Gray),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.Black,
                    Opacity = 0.3,
                    BlurRadius = 15,
                    ShadowDepth = 2
                }
            };

            var contentGrid = new Grid { Margin = new Thickness(20) };
            contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            contentGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength() });  // Using default constructor for Auto

            // Create a grid for the icon and message to be properly positioned
            var messageGrid = new Grid();
            messageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength() });  // Using default constructor for Auto
            messageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(messageGrid, 0);

            var iconControl = new Image
            {
                Width = 48,
                Height = 48,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 15, 0)  // Add more right margin for better spacing
            };

            switch (icon)
            {
                case MessageBoxImage.Warning:
                    iconControl.Source = CreateWarningIcon(effectiveTheme);
                    break;
                case MessageBoxImage.Error:
                    iconControl.Source = CreateErrorIcon(effectiveTheme);
                    break;
                case MessageBoxImage.Information:
                    iconControl.Source = CreateInfoIcon(effectiveTheme);
                    break;
                default:
                    iconControl.Visibility = Visibility.Collapsed;
                    break;
            }

            // Add icon to first column if it's visible
            if (icon != MessageBoxImage.None)
            {
                Grid.SetColumn(iconControl, 0);
                messageGrid.Children.Add(iconControl);
            }

            // The caption every caller passes was accepted and then dropped on the floor,
            // so these windows arrived with no heading at all. Shown now, with the message
            // in a normal weight underneath instead of the whole thing in bold.
            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            if (!string.IsNullOrWhiteSpace(caption))
            {
                textStack.Children.Add(new TextBlock
                {
                    Text = caption,
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 7),
                    Foreground = Resource<Brush>("TextPrimaryBrush", Brushes.Black)
                });
            }

            textStack.Children.Add(new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13.5,
                LineHeight = 19,
                Foreground = Resource<Brush>("TextPrimaryBrush", Brushes.Black)
            });

            Grid.SetColumn(textStack, icon != MessageBoxImage.None ? 1 : 0);
            messageGrid.Children.Add(textStack);

            // Add message grid to content grid
            contentGrid.Children.Add(messageGrid);

            var buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 20, 0, 0)
            };
            Grid.SetRow(buttonPanel, 1);

            MessageBoxResult result = MessageBoxResult.None;

            switch (button)
            {
                case MessageBoxButton.OK:
                    buttonPanel.Children.Add(CreateButton(Word("OK"), () =>
                    {
                        result = MessageBoxResult.OK;
                        messageWindow.Close();
                    }, isPrimary: true, isCancel: true));
                    break;
                case MessageBoxButton.OKCancel:
                    buttonPanel.Children.Add(CreateButton(Word("OK"), () =>
                    {
                        result = MessageBoxResult.OK;
                        messageWindow.Close();
                    }, isPrimary: true));
                    buttonPanel.Children.Add(CreateButton(Word("Cancel"), () =>
                    {
                        result = MessageBoxResult.Cancel;
                        messageWindow.Close();
                    }, isCancel: true));
                    break;
                case MessageBoxButton.YesNo:
                    buttonPanel.Children.Add(CreateButton(Word("Yes"), () =>
                    {
                        result = MessageBoxResult.Yes;
                        messageWindow.Close();
                    }, isPrimary: true));
                    buttonPanel.Children.Add(CreateButton(Word("No"), () =>
                    {
                        result = MessageBoxResult.No;
                        messageWindow.Close();
                    }, isCancel: true));
                    break;
                case MessageBoxButton.YesNoCancel:
                    buttonPanel.Children.Add(CreateButton(Word("Yes"), () =>
                    {
                        result = MessageBoxResult.Yes;
                        messageWindow.Close();
                    }, isPrimary: true));
                    buttonPanel.Children.Add(CreateButton(Word("No"), () =>
                    {
                        result = MessageBoxResult.No;
                        messageWindow.Close();
                    }));
                    buttonPanel.Children.Add(CreateButton(Word("Cancel"), () =>
                    {
                        result = MessageBoxResult.Cancel;
                        messageWindow.Close();
                    }, isCancel: true));
                    break;
            }

            contentGrid.Children.Add(buttonPanel);
            mainBorder.Child = contentGrid;
            messageWindow.Content = mainBorder;

            messageWindow.ShowDialog();

            return result;
        }

        private static BitmapSource CreateWarningIcon(string theme)
        {
            DrawingVisual drawingVisual = new DrawingVisual();
            using (DrawingContext drawingContext = drawingVisual.RenderOpen())
            {
                PathGeometry triangleGeometry = new PathGeometry();
                PathFigure pathFigure = new PathFigure
                {
                    StartPoint = new Point(16, 0),
                    IsClosed = true
                };

                pathFigure.Segments.Add(new LineSegment(new Point(32, 28), true));
                pathFigure.Segments.Add(new LineSegment(new Point(0, 28), true));

                triangleGeometry.Figures.Add(pathFigure);

                SolidColorBrush fillBrush = new SolidColorBrush(Color.FromRgb(255, 204, 0));

                drawingContext.DrawGeometry(fillBrush, new Pen(Brushes.Black, 2), triangleGeometry);

                FormattedText exclamationText = new FormattedText(
                    "!",
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    24,
                    Brushes.Black
                );

                Point textPosition = new Point(
                    (32 - exclamationText.Width) / 2,
                    (28 - exclamationText.Height) / 2 - 2
                );

                drawingContext.DrawText(exclamationText, textPosition);
            }

            RenderTargetBitmap bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(drawingVisual);
            return bitmap;
        }

        private static BitmapSource CreateErrorIcon(string theme)
        {
            DrawingVisual drawingVisual = new DrawingVisual();
            using (DrawingContext drawingContext = drawingVisual.RenderOpen())
            {
                Pen pen = new Pen(Brushes.White, 3);
                SolidColorBrush fillBrush = new SolidColorBrush(Color.FromRgb(232, 17, 35));

                drawingContext.DrawLine(pen, new Point(0, 0), new Point(32, 32));
                drawingContext.DrawLine(pen, new Point(32, 0), new Point(0, 32));
            }

            RenderTargetBitmap bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(drawingVisual);
            return bitmap;
        }

        private static BitmapSource CreateInfoIcon(string theme)
        {
            DrawingVisual drawingVisual = new DrawingVisual();
            using (DrawingContext drawingContext = drawingVisual.RenderOpen())
            {
                Pen pen = new Pen(Brushes.White, 2);
                SolidColorBrush fillBrush = new SolidColorBrush(Color.FromRgb(0, 120, 212));

                drawingContext.DrawEllipse(fillBrush, pen, new Point(16, 16), 16, 16);

                FormattedText text = new FormattedText(
                    "i",
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface("Arial"),
                    20,
                    Brushes.White
                );
                drawingContext.DrawText(text, new Point(12, 4));
            }

            RenderTargetBitmap bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(drawingVisual);
            return bitmap;
        }
    }
}