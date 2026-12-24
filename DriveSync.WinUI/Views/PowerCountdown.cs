// Ported from the WPF app's PowerCountdown.cs: the same minute, the same way out.
using DriveSync.WPF.Localization;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DriveSync.WinUI.Views
{
    /// <summary>
    /// A minute's warning before the computer is put to sleep or shut down after a job: in front
    /// of everything, with one button that stops it. Closed any other way, that is a no too.
    /// </summary>
    public static class PowerCountdown
    {
        internal const int Seconds = 60;

        public static Task<bool> AskAsync(Window? owner, string what, string jobName)
        {
            var text = LocalizationManager.Instance;
            var done = new TaskCompletionSource<bool>();
            var left = Seconds;

            var message = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) };
            var stop = new Button
            {
                Content = text["HookPowerCancel"],
                MinWidth = 140,
                HorizontalAlignment = HorizontalAlignment.Right,
                Style = (Style)Application.Current.Resources["AccentButtonStyle"]
            };
            var panel = new StackPanel { Padding = new Thickness(24) };
            panel.Children.Add(message);
            panel.Children.Add(stop);

            var window = new ModalWindow { Title = jobName, Content = panel, Owner = owner };
            window.SizeTo(460, 230);
            if (window.AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.IsAlwaysOnTop = true;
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

            window.Closed += (_, _) =>
            {
                timer.Stop();
                done.TrySetResult(false);
            };

            timer.Start();
            _ = window.ShowDialogAsync();
            return done.Task;
        }
    }
}
