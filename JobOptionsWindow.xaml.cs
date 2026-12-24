using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;

namespace DriveSync.WPF.Views
{
    /// <summary>
    /// A saved job's options: running by itself when a drive is plugged in, what happens before
    /// and after each run, and running it from a shortcut or another program. Nothing changes
    /// until Save.
    /// </summary>
    public partial class JobOptionsWindow : ModernWindowBase
    {
        private readonly SavedJob _job;

        public JobOptionsWindow(SavedJob job, IReadOnlyDictionary<string, string> localRoots)
        {
            InitializeComponent();
            _job = job;

            var text = LocalizationManager.Instance;
            Title = string.Format(text["JobOptionsTitle"], job.Name);
            TitleText.Text = Title;
            RouteText.Text = job.Route;

            // The drives the job's two places are on, and the one it is tied to even when that is
            // not plugged in now.
            string? Root(string remote) => localRoots.TryGetValue(remote, out var root) ? root : null;
            var drives = DriveArrival.DrivesOf(new[] { Root(job.SourceRemote), Root(job.TargetRemote) });

            DriveCombo.Items.Add(new ComboBoxItem { Content = text["JobDriveNever"], Tag = string.Empty });
            foreach (var drive in drives)
            {
                DriveCombo.Items.Add(new ComboBoxItem
                {
                    Content = string.Format(text["JobDriveWhen"], drive.Display),
                    Tag = drive.Serial,
                    DataContext = drive
                });
            }

            if (!string.IsNullOrEmpty(job.RunOnDriveSerial) &&
                !drives.Any(d => string.Equals(d.Serial, job.RunOnDriveSerial, StringComparison.OrdinalIgnoreCase)))
            {
                DriveCombo.Items.Add(new ComboBoxItem
                {
                    Content = string.Format(text["JobDriveWhenAbsent"], job.RunOnDriveLabel),
                    Tag = job.RunOnDriveSerial
                });
            }

            DriveCombo.SelectedItem = DriveCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals((string)i.Tag, job.RunOnDriveSerial ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                ?? DriveCombo.Items[0];

            DriveHint.Text = DriveCombo.Items.Count > 1 ? text["JobDriveHint"] : text["JobDriveNone"];
            DriveCombo.IsEnabled = DriveCombo.Items.Count > 1;

            HooksPanel.Load(job.Hooks ?? new JobHooks());

            // By name, which reads well; by its id when the name has a quote mark, which would end
            // the argument early.
            var named = job.Name.Contains('"') ? job.Id : job.Name;
            CommandLineBox.Text = "\"" + ScheduledRun.CurrentExecutable + "\" " + JobCommandLine.Argument + " \"" + named + "\"";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var problem = HooksPanel.Problem();
            if (problem != null)
            {
                ThemedMessageBox.Show(problem, Title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (DriveCombo.SelectedItem is ComboBoxItem chosen)
            {
                var serial = (string)chosen.Tag;
                if (!string.Equals(serial, _job.RunOnDriveSerial ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    _job.RunOnDriveLabel = chosen.DataContext is DriveIdentity drive ? drive.Display : _job.RunOnDriveLabel;
                }

                _job.RunOnDriveSerial = serial;
                if (serial.Length == 0)
                {
                    _job.RunOnDriveLabel = string.Empty;
                }
            }

            _job.Hooks = HooksPanel.Read();
            DialogResult = true;
        }

        private void Shortcut_Click(object sender, RoutedEventArgs e)
        {
            var text = LocalizationManager.Instance;
            try
            {
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var made = JobCommandLine.CreateShortcut(_job, desktop, ScheduledRun.CurrentExecutable);
                ShortcutResult.Text = string.Format(text["JobShortcutMade"], made);
            }
            catch (IOException ex) when (ex.Message.StartsWith("ShortcutExists:", StringComparison.Ordinal))
            {
                ShortcutResult.Text = string.Format(text["JobShortcutExists"], ex.Message.Substring("ShortcutExists:".Length));
            }
            catch (Exception ex)
            {
                ShortcutResult.Text = string.Format(text["JobShortcutFailed"], ex.Message);
            }
        }

        private void CopyCommand_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(CommandLineBox.Text);
                ShortcutResult.Text = LocalizationManager.Instance["JobCommandCopied"];
            }
            catch (Exception ex)
            {
                ShortcutResult.Text = ex.Message;
            }
        }
    }
}
