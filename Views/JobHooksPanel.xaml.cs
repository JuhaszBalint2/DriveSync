using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;

namespace DriveSync.WPF.Views
{
    /// <summary>The form for a run's <see cref="JobHooks"/>, in a schedule and in a saved job's options.</summary>
    public partial class JobHooksPanel : UserControl
    {
        private static readonly int[] WaitChoices = { 0, 30, 60, 120, 180, 300, 600 };

        public JobHooksPanel()
        {
            InitializeComponent();

            var text = LocalizationManager.Instance;
            foreach (var seconds in WaitChoices)
            {
                HookWaitCombo.Items.Add(new ComboBoxItem
                {
                    Tag = seconds,
                    Content = seconds == 0
                        ? text["HookWaitNone"]
                        : seconds < 120
                            ? string.Format(text["HookWaitSeconds"], seconds)
                            : string.Format(text["HookWaitMinutes"], seconds / 60)
                });
            }

            foreach (var power in JobHooks.PowerChoices)
            {
                HookPowerCombo.Items.Add(new ComboBoxItem
                {
                    Tag = power,
                    Content = text[power.Length == 0 ? "HookPowerNothing" : "HookPowerChoice_" + power]
                });
            }

            Load(new JobHooks());
        }

        public void Load(JobHooks hooks)
        {
            hooks = (hooks ?? new JobHooks()).Cleaned();

            HookMacBox.Text = hooks.WakeMac;
            HookHostBox.Text = hooks.WakeHost;

            // The nearest choice at or above what is stored, so nothing is shortened.
            var wait = HookWaitCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => (int)i.Tag >= hooks.WakeWaitSeconds)
                ?? HookWaitCombo.Items.OfType<ComboBoxItem>().Last();
            HookWaitCombo.SelectedItem = wait;

            HookBeforeBox.Text = hooks.BeforeCommand;
            HookStopCheck.IsChecked = hooks.StopIfBeforeFails;
            HookAfterBox.Text = hooks.AfterCommand;
            HookAfterOnlySuccessCheck.IsChecked = hooks.AfterOnlyOnSuccess;
            HookPowerCombo.SelectedItem = HookPowerCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => (string)i.Tag == hooks.AfterPower) ?? HookPowerCombo.Items[0];
        }

        public JobHooks Read() => new JobHooks
        {
            WakeMac = HookMacBox.Text?.Trim() ?? string.Empty,
            WakeHost = HookHostBox.Text?.Trim() ?? string.Empty,
            WakeWaitSeconds = (HookWaitCombo.SelectedItem as ComboBoxItem)?.Tag is int seconds ? seconds : 60,
            BeforeCommand = HookBeforeBox.Text?.Trim() ?? string.Empty,
            StopIfBeforeFails = HookStopCheck.IsChecked == true,
            AfterCommand = HookAfterBox.Text?.Trim() ?? string.Empty,
            AfterOnlyOnSuccess = HookAfterOnlySuccessCheck.IsChecked == true,
            AfterPower = (HookPowerCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty
        }.Cleaned();

        /// <summary>What is wrong with what was typed, or null when it can be saved.</summary>
        public string? Problem()
        {
            var hooks = Read();
            if (hooks.WakeMac.Length > 0 && JobHooks.ParseMac(hooks.WakeMac) == null)
            {
                return string.Format(LocalizationManager.Instance["HookWakeBadMac"], hooks.WakeMac);
            }

            return null;
        }

        private async void WakeNow_Click(object sender, RoutedEventArgs e)
        {
            var mac = JobHooks.ParseMac(HookMacBox.Text);
            if (mac == null)
            {
                WakeResult.Text = string.Format(LocalizationManager.Instance["HookWakeBadMac"], HookMacBox.Text?.Trim());
                return;
            }

            var button = (Button)sender;
            button.IsEnabled = false;
            WakeResult.Text = LocalizationManager.Instance["HookWakeSending"];

            try
            {
                // Waits for an answer only when there is an address to ask, and then at most a minute.
                var wait = string.IsNullOrWhiteSpace(HookHostBox.Text) ? 0 : 60;
                WakeResult.Text = await JobHookRunner.WakeAsync(mac, HookHostBox.Text ?? string.Empty, wait, CancellationToken.None);
            }
            catch (Exception ex)
            {
                WakeResult.Text = ex.Message;
            }
            finally
            {
                button.IsEnabled = true;
            }
        }
    }
}
