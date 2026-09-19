using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Windows.Data;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Diagnostics;

namespace DriveSync.WPF.Localization
{
    public enum AppLanguage
    {
        English,
        Hungarian
    }

    public class LocalizationSettings
    {
        public AppLanguage Language { get; set; } = AppLanguage.English;
    }

    public class LocalizationManager : INotifyPropertyChanged
    {
        private static LocalizationManager instance;
        private Dictionary<string, string> englishTranslations;
        private Dictionary<string, string> hungarianTranslations;
        private AppLanguage currentLanguage = AppLanguage.English;
        private readonly string settingsPath;

        public static LocalizationManager Instance
        {
            get
            {
                instance ??= new LocalizationManager();
                return instance;
            }
        }

        // In LocalizationManager.cs
        public AppLanguage CurrentLanguage
        {
            get => currentLanguage;
            set
            {
                if (currentLanguage != value)
                {
                    currentLanguage = value;

                    // Add detailed logging
                    Console.WriteLine($"Language changed to: {currentLanguage}");
                    Debug.WriteLine($"Language changed to: {currentLanguage}");

                    SaveSettings();
                    OnPropertyChanged(string.Empty); // Notify all bindings
                }
            }
        }

        private LocalizationManager()
        {
            settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "localization.json");
            LoadSettings();
            InitializeTranslations();
        }

        private void LoadSettings()
        {
            try
            {
                if (File.Exists(settingsPath))
                {
                    var json = File.ReadAllText(settingsPath);
                    var settings = JsonSerializer.Deserialize<LocalizationSettings>(json);
                    currentLanguage = settings.Language;
                }
            }
            catch
            {
                currentLanguage = AppLanguage.English;
            }
        }

        private void SaveSettings()
        {
            try
            {
                var settings = new LocalizationSettings { Language = currentLanguage };
                var json = JsonSerializer.Serialize(settings);
                File.WriteAllText(settingsPath, json);
            }
            catch
            {
                // Log error if needed
            }
        }

        private void SafeAddTranslation(Dictionary<string, string> translations, string key, string value)
        {
            if (!translations.ContainsKey(key))
            {
                translations[key] = value;
            }
        }

        private void InitializeTranslations()
        {
            englishTranslations = new Dictionary<string, string>();
            hungarianTranslations = new Dictionary<string, string>();

            AddEnglishTranslations();
            AddHungarianTranslations();
        }

        private void AddEnglishTranslations()
        {
            // Global and Common Elements
            SafeAddTranslation(englishTranslations, "ApplicationTitle", "DriveSync");
            SafeAddTranslation(englishTranslations, "Settings", "Settings");
            SafeAddTranslation(englishTranslations, "Schedule", "Schedule");
            SafeAddTranslation(englishTranslations, "Browse", "Browse...");
            SafeAddTranslation(englishTranslations, "Cancel", "Cancel");
            SafeAddTranslation(englishTranslations, "Save", "Save");
            SafeAddTranslation(englishTranslations, "CreateTask", "Create Task");


            // Main Window
            SafeAddTranslation(englishTranslations, "SyncConfiguration", "Sync Configuration");
            SafeAddTranslation(englishTranslations, "Source", "Source");
            SafeAddTranslation(englishTranslations, "Target", "Target");
            SafeAddTranslation(englishTranslations, "SyncMode", "Sync Mode");
            SafeAddTranslation(englishTranslations, "SyncNow", "Sync Now");
            SafeAddTranslation(englishTranslations, "SyncHistory", "Sync History");
            SafeAddTranslation(englishTranslations, "SyncModeOption1", "Mirror");
            SafeAddTranslation(englishTranslations, "SyncModeOption2", "Copy");
            SafeAddTranslation(englishTranslations, "SyncModeOption3", "Move");
            SafeAddTranslation(englishTranslations, "StartTime", "Start Time");

            // Remote loading status messages
            SafeAddTranslation(englishTranslations, "RemotesLoadedMessage", "{0} remote(s) loaded");
            SafeAddTranslation(englishTranslations, "NoRemotesFound", "No remotes found. Please configure rclone.");
            SafeAddTranslation(englishTranslations, "RemotesLoadError", "The storage locations could not be listed. Open Storage locations to check them.");
            SafeAddTranslation(englishTranslations, "PleaseSelectSourceRemoteFirst", "Please select a source remote first.");
            SafeAddTranslation(englishTranslations, "PleaseSelectTargetRemoteFirst", "Please select a target remote first.");
            SafeAddTranslation(englishTranslations, "SourceRemoteSelected", "Source remote selected: {0}");
            SafeAddTranslation(englishTranslations, "TargetRemoteSelected", "Target remote selected: {0}");
            SafeAddTranslation(englishTranslations, "SelectedSourceRemote", "Selected Source Remote:");
            SafeAddTranslation(englishTranslations, "SelectedTargetRemote", "Selected Target Remote:");
            SafeAddTranslation(englishTranslations, "SelectedSourcePath", "Selected source path: {0}");
            SafeAddTranslation(englishTranslations, "SelectedTargetPath", "Selected target path: {0}");

            // Scheduled Sync Window
            SafeAddTranslation(englishTranslations, "ScheduleSyncTitle", "Schedule DriveSync");
            SafeAddTranslation(englishTranslations, "SourceRemote", "Source Remote");
            SafeAddTranslation(englishTranslations, "TargetRemote", "Target Remote");
            SafeAddTranslation(englishTranslations, "StartDate", "Start Date");
            SafeAddTranslation(englishTranslations, "Repeat", "Repeat");

            // Repeat Options
            SafeAddTranslation(englishTranslations, "OneTimeSyncOption", "One Time Sync");
            SafeAddTranslation(englishTranslations, "DailySyncOption", "Daily Sync");
            SafeAddTranslation(englishTranslations, "WeeklySyncOption", "Weekly Sync");
            SafeAddTranslation(englishTranslations, "MonthlySyncOption", "Monthly Sync");
            SafeAddTranslation(englishTranslations, "OneTime", "One Time");
            SafeAddTranslation(englishTranslations, "Daily", "Daily");
            SafeAddTranslation(englishTranslations, "Weekly", "Weekly");
            SafeAddTranslation(englishTranslations, "Monthly", "Monthly");

            // Tab Headers
            SafeAddTranslation(englishTranslations, "General", "General");
            SafeAddTranslation(englishTranslations, "Conditions", "Conditions");
            SafeAddTranslation(englishTranslations, "Settings", "Settings");

            // Power and Idle Settings
            SafeAddTranslation(englishTranslations, "PowerSettingsSection", "Power Settings");
            SafeAddTranslation(englishTranslations, "OnACPowerStart", "Start only if on AC power");
            SafeAddTranslation(englishTranslations, "StopOnBattery", "Stop if switched to battery");
            SafeAddTranslation(englishTranslations, "WakeToRun", "Wake computer to run");

            // Network Settings
            SafeAddTranslation(englishTranslations, "NetworkSettingsSection", "Network Settings");
            SafeAddTranslation(englishTranslations, "RunOnlyIfNetworkAvailable", "Run only if network available");
            SafeAddTranslation(englishTranslations, "AnyNetwork", "Any network");

            // Additional and Instance Handling
            SafeAddTranslation(englishTranslations, "ForceStopIfNotEnding", "Force stop if doesn't end");

            //SettingsWindow Dark and Light Theme
            SafeAddTranslation(englishTranslations, "Light", "Light");
            SafeAddTranslation(englishTranslations, "Dark", "Dark");
            SafeAddTranslation(englishTranslations, "System", "System");

            // Directory Browser Dialog translations
            SafeAddTranslation(englishTranslations, "SelectDirectoryFromRemote", "Select Directory from {0}");
            SafeAddTranslation(englishTranslations, "SelectDirectory", "Select Directory");
            SafeAddTranslation(englishTranslations, "LoadingDirectories", "Loading directories...");
            SafeAddTranslation(englishTranslations, "Select", "Select");

            // Directory browser: navigation, thumbnails and preview pane
            SafeAddTranslation(englishTranslations, "BrowserBack", "Back");
            SafeAddTranslation(englishTranslations, "BrowserForward", "Forward");
            SafeAddTranslation(englishTranslations, "BrowserUp", "Up one level");
            SafeAddTranslation(englishTranslations, "BrowserHome", "Remote root");
            SafeAddTranslation(englishTranslations, "BrowserRefresh", "Refresh");
            SafeAddTranslation(englishTranslations, "BrowserSearchPlaceholder", "Filter this folder...");
            SafeAddTranslation(englishTranslations, "BrowserToggleView", "Switch grid / list view");
            SafeAddTranslation(englishTranslations, "BrowserShowFiles", "Show files");
            SafeAddTranslation(englishTranslations, "BrowserShowThumbnails", "Thumbnails");
            SafeAddTranslation(englishTranslations, "BrowserEmptyFolder", "Nothing to show here");
            SafeAddTranslation(englishTranslations, "BrowserItemCount", "{0} folders, {1} files");
            SafeAddTranslation(englishTranslations, "BrowserLoadFailed", "Could not open this folder: {0}");
            SafeAddTranslation(englishTranslations, "BrowserPreviewHeader", "Preview");
            SafeAddTranslation(englishTranslations, "BrowserNoPreview", "No preview available");
            SafeAddTranslation(englishTranslations, "BrowserTooLargeForPreview", "Too large to preview");
            SafeAddTranslation(englishTranslations, "BrowserVideoNeedsFfmpeg", "Install ffmpeg to see video thumbnails");
            SafeAddTranslation(englishTranslations, "BrowserPlay", "Play");
            SafeAddTranslation(englishTranslations, "BrowserPause", "Pause");
            SafeAddTranslation(englishTranslations, "BrowserStop", "Stop");
            SafeAddTranslation(englishTranslations, "BrowserMute", "Mute");
            SafeAddTranslation(englishTranslations, "BrowserUnmute", "Unmute");
            SafeAddTranslation(englishTranslations, "BrowserOpeningStream", "Opening...");
            SafeAddTranslation(englishTranslations, "BrowserPlaybackFailed", "This video cannot be played here");
            SafeAddTranslation(englishTranslations, "Error", "Error");
            SafeAddTranslation(englishTranslations, "UnexpectedErrorTitle", "Something went wrong");
            SafeAddTranslation(englishTranslations, "RemoteMissingMembers", "Missing part: {0}");
            SafeAddTranslation(englishTranslations, "RemoteTypeLocalFolder", "A folder on this PC");
            SafeAddTranslation(englishTranslations, "TaskEdit", "Change");
            SafeAddTranslation(englishTranslations, "RestoreDoneSetAside", "The files kept under \u201c{0}\u201d have been copied back. {1} file(s) that were in the way were moved aside first, into \u201c{2}\u201d.");
            SafeAddTranslation(englishTranslations, "RestoreCouldNotList", "This storage location could not be opened just now, so there is no way to see what is kept on it. {0}");
            SafeAddTranslation(englishTranslations, "RestoreIntoKeptFolder", "Files cannot be restored into the folder where kept files are stored. Choose the folder the sync was writing to.");
            SafeAddTranslation(englishTranslations, "RestorePointBeforeRestore", "Before the restore of {0}");
            SafeAddTranslation(englishTranslations, "RestorePointSchedule", "Schedule: {0}");
            SafeAddTranslation(englishTranslations, "RestoreFailed", "The restore did not finish: {0}");
            SafeAddTranslation(englishTranslations, "RestoreOrigin", "Came from {0} \u201c{1}\u201d");
            SafeAddTranslation(englishTranslations, "RestoreOriginUnknown", "Where these came from was not recorded");
            SafeAddTranslation(englishTranslations, "RestoreOriginScheduled", "Came from {0} \u201c{1}\u201d \u00b7 schedule: {2}");
            SafeAddTranslation(englishTranslations, "TaskChooseFirst", "Choose a schedule first.");
            SafeAddTranslation(englishTranslations, "KeepReplacedFor", "Keep them for");
            SafeAddTranslation(englishTranslations, "ScheduleOwnSettingsTab", "This schedule");
            SafeAddTranslation(englishTranslations, "ConflictsTitle", "Changed in both places");
            SafeAddTranslation(englishTranslations, "RemoteTypeS3", "S3 storage (Amazon, Cloudflare R2, Wasabi and others)");
            SafeAddTranslation(englishTranslations, "RemoteTypeS3Description", "Object storage reached with an access key and a secret, the way Amazon S3 and the many services built like it work.");
            SafeAddTranslation(englishTranslations, "RemoteTypeAzureBlob", "Azure Blob Storage");
            SafeAddTranslation(englishTranslations, "RemoteTypeAzureBlobDescription", "Microsoft Azure storage, reached with the storage account's name and one of its access keys.");
            SafeAddTranslation(englishTranslations, "FieldS3Provider", "Provider");
            SafeAddTranslation(englishTranslations, "S3ProviderAws", "Amazon S3");
            SafeAddTranslation(englishTranslations, "S3ProviderCloudflare", "Cloudflare R2");
            SafeAddTranslation(englishTranslations, "S3ProviderWasabi", "Wasabi");
            SafeAddTranslation(englishTranslations, "S3ProviderMinio", "MinIO");
            SafeAddTranslation(englishTranslations, "S3ProviderDigitalOcean", "DigitalOcean Spaces");
            SafeAddTranslation(englishTranslations, "S3ProviderOther", "Another S3 service");
            SafeAddTranslation(englishTranslations, "FieldAccessKeyId", "Access key ID");
            SafeAddTranslation(englishTranslations, "FieldSecretAccessKey", "Secret access key");
            SafeAddTranslation(englishTranslations, "FieldRegion", "Region");
            SafeAddTranslation(englishTranslations, "FieldRegionHint", "For example eu-central-1. Leave empty if the provider did not give one.");
            SafeAddTranslation(englishTranslations, "FieldEndpoint", "Endpoint");
            SafeAddTranslation(englishTranslations, "FieldEndpointHint", "The address the provider gave, needed for everything except Amazon. Leave empty for Amazon.");
            SafeAddTranslation(englishTranslations, "FieldStorageAccount", "Storage account name");
            SafeAddTranslation(englishTranslations, "FieldAccountKey", "Access key");
            SafeAddTranslation(englishTranslations, "StorageKindS3", "S3 storage");
            SafeAddTranslation(englishTranslations, "StorageKindAzure", "Azure storage");
            SafeAddTranslation(englishTranslations, "RemoteTypeGeneric", "{0} (rclone's settings)");
            SafeAddTranslation(englishTranslations, "RemoteTypeGenericDescription", "This application has no form of its own for this kind of storage, so its settings are shown as rclone describes them. Leave a password empty to keep the current one.");
            SafeAddTranslation(englishTranslations, "BackendDefaultHint", "Default: {0}.");
            SafeAddTranslation(englishTranslations, "BackendExamplesHint", "For example: {0}.");
            SafeAddTranslation(englishTranslations, "BackendDefaultChoice", "Default ({0})");
            SafeAddTranslation(englishTranslations, "BackendDefaultChoiceEmpty", "Default");
            SafeAddTranslation(englishTranslations, "MoveAction", "Move to...");
            SafeAddTranslation(englishTranslations, "CopyAction", "Copy to...");
            SafeAddTranslation(englishTranslations, "MoveTitle", "Move");
            SafeAddTranslation(englishTranslations, "CopyTitle", "Copy");
            SafeAddTranslation(englishTranslations, "TransferIntoItself", "\u201c{0}\u201d is already there, or the chosen folder is inside it. Choose a different folder.");
            SafeAddTranslation(englishTranslations, "TransferReplaces", "{0} item(s) with the same name already exist there and will be replaced. Continue?");
            SafeAddTranslation(englishTranslations, "MovedMany", "{0} item(s) moved to \u201c{1}\u201d.");
            SafeAddTranslation(englishTranslations, "CopiedMany", "{0} item(s) copied to \u201c{1}\u201d.");
            SafeAddTranslation(englishTranslations, "DeleteManyQuestion", "Delete these {0} files?\n\nWhether they can be recovered afterwards depends on the storage.");
            SafeAddTranslation(englishTranslations, "DeleteManyWithFoldersQuestion", "Delete these {0} items? The folders among them are deleted with everything inside them.\n\nWhether any of it can be recovered afterwards depends on the storage.");
            SafeAddTranslation(englishTranslations, "DeletedMany", "{0} items deleted.");
            SafeAddTranslation(englishTranslations, "DownloadedMany", "{0} items copied to this PC.");
            SafeAddTranslation(englishTranslations, "UploadFolderAction", "Add a folder");
            SafeAddTranslation(englishTranslations, "UploadFolderTitle", "Choose a folder to add");
            SafeAddTranslation(englishTranslations, "UploadFolderMerges", "There is already something called \u201c{0}\u201d here. The folder's contents will be added to it, replacing files of the same name. Continue?");
            SafeAddTranslation(englishTranslations, "UploadedFolder", "\u201c{0}\u201d added.");
            SafeAddTranslation(englishTranslations, "SearchSubfoldersAction", "Search subfolders too");
            SafeAddTranslation(englishTranslations, "SearchFound", "{0} found for \u201c{1}\u201d");
            SafeAddTranslation(englishTranslations, "LeaveSearchAction", "Back to the folder");
            SafeAddTranslation(englishTranslations, "LaunchAtStartupHint", "Opens DriveSync shortly after you sign in, without asking for permission each time.");
            SafeAddTranslation(englishTranslations, "RefreshStorage", "Refresh");
            SafeAddTranslation(englishTranslations, "ExcludeSystemFiles", "Leave out files the system makes (Thumbs.db, desktop.ini, recycle bins)");
            SafeAddTranslation(englishTranslations, "ExcludeTemporaryFiles", "Leave out temporary files and the lock files of open documents");
            SafeAddTranslation(englishTranslations, "MaxFileSize", "Leave out files larger than");
            SafeAddTranslation(englishTranslations, "MaxFileSizeNone", "No limit");
            SafeAddTranslation(englishTranslations, "ConflictsLede", "These files changed both in {0} and in {1} since they were last kept the same. Neither version was lost: rclone kept both, named with .conflict1 for {0} and .conflict2 for {1}. Choose which to keep; the newer one is suggested.");
            SafeAddTranslation(englishTranslations, "ConflictKeepBoth", "Keep both");
            SafeAddTranslation(englishTranslations, "ConflictKeepVersion", "The one from {0} ({1})");
            SafeAddTranslation(englishTranslations, "ConflictApply", "Apply");
            SafeAddTranslation(englishTranslations, "ConflictsWorking", "Settling...");
            SafeAddTranslation(englishTranslations, "ConflictsDone", "{0} settled.");
            SafeAddTranslation(englishTranslations, "ConflictsSomeFailed", "{0} settled, {1} could not be. Both versions of those are still there; the details are in the log.");
            SafeAddTranslation(englishTranslations, "SyncCompletedWithConflicts", "Finished, but {0} file(s) changed in both places.");
            SafeAddTranslation(englishTranslations, "TwoWayAllChangedTitle", "Every file has changed");
            SafeAddTranslation(englishTranslations, "TwoWayAllChangedQuestion", "Every file on one side has changed since these places were last kept the same, so nothing was done, as a precaution. That can be expected, for instance in a small folder where you edited everything, but it can also mean one side points somewhere wrong or is damaged.\n\nGo ahead anyway?");
            SafeAddTranslation(englishTranslations, "TwoWayAllChangedReason", "every file on one side had changed, so nothing was done as a precaution");
            SafeAddTranslation(englishTranslations, "ScheduleOwnSettingsSection", "Settings for this schedule only");
            SafeAddTranslation(englishTranslations, "ScheduleUseOwnSettings", "Use its own settings");
            SafeAddTranslation(englishTranslations, "ScheduleUseOwnSettingsHint", "When ticked, these replace the application's settings for this schedule. Everything else, such as bandwidth, stays shared.");
            SafeAddTranslation(englishTranslations, "ScheduleNoDeleteLimit", "No limit");
            SafeAddTranslation(englishTranslations, "KeepFor7Days", "7 days");
            SafeAddTranslation(englishTranslations, "KeepFor30Days", "30 days");
            SafeAddTranslation(englishTranslations, "KeepFor90Days", "90 days");
            SafeAddTranslation(englishTranslations, "KeepFor365Days", "A year");
            SafeAddTranslation(englishTranslations, "KeepForever", "For ever");
            SafeAddTranslation(englishTranslations, "RestorePruneAction", "Remove old ones...");
            SafeAddTranslation(englishTranslations, "RestoreDeletePoint", "Delete");
            SafeAddTranslation(englishTranslations, "RestoreDeleting", "Deleting...");
            SafeAddTranslation(englishTranslations, "RestoreDeletePointQuestion", "Delete the restore point \u201c{0}\u201d? The files kept in it can no longer be brought back.");
            SafeAddTranslation(englishTranslations, "RestorePointDeleted", "\u201c{0}\u201d has been deleted.");
            SafeAddTranslation(englishTranslations, "RestorePruneNothing", "Nothing here is older than {0} days.");
            SafeAddTranslation(englishTranslations, "RestorePruneQuestion", "Delete {0} restore point(s) older than {1} days? The files kept in them can no longer be brought back.");
            SafeAddTranslation(englishTranslations, "RestorePruned", "{0} old restore point(s) deleted.");
            SafeAddTranslation(englishTranslations, "DeleteKeptFilesQuestion", "\u201c{0}\u201d holds kept files: the old versions of files that syncs replaced or removed. Deleting it here means they can no longer be restored. The Restore window can remove old ones for you.\n\nDelete it anyway?");
            SafeAddTranslation(englishTranslations, "RestoreOriginShared", "Older daily folder: may hold files from several syncs, and where they came from was not recorded");
            SafeAddTranslation(englishTranslations, "RestoreConfirmKnown", "Put the files kept under \u201c{0}\u201d back where they came from, {1} \u201c{2}\u201d?\n\nWhere a file of the same name is already there, its current version is first moved aside into a restore point of its own, so this can be undone from this window.\n\nYes puts them back there. No lets you choose a different folder.");
            SafeAddTranslation(englishTranslations, "NewFolderAction", "New folder");
            SafeAddTranslation(englishTranslations, "NewFolderTitle", "Name the new folder");
            SafeAddTranslation(englishTranslations, "NewFolderCreate", "Create");
            SafeAddTranslation(englishTranslations, "FolderCreated", "Created \"{0}\".");
            SafeAddTranslation(englishTranslations, "RenameAction", "Rename");
            SafeAddTranslation(englishTranslations, "RenameTitle", "New name");
            SafeAddTranslation(englishTranslations, "RenameAccept", "Rename");
            SafeAddTranslation(englishTranslations, "Renamed", "\"{0}\" is now called \"{1}\".");
            SafeAddTranslation(englishTranslations, "DeleteAction", "Delete");
            SafeAddTranslation(englishTranslations, "DeleteTitle", "Delete");
            SafeAddTranslation(englishTranslations, "DeleteFileQuestion", "Delete \"{0}\"?\n\nWhether it can be recovered afterwards depends on the storage: some keep deleted files in a bin for a while, some do not.");
            SafeAddTranslation(englishTranslations, "DeleteFolderQuestion", "Delete the folder \"{0}\" and everything inside it?\n\nWhether any of it can be recovered afterwards depends on the storage: some keep deleted files in a bin for a while, some do not.");
            SafeAddTranslation(englishTranslations, "Deleted", "\"{0}\" has been deleted.");
            SafeAddTranslation(englishTranslations, "DownloadAction", "Save a copy");
            SafeAddTranslation(englishTranslations, "DownloadFileTitle", "Save this file on this PC");
            SafeAddTranslation(englishTranslations, "DownloadFolderTitle", "Choose where to put the copy");
            SafeAddTranslation(englishTranslations, "Downloaded", "\"{0}\" has been copied to this PC.");
            SafeAddTranslation(englishTranslations, "UploadAction", "Add files");
            SafeAddTranslation(englishTranslations, "UploadTitle", "Choose files to add");
            SafeAddTranslation(englishTranslations, "Uploaded", "{0} file(s) added.");
            SafeAddTranslation(englishTranslations, "NameCannotBeEmpty", "Please type a name.");
            SafeAddTranslation(englishTranslations, "NameHasForbiddenCharacters", "A name cannot contain any of these: {0}");
            SafeAddTranslation(englishTranslations, "NameAlreadyUsed", "There is already something here with that name.");
            SafeAddTranslation(englishTranslations, "SyncModeOption4", "Keep both the same");
            SafeAddTranslation(englishTranslations, "SyncModeOption4Detail", "A change made in either place appears in the other. Use this when you work in both.");
            SafeAddTranslation(englishTranslations, "SyncModeWarningTwoWay", "Deletes on either side are carried to the other");
            SafeAddTranslation(englishTranslations, "SummaryTwoWay", "Keep {0}:{1} and {2}:{3} the same as each other");
            SafeAddTranslation(englishTranslations, "ConsequenceTwoWay", "A file added, changed or deleted in either place will be added, changed or deleted in the other.");
            SafeAddTranslation(englishTranslations, "TwoWayFirstRunTitle", "First time for these two places");
            SafeAddTranslation(englishTranslations, "TwoWayFirstRunQuestion", "\"{0}\" and \"{1}\" have not been kept the same before, so there is no record of how they looked last time and no way to tell a new file from a deleted one.\n\nThe first run makes them match by taking everything found in either place, keeping the newer copy where both have changed. Nothing has been changed yet.\n\nGo ahead?");
            SafeAddTranslation(englishTranslations, "TwoWayNotSchedulable", "These two places have not been kept the same yet. The first time needs an answer from you, so run it once here; after that it can be scheduled.");
            SafeAddTranslation(englishTranslations, "EditScheduleTitle", "Change this schedule");
            SafeAddTranslation(englishTranslations, "ScheduledTaskUpdatedSuccessfully", "The schedule \"{0}\" has been changed.");
            SafeAddTranslation(englishTranslations, "ScheduleNotEditable", "This schedule was made by an earlier version, which kept nothing to reopen it with. Delete it and make it again to be able to change it later.");
            SafeAddTranslation(englishTranslations, "RemoteTypeLocalFolderDescription", "Somewhere on this computer, so it can be copied to or from a cloud account.");
            SafeAddTranslation(englishTranslations, "FieldFolderOnThisPc", "Folder");
            SafeAddTranslation(englishTranslations, "BrowseThisPc", "Choose...");
            SafeAddTranslation(englishTranslations, "BrowseThisPcTitle", "Choose a folder on this PC");
            SafeAddTranslation(englishTranslations, "CheckingWhatChanges", "Checking what would change...");
            SafeAddTranslation(englishTranslations, "ScheduledRunSucceeded", "Scheduled sync finished ({0})");
            SafeAddTranslation(englishTranslations, "ScheduledRunFailed", "Scheduled sync failed ({0})");
            SafeAddTranslation(englishTranslations, "MirrorConfirmTitle", "This will delete files");
            SafeAddTranslation(englishTranslations, "MirrorWillDelete", "Mirroring makes the destination match the source exactly. At \"{2}\" that means {0} file(s) will be deleted and {1} copied.\n\nDeleted files are not kept anywhere. Continue?");
            SafeAddTranslation(englishTranslations, "MirrorWillDeleteKept", "Mirroring makes the destination match the source exactly. At \"{2}\" that means {0} file(s) will be removed and {1} copied.\n\nWhat is removed is kept aside and can be brought back from Restore. Continue?");
            SafeAddTranslation(englishTranslations, "SyncCompletedKeptNewer", "Finished. {0} file(s) at the destination were newer and were left alone.");
            SafeAddTranslation(englishTranslations, "NoStorageYetTitle", "No storage connected yet");
            SafeAddTranslation(englishTranslations, "NoStorageYetBody", "Connect a cloud account or a network share, and it will appear here as somewhere to copy from and to.");
            SafeAddTranslation(englishTranslations, "NoStorageYetAction", "Connect storage");
            SafeAddTranslation(englishTranslations, "RepairMembersAction", "Repair");
            SafeAddTranslation(englishTranslations, "RepairMembersTitle", "Remove the missing part");
            SafeAddTranslation(englishTranslations, "RepairMembersQuestion", "\"{0}\" is made up of several storage locations, and one of them ({1}) no longer exists. Until it is taken out, this location cannot be opened at all.\n\nRemove it? Only the reference goes; none of your files are touched, and the other parts stay as they are.");
            SafeAddTranslation(englishTranslations, "RepairMembersDone", "\"{0}\" can be used again.");
            SafeAddTranslation(englishTranslations, "RepairMembersNothingLeft", "Every part of this location is missing, so there would be nothing left to combine. Edit it to choose its parts again, or delete it.");
            SafeAddTranslation(englishTranslations, "UnexpectedErrorBody", "DriveSync ran into an unexpected problem and stopped what it was doing. The program is still running and your files were not touched. If anything behaves oddly from here, close it and open it again.");
            SafeAddTranslation(englishTranslations, "RemoteActionFailed", "That did not work. The details are in the log.");
            SafeAddTranslation(englishTranslations, "CombineMemberMissing", "This storage location is made up of several others, and one of them ({0}) no longer exists. Open Storage locations, edit this one, and remove or replace the missing part.");
            SafeAddTranslation(englishTranslations, "NoFolderSelected", "No folder selected");

            // Scheduled sync management window
            SafeAddTranslation(englishTranslations, "Close", "Close");
            SafeAddTranslation(englishTranslations, "SpaceFreeOnly", "{0} free");
            SafeAddTranslation(englishTranslations, "SpaceUsedOnly", "{0} used");
            SafeAddTranslation(englishTranslations, "NavRestore", "Restore");
            SafeAddTranslation(englishTranslations, "RestoreTitle", "Restore replaced files");
            SafeAddTranslation(englishTranslations, "RestoreLede", "When a sync replaces or removes a file and you asked for replaced files to be kept, the old version is set aside here, one entry for each sync, together with where it came from.");
            SafeAddTranslation(englishTranslations, "RestoreWhichStorage", "Which storage location");
            SafeAddTranslation(englishTranslations, "RestoreLooking", "Looking for kept files...");
            SafeAddTranslation(englishTranslations, "RestoreDaysFound", "{0} day(s) with kept files.");
            SafeAddTranslation(englishTranslations, "RestoreDaySummary", "{0} files · {1}");
            SafeAddTranslation(englishTranslations, "RestoreNothingKept", "Nothing has been set aside on this storage location. Files appear here only after a sync that replaced or removed something, with \u201eKeep replaced files\u201d switched on.");
            SafeAddTranslation(englishTranslations, "RestoreAction", "Restore...");
            SafeAddTranslation(englishTranslations, "RestoreConfirm", "Copy the files kept under \u201c{0}\u201d back into {1} \u201c{2}\u201d?\n\nWhere a file of the same name is already there, its current version is first moved aside into a restore point of its own, so this can be undone from this window. Nothing else in that folder is touched.");
            SafeAddTranslation(englishTranslations, "RestoreRunning", "Copying the files back...");
            SafeAddTranslation(englishTranslations, "RestoreDone", "The files kept under \u201c{0}\u201d have been copied back.");
            SafeAddTranslation(englishTranslations, "BrowserCopyLink", "Copy a link to this file");
            SafeAddTranslation(englishTranslations, "BrowserCreatingLink", "Asking the provider for a link...");
            SafeAddTranslation(englishTranslations, "BrowserLinkCopied", "The link has been copied. Anyone with it can open the file.");
            SafeAddTranslation(englishTranslations, "BrowserNoLink", "This storage location does not offer links.");
            SafeAddTranslation(englishTranslations, "VerifyButton", "Verify");
            SafeAddTranslation(englishTranslations, "VerifyTooltip", "Compares both places file by file and reports what differs. Nothing is changed.");
            SafeAddTranslation(englishTranslations, "VerifyTitle", "Verification");
            SafeAddTranslation(englishTranslations, "VerifyRunning", "Comparing both places...");
            SafeAddTranslation(englishTranslations, "VerifyIdentical", "Everything matches: {0} files are identical at both ends.");
            SafeAddTranslation(englishTranslations, "VerifyDiffers", "{0} files are identical. {1} do not match: missing at one end, or different.");
            SafeAddTranslation(englishTranslations, "TargetFreeSpace", "The destination has {0} free.");
            SafeAddTranslation(englishTranslations, "BandwidthScheduleLabel", "Speed limit by time of day");
            SafeAddTranslation(englishTranslations, "BandwidthScheduleHint", "For example 08:00,512k 19:00,off — slow during the day, full speed in the evening. Leave empty to use the single limit above.");

            // Space, housekeeping and verification
            SafeAddTranslation(englishTranslations, "SpaceUsedOfTotal", "{0} of {1} used");
            SafeAddTranslation(englishTranslations, "EmptyTrash", "Empty the provider's recycle bin");
            SafeAddTranslation(englishTranslations, "ConfirmEmptyTrash", "Empty the recycle bin at {0}? Files deleted earlier are removed for good, and the room they take is freed.");
            SafeAddTranslation(englishTranslations, "EmptyingTrash", "Emptying the recycle bin...");
            SafeAddTranslation(englishTranslations, "TrashEmptied", "The recycle bin at {0} has been emptied.");
            SafeAddTranslation(englishTranslations, "FindDuplicates", "Look for duplicate files");
            SafeAddTranslation(englishTranslations, "LookingForDuplicates", "Looking for duplicates...");
            SafeAddTranslation(englishTranslations, "NoDuplicatesFound", "No duplicate names were found in {0}.");
            SafeAddTranslation(englishTranslations, "DuplicatesFound", "{0} names are used by more than one file.");
            SafeAddTranslation(englishTranslations, "DuplicatesTitle", "Duplicate files");
            SafeAddTranslation(englishTranslations, "AndMoreItems", "...and {0} more.");
            SafeAddTranslation(englishTranslations, "SpaceUsage", "What is using the space?");
            SafeAddTranslation(englishTranslations, "SpaceUsageFor", "What is using the space in {0}");
            SafeAddTranslation(englishTranslations, "CalculatingUsage", "Adding up what {0} holds. This can take a while...");
            SafeAddTranslation(englishTranslations, "UsageEmpty", "Nothing was found to measure.");
            SafeAddTranslation(englishTranslations, "UsageLooseFiles", "(files outside any folder)");
            SafeAddTranslation(englishTranslations, "UsageTotal", "Altogether: {0}");
            SafeAddTranslation(englishTranslations, "SummarySamePlace", "The source and the destination are the same folder. Choose a different one for either side.");
            SafeAddTranslation(englishTranslations, "LogCopied", "The log has been copied to the clipboard.");
            SafeAddTranslation(englishTranslations, "LogCopyFailed", "The log could not be copied: {0}");
            SafeAddTranslation(englishTranslations, "LogExported", "The log has been saved.");
            SafeAddTranslation(englishTranslations, "LogExportFailed", "The log could not be saved: {0}");
            SafeAddTranslation(englishTranslations, "NoLogForSync", "There is no log for this sync.");
            SafeAddTranslation(englishTranslations, "SyncLogTitle", "Sync log");
            SafeAddTranslation(englishTranslations, "OpenInExplorerAction", "Open in Explorer");
            SafeAddTranslation(englishTranslations, "DropInvitation", "You can also drag files here from Windows.");
            SafeAddTranslation(englishTranslations, "PauseSync", "Pause");
            SafeAddTranslation(englishTranslations, "TraySyncing", "syncing, {0}");
            SafeAddTranslation(englishTranslations, "MinimizeToTrayHint", "Keeps DriveSync beside the clock instead of closing it, so schedules and syncs carry on and the icon says how the last one went. Its menu is how you quit.");
            SafeAddTranslation(englishTranslations, "TrayOpen", "Open DriveSync");
            SafeAddTranslation(englishTranslations, "TrayQuit", "Quit DriveSync");
            SafeAddTranslation(englishTranslations, "ResumeSync", "Carry on");
            SafeAddTranslation(englishTranslations, "SyncPausing", "Stopping, so you can carry on later...");
            SafeAddTranslation(englishTranslations, "SyncPaused", "Paused. Carrying on will skip the files that already arrived.");
            SafeAddTranslation(englishTranslations, "DropOne", "Add „{0}” to {1}");
            SafeAddTranslation(englishTranslations, "DropMany", "Add {0} items to {1}");
            SafeAddTranslation(englishTranslations, "DropMissing", "These could not be found where they were dragged from: {0}");
            SafeAddTranslation(englishTranslations, "ExplorerGone", "{0} could not be opened: it is no longer where it was. The drive may be unplugged, or the folder moved or renamed.");
            SafeAddTranslation(englishTranslations, "WhatChangedTitle", "What changed");
            SafeAddTranslation(englishTranslations, "WhatChangedWhen", "Sync time: {0}");
            SafeAddTranslation(englishTranslations, "WhatChangedShowLog", "Full log");
            SafeAddTranslation(englishTranslations, "WhatChangedShowList", "Back to the list");
            SafeAddTranslation(englishTranslations, "WhatChangedNothing", "This sync changed nothing: both places already held the same files.");
            SafeAddTranslation(englishTranslations, "WhatChangedNothingShort", "Nothing changed");
            SafeAddTranslation(englishTranslations, "ChangeAdded", "New files");
            SafeAddTranslation(englishTranslations, "ChangeReplaced", "Replaced files");
            SafeAddTranslation(englishTranslations, "ChangeDeleted", "Removed files");
            SafeAddTranslation(englishTranslations, "ChangeSetAside", "Removed, older version kept");
            SafeAddTranslation(englishTranslations, "ChangeMoved", "Moved files");
            SafeAddTranslation(englishTranslations, "ChangeKeptNewer", "Left alone, newer at the destination");
            SafeAddTranslation(englishTranslations, "ChangeCountAdded", "{0} new");
            SafeAddTranslation(englishTranslations, "ChangeCountReplaced", "{0} replaced");
            SafeAddTranslation(englishTranslations, "ChangeCountDeleted", "{0} removed");
            SafeAddTranslation(englishTranslations, "ChangeCountSetAside", "{0} removed but kept");
            SafeAddTranslation(englishTranslations, "ChangeCountMoved", "{0} moved");
            SafeAddTranslation(englishTranslations, "ChangeCountKeptNewer", "{0} left alone");
            SafeAddTranslation(englishTranslations, "SyncCompletedChanges", "Sync completed — {0}");
            SafeAddTranslation(englishTranslations, "SyncCompletedNothing", "Sync completed. Everything was already up to date.");
            SafeAddTranslation(englishTranslations, "NoStorageConfigured", "No storage locations yet. Add one under Storage locations, then come back.");
            SafeAddTranslation(englishTranslations, "Yes", "Yes");
            SafeAddTranslation(englishTranslations, "No", "No");
            SafeAddTranslation(englishTranslations, "OK", "OK");
            SafeAddTranslation(englishTranslations, "SignInDifferentAccount", "Sign in with a different account");
            SafeAddTranslation(englishTranslations, "SyncStoppedByDeleteLimit", "Stopped: this would have deleted more than {0} files at the destination, and nothing was changed. Check that the source is complete, or raise the limit in Settings.");

            // Trial runs, and the settings that make mirroring recoverable
            SafeAddTranslation(englishTranslations, "DryRunButton", "Try it first");
            SafeAddTranslation(englishTranslations, "DryRunTooltip", "Runs the whole thing and changes nothing, then tells you what it would have done.");
            SafeAddTranslation(englishTranslations, "DryRunTitle", "Trial run");
            SafeAddTranslation(englishTranslations, "DryRunRunning", "Trying it out. Nothing is being changed...");
            SafeAddTranslation(englishTranslations, "DryRunNoChanges", "Nothing would change.");
            SafeAddTranslation(englishTranslations, "DryRunSummary", "{0} files would be copied and {1} would be deleted at the destination. Nothing has been changed.");
            SafeAddTranslation(englishTranslations, "DryRunFailed", "The trial run could not finish: {0}");
            SafeAddTranslation(englishTranslations, "NeverOverwriteNewer", "Never overwrite a newer file at the destination");
            SafeAddTranslation(englishTranslations, "NeverOverwriteNewerHint", "If the copy at the destination was changed more recently, it is left alone.");
            SafeAddTranslation(englishTranslations, "KeepReplacedFiles", "Keep replaced files instead of losing them");
            SafeAddTranslation(englishTranslations, "KeepReplacedFilesHint", "Anything the sync would overwrite or delete is moved into a dated folder called “DriveSync replaced files” on the destination, so it can be recovered.");
            SafeAddTranslation(englishTranslations, "MaxDeleteLimit", "Stop if more files than this would be deleted");
            SafeAddTranslation(englishTranslations, "MaxDeleteLimitHint", "Applies to mirroring only; 0 means no limit. This is what stops a mirror emptying the destination when the source cannot be read properly.");
            SafeAddTranslation(englishTranslations, "TrackRenames", "Don't upload a file again when it was only renamed or moved");
            SafeAddTranslation(englishTranslations, "TrackRenamesHint", "The file is moved at the other end instead, which is far quicker than sending it again.");
            SafeAddTranslation(englishTranslations, "ModifyWindow", "Allowed difference between file times, in seconds");
            SafeAddTranslation(englishTranslations, "ModifyWindowHint", "Network drives often record times a second or two out, which makes unchanged files look changed. 0 compares times exactly.");

            // Interface refresh: plain language for the main screen and the storage list
            SafeAddTranslation(englishTranslations, "NavSync", "Sync");
            SafeAddTranslation(englishTranslations, "NavHistory", "History");
            SafeAddTranslation(englishTranslations, "SyncLede", "Choose where DriveSync should copy from, and where it should copy to.");
            SafeAddTranslation(englishTranslations, "ChooseSource", "Choose a source");
            SafeAddTranslation(englishTranslations, "ChooseTarget", "Choose a destination");
            SafeAddTranslation(englishTranslations, "ChooseStorageHint", "Click to pick a storage location");
            SafeAddTranslation(englishTranslations, "NoFolderChosen", "No folder chosen yet");
            SafeAddTranslation(englishTranslations, "ChangeChoice", "Change");
            SafeAddTranslation(englishTranslations, "PickStorage", "Storage location");
            SafeAddTranslation(englishTranslations, "SyncModeQuestion", "What should happen to the files at the destination?");
            SafeAddTranslation(englishTranslations, "CreateSchedule", "Create a schedule");
            SafeAddTranslation(englishTranslations, "LastSyncAt", "Last sync: {0}");
            SafeAddTranslation(englishTranslations, "SyncModeOption1Detail", "The destination ends up exactly like the source.");
            SafeAddTranslation(englishTranslations, "SyncModeOption2Detail", "Copies new and changed files across. Deletes nothing.");
            SafeAddTranslation(englishTranslations, "SyncModeOption3Detail", "The files are moved across and leave the source.");
            SafeAddTranslation(englishTranslations, "SyncModeWarningDeletes", "Can delete files");
            SafeAddTranslation(englishTranslations, "SyncModeWarningEmptiesSource", "Empties the source");
            SafeAddTranslation(englishTranslations, "SummaryIncomplete", "Choose a source and a destination to begin.");
            SafeAddTranslation(englishTranslations, "SummaryCopy", "Copies new and changed files from {0} “{1}” to {2} “{3}”.");
            SafeAddTranslation(englishTranslations, "SummaryMirror", "Makes {2} “{3}” exactly match {0} “{1}”.");
            SafeAddTranslation(englishTranslations, "SummaryMove", "Moves the files from {0} “{1}” to {2} “{3}”.");
            SafeAddTranslation(englishTranslations, "ConsequenceCopy", "Nothing at the destination is deleted.");
            SafeAddTranslation(englishTranslations, "ConsequenceMirror", "Files that exist only at the destination will be deleted.");
            SafeAddTranslation(englishTranslations, "ConsequenceMove", "The files disappear from the source.");
            SafeAddTranslation(englishTranslations, "StorageKindOneDrive", "Microsoft OneDrive");
            SafeAddTranslation(englishTranslations, "StorageKindGoogleDrive", "Google Drive");
            SafeAddTranslation(englishTranslations, "StorageKindDropbox", "Dropbox cloud storage");
            SafeAddTranslation(englishTranslations, "StorageKindBox", "Box cloud storage");
            SafeAddTranslation(englishTranslations, "StorageKindPcloud", "pCloud storage");
            SafeAddTranslation(englishTranslations, "StorageKindMega", "MEGA cloud storage");
            SafeAddTranslation(englishTranslations, "StorageKindOpenDrive", "OpenDrive cloud storage");
            SafeAddTranslation(englishTranslations, "StorageKindSeafile", "Seafile storage");
            SafeAddTranslation(englishTranslations, "StorageKindB2", "Backblaze B2 storage");
            SafeAddTranslation(englishTranslations, "StorageKindNetworkShare", "Network share (NAS)");
            SafeAddTranslation(englishTranslations, "StorageKindSftp", "Secure file server (SFTP)");
            SafeAddTranslation(englishTranslations, "StorageKindFtp", "File server (FTP)");
            SafeAddTranslation(englishTranslations, "StorageKindWebdav", "Web folder (WebDAV)");
            SafeAddTranslation(englishTranslations, "StorageKindHttp", "Folder on a website");
            SafeAddTranslation(englishTranslations, "StorageKindCrypt", "Encrypted folder");
            SafeAddTranslation(englishTranslations, "StorageKindCombine", "Several places in one");
            SafeAddTranslation(englishTranslations, "StorageKindUnion", "Merged storage");
            SafeAddTranslation(englishTranslations, "StorageKindAlias", "Shortcut to a folder");
            SafeAddTranslation(englishTranslations, "StorageKindLocal", "This PC");
            SafeAddTranslation(englishTranslations, "StorageKindOther", "Storage location");
            SafeAddTranslation(englishTranslations, "StorageLede", "These are the places DriveSync copies to and from.");
            SafeAddTranslation(englishTranslations, "AddStorage", "Add a storage location");
            SafeAddTranslation(englishTranslations, "RemoteConnected", "Connected");
            SafeAddTranslation(englishTranslations, "RemoteChecking", "Checking...");
            SafeAddTranslation(englishTranslations, "RemoteRowActions", "More actions");
            SafeAddTranslation(englishTranslations, "SignInNow", "Sign in");
            SafeAddTranslation(englishTranslations, "NoStorageYet", "No storage locations yet. Add one to get started.");

            // Signing out of an account and attaching a different one
            SafeAddTranslation(englishTranslations, "SigningOut", "Signing out...");
            SafeAddTranslation(englishTranslations, "NoAccountToSignOut", "{0} has no account of its own to sign out of: it uses the other locations you have already set up.");
            SafeAddTranslation(englishTranslations, "SignInUsesEdit", "{0} signs in with a user name and password. Use Edit... to enter a different account.");
            SafeAddTranslation(englishTranslations, "ConfirmSignOutCredentials", "Sign out of {0}? Its user name and password are cleared. The location stays in the list, so you can enter a different account with Edit...");
            SafeAddTranslation(englishTranslations, "RemoteSignedOutCredentialsDetail", "Signed out of {0}. Use Edit... to enter a different account.");
            SafeAddTranslation(englishTranslations, "SignedOutCannotTest", "{0} is signed out. Attach an account to it before using it.");
            SafeAddTranslation(englishTranslations, "RemoteTypeOpenDrive", "OpenDrive");
            SafeAddTranslation(englishTranslations, "RemoteTypeOpenDriveDescription", "OpenDrive cloud storage. You sign in with a user name and password.");

            // Account management: sign out, edit, second accounts
            SafeAddTranslation(englishTranslations, "EditRemote", "Edit...");
            SafeAddTranslation(englishTranslations, "SignOutRemote", "Sign out");
            SafeAddTranslation(englishTranslations, "EditRemoteTitle", "Edit a storage location");
            SafeAddTranslation(englishTranslations, "SaveChanges", "Save");
            SafeAddTranslation(englishTranslations, "SavingRemote", "Saving...");
            SafeAddTranslation(englishTranslations, "RemoteUpdated", "Updated {0}");
            SafeAddTranslation(englishTranslations, "RemoteTypeNotEditable", "This kind of location ({0}) cannot be edited here.");
            SafeAddTranslation(englishTranslations, "EditNotSupportedForSignIn", "This location signs in through your browser. Use Sign out, then Sign in again, to switch account.");
            SafeAddTranslation(englishTranslations, "ConfirmSignOut", "Sign out of {0}? The location stays in the list and you can sign back in with any account.");
            SafeAddTranslation(englishTranslations, "RemoteSignedOut", "Signed out");
            SafeAddTranslation(englishTranslations, "RemoteSignedOutDetail", "Signed out of {0}. Use Sign in again to connect an account.");
            SafeAddTranslation(englishTranslations, "WaitingForSignIn", "Your browser has opened. Sign in with the account you want to use...");
            SafeAddTranslation(englishTranslations, "SignInExplain", "When you press Create, your browser opens so you can sign in. Whichever account you approve is the one this location will use, so you can add a second account of the same provider this way.");
            SafeAddTranslation(englishTranslations, "FieldEmail", "Email address");
            SafeAddTranslation(englishTranslations, "RemoteTypeOneDrive", "OneDrive");
            SafeAddTranslation(englishTranslations, "RemoteTypeOneDriveDescription", "Microsoft OneDrive. You sign in with your Microsoft account.");
            SafeAddTranslation(englishTranslations, "RemoteTypeGoogleDrive", "Google Drive");
            SafeAddTranslation(englishTranslations, "RemoteTypeGoogleDriveDescription", "Google Drive. You sign in with your Google account.");
            SafeAddTranslation(englishTranslations, "RemoteTypeDropbox", "Dropbox");
            SafeAddTranslation(englishTranslations, "RemoteTypeDropboxDescription", "Dropbox. You sign in with your Dropbox account.");
            SafeAddTranslation(englishTranslations, "RemoteTypeBox", "Box");
            SafeAddTranslation(englishTranslations, "RemoteTypeBoxDescription", "Box cloud storage.");
            SafeAddTranslation(englishTranslations, "RemoteTypePcloud", "pCloud");
            SafeAddTranslation(englishTranslations, "RemoteTypePcloudDescription", "pCloud storage.");
            SafeAddTranslation(englishTranslations, "RemoteTypeMega", "MEGA");
            SafeAddTranslation(englishTranslations, "RemoteTypeMegaDescription", "MEGA cloud storage. Signs in with your email address and password.");
            SafeAddTranslation(englishTranslations, "BackToMainScreen", "Back to the main screen (Alt+Home)");

            // Storage location manager
            SafeAddTranslation(englishTranslations, "RemoteManagerTitle", "Storage locations");
            SafeAddTranslation(englishTranslations, "ManageRemotes", "Storage");
            SafeAddTranslation(englishTranslations, "AddRemote", "Add...");
            SafeAddTranslation(englishTranslations, "TestRemote", "Test");
            SafeAddTranslation(englishTranslations, "ReconnectRemote", "Sign in again");
            SafeAddTranslation(englishTranslations, "RemoteCreated", "Created {0}");
            SafeAddTranslation(englishTranslations, "RemoteDeleted", "Removed {0}");
            SafeAddTranslation(englishTranslations, "TestingNamedRemote", "Testing {0}...");
            SafeAddTranslation(englishTranslations, "RemoteReachable", "Working");
            SafeAddTranslation(englishTranslations, "RemoteUnreachable", "Not reachable");
            SafeAddTranslation(englishTranslations, "RemoteTestOk", "{0} is working.");
            SafeAddTranslation(englishTranslations, "ReconnectPrompt", "Open your browser to sign in for {0}? Whichever account you approve there becomes the one this location uses.");
            SafeAddTranslation(englishTranslations, "ReconnectWaiting", "Waiting for you to finish signing in...");
            SafeAddTranslation(englishTranslations, "ConfirmDeleteRemote", "Remove {0}? This only removes it from DriveSync. Nothing stored there is deleted.");

            // Remote manager: creating storage locations from the GUI
            SafeAddTranslation(englishTranslations, "AddRemoteTitle", "Add a storage location");
            SafeAddTranslation(englishTranslations, "FieldRemoteType", "Type");
            SafeAddTranslation(englishTranslations, "FieldRemoteName", "Name");
            SafeAddTranslation(englishTranslations, "CreateRemote", "Create");
            SafeAddTranslation(englishTranslations, "CreatingRemote", "Creating...");
            SafeAddTranslation(englishTranslations, "TestingRemote", "Testing the connection...");
            SafeAddTranslation(englishTranslations, "RemoteNameRequired", "Please enter a name.");
            SafeAddTranslation(englishTranslations, "RemoteNameInvalid", "A name can contain letters, numbers, spaces and _ - . + @ only, and cannot begin with a dash or space.");
            SafeAddTranslation(englishTranslations, "RemoteNameTaken", "That name is already in use.");
            SafeAddTranslation(englishTranslations, "FieldRequired", "{0} is required.");
            SafeAddTranslation(englishTranslations, "RemoteCreateFailed", "Could not create it: {0}");
            SafeAddTranslation(englishTranslations, "RemoteCreatedButUnreachable", "Created, but it could not be reached: {0}");
            SafeAddTranslation(englishTranslations, "GeneratePassword", "Generate");
            SafeAddTranslation(englishTranslations, "RemoteTypeCrypt", "Encrypted vault");
            SafeAddTranslation(englishTranslations, "RemoteTypeCryptDescription", "Stores files inside another location, with contents and file names encrypted. The provider cannot read anything you put here.");
            SafeAddTranslation(englishTranslations, "RemoteTypeCombine", "Several locations as one");
            SafeAddTranslation(englishTranslations, "RemoteTypeCombineDescription", "Shows several storage locations together as a single folder tree, each one appearing as a subfolder.");
            SafeAddTranslation(englishTranslations, "RemoteTypeAlias", "Shortcut to a folder");
            SafeAddTranslation(englishTranslations, "RemoteTypeAliasDescription", "A short name for a folder you use often, so you do not have to browse to it every time.");
            SafeAddTranslation(englishTranslations, "RemoteTypeSftp", "SFTP (SSH)");
            SafeAddTranslation(englishTranslations, "RemoteTypeSftpDescription", "A server or NAS reachable over SSH. More secure than a network share when connecting from outside your home.");
            SafeAddTranslation(englishTranslations, "RemoteTypeWebdav", "Nextcloud / WebDAV");
            SafeAddTranslation(englishTranslations, "RemoteTypeWebdavDescription", "A Nextcloud, ownCloud or other WebDAV server.");
            SafeAddTranslation(englishTranslations, "RemoteTypeFtp", "FTP server");
            SafeAddTranslation(englishTranslations, "RemoteTypeFtpDescription", "A plain FTP server.");
            SafeAddTranslation(englishTranslations, "RemoteTypeB2", "Backblaze B2");
            SafeAddTranslation(englishTranslations, "RemoteTypeB2Description", "Low cost cloud storage intended for backups. Needs an application key from your Backblaze account.");
            SafeAddTranslation(englishTranslations, "RemoteTypeSmb", "Network share (SMB)");
            SafeAddTranslation(englishTranslations, "RemoteTypeSmbDescription", "A shared folder on a NAS or another PC on your network.");
            SafeAddTranslation(englishTranslations, "FieldStoreInside", "Store inside");
            SafeAddTranslation(englishTranslations, "FieldPointsAt", "Points at");
            SafeAddTranslation(englishTranslations, "FieldFolder", "Folder");
            SafeAddTranslation(englishTranslations, "FieldPassword", "Password");
            SafeAddTranslation(englishTranslations, "FieldPasswordHint", "If this password is lost, the files cannot be recovered. Save it somewhere safe before you sync anything.");
            SafeAddTranslation(englishTranslations, "FieldSalt", "Salt (optional)");
            SafeAddTranslation(englishTranslations, "FieldSaltHint", "Extra protection. Leave empty unless you need a second vault that cannot read the first.");
            SafeAddTranslation(englishTranslations, "FieldFilenameEncryption", "File names");
            SafeAddTranslation(englishTranslations, "FilenameEncStandard", "Encrypted (recommended)");
            SafeAddTranslation(englishTranslations, "FilenameEncObfuscate", "Scrambled");
            SafeAddTranslation(englishTranslations, "FilenameEncOff", "Left readable");
            SafeAddTranslation(englishTranslations, "FieldIncludeRemotes", "Include these");
            SafeAddTranslation(englishTranslations, "FieldHost", "Server address");
            SafeAddTranslation(englishTranslations, "FieldUser", "Username");
            SafeAddTranslation(englishTranslations, "FieldPort", "Port");
            SafeAddTranslation(englishTranslations, "FieldKeyFile", "SSH key file (optional)");
            SafeAddTranslation(englishTranslations, "FieldKeyFileHint", "Use a key file instead of a password. Leave empty to use a password.");
            SafeAddTranslation(englishTranslations, "FieldSftpPasswordHint", "Leave empty if you are using a key file.");
            SafeAddTranslation(englishTranslations, "FieldUrl", "Server URL");
            SafeAddTranslation(englishTranslations, "FieldVendor", "Server software");
            SafeAddTranslation(englishTranslations, "VendorNextcloud", "Nextcloud");
            SafeAddTranslation(englishTranslations, "VendorOwncloud", "ownCloud");
            SafeAddTranslation(englishTranslations, "VendorSharepoint", "SharePoint");
            SafeAddTranslation(englishTranslations, "VendorOther", "Other");
            SafeAddTranslation(englishTranslations, "FieldB2KeyId", "Application key ID");
            SafeAddTranslation(englishTranslations, "FieldB2Key", "Application key");
            SafeAddTranslation(englishTranslations, "TaskNeedsAdminRights", "This trigger needs administrator rights. Run DriveSync as administrator, or pick a different trigger.");

            // Task Scheduler capabilities added to the scheduling window
            SafeAddTranslation(englishTranslations, "AtLogonOption", "At logon");
            SafeAddTranslation(englishTranslations, "AtStartupOption", "At startup");
            SafeAddTranslation(englishTranslations, "WhenIdleOption", "When idle");
            SafeAddTranslation(englishTranslations, "OnRegistrationOption", "When the task is created");
            SafeAddTranslation(englishTranslations, "EveryLabel", "every");
            SafeAddTranslation(englishTranslations, "RepeatTaskEvery", "Repeat the task every");
            SafeAddTranslation(englishTranslations, "ExpiresOn", "Stop scheduling after");
            SafeAddTranslation(englishTranslations, "StopOnIdleEnd", "Stop if the computer stops being idle");
            SafeAddTranslation(englishTranslations, "RestartOnIdle", "Restart when idle resumes");
            SafeAddTranslation(englishTranslations, "RunHighestPrivileges", "Run with highest privileges");
            SafeAddTranslation(englishTranslations, "TaskPriority", "Task priority");
            SafeAddTranslation(englishTranslations, "PriorityBelowNormal", "Below normal (recommended)");
            SafeAddTranslation(englishTranslations, "PriorityNormal", "Normal");
            SafeAddTranslation(englishTranslations, "PriorityLow", "Low");
            SafeAddTranslation(englishTranslations, "PriorityHigh", "High");
            SafeAddTranslation(englishTranslations, "RestartOnFailure", "If the task fails, restart it");
            SafeAddTranslation(englishTranslations, "DeleteExpiredTask", "Delete the task once it expires");
            SafeAddTranslation(englishTranslations, "DurationIndefinite", "indefinitely");
            SafeAddTranslation(englishTranslations, "MinutesShort", "min");
            SafeAddTranslation(englishTranslations, "HoursShort", "h");
            SafeAddTranslation(englishTranslations, "DaysShort", "day");
            SafeAddTranslation(englishTranslations, "TimesShort", "times");

            // Toast notifications
            SafeAddTranslation(englishTranslations, "NotifySyncCompleteTitle", "Sync complete");
            SafeAddTranslation(englishTranslations, "NotifySyncFailedTitle", "Sync failed");
            SafeAddTranslation(englishTranslations, "NotifyScheduledFailedTitle", "Scheduled sync failed");
            SafeAddTranslation(englishTranslations, "NotifyScheduledFailedBody", "{0} scheduled sync(s) failed: {1}");
            SafeAddTranslation(englishTranslations, "ShowNotifications", "Show notifications");
            SafeAddTranslation(englishTranslations, "NotificationSettings", "Notification settings");

            // Keys that views ask for but which were never defined,
            // so the UI displayed the raw key name instead of a label.
            SafeAddTranslation(englishTranslations, "Success", "Success");
            SafeAddTranslation(englishTranslations, "ScheduledTaskCreatedSuccessfully", "Scheduled task {0} was created successfully.");
            SafeAddTranslation(englishTranslations, "SyncComplete", "Sync complete");
            SafeAddTranslation(englishTranslations, "InvalidStartTime", "Please enter a valid start time.");
            SafeAddTranslation(englishTranslations, "PleaseSelectValidStartDate", "Please select a valid start date.");
            SafeAddTranslation(englishTranslations, "ConnectionTimeoutTooltip", "Maximum time to wait for a connection");
            SafeAddTranslation(englishTranslations, "RetryCountTooltip", "How many times to retry a failed transfer");
            SafeAddTranslation(englishTranslations, "CopyLog", "Copy log");
            SafeAddTranslation(englishTranslations, "Export", "Export");
            SafeAddTranslation(englishTranslations, "FontSize", "Font size");
            SafeAddTranslation(englishTranslations, "UseFastList", "Use fast list");
            SafeAddTranslation(englishTranslations, "ScheduledTasksTitle", "Scheduled syncs");
            SafeAddTranslation(englishTranslations, "ManageSchedules", "Schedules");
            SafeAddTranslation(englishTranslations, "TaskRefresh", "Refresh");
            SafeAddTranslation(englishTranslations, "TaskRunNow", "Run now");
            SafeAddTranslation(englishTranslations, "TaskEnable", "Enable");
            SafeAddTranslation(englishTranslations, "TaskDisable", "Disable");
            SafeAddTranslation(englishTranslations, "TaskDelete", "Delete");
            SafeAddTranslation(englishTranslations, "TaskOpenLog", "Open log");
            SafeAddTranslation(englishTranslations, "TaskNextRun", "Next run:");
            SafeAddTranslation(englishTranslations, "TaskLastRun", "Last run:");
            SafeAddTranslation(englishTranslations, "TaskStatus", "Status:");
            SafeAddTranslation(englishTranslations, "TaskLastResult", "Result:");
            SafeAddTranslation(englishTranslations, "NoScheduledTasks", "No scheduled syncs yet");
            SafeAddTranslation(englishTranslations, "TaskCountLabel", "{0} scheduled sync(s)");
            SafeAddTranslation(englishTranslations, "TaskStateReady", "Ready");
            SafeAddTranslation(englishTranslations, "TaskStateRunning", "Running");
            SafeAddTranslation(englishTranslations, "TaskStateDisabled", "Disabled");
            SafeAddTranslation(englishTranslations, "TaskStateQueued", "Queued");
            SafeAddTranslation(englishTranslations, "TaskStateUnknown", "Unknown");
            SafeAddTranslation(englishTranslations, "TaskResultSuccess", "Succeeded");
            SafeAddTranslation(englishTranslations, "TaskResultNeverRun", "Never run");
            SafeAddTranslation(englishTranslations, "TaskResultTerminated", "Stopped");
            SafeAddTranslation(englishTranslations, "TaskResultFailed", "Failed ({0})");
            SafeAddTranslation(englishTranslations, "TaskListFailed", "Could not read scheduled tasks: {0}");
            SafeAddTranslation(englishTranslations, "TaskNotFound", "That scheduled sync no longer exists.");
            SafeAddTranslation(englishTranslations, "TaskStarted", "Started: {0}");
            SafeAddTranslation(englishTranslations, "TaskEnabled", "Enabled: {0}");
            SafeAddTranslation(englishTranslations, "TaskDisabled", "Disabled: {0}");
            SafeAddTranslation(englishTranslations, "TaskDeleted", "Deleted: {0}");
            SafeAddTranslation(englishTranslations, "ConfirmDeleteTask", "Delete this scheduled sync?\n\n{0}");
            SafeAddTranslation(englishTranslations, "TaskLogMissing", "No log file yet - the schedule has not run.");

            // Scheduled sync Conditions and Settings tabs: these existed only in
            // Hungarian, so the English UI showed the raw key names instead of labels.
            SafeAddTranslation(englishTranslations, "TaskSettingsSection", "Task settings");
            SafeAddTranslation(englishTranslations, "DisableTask", "Disable the task");
            SafeAddTranslation(englishTranslations, "HiddenTask", "Hidden task");
            SafeAddTranslation(englishTranslations, "StopAfter", "Stop after");
            SafeAddTranslation(englishTranslations, "Minutes", "minutes");
            SafeAddTranslation(englishTranslations, "InstanceHandlingSection", "Instance handling");
            SafeAddTranslation(englishTranslations, "IfTaskRunning", "If the task is already running");
            SafeAddTranslation(englishTranslations, "QueueInstances", "Queue a new instance");
            SafeAddTranslation(englishTranslations, "StopExistingInstances", "Stop the existing instance");
            SafeAddTranslation(englishTranslations, "IgnoreNewInstances", "Do not start a new instance");
            SafeAddTranslation(englishTranslations, "ParallelInstances", "Run a new instance in parallel");
            SafeAddTranslation(englishTranslations, "IdleSettingsSection", "Idle settings");
            SafeAddTranslation(englishTranslations, "RunOnlyIfIdle", "Run only when the computer is idle");
            SafeAddTranslation(englishTranslations, "IdleDuration", "Idle duration");
            SafeAddTranslation(englishTranslations, "AdditionalSettingsSection", "Additional settings");
            SafeAddTranslation(englishTranslations, "StartWhenMissed", "Run as soon as possible after a missed start");
            SafeAddTranslation(englishTranslations, "AllowDemandStart", "Allow the task to be run on demand");
            SafeAddTranslation(englishTranslations, "BrowserFullScreen", "Full screen (F11)");
            SafeAddTranslation(englishTranslations, "BrowserExitFullScreen", "Exit full screen (Esc)");
            SafeAddTranslation(englishTranslations, "BrowserLoadingPreview", "Loading preview...");
            SafeAddTranslation(englishTranslations, "BrowserSortBy", "Sort by");
            SafeAddTranslation(englishTranslations, "BrowserSortName", "Name");
            SafeAddTranslation(englishTranslations, "BrowserSortSize", "Size");
            SafeAddTranslation(englishTranslations, "BrowserSortModified", "Modified");
            SafeAddTranslation(englishTranslations, "BrowserSortType", "Type");
            SafeAddTranslation(englishTranslations, "BrowserDetailType", "Type");
            SafeAddTranslation(englishTranslations, "BrowserDetailSize", "Size");
            SafeAddTranslation(englishTranslations, "BrowserDetailModified", "Modified");
            SafeAddTranslation(englishTranslations, "BrowserDetailPath", "Path");
            SafeAddTranslation(englishTranslations, "BrowserSelectionLabel", "Selected:");
            SafeAddTranslation(englishTranslations, "KindFolder", "Folder");
            SafeAddTranslation(englishTranslations, "KindImage", "Image");
            SafeAddTranslation(englishTranslations, "KindVideo", "Video");
            SafeAddTranslation(englishTranslations, "KindAudio", "Audio");
            SafeAddTranslation(englishTranslations, "KindDocument", "Document");
            SafeAddTranslation(englishTranslations, "KindArchive", "Archive");
            SafeAddTranslation(englishTranslations, "KindCode", "Code");
            SafeAddTranslation(englishTranslations, "KindText", "Text");
            SafeAddTranslation(englishTranslations, "KindOther", "File");

            SafeAddTranslation(englishTranslations, "AppearanceHeader", "Appearance");
            SafeAddTranslation(englishTranslations, "ThemeMode", "Theme Mode");
            SafeAddTranslation(englishTranslations, "FontSettings", "Font Settings");
            SafeAddTranslation(englishTranslations, "Language", "Language");
            SafeAddTranslation(englishTranslations, "English", "English");
            SafeAddTranslation(englishTranslations, "Hungarian", "Magyar");

            SafeAddTranslation(englishTranslations, "RcloneConfiguration", "Rclone Configuration");
            SafeAddTranslation(englishTranslations, "RcloneExecutablePath", "Rclone Executable Path");
            SafeAddTranslation(englishTranslations, "BrowseRclone", "Browse...");
            SafeAddTranslation(englishTranslations, "DefaultSyncMode", "Default Sync Mode");
            SafeAddTranslation(englishTranslations, "StartupBehavior", "Startup Behavior");
            SafeAddTranslation(englishTranslations, "LaunchAtStartup", "Start when I sign in to Windows");
            SafeAddTranslation(englishTranslations, "MinimizeToTray", "Minimize to Tray");
            SafeAddTranslation(englishTranslations, "RestartRequired", "Restart Required");

            SafeAddTranslation(englishTranslations, "PanelGeneral", "General");
            SafeAddTranslation(englishTranslations, "PanelInterface", "Interface");
            SafeAddTranslation(englishTranslations, "PanelSecurity", "Security");
            SafeAddTranslation(englishTranslations, "PanelSync", "Sync");
            SafeAddTranslation(englishTranslations, "PanelPerformance", "Performance");
            SafeAddTranslation(englishTranslations, "PanelAdvanced", "Advanced");

            SafeAddTranslation(englishTranslations, "ApplicationSettings", "Application Settings");
            SafeAddTranslation(englishTranslations, "Reset", "Reset");
            SafeAddTranslation(englishTranslations, "Cancel", "Cancel");
            SafeAddTranslation(englishTranslations, "SaveSettings", "Save Settings");

            SafeAddTranslation(englishTranslations, "FileEncryption", "File Encryption");
            SafeAddTranslation(englishTranslations, "EnableFileEncryption", "Enable File Encryption");
            SafeAddTranslation(englishTranslations, "EncryptionKey", "Encryption Key");
            SafeAddTranslation(englishTranslations, "GenerateKey", "Generate Key");
            SafeAddTranslation(englishTranslations, "Authentication", "Authentication");
            SafeAddTranslation(englishTranslations, "RequirePasswordOnStartup", "Require Password on Startup");
            SafeAddTranslation(englishTranslations, "RequirePasswordForSettings", "Require Password for Settings");
            SafeAddTranslation(englishTranslations, "RequirePasswordForManualSync", "Require Password for Manual Sync");
            SafeAddTranslation(englishTranslations, "ApplicationPassword", "Application Password");
            SafeAddTranslation(englishTranslations, "ResetPassword", "Reset Password");
            SafeAddTranslation(englishTranslations, "PasswordResetNote", "Note: If you forget the password, you will need to reinstall the application.");

            SafeAddTranslation(englishTranslations, "SyncBehavior", "Sync Behavior");
            SafeAddTranslation(englishTranslations, "EnableAutomaticSync", "Enable Automatic Sync");
            SafeAddTranslation(englishTranslations, "SyncInterval", "Sync Interval (Hours)");
            SafeAddTranslation(englishTranslations, "SyncOnStartup", "Sync on Application Startup");
            SafeAddTranslation(englishTranslations, "SyncOnShutdown", "Sync on Application Shutdown");

            SafeAddTranslation(englishTranslations, "FileFiltering", "File Filtering");
            SafeAddTranslation(englishTranslations, "ExcludedPaths", "Excluded Paths (comma-separated)");
            SafeAddTranslation(englishTranslations, "AllowedPaths", "Allowed Paths (comma-separated)");
            SafeAddTranslation(englishTranslations, "VerifyTransfers", "Verify Transfers");
            SafeAddTranslation(englishTranslations, "PreserveFileTimes", "Preserve File Timestamps");
            SafeAddTranslation(englishTranslations, "PreserveFilePermissions", "Preserve File Permissions");

            SafeAddTranslation(englishTranslations, "BandwidthThrottling", "Bandwidth Throttling");
            SafeAddTranslation(englishTranslations, "UploadLimit", "Upload Limit (KB/s)");
            SafeAddTranslation(englishTranslations, "DownloadLimit", "Download Limit (KB/s)");

            SafeAddTranslation(englishTranslations, "TransferSettings", "Transfer Settings");
            SafeAddTranslation(englishTranslations, "MaxParallelTransfers", "Max Parallel Transfers");
            SafeAddTranslation(englishTranslations, "EnableDirectoryCaching", "Enable Directory Caching");
            SafeAddTranslation(englishTranslations, "CacheExpiration", "Cache Expiration (Hours)");

            SafeAddTranslation(englishTranslations, "TransferSettings", "Transfer Settings");
            SafeAddTranslation(englishTranslations, "MaxParallelTransfers", "Max Parallel Transfers");
            SafeAddTranslation(englishTranslations, "ParallelTransfers", "Parallel Transfers");
            SafeAddTranslation(englishTranslations, "CheckWorkers", "Check Workers");
            SafeAddTranslation(englishTranslations, "BufferSize", "Buffer Size (MiB)");
            SafeAddTranslation(englishTranslations, "UseMemoryMapping", "Use Memory Mapping");
            SafeAddTranslation(englishTranslations, "BandwidthLimitMiBs", "Bandwidth Limit (MiB/s, 0 = unlimited)");
            SafeAddTranslation(englishTranslations, "CutoffMode", "Cutoff Mode");
            SafeAddTranslation(englishTranslations, "ErrorHandling", "Error Handling");
            SafeAddTranslation(englishTranslations, "RetryCount", "Retry Count");
            SafeAddTranslation(englishTranslations, "ConnectionTimeout", "Connection Timeout (seconds)");
            SafeAddTranslation(englishTranslations, "AdvancedTransferOptions", "Advanced Transfer Options");
            SafeAddTranslation(englishTranslations, "DisableDirectoryTraversal", "Disable Directory Traversal (--no-traverse)");
            SafeAddTranslation(englishTranslations, "PerformanceWarning", "These settings can significantly impact performance. Adjust with caution.");
            SafeAddTranslation(englishTranslations, "TransferSecurity", "Transfer Security");
            SafeAddTranslation(englishTranslations, "VerifyChecksumFlag", "Verify Checksum (--checksum)");
            SafeAddTranslation(englishTranslations, "CompareModTimeFlag", "Compare Mod-time (--ignore-times)");
            SafeAddTranslation(englishTranslations, "VerifyTransfersFlag", "Verify Transfers (--size-only)");
            SafeAddTranslation(englishTranslations, "SecurityPerformanceNote", "These settings affect sync performance. Enable verification options only when needed.");

            // Operation flags and tooltips
            SafeAddTranslation(englishTranslations, "FastListFlag", "Fast List (--fast-list)");
            SafeAddTranslation(englishTranslations, "FastListTooltip", "Use recursive list if available. Uses more memory but fewer transactions.");
            SafeAddTranslation(englishTranslations, "UseServerModTimeFlag", "Use Server ModTime (--use-server-modtime)");
            SafeAddTranslation(englishTranslations, "UseServerModTimeTooltip", "Use server modified time instead of object metadata");
            SafeAddTranslation(englishTranslations, "CheckAccessFlag", "Check Access (--check-access)");
            SafeAddTranslation(englishTranslations, "CheckAccessTooltip", "Check whether the source and destination have proper access permissions");
            SafeAddTranslation(englishTranslations, "CreateEmptyDirsFlag", "Create Empty Source Dirs (--create-empty-src-dirs)");
            SafeAddTranslation(englishTranslations, "CreateEmptyDirsTooltip", "Create empty source directories on destination");

            // Security-related translations
            SafeAddTranslation(englishTranslations, "VerifyChecksumTooltip", "Skip based on checksum & size, not mod-time & size");
            SafeAddTranslation(englishTranslations, "CompareModTimeTooltip", "Compare modification times for file changes");
            SafeAddTranslation(englishTranslations, "VerifyTransfersTooltip", "Skip based on sizes only, not mod-time");

            // Sync behavior translations
            SafeAddTranslation(englishTranslations, "DeleteEmptySourceDirsFlag", "Delete Empty Source Dirs (--delete-empty-src-dirs)");
            SafeAddTranslation(englishTranslations, "DeleteEmptySourceDirsTooltip", "Delete empty source directories after sync");
            SafeAddTranslation(englishTranslations, "IgnoreExistingFlag", "Ignore Existing (--ignore-existing)");
            SafeAddTranslation(englishTranslations, "IgnoreExistingTooltip", "Skip all files that exist on destination");
            SafeAddTranslation(englishTranslations, "CompareSizeOnlyFlag", "Compare Size Only (--size-only)");
            SafeAddTranslation(englishTranslations, "CompareSizeOnlyTooltip", "Skip based on sizes only, not mod-time");
            SafeAddTranslation(englishTranslations, "PreservePermissionsFlag", "Preserve Permissions (--perms)");
            SafeAddTranslation(englishTranslations, "PreservePermissionsTooltip", "Preserve file permissions when possible");
            SafeAddTranslation(englishTranslations, "PreserveTimestampsFlag", "Preserve Timestamps (--times)");
            SafeAddTranslation(englishTranslations, "PreserveTimestampsTooltip", "Preserve file modification times");
            SafeAddTranslation(englishTranslations, "ExcludedPathsTooltip", "Comma-separated list of paths to exclude (e.g., *.tmp, cache/*)");
            SafeAddTranslation(englishTranslations, "AllowedPathsTooltip", "Comma-separated list of paths to include (e.g., *.jpg, docs/*)");
            SafeAddTranslation(englishTranslations, "FilterSyntaxNote", "Use rclone filter syntax (e.g., *.tmp, folder/*, !important.txt)");

            // Performance settings translations
            SafeAddTranslation(englishTranslations, "ParallelTransfersTooltip", "Number of file transfers to run in parallel");
            SafeAddTranslation(englishTranslations, "CheckWorkersTooltip", "Number of workers for checking");
            SafeAddTranslation(englishTranslations, "BufferSizeTooltip", "Buffer size for copying files");
            SafeAddTranslation(englishTranslations, "UseMemoryMappingTooltip", "Use memory mapping for reads if possible");
            SafeAddTranslation(englishTranslations, "BandwidthLimitTooltip", "Set bandwidth limit in MiB/s (0 for unlimited)");
            SafeAddTranslation(englishTranslations, "CutoffModeTooltip", "How to handle bandwidth limit");
            SafeAddTranslation(englishTranslations, "CutoffModeHard", "Hard");
            SafeAddTranslation(englishTranslations, "CutoffModeSoft", "Soft");
            SafeAddTranslation(englishTranslations, "BandwidthControl", "Bandwidth Control");

            SafeAddTranslation(englishTranslations, "LanguageNoteRestart", "Note: Application will use selected language after restart");

            // In AddEnglishTranslations method
            SafeAddTranslation(englishTranslations, "DisableDirectoryTraversalTooltip", "Don't traverse destination file system on copy");

            SafeAddTranslation(englishTranslations, "SyncHistory", "Sync History");
            SafeAddTranslation(englishTranslations, "NoSyncHistoryAvailable", "No sync history available.");

            SafeAddTranslation(englishTranslations, "ProgressPercentage", "{0}% complete");
            SafeAddTranslation(englishTranslations, "StartingSync", "Starting sync...");
            SafeAddTranslation(englishTranslations, "PreparingToSync", "Preparing to sync...");
            SafeAddTranslation(englishTranslations, "SyncInitializing", "INITIALIZING");
            SafeAddTranslation(englishTranslations, "SyncCompleted", "Sync completed");
            SafeAddTranslation(englishTranslations, "SyncCompletedSuccess", "Sync completed successfully");
            SafeAddTranslation(englishTranslations, "SyncCancelled", "Sync operation cancelled.");
            SafeAddTranslation(englishTranslations, "SyncFailed", "Sync failed: {0}");
            SafeAddTranslation(englishTranslations, "CalculatingProgress", "Calculating...");
            SafeAddTranslation(englishTranslations, "CalculatingTime", "Calculating time...");
            SafeAddTranslation(englishTranslations, "ZeroSpeed", "0 B/s");
            SafeAddTranslation(englishTranslations, "InvalidSourceTarget", "Please select valid source and target settings.");
            SafeAddTranslation(englishTranslations, "WaitingForSync", "Waiting for sync...");
            SafeAddTranslation(englishTranslations, "TransferSpeed", "Transfer Speed");
            SafeAddTranslation(englishTranslations, "TimeRemaining", "Time Remaining");

            // Standardized Operation Translations
            SafeAddTranslation(englishTranslations, "CheckOperation", "Checking files");
            SafeAddTranslation(englishTranslations, "CopyOperation", "Copying files");
            SafeAddTranslation(englishTranslations, "DeleteOperation", "Deleting files");
            SafeAddTranslation(englishTranslations, "SkipOperation", "Skipping files");
            SafeAddTranslation(englishTranslations, "MoveOperation", "Moving files");


            SafeAddTranslation(englishTranslations, "FileVerificationCheck", "File verification check: {0}");
            SafeAddTranslation(englishTranslations, "NoFilesToTransfer", "No files to transfer");

            // Standardized Status Translations
            SafeAddTranslation(englishTranslations, "ScanningOperation", "SCANNING");
            SafeAddTranslation(englishTranslations, "SyncOperation", "SYNC");
            SafeAddTranslation(englishTranslations, "ScanningForChanges", "Scanning for changes...");

            SafeAddTranslation(englishTranslations, "TimeLeft", "{0} left");
            SafeAddTranslation(englishTranslations, "PercentComplete", "{0}% complete");

            SafeAddTranslation(englishTranslations, "FileDeleted", "Deleted:");

            SafeAddTranslation(englishTranslations, "FileLabel", "File");
            SafeAddTranslation(englishTranslations, "DateLabel", "Date");
        }

        private void AddHungarianTranslations()
        {
            // Global and Common Elements
            SafeAddTranslation(hungarianTranslations, "ApplicationTitle", "DriveSync");
            SafeAddTranslation(hungarianTranslations, "Settings", "Beállítások");
            SafeAddTranslation(hungarianTranslations, "Schedule", "Ütemezés");
            SafeAddTranslation(hungarianTranslations, "Browse", "Tallózás...");
            SafeAddTranslation(hungarianTranslations, "Cancel", "Mégse");
            SafeAddTranslation(hungarianTranslations, "Save", "Mentés");
            SafeAddTranslation(hungarianTranslations, "CreateTask", "Létrehozás");

            // Main Window
            SafeAddTranslation(hungarianTranslations, "SyncConfiguration", "Szinkronizálási beállítások");
            SafeAddTranslation(hungarianTranslations, "Source", "Forrás");
            SafeAddTranslation(hungarianTranslations, "Target", "Cél");
            SafeAddTranslation(hungarianTranslations, "SyncMode", "Szinkronizálási mód");
            SafeAddTranslation(hungarianTranslations, "SyncNow", "Szinkronizálás most");
            SafeAddTranslation(hungarianTranslations, "SyncHistory", "Szinkronizálási előzmények");
            SafeAddTranslation(hungarianTranslations, "SyncModeOption1", "Tükrözés");
            SafeAddTranslation(hungarianTranslations, "SyncModeOption2", "Másolás");
            SafeAddTranslation(hungarianTranslations, "SyncModeOption3", "Áthelyezés");
            SafeAddTranslation(hungarianTranslations, "StartTime", "Kezdési idő");

            // Remote loading status messages
            SafeAddTranslation(hungarianTranslations, "RemotesLoadedMessage", "{0} felhő tárhely betöltve");
            SafeAddTranslation(hungarianTranslations, "NoRemotesFound", "Nem találhatók felhő tárhelyek. Konfiguráljon rclone-t.");
            SafeAddTranslation(hungarianTranslations, "RemotesLoadError", "A tárhelyeket nem sikerült betölteni. Nyissa meg a Tárhelyek ablakot az ellenőrzéshez.");
            SafeAddTranslation(hungarianTranslations, "PleaseSelectSourceRemoteFirst", "Először válasszon forrás tárolót.");
            SafeAddTranslation(hungarianTranslations, "PleaseSelectTargetRemoteFirst", "Először válasszon céloldali tárolót.");
            SafeAddTranslation(hungarianTranslations, "SourceRemoteSelected", "Forrás tárhely kiválasztva: {0}");
            SafeAddTranslation(hungarianTranslations, "TargetRemoteSelected", "Cél tárhely kiválasztva: {0}");
            SafeAddTranslation(hungarianTranslations, "SelectedSourceRemote", "Kiválasztott forrás tárhely:");
            SafeAddTranslation(hungarianTranslations, "SelectedTargetRemote", "Kiválasztott cél tárhely:");
            SafeAddTranslation(hungarianTranslations, "SelectedSourcePath", "Forrás útvonal kiválasztva: {0}");
            SafeAddTranslation(hungarianTranslations, "SelectedTargetPath", "Cél útvonal kiválasztva: {0}");

            // Scheduled Sync Window
            SafeAddTranslation(hungarianTranslations, "ScheduleSyncTitle", "DriveSync Ütemezése");
            SafeAddTranslation(hungarianTranslations, "SourceRemote", "Forrás Remote");
            SafeAddTranslation(hungarianTranslations, "TargetRemote", "Cél Remote");
            SafeAddTranslation(hungarianTranslations, "StartDate", "Kezdés Dátuma");
            SafeAddTranslation(hungarianTranslations, "Repeat", "Ismétlés");

            // Repeat Options
            SafeAddTranslation(hungarianTranslations, "OneTimeSyncOption", "Egyszeri");
            SafeAddTranslation(hungarianTranslations, "DailySyncOption", "Napi szinkron");
            SafeAddTranslation(hungarianTranslations, "WeeklySyncOption", "Heti szinkron");
            SafeAddTranslation(hungarianTranslations, "MonthlySyncOption", "Havi szinkron");
            SafeAddTranslation(hungarianTranslations, "OneTime", "Egyszeri");
            SafeAddTranslation(hungarianTranslations, "Daily", "Naponta");
            SafeAddTranslation(hungarianTranslations, "Weekly", "Hetente");
            SafeAddTranslation(hungarianTranslations, "Monthly", "Havonta");

            // Tab Headers
            SafeAddTranslation(hungarianTranslations, "General", "Általános");
            SafeAddTranslation(hungarianTranslations, "Conditions", "Feltételek");
            SafeAddTranslation(hungarianTranslations, "Settings", "Beállítások");

            // Power and Idle Settings
            SafeAddTranslation(hungarianTranslations, "PowerSettingsSection", "Energiagazdálkodás");
            SafeAddTranslation(hungarianTranslations, "OnACPowerStart", "Csak hálózati tápellátás esetén");
            SafeAddTranslation(hungarianTranslations, "StopOnBattery", "Leállítás akkumulátorra váltáskor");
            SafeAddTranslation(hungarianTranslations, "WakeToRun", "Számítógép felébresztése futtatáshoz");
            SafeAddTranslation(hungarianTranslations, "IdleSettingsSection", "Tétlenségi beállítások");
            SafeAddTranslation(hungarianTranslations, "RunOnlyIfIdle", "Futtatás csak tétlen állapotban");
            SafeAddTranslation(hungarianTranslations, "IdleDuration", "Tétlenségi időtartam");
            SafeAddTranslation(hungarianTranslations, "Minutes", "perc");
            SafeAddTranslation(hungarianTranslations, "AdditionalSettingsSection", "További beállítások");
            SafeAddTranslation(hungarianTranslations, "StartWhenMissed", "Indítás kihagyás esetén");
            SafeAddTranslation(hungarianTranslations, "AllowDemandStart", "Igény szerinti indítás engedélyezése");

            // Network Settings
            SafeAddTranslation(hungarianTranslations, "NetworkSettingsSection", "Hálózati beállítások");
            SafeAddTranslation(hungarianTranslations, "RunOnlyIfNetworkAvailable", "Futtatás csak ha van hálózat");
            SafeAddTranslation(hungarianTranslations, "AnyNetwork", "Bármely hálózat");

            // Additional and Instance Handling
            SafeAddTranslation(hungarianTranslations, "ForceStopIfNotEnding", "Kényszerített leállítás, ha nem fejeződik be");

            SafeAddTranslation(hungarianTranslations, "TaskSettingsSection", "Feladat beállítások");
            SafeAddTranslation(hungarianTranslations, "DisableTask", "Feladat letiltása");
            SafeAddTranslation(hungarianTranslations, "HiddenTask", "Rejtett feladat");
            SafeAddTranslation(hungarianTranslations, "StopAfter", "Leállítás után");

            SafeAddTranslation(hungarianTranslations, "InstanceHandlingSection", "Példánykezelés");
            SafeAddTranslation(hungarianTranslations, "IfTaskRunning", "Ha a feladat már fut");

            // Instance Handling Options
            SafeAddTranslation(hungarianTranslations, "QueueInstances", "Sorba állítás");
            SafeAddTranslation(hungarianTranslations, "StopExistingInstances", "Meglévő leállítása");
            SafeAddTranslation(hungarianTranslations, "IgnoreNewInstances", "Új figyelmen kívül hagyása");
            SafeAddTranslation(hungarianTranslations, "ParallelInstances", "Párhuzamos");

            // Application Settings
            SafeAddTranslation(hungarianTranslations, "ApplicationSettings", "Alkalmazás Beállítások");
            SafeAddTranslation(hungarianTranslations, "RcloneExecutablePath", "Rclone Program Útvonala");
            SafeAddTranslation(hungarianTranslations, "DefaultSyncMode", "Alapértelmezett Sync");

            // Notification Settings Section
            SafeAddTranslation(hungarianTranslations, "NotificationSettings", "Értesítési Beállítások");
            SafeAddTranslation(hungarianTranslations, "ShowNotifications", "Értesítések Megjelenítése");
            SafeAddTranslation(hungarianTranslations, "EnableSound", "Hang Engedélyezése");
            SafeAddTranslation(hungarianTranslations, "SoundPath", "Hang Útvonala");

            // Bandwidth Throttling Section
            SafeAddTranslation(hungarianTranslations, "BandwidthThrottling", "Sávszélesség Korlátozás");
            SafeAddTranslation(hungarianTranslations, "UploadLimit", "Feltöltési Korlát");
            SafeAddTranslation(hungarianTranslations, "DownloadLimit", "Letöltési Korlát");

            // File Filters Section
            SafeAddTranslation(hungarianTranslations, "FileFilters", "Fájl Szűrők"); SafeAddTranslation(hungarianTranslations, "ExclusionPatterns", "Kizárási Minták");

            // User Interface Section
            SafeAddTranslation(hungarianTranslations, "UserInterface", "Felhasználói Felület");
            SafeAddTranslation(hungarianTranslations, "Theme", "Téma");
            SafeAddTranslation(hungarianTranslations, "FontSize", "Betűméret");

            // Advanced Options Section
            SafeAddTranslation(hungarianTranslations, "AdvancedOptions", "Speciális Beállítások");
            SafeAddTranslation(hungarianTranslations, "RetryCount", "Újrapróbálkozások Száma");
            SafeAddTranslation(hungarianTranslations, "ErrorReporting", "Hibajelentés");

            // Common Buttons and Labels
            SafeAddTranslation(hungarianTranslations, "Cancel", "Mégse");
            SafeAddTranslation(hungarianTranslations, "Save", "Mentés");

            // Theme Options
            // Theme values - make sure they're in the correct section and properly capitalized
            SafeAddTranslation(hungarianTranslations, "Light", "Világos");
            SafeAddTranslation(hungarianTranslations, "Dark", "Sötét");
            SafeAddTranslation(hungarianTranslations, "System", "Rendszer");

            // Sync Mode Values
            SafeAddTranslation(hungarianTranslations, "Mirror", "Tükrözés");
            SafeAddTranslation(hungarianTranslations, "Backup", "Biztonsági mentés");
            SafeAddTranslation(hungarianTranslations, "Move", "Áthelyezés");

            // Default Repeat
            SafeAddTranslation(hungarianTranslations, "DefaultRepeat", "Alapértelmezett Ismétlés");

            //SettingsWindow Dark and Light Theme translation 
            SafeAddTranslation(hungarianTranslations, "Light", "Világos");
            SafeAddTranslation(hungarianTranslations, "Dark", "Sötét");

            // Directory Browser Dialog translations
            SafeAddTranslation(hungarianTranslations, "SelectDirectoryFromRemote", "Könyvtár kiválasztása innen: {0}");
            SafeAddTranslation(hungarianTranslations, "SelectDirectory", "Könyvtár kiválasztása");
            SafeAddTranslation(hungarianTranslations, "LoadingDirectories", "Könyvtárak betöltése...");
            SafeAddTranslation(hungarianTranslations, "Select", "Kiválaszt");

            // Directory browser: navigation, thumbnails and preview pane
            SafeAddTranslation(hungarianTranslations, "BrowserBack", "Vissza");
            SafeAddTranslation(hungarianTranslations, "BrowserForward", "Előre");
            SafeAddTranslation(hungarianTranslations, "BrowserUp", "Egy szinttel feljebb");
            SafeAddTranslation(hungarianTranslations, "BrowserHome", "Gyökérkönyvtár");
            SafeAddTranslation(hungarianTranslations, "BrowserRefresh", "Frissítés");
            SafeAddTranslation(hungarianTranslations, "BrowserSearchPlaceholder", "Szűrés ebben a mappában...");
            SafeAddTranslation(hungarianTranslations, "BrowserToggleView", "Váltás rács és lista nézet között");
            SafeAddTranslation(hungarianTranslations, "BrowserShowFiles", "Fájlok mutatása");
            SafeAddTranslation(hungarianTranslations, "BrowserShowThumbnails", "Bélyegképek");
            SafeAddTranslation(hungarianTranslations, "BrowserEmptyFolder", "Nincs megjeleníthető elem");
            SafeAddTranslation(hungarianTranslations, "BrowserItemCount", "{0} mappa, {1} fájl");
            SafeAddTranslation(hungarianTranslations, "BrowserLoadFailed", "A mappa nem nyitható meg: {0}");
            SafeAddTranslation(hungarianTranslations, "BrowserPreviewHeader", "Előnézet");
            SafeAddTranslation(hungarianTranslations, "BrowserNoPreview", "Nincs elérhető előnézet");
            SafeAddTranslation(hungarianTranslations, "BrowserTooLargeForPreview", "Túl nagy az előnézethez");
            SafeAddTranslation(hungarianTranslations, "BrowserVideoNeedsFfmpeg", "Telepítsd az ffmpeg-et a videó bélyegképekhez");
            SafeAddTranslation(hungarianTranslations, "BrowserPlay", "Lejátszás");
            SafeAddTranslation(hungarianTranslations, "BrowserPause", "Szünet");
            SafeAddTranslation(hungarianTranslations, "BrowserStop", "Leállítás");
            SafeAddTranslation(hungarianTranslations, "BrowserMute", "Némítás");
            SafeAddTranslation(hungarianTranslations, "BrowserUnmute", "Hang be");
            SafeAddTranslation(hungarianTranslations, "BrowserOpeningStream", "Megnyitás...");
            SafeAddTranslation(hungarianTranslations, "BrowserPlaybackFailed", "Ez a videó itt nem játszható le");
            SafeAddTranslation(hungarianTranslations, "Error", "Hiba");
            SafeAddTranslation(hungarianTranslations, "UnexpectedErrorTitle", "Váratlan hiba");
            SafeAddTranslation(hungarianTranslations, "RemoteMissingMembers", "Hiányzó rész: {0}");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeLocalFolder", "Mappa ezen a gépen");
            SafeAddTranslation(hungarianTranslations, "TaskEdit", "Módosítás");
            SafeAddTranslation(hungarianTranslations, "RestoreDoneSetAside", "A(z) „{0}” alatt megőrzött fájlok visszamásolva. {1} útban lévő fájl előbb félrekerült ide: „{2}”.");
            SafeAddTranslation(hungarianTranslations, "RestoreCouldNotList", "Ezt a tárhelyet most nem sikerült megnyitni, ezért nem látszik, mi van rajta félretéve. {0}");
            SafeAddTranslation(hungarianTranslations, "RestoreIntoKeptFolder", "A félretett fájlok mappájába nem lehet visszaállítani. Azt a mappát válassza, amelyikbe a szinkronizálás írt.");
            SafeAddTranslation(hungarianTranslations, "RestorePointBeforeRestore", "Visszaállítás előtt, {0}");
            SafeAddTranslation(hungarianTranslations, "RestorePointSchedule", "Ütemezés: {0}");
            SafeAddTranslation(hungarianTranslations, "RestoreFailed", "A visszaállítás nem fejeződött be: {0}");
            SafeAddTranslation(hungarianTranslations, "RestoreOrigin", "Eredeti hely: {0} „{1}”");
            SafeAddTranslation(hungarianTranslations, "RestoreOriginUnknown", "Az eredeti hely nincs feljegyezve");
            SafeAddTranslation(hungarianTranslations, "RestoreOriginScheduled", "Eredeti hely: {0} „{1}” · ütemezés: {2}");
            SafeAddTranslation(hungarianTranslations, "TaskChooseFirst", "Előbb válasszon ki egy ütemezést.");
            SafeAddTranslation(hungarianTranslations, "KeepReplacedFor", "Megőrzés ideje");
            SafeAddTranslation(hungarianTranslations, "ScheduleOwnSettingsTab", "Ez az ütemezés");
            SafeAddTranslation(hungarianTranslations, "ConflictsTitle", "Mindkét helyen módosult");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeS3", "S3 tárhely (Amazon, Cloudflare R2, Wasabi és mások)");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeS3Description", "Hozzáférési kulccsal és titkos kulccsal elérhető objektumtár, ahogy az Amazon S3 és a hozzá hasonló szolgáltatások működnek.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeAzureBlob", "Azure Blob Storage");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeAzureBlobDescription", "Microsoft Azure tárhely, a tárfiók nevével és egyik hozzáférési kulcsával.");
            SafeAddTranslation(hungarianTranslations, "FieldS3Provider", "Szolgáltató");
            SafeAddTranslation(hungarianTranslations, "S3ProviderAws", "Amazon S3");
            SafeAddTranslation(hungarianTranslations, "S3ProviderCloudflare", "Cloudflare R2");
            SafeAddTranslation(hungarianTranslations, "S3ProviderWasabi", "Wasabi");
            SafeAddTranslation(hungarianTranslations, "S3ProviderMinio", "MinIO");
            SafeAddTranslation(hungarianTranslations, "S3ProviderDigitalOcean", "DigitalOcean Spaces");
            SafeAddTranslation(hungarianTranslations, "S3ProviderOther", "Egyéb S3 szolgáltatás");
            SafeAddTranslation(hungarianTranslations, "FieldAccessKeyId", "Hozzáférési kulcs azonosítója");
            SafeAddTranslation(hungarianTranslations, "FieldSecretAccessKey", "Titkos hozzáférési kulcs");
            SafeAddTranslation(hungarianTranslations, "FieldRegion", "Régió");
            SafeAddTranslation(hungarianTranslations, "FieldRegionHint", "Például eu-central-1. Hagyja üresen, ha a szolgáltató nem adott meg ilyet.");
            SafeAddTranslation(hungarianTranslations, "FieldEndpoint", "Végpont");
            SafeAddTranslation(hungarianTranslations, "FieldEndpointHint", "A szolgáltatótól kapott cím; az Amazon kivételével mindenhol kell. Amazonnál hagyja üresen.");
            SafeAddTranslation(hungarianTranslations, "FieldStorageAccount", "Tárfiók neve");
            SafeAddTranslation(hungarianTranslations, "FieldAccountKey", "Hozzáférési kulcs");
            SafeAddTranslation(hungarianTranslations, "StorageKindS3", "S3 tárhely");
            SafeAddTranslation(hungarianTranslations, "StorageKindAzure", "Azure tárhely");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeGeneric", "{0} (az rclone beállításai)");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeGenericDescription", "Ehhez a tárhelytípushoz ennek az alkalmazásnak nincs saját űrlapja, ezért a beállításai úgy jelennek meg, ahogy az rclone leírja őket (angolul). Ha egy jelszót üresen hagy, a mostani marad.");
            SafeAddTranslation(hungarianTranslations, "BackendDefaultHint", "Alapértelmezés: {0}.");
            SafeAddTranslation(hungarianTranslations, "BackendExamplesHint", "Például: {0}.");
            SafeAddTranslation(hungarianTranslations, "BackendDefaultChoice", "Alapértelmezett ({0})");
            SafeAddTranslation(hungarianTranslations, "BackendDefaultChoiceEmpty", "Alapértelmezett");
            SafeAddTranslation(hungarianTranslations, "MoveAction", "Áthelyezés...");
            SafeAddTranslation(hungarianTranslations, "CopyAction", "Másolás...");
            SafeAddTranslation(hungarianTranslations, "MoveTitle", "Áthelyezés");
            SafeAddTranslation(hungarianTranslations, "CopyTitle", "Másolás");
            SafeAddTranslation(hungarianTranslations, "TransferIntoItself", "A(z) „{0}” már ott van, vagy a választott mappa benne van. Válasszon másik mappát.");
            SafeAddTranslation(hungarianTranslations, "TransferReplaces", "Ott már {0} azonos nevű elem van, ezeket felülírja. Folytatja?");
            SafeAddTranslation(hungarianTranslations, "MovedMany", "{0} elem áthelyezve ide: „{1}”.");
            SafeAddTranslation(hungarianTranslations, "CopiedMany", "{0} elem átmásolva ide: „{1}”.");
            SafeAddTranslation(hungarianTranslations, "DeleteManyQuestion", "Törli ezt a(z) {0} fájlt?\n\nHogy utána visszaszerezhetők-e, a tárhelytől függ.");
            SafeAddTranslation(hungarianTranslations, "DeleteManyWithFoldersQuestion", "Törli ezt a(z) {0} elemet? A köztük lévő mappák mindenestül törlődnek.\n\nHogy utána bármi visszaszerezhető-e, a tárhelytől függ.");
            SafeAddTranslation(hungarianTranslations, "DeletedMany", "{0} elem törölve.");
            SafeAddTranslation(hungarianTranslations, "DownloadedMany", "{0} elem átmásolva erre a gépre.");
            SafeAddTranslation(hungarianTranslations, "UploadFolderAction", "Mappa hozzáadása");
            SafeAddTranslation(hungarianTranslations, "UploadFolderTitle", "Válassza ki a hozzáadandó mappát");
            SafeAddTranslation(hungarianTranslations, "UploadFolderMerges", "Itt már van „{0}” nevű elem. A mappa tartalma hozzá lesz adva, az azonos nevű fájlokat felülírva. Folytatja?");
            SafeAddTranslation(hungarianTranslations, "UploadedFolder", "A(z) „{0}” hozzáadva.");
            SafeAddTranslation(hungarianTranslations, "SearchSubfoldersAction", "Keresés az almappákban is");
            SafeAddTranslation(hungarianTranslations, "SearchFound", "{0} találat erre: „{1}”");
            SafeAddTranslation(hungarianTranslations, "LeaveSearchAction", "Vissza a mappához");
            SafeAddTranslation(hungarianTranslations, "LaunchAtStartupHint", "A DriveSync nem sokkal a bejelentkezés után megnyílik, anélkül, hogy minden alkalommal engedélyt kérne.");
            SafeAddTranslation(hungarianTranslations, "RefreshStorage", "Frissítés");
            SafeAddTranslation(hungarianTranslations, "ExcludeSystemFiles", "A rendszer által készített fájlok kihagyása (Thumbs.db, desktop.ini, lomtárak)");
            SafeAddTranslation(hungarianTranslations, "ExcludeTemporaryFiles", "Ideiglenes fájlok és a megnyitott dokumentumok zárolási fájljainak kihagyása");
            SafeAddTranslation(hungarianTranslations, "MaxFileSize", "Ennél nagyobb fájlok kihagyása");
            SafeAddTranslation(hungarianTranslations, "MaxFileSizeNone", "Nincs korlát");
            SafeAddTranslation(hungarianTranslations, "ConflictsLede", "Ezek a fájlok a legutóbbi azonosra hozás óta a(z) {0} és a(z) {1} helyen is megváltoztak. Egyik változat sem veszett el: az rclone mindkettőt megtartotta, .conflict1 ({0}) és .conflict2 ({1}) végződéssel. Válassza ki, melyiket tartja meg; az újabbat javasoljuk.");
            SafeAddTranslation(hungarianTranslations, "ConflictKeepBoth", "Mindkettő megtartása");
            SafeAddTranslation(hungarianTranslations, "ConflictKeepVersion", "A(z) {0} változata ({1})");
            SafeAddTranslation(hungarianTranslations, "ConflictApply", "Alkalmazás");
            SafeAddTranslation(hungarianTranslations, "ConflictsWorking", "Rendezés...");
            SafeAddTranslation(hungarianTranslations, "ConflictsDone", "{0} rendezve.");
            SafeAddTranslation(hungarianTranslations, "ConflictsSomeFailed", "{0} rendezve, {1} nem sikerült. Azoknak mindkét változata megvan még; a részletek a naplóban vannak.");
            SafeAddTranslation(hungarianTranslations, "SyncCompletedWithConflicts", "Kész, de {0} fájl mindkét helyen módosult.");
            SafeAddTranslation(hungarianTranslations, "TwoWayAllChangedTitle", "Minden fájl megváltozott");
            SafeAddTranslation(hungarianTranslations, "TwoWayAllChangedQuestion", "Az egyik oldalon az összes fájl megváltozott a legutóbbi azonosra hozás óta, ezért a biztonság kedvéért nem történt semmi. Ez lehet rendben, például egy kis mappában, ahol mindent szerkesztett, de jelentheti azt is, hogy az egyik oldal rossz helyre mutat vagy sérült.\n\nMégis folytatja?");
            SafeAddTranslation(hungarianTranslations, "TwoWayAllChangedReason", "az egyik oldalon minden fájl megváltozott, ezért a biztonság kedvéért nem történt semmi");
            SafeAddTranslation(hungarianTranslations, "ScheduleOwnSettingsSection", "Csak ehhez az ütemezéshez tartozó beállítások");
            SafeAddTranslation(hungarianTranslations, "ScheduleUseOwnSettings", "Saját beállítások használata");
            SafeAddTranslation(hungarianTranslations, "ScheduleUseOwnSettingsHint", "Ha be van jelölve, ezek lépnek az alkalmazás beállításai helyébe ennél az ütemezésnél. Minden más, például a sávszélesség, közös marad.");
            SafeAddTranslation(hungarianTranslations, "ScheduleNoDeleteLimit", "Nincs korlát");
            SafeAddTranslation(hungarianTranslations, "KeepFor7Days", "7 nap");
            SafeAddTranslation(hungarianTranslations, "KeepFor30Days", "30 nap");
            SafeAddTranslation(hungarianTranslations, "KeepFor90Days", "90 nap");
            SafeAddTranslation(hungarianTranslations, "KeepFor365Days", "Egy év");
            SafeAddTranslation(hungarianTranslations, "KeepForever", "Örökre");
            SafeAddTranslation(hungarianTranslations, "RestorePruneAction", "Régiek törlése...");
            SafeAddTranslation(hungarianTranslations, "RestoreDeletePoint", "Törlés");
            SafeAddTranslation(hungarianTranslations, "RestoreDeleting", "Törlés...");
            SafeAddTranslation(hungarianTranslations, "RestoreDeletePointQuestion", "Törli a(z) „{0}” visszaállítási pontot? Az abban megőrzött fájlok ezután nem hozhatók vissza.");
            SafeAddTranslation(hungarianTranslations, "RestorePointDeleted", "A(z) „{0}” törölve.");
            SafeAddTranslation(hungarianTranslations, "RestorePruneNothing", "Itt nincs {0} napnál régebbi visszaállítási pont.");
            SafeAddTranslation(hungarianTranslations, "RestorePruneQuestion", "Törli a(z) {0} darab, {1} napnál régebbi visszaállítási pontot? Az azokban megőrzött fájlok ezután nem hozhatók vissza.");
            SafeAddTranslation(hungarianTranslations, "RestorePruned", "{0} régi visszaállítási pont törölve.");
            SafeAddTranslation(hungarianTranslations, "DeleteKeptFilesQuestion", "A(z) „{0}” megőrzött fájlokat tartalmaz: azoknak a fájloknak a régi változatait, amelyeket egy szinkronizálás lecserélt vagy törölt. Ha itt törli, többé nem állíthatók vissza. A Visszaállítás ablak a régieket magától is törölheti.\n\nMégis törli?");
            SafeAddTranslation(hungarianTranslations, "RestoreOriginShared", "Régebbi napi mappa: több szinkronizálás fájljai is lehetnek benne, és az eredeti helyük nincs feljegyezve");
            SafeAddTranslation(hungarianTranslations, "RestoreConfirmKnown", "Visszateszi a(z) „{0}” alatt megőrzött fájlokat oda, ahonnan származnak: {1} „{2}”?\n\nAhol már van azonos nevű fájl, annak mostani változata előbb félrekerül egy saját visszaállítási pontba, így ez is visszavonható ebből az ablakból.\n\nIgen: oda kerülnek vissza. Nem: másik mappát választhat.");
            SafeAddTranslation(hungarianTranslations, "NewFolderAction", "Új mappa");
            SafeAddTranslation(hungarianTranslations, "NewFolderTitle", "Az új mappa neve");
            SafeAddTranslation(hungarianTranslations, "NewFolderCreate", "Létrehozás");
            SafeAddTranslation(hungarianTranslations, "FolderCreated", "A(z) \"{0}\" létrejött.");
            SafeAddTranslation(hungarianTranslations, "RenameAction", "Átnevezés");
            SafeAddTranslation(hungarianTranslations, "RenameTitle", "Új név");
            SafeAddTranslation(hungarianTranslations, "RenameAccept", "Átnevezés");
            SafeAddTranslation(hungarianTranslations, "Renamed", "A(z) \"{0}\" új neve \"{1}\".");
            SafeAddTranslation(hungarianTranslations, "DeleteAction", "Törlés");
            SafeAddTranslation(hungarianTranslations, "DeleteTitle", "Törlés");
            SafeAddTranslation(hungarianTranslations, "DeleteFileQuestion", "Törli a(z) \"{0}\" fájlt?\n\nHogy utána visszaszerezhető-e, a tárhelytől függ: némelyik egy ideig a kukában tartja a törölt fájlokat, némelyik nem.");
            SafeAddTranslation(hungarianTranslations, "DeleteFolderQuestion", "Törli a(z) \"{0}\" mappát és mindent, ami benne van?\n\nHogy utána bármi visszaszerezhető-e, a tárhelytől függ: némelyik egy ideig a kukában tartja a törölt fájlokat, némelyik nem.");
            SafeAddTranslation(hungarianTranslations, "Deleted", "A(z) \"{0}\" törölve.");
            SafeAddTranslation(hungarianTranslations, "DownloadAction", "Másolat mentése");
            SafeAddTranslation(hungarianTranslations, "DownloadFileTitle", "A fájl mentése erre a gépre");
            SafeAddTranslation(hungarianTranslations, "DownloadFolderTitle", "Válassza ki, hová kerüljön a másolat");
            SafeAddTranslation(hungarianTranslations, "Downloaded", "A(z) \"{0}\" átmásolva erre a gépre.");
            SafeAddTranslation(hungarianTranslations, "UploadAction", "Fájlok hozzáadása");
            SafeAddTranslation(hungarianTranslations, "UploadTitle", "Válassza ki a hozzáadandó fájlokat");
            SafeAddTranslation(hungarianTranslations, "Uploaded", "{0} fájl hozzáadva.");
            SafeAddTranslation(hungarianTranslations, "NameCannotBeEmpty", "Adjon meg egy nevet.");
            SafeAddTranslation(hungarianTranslations, "NameHasForbiddenCharacters", "A név nem tartalmazhatja ezeket: {0}");
            SafeAddTranslation(hungarianTranslations, "NameAlreadyUsed", "Már van itt valami ezzel a névvel.");
            SafeAddTranslation(hungarianTranslations, "SyncModeOption4", "Mindkettő legyen azonos");
            SafeAddTranslation(hungarianTranslations, "SyncModeOption4Detail", "Amit az egyik helyen módosít, megjelenik a másikon is. Akkor válassza, ha mindkettőn dolgozik.");
            SafeAddTranslation(hungarianTranslations, "SyncModeWarningTwoWay", "A törlés bármelyik oldalon átkerül a másikra");
            SafeAddTranslation(hungarianTranslations, "SummaryTwoWay", "A(z) {0}:{1} és a(z) {2}:{3} azonos tartalmú legyen");
            SafeAddTranslation(hungarianTranslations, "ConsequenceTwoWay", "Ami az egyik helyen bekerül, módosul vagy törlődik, az a másikon is bekerül, módosul vagy törlődik.");
            SafeAddTranslation(hungarianTranslations, "TwoWayFirstRunTitle", "Első alkalom ezzel a két hellyel");
            SafeAddTranslation(hungarianTranslations, "TwoWayFirstRunQuestion", "A(z) \"{0}\" és a(z) \"{1}\" még nem volt azonos tartalomra hozva, így nincs feljegyzés arról, hogyan néztek ki korábban, és nem lehet megkülönböztetni az új fájlt a töröltől.\n\nAz első futás úgy teszi azonossá őket, hogy mindent megtart, ami bármelyik helyen megvan, és ahol mindkettő módosult, az újabbat tartja meg. Eddig semmi nem változott.\n\nFolytatja?");
            SafeAddTranslation(hungarianTranslations, "TwoWayNotSchedulable", "Ezt a két helyet még nem hozta azonos tartalomra. Az első alkalomhoz az Ön válasza kell, ezért futtassa itt egyszer; utána ütemezhető.");
            SafeAddTranslation(hungarianTranslations, "EditScheduleTitle", "Ütemezés módosítása");
            SafeAddTranslation(hungarianTranslations, "ScheduledTaskUpdatedSuccessfully", "A(z) \"{0}\" ütemezés módosítva.");
            SafeAddTranslation(hungarianTranslations, "ScheduleNotEditable", "Ezt az ütemezést egy korábbi verzió készítette, amely nem őrzött meg semmit az újranyitásához. Törölje és hozza létre újra, hogy később módosítható legyen.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeLocalFolderDescription", "Egy hely ezen a számítógépen, hogy felhőfiókba vagy onnan másolhasson.");
            SafeAddTranslation(hungarianTranslations, "FieldFolderOnThisPc", "Mappa");
            SafeAddTranslation(hungarianTranslations, "BrowseThisPc", "Tallózás...");
            SafeAddTranslation(hungarianTranslations, "BrowseThisPcTitle", "Válasszon mappát ezen a gépen");
            SafeAddTranslation(hungarianTranslations, "CheckingWhatChanges", "Ellenőrzés, mi változna...");
            SafeAddTranslation(hungarianTranslations, "ScheduledRunSucceeded", "Ütemezett szinkronizálás kész ({0})");
            SafeAddTranslation(hungarianTranslations, "ScheduledRunFailed", "Ütemezett szinkronizálás nem sikerült ({0})");
            SafeAddTranslation(hungarianTranslations, "MirrorConfirmTitle", "Ez fájlokat fog törölni");
            SafeAddTranslation(hungarianTranslations, "MirrorWillDelete", "A tükrözés pontosan olyanná teszi a célt, mint a forrás. A(z) \"{2}\" helyen ez azt jelenti, hogy {0} fájl törlődik és {1} másolódik át.\n\nA törölt fájlok sehol nem maradnak meg. Folytatja?");
            SafeAddTranslation(hungarianTranslations, "MirrorWillDeleteKept", "A tükrözés pontosan olyanná teszi a célt, mint a forrás. A(z) \"{2}\" helyen ez azt jelenti, hogy {0} fájl kerül ki és {1} másolódik át.\n\nAmi kikerül, azt félretesszük, és a Visszaállításból visszahozható. Folytatja?");
            SafeAddTranslation(hungarianTranslations, "SyncCompletedKeptNewer", "Kész. {0} fájl a célban újabb volt, ezért érintetlen maradt.");
            SafeAddTranslation(hungarianTranslations, "NoStorageYetTitle", "Még nincs csatlakoztatott tárhely");
            SafeAddTranslation(hungarianTranslations, "NoStorageYetBody", "Csatlakoztasson egy felhőfiókot vagy egy hálózati megosztást, és itt fog megjelenni, mint hely, ahonnan és ahová másolhat.");
            SafeAddTranslation(hungarianTranslations, "NoStorageYetAction", "Tárhely csatlakoztatása");
            SafeAddTranslation(hungarianTranslations, "RepairMembersAction", "Javítás");
            SafeAddTranslation(hungarianTranslations, "RepairMembersTitle", "Hiányzó rész eltávolítása");
            SafeAddTranslation(hungarianTranslations, "RepairMembersQuestion", "A(z) \"{0}\" több tárhelyből áll, és az egyik ({1}) már nem létezik. Amíg ez benne marad, a tárhely egyáltalán nem nyitható meg.\n\nEltávolítja? Csak a hivatkozás szűnik meg; a fájljaihoz nem nyúlunk hozzá, a többi rész változatlan marad.");
            SafeAddTranslation(hungarianTranslations, "RepairMembersDone", "A(z) \"{0}\" ismét használható.");
            SafeAddTranslation(hungarianTranslations, "RepairMembersNothingLeft", "Ennek a tárhelynek minden része hiányzik, így nem maradna mit egyesíteni. Szerkessze, és válassza ki újra a részeit, vagy törölje.");
            SafeAddTranslation(hungarianTranslations, "UnexpectedErrorBody", "A DriveSync váratlan hibába ütközött, és abbahagyta, amit éppen csinált. A program tovább fut, a fájljaihoz nem nyúlt hozzá. Ha ezután bármi furcsán viselkedik, zárja be és nyissa meg újra.");
            SafeAddTranslation(hungarianTranslations, "RemoteActionFailed", "A művelet nem sikerült. A részletek a naplóban vannak.");
            SafeAddTranslation(hungarianTranslations, "CombineMemberMissing", "Ez a tárhely több másikból áll, és az egyik ({0}) már nem létezik. Nyissa meg a Tárhelyek ablakot, szerkessze ezt a tárhelyet, és távolítsa el vagy cserélje ki a hiányzó részt.");
            SafeAddTranslation(hungarianTranslations, "NoFolderSelected", "Nincs mappa kiválasztva");

            // Scheduled sync management window
            SafeAddTranslation(hungarianTranslations, "ScheduledTasksTitle", "Ütemezett szinkronizálások");
            SafeAddTranslation(hungarianTranslations, "SpaceFreeOnly", "{0} szabad");
            SafeAddTranslation(hungarianTranslations, "SpaceUsedOnly", "{0} felhasználva");
            SafeAddTranslation(hungarianTranslations, "NavRestore", "Visszaállítás");
            SafeAddTranslation(hungarianTranslations, "RestoreTitle", "Lecserélt fájlok visszaállítása");
            SafeAddTranslation(hungarianTranslations, "RestoreLede", "Ha egy szinkronizálás lecserél vagy töröl egy fájlt, és kérte a lecserélt fájlok megőrzését, a régi változat ide kerül, szinkronizálásonként külön, az eredeti helyével együtt.");
            SafeAddTranslation(hungarianTranslations, "RestoreWhichStorage", "Melyik tárhely");
            SafeAddTranslation(hungarianTranslations, "RestoreLooking", "Megőrzött fájlok keresése...");
            SafeAddTranslation(hungarianTranslations, "RestoreDaysFound", "{0} nap, amelyen megőrzött fájlok vannak.");
            SafeAddTranslation(hungarianTranslations, "RestoreDaySummary", "{0} fájl · {1}");
            SafeAddTranslation(hungarianTranslations, "RestoreNothingKept", "Ezen a tárhelyen még semmi nem került félre. Ide csak akkor kerülnek fájlok, ha egy szinkronizálás lecserélt vagy törölt valamit, és be volt kapcsolva a „Lecserélt fájlok megőrzése”.");
            SafeAddTranslation(hungarianTranslations, "RestoreAction", "Visszaállítás...");
            SafeAddTranslation(hungarianTranslations, "RestoreConfirm", "Visszamásolja a(z) „{0}” alatt megőrzött fájlokat ide: {1} „{2}”?\n\nAhol már van azonos nevű fájl, annak mostani változata előbb félrekerül egy saját visszaállítási pontba, így ez is visszavonható ebből az ablakból. A mappában semmi más nem változik.");
            SafeAddTranslation(hungarianTranslations, "RestoreRunning", "A fájlok visszamásolása...");
            SafeAddTranslation(hungarianTranslations, "RestoreDone", "A(z) „{0}” alatt megőrzött fájlok visszamásolva.");
            SafeAddTranslation(hungarianTranslations, "BrowserCopyLink", "Hivatkozás másolása ehhez a fájlhoz");
            SafeAddTranslation(hungarianTranslations, "BrowserCreatingLink", "Hivatkozás kérése a szolgáltatótól...");
            SafeAddTranslation(hungarianTranslations, "BrowserLinkCopied", "A hivatkozás a vágólapra került. Akinél megvan, megnyithatja a fájlt.");
            SafeAddTranslation(hungarianTranslations, "BrowserNoLink", "Ez a tárhely nem kínál megosztási hivatkozást.");
            SafeAddTranslation(hungarianTranslations, "VerifyButton", "Ellenőrzés");
            SafeAddTranslation(hungarianTranslations, "VerifyTooltip", "Fájlról fájlra összehasonlítja a két helyet, és jelzi az eltéréseket. Semmit nem módosít.");
            SafeAddTranslation(hungarianTranslations, "VerifyTitle", "Ellenőrzés");
            SafeAddTranslation(hungarianTranslations, "VerifyRunning", "A két hely összehasonlítása...");
            SafeAddTranslation(hungarianTranslations, "VerifyIdentical", "Minden egyezik: {0} fájl mindkét helyen azonos.");
            SafeAddTranslation(hungarianTranslations, "VerifyDiffers", "{0} fájl azonos. {1} nem egyezik: hiányzik az egyik oldalról, vagy eltér.");
            SafeAddTranslation(hungarianTranslations, "TargetFreeSpace", "A célon {0} szabad hely van.");
            SafeAddTranslation(hungarianTranslations, "BandwidthScheduleLabel", "Sebességkorlát napszak szerint");
            SafeAddTranslation(hungarianTranslations, "BandwidthScheduleHint", "Például 08:00,512k 19:00,off — nappal lassabban, este teljes sebességgel. Hagyja üresen a fenti egyetlen korlát használatához.");

            // Space, housekeeping and verification
            SafeAddTranslation(hungarianTranslations, "SpaceUsedOfTotal", "{0} / {1} felhasználva");
            SafeAddTranslation(hungarianTranslations, "EmptyTrash", "A szolgáltató kukájának ürítése");
            SafeAddTranslation(hungarianTranslations, "ConfirmEmptyTrash", "Kiüríti a(z) {0} kukáját? A korábban törölt fájlok véglegesen eltűnnek, és felszabadul a helyük.");
            SafeAddTranslation(hungarianTranslations, "EmptyingTrash", "A kuka ürítése...");
            SafeAddTranslation(hungarianTranslations, "TrashEmptied", "A(z) {0} kukája kiürült.");
            SafeAddTranslation(hungarianTranslations, "FindDuplicates", "Azonos nevű fájlok keresése");
            SafeAddTranslation(hungarianTranslations, "LookingForDuplicates", "Azonos nevű fájlok keresése...");
            SafeAddTranslation(hungarianTranslations, "NoDuplicatesFound", "A(z) {0} tárhelyen nincs azonos nevű fájl.");
            SafeAddTranslation(hungarianTranslations, "DuplicatesFound", "{0} olyan név van, amelyet egynél több fájl használ.");
            SafeAddTranslation(hungarianTranslations, "DuplicatesTitle", "Azonos nevű fájlok");
            SafeAddTranslation(hungarianTranslations, "AndMoreItems", "...és további {0}.");
            SafeAddTranslation(hungarianTranslations, "SpaceUsage", "Mi foglalja a helyet?");
            SafeAddTranslation(hungarianTranslations, "SpaceUsageFor", "Mi foglalja a helyet itt: {0}");
            SafeAddTranslation(hungarianTranslations, "CalculatingUsage", "A(z) {0} tartalmának összesítése. Ez eltarthat egy ideig...");
            SafeAddTranslation(hungarianTranslations, "UsageEmpty", "Nem található mérhető tartalom.");
            SafeAddTranslation(hungarianTranslations, "UsageLooseFiles", "(mappán kívüli fájlok)");
            SafeAddTranslation(hungarianTranslations, "UsageTotal", "Összesen: {0}");
            SafeAddTranslation(hungarianTranslations, "SummarySamePlace", "A forrás és a cél ugyanaz a mappa. Válasszon másikat az egyik oldalon.");
            SafeAddTranslation(hungarianTranslations, "LogCopied", "A napló a vágólapra másolva.");
            SafeAddTranslation(hungarianTranslations, "LogCopyFailed", "A naplót nem sikerült másolni: {0}");
            SafeAddTranslation(hungarianTranslations, "LogExported", "A napló mentve.");
            SafeAddTranslation(hungarianTranslations, "LogExportFailed", "A naplót nem sikerült menteni: {0}");
            SafeAddTranslation(hungarianTranslations, "NoLogForSync", "Ehhez a szinkronizáláshoz nincs napló.");
            SafeAddTranslation(hungarianTranslations, "SyncLogTitle", "Szinkronizálási napló");
            SafeAddTranslation(hungarianTranslations, "OpenInExplorerAction", "Megnyitás az Intézőben");
            SafeAddTranslation(hungarianTranslations, "DropInvitation", "Fájlokat a Windowsból ide húzva is hozzáadhat.");
            SafeAddTranslation(hungarianTranslations, "PauseSync", "Szünet");
            SafeAddTranslation(hungarianTranslations, "TraySyncing", "szinkronizálás, {0}");
            SafeAddTranslation(hungarianTranslations, "MinimizeToTrayHint", "A DriveSync bezárás helyett az óra mellett marad, így az ütemezések és a szinkronizálások folytatódnak, az ikon pedig megmutatja, hogyan sikerült a legutóbbi. A kilépés a menüjéből érhető el.");
            SafeAddTranslation(hungarianTranslations, "TrayOpen", "DriveSync megnyitása");
            SafeAddTranslation(hungarianTranslations, "TrayQuit", "DriveSync bezárása");
            SafeAddTranslation(hungarianTranslations, "ResumeSync", "Folytatás");
            SafeAddTranslation(hungarianTranslations, "SyncPausing", "Leállítás, hogy később folytatható legyen...");
            SafeAddTranslation(hungarianTranslations, "SyncPaused", "Szüneteltetve. A folytatás kihagyja a már átvitt fájlokat.");
            SafeAddTranslation(hungarianTranslations, "DropOne", "„{0}” hozzáadása ide: {1}");
            SafeAddTranslation(hungarianTranslations, "DropMany", "{0} elem hozzáadása ide: {1}");
            SafeAddTranslation(hungarianTranslations, "DropMissing", "Ezek nem találhatók ott, ahonnan ide húzta őket: {0}");
            SafeAddTranslation(hungarianTranslations, "ExplorerGone", "A(z) {0} nem nyitható meg: már nincs ott, ahol volt. Lehet, hogy a meghajtó nincs csatlakoztatva, vagy a mappát átnevezték vagy elmozgatták.");
            SafeAddTranslation(hungarianTranslations, "WhatChangedTitle", "Mi változott");
            SafeAddTranslation(hungarianTranslations, "WhatChangedWhen", "A szinkronizálás ideje: {0}");
            SafeAddTranslation(hungarianTranslations, "WhatChangedShowLog", "Teljes napló");
            SafeAddTranslation(hungarianTranslations, "WhatChangedShowList", "Vissza a listához");
            SafeAddTranslation(hungarianTranslations, "WhatChangedNothing", "Ez a szinkronizálás semmit nem változtatott: mindkét helyen ugyanazok a fájlok voltak.");
            SafeAddTranslation(hungarianTranslations, "WhatChangedNothingShort", "Semmi nem változott");
            SafeAddTranslation(hungarianTranslations, "ChangeAdded", "Új fájlok");
            SafeAddTranslation(hungarianTranslations, "ChangeReplaced", "Felülírt fájlok");
            SafeAddTranslation(hungarianTranslations, "ChangeDeleted", "Törölt fájlok");
            SafeAddTranslation(hungarianTranslations, "ChangeSetAside", "Törölve, a régi változat megőrizve");
            SafeAddTranslation(hungarianTranslations, "ChangeMoved", "Átmozgatott fájlok");
            SafeAddTranslation(hungarianTranslations, "ChangeKeptNewer", "Változatlanul hagyva, a célban újabb");
            SafeAddTranslation(hungarianTranslations, "ChangeCountAdded", "{0} új");
            SafeAddTranslation(hungarianTranslations, "ChangeCountReplaced", "{0} felülírva");
            SafeAddTranslation(hungarianTranslations, "ChangeCountDeleted", "{0} törölve");
            SafeAddTranslation(hungarianTranslations, "ChangeCountSetAside", "{0} törölve, de megőrizve");
            SafeAddTranslation(hungarianTranslations, "ChangeCountMoved", "{0} átmozgatva");
            SafeAddTranslation(hungarianTranslations, "ChangeCountKeptNewer", "{0} változatlanul hagyva");
            SafeAddTranslation(hungarianTranslations, "SyncCompletedChanges", "A szinkronizálás befejeződött — {0}");
            SafeAddTranslation(hungarianTranslations, "SyncCompletedNothing", "A szinkronizálás befejeződött. Már minden naprakész volt.");
            SafeAddTranslation(hungarianTranslations, "NoStorageConfigured", "Még nincs egyetlen tárhely sem. Adjon hozzá egyet a Tárhelyek ablakban, majd térjen vissza.");
            SafeAddTranslation(hungarianTranslations, "Yes", "Igen");
            SafeAddTranslation(hungarianTranslations, "No", "Nem");
            SafeAddTranslation(hungarianTranslations, "OK", "OK");
            SafeAddTranslation(hungarianTranslations, "SignInDifferentAccount", "Bejelentkezés másik fiókkal");
            SafeAddTranslation(hungarianTranslations, "SyncStoppedByDeleteLimit", "Leállt: ez {0} fájlnál többet törölt volna a célban, ezért semmi nem módosult. Ellenőrizze, hogy a forrás teljes-e, vagy növelje a korlátot a Beállításokban.");

            // Trial runs, and the settings that make mirroring recoverable
            SafeAddTranslation(hungarianTranslations, "DryRunButton", "Próba futtatás");
            SafeAddTranslation(hungarianTranslations, "DryRunTooltip", "Mindent végigfuttat, de semmit nem módosít, majd megmutatja, mi történt volna.");
            SafeAddTranslation(hungarianTranslations, "DryRunTitle", "Próba futtatás");
            SafeAddTranslation(hungarianTranslations, "DryRunRunning", "Próba fut. Semmi nem módosul...");
            SafeAddTranslation(hungarianTranslations, "DryRunNoChanges", "Semmi nem változna.");
            SafeAddTranslation(hungarianTranslations, "DryRunSummary", "{0} fájl másolódna át, és {1} fájl törlődne a célban. Semmi nem módosult.");
            SafeAddTranslation(hungarianTranslations, "DryRunFailed", "A próba futtatás nem fejeződött be: {0}");
            SafeAddTranslation(hungarianTranslations, "NeverOverwriteNewer", "Soha ne írja felül a célban lévő újabb fájlt");
            SafeAddTranslation(hungarianTranslations, "NeverOverwriteNewerHint", "Ha a célban lévő példányt módosították később, azt érintetlenül hagyja.");
            SafeAddTranslation(hungarianTranslations, "KeepReplacedFiles", "A lecserélt fájlok megőrzése törlés helyett");
            SafeAddTranslation(hungarianTranslations, "KeepReplacedFilesHint", "Amit a szinkronizálás felülírna vagy törölne, azt a célon lévő „DriveSync replaced files” mappába helyezi dátum szerint, így visszaszerezhető.");
            SafeAddTranslation(hungarianTranslations, "MaxDeleteLimit", "Álljon le, ha ennél több fájlt törölne");
            SafeAddTranslation(hungarianTranslations, "MaxDeleteLimitHint", "Csak a tükrözésre vonatkozik; a 0 azt jelenti, nincs korlát. Ez akadályozza meg, hogy a tükrözés kiürítse a célt, ha a forrás nem olvasható rendesen.");
            SafeAddTranslation(hungarianTranslations, "TrackRenames", "Ne töltse fel újra azt a fájlt, amelyet csak átneveztek vagy áthelyeztek");
            SafeAddTranslation(hungarianTranslations, "TrackRenamesHint", "Ilyenkor a túloldalon helyezi át a fájlt, ami sokkal gyorsabb, mint újraküldeni.");
            SafeAddTranslation(hungarianTranslations, "ModifyWindow", "Megengedett eltérés a fájlok ideje között, másodpercben");
            SafeAddTranslation(hungarianTranslations, "ModifyWindowHint", "A hálózati meghajtók gyakran egy-két másodperc eltéréssel rögzítik az időt, ettől a változatlan fájlok is módosultnak tűnnek. A 0 pontos összehasonlítást jelent.");

            // Interface refresh: plain language for the main screen and the storage list
            SafeAddTranslation(hungarianTranslations, "NavSync", "Szinkronizálás");
            SafeAddTranslation(hungarianTranslations, "NavHistory", "Előzmények");
            SafeAddTranslation(hungarianTranslations, "SyncLede", "Válassza ki, honnan és hova másoljon a DriveSync.");
            SafeAddTranslation(hungarianTranslations, "ChooseSource", "Válasszon forrást");
            SafeAddTranslation(hungarianTranslations, "ChooseTarget", "Válasszon célt");
            SafeAddTranslation(hungarianTranslations, "ChooseStorageHint", "Kattintson ide egy tárhely kiválasztásához");
            SafeAddTranslation(hungarianTranslations, "NoFolderChosen", "Még nincs mappa kiválasztva");
            SafeAddTranslation(hungarianTranslations, "ChangeChoice", "Módosítás");
            SafeAddTranslation(hungarianTranslations, "PickStorage", "Tárhely");
            SafeAddTranslation(hungarianTranslations, "SyncModeQuestion", "Mi történjen a célban lévő fájlokkal?");
            SafeAddTranslation(hungarianTranslations, "CreateSchedule", "Ütemezés készítése");
            SafeAddTranslation(hungarianTranslations, "LastSyncAt", "Utolsó szinkronizálás: {0}");
            SafeAddTranslation(hungarianTranslations, "SyncModeOption1Detail", "A cél pontosan olyan lesz, mint a forrás.");
            SafeAddTranslation(hungarianTranslations, "SyncModeOption2Detail", "Átmásolja az új és módosult fájlokat. Semmit nem töröl.");
            SafeAddTranslation(hungarianTranslations, "SyncModeOption3Detail", "A fájlok átkerülnek, és eltűnnek a forrásból.");
            SafeAddTranslation(hungarianTranslations, "SyncModeWarningDeletes", "Fájlokat törölhet");
            SafeAddTranslation(hungarianTranslations, "SyncModeWarningEmptiesSource", "Kiüríti a forrást");
            SafeAddTranslation(hungarianTranslations, "SummaryIncomplete", "A kezdéshez válasszon forrást és célt.");
            SafeAddTranslation(hungarianTranslations, "SummaryCopy", "Átmásolja az új és módosult fájlokat innen: {0} „{1}”, ide: {2} „{3}”.");
            SafeAddTranslation(hungarianTranslations, "SummaryMirror", "A(z) {2} „{3}” mappáját pontosan olyanná teszi, mint {0} „{1}”.");
            SafeAddTranslation(hungarianTranslations, "SummaryMove", "Áthelyezi a fájlokat innen: {0} „{1}”, ide: {2} „{3}”.");
            SafeAddTranslation(hungarianTranslations, "ConsequenceCopy", "A célban lévő fájlok közül egyet sem töröl.");
            SafeAddTranslation(hungarianTranslations, "ConsequenceMirror", "A célban lévő, a forrásban nem szereplő fájlokat törli.");
            SafeAddTranslation(hungarianTranslations, "ConsequenceMove", "A fájlok eltűnnek a forrásból.");
            SafeAddTranslation(hungarianTranslations, "StorageKindOneDrive", "Microsoft OneDrive");
            SafeAddTranslation(hungarianTranslations, "StorageKindGoogleDrive", "Google Drive");
            SafeAddTranslation(hungarianTranslations, "StorageKindDropbox", "Dropbox felhőtárhely");
            SafeAddTranslation(hungarianTranslations, "StorageKindBox", "Box felhőtárhely");
            SafeAddTranslation(hungarianTranslations, "StorageKindPcloud", "pCloud tárhely");
            SafeAddTranslation(hungarianTranslations, "StorageKindMega", "MEGA felhőtárhely");
            SafeAddTranslation(hungarianTranslations, "StorageKindOpenDrive", "OpenDrive felhőtárhely");
            SafeAddTranslation(hungarianTranslations, "StorageKindSeafile", "Seafile tárhely");
            SafeAddTranslation(hungarianTranslations, "StorageKindB2", "Backblaze B2 tárhely");
            SafeAddTranslation(hungarianTranslations, "StorageKindNetworkShare", "Hálózati megosztás (NAS)");
            SafeAddTranslation(hungarianTranslations, "StorageKindSftp", "Biztonságos fájlszerver (SFTP)");
            SafeAddTranslation(hungarianTranslations, "StorageKindFtp", "Fájlszerver (FTP)");
            SafeAddTranslation(hungarianTranslations, "StorageKindWebdav", "Webes mappa (WebDAV)");
            SafeAddTranslation(hungarianTranslations, "StorageKindHttp", "Webhelyen lévő mappa");
            SafeAddTranslation(hungarianTranslations, "StorageKindCrypt", "Titkosított mappa");
            SafeAddTranslation(hungarianTranslations, "StorageKindCombine", "Több tárhely egyben");
            SafeAddTranslation(hungarianTranslations, "StorageKindUnion", "Egyesített tárhelyek");
            SafeAddTranslation(hungarianTranslations, "StorageKindAlias", "Parancsikon egy mappához");
            SafeAddTranslation(hungarianTranslations, "StorageKindLocal", "Ez a számítógép");
            SafeAddTranslation(hungarianTranslations, "StorageKindOther", "Tárhely");
            SafeAddTranslation(hungarianTranslations, "StorageLede", "Ezekre a helyekre és helyekről másol a DriveSync.");
            SafeAddTranslation(hungarianTranslations, "AddStorage", "Tárhely hozzáadása");
            SafeAddTranslation(hungarianTranslations, "RemoteConnected", "Csatlakoztatva");
            SafeAddTranslation(hungarianTranslations, "RemoteChecking", "Ellenőrzés...");
            SafeAddTranslation(hungarianTranslations, "RemoteRowActions", "További műveletek");
            SafeAddTranslation(hungarianTranslations, "SignInNow", "Bejelentkezés");
            SafeAddTranslation(hungarianTranslations, "NoStorageYet", "Még nincs egyetlen tárhely sem. Adjon hozzá egyet a kezdéshez.");

            // Signing out of an account and attaching a different one
            SafeAddTranslation(hungarianTranslations, "SigningOut", "Kijelentkezés...");
            SafeAddTranslation(hungarianTranslations, "NoAccountToSignOut", "A(z) {0} tárhelyhez nem tartozik saját fiók: a már beállított többi tárhelyet használja.");
            SafeAddTranslation(hungarianTranslations, "SignInUsesEdit", "A(z) {0} tárhely felhasználónévvel és jelszóval jelentkezik be. Másik fiók megadásához használja a Szerkesztés... gombot.");
            SafeAddTranslation(hungarianTranslations, "ConfirmSignOutCredentials", "Kijelentkezik innen: {0}? A felhasználónév és a jelszó törlődik. A tárhely a listában marad, így a Szerkesztés... gombbal másik fiókot adhat meg.");
            SafeAddTranslation(hungarianTranslations, "RemoteSignedOutCredentialsDetail", "Kijelentkezve innen: {0}. Másik fiók megadásához használja a Szerkesztés... gombot.");
            SafeAddTranslation(hungarianTranslations, "SignedOutCannotTest", "A(z) {0} tárhelyről ki van jelentkezve. Használat előtt csatlakoztasson hozzá egy fiókot.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeOpenDrive", "OpenDrive");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeOpenDriveDescription", "OpenDrive felhőtárhely. Felhasználónévvel és jelszóval jelentkezik be.");

            // Account management: sign out, edit, second accounts
            SafeAddTranslation(hungarianTranslations, "EditRemote", "Szerkesztés...");
            SafeAddTranslation(hungarianTranslations, "SignOutRemote", "Kijelentkezés");
            SafeAddTranslation(hungarianTranslations, "EditRemoteTitle", "Tárhely szerkesztése");
            SafeAddTranslation(hungarianTranslations, "SaveChanges", "Mentés");
            SafeAddTranslation(hungarianTranslations, "SavingRemote", "Mentés...");
            SafeAddTranslation(hungarianTranslations, "RemoteUpdated", "{0} frissítve");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeNotEditable", "Ez a tárhelytípus ({0}) itt nem szerkeszthető.");
            SafeAddTranslation(hungarianTranslations, "EditNotSupportedForSignIn", "Ez a tárhely a böngészőn keresztül jelentkezik be. A fiók váltásához használja a Kijelentkezés, majd az Újra bejelentkezés gombot.");
            SafeAddTranslation(hungarianTranslations, "ConfirmSignOut", "Kijelentkezik innen: {0}? A tárhely a listában marad, és bármelyik fiókkal újra bejelentkezhet.");
            SafeAddTranslation(hungarianTranslations, "RemoteSignedOut", "Kijelentkezve");
            SafeAddTranslation(hungarianTranslations, "RemoteSignedOutDetail", "Kijelentkezve innen: {0}. Az Újra bejelentkezés gombbal csatlakoztathat fiókot.");
            SafeAddTranslation(hungarianTranslations, "WaitingForSignIn", "Megnyílt a böngésző. Jelentkezzen be azzal a fiókkal, amelyiket használni szeretné...");
            SafeAddTranslation(hungarianTranslations, "SignInExplain", "A Létrehozás gombra kattintva megnyílik a böngésző a bejelentkezéshez. Amelyik fiókot jóváhagyja, azt fogja használni ez a tárhely, így ugyanattól a szolgáltatótól második fiókot is hozzáadhat.");
            SafeAddTranslation(hungarianTranslations, "FieldEmail", "E-mail cím");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeOneDrive", "OneDrive");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeOneDriveDescription", "Microsoft OneDrive. Microsoft-fiókkal jelentkezik be.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeGoogleDrive", "Google Drive");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeGoogleDriveDescription", "Google Drive. Google-fiókkal jelentkezik be.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeDropbox", "Dropbox");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeDropboxDescription", "Dropbox. Dropbox-fiókkal jelentkezik be.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeBox", "Box");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeBoxDescription", "Box felhőtárhely.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypePcloud", "pCloud");
            SafeAddTranslation(hungarianTranslations, "RemoteTypePcloudDescription", "pCloud tárhely.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeMega", "MEGA");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeMegaDescription", "MEGA felhőtárhely. E-mail címmel és jelszóval jelentkezik be.");
            SafeAddTranslation(hungarianTranslations, "BackToMainScreen", "Vissza a főképernyőre (Alt+Home)");

            // Storage location manager
            SafeAddTranslation(hungarianTranslations, "RemoteManagerTitle", "Tárhelyek");
            SafeAddTranslation(hungarianTranslations, "ManageRemotes", "Tárhelyek");
            SafeAddTranslation(hungarianTranslations, "AddRemote", "Hozzáadás...");
            SafeAddTranslation(hungarianTranslations, "TestRemote", "Teszt");
            SafeAddTranslation(hungarianTranslations, "ReconnectRemote", "Újra bejelentkezés");
            SafeAddTranslation(hungarianTranslations, "RemoteCreated", "{0} létrehozva");
            SafeAddTranslation(hungarianTranslations, "RemoteDeleted", "{0} eltávolítva");
            SafeAddTranslation(hungarianTranslations, "TestingNamedRemote", "{0} ellenőrzése...");
            SafeAddTranslation(hungarianTranslations, "RemoteReachable", "Működik");
            SafeAddTranslation(hungarianTranslations, "RemoteUnreachable", "Nem elérhető");
            SafeAddTranslation(hungarianTranslations, "RemoteTestOk", "A(z) {0} működik.");
            SafeAddTranslation(hungarianTranslations, "ReconnectPrompt", "Megnyitja a böngészőt a(z) {0} bejelentkezéséhez? Amelyik fiókot ott jóváhagyja, azt fogja használni ez a tárhely.");
            SafeAddTranslation(hungarianTranslations, "ReconnectWaiting", "Várakozás a bejelentkezés befejezésére...");
            SafeAddTranslation(hungarianTranslations, "ConfirmDeleteRemote", "Eltávolítja a(z) {0} tárhelyet? Ez csak a DriveSync-ből távolítja el, a rajta tárolt adatok megmaradnak.");

            // Remote manager: creating storage locations from the GUI
            SafeAddTranslation(hungarianTranslations, "AddRemoteTitle", "Tárhely hozzáadása");
            SafeAddTranslation(hungarianTranslations, "FieldRemoteType", "Típus");
            SafeAddTranslation(hungarianTranslations, "FieldRemoteName", "Név");
            SafeAddTranslation(hungarianTranslations, "CreateRemote", "Létrehozás");
            SafeAddTranslation(hungarianTranslations, "CreatingRemote", "Létrehozás...");
            SafeAddTranslation(hungarianTranslations, "TestingRemote", "Kapcsolat ellenőrzése...");
            SafeAddTranslation(hungarianTranslations, "RemoteNameRequired", "Adjon meg egy nevet.");
            SafeAddTranslation(hungarianTranslations, "RemoteNameInvalid", "A név csak betűket, számokat, szóközt és a _ - . + @ jeleket tartalmazhatja, és nem kezdődhet kötőjellel vagy szóközzel.");
            SafeAddTranslation(hungarianTranslations, "RemoteNameTaken", "Ez a név már foglalt.");
            SafeAddTranslation(hungarianTranslations, "FieldRequired", "A(z) {0} megadása kötelező.");
            SafeAddTranslation(hungarianTranslations, "RemoteCreateFailed", "Nem sikerült létrehozni: {0}");
            SafeAddTranslation(hungarianTranslations, "RemoteCreatedButUnreachable", "Létrejött, de nem érhető el: {0}");
            SafeAddTranslation(hungarianTranslations, "GeneratePassword", "Generálás");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeCrypt", "Titkosított tároló");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeCryptDescription", "A fájlokat egy másik tárhelyen belül tárolja, titkosított tartalommal és fájlnevekkel. A szolgáltató semmit sem tud elolvasni.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeCombine", "Több tárhely egyben");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeCombineDescription", "Több tárhelyet egyetlen mappaszerkezetként jelenít meg, mindegyik egy-egy almappaként.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeAlias", "Mappa-parancsikon");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeAliasDescription", "Rövid név egy gyakran használt mappához, hogy ne kelljen mindig odanavigálni.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeSftp", "SFTP (SSH)");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeSftpDescription", "SSH-n keresztül elérhető szerver vagy NAS. Otthonon kívülről biztonságosabb, mint a hálózati megosztás.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeWebdav", "Nextcloud / WebDAV");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeWebdavDescription", "Nextcloud, ownCloud vagy más WebDAV kiszolgáló.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeFtp", "FTP kiszolgáló");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeFtpDescription", "Egyszerű FTP kiszolgáló.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeB2", "Backblaze B2");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeB2Description", "Olcsó felhőtárhely biztonsági mentésekhez. Alkalmazáskulcs szükséges a Backblaze fiókból.");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeSmb", "Hálózati megosztás (SMB)");
            SafeAddTranslation(hungarianTranslations, "RemoteTypeSmbDescription", "Megosztott mappa egy NAS-on vagy másik gépen a hálózaton.");
            SafeAddTranslation(hungarianTranslations, "FieldStoreInside", "Tárolás ezen belül");
            SafeAddTranslation(hungarianTranslations, "FieldPointsAt", "Erre mutat");
            SafeAddTranslation(hungarianTranslations, "FieldFolder", "Mappa");
            SafeAddTranslation(hungarianTranslations, "FieldPassword", "Jelszó");
            SafeAddTranslation(hungarianTranslations, "FieldPasswordHint", "Ha ez a jelszó elvész, a fájlok nem állíthatók helyre. Mentse el biztonságos helyre, mielőtt bármit szinkronizál.");
            SafeAddTranslation(hungarianTranslations, "FieldSalt", "Só (opcionális)");
            SafeAddTranslation(hungarianTranslations, "FieldSaltHint", "Extra védelem. Hagyja üresen, hacsak nincs szüksége külön tárolóra.");
            SafeAddTranslation(hungarianTranslations, "FieldFilenameEncryption", "Fájlnevek");
            SafeAddTranslation(hungarianTranslations, "FilenameEncStandard", "Titkosítva (ajánlott)");
            SafeAddTranslation(hungarianTranslations, "FilenameEncObfuscate", "Összekeverve");
            SafeAddTranslation(hungarianTranslations, "FilenameEncOff", "Olvasható marad");
            SafeAddTranslation(hungarianTranslations, "FieldIncludeRemotes", "Ezek bevonása");
            SafeAddTranslation(hungarianTranslations, "FieldHost", "Kiszolgáló címe");
            SafeAddTranslation(hungarianTranslations, "FieldUser", "Felhasználónév");
            SafeAddTranslation(hungarianTranslations, "FieldPort", "Port");
            SafeAddTranslation(hungarianTranslations, "FieldKeyFile", "SSH kulcsfájl (opcionális)");
            SafeAddTranslation(hungarianTranslations, "FieldKeyFileHint", "Kulcsfájl használata jelszó helyett. Hagyja üresen a jelszavas belépéshez.");
            SafeAddTranslation(hungarianTranslations, "FieldSftpPasswordHint", "Hagyja üresen, ha kulcsfájlt használ.");
            SafeAddTranslation(hungarianTranslations, "FieldUrl", "Kiszolgáló URL");
            SafeAddTranslation(hungarianTranslations, "FieldVendor", "Kiszolgáló szoftver");
            SafeAddTranslation(hungarianTranslations, "VendorNextcloud", "Nextcloud");
            SafeAddTranslation(hungarianTranslations, "VendorOwncloud", "ownCloud");
            SafeAddTranslation(hungarianTranslations, "VendorSharepoint", "SharePoint");
            SafeAddTranslation(hungarianTranslations, "VendorOther", "Egyéb");
            SafeAddTranslation(hungarianTranslations, "FieldB2KeyId", "Alkalmazáskulcs azonosító");
            SafeAddTranslation(hungarianTranslations, "FieldB2Key", "Alkalmazáskulcs");
            SafeAddTranslation(hungarianTranslations, "TaskNeedsAdminRights", "Ez az indító rendszergazdai jogosultságot igényel. Futtassa a DriveSync-et rendszergazdaként, vagy válasszon másik indítót.");

            // Task Scheduler capabilities added to the scheduling window
            SafeAddTranslation(hungarianTranslations, "AtLogonOption", "Bejelentkezéskor");
            SafeAddTranslation(hungarianTranslations, "AtStartupOption", "Rendszerindításkor");
            SafeAddTranslation(hungarianTranslations, "WhenIdleOption", "Tétlen állapotban");
            SafeAddTranslation(hungarianTranslations, "OnRegistrationOption", "A feladat létrehozásakor");
            SafeAddTranslation(hungarianTranslations, "EveryLabel", "minden");
            SafeAddTranslation(hungarianTranslations, "RepeatTaskEvery", "Feladat ismétlése ennyiként");
            SafeAddTranslation(hungarianTranslations, "ExpiresOn", "Ütemezés vége");
            SafeAddTranslation(hungarianTranslations, "StopOnIdleEnd", "Leállítás, ha a gép már nem tétlen");
            SafeAddTranslation(hungarianTranslations, "RestartOnIdle", "Újraindítás, ha ismét tétlen");
            SafeAddTranslation(hungarianTranslations, "RunHighestPrivileges", "Futtatás rendszergazdaként");
            SafeAddTranslation(hungarianTranslations, "TaskPriority", "Feladat prioritása");
            SafeAddTranslation(hungarianTranslations, "PriorityBelowNormal", "Normál alatti (ajánlott)");
            SafeAddTranslation(hungarianTranslations, "PriorityNormal", "Normál");
            SafeAddTranslation(hungarianTranslations, "PriorityLow", "Alacsony");
            SafeAddTranslation(hungarianTranslations, "PriorityHigh", "Magas");
            SafeAddTranslation(hungarianTranslations, "RestartOnFailure", "Sikertelenség esetén újraindítás");
            SafeAddTranslation(hungarianTranslations, "DeleteExpiredTask", "Feladat törlése lejárat után");
            SafeAddTranslation(hungarianTranslations, "DurationIndefinite", "határozatlan ideig");
            SafeAddTranslation(hungarianTranslations, "MinutesShort", "perc");
            SafeAddTranslation(hungarianTranslations, "HoursShort", "óra");
            SafeAddTranslation(hungarianTranslations, "DaysShort", "nap");
            SafeAddTranslation(hungarianTranslations, "TimesShort", "alkalommal");

            // Toast notifications
            SafeAddTranslation(hungarianTranslations, "NotifySyncCompleteTitle", "Szinkronizálás kész");
            SafeAddTranslation(hungarianTranslations, "NotifySyncFailedTitle", "A szinkronizálás sikertelen");
            SafeAddTranslation(hungarianTranslations, "NotifyScheduledFailedTitle", "Ütemezett szinkronizálás sikertelen");
            SafeAddTranslation(hungarianTranslations, "NotifyScheduledFailedBody", "{0} ütemezett szinkronizálás sikertelen: {1}");

            // Keys that views ask for but which were never defined,
            // so the UI displayed the raw key name instead of a label.
            SafeAddTranslation(hungarianTranslations, "Success", "Sikeres");
            SafeAddTranslation(hungarianTranslations, "ScheduledTaskCreatedSuccessfully", "A(z) {0} ütemezett feladat sikeresen létrejött.");
            SafeAddTranslation(hungarianTranslations, "SyncComplete", "Szinkronizálás kész");
            SafeAddTranslation(hungarianTranslations, "InvalidStartTime", "Adjon meg érvényes kezdési időt.");
            SafeAddTranslation(hungarianTranslations, "PleaseSelectValidStartDate", "Válasszon érvényes kezdési dátumot.");
            SafeAddTranslation(hungarianTranslations, "ConnectionTimeoutTooltip", "Maximális várakozási idő a kapcsolatra");
            SafeAddTranslation(hungarianTranslations, "RetryCountTooltip", "Hányszor próbálkozzon újra sikertelen átvitel esetén");
            SafeAddTranslation(hungarianTranslations, "ManageSchedules", "Ütemezések");
            SafeAddTranslation(hungarianTranslations, "TaskRefresh", "Frissítés");
            SafeAddTranslation(hungarianTranslations, "TaskRunNow", "Futtatás most");
            SafeAddTranslation(hungarianTranslations, "TaskEnable", "Engedélyezés");
            SafeAddTranslation(hungarianTranslations, "TaskDisable", "Letiltás");
            SafeAddTranslation(hungarianTranslations, "TaskDelete", "Törlés");
            SafeAddTranslation(hungarianTranslations, "TaskOpenLog", "Napló megnyitása");
            SafeAddTranslation(hungarianTranslations, "TaskNextRun", "Következő:");
            SafeAddTranslation(hungarianTranslations, "TaskLastRun", "Utolsó:");
            SafeAddTranslation(hungarianTranslations, "TaskStatus", "Állapot:");
            SafeAddTranslation(hungarianTranslations, "TaskLastResult", "Eredmény:");
            SafeAddTranslation(hungarianTranslations, "NoScheduledTasks", "Még nincs ütemezett szinkronizálás");
            SafeAddTranslation(hungarianTranslations, "TaskCountLabel", "{0} ütemezett szinkronizálás");
            SafeAddTranslation(hungarianTranslations, "TaskStateReady", "Kész");
            SafeAddTranslation(hungarianTranslations, "TaskStateRunning", "Fut");
            SafeAddTranslation(hungarianTranslations, "TaskStateDisabled", "Letiltva");
            SafeAddTranslation(hungarianTranslations, "TaskStateQueued", "Sorban áll");
            SafeAddTranslation(hungarianTranslations, "TaskStateUnknown", "Ismeretlen");
            SafeAddTranslation(hungarianTranslations, "TaskResultSuccess", "Sikeres");
            SafeAddTranslation(hungarianTranslations, "TaskResultNeverRun", "Még nem futott");
            SafeAddTranslation(hungarianTranslations, "TaskResultTerminated", "Leállítva");
            SafeAddTranslation(hungarianTranslations, "TaskResultFailed", "Sikertelen ({0})");
            SafeAddTranslation(hungarianTranslations, "TaskListFailed", "Az ütemezett feladatok nem olvashatók: {0}");
            SafeAddTranslation(hungarianTranslations, "TaskNotFound", "Ez az ütemezett szinkronizálás már nem létezik.");
            SafeAddTranslation(hungarianTranslations, "TaskStarted", "Elindítva: {0}");
            SafeAddTranslation(hungarianTranslations, "TaskEnabled", "Engedélyezve: {0}");
            SafeAddTranslation(hungarianTranslations, "TaskDisabled", "Letiltva: {0}");
            SafeAddTranslation(hungarianTranslations, "TaskDeleted", "Törölve: {0}");
            SafeAddTranslation(hungarianTranslations, "ConfirmDeleteTask", "Törli ezt az ütemezett szinkronizálást?\n\n{0}");
            SafeAddTranslation(hungarianTranslations, "TaskLogMissing", "Még nincs naplófájl - az ütemezés még nem futott.");
            SafeAddTranslation(hungarianTranslations, "BrowserFullScreen", "Teljes képernyő (F11)");
            SafeAddTranslation(hungarianTranslations, "BrowserExitFullScreen", "Kilépés a teljes képernyőből (Esc)");
            SafeAddTranslation(hungarianTranslations, "BrowserLoadingPreview", "Előnézet betöltése...");
            SafeAddTranslation(hungarianTranslations, "BrowserSortBy", "Rendezés");
            SafeAddTranslation(hungarianTranslations, "BrowserSortName", "Név");
            SafeAddTranslation(hungarianTranslations, "BrowserSortSize", "Méret");
            SafeAddTranslation(hungarianTranslations, "BrowserSortModified", "Módosítva");
            SafeAddTranslation(hungarianTranslations, "BrowserSortType", "Típus");
            SafeAddTranslation(hungarianTranslations, "BrowserDetailType", "Típus");
            SafeAddTranslation(hungarianTranslations, "BrowserDetailSize", "Méret");
            SafeAddTranslation(hungarianTranslations, "BrowserDetailModified", "Módosítva");
            SafeAddTranslation(hungarianTranslations, "BrowserDetailPath", "Útvonal");
            SafeAddTranslation(hungarianTranslations, "BrowserSelectionLabel", "Kiválasztva:");
            SafeAddTranslation(hungarianTranslations, "KindFolder", "Mappa");
            SafeAddTranslation(hungarianTranslations, "KindImage", "Kép");
            SafeAddTranslation(hungarianTranslations, "KindVideo", "Videó");
            SafeAddTranslation(hungarianTranslations, "KindAudio", "Hang");
            SafeAddTranslation(hungarianTranslations, "KindDocument", "Dokumentum");
            SafeAddTranslation(hungarianTranslations, "KindArchive", "Archívum");
            SafeAddTranslation(hungarianTranslations, "KindCode", "Forráskód");
            SafeAddTranslation(hungarianTranslations, "KindText", "Szöveg");
            SafeAddTranslation(hungarianTranslations, "KindOther", "Fájl");

            // LogViewerWindow button translations
            SafeAddTranslation(hungarianTranslations, "CopyLog", "Napló másolása");
            SafeAddTranslation(hungarianTranslations, "Export", "Exportálás");
            SafeAddTranslation(hungarianTranslations, "Close", "Bezárás");

            // AdvancedSettingsPanel
            SafeAddTranslation(hungarianTranslations, "LoggingAndErrorReporting", "Naplózás és Hibajelentés");
            SafeAddTranslation(hungarianTranslations, "EnableErrorReporting", "Hibajelentés Engedélyezése");
            SafeAddTranslation(hungarianTranslations, "LogVerbosity", "Naplózás Részletessége");
            SafeAddTranslation(hungarianTranslations, "MaxLogSize", "Maximális Napló Méret (MB)");
            SafeAddTranslation(hungarianTranslations, "MaxLogFiles", "Maximális Napló Fájlok");
            SafeAddTranslation(hungarianTranslations, "EnableDetailedLogging", "Részletes Naplózás Engedélyezése");
            SafeAddTranslation(hungarianTranslations, "BackupAndRecovery", "Biztonsági mentés és Helyreállítás");
            SafeAddTranslation(hungarianTranslations, "KeepBackupHistory", "Biztonsági mentési előzmények megőrzése");
            SafeAddTranslation(hungarianTranslations, "MaxBackupVersions", "Maximális Biztonsági mentés Verziók");
            SafeAddTranslation(hungarianTranslations, "BackupRetention", "Biztonsági mentés megőrzése (Nap)");
            SafeAddTranslation(hungarianTranslations, "CompressBackups", "Biztonsági mentések tömörítése");
            SafeAddTranslation(hungarianTranslations, "CompressionLevel", "Tömörítés Szintje");

            // SecuritySettingsPanel
            SafeAddTranslation(hungarianTranslations, "Authentication", "Hitelesítés");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordOnStartup", "Jelszó szükséges indításkor");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordForSettings", "Jelszó szükséges a beállításokhoz");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordForManualSync", "Jelszó szükséges a manuális szinkronizáláshoz");
            SafeAddTranslation(hungarianTranslations, "ApplicationPassword", "Alkalmazás Jelszó");
            SafeAddTranslation(hungarianTranslations, "PasswordResetNote", "Megjegyzés: Ha elfelejti a jelszót, újra kell telepítenie az alkalmazást.");

            // SyncSettingsPanel
            SafeAddTranslation(hungarianTranslations, "FileFiltering", "Fájl Szűrés");
            SafeAddTranslation(hungarianTranslations, "ExcludedPaths", "Kizárt Útvonalak (vesszővel elválasztva)");
            SafeAddTranslation(hungarianTranslations, "AllowedPaths", "Engedélyezett Útvonalak (vesszővel elválasztva)");

            SafeAddTranslation(hungarianTranslations, "AppearanceHeader", "Megjelenés");
            SafeAddTranslation(hungarianTranslations, "ThemeMode", "Téma Mód");
            SafeAddTranslation(hungarianTranslations, "FontSettings", "Betűtípus Beállítások");
            SafeAddTranslation(hungarianTranslations, "Language", "Nyelv");
            SafeAddTranslation(hungarianTranslations, "English", "English");
            SafeAddTranslation(hungarianTranslations, "Hungarian", "Magyar");

            SafeAddTranslation(hungarianTranslations, "RcloneConfiguration", "Rclone Konfiguráció");
            SafeAddTranslation(hungarianTranslations, "RcloneExecutablePath", "Rclone Végrehajtható Útvonal");
            SafeAddTranslation(hungarianTranslations, "BrowseRclone", "Tallózás...");
            SafeAddTranslation(hungarianTranslations, "DefaultSyncMode", "Alapértelmezett Szinkronizáció");
            SafeAddTranslation(hungarianTranslations, "StartupBehavior", "Indítási Viselkedés");
            SafeAddTranslation(hungarianTranslations, "LaunchAtStartup", "Indítás a Windowsba való bejelentkezéskor");
            SafeAddTranslation(hungarianTranslations, "MinimizeToTray", "Lehúzás a tálcára");
            SafeAddTranslation(hungarianTranslations, "RestartRequired", "Újraindítás szükséges");

            SafeAddTranslation(hungarianTranslations, "PanelGeneral", "Általános");
            SafeAddTranslation(hungarianTranslations, "PanelInterface", "Felület");
            SafeAddTranslation(hungarianTranslations, "PanelSecurity", "Biztonság");
            SafeAddTranslation(hungarianTranslations, "PanelSync", "Szinkronizáció");
            SafeAddTranslation(hungarianTranslations, "PanelPerformance", "Teljesítmény");
            SafeAddTranslation(hungarianTranslations, "PanelAdvanced", "Speciális");

            SafeAddTranslation(hungarianTranslations, "ApplicationSettings", "Alkalmazás Beállítások");
            SafeAddTranslation(hungarianTranslations, "Reset", "Visszaállítás");
            SafeAddTranslation(hungarianTranslations, "Cancel", "Mégse");
            SafeAddTranslation(hungarianTranslations, "SaveSettings", "Beállítások Mentése");

            SafeAddTranslation(hungarianTranslations, "FileEncryption", "Fájl Titkosítás");
            SafeAddTranslation(hungarianTranslations, "EnableFileEncryption", "Fájl Titkosítás Engedélyezése");
            SafeAddTranslation(hungarianTranslations, "EncryptionKey", "Titkosítási Kulcs");
            SafeAddTranslation(hungarianTranslations, "GenerateKey", "Kulcs Generálása");
            SafeAddTranslation(hungarianTranslations, "Authentication", "Hitelesítés");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordOnStartup", "Jelszó szükséges indításkor");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordForSettings", "Jelszó szükséges a beállításokhoz");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordForManualSync", "Jelszó szükséges manuális szinkronizáláshoz");
            SafeAddTranslation(hungarianTranslations, "ApplicationPassword", "Alkalmazás Jelszó");
            SafeAddTranslation(hungarianTranslations, "ResetPassword", "Jelszó Visszaállítása");
            SafeAddTranslation(hungarianTranslations, "PasswordResetNote", "Megjegyzés: Ha elfelejti a jelszót, újra kell telepítenie az alkalmazást.");

            SafeAddTranslation(hungarianTranslations, "SyncBehavior", "Szinkronizáció Viselkedése");
            SafeAddTranslation(hungarianTranslations, "EnableAutomaticSync", "Automatikus Szinkronizáció Engedélyezése");
            SafeAddTranslation(hungarianTranslations, "SyncInterval", "Szinkronizáció Gyakorisága (Órák)");
            SafeAddTranslation(hungarianTranslations, "SyncOnStartup", "Szinkronizáció Indításkor");
            SafeAddTranslation(hungarianTranslations, "SyncOnShutdown", "Szinkronizáció Leállításkor");

            SafeAddTranslation(hungarianTranslations, "FileFiltering", "Fájl Szűrés");
            SafeAddTranslation(hungarianTranslations, "ExcludedPaths", "Kizárt Útvonalak (vesszővel elválasztva)");
            SafeAddTranslation(hungarianTranslations, "IncludedPaths", "Tartalmazott Útvonalak (vesszővel elválasztva)");
            SafeAddTranslation(hungarianTranslations, "VerifyTransfers", "Átvitelek Ellenőrzése");
            SafeAddTranslation(hungarianTranslations, "PreserveFileTimes", "Fájl Időbélyegek Megőrzése");
            SafeAddTranslation(hungarianTranslations, "PreserveFilePermissions", "Fájl Jogosultságok Megőrzése");

            SafeAddTranslation(hungarianTranslations, "BandwidthThrottling", "Sávszélesség Korlátozás");
            SafeAddTranslation(hungarianTranslations, "UploadLimit", "Feltöltési Korlát (KB/s)");
            SafeAddTranslation(hungarianTranslations, "DownloadLimit", "Letöltési Korlát (KB/s)");

            SafeAddTranslation(hungarianTranslations, "TransferSettings", "Átviteli Beállítások");
            SafeAddTranslation(hungarianTranslations, "MaxParallelTransfers", "Maximális Párhuzamos Átvitelek");
            SafeAddTranslation(hungarianTranslations, "EnableDirectoryCaching", "Könyvtár Gyorsítótár Engedélyezése");
            SafeAddTranslation(hungarianTranslations, "CacheExpiration", "Gyorsítótár Lejárata (Órák)");

            SafeAddTranslation(hungarianTranslations, "TransferSettings", "Átviteli Beállítások");
            SafeAddTranslation(hungarianTranslations, "MaxParallelTransfers", "Maximális Párhuzamos Átvitelek");
            SafeAddTranslation(hungarianTranslations, "ParallelTransfers", "Párhuzamos Átvitelek");
            SafeAddTranslation(hungarianTranslations, "CheckWorkers", "Ellenőrző Szálak");
            SafeAddTranslation(hungarianTranslations, "BufferSize", "Puffer Méret (MiB)");
            SafeAddTranslation(hungarianTranslations, "UseMemoryMapping", "Memória Leképezés Használata");
            SafeAddTranslation(hungarianTranslations, "BandwidthLimitMiBs", "Sávszélesség Korlát (MiB/s, 0 = korlátlan)");
            SafeAddTranslation(hungarianTranslations, "CutoffMode", "Megszakítási Mód");
            SafeAddTranslation(hungarianTranslations, "ErrorHandling", "Hibaellenőrzés");
            SafeAddTranslation(hungarianTranslations, "RetryCount", "Újrapróbálkozások Száma");
            SafeAddTranslation(hungarianTranslations, "ConnectionTimeout", "Kapcsolat Időtúllépés (másodperc)");
            SafeAddTranslation(hungarianTranslations, "AdvancedTransferOptions", "Speciális Átviteli Beállítások");
            SafeAddTranslation(hungarianTranslations, "DisableDirectoryTraversal", "Könyvtár Bejárás Kikapcsolása (--no-traverse)");
            SafeAddTranslation(hungarianTranslations, "PerformanceWarning", "Ezek a beállítások jelentősen befolyásolhatják a teljesítményt. Óvatosan módosítsa.");
            SafeAddTranslation(hungarianTranslations, "TransferSecurity", "Átviteli Biztonság");
            SafeAddTranslation(hungarianTranslations, "VerifyChecksumFlag", "Ellenőrzőösszeg Ellenőrzése (--checksum)");
            SafeAddTranslation(hungarianTranslations, "CompareModTimeFlag", "Módosítási Idő Összehasonlítása (--ignore-times)");
            SafeAddTranslation(hungarianTranslations, "VerifyTransfersFlag", "Átvitelek Ellenőrzése (--size-only)");
            SafeAddTranslation(hungarianTranslations, "SecurityPerformanceNote", "Ezek a beállítások befolyásolják a szinkronizálás teljesítményét. Csak szükség esetén engedélyezze az ellenőrzési opciókat.");

            SafeAddTranslation(hungarianTranslations, "FastListFlag", "Gyors Lista (--fast-list)");
            SafeAddTranslation(hungarianTranslations, "FastListTooltip", "Rekurzív lista használata, ha elérhető. Több memóriát használ, de kevesebb tranzakciót.");
            SafeAddTranslation(hungarianTranslations, "UseServerModTimeFlag", "Szerver Módosítási Idő (--use-server-modtime)");
            SafeAddTranslation(hungarianTranslations, "UseServerModTimeTooltip", "Szerver módosítási idő használata objektum metaadat helyett");
            SafeAddTranslation(hungarianTranslations, "CheckAccessFlag", "Hozzáférés Ellenőrzése (--check-access)");
            SafeAddTranslation(hungarianTranslations, "CheckAccessTooltip", "Forrás és cél megfelelő hozzáférési jogosultságainak ellenőrzése");
            SafeAddTranslation(hungarianTranslations, "CreateEmptyDirsFlag", "Üres Forrás Könyvtárak Létrehozása (--create-empty-src-dirs)");
            SafeAddTranslation(hungarianTranslations, "CreateEmptyDirsTooltip", "Üres forrás könyvtárak létrehozása a célhelyen");

            SafeAddTranslation(hungarianTranslations, "VerifyChecksumTooltip", "Ellenőrzőösszeg és méret alapján kihagy, nem módosítási idő és méret alapján");
            SafeAddTranslation(hungarianTranslations, "CompareModTimeTooltip", "Módosítási idők összehasonlítása a fájlváltozásokhoz");
            SafeAddTranslation(hungarianTranslations, "VerifyTransfersTooltip", "Csak méret alapján hagy ki, nem módosítási idő alapján");

            SafeAddTranslation(hungarianTranslations, "Authentication", "Hitelesítés");
            SafeAddTranslation(hungarianTranslations, "TransferSecurity", "Átviteli Biztonság");
            SafeAddTranslation(hungarianTranslations, "SecurityPerformanceNote", "Ezek a beállítások befolyásolják a szinkronizálás teljesítményét. Az ellenőrzési opciókat csak szükség esetén engedélyezze.");

            SafeAddTranslation(hungarianTranslations, "DeleteEmptySourceDirsFlag", "Üres Forrás Könyvtárak Törlése (--delete-empty-src-dirs)");
            SafeAddTranslation(hungarianTranslations, "DeleteEmptySourceDirsTooltip", "Üres forrás könyvtárak törlése szinkronizálás után");
            SafeAddTranslation(hungarianTranslations, "IgnoreExistingFlag", "Meglévők Kihagyása (--ignore-existing)");
            SafeAddTranslation(hungarianTranslations, "IgnoreExistingTooltip", "Minden meglévő fájl kihagyása a célhelyen");
            SafeAddTranslation(hungarianTranslations, "CompareSizeOnlyFlag", "Csak Méret Összehasonlítása (--size-only)");
            SafeAddTranslation(hungarianTranslations, "CompareSizeOnlyTooltip", "Kihagyás csak méret alapján, nem módosítási idő alapján");
            SafeAddTranslation(hungarianTranslations, "PreservePermissionsFlag", "Jogosultságok Megőrzése (--perms)");
            SafeAddTranslation(hungarianTranslations, "PreservePermissionsTooltip", "Fájl jogosultságok megőrzése, ha lehetséges");
            SafeAddTranslation(hungarianTranslations, "PreserveTimestampsFlag", "Időbélyegek Megőrzése (--times)");
            SafeAddTranslation(hungarianTranslations, "PreserveTimestampsTooltip", "Fájl módosítási idők megőrzése");
            SafeAddTranslation(hungarianTranslations, "ExcludedPathsTooltip", "Vesszővel elválasztott lista a kizárandó útvonalakról (pl., *.tmp, cache/*)");
            SafeAddTranslation(hungarianTranslations, "AllowedPathsTooltip", "Vesszővel elválasztott lista az engedélyezett útvonalakról (pl., *.jpg, docs/*)");
            SafeAddTranslation(hungarianTranslations, "FilterSyntaxNote", "Használja az rclone szűrő szintaxist (pl., *.tmp, folder/*, !important.txt)");

            SafeAddTranslation(hungarianTranslations, "ParallelTransfersTooltip", "Párhuzamosan futó fájlátvitelek száma");
            SafeAddTranslation(hungarianTranslations, "CheckWorkersTooltip", "Ellenőrző folyamatok száma");
            SafeAddTranslation(hungarianTranslations, "BufferSizeTooltip", "Pufferméret a fájlmásoláshoz");
            SafeAddTranslation(hungarianTranslations, "UseMemoryMappingTooltip", "Memória leképezés használata olvasáshoz, ha lehetséges");
            SafeAddTranslation(hungarianTranslations, "BandwidthLimitTooltip", "Sávszélesség korlát MiB/s-ban (0 = korlátlan)");
            SafeAddTranslation(hungarianTranslations, "CutoffModeTooltip", "Sávszélesség korlát kezelési módja");
            SafeAddTranslation(hungarianTranslations, "CutoffModeHard", "Szigorú");
            SafeAddTranslation(hungarianTranslations, "CutoffModeSoft", "Rugalmas");
            SafeAddTranslation(hungarianTranslations, "BandwidthControl", "Sávszélesség Vezérlés");
            SafeAddTranslation(hungarianTranslations, "ParallelTransfers", "Párhuzamos Átvitelek");
            SafeAddTranslation(hungarianTranslations, "CheckWorkers", "Ellenőrző Szálak");
            SafeAddTranslation(hungarianTranslations, "BufferSize", "Puffer Méret (MiB)");
            SafeAddTranslation(hungarianTranslations, "UseMemoryMapping", "Memória Leképezés Használata");
            SafeAddTranslation(hungarianTranslations, "BandwidthLimitMiBs", "Sávszélesség Korlát (MiB/s, 0 = korlátlan)");

            // Advanced options section
            SafeAddTranslation(hungarianTranslations, "ErrorHandling", "Hibakezelés");
            SafeAddTranslation(hungarianTranslations, "RetryCount", "Újrapróbálkozások Száma");
            SafeAddTranslation(hungarianTranslations, "ConnectionTimeout", "Kapcsolat Időtúllépés (másodperc)");
            SafeAddTranslation(hungarianTranslations, "AdvancedTransferOptions", "Speciális Átviteli Beállítások");
            SafeAddTranslation(hungarianTranslations, "UseFastList", "Gyors Lista Használata");
            SafeAddTranslation(hungarianTranslations, "DisableDirectoryTraversal", "Könyvtár Bejárás Letiltása");
            SafeAddTranslation(hungarianTranslations, "PerformanceWarning", "Ezek a beállítások jelentősen befolyásolhatják a teljesítményt. Óvatosan módosítsa.");

            SafeAddTranslation(hungarianTranslations, "LanguageNoteRestart", "Megjegyzés: Az alkalmazás a kiválasztott nyelvet az újraindítás után fogja használni");

            // In AddHungarianTranslations method
            SafeAddTranslation(hungarianTranslations, "DisableDirectoryTraversalTooltip", "Ne járja be a célrendszer fájlrendszerét másolás közben");

            SafeAddTranslation(hungarianTranslations, "SyncHistory", "Szinkronizálási előzmények");
            SafeAddTranslation(hungarianTranslations, "NoSyncHistoryAvailable", "Nincs szinkronizálási előzmény.");

            SafeAddTranslation(hungarianTranslations, "ProgressPercentage", "{0}% kész");
            SafeAddTranslation(hungarianTranslations, "StartingSync", "Szinkronizálás indítása...");
            SafeAddTranslation(hungarianTranslations, "PreparingToSync", "Szinkronizálás előkészítése...");
            SafeAddTranslation(hungarianTranslations, "SyncInitializing", "ELŐKÉSZÍTÉS");
            SafeAddTranslation(hungarianTranslations, "SyncCompleted", "Szinkronizálás befejezve");
            SafeAddTranslation(hungarianTranslations, "SyncCompletedSuccess", "A szinkronizálás sikeresen befejeződött");
            SafeAddTranslation(hungarianTranslations, "SyncCancelled", "Szinkronizálás megszakítva.");
            SafeAddTranslation(hungarianTranslations, "SyncFailed", "Szinkronizálás sikertelen: {0}");
            SafeAddTranslation(hungarianTranslations, "CalculatingProgress", "Számítás...");
            SafeAddTranslation(hungarianTranslations, "CalculatingTime", "Idő számítása...");
            SafeAddTranslation(hungarianTranslations, "ZeroSpeed", "0 B/s");
            SafeAddTranslation(hungarianTranslations, "InvalidSourceTarget", "Kérem válasszon érvényes forrást és célt.");
            SafeAddTranslation(hungarianTranslations, "WaitingForSync", "Várakozás szinkronizálásra...");
            SafeAddTranslation(hungarianTranslations, "TransferSpeed", "Átviteli sebesség");
            SafeAddTranslation(hungarianTranslations, "TimeRemaining", "Hátralévő idő");

            // Standardized Operation Translations
            SafeAddTranslation(hungarianTranslations, "CheckOperation", "Fájlok ellenőrzése");
            SafeAddTranslation(hungarianTranslations, "CopyOperation", "MÁSOLÁS");
            SafeAddTranslation(hungarianTranslations, "DeleteOperation", "TÖRLÉS");
            SafeAddTranslation(hungarianTranslations, "SkipOperation", "KIHAGYÁS");
            SafeAddTranslation(hungarianTranslations, "MoveOperation", "ÁTHELYEZÉS");

            SafeAddTranslation(hungarianTranslations, "FileVerificationCheck", "Fájl ellenőrzés: {0}");
            SafeAddTranslation(hungarianTranslations, "NoFilesToTransfer", "Nincs átvitelre váró fájl");

            // Standardized Status Translations
            SafeAddTranslation(hungarianTranslations, "ScanningOperation", "KERESÉS");
            SafeAddTranslation(hungarianTranslations, "SyncOperation", "SZINKRONIZÁLÁS");
            SafeAddTranslation(hungarianTranslations, "ScanningForChanges", "Változások keresése...");

            SafeAddTranslation(hungarianTranslations, "TimeLeft", "{0} van hátra");
            SafeAddTranslation(hungarianTranslations, "PercentComplete", "{0}% kész");

            SafeAddTranslation(hungarianTranslations, "FileDeleted", "Törölve:");

            SafeAddTranslation(hungarianTranslations, "FileLabel", "Fájl");
            SafeAddTranslation(hungarianTranslations, "DateLabel", "Időpont");

        }

        public string GetString(string key)
        {
            var translations = CurrentLanguage == AppLanguage.Hungarian ? hungarianTranslations : englishTranslations;
            return translations.TryGetValue(key, out string value) ? value : key;
        }

        public string this[string key] => GetString(key);

        public event PropertyChangedEventHandler PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class LocExtension : IValueConverter
    {
        private readonly string key;

        public LocExtension(string resourceKey)
        {
            key = resourceKey;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return LocalizationManager.Instance[key];
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}