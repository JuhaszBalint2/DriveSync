// Ported from the WPF app's DirectoryBrowserViewModel.Tools.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using CommunityToolkit.Mvvm.Input;
using DriveSync.Infrastructure.Services;
using DriveSync.WPF.Localization;
using DriveSync.WPF.Services;
using DriveSync.WinUI.Views;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.ViewModels
{
    /// <summary>
    /// The folder tools: a checksum list to tell later whether anything changed, an archive, a list
    /// of files for a spreadsheet, and unpacking an archive. What they write is always new: a file
    /// on this computer under a name not taken, or a new folder beside an archive. Nothing is
    /// removed or replaced.
    /// </summary>
    public partial class DirectoryBrowserViewModel
    {
        /// <summary>
        /// rclone's tools work on every location rclone reaches; an rsync server is reached by rsync
        /// alone, so they are not offered there.
        /// </summary>
        public bool HasFolderTools => !RsyncServers.IsServerName(_remoteName);

        /// <summary>One archive file is highlighted, of a kind rclone can unpack.</summary>
        public bool CanUnpack =>
            HasFolderTools &&
            ActedOn.Count == 1 &&
            !ActedOn[0].IsDir &&
            RcloneService.ArchiveEnding(ActedOn[0].Name) != null;

        /// <summary>The folder a tool works on: the one highlighted, or else the one on screen.</summary>
        private (string Path, string Name) ToolFolder()
        {
            var chosen = ActedOn.Count == 1 && ActedOn[0].IsDir ? ActedOn[0] : null;
            return chosen != null ? (chosen.FullPath, chosen.Name) : (CurrentPath ?? string.Empty, HereName);
        }

        /// <summary>A file name made from a folder's name, without what Windows does not allow in one.</summary>
        private static string FileNameFrom(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
            return cleaned.Length == 0 ? "DriveSync" : cleaned;
        }

        /// <summary>
        /// Asks where on this computer to save a new file. A name already taken is refused rather
        /// than replaced: these tools never write over anything.
        /// </summary>
        private async Task<string?> AskForNewFileAsync(string title, string suggested, string filter)
        {
            var dialog = new SaveFileDialog
            {
                Title = title,
                FileName = suggested,
                Filter = filter,
                OverwritePrompt = false
            };

            if (await dialog.ShowDialogAsync() != true)
            {
                return null;
            }

            if (File.Exists(dialog.FileName) || Directory.Exists(dialog.FileName))
            {
                await ThemedMessageBox.ShowAsync(
                    string.Format(LocalizationManager.Instance["ToolFileExists"], dialog.FileName),
                    title,
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return null;
            }

            return dialog.FileName;
        }

        /// <summary>One "Changes …" folder of a copy kept as dated folders is highlighted.</summary>
        public bool CanAssembleDated =>
            HasFolderTools &&
            ActedOn.Count == 1 &&
            ActedOn[0].IsDir &&
            RcloneIncremental.StampOf(ActedOn[0].Name, RcloneIncremental.ChangesPrefix) != null;

        /// <summary>
        /// Puts the moment of the highlighted changes folder back together in a new folder beside it,
        /// from it and the full copy it was compared with. Neither is touched.
        /// </summary>
        [RelayCommand]
        private async Task AssembleDated()
        {
            if (!CanAssembleDated)
            {
                return;
            }

            var chosen = ActedOn[0];
            var parent = CurrentPath ?? string.Empty;

            if (await ThemedMessageBox.ShowAsync(
                    string.Format(LocalizationManager.Instance["DatedAssembleQuestion"], chosen.Name),
                    LocalizationManager.Instance["DatedAssembleAction"],
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Information) != MessageBoxResult.OK)
            {
                return;
            }

            string? made = null;
            if (await RunTool(
                    string.Format(LocalizationManager.Instance["DatedAssembling"], chosen.Name),
                    async () =>
                    {
                        made = await _rcloneService.AssembleDatedCopy(_remoteName, parent, chosen.Name, CancellationToken.None);
                        return string.Format(LocalizationManager.Instance["DatedAssembled"], made);
                    }))
            {
                var said = StatusText;
                await LoadAsync(CurrentPath);
                StatusText = said;
            }
        }

        /// <summary>What takes up space in the folder highlighted, or the one on screen, folder by folder.</summary>
        [RelayCommand]
        private void ShowSpace()
        {
            var (path, _) = ToolFolder();
            new SpaceWindow(_rcloneService, _remoteName, path)
            {
                Owner = Ui.Front
            }.ShowModeless();
        }

        /// <summary>Runs a tool with the list marked busy, and says what came of it.</summary>
        private async Task<bool> RunTool(string working, Func<Task<string>> tool)
        {
            if (IsLoading)
            {
                return false;
            }

            IsLoading = true;
            ErrorMessage = null;
            StatusText = working;

            try
            {
                StatusText = await tool();
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "A folder tool failed on {Remote}", _remoteName);
                StatusText = string.Empty;
                ErrorMessage = ShortenError(ex.Message);
                return false;
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>
        /// The kinds of checksum this location keeps; none when that cannot be told, and then the
        /// files are read to work them out, which is asked about first.
        /// </summary>
        private async Task<IReadOnlyList<string>> HashKindsHere()
        {
            try
            {
                return await _rcloneService.GetHashKinds(_remoteName, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not tell which checksums {Remote} keeps", _remoteName);
                return Array.Empty<string>();
            }
        }

        /// <summary>
        /// Whether to read every file to work out its checksum, which takes as long as downloading
        /// it, where the location keeps none of this kind.
        /// </summary>
        private async Task<bool> AgreeToReadEverythingAsync(string kind, string folderName) =>
            await ThemedMessageBox.ShowAsync(
                string.Format(LocalizationManager.Instance["ChecksumReadsAll"], _remoteName, kind.ToUpperInvariant(), folderName),
                LocalizationManager.Instance["ChecksumTitle"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) == MessageBoxResult.Yes;

        /// <summary>
        /// Saves the checksum of every file in a folder to a file on this computer, so it can be told
        /// later whether any of them changed, was damaged or went missing.
        /// </summary>
        [RelayCommand]
        private async Task MakeChecksumList()
        {
            if (!HasFolderTools || IsLoading)
            {
                return;
            }

            var (path, name) = ToolFolder();
            var (kind, download) = RcloneService.ChooseHashKind(await HashKindsHere());

            if (download && !await AgreeToReadEverythingAsync(kind, name))
            {
                return;
            }

            var file = await AskForNewFileAsync(
                LocalizationManager.Instance["ChecksumSaveTitle"],
                FileNameFrom(name) + "." + kind,
                $"{kind.ToUpperInvariant()} (*.{kind})|*.{kind}|{LocalizationManager.Instance["AllFiles"]} (*.*)|*.*");

            if (file == null)
            {
                return;
            }

            await RunTool(
                string.Format(LocalizationManager.Instance["ChecksumMaking"], name),
                async () =>
                {
                    var count = await _rcloneService.WriteChecksumList(_remoteName, path, kind, download, file, CancellationToken.None);
                    return string.Format(LocalizationManager.Instance["ChecksumSaved"], count, Path.GetFileName(file));
                });
        }

        /// <summary>
        /// Compares a folder with a checksum list made earlier, here or by any program that writes
        /// them the way sha256sum does, and says what is no longer as it was. Changes nothing.
        /// </summary>
        [RelayCommand]
        private async Task CheckChecksumList()
        {
            if (!HasFolderTools || IsLoading)
            {
                return;
            }

            var (path, name) = ToolFolder();

            var dialog = new OpenFileDialog
            {
                Title = string.Format(LocalizationManager.Instance["ChecksumOpenTitle"], name),
                Filter = LocalizationManager.Instance["ChecksumLists"] + " (*.md5;*.sha1;*.sha256;*.sha512;*.txt)|" +
                         "*.md5;*.sha1;*.sha256;*.sha512;*.txt;" +
                         string.Join(";", RcloneService.KnownHashKinds.Select(k => "*." + k)) +
                         "|" + LocalizationManager.Instance["AllFiles"] + " (*.*)|*.*"
            };

            if (await dialog.ShowDialogAsync() != true)
            {
                return;
            }

            var listFile = dialog.FileName;
            string? kind;

            try
            {
                var first = File.ReadLines(listFile).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l) && !l.TrimStart().StartsWith("#", StringComparison.Ordinal));
                kind = first == null ? null : RcloneService.HashKindOfList(listFile, first);
            }
            catch (Exception ex)
            {
                ErrorMessage = ShortenError(ex.Message);
                return;
            }

            if (kind == null)
            {
                await ThemedMessageBox.ShowAsync(
                    string.Format(LocalizationManager.Instance["ChecksumNotAList"], Path.GetFileName(listFile)),
                    LocalizationManager.Instance["ChecksumTitle"],
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var kept = await HashKindsHere();
            var download = !kept.Contains(kind, StringComparer.OrdinalIgnoreCase);

            if (download && !await AgreeToReadEverythingAsync(kind, name))
            {
                return;
            }

            ChecksumReport? report = null;
            await RunTool(
                string.Format(LocalizationManager.Instance["ChecksumChecking"], name),
                async () =>
                {
                    report = await _rcloneService.CheckAgainstChecksumList(_remoteName, path, kind, listFile, download, CancellationToken.None);
                    return report.AllMatch
                        ? string.Format(LocalizationManager.Instance["ChecksumAllMatch"], report.Matching, name)
                        : string.Format(LocalizationManager.Instance["ChecksumSomeDiffer"], name);
                });

            if (report != null)
            {
                await ThemedMessageBox.ShowAsync(
                    DescribeReport(report, name),
                    LocalizationManager.Instance["ChecksumTitle"],
                    MessageBoxButton.OK,
                    report.AllMatch ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
        }

        /// <summary>What a check found, with the first few files of each kind named.</summary>
        internal static string DescribeReport(ChecksumReport report, string folderName)
        {
            if (report.AllMatch)
            {
                return string.Format(LocalizationManager.Instance["ChecksumAllMatch"], report.Matching, folderName);
            }

            const int shown = 10;
            var text = new StringBuilder(string.Format(LocalizationManager.Instance["ChecksumMatching"], report.Matching));

            void Group(string key, List<string> files)
            {
                if (files.Count == 0)
                {
                    return;
                }

                text.Append("\n\n").Append(string.Format(LocalizationManager.Instance[key], files.Count));
                foreach (var file in files.Take(shown))
                {
                    text.Append("\n  ").Append(file);
                }

                if (files.Count > shown)
                {
                    text.Append("\n  ").Append(string.Format(LocalizationManager.Instance["AndMoreItems"], files.Count - shown));
                }
            }

            Group("ChecksumChanged", report.Changed);
            Group("ChecksumGone", report.Gone);
            Group("ChecksumNotListed", report.NotListed);
            Group("ChecksumUnreadable", report.Unreadable);
            return text.ToString();
        }

        /// <summary>Packs a folder into a ZIP or tar.gz file on this computer.</summary>
        [RelayCommand]
        private async Task SaveAsArchive()
        {
            if (!HasFolderTools || IsLoading)
            {
                return;
            }

            var (path, name) = ToolFolder();

            var file = await AskForNewFileAsync(
                LocalizationManager.Instance["ArchiveSaveTitle"],
                FileNameFrom(name) + ".zip",
                "ZIP (*.zip)|*.zip|tar.gz (*.tar.gz)|*.tar.gz");

            if (file == null)
            {
                return;
            }

            // A name the dialog left without an ending rclone knows becomes a ZIP.
            if (RcloneService.ArchiveEnding(Path.GetFileName(file)) == null)
            {
                file += ".zip";
                if (File.Exists(file) || Directory.Exists(file))
                {
                    ErrorMessage = string.Format(LocalizationManager.Instance["ToolFileExists"], file);
                    return;
                }
            }

            await RunTool(
                string.Format(LocalizationManager.Instance["ArchiveMaking"], name),
                async () =>
                {
                    await _rcloneService.CreateArchive(_remoteName, path, file, CancellationToken.None);
                    return string.Format(LocalizationManager.Instance["ArchiveSaved"], name, Path.GetFileName(file));
                });
        }

        /// <summary>Unpacks the highlighted archive into a new folder beside it.</summary>
        [RelayCommand]
        private async Task UnpackArchive()
        {
            if (!CanUnpack || IsLoading)
            {
                return;
            }

            var item = ActedOn[0];
            var done = await RunTool(
                string.Format(LocalizationManager.Instance["ArchiveUnpacking"], item.Name),
                async () =>
                {
                    var folder = await _rcloneService.ExtractArchive(_remoteName, item.FullPath, CancellationToken.None);
                    return string.Format(LocalizationManager.Instance["ArchiveUnpacked"], item.Name, folder);
                });

            if (done)
            {
                // Read again for the new folder; the reading clears the message, so it is kept.
                var said = StatusText;
                await LoadAsync(CurrentPath);
                StatusText = said;
            }
        }

        /// <summary>Saves a list of every file in a folder, with sizes and dates, as a CSV file for a spreadsheet.</summary>
        [RelayCommand]
        private async Task ExportFileList()
        {
            if (!HasFolderTools || IsLoading)
            {
                return;
            }

            var (path, name) = ToolFolder();

            var file = await AskForNewFileAsync(
                LocalizationManager.Instance["FileListSaveTitle"],
                FileNameFrom(name) + ".csv",
                "CSV (*.csv)|*.csv");

            if (file == null)
            {
                return;
            }

            await RunTool(
                string.Format(LocalizationManager.Instance["FileListMaking"], name),
                async () =>
                {
                    var count = await _rcloneService.ExportFileList(_remoteName, path, file, CancellationToken.None);
                    return string.Format(LocalizationManager.Instance["FileListSaved"], count, Path.GetFileName(file));
                });
        }
    }
}
