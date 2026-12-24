using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DriveSync.WPF.Localization;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// A minute's notice before the computer is put to sleep or shut down after a job, with a
    /// button that stops it. Goes ahead when nobody answers: that is what was asked for.
    /// </summary>
    public static class PowerCountdown
    {
        internal const int Seconds = 60;

        /// <summary>True to go ahead, false when it was stopped.</summary>
        public static Task<bool> AskAsync(Window? owner, string what, string jobName)
        {
            var text = LocalizationManager.Instance;
            var done = new TaskCompletionSource<bool>();
            var left = Seconds;

            var message = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 16)
            };
            message.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

            var stop = new Button
            {
                Content = text["HookPowerCancel"],
                MinWidth = 120,
                Padding = new Thickness(14, 8, 14, 8),
                HorizontalAlignment = HorizontalAlignment.Right,
                IsCancel = true,
                IsDefault = true
            };
            stop.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryActionStyle");

            var panel = new StackPanel { Margin = new Thickness(22) };
            panel.Children.Add(message);
            panel.Children.Add(stop);

            var window = new Window
            {
                Title = jobName,
                Content = panel,
                Width = 440,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Topmost = true,
                ShowInTaskbar = true
            };
            window.SetResourceReference(Control.BackgroundProperty, "BackgroundBrush");

            if (owner != null)
            {
                window.Owner = owner;
            }

            void Refresh() => message.Text = string.Format(text["HookPowerCountdown"], what, left, jobName);
            Refresh();

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                left--;
                if (left <= 0)
                {
                    timer.Stop();
                    done.TrySetResult(true);
                    window.Close();
                    return;
                }

                Refresh();
            };

            stop.Click += (_, _) =>
            {
                timer.Stop();
                done.TrySetResult(false);
                window.Close();
            };

            // Closed some other way, with the title bar's cross: that is a no too.
            window.Closed += (_, _) =>
            {
                timer.Stop();
                done.TrySetResult(false);
            };

            timer.Start();
            window.Show();
            return done.Task;
        }
    }
}
