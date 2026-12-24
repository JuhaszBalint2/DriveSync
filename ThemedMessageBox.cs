using System;
using System.Globalization;
using System.Linq;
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

            // Drawn as shapes rather than painted into a small bitmap and stretched, so it is
            // sharp at any size and on any screen, and coloured from the theme in force.
            var iconControl = CreateIcon(icon);
            if (iconControl != null)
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

            // Kept in front of the window it is about. WPF does not do that by itself: a dialog
            // given no owner is a window of its own, so going back to the application, whose
            // windows are locked while it is open, could leave it behind them, and the
            // application then seemed to have stopped answering.
            var owner = WindowToStayInFrontOf(messageWindow);
            if (owner != null)
            {
                messageWindow.Owner = owner;
                messageWindow.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            messageWindow.ShowDialog();

            return result;
        }

        /// <summary>
        /// The application's window in front, or else its main window: only one that is on
        /// screen, since a window owned by one put away beside the clock or minimised would be
        /// hidden with it. Null when there is none, and the message then opens on its own.
        /// </summary>
        private static Window? WindowToStayInFrontOf(Window message)
        {
            try
            {
                var application = Application.Current;
                if (application == null || !application.Dispatcher.CheckAccess())
                {
                    return null;
                }

                static bool OnScreen(Window window) =>
                    window.IsLoaded && window.IsVisible && window.WindowState != WindowState.Minimized;

                foreach (var window in application.Windows.OfType<Window>())
                {
                    if (!ReferenceEquals(window, message) && window.IsActive && OnScreen(window))
                    {
                        return window;
                    }
                }

                var main = application.MainWindow;
                return main != null && !ReferenceEquals(main, message) && OnScreen(main) ? main : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// The mark beside the message: a round badge in the colour that goes with the kind of
        /// message, a soft halo around it, and a glyph drawn in whichever of dark or light
        /// reads best on that colour.
        ///
        /// The old marks were 32 pixel bitmaps shown at 48, so they were soft, and the
        /// information one was outlined past the edge of its own bitmap, which left light
        /// corners on a dark window. The error mark was a white cross with nothing behind it,
        /// invisible on a light window, and a question showed no mark at all.
        /// </summary>
        private static FrameworkElement? CreateIcon(MessageBoxImage icon)
        {
            Brush fill;
            Brush glyph;
            UIElement[] shapes;

            switch (icon)
            {
                case MessageBoxImage.Information:
                    fill = Resource<Brush>("AccentBrush", new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)));
                    glyph = Resource<Brush>("AccentOnBrush", Contrasting(fill));
                    shapes = new UIElement[]
                    {
                        Dot(12, 7.2, glyph),
                        Stroke(12, 11, 12, 17.2, glyph)
                    };
                    break;

                case MessageBoxImage.Question:
                    fill = Resource<Brush>("AccentBrush", new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)));
                    glyph = Resource<Brush>("AccentOnBrush", Contrasting(fill));
                    shapes = new UIElement[]
                    {
                        new Path
                        {
                            Data = Geometry.Parse("M 8.9,9.2 A 3.1,3.1 0 1 1 13.9,11.6 C 12.7,12.4 12,13 12,14.4"),
                            Stroke = glyph,
                            StrokeThickness = 2.6,
                            StrokeStartLineCap = PenLineCap.Round,
                            StrokeEndLineCap = PenLineCap.Round,
                            StrokeLineJoin = PenLineJoin.Round
                        },
                        Dot(12, 17.6, glyph)
                    };
                    break;

                case MessageBoxImage.Warning:
                    fill = Resource<Brush>("WarningBrush", new SolidColorBrush(Color.FromRgb(0xF2, 0xB0, 0x1E)));
                    glyph = Contrasting(fill);
                    shapes = new UIElement[]
                    {
                        Stroke(12, 6.6, 12, 12.8, glyph),
                        Dot(12, 17.2, glyph)
                    };
                    break;

                case MessageBoxImage.Error:
                    fill = Resource<Brush>("ErrorBrush", new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)));
                    glyph = Contrasting(fill);
                    shapes = new UIElement[]
                    {
                        Stroke(8.2, 8.2, 15.8, 15.8, glyph),
                        Stroke(15.8, 8.2, 8.2, 15.8, glyph)
                    };
                    break;

                default:
                    return null;
            }

            var badge = new Grid
            {
                Width = 52,
                Height = 52,
                Margin = new Thickness(0, 0, 16, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };

            badge.Children.Add(new Ellipse { Width = 52, Height = 52, Fill = fill, Opacity = 0.16 });
            badge.Children.Add(new Ellipse { Width = 38, Height = 38, Fill = fill });

            var canvas = new Canvas { Width = 24, Height = 24 };
            foreach (var shape in shapes)
            {
                canvas.Children.Add(shape);
            }

            badge.Children.Add(new Viewbox
            {
                Width = 26,
                Height = 26,
                Child = canvas,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });

            return badge;
        }

        private static Line Stroke(double x1, double y1, double x2, double y2, Brush brush) => new Line
        {
            X1 = x1,
            Y1 = y1,
            X2 = x2,
            Y2 = y2,
            Stroke = brush,
            StrokeThickness = 2.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };

        private static Ellipse Dot(double centreX, double centreY, Brush brush)
        {
            const double size = 3.3;
            var dot = new Ellipse { Width = size, Height = size, Fill = brush };
            Canvas.SetLeft(dot, centreX - size / 2);
            Canvas.SetTop(dot, centreY - size / 2);
            return dot;
        }

        /// <summary>Near black on a light colour, white on a dark one.</summary>
        private static Brush Contrasting(Brush background)
        {
            if (background is SolidColorBrush solid)
            {
                var c = solid.Color;
                var luminance = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
                if (luminance > 0.6)
                {
                    return new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C));
                }
            }

            return Brushes.White;
        }
    }
}