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
            SafeAddTranslation(englishTranslations, "ScheduleSyncTitle", "Schedule a sync");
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
            SafeAddTranslation(englishTranslations, "ScheduleUseOwnSettingsHint", "When ticked, these replace the application's settings for this schedule. Everything else, such as how many files are transferred at once, stays shared.");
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
            SafeAddTranslation(englishTranslations, "DownloadingRcloneUpdate", "Downloading rclone update: {0}%");
            SafeAddTranslation(englishTranslations, "RcloneInitError", "rclone could not be prepared: {0}");
            SafeAddTranslation(englishTranslations, "CheckingRcloneUpdates", "Checking for rclone updates...");
            SafeAddTranslation(englishTranslations, "RcloneUpdateCheckFailed", "Could not check for rclone updates");
            SafeAddTranslation(englishTranslations, "BrowseFolderFailed", "The folders could not be listed: {0}");
            SafeAddTranslation(englishTranslations, "HistorySynced", "Synced {0} → {1} ({2})");
            SafeAddTranslation(englishTranslations, "ExitWhileSyncingTitle", "A sync is running");
            SafeAddTranslation(englishTranslations, "ExitWhileSyncingQuestion", "A sync is still running. Closing DriveSync will stop it part way.\n\nStop it and close?");
            SafeAddTranslation(englishTranslations, "ConfirmDeleteRemoteWithSchedules", "Remove {0}? This only removes it from DriveSync. Nothing stored there is deleted.\n\nThese schedules use it and will fail until they are changed:\n{1}");
            SafeAddTranslation(englishTranslations, "SettingsLoadFailed", "Some settings could not be read, so their defaults are shown.");
            SafeAddTranslation(englishTranslations, "SettingsSaveFailed", "The settings could not be saved: {0}");
            SafeAddTranslation(englishTranslations, "SettingsResetFailed", "The settings could not be reset to their defaults. Please try again.");
            SafeAddTranslation(englishTranslations, "SelectRcloneExecutable", "Select the rclone program");
            SafeAddTranslation(englishTranslations, "UnexpectedErrorWithReason", "Something went wrong: {0}");
            SafeAddTranslation(englishTranslations, "ScheduledRunStoppedAtTime", "stopped at the time limit set for a run; the next run carries on.");
            SafeAddTranslation(englishTranslations, "ScheduledRunStoppedAtData", "stopped at the data limit set for a run; the next run carries on.");
            SafeAddTranslation(englishTranslations, "HistoryStoppedAtLimit", "{0} → {1} ({2}), stopped at the run limit");
            SafeAddTranslation(englishTranslations, "SyncStoppedAtTimeLimit", "Stopped at the time limit set for a run. What was done is kept; running it again carries on from there.");
            SafeAddTranslation(englishTranslations, "SyncStoppedAtDataLimit", "Stopped at the data limit set for a run. What was done is kept; running it again carries on from there.");
            SafeAddTranslation(englishTranslations, "SpeedChoiceAmount", "At most {0}");
            SafeAddTranslation(englishTranslations, "SpeedChoiceAsSet", "Speed as set");
            SafeAddTranslation(englishTranslations, "SpeedChoiceFull", "Full speed");
            SafeAddTranslation(englishTranslations, "SpeedHalfMB", "0.5 MB/s");
            SafeAddTranslation(englishTranslations, "SpeedChanged", "Speed of this sync: {0}.");
            SafeAddTranslation(englishTranslations, "SpeedNotChanged", "The speed could not be changed; the sync carries on as it was.");
            SafeAddTranslation(englishTranslations, "SyncSpeedTooltip", "Changes the speed of this sync without stopping it");
            SafeAddTranslation(englishTranslations, "TraySyncSpeed", "Sync speed");
            SafeAddTranslation(englishTranslations, "SpeedNoLimit", "No limit");
            SafeAddTranslation(englishTranslations, "SpeedMeteredNone", "No extra limit");
            SafeAddTranslation(englishTranslations, "RunLimitNone", "No limit");
            SafeAddTranslation(englishTranslations, "RunLimitMinutes", "{0} minutes");
            SafeAddTranslation(englishTranslations, "RunLimitHours", "{0} hours");
            SafeAddTranslation(englishTranslations, "CutoffStopAtOnce", "Stop at once");
            SafeAddTranslation(englishTranslations, "CutoffFinishFiles", "Finish the files already being sent");
            SafeAddTranslation(englishTranslations, "SpeedHoursSame", "The limited hours start and end at the same time. Choose two different times, or untick \"Only between\".");
            SafeAddTranslation(englishTranslations, "SpeedTimetableInvalid", "rclone cannot read this timetable: {0}. Every sync would fail with it, so it was not saved.");
            SafeAddTranslation(englishTranslations, "SpeedLimitsExplain", "Apply to syncs, scheduled runs, the folder browser, open folders and shares. A schedule can set a speed of its own, and a running sync can be slowed or sped up from its progress panel or the icon beside the clock.");
            SafeAddTranslation(englishTranslations, "SpeedUploadLimit", "Upload limit");
            SafeAddTranslation(englishTranslations, "SpeedDownloadLimit", "Download limit");
            SafeAddTranslation(englishTranslations, "SpeedOnlyBetween", "Only between");
            SafeAddTranslation(englishTranslations, "SpeedFullOtherwise", "full speed the rest of the day");
            SafeAddTranslation(englishTranslations, "SpeedMeteredLabel", "On a metered connection, limit to");
            SafeAddTranslation(englishTranslations, "SpeedMeteredHint", "A phone used as a hotspot, or a mobile data plan. Applies all day, and is checked as each sync, folder or share starts.");
            SafeAddTranslation(englishTranslations, "SpeedCustomTimetable", "Custom timetable (advanced)");
            SafeAddTranslation(englishTranslations, "SpeedCustomTimetableHint", "In rclone's notation, for example \"08:00,1M:off 19:00,off\" or \"Mon-08:00,512k Sat-00:00,off\". Replaces the choices above when filled in; checked with rclone before saving.");
            SafeAddTranslation(englishTranslations, "RunLimitsTitle", "Run limits");
            SafeAddTranslation(englishTranslations, "RunLimitsExplain", "For a data cap, or a sync that must be done by morning. A run that reaches a limit stops, keeps what it has done, and the next run carries on. For copy, mirror and move; a two way sync is never cut short, since it would then have to compare everything again.");
            SafeAddTranslation(englishTranslations, "RunLimitData", "Stop a run after transferring");
            SafeAddTranslation(englishTranslations, "RunLimitTime", "Stop a run after");
            SafeAddTranslation(englishTranslations, "RunLimitThen", "When a limit is reached");
            SafeAddTranslation(englishTranslations, "RclonePathHint", "Leave empty to run the copy of rclone that DriveSync downloads and keeps up to date. Choose a program here only to run another rclone instead.");
            SafeAddTranslation(englishTranslations, "RcloneInUse", "In use: {0} (rclone {1})");
            SafeAddTranslation(englishTranslations, "RcloneInUseNoVersion", "In use: {0}. It could not be started to ask its version.");
            SafeAddTranslation(englishTranslations, "RcloneOnSystemPath", "rclone from the system path");
            SafeAddTranslation(englishTranslations, "RcloneChosenMissing", "The chosen program was not found.");
            SafeAddTranslation(englishTranslations, "AccentFromWindows", "Accent color from Windows:");
            SafeAddTranslation(englishTranslations, "ChangeDetectionLabel", "How to tell that a file has changed");
            SafeAddTranslation(englishTranslations, "ChangeBySizeAndTime", "Size and modification time (recommended)");
            SafeAddTranslation(englishTranslations, "ChangeByChecksum", "Checksum (slower, catches every change)");
            SafeAddTranslation(englishTranslations, "ChangeBySizeOnly", "Size only (fastest, can miss changes)");
            SafeAddTranslation(englishTranslations, "ChangeDetectionHint", "For copy, mirror and move. A checksum means reading every file on this computer, and where the two places share no kind of checksum, rclone compares sizes only. Two-way syncs always compare size and time.");
            SafeAddTranslation(englishTranslations, "ExcludeIfPresentLabel", "Leave out folders that contain a file named");
            SafeAddTranslation(englishTranslations, "ExcludeIfPresentHint", "For example .nosync: put a file with this name in a folder, and that folder and everything in it are left out of copy, mirror and move syncs and of Verify. Leave empty to switch this off. Two-way syncs ignore it, since a folder marked on one side only would be deleted on the other.");
            SafeAddTranslation(englishTranslations, "ExcludeIfPresentInvalid", "The folder marker must be a file name only, such as .nosync, without slashes or wildcards.");
            SafeAddTranslation(englishTranslations, "MultiThreadStreams", "Parts sent at once for each large file");
            SafeAddTranslation(englishTranslations, "MultiThreadStreamsHint", "Files over 256 MB are sent in this many parts at the same time, which is often much faster. Off sends each file in one piece.");
            SafeAddTranslation(englishTranslations, "MultiThreadOff", "Off");
            SafeAddTranslation(englishTranslations, "TpsLimitLabel", "Limit requests to the storage provider");
            SafeAddTranslation(englishTranslations, "TpsLimitHint", "Some providers, Google Drive among them, refuse or slow down a program that asks too often. A limit avoids those errors at the cost of speed.");
            SafeAddTranslation(englishTranslations, "TpsPerSecond", "{0} a second");
            SafeAddTranslation(englishTranslations, "LowLevelRetries", "Tries for each failed request");
            SafeAddTranslation(englishTranslations, "LowLevelRetriesHint", "How often one request, such as a single upload, is tried again before that file counts as failed.");
            SafeAddTranslation(englishTranslations, "IdleTimeout", "Give up on a transfer that stalls for");
            SafeAddTranslation(englishTranslations, "IdleTimeoutHint", "A transfer with no data moving for this long is stopped and tried again.");
            SafeAddTranslation(englishTranslations, "IdleTimeoutNever", "Never");
            SafeAddTranslation(englishTranslations, "SecondsShort", "{0} s");
            SafeAddTranslation(englishTranslations, "ThemeSystemSetting", "Use system setting");
            SafeAddTranslation(englishTranslations, "ThemeFollowsWindowsHint", "With the system setting, DriveSync turns light or dark along with Windows. In every theme it takes its accent color from Windows, and shows it on title bars when Windows does (Settings\u00A0>\u00A0Personalization\u00A0>\u00A0Colors).");
            SafeAddTranslation(englishTranslations, "TransferScheduleTooOld", "made by an older version that kept too little to move it. Create it again on this computer.");
            SafeAddTranslation(englishTranslations, "ScheduledRunSkippedMetered", "skipped this run: the connection is metered.");
            SafeAddTranslation(englishTranslations, "TaskResultSkippedMetered", "Skipped: metered connection");
            SafeAddTranslation(englishTranslations, "ScheduledRunSkipped", "Scheduled sync skipped on a metered connection ({0})");
            SafeAddTranslation(englishTranslations, "ScheduleSpeedLimit", "Speed limit");
            SafeAddTranslation(englishTranslations, "ScheduleSpeedAsApp", "As in the settings");
            SafeAddTranslation(englishTranslations, "ScheduleSpeedUnlimited", "No limit");
            SafeAddTranslation(englishTranslations, "SkipOnMetered", "Skip runs on a metered connection");
            SafeAddTranslation(englishTranslations, "SkipOnMeteredHint", "A phone used as a hotspot, or a mobile data plan. The run is skipped and the next one tries again.");
            SafeAddTranslation(englishTranslations, "VerifySizeOnlyQuestion", "For {0} files only the sizes could be compared: the two places keep no kind of checksum in common, so a file changed without changing size would still look the same.\n\nCompare the contents too? Every file is downloaded from both places, which can take a long time.");
            SafeAddTranslation(englishTranslations, "VerifySizeOnlyNote", "(Only sizes compared for {0} files.)");
            SafeAddTranslation(englishTranslations, "VerifyDownloading", "Comparing the contents of every file…");
            SafeAddTranslation(englishTranslations, "VerifyCouldNotCompare", "The two places could not be compared: {0}");
            SafeAddTranslation(englishTranslations, "JobWatching", "Syncs changes as they happen");
            SafeAddTranslation(englishTranslations, "JobLastRun", "last run {0}");
            SafeAddTranslation(englishTranslations, "JobLastRunFailed", "failed {0}");
            SafeAddTranslation(englishTranslations, "JobWatchWrongMode", "Not watched: only copy and mirror jobs can be");
            SafeAddTranslation(englishTranslations, "JobWatchNotLocal", "Not watched: the source is not a folder on this computer");
            SafeAddTranslation(englishTranslations, "JobWatchFolderMissing", "Not watched: the source folder cannot be found");
            SafeAddTranslation(englishTranslations, "JobWatchCopied", "Changes copied for \"{0}\".");
            SafeAddTranslation(englishTranslations, "JobWatchFailedUnknown", "see the log for details");
            SafeAddTranslation(englishTranslations, "JobWatchFailed", "Copying the changes for \"{0}\" failed: {1}");
            SafeAddTranslation(englishTranslations, "SaveJobTitle", "Save as a job");
            SafeAddTranslation(englishTranslations, "SaveJobAction", "Save");
            SafeAddTranslation(englishTranslations, "SaveJobExplain", "The source, the destination and the mode are kept under this name, to run again with one click.");
            SafeAddTranslation(englishTranslations, "JobSaved", "Saved as the job \"{0}\".");
            SafeAddTranslation(englishTranslations, "JobLocationMissing", "The job \"{0}\" uses {1}, which is no longer one of your storage locations.");
            SafeAddTranslation(englishTranslations, "JobLoaded", "Job \"{0}\" chosen.");
            SafeAddTranslation(englishTranslations, "JobsRunAllDone", "All jobs run: {0} finished, {1} failed, {2} not run.");
            SafeAddTranslation(englishTranslations, "JobsRunAllStopped", "Stopped: {0} jobs finished, {1} failed, {2} not run before it was cancelled.");
            SafeAddTranslation(englishTranslations, "RenameJobTitle", "Rename job");
            SafeAddTranslation(englishTranslations, "DeleteJobTitle", "Delete job");
            SafeAddTranslation(englishTranslations, "DeleteJobQuestion", "Delete the job \"{0}\"? Only the saved job goes; no files are touched.");
            SafeAddTranslation(englishTranslations, "JobWatchWrongModeExplain", "Only copy and mirror jobs can sync as files change. A two way job would have to compare both sides at every save, and a move would carry each file away as soon as it was saved.");
            SafeAddTranslation(englishTranslations, "JobWatchNotLocalExplain", "Only a job whose source is a folder on this computer can sync as files change: Windows says when files change on its own drives, but not in the cloud.");
            SafeAddTranslation(englishTranslations, "JobWatchExplain", "While DriveSync is running, also beside the clock, new and changed files in the source of \"{0}\" are copied across about ten seconds after they change.\n\nNothing is ever deleted at the destination this way. For a mirror, deletions are carried over when the job is next run in full.");
            SafeAddTranslation(englishTranslations, "OverdueTitle", "Backups have fallen behind");
            SafeAddTranslation(englishTranslations, "OverdueOne", "The schedule {0} has not completed a sync for a while: {1}");
            SafeAddTranslation(englishTranslations, "OverdueMany", "{0} schedules have not completed a sync for a while, among them {1}: {2}");
            SafeAddTranslation(englishTranslations, "OverdueLastCompleted", "last completed {0}, {1} days ago.");
            SafeAddTranslation(englishTranslations, "OverdueNeverCompleted", "it has never completed.");
            SafeAddTranslation(englishTranslations, "OverdueOpenSchedules", "Open schedules");
            SafeAddTranslation(englishTranslations, "OverdueDismiss", "Hide until DriveSync next starts");
            SafeAddTranslation(englishTranslations, "SavedJobsTitle", "Saved jobs");
            SafeAddTranslation(englishTranslations, "RunAllJobs", "Run all");
            SafeAddTranslation(englishTranslations, "RunAllJobsHint", "Runs every saved job, one after another");
            SafeAddTranslation(englishTranslations, "RunJobNow", "Run now");
            SafeAddTranslation(englishTranslations, "JobActions", "More");
            SafeAddTranslation(englishTranslations, "JobWatchMenu", "Sync when files change");
            SafeAddTranslation(englishTranslations, "RenameJobMenu", "Rename…");
            SafeAddTranslation(englishTranslations, "DeleteJobMenu", "Delete");
            SafeAddTranslation(englishTranslations, "SaveJobButton", "Save as job");
            SafeAddTranslation(englishTranslations, "SaveJobTooltip", "Keep this source, destination and mode under a name, to run again with one click");
            SafeAddTranslation(englishTranslations, "ExplorerFolderWhileSyncing", "A folder was sent from Explorer while a sync is running; choose it again once it has finished.");
            SafeAddTranslation(englishTranslations, "ExplorerFolderMissing", "The folder {0} cannot be found.");
            SafeAddTranslation(englishTranslations, "ExplorerFolderChosen", "{0} chosen as the source.");
            SafeAddTranslation(englishTranslations, "ExplorerFolderChooseTarget", "{0} chosen as the source. Now choose where it should go.");
            SafeAddTranslation(englishTranslations, "ExplorerFolderUnsupported", "Only a folder on one of this computer's drives can be synced from here, not a whole drive or a network folder. A network folder can be added under Storage.");
            SafeAddTranslation(englishTranslations, "ExplorerDriveLocationName", "Local disk {0}");
            SafeAddTranslation(englishTranslations, "ExplorerAddDriveQuestion", "{0} is not inside any of your storage locations yet.\n\nAdd drive {1}: as a location named \"{2}\"? Any folder on that drive can then be synced, this one included.");
            SafeAddTranslation(englishTranslations, "ExplorerAddDriveFailed", "Could not add {0} as a location: {1}");
            SafeAddTranslation(englishTranslations, "ExplorerMenuLabel", "Sync with DriveSync");
            SafeAddTranslation(englishTranslations, "ReopenNeedsWinFsp", "WinFsp is no longer installed, and it is needed to open a location as a folder.");
            SafeAddTranslation(englishTranslations, "ReopenFailedTitle", "Could not open again");
            SafeAddTranslation(englishTranslations, "ReopenFailed", "{0} was open when DriveSync last closed, but could not be opened again: {1}. Open it again from Storage.");
            SafeAddTranslation(englishTranslations, "ImportConfigLocked", "rclone's settings are protected by a password DriveSync does not have. Unlock them above first.");
            SafeAddTranslation(englishTranslations, "ImportNotOurFile", "This is not a DriveSync transfer file, or it is damaged.");
            SafeAddTranslation(englishTranslations, "ImportWrongPassword", "That password does not open this file.");
            SafeAddTranslation(englishTranslations, "ReopenLiveLocations", "Open folders and shares again when DriveSync starts");
            SafeAddTranslation(englishTranslations, "ReopenLiveLocationsHint", "Locations open as a folder or shared on the network when DriveSync closes are opened again, shares with the same address and password.");
            SafeAddTranslation(englishTranslations, "ExplorerMenuSetting", "Add \"Sync with DriveSync\" to folders in Explorer");
            SafeAddTranslation(englishTranslations, "ExplorerMenuHint", "Right click a folder to open DriveSync with it as the source. On Windows 11 it is under \"Show more options\". Windows asks for permission each time, since DriveSync runs as administrator.");
            SafeAddTranslation(englishTranslations, "TransferTitle", "Move to another computer");
            SafeAddTranslation(englishTranslations, "TransferExplain", "Puts the settings, saved jobs, storage locations with their sign ins, and schedules in one file, protected by a password you choose. Import it on the other computer.");
            SafeAddTranslation(englishTranslations, "TransferExport", "Export…");
            SafeAddTranslation(englishTranslations, "TransferImport", "Import…");
            SafeAddTranslation(englishTranslations, "TransferExportTitle", "Export to a file");
            SafeAddTranslation(englishTranslations, "TransferExportAction", "Continue");
            SafeAddTranslation(englishTranslations, "TransferExportExplain", "The file lets anyone with this password reach every storage location without signing in. Choose one of at least 8 characters, and keep the file somewhere safe.");
            SafeAddTranslation(englishTranslations, "TransferPasswordShort", "Use at least 8 characters.");
            SafeAddTranslation(englishTranslations, "TransferFileFilter", "DriveSync transfer file");
            SafeAddTranslation(englishTranslations, "TransferExporting", "Exporting…");
            SafeAddTranslation(englishTranslations, "TransferExported", "Exported to {0}.");
            SafeAddTranslation(englishTranslations, "TransferExportFailed", "Could not export: {0}");
            SafeAddTranslation(englishTranslations, "TransferImportTitle", "Import from a file");
            SafeAddTranslation(englishTranslations, "TransferImportAction", "Open");
            SafeAddTranslation(englishTranslations, "TransferImportExplain", "The password chosen when the file was exported.");
            SafeAddTranslation(englishTranslations, "TransferImportQuestion", "This computer's DriveSync settings are replaced by the ones in the file, and its storage locations, saved jobs and schedules are added. Locations and schedules with names already used here are kept as they are.\n\nImport now?");
            SafeAddTranslation(englishTranslations, "TransferImporting", "Importing…");
            SafeAddTranslation(englishTranslations, "TransferImported", "Imported: {0} storage locations, {1} saved jobs and {2} schedules, and the settings.");
            SafeAddTranslation(englishTranslations, "TransferKeptExisting", "Already here, so kept as they are: {0}");
            SafeAddTranslation(englishTranslations, "TransferProblems", "Some things could not be imported:\n{0}");
            SafeAddTranslation(englishTranslations, "TransferImportFailed", "Could not import: {0}");
            SafeAddTranslation(englishTranslations, "CopyFilesInUse", "Copy files that are in use");
            SafeAddTranslation(englishTranslations, "CopyFilesInUseHint", "Files other programs hold open, such as an Outlook mailbox, are copied from a Windows snapshot of the drive. For copy and mirror syncs from a folder on this computer; adds a few seconds to each run.");
            SafeAddTranslation(englishTranslations, "ConfirmReset", "Put every setting back to its default? Your storage locations and schedules are not affected.");
            SafeAddTranslation(englishTranslations, "ConfigPasswordTitle", "Password for the storage settings");
            SafeAddTranslation(englishTranslations, "ConfigPasswordExplain", "rclone keeps the sign-ins of all your storage locations in one settings file. With a password, that file is encrypted, so a copy of it is of no use to anyone else. DriveSync remembers the password for your Windows account, so syncs and schedules keep working without asking.");
            SafeAddTranslation(englishTranslations, "ConfigPasswordChecking", "Checking...");
            SafeAddTranslation(englishTranslations, "ConfigNotProtected", "Not protected: the settings file is stored as plain text.");
            SafeAddTranslation(englishTranslations, "ConfigProtected", "Protected with a password.");
            SafeAddTranslation(englishTranslations, "ConfigLocked", "Protected with a password DriveSync does not have, so your storage locations cannot be used until you enter it.");
            SafeAddTranslation(englishTranslations, "ConfigProtectionUnknown", "rclone could not be asked whether the settings are protected.");
            SafeAddTranslation(englishTranslations, "ConfigPasswordSet", "Set a password...");
            SafeAddTranslation(englishTranslations, "ConfigPasswordChange", "Change the password...");
            SafeAddTranslation(englishTranslations, "ConfigPasswordRemove", "Remove the password");
            SafeAddTranslation(englishTranslations, "ConfigPasswordUnlock", "Enter the password");
            SafeAddTranslation(englishTranslations, "ConfigPasswordSetTitle", "Protect the storage settings");
            SafeAddTranslation(englishTranslations, "ConfigPasswordChangeTitle", "Change the password");
            SafeAddTranslation(englishTranslations, "ConfigPasswordSave", "Protect");
            SafeAddTranslation(englishTranslations, "ConfigPasswordSetExplain", "Choose a password you will remember. DriveSync keeps it for you; you need it yourself only to use these settings outside DriveSync, or on another computer.");
            SafeAddTranslation(englishTranslations, "ConfigPasswordRemoveQuestion", "Remove the password? The settings file is then stored as plain text again.");
            SafeAddTranslation(englishTranslations, "ConfigPasswordRemoveFailed", "The password could not be removed: {0}");
            SafeAddTranslation(englishTranslations, "ConfigPasswordEmpty", "Type a password.");
            SafeAddTranslation(englishTranslations, "ConfigPasswordOneLine", "A password cannot contain a line break.");
            SafeAddTranslation(englishTranslations, "ConfigPasswordWrong", "That password does not open the settings. Try again.");
            SafeAddTranslation(englishTranslations, "ConfigFileNotFound", "rclone's settings file could not be found.");
            SafeAddTranslation(englishTranslations, "PasswordsDoNotMatch", "The two passwords are not the same.");
            SafeAddTranslation(englishTranslations, "PasswordLabel", "Password");
            SafeAddTranslation(englishTranslations, "PasswordConfirmLabel", "The same password again");
            SafeAddTranslation(englishTranslations, "ConfigUnlockTitle", "Your storage settings are locked");
            SafeAddTranslation(englishTranslations, "ConfigUnlockExplain", "rclone's settings file is protected by a password DriveSync does not have. Enter it to use your storage locations; DriveSync then remembers it for your Windows account.");
            SafeAddTranslation(englishTranslations, "ConfigUnlockLater", "Not now");
            SafeAddTranslation(englishTranslations, "StillUploadingQuestion", "{0} file(s) saved into {1} have not finished uploading.\n\nWait for them before stopping? Choose No to stop now; they will then be uploaded the next time {1} is opened as a folder or shared.");
            SafeAddTranslation(englishTranslations, "WaitingForUploads", "Waiting for {0} to finish uploading...");
            SafeAddTranslation(englishTranslations, "ExitWithUploadsQuestion", "{0} file(s) saved into opened folders or shares have not finished uploading. If you quit now, they stay on this computer and are uploaded the next time you open or share that location.\n\nQuit anyway?");
            SafeAddTranslation(englishTranslations, "OpenAsFolderAction", "Open as a folder");
            SafeAddTranslation(englishTranslations, "ShowFolderAction", "Show the folder");
            SafeAddTranslation(englishTranslations, "CloseFolderAction", "Close the folder");
            SafeAddTranslation(englishTranslations, "ShareAction", "Share on the network...");
            SafeAddTranslation(englishTranslations, "SharingDetailsAction", "Sharing details");
            SafeAddTranslation(englishTranslations, "StopSharingAction", "Stop sharing");
            SafeAddTranslation(englishTranslations, "LiveOpenAt", "Open at {0}");
            SafeAddTranslation(englishTranslations, "LiveSharedAt", "Shared at {0}");
            SafeAddTranslation(englishTranslations, "WinFspNeeded", "Opening a location as a folder needs WinFsp, a free component that lets programs like rclone add folders to Windows. It is not installed.\n\nOpen the WinFsp download page now? After installing it, choose “Open as a folder” again.");
            SafeAddTranslation(englishTranslations, "OpeningAsFolder", "Opening {0} as a folder...");
            SafeAddTranslation(englishTranslations, "OpenedAsFolder", "{0} is open at {1}. Programs can use the files there directly; it stays open until you close it or quit DriveSync.");
            SafeAddTranslation(englishTranslations, "OpenAsFolderFailed", "{0} could not be opened as a folder: {1}");
            SafeAddTranslation(englishTranslations, "FolderAlreadyHasFiles", "The folder {0} already exists and has files in it, so nothing can be opened there. Move or rename it first.");
            SafeAddTranslation(englishTranslations, "FolderClosed", "{0} is no longer open as a folder.");
            SafeAddTranslation(englishTranslations, "SharingStoppedFor", "{0} is no longer shared.");
            SafeAddTranslation(englishTranslations, "LiveStartTimedOut", "rclone did not get ready in time.");
            SafeAddTranslation(englishTranslations, "ShareTitle", "Share on the network");
            SafeAddTranslation(englishTranslations, "ShareHeading", "Share {0} on your network");
            SafeAddTranslation(englishTranslations, "ShareLede", "Other computers, phones and TVs on the same network can then reach these files, for as long as DriveSync keeps running.");
            SafeAddTranslation(englishTranslations, "ShareHttp", "In a web browser");
            SafeAddTranslation(englishTranslations, "ShareHttpHint", "Anyone with the address and password can look through the files and download them.");
            SafeAddTranslation(englishTranslations, "ShareWebDav", "As a network drive");
            SafeAddTranslation(englishTranslations, "ShareWebDavHint", "Opened as a drive by Windows, macOS and many phone apps, as if the files were on that device.");
            SafeAddTranslation(englishTranslations, "ShareDlna", "To TVs and media players");
            SafeAddTranslation(englishTranslations, "ShareDlnaHint", "Photos, music and videos show up by themselves on smart TVs and players. Anyone on the network can watch them; nothing can be changed.");
            SafeAddTranslation(englishTranslations, "ShareReadOnly", "Others can only look and download, not change or delete");
            SafeAddTranslation(englishTranslations, "ShareOnAddress", "On the network at");
            SafeAddTranslation(englishTranslations, "ShareStart", "Start sharing");
            SafeAddTranslation(englishTranslations, "ShareStop", "Stop sharing");
            SafeAddTranslation(englishTranslations, "ShareCopy", "Copy");
            SafeAddTranslation(englishTranslations, "ShareAddress", "Address");
            SafeAddTranslation(englishTranslations, "ShareUser", "User name");
            SafeAddTranslation(englishTranslations, "SharePassword", "Password");
            SafeAddTranslation(englishTranslations, "ShareStarting", "Starting...");
            SafeAddTranslation(englishTranslations, "ShareRunning", "Shared. It stays shared until you stop it or quit DriveSync.");
            SafeAddTranslation(englishTranslations, "ShareStopped", "Sharing has stopped.");
            SafeAddTranslation(englishTranslations, "ShareFailed", "Sharing could not start: {0}");
            SafeAddTranslation(englishTranslations, "ShareCopied", "Copied.");
            SafeAddTranslation(englishTranslations, "ShareNoNetwork", "This computer is not on a home or office network, so there is nowhere to share on.");
            SafeAddTranslation(englishTranslations, "ShareConnectHttp", "Open the address in a browser on the other device and sign in with the user name and password.");
            SafeAddTranslation(englishTranslations, "ShareConnectWebDav", "In Windows, choose “Map network drive” in File Explorer and enter the address; on a Mac, use Go › Connect to Server. Sign in with the user name and password.");
            SafeAddTranslation(englishTranslations, "ShareConnectDlna", "Look for “DriveSync” in the media or sources list of the TV or player.");
            SafeAddTranslation(englishTranslations, "ShareIsReadOnly", "Nothing can be changed or deleted from there.");
            SafeAddTranslation(englishTranslations, "ShareIsWritable", "Files can be changed and deleted from there too.");
            SafeAddTranslation(englishTranslations, "ShareTrustNote", "Only share on networks you trust. Windows may ask whether rclone may accept connections; allow it on private networks.");
            SafeAddTranslation(englishTranslations, "PromptCannotBeEmpty", "This cannot be left empty.");
            SafeAddTranslation(englishTranslations, "WebLinkAction", "From a web link");
            SafeAddTranslation(englishTranslations, "WebLinkTitle", "Download from a web link");
            SafeAddTranslation(englishTranslations, "WebLinkAccept", "Download");
            SafeAddTranslation(englishTranslations, "WebLinkExplanation", "Paste the address of a file on the web. It is saved straight into “{0}”.");
            SafeAddTranslation(englishTranslations, "WebLinkInvalid", "That is not a web address. It should start with http:// or https://.");
            SafeAddTranslation(englishTranslations, "WebLinkNeedsName", "The address does not say what the file is called. Give it a name to save it under.");
            SafeAddTranslation(englishTranslations, "WebLinkNameTitle", "Name the downloaded file");
            SafeAddTranslation(englishTranslations, "WebLinkNameTaken", "“{0}” is already here, and nothing was overwritten. Give the download another name.");
            SafeAddTranslation(englishTranslations, "WebLinkSaved", "Saved “{0}” from the web.");
            SafeAddTranslation(englishTranslations, "WebLinkDownloading", "Downloading from the web...");
            SafeAddTranslation(englishTranslations, "WebLinkFailed", "The download failed: {0}");
            SafeAddTranslation(englishTranslations, "LinkNoExpiry", "Link that does not expire");
            SafeAddTranslation(englishTranslations, "LinkExpires1Day", "Link for 1 day");
            SafeAddTranslation(englishTranslations, "LinkExpires7Days", "Link for 7 days");
            SafeAddTranslation(englishTranslations, "LinkExpires30Days", "Link for 30 days");
            SafeAddTranslation(englishTranslations, "Duration1Day", "1 day");
            SafeAddTranslation(englishTranslations, "Duration7Days", "7 days");
            SafeAddTranslation(englishTranslations, "Duration30Days", "30 days");
            SafeAddTranslation(englishTranslations, "BrowserLinkCopiedExpiring", "Link copied. It stops working after {0} where the provider supports time limits; where it does not, the link does not expire.");
            SafeAddTranslation(englishTranslations, "ProviderHistoryButton", "Deleted and older versions");
            SafeAddTranslation(englishTranslations, "ProviderHistoryTitle", "Deleted files and older versions");
            SafeAddTranslation(englishTranslations, "ProviderTrashLede", "Files deleted from “{0}” and the folders in it that are still in the provider's trash. Restoring puts a copy back where the file was; if something else has its name now, the copy gets a name of its own.");
            SafeAddTranslation(englishTranslations, "ProviderVersionsLede", "Earlier versions of the files in “{0}” and the folders in it, as the storage keeps them. Restoring a version makes it the current one; the one that was current is kept as an earlier version.");
            SafeAddTranslation(englishTranslations, "ProviderHistoryReading", "Asking {0} what it still holds...");
            SafeAddTranslation(englishTranslations, "ProviderHistoryEmpty", "{0} holds nothing deleted or replaced from here.");
            SafeAddTranslation(englishTranslations, "ProviderHistoryCount", "{0} item(s)");
            SafeAddTranslation(englishTranslations, "ProviderHistoryFailed", "{0} could not be asked: {1}");
            SafeAddTranslation(englishTranslations, "ProviderHistoryRestore", "Restore");
            SafeAddTranslation(englishTranslations, "ProviderHistoryReload", "Read again");
            SafeAddTranslation(englishTranslations, "ProviderHistoryRestoring", "Restoring {0}...");
            SafeAddTranslation(englishTranslations, "ProviderHistoryRestored", "{0} item(s) restored.");
            SafeAddTranslation(englishTranslations, "ProviderHistoryRestoreFailed", "{0} restored, {1} could not be: {2}");
            SafeAddTranslation(englishTranslations, "ProviderHistoryOneVersionEach", "Choose one version of each file: only one of them can become the current one.");
            SafeAddTranslation(englishTranslations, "ProviderHistoryChooseFirst", "Choose what to restore first.");
            SafeAddTranslation(englishTranslations, "ProviderHistoryVersionOf", "Version from {0}");
            SafeAddTranslation(englishTranslations, "ProviderHistoryChanged", "Last changed {0}");
            SafeAddTranslation(englishTranslations, "ProviderHistoryRestoredTo", "Restored to {0}");
            SafeAddTranslation(englishTranslations, "RestoredSuffix", "restored");
            SafeAddTranslation(englishTranslations, "TwoWaySettingsTitle", "Two-way syncs");
            SafeAddTranslation(englishTranslations, "TwoWayConflictQuestion", "When a file was changed on both sides");
            SafeAddTranslation(englishTranslations, "ConflictRuleAsk", "Keep both and ask me");
            SafeAddTranslation(englishTranslations, "ConflictRuleNewer", "Keep the newer one");
            SafeAddTranslation(englishTranslations, "ConflictRuleSource", "Keep the source's version");
            SafeAddTranslation(englishTranslations, "ConflictRuleDestination", "Keep the destination's version");
            SafeAddTranslation(englishTranslations, "ConflictKeepLoser", "Keep the other version as a copy");
            SafeAddTranslation(englishTranslations, "ConflictKeepLoserHint", "It is kept beside the winner as name.conflict1. Untick to delete it instead. If both were changed at the very same moment there is no winner: both are kept and you are asked.");
            SafeAddTranslation(englishTranslations, "OnlyChangedWithin", "Only files changed in");
            SafeAddTranslation(englishTranslations, "AgeAnyTime", "Any time");
            SafeAddTranslation(englishTranslations, "AgeLastDay", "The last day");
            SafeAddTranslation(englishTranslations, "AgeLast7Days", "The last 7 days");
            SafeAddTranslation(englishTranslations, "AgeLast30Days", "The last 30 days");
            SafeAddTranslation(englishTranslations, "AgeLast90Days", "The last 90 days");
            SafeAddTranslation(englishTranslations, "AgeLastYear", "The last year");
            SafeAddTranslation(englishTranslations, "SkipChangedWithin", "Leave out files changed in the last");
            SafeAddTranslation(englishTranslations, "AgeNoWait", "Nothing left out");
            SafeAddTranslation(englishTranslations, "Age15Minutes", "15 minutes");
            SafeAddTranslation(englishTranslations, "Age1Hour", "Hour");
            SafeAddTranslation(englishTranslations, "Age1Day", "Day");
            SafeAddTranslation(englishTranslations, "AgeLimitsHint", "A file left out by these limits is neither copied nor deleted at the destination, and Verify leaves it out too. Leaving out the newest files stops one still being written from being copied half finished. Two-way syncs always take every file.");
            SafeAddTranslation(englishTranslations, "RcloneDownloadFailed", "rclone could not be downloaded. Please check your internet connection and try again.");
            SafeAddTranslation(englishTranslations, "RcloneDownloadFailedRetried", "rclone could not be downloaded, even after several attempts. Please check your internet connection and try again.");
            SafeAddTranslation(englishTranslations, "StartupFailed", "DriveSync could not start: {0}\n\nIt will now close.");
            SafeAddTranslation(englishTranslations, "MoreStorageKinds", "— Everything else rclone supports —");
            SafeAddTranslation(englishTranslations, "ReadingStorageKind", "Reading what {0} needs...");
            SafeAddTranslation(englishTranslations, "StorageKindUnknown", "rclone does not describe {0}, so no form can be shown for it.");
            SafeAddTranslation(englishTranslations, "SignInWithBrowser", "Sign in with a browser");
            SafeAddTranslation(englishTranslations, "SignInWithBrowserHint", "This provider usually signs in through a browser window. Untick it if it asks you for a user name and a password below instead.");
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
            SafeAddTranslation(englishTranslations, "NeverOverwriteNewerHint", "If the copy at the destination was changed more recently, it is left alone. For copy, mirror and move.");
            SafeAddTranslation(englishTranslations, "KeepReplacedFiles", "Keep replaced files instead of losing them");
            SafeAddTranslation(englishTranslations, "KeepReplacedFilesHint", "Anything a sync would overwrite or delete, in any mode, is moved into a dated folder called “DriveSync replaced files” at the top of that storage location, so it can be recovered. A two-way sync keeps them on both sides.");
            SafeAddTranslation(englishTranslations, "MaxDeleteLimit", "Stop if more files than this would be deleted");
            SafeAddTranslation(englishTranslations, "MaxDeleteLimitHint", "Applies to mirroring only; 0 means no limit. This is what stops a mirror emptying the destination when the source cannot be read properly. Two-way syncs have rclone's own safeguard instead: they stop when more than half the files would be deleted.");
            SafeAddTranslation(englishTranslations, "TrackRenames", "Don't upload a file again when it was only renamed or moved");
            SafeAddTranslation(englishTranslations, "TrackRenamesHint", "The file is moved at the other end instead, which is far quicker than sending it again. For mirror syncs, between places that share a kind of checksum.");
            SafeAddTranslation(englishTranslations, "ModifyWindow", "Allowed difference between file times, in seconds");
            SafeAddTranslation(englishTranslations, "ModifyWindowHint", "Network drives often record times a second or two out, which makes unchanged files look changed. 0 compares times exactly. Applies to two-way syncs too.");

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
            SafeAddTranslation(englishTranslations, "RetryCountTooltip", "If a run ends with errors, it is run again, up to this many times in all. 1 runs it once.");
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
            SafeAddTranslation(englishTranslations, "RetryCount", "Attempts per run");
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
            SafeAddTranslation(englishTranslations, "CreateEmptyDirsTooltip", "Folders with nothing in them are created at the destination too. For copy, mirror and move.");

            // Security-related translations
            SafeAddTranslation(englishTranslations, "VerifyChecksumTooltip", "Skip based on checksum & size, not mod-time & size");
            SafeAddTranslation(englishTranslations, "CompareModTimeTooltip", "Compare modification times for file changes");
            SafeAddTranslation(englishTranslations, "VerifyTransfersTooltip", "Skip based on sizes only, not mod-time");

            // Sync behavior translations
            SafeAddTranslation(englishTranslations, "DeleteEmptySourceDirsFlag", "After a move, delete the folders it emptied at the source (--delete-empty-src-dirs)");
            SafeAddTranslation(englishTranslations, "DeleteEmptySourceDirsTooltip", "Moves only: the other modes never remove anything from the source.");
            SafeAddTranslation(englishTranslations, "IgnoreExistingFlag", "Ignore Existing (--ignore-existing)");
            SafeAddTranslation(englishTranslations, "IgnoreExistingTooltip", "A file already at the destination is never written over, even if it changed at the source. For copy, mirror and move.");
            SafeAddTranslation(englishTranslations, "CompareSizeOnlyFlag", "Compare Size Only (--size-only)");
            SafeAddTranslation(englishTranslations, "CompareSizeOnlyTooltip", "Skip based on sizes only, not mod-time");
            SafeAddTranslation(englishTranslations, "PreservePermissionsFlag", "Preserve Permissions (--perms)");
            SafeAddTranslation(englishTranslations, "PreservePermissionsTooltip", "Preserve file permissions when possible");
            SafeAddTranslation(englishTranslations, "PreserveTimestampsFlag", "Preserve Timestamps (--times)");
            SafeAddTranslation(englishTranslations, "PreserveTimestampsTooltip", "Preserve file modification times");
            SafeAddTranslation(englishTranslations, "ExcludedPathsTooltip", "Comma-separated list of paths to exclude (e.g., *.tmp, cache/*)");
            SafeAddTranslation(englishTranslations, "AllowedPathsTooltip", "Comma-separated list of paths to include (e.g., *.jpg, docs/*)");
            SafeAddTranslation(englishTranslations, "FilterSyntaxNote", "Patterns follow rclone's filter rules, for example *.tmp, Cache/** or Photos/2019/**");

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

            SafeAddTranslation(englishTranslations, "LanguageNoteRestart", "Most of the text changes as soon as you save; a few messages already on screen change after DriveSync is restarted.");

            // In AddEnglishTranslations method
            SafeAddTranslation(englishTranslations, "DisableDirectoryTraversalTooltip", "Speeds up a copy or move of a few files into a place that holds very many, by not listing the destination. Mirrors always list it.");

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
            SafeAddTranslation(hungarianTranslations, "ScheduleSyncTitle", "Szinkronizálás ütemezése");
            SafeAddTranslation(hungarianTranslations, "SourceRemote", "Forrás");
            SafeAddTranslation(hungarianTranslations, "TargetRemote", "Cél");
            SafeAddTranslation(hungarianTranslations, "StartDate", "Kezdés dátuma");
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
            SafeAddTranslation(hungarianTranslations, "ApplicationSettings", "Beállítások");
            SafeAddTranslation(hungarianTranslations, "RcloneExecutablePath", "Az rclone program helye");
            SafeAddTranslation(hungarianTranslations, "DefaultSyncMode", "Alapértelmezett mód");

            // Notification Settings Section
            SafeAddTranslation(hungarianTranslations, "NotificationSettings", "Értesítési beállítások");
            SafeAddTranslation(hungarianTranslations, "ShowNotifications", "Értesítések megjelenítése");
            SafeAddTranslation(hungarianTranslations, "EnableSound", "Hang engedélyezése");
            SafeAddTranslation(hungarianTranslations, "SoundPath", "Hangfájl helye");

            // Bandwidth Throttling Section
            SafeAddTranslation(hungarianTranslations, "BandwidthThrottling", "Sávszélesség-korlátozás");
            SafeAddTranslation(hungarianTranslations, "UploadLimit", "Feltöltési korlát");
            SafeAddTranslation(hungarianTranslations, "DownloadLimit", "Letöltési korlát");

            // File Filters Section
            SafeAddTranslation(hungarianTranslations, "FileFilters", "Fájlszűrők"); SafeAddTranslation(hungarianTranslations, "ExclusionPatterns", "Kizárási minták");

            // User Interface Section
            SafeAddTranslation(hungarianTranslations, "UserInterface", "Felhasználói felület");
            SafeAddTranslation(hungarianTranslations, "Theme", "Téma");
            SafeAddTranslation(hungarianTranslations, "FontSize", "Betűméret");

            // Advanced Options Section
            SafeAddTranslation(hungarianTranslations, "AdvancedOptions", "Speciális beállítások");
            SafeAddTranslation(hungarianTranslations, "RetryCount", "Próbálkozások futásonként");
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
            SafeAddTranslation(hungarianTranslations, "DefaultRepeat", "Alapértelmezett ismétlés");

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
            SafeAddTranslation(hungarianTranslations, "ScheduleUseOwnSettingsHint", "Ha be van jelölve, ezek lépnek az alkalmazás beállításai helyébe ennél az ütemezésnél. Minden más, például az egyszerre átvitt fájlok száma, közös marad.");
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
            SafeAddTranslation(hungarianTranslations, "DownloadingRcloneUpdate", "Az rclone frissítésének letöltése: {0}%");
            SafeAddTranslation(hungarianTranslations, "RcloneInitError", "Az rclone előkészítése nem sikerült: {0}");
            SafeAddTranslation(hungarianTranslations, "CheckingRcloneUpdates", "Az rclone frissítéseinek keresése...");
            SafeAddTranslation(hungarianTranslations, "RcloneUpdateCheckFailed", "Nem sikerült ellenőrizni az rclone frissítéseit");
            SafeAddTranslation(hungarianTranslations, "BrowseFolderFailed", "A mappákat nem sikerült listázni: {0}");
            SafeAddTranslation(hungarianTranslations, "HistorySynced", "Szinkronizálás: {0} → {1} ({2})");
            SafeAddTranslation(hungarianTranslations, "ExitWhileSyncingTitle", "Szinkronizálás folyamatban");
            SafeAddTranslation(hungarianTranslations, "ExitWhileSyncingQuestion", "Egy szinkronizálás még folyamatban van. A DriveSync bezárása félbeszakítja.\n\nLeállítja és bezárja?");
            SafeAddTranslation(hungarianTranslations, "ConfirmDeleteRemoteWithSchedules", "Eltávolítja a(z) {0} tárhelyet? Ez csak a DriveSync-ből távolítja el, a rajta tárolt adatok megmaradnak.\n\nEzek az ütemezések használják, és hibával fognak leállni, amíg nem módosítja őket:\n{1}");
            SafeAddTranslation(hungarianTranslations, "SettingsLoadFailed", "Néhány beállítást nem sikerült beolvasni, ezért az alapértékük látható.");
            SafeAddTranslation(hungarianTranslations, "SettingsSaveFailed", "A beállításokat nem sikerült menteni: {0}");
            SafeAddTranslation(hungarianTranslations, "SettingsResetFailed", "A beállításokat nem sikerült visszaállítani. Kérjük, próbálja újra.");
            SafeAddTranslation(hungarianTranslations, "SelectRcloneExecutable", "Az rclone program kiválasztása");
            SafeAddTranslation(hungarianTranslations, "UnexpectedErrorWithReason", "Hiba történt: {0}");
            SafeAddTranslation(hungarianTranslations, "ScheduledRunStoppedAtTime", "megállt a futásonként beállított időkorlátnál; a következő futás folytatja.");
            SafeAddTranslation(hungarianTranslations, "ScheduledRunStoppedAtData", "megállt a futásonként beállított adatkorlátnál; a következő futás folytatja.");
            SafeAddTranslation(hungarianTranslations, "HistoryStoppedAtLimit", "{0} → {1} ({2}), megállt a futási korlátnál");
            SafeAddTranslation(hungarianTranslations, "SyncStoppedAtTimeLimit", "Megállt a futásonként beállított időkorlátnál. Ami elkészült, megmarad; az újabb futás onnan folytatja.");
            SafeAddTranslation(hungarianTranslations, "SyncStoppedAtDataLimit", "Megállt a futásonként beállított adatkorlátnál. Ami elkészült, megmarad; az újabb futás onnan folytatja.");
            SafeAddTranslation(hungarianTranslations, "SpeedChoiceAmount", "Legfeljebb {0}");
            SafeAddTranslation(hungarianTranslations, "SpeedChoiceAsSet", "Beállított sebesség");
            SafeAddTranslation(hungarianTranslations, "SpeedChoiceFull", "Teljes sebesség");
            SafeAddTranslation(hungarianTranslations, "SpeedHalfMB", "0,5 MB/s");
            SafeAddTranslation(hungarianTranslations, "SpeedChanged", "A szinkronizálás sebessége: {0}.");
            SafeAddTranslation(hungarianTranslations, "SpeedNotChanged", "A sebesség nem módosítható; a szinkronizálás a korábbi sebességgel halad.");
            SafeAddTranslation(hungarianTranslations, "SyncSpeedTooltip", "Leállítás nélkül módosítja ennek a szinkronizálásnak a sebességét");
            SafeAddTranslation(hungarianTranslations, "TraySyncSpeed", "Szinkronizálás sebessége");
            SafeAddTranslation(hungarianTranslations, "SpeedNoLimit", "Nincs korlát");
            SafeAddTranslation(hungarianTranslations, "SpeedMeteredNone", "Nincs külön korlát");
            SafeAddTranslation(hungarianTranslations, "RunLimitNone", "Nincs korlát");
            SafeAddTranslation(hungarianTranslations, "RunLimitMinutes", "{0} perc");
            SafeAddTranslation(hungarianTranslations, "RunLimitHours", "{0} óra");
            SafeAddTranslation(hungarianTranslations, "CutoffStopAtOnce", "Azonnal megáll");
            SafeAddTranslation(hungarianTranslations, "CutoffFinishFiles", "Befejezi a már küldés alatt álló fájlokat");
            SafeAddTranslation(hungarianTranslations, "SpeedHoursSame", "A korlátozott időszak ugyanakkor kezdődik és ér véget. Válasszon két különböző időpontot, vagy vegye ki a pipát a „Csak ekkor” elől.");
            SafeAddTranslation(hungarianTranslations, "SpeedTimetableInvalid", "Az rclone nem tudja értelmezni ezt az időbeosztást: {0}. Ezzel minden szinkronizálás meghiúsulna, ezért nem lett mentve.");
            SafeAddTranslation(hungarianTranslations, "SpeedLimitsExplain", "A szinkronizálásokra, az ütemezett futásokra, a mappaböngészőre, a megnyitott mappákra és a megosztásokra vonatkoznak. Egy ütemezésnek lehet saját sebessége, és a futó szinkronizálás a folyamatjelzőn vagy az óra melletti ikonon lassítható vagy gyorsítható.");
            SafeAddTranslation(hungarianTranslations, "SpeedUploadLimit", "Feltöltési korlát");
            SafeAddTranslation(hungarianTranslations, "SpeedDownloadLimit", "Letöltési korlát");
            SafeAddTranslation(hungarianTranslations, "SpeedOnlyBetween", "Csak ekkor");
            SafeAddTranslation(hungarianTranslations, "SpeedFullOtherwise", "a nap többi részében teljes sebesség");
            SafeAddTranslation(hungarianTranslations, "SpeedMeteredLabel", "Forgalomkorlátos kapcsolaton legfeljebb");
            SafeAddTranslation(hungarianTranslations, "SpeedMeteredHint", "Például hotspotként használt telefon vagy mobilinternet. Egész nap érvényes, és minden szinkronizálás, mappa és megosztás indításakor ellenőrződik.");
            SafeAddTranslation(hungarianTranslations, "SpeedCustomTimetable", "Egyéni időbeosztás (haladó)");
            SafeAddTranslation(hungarianTranslations, "SpeedCustomTimetableHint", "Az rclone jelölésével, például „08:00,1M:off 19:00,off” vagy „Mon-08:00,512k Sat-00:00,off”. Ha ki van töltve, a fenti választások helyébe lép; mentés előtt az rclone ellenőrzi.");
            SafeAddTranslation(hungarianTranslations, "RunLimitsTitle", "Futási korlátok");
            SafeAddTranslation(hungarianTranslations, "RunLimitsExplain", "Adatkerethez, vagy ha a szinkronizálásnak reggelre végeznie kell. A korlátot elérő futás megáll, megtartja, amit elvégzett, és a következő futás folytatja. Másolásra, tükrözésre és áthelyezésre; a kétirányú szinkronizálás sosem szakad meg, mert akkor mindent újra össze kellene vetnie.");
            SafeAddTranslation(hungarianTranslations, "RunLimitData", "Futás leállítása ennyi átvitel után");
            SafeAddTranslation(hungarianTranslations, "RunLimitTime", "Futás leállítása ennyi idő után");
            SafeAddTranslation(hungarianTranslations, "RunLimitThen", "A korlát elérésekor");
            SafeAddTranslation(hungarianTranslations, "RclonePathHint", "Hagyja üresen, hogy a DriveSync által letöltött és naprakészen tartott rclone fusson. Csak akkor adjon meg itt programot, ha másik rclone-t szeretne futtatni.");
            SafeAddTranslation(hungarianTranslations, "RcloneInUse", "Használatban: {0} (rclone {1})");
            SafeAddTranslation(hungarianTranslations, "RcloneInUseNoVersion", "Használatban: {0}. Nem sikerült elindítani, így a verziója nem ismert.");
            SafeAddTranslation(hungarianTranslations, "RcloneOnSystemPath", "a rendszerútvonalon található rclone");
            SafeAddTranslation(hungarianTranslations, "RcloneChosenMissing", "A megadott program nem található.");
            SafeAddTranslation(hungarianTranslations, "AccentFromWindows", "Kiemelőszín a Windowsból:");
            SafeAddTranslation(hungarianTranslations, "ChangeDetectionLabel", "Miből derüljön ki, hogy egy fájl megváltozott");
            SafeAddTranslation(hungarianTranslations, "ChangeBySizeAndTime", "Méret és módosítási idő (ajánlott)");
            SafeAddTranslation(hungarianTranslations, "ChangeByChecksum", "Ellenőrzőösszeg (lassabb, minden változást észrevesz)");
            SafeAddTranslation(hungarianTranslations, "ChangeBySizeOnly", "Csak méret (leggyorsabb, változást hagyhat ki)");
            SafeAddTranslation(hungarianTranslations, "ChangeDetectionHint", "Másoláshoz, tükrözéshez és áthelyezéshez. Az ellenőrzőösszeghez a számítógépen lévő minden fájlt be kell olvasni, és ahol a két helynek nincs közös ellenőrzőösszeg-fajtája, az rclone csak a méretet veti össze. A kétirányú szinkronizálás mindig a méretet és az időt veti össze.");
            SafeAddTranslation(hungarianTranslations, "ExcludeIfPresentLabel", "Kimaradnak azok a mappák, amelyekben van ilyen nevű fájl");
            SafeAddTranslation(hungarianTranslations, "ExcludeIfPresentHint", "Például .nosync: ha egy mappában van ilyen nevű fájl, a mappa mindenestül kimarad a másolásból, a tükrözésből, az áthelyezésből és az ellenőrzésből. Üresen hagyva kikapcsolt. A kétirányú szinkronizálás figyelmen kívül hagyja, mert az egyik oldalon megjelölt mappa a másikon törlődne.");
            SafeAddTranslation(hungarianTranslations, "ExcludeIfPresentInvalid", "A mappajelölő csak fájlnév lehet, például .nosync, perjel és helyettesítő karakter nélkül.");
            SafeAddTranslation(hungarianTranslations, "MultiThreadStreams", "Egyszerre küldött részek nagy fájlonként");
            SafeAddTranslation(hungarianTranslations, "MultiThreadStreamsHint", "A 256 MB-nál nagyobb fájlok ennyi részben, egyszerre mennek át, ami gyakran jóval gyorsabb. Kikapcsolva minden fájl egyben megy.");
            SafeAddTranslation(hungarianTranslations, "MultiThreadOff", "Ki");
            SafeAddTranslation(hungarianTranslations, "TpsLimitLabel", "Kérések korlátozása a tárhely-szolgáltató felé");
            SafeAddTranslation(hungarianTranslations, "TpsLimitHint", "Egyes szolgáltatók, köztük a Google Drive, elutasítják vagy lelassítják a túl gyakran kérő programot. A korlát elkerüli ezeket a hibákat, a sebesség rovására.");
            SafeAddTranslation(hungarianTranslations, "TpsPerSecond", "{0} másodpercenként");
            SafeAddTranslation(hungarianTranslations, "LowLevelRetries", "Próbálkozások sikertelen kérésenként");
            SafeAddTranslation(hungarianTranslations, "LowLevelRetriesHint", "Hányszor próbálkozik újra egy kéréssel, például egyetlen feltöltéssel, mielőtt a fájl sikertelennek számít.");
            SafeAddTranslation(hungarianTranslations, "IdleTimeout", "Elakadt átvitel feladása ennyi idő után");
            SafeAddTranslation(hungarianTranslations, "IdleTimeoutHint", "Ha ennyi ideig nem mozdul adat, az átvitel leáll, és újra próbálkozik.");
            SafeAddTranslation(hungarianTranslations, "IdleTimeoutNever", "Soha");
            SafeAddTranslation(hungarianTranslations, "SecondsShort", "{0} mp");
            SafeAddTranslation(hungarianTranslations, "ThemeSystemSetting", "Rendszerbeállítás használata");
            SafeAddTranslation(hungarianTranslations, "ThemeFollowsWindowsHint", "Rendszerbeállítással a DriveSync a Windowszal együtt vált világosra vagy sötétre. Kiemelőszínét minden témában a Windowsból veszi, és a címsorokon is mutatja, ha a Windows is (Gépház\u00A0>\u00A0Személyre\u00A0szabás\u00A0>\u00A0Színek).");
            SafeAddTranslation(hungarianTranslations, "TransferScheduleTooOld", "egy régebbi verzió készítette, amely túl keveset őrzött meg az áthelyezéshez. Hozza létre újra ezen a számítógépen.");
            SafeAddTranslation(hungarianTranslations, "ScheduledRunSkippedMetered", "ez a futás kimaradt: a kapcsolat forgalomkorlátos.");
            SafeAddTranslation(hungarianTranslations, "TaskResultSkippedMetered", "Kimaradt: forgalomkorlátos kapcsolat");
            SafeAddTranslation(hungarianTranslations, "ScheduledRunSkipped", "Ütemezett szinkronizálás kimaradt forgalomkorlátos kapcsolat miatt ({0})");
            SafeAddTranslation(hungarianTranslations, "ScheduleSpeedLimit", "Sebességkorlát");
            SafeAddTranslation(hungarianTranslations, "ScheduleSpeedAsApp", "A beállítások szerint");
            SafeAddTranslation(hungarianTranslations, "ScheduleSpeedUnlimited", "Nincs korlát");
            SafeAddTranslation(hungarianTranslations, "SkipOnMetered", "Ne fusson forgalomkorlátos kapcsolaton");
            SafeAddTranslation(hungarianTranslations, "SkipOnMeteredHint", "Például hotspotként használt telefon vagy mobilinternet. A futás kimarad, a következő újra próbálkozik.");
            SafeAddTranslation(hungarianTranslations, "VerifySizeOnlyQuestion", "{0} fájlnál csak a méret volt összevethető: a két hely nem tárol közös ellenőrzőösszeget, így egy azonos méretű, de megváltozott fájl is egyezőnek látszana.\n\nÖsszeveti a tartalmukat is? Ehhez minden fájl letöltődik mindkét helyről, ami sokáig tarthat.");
            SafeAddTranslation(hungarianTranslations, "VerifySizeOnlyNote", "({0} fájlnál csak a méret lett összevetve.)");
            SafeAddTranslation(hungarianTranslations, "VerifyDownloading", "Minden fájl tartalmának összevetése…");
            SafeAddTranslation(hungarianTranslations, "VerifyCouldNotCompare", "A két hely nem volt összevethető: {0}");
            SafeAddTranslation(hungarianTranslations, "JobWatching", "Változáskor szinkronizál");
            SafeAddTranslation(hungarianTranslations, "JobLastRun", "utoljára {0}");
            SafeAddTranslation(hungarianTranslations, "JobLastRunFailed", "sikertelen: {0}");
            SafeAddTranslation(hungarianTranslations, "JobWatchWrongMode", "Nincs figyelve: csak másoló és tükröző feladat figyelhető");
            SafeAddTranslation(hungarianTranslations, "JobWatchNotLocal", "Nincs figyelve: a forrás nem ezen a számítógépen lévő mappa");
            SafeAddTranslation(hungarianTranslations, "JobWatchFolderMissing", "Nincs figyelve: a forrásmappa nem található");
            SafeAddTranslation(hungarianTranslations, "JobWatchCopied", "A változások átmásolva: „{0}”.");
            SafeAddTranslation(hungarianTranslations, "JobWatchFailedUnknown", "a részletek a naplóban");
            SafeAddTranslation(hungarianTranslations, "JobWatchFailed", "A(z) „{0}” változásainak másolása nem sikerült: {1}");
            SafeAddTranslation(hungarianTranslations, "SaveJobTitle", "Mentés feladatként");
            SafeAddTranslation(hungarianTranslations, "SaveJobAction", "Mentés");
            SafeAddTranslation(hungarianTranslations, "SaveJobExplain", "A forrás, a cél és a mód ezen a néven megmarad, és egy kattintással újra futtatható.");
            SafeAddTranslation(hungarianTranslations, "JobSaved", "Mentve „{0}” feladatként.");
            SafeAddTranslation(hungarianTranslations, "JobLocationMissing", "A(z) „{0}” feladat a(z) {1} tárhelyet használja, ami már nincs a tárhelyei között.");
            SafeAddTranslation(hungarianTranslations, "JobLoaded", "„{0}” feladat kiválasztva.");
            SafeAddTranslation(hungarianTranslations, "JobsRunAllDone", "Minden feladat lefutott: {0} kész, {1} sikertelen, {2} nem futott.");
            SafeAddTranslation(hungarianTranslations, "JobsRunAllStopped", "Leállítva: {0} feladat kész, {1} sikertelen, {2} nem futott a megszakításig.");
            SafeAddTranslation(hungarianTranslations, "RenameJobTitle", "Feladat átnevezése");
            SafeAddTranslation(hungarianTranslations, "DeleteJobTitle", "Feladat törlése");
            SafeAddTranslation(hungarianTranslations, "DeleteJobQuestion", "Törli a(z) „{0}” feladatot? Csak a mentett feladat törlődik, a fájlok nem.");
            SafeAddTranslation(hungarianTranslations, "JobWatchWrongModeExplain", "Csak másoló és tükröző feladat szinkronizálhat a fájlok változásakor. A kétirányú feladatnak minden mentéskor mindkét oldalt össze kellene vetnie, az áthelyezés pedig minden fájlt elvinne, amint elmentették.");
            SafeAddTranslation(hungarianTranslations, "JobWatchNotLocalExplain", "Csak olyan feladat szinkronizálhat változáskor, amelynek forrása ezen a számítógépen lévő mappa: a Windows a saját meghajtóin jelzi a változásokat, a felhőben nem.");
            SafeAddTranslation(hungarianTranslations, "JobWatchExplain", "Amíg a DriveSync fut (az óra mellett is), a(z) „{0}” forrásában új és megváltozott fájlok kb. tíz másodperccel a változás után átmásolódnak.\n\nÍgy a célhelyen soha semmi nem törlődik. Tükrözésnél a törlések a feladat következő teljes futásakor kerülnek át.");
            SafeAddTranslation(hungarianTranslations, "OverdueTitle", "Lemaradtak a mentések");
            SafeAddTranslation(hungarianTranslations, "OverdueOne", "A(z) {0} ütemezés egy ideje nem fejezett be szinkronizálást: {1}");
            SafeAddTranslation(hungarianTranslations, "OverdueMany", "{0} ütemezés egy ideje nem fejezett be szinkronizálást, köztük: {1}: {2}");
            SafeAddTranslation(hungarianTranslations, "OverdueLastCompleted", "utoljára {0}, {1} napja.");
            SafeAddTranslation(hungarianTranslations, "OverdueNeverCompleted", "még egyszer sem fejeződött be.");
            SafeAddTranslation(hungarianTranslations, "OverdueOpenSchedules", "Ütemezések megnyitása");
            SafeAddTranslation(hungarianTranslations, "OverdueDismiss", "Elrejtés a DriveSync következő indításáig");
            SafeAddTranslation(hungarianTranslations, "SavedJobsTitle", "Mentett feladatok");
            SafeAddTranslation(hungarianTranslations, "RunAllJobs", "Mind futtatása");
            SafeAddTranslation(hungarianTranslations, "RunAllJobsHint", "Minden mentett feladatot lefuttat, egymás után");
            SafeAddTranslation(hungarianTranslations, "RunJobNow", "Futtatás most");
            SafeAddTranslation(hungarianTranslations, "JobActions", "Továbbiak");
            SafeAddTranslation(hungarianTranslations, "JobWatchMenu", "Szinkronizálás változáskor");
            SafeAddTranslation(hungarianTranslations, "RenameJobMenu", "Átnevezés…");
            SafeAddTranslation(hungarianTranslations, "DeleteJobMenu", "Törlés");
            SafeAddTranslation(hungarianTranslations, "SaveJobButton", "Mentés feladatként");
            SafeAddTranslation(hungarianTranslations, "SaveJobTooltip", "Ez a forrás, cél és mód egy néven megmarad, egy kattintással újra futtatható");
            SafeAddTranslation(hungarianTranslations, "ExplorerFolderWhileSyncing", "Egy mappa érkezett az Intézőből szinkronizálás közben; a befejezés után válassza ki újra.");
            SafeAddTranslation(hungarianTranslations, "ExplorerFolderMissing", "A(z) {0} mappa nem található.");
            SafeAddTranslation(hungarianTranslations, "ExplorerFolderChosen", "Forrásként kiválasztva: {0}");
            SafeAddTranslation(hungarianTranslations, "ExplorerFolderChooseTarget", "Forrásként kiválasztva: {0}. Most válassza ki, hová kerüljön.");
            SafeAddTranslation(hungarianTranslations, "ExplorerFolderUnsupported", "Innen csak a számítógép valamelyik meghajtóján lévő mappa szinkronizálható, egész meghajtó vagy hálózati mappa nem. Hálózati mappát a Tárhelyek alatt adhat hozzá.");
            SafeAddTranslation(hungarianTranslations, "ExplorerDriveLocationName", "Helyi lemez {0}");
            SafeAddTranslation(hungarianTranslations, "ExplorerAddDriveQuestion", "A(z) {0} még nincs egyik tárhelyén belül sem.\n\nHozzáadja a(z) {1}: meghajtót „{2}” nevű tárhelyként? Ezután a meghajtó bármely mappája szinkronizálható, ez is.");
            SafeAddTranslation(hungarianTranslations, "ExplorerAddDriveFailed", "A(z) {0} nem adható hozzá tárhelyként: {1}");
            SafeAddTranslation(hungarianTranslations, "ExplorerMenuLabel", "Szinkronizálás a DriveSync-kel");
            SafeAddTranslation(hungarianTranslations, "ReopenNeedsWinFsp", "A WinFsp már nincs telepítve, pedig egy tárhely mappaként megnyitásához szükséges.");
            SafeAddTranslation(hungarianTranslations, "ReopenFailedTitle", "Nem nyitható meg újra");
            SafeAddTranslation(hungarianTranslations, "ReopenFailed", "A(z) {0} nyitva volt a DriveSync legutóbbi bezárásakor, de nem nyitható meg újra: {1}. Nyissa meg újra a Tárhelyek alatt.");
            SafeAddTranslation(hungarianTranslations, "ImportConfigLocked", "Az rclone beállításait olyan jelszó védi, amely a DriveSyncnek nincs meg. Előbb oldja fel fent.");
            SafeAddTranslation(hungarianTranslations, "ImportNotOurFile", "Ez nem DriveSync áthelyezési fájl, vagy sérült.");
            SafeAddTranslation(hungarianTranslations, "ImportWrongPassword", "Ez a jelszó nem nyitja meg a fájlt.");
            SafeAddTranslation(hungarianTranslations, "ReopenLiveLocations", "A mappák és megosztások újranyitása a DriveSync indulásakor");
            SafeAddTranslation(hungarianTranslations, "ReopenLiveLocationsHint", "A DriveSync bezárásakor mappaként megnyitott vagy hálózaton megosztott tárhelyek újra megnyílnak, a megosztások ugyanazzal a címmel és jelszóval.");
            SafeAddTranslation(hungarianTranslations, "ExplorerMenuSetting", "„Szinkronizálás a DriveSync-kel” a mappák helyi menüjébe az Intézőben");
            SafeAddTranslation(hungarianTranslations, "ExplorerMenuHint", "Egy mappára jobb gombbal kattintva a DriveSync azzal mint forrással nyílik meg. Windows 11-en a „További lehetőségek” alatt található. A Windows minden alkalommal engedélyt kér, mert a DriveSync rendszergazdaként fut.");
            SafeAddTranslation(hungarianTranslations, "TransferTitle", "Áthelyezés másik számítógépre");
            SafeAddTranslation(hungarianTranslations, "TransferExplain", "A beállítások, a mentett feladatok, a tárhelyek a bejelentkezéseikkel és az ütemezések egy, az Ön által választott jelszóval védett fájlba kerülnek. Ezt importálja a másik számítógépen.");
            SafeAddTranslation(hungarianTranslations, "TransferExport", "Exportálás…");
            SafeAddTranslation(hungarianTranslations, "TransferImport", "Importálás…");
            SafeAddTranslation(hungarianTranslations, "TransferExportTitle", "Exportálás fájlba");
            SafeAddTranslation(hungarianTranslations, "TransferExportAction", "Tovább");
            SafeAddTranslation(hungarianTranslations, "TransferExportExplain", "A fájl birtokában ezzel a jelszóval bárki bejelentkezés nélkül elérheti az összes tárhelyet. Legalább 8 karakteres jelszót válasszon, és tartsa biztonságos helyen a fájlt.");
            SafeAddTranslation(hungarianTranslations, "TransferPasswordShort", "Legalább 8 karaktert használjon.");
            SafeAddTranslation(hungarianTranslations, "TransferFileFilter", "DriveSync áthelyezési fájl");
            SafeAddTranslation(hungarianTranslations, "TransferExporting", "Exportálás…");
            SafeAddTranslation(hungarianTranslations, "TransferExported", "Exportálva ide: {0}");
            SafeAddTranslation(hungarianTranslations, "TransferExportFailed", "Az exportálás nem sikerült: {0}");
            SafeAddTranslation(hungarianTranslations, "TransferImportTitle", "Importálás fájlból");
            SafeAddTranslation(hungarianTranslations, "TransferImportAction", "Megnyitás");
            SafeAddTranslation(hungarianTranslations, "TransferImportExplain", "A fájl exportálásakor választott jelszó.");
            SafeAddTranslation(hungarianTranslations, "TransferImportQuestion", "A számítógép DriveSync-beállításait a fájlban lévők váltják fel, a tárhelyek, mentett feladatok és ütemezések pedig hozzáadódnak. Az itt már használt nevű tárhelyek és ütemezések változatlanok maradnak.\n\nImportálja most?");
            SafeAddTranslation(hungarianTranslations, "TransferImporting", "Importálás…");
            SafeAddTranslation(hungarianTranslations, "TransferImported", "Importálva: {0} tárhely, {1} mentett feladat, {2} ütemezés és a beállítások.");
            SafeAddTranslation(hungarianTranslations, "TransferKeptExisting", "Már megvoltak, ezért változatlanok: {0}");
            SafeAddTranslation(hungarianTranslations, "TransferProblems", "Néhány dolog nem importálható:\n{0}");
            SafeAddTranslation(hungarianTranslations, "TransferImportFailed", "Az importálás nem sikerült: {0}");
            SafeAddTranslation(hungarianTranslations, "CopyFilesInUse", "Használatban lévő fájlok másolása");
            SafeAddTranslation(hungarianTranslations, "CopyFilesInUseHint", "A más programok által nyitva tartott fájlok (például az Outlook postafiókja) a meghajtó Windows-pillanatképéből másolódnak. Ezen a számítógépen lévő mappából induló másolásnál és tükrözésnél; minden futást néhány másodperccel lassít.");
            SafeAddTranslation(hungarianTranslations, "ConfirmReset", "Visszaállítja az összes beállítást az alapértékére? A tárhelyeit és az ütemezéseit ez nem érinti.");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordTitle", "Jelszó a tárhelybeállításokhoz");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordExplain", "Az rclone az összes tárhely bejelentkezési adatait egyetlen beállításfájlban tárolja. Jelszóval ez a fájl titkosítva van, így a másolata senki másnak nem használható. A DriveSync megjegyzi a jelszót az Ön Windows-fiókjához, így a szinkronizálások és ütemezések kérdés nélkül működnek tovább.");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordChecking", "Ellenőrzés...");
            SafeAddTranslation(hungarianTranslations, "ConfigNotProtected", "Nincs védve: a beállításfájl titkosítatlanul van tárolva.");
            SafeAddTranslation(hungarianTranslations, "ConfigProtected", "Jelszóval védve.");
            SafeAddTranslation(hungarianTranslations, "ConfigLocked", "Olyan jelszóval védett, amelyet a DriveSync nem ismer, így a tárhelyei addig nem használhatók, amíg meg nem adja.");
            SafeAddTranslation(hungarianTranslations, "ConfigProtectionUnknown", "Az rclone nem tudta megmondani, védettek-e a beállítások.");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordSet", "Jelszó megadása...");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordChange", "Jelszó módosítása...");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordRemove", "Jelszó eltávolítása");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordUnlock", "Jelszó megadása");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordSetTitle", "A tárhelybeállítások védelme");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordChangeTitle", "A jelszó módosítása");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordSave", "Védelem");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordSetExplain", "Válasszon olyan jelszót, amelyet nem felejt el. A DriveSync megőrzi Önnek; csak akkor lesz rá szüksége, ha a beállításokat a DriveSyncen kívül vagy másik számítógépen használja.");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordRemoveQuestion", "Eltávolítja a jelszót? A beállításfájl ezután ismét titkosítatlanul lesz tárolva.");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordRemoveFailed", "A jelszót nem sikerült eltávolítani: {0}");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordEmpty", "Adjon meg egy jelszót.");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordOneLine", "A jelszó nem tartalmazhat sortörést.");
            SafeAddTranslation(hungarianTranslations, "ConfigPasswordWrong", "Ez a jelszó nem nyitja meg a beállításokat. Próbálja újra.");
            SafeAddTranslation(hungarianTranslations, "ConfigFileNotFound", "Az rclone beállításfájlja nem található.");
            SafeAddTranslation(hungarianTranslations, "PasswordsDoNotMatch", "A két jelszó nem egyezik.");
            SafeAddTranslation(hungarianTranslations, "PasswordLabel", "Jelszó");
            SafeAddTranslation(hungarianTranslations, "PasswordConfirmLabel", "Ugyanaz a jelszó még egyszer");
            SafeAddTranslation(hungarianTranslations, "ConfigUnlockTitle", "A tárhelybeállítások zárolva vannak");
            SafeAddTranslation(hungarianTranslations, "ConfigUnlockExplain", "Az rclone beállításfájlját olyan jelszó védi, amelyet a DriveSync nem ismer. Adja meg a tárhelyei használatához; a DriveSync ezután megjegyzi az Ön Windows-fiókjához.");
            SafeAddTranslation(hungarianTranslations, "ConfigUnlockLater", "Most nem");
            SafeAddTranslation(hungarianTranslations, "StillUploadingQuestion", "A(z) {1} helyre mentett {0} fájl feltöltése még nem fejeződött be.\n\nMegvárja őket a leállítás előtt? A Nem választásával most leáll; a fájlok akkor töltődnek fel, amikor a(z) {1} legközelebb mappaként megnyílik vagy megosztásra kerül.");
            SafeAddTranslation(hungarianTranslations, "WaitingForUploads", "Várakozás a(z) {0} feltöltéseinek befejezésére...");
            SafeAddTranslation(hungarianTranslations, "ExitWithUploadsQuestion", "Megnyitott mappákba vagy megosztásokba mentett {0} fájl feltöltése még nem fejeződött be. Ha most kilép, ezek ezen a számítógépen maradnak, és akkor töltődnek fel, amikor legközelebb megnyitja vagy megosztja az adott tárhelyet.\n\nMégis kilép?");
            SafeAddTranslation(hungarianTranslations, "OpenAsFolderAction", "Megnyitás mappaként");
            SafeAddTranslation(hungarianTranslations, "ShowFolderAction", "A mappa megjelenítése");
            SafeAddTranslation(hungarianTranslations, "CloseFolderAction", "A mappa bezárása");
            SafeAddTranslation(hungarianTranslations, "ShareAction", "Megosztás a hálózaton...");
            SafeAddTranslation(hungarianTranslations, "SharingDetailsAction", "A megosztás adatai");
            SafeAddTranslation(hungarianTranslations, "StopSharingAction", "Megosztás leállítása");
            SafeAddTranslation(hungarianTranslations, "LiveOpenAt", "Megnyitva itt: {0}");
            SafeAddTranslation(hungarianTranslations, "LiveSharedAt", "Megosztva itt: {0}");
            SafeAddTranslation(hungarianTranslations, "WinFspNeeded", "A tárhely mappaként való megnyitásához a WinFsp nevű ingyenes összetevő szükséges, amellyel az rclone mappákat adhat a Windowshoz. Ez nincs telepítve.\n\nMegnyitja most a WinFsp letöltési oldalát? A telepítés után válassza újra a „Megnyitás mappaként” lehetőséget.");
            SafeAddTranslation(hungarianTranslations, "OpeningAsFolder", "A(z) {0} megnyitása mappaként...");
            SafeAddTranslation(hungarianTranslations, "OpenedAsFolder", "A(z) {0} megnyitva itt: {1}. A programok közvetlenül használhatják az ott lévő fájlokat; nyitva marad, amíg be nem zárja, vagy ki nem lép a DriveSyncből.");
            SafeAddTranslation(hungarianTranslations, "OpenAsFolderFailed", "A(z) {0} nem nyitható meg mappaként: {1}");
            SafeAddTranslation(hungarianTranslations, "FolderAlreadyHasFiles", "A(z) {0} mappa már létezik, és fájlok vannak benne, ezért oda nem nyitható meg semmi. Előbb helyezze át vagy nevezze át.");
            SafeAddTranslation(hungarianTranslations, "FolderClosed", "A(z) {0} már nincs megnyitva mappaként.");
            SafeAddTranslation(hungarianTranslations, "SharingStoppedFor", "A(z) {0} megosztása leállt.");
            SafeAddTranslation(hungarianTranslations, "LiveStartTimedOut", "Az rclone nem állt készen időben.");
            SafeAddTranslation(hungarianTranslations, "ShareTitle", "Megosztás a hálózaton");
            SafeAddTranslation(hungarianTranslations, "ShareHeading", "A(z) {0} megosztása a hálózaton");
            SafeAddTranslation(hungarianTranslations, "ShareLede", "Így az ugyanazon a hálózaton lévő számítógépek, telefonok és tévék is elérhetik ezeket a fájlokat, amíg a DriveSync fut.");
            SafeAddTranslation(hungarianTranslations, "ShareHttp", "Webböngészőben");
            SafeAddTranslation(hungarianTranslations, "ShareHttpHint", "Aki ismeri a címet és a jelszót, böngészhet a fájlok között, és letöltheti őket.");
            SafeAddTranslation(hungarianTranslations, "ShareWebDav", "Hálózati meghajtóként");
            SafeAddTranslation(hungarianTranslations, "ShareWebDavHint", "A Windows, a macOS és sok telefonos alkalmazás meghajtóként nyitja meg, mintha a fájlok azon az eszközön lennének.");
            SafeAddTranslation(hungarianTranslations, "ShareDlna", "Tévékre és médialejátszókra");
            SafeAddTranslation(hungarianTranslations, "ShareDlnaHint", "A fényképek, zenék és videók maguktól megjelennek az okostévéken és lejátszókon. A hálózaton bárki megnézheti őket; módosítani semmit nem lehet.");
            SafeAddTranslation(hungarianTranslations, "ShareReadOnly", "Mások csak megnézhetik és letölthetik a fájlokat, nem módosíthatják vagy törölhetik");
            SafeAddTranslation(hungarianTranslations, "ShareOnAddress", "Hálózati cím:");
            SafeAddTranslation(hungarianTranslations, "ShareStart", "Megosztás indítása");
            SafeAddTranslation(hungarianTranslations, "ShareStop", "Megosztás leállítása");
            SafeAddTranslation(hungarianTranslations, "ShareCopy", "Másolás");
            SafeAddTranslation(hungarianTranslations, "ShareAddress", "Cím");
            SafeAddTranslation(hungarianTranslations, "ShareUser", "Felhasználónév");
            SafeAddTranslation(hungarianTranslations, "SharePassword", "Jelszó");
            SafeAddTranslation(hungarianTranslations, "ShareStarting", "Indítás...");
            SafeAddTranslation(hungarianTranslations, "ShareRunning", "Megosztva. A megosztás addig marad, amíg le nem állítja, vagy ki nem lép a DriveSyncből.");
            SafeAddTranslation(hungarianTranslations, "ShareStopped", "A megosztás leállt.");
            SafeAddTranslation(hungarianTranslations, "ShareFailed", "A megosztás nem indult el: {0}");
            SafeAddTranslation(hungarianTranslations, "ShareCopied", "Másolva.");
            SafeAddTranslation(hungarianTranslations, "ShareNoNetwork", "Ez a számítógép nem csatlakozik otthoni vagy irodai hálózathoz, ezért nincs hol megosztani.");
            SafeAddTranslation(hungarianTranslations, "ShareConnectHttp", "Nyissa meg a címet a másik eszköz böngészőjében, és jelentkezzen be a felhasználónévvel és a jelszóval.");
            SafeAddTranslation(hungarianTranslations, "ShareConnectWebDav", "Windowson a Fájlkezelőben válassza a „Hálózati meghajtó csatlakoztatása” lehetőséget, és adja meg a címet; Macen az Ugrás › Csatlakozás szerverhez menüt használja. Jelentkezzen be a felhasználónévvel és a jelszóval.");
            SafeAddTranslation(hungarianTranslations, "ShareConnectDlna", "Keresse a „DriveSync” nevet a tévé vagy lejátszó média- vagy forráslistájában.");
            SafeAddTranslation(hungarianTranslations, "ShareIsReadOnly", "Onnan semmit nem lehet módosítani vagy törölni.");
            SafeAddTranslation(hungarianTranslations, "ShareIsWritable", "Onnan is lehet fájlokat módosítani és törölni.");
            SafeAddTranslation(hungarianTranslations, "ShareTrustNote", "Csak megbízható hálózaton osszon meg. A Windows megkérdezheti, fogadhat-e kapcsolatokat az rclone; magánhálózaton engedélyezze.");
            SafeAddTranslation(hungarianTranslations, "PromptCannotBeEmpty", "Ez nem maradhat üres.");
            SafeAddTranslation(hungarianTranslations, "WebLinkAction", "Webes hivatkozásról");
            SafeAddTranslation(hungarianTranslations, "WebLinkTitle", "Letöltés webes hivatkozásról");
            SafeAddTranslation(hungarianTranslations, "WebLinkAccept", "Letöltés");
            SafeAddTranslation(hungarianTranslations, "WebLinkExplanation", "Illessze be egy webes fájl címét. A fájl közvetlenül ide kerül: „{0}”.");
            SafeAddTranslation(hungarianTranslations, "WebLinkInvalid", "Ez nem webcím. http:// vagy https:// kezdetűnek kell lennie.");
            SafeAddTranslation(hungarianTranslations, "WebLinkNeedsName", "A cím nem árulja el a fájl nevét. Adjon neki nevet, amelyen a program mentheti.");
            SafeAddTranslation(hungarianTranslations, "WebLinkNameTitle", "A letöltött fájl neve");
            SafeAddTranslation(hungarianTranslations, "WebLinkNameTaken", "Itt már van „{0}” nevű fájl, ezért a program semmit nem írt felül. Adjon más nevet a letöltésnek.");
            SafeAddTranslation(hungarianTranslations, "WebLinkSaved", "Mentve a webről: „{0}”.");
            SafeAddTranslation(hungarianTranslations, "WebLinkDownloading", "Letöltés a webről...");
            SafeAddTranslation(hungarianTranslations, "WebLinkFailed", "A letöltés nem sikerült: {0}");
            SafeAddTranslation(hungarianTranslations, "LinkNoExpiry", "Lejárat nélküli hivatkozás");
            SafeAddTranslation(hungarianTranslations, "LinkExpires1Day", "1 napig érvényes hivatkozás");
            SafeAddTranslation(hungarianTranslations, "LinkExpires7Days", "7 napig érvényes hivatkozás");
            SafeAddTranslation(hungarianTranslations, "LinkExpires30Days", "30 napig érvényes hivatkozás");
            SafeAddTranslation(hungarianTranslations, "Duration1Day", "1 nap");
            SafeAddTranslation(hungarianTranslations, "Duration7Days", "7 nap");
            SafeAddTranslation(hungarianTranslations, "Duration30Days", "30 nap");
            SafeAddTranslation(hungarianTranslations, "BrowserLinkCopiedExpiring", "A hivatkozás a vágólapra került. {0} után lejár, ha a szolgáltató támogatja az időkorlátot; ha nem, a hivatkozás nem jár le.");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryButton", "Törölt és korábbi változatok");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryTitle", "Törölt fájlok és korábbi változatok");
            SafeAddTranslation(hungarianTranslations, "ProviderTrashLede", "A(z) „{0}” mappából és almappáiból törölt fájlok, amelyek még a szolgáltató kukájában vannak. A visszaállítás egy másolatot tesz vissza a fájl helyére; ha ott most más fájl viseli a nevét, a másolat saját nevet kap.");
            SafeAddTranslation(hungarianTranslations, "ProviderVersionsLede", "A(z) „{0}” mappa és almappái fájljainak korábbi változatai, ahogy a tárhely megőrzi őket. Egy változat visszaállításával az lesz az aktuális; a korábbi aktuális változat korábbi változatként megmarad.");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryReading", "Annak lekérdezése, mit őriz még a(z) {0}...");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryEmpty", "A(z) {0} nem őriz innen törölt vagy lecserélt fájlt.");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryCount", "{0} elem");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryFailed", "A(z) {0} nem kérdezhető le: {1}");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryRestore", "Visszaállítás");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryReload", "Újraolvasás");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryRestoring", "Visszaállítás: {0}...");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryRestored", "{0} elem visszaállítva.");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryRestoreFailed", "{0} visszaállítva, {1} nem sikerült: {2}");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryOneVersionEach", "Fájlonként egy változatot válasszon: közülük csak egy lehet az aktuális.");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryChooseFirst", "Előbb válassza ki, mit szeretne visszaállítani.");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryVersionOf", "Változat ekkorról: {0}");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryChanged", "Utoljára módosítva: {0}");
            SafeAddTranslation(hungarianTranslations, "ProviderHistoryRestoredTo", "Visszaállítva ide: {0}");
            SafeAddTranslation(hungarianTranslations, "RestoredSuffix", "visszaállítva");
            SafeAddTranslation(hungarianTranslations, "TwoWaySettingsTitle", "Kétirányú szinkronizálás");
            SafeAddTranslation(hungarianTranslations, "TwoWayConflictQuestion", "Ha egy fájl mindkét oldalon módosult");
            SafeAddTranslation(hungarianTranslations, "ConflictRuleAsk", "Mindkettő megmarad, és rákérdez");
            SafeAddTranslation(hungarianTranslations, "ConflictRuleNewer", "Az újabb marad meg");
            SafeAddTranslation(hungarianTranslations, "ConflictRuleSource", "A forrás változata marad meg");
            SafeAddTranslation(hungarianTranslations, "ConflictRuleDestination", "A cél változata marad meg");
            SafeAddTranslation(hungarianTranslations, "ConflictKeepLoser", "A másik változat másolatként megmarad");
            SafeAddTranslation(hungarianTranslations, "ConflictKeepLoserHint", "A megtartott fájl mellett marad, név.conflict1 néven. Ha kiveszi a pipát, a program törli. Ha a kettő pontosan ugyanakkor módosult, nincs nyertes: mindkettő megmarad, és a program rákérdez.");
            SafeAddTranslation(hungarianTranslations, "OnlyChangedWithin", "Csak az ekkor módosult fájlok:");
            SafeAddTranslation(hungarianTranslations, "AgeAnyTime", "Bármikor");
            SafeAddTranslation(hungarianTranslations, "AgeLastDay", "Az utolsó nap");
            SafeAddTranslation(hungarianTranslations, "AgeLast7Days", "Az utolsó 7 nap");
            SafeAddTranslation(hungarianTranslations, "AgeLast30Days", "Az utolsó 30 nap");
            SafeAddTranslation(hungarianTranslations, "AgeLast90Days", "Az utolsó 90 nap");
            SafeAddTranslation(hungarianTranslations, "AgeLastYear", "Az utolsó év");
            SafeAddTranslation(hungarianTranslations, "SkipChangedWithin", "Kihagyja az ennyi ideje módosult fájlokat:");
            SafeAddTranslation(hungarianTranslations, "AgeNoWait", "Semmit nem hagy ki");
            SafeAddTranslation(hungarianTranslations, "Age15Minutes", "15 perc");
            SafeAddTranslation(hungarianTranslations, "Age1Hour", "1 óra");
            SafeAddTranslation(hungarianTranslations, "Age1Day", "1 nap");
            SafeAddTranslation(hungarianTranslations, "AgeLimitsHint", "Az így kihagyott fájlt a program nem másolja, a célhelyen sem törli, és az ellenőrzés sem veszi figyelembe. A legfrissebb fájlok kihagyásával a még íródó fájl nem kerül át félkészen. A kétirányú szinkronizálás mindig minden fájlt figyelembe vesz.");
            SafeAddTranslation(hungarianTranslations, "RcloneDownloadFailed", "Az rclone letöltése nem sikerült. Kérjük, ellenőrizze az internetkapcsolatot, és próbálja újra.");
            SafeAddTranslation(hungarianTranslations, "RcloneDownloadFailedRetried", "Az rclone letöltése több próbálkozás után sem sikerült. Kérjük, ellenőrizze az internetkapcsolatot, és próbálja újra.");
            SafeAddTranslation(hungarianTranslations, "StartupFailed", "A DriveSync nem tudott elindulni: {0}\n\nA program most bezárul.");
            SafeAddTranslation(hungarianTranslations, "MoreStorageKinds", "— Minden más, amit az rclone támogat —");
            SafeAddTranslation(hungarianTranslations, "ReadingStorageKind", "A(z) {0} beállításainak beolvasása...");
            SafeAddTranslation(hungarianTranslations, "StorageKindUnknown", "Az rclone nem ír le ilyen típust: {0}, ezért nem jeleníthető meg hozzá űrlap.");
            SafeAddTranslation(hungarianTranslations, "SignInWithBrowser", "Bejelentkezés böngészőben");
            SafeAddTranslation(hungarianTranslations, "SignInWithBrowserHint", "Ez a szolgáltató általában böngészőablakban kér bejelentkezést. Vegye ki a pipát, ha helyette lentebb felhasználónevet és jelszót kér.");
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
            SafeAddTranslation(hungarianTranslations, "NeverOverwriteNewerHint", "Ha a célhelyen lévő példány később változott, érintetlen marad. Másoláshoz, tükrözéshez és áthelyezéshez.");
            SafeAddTranslation(hungarianTranslations, "KeepReplacedFiles", "A lecserélt fájlok megőrzése törlés helyett");
            SafeAddTranslation(hungarianTranslations, "KeepReplacedFilesHint", "Amit egy szinkronizálás felülírna vagy törölne, bármely módban, egy dátummal ellátott „DriveSync replaced files” mappába kerül a tárhely legfelső szintjén, így visszaállítható. A kétirányú szinkronizálás mindkét oldalon megőrzi őket.");
            SafeAddTranslation(hungarianTranslations, "MaxDeleteLimit", "Álljon le, ha ennél több fájlt törölne");
            SafeAddTranslation(hungarianTranslations, "MaxDeleteLimitHint", "Csak tükrözéskor; 0 esetén nincs korlát. Ez akadályozza meg, hogy a tükrözés kiürítse a célhelyet, ha a forrás nem olvasható rendesen. A kétirányú szinkronizálásnak az rclone saját védelme van: leáll, ha a fájlok több mint fele törlődne.");
            SafeAddTranslation(hungarianTranslations, "TrackRenames", "Ne töltse fel újra azt a fájlt, amelyet csak átneveztek vagy áthelyeztek");
            SafeAddTranslation(hungarianTranslations, "TrackRenamesHint", "A fájl a túloldalon áthelyeződik, ami jóval gyorsabb, mint újra elküldeni. Tükrözéskor, olyan helyek között, amelyeknek van közös ellenőrzőösszeg-fajtája.");
            SafeAddTranslation(hungarianTranslations, "ModifyWindow", "Megengedett eltérés a fájlok ideje között, másodpercben");
            SafeAddTranslation(hungarianTranslations, "ModifyWindowHint", "A hálózati meghajtók gyakran egy-két másodperc eltéréssel rögzítik az időt, így a változatlan fájlok is változottnak tűnnek. 0 esetén pontos az összevetés. Kétirányú szinkronizálásra is érvényes.");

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
            SafeAddTranslation(hungarianTranslations, "RetryCountTooltip", "Ha egy futás hibákkal ér véget, újra lefut, összesen legfeljebb ennyiszer. 1 esetén egyszer fut.");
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
            SafeAddTranslation(hungarianTranslations, "LoggingAndErrorReporting", "Naplózás és hibajelentés");
            SafeAddTranslation(hungarianTranslations, "EnableErrorReporting", "Hibajelentés engedélyezése");
            SafeAddTranslation(hungarianTranslations, "LogVerbosity", "Naplózás részletessége");
            SafeAddTranslation(hungarianTranslations, "MaxLogSize", "Legnagyobb naplóméret (MB)");
            SafeAddTranslation(hungarianTranslations, "MaxLogFiles", "Naplófájlok legnagyobb száma");
            SafeAddTranslation(hungarianTranslations, "EnableDetailedLogging", "Részletes naplózás engedélyezése");
            SafeAddTranslation(hungarianTranslations, "BackupAndRecovery", "Biztonsági mentés és Helyreállítás");
            SafeAddTranslation(hungarianTranslations, "KeepBackupHistory", "Biztonsági mentési előzmények megőrzése");
            SafeAddTranslation(hungarianTranslations, "MaxBackupVersions", "Megőrzött verziók legnagyobb száma");
            SafeAddTranslation(hungarianTranslations, "BackupRetention", "Biztonsági mentés megőrzése (Nap)");
            SafeAddTranslation(hungarianTranslations, "CompressBackups", "Biztonsági mentések tömörítése");
            SafeAddTranslation(hungarianTranslations, "CompressionLevel", "Tömörítés szintje");

            // SecuritySettingsPanel
            SafeAddTranslation(hungarianTranslations, "Authentication", "Hitelesítés");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordOnStartup", "Jelszó szükséges indításkor");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordForSettings", "Jelszó szükséges a beállításokhoz");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordForManualSync", "Jelszó szükséges a manuális szinkronizáláshoz");
            SafeAddTranslation(hungarianTranslations, "ApplicationPassword", "Alkalmazásjelszó");
            SafeAddTranslation(hungarianTranslations, "PasswordResetNote", "Megjegyzés: Ha elfelejti a jelszót, újra kell telepítenie az alkalmazást.");

            // SyncSettingsPanel
            SafeAddTranslation(hungarianTranslations, "FileFiltering", "Fájlszűrés");
            SafeAddTranslation(hungarianTranslations, "ExcludedPaths", "Kizárt útvonalak (vesszővel elválasztva)");
            SafeAddTranslation(hungarianTranslations, "AllowedPaths", "Engedélyezett útvonalak (vesszővel elválasztva)");

            SafeAddTranslation(hungarianTranslations, "AppearanceHeader", "Megjelenés");
            SafeAddTranslation(hungarianTranslations, "ThemeMode", "Téma");
            SafeAddTranslation(hungarianTranslations, "FontSettings", "Betűtípus");
            SafeAddTranslation(hungarianTranslations, "Language", "Nyelv");
            SafeAddTranslation(hungarianTranslations, "English", "English");
            SafeAddTranslation(hungarianTranslations, "Hungarian", "Magyar");

            SafeAddTranslation(hungarianTranslations, "RcloneConfiguration", "Rclone-beállítások");
            SafeAddTranslation(hungarianTranslations, "RcloneExecutablePath", "Az rclone program helye");
            SafeAddTranslation(hungarianTranslations, "BrowseRclone", "Tallózás...");
            SafeAddTranslation(hungarianTranslations, "DefaultSyncMode", "Alapértelmezett mód");
            SafeAddTranslation(hungarianTranslations, "StartupBehavior", "Indítási viselkedés");
            SafeAddTranslation(hungarianTranslations, "LaunchAtStartup", "Indítás a Windowsba való bejelentkezéskor");
            SafeAddTranslation(hungarianTranslations, "MinimizeToTray", "Bezáráskor az óra mellett marad");
            SafeAddTranslation(hungarianTranslations, "RestartRequired", "Újraindítás szükséges");

            SafeAddTranslation(hungarianTranslations, "PanelGeneral", "Általános");
            SafeAddTranslation(hungarianTranslations, "PanelInterface", "Felület");
            SafeAddTranslation(hungarianTranslations, "PanelSecurity", "Biztonság");
            SafeAddTranslation(hungarianTranslations, "PanelSync", "Szinkronizáció");
            SafeAddTranslation(hungarianTranslations, "PanelPerformance", "Teljesítmény");
            SafeAddTranslation(hungarianTranslations, "PanelAdvanced", "Speciális");

            SafeAddTranslation(hungarianTranslations, "ApplicationSettings", "Beállítások");
            SafeAddTranslation(hungarianTranslations, "Reset", "Visszaállítás");
            SafeAddTranslation(hungarianTranslations, "Cancel", "Mégse");
            SafeAddTranslation(hungarianTranslations, "SaveSettings", "Beállítások mentése");

            SafeAddTranslation(hungarianTranslations, "FileEncryption", "Fájltitkosítás");
            SafeAddTranslation(hungarianTranslations, "EnableFileEncryption", "Fájltitkosítás engedélyezése");
            SafeAddTranslation(hungarianTranslations, "EncryptionKey", "Titkosítási kulcs");
            SafeAddTranslation(hungarianTranslations, "GenerateKey", "Kulcs létrehozása");
            SafeAddTranslation(hungarianTranslations, "Authentication", "Hitelesítés");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordOnStartup", "Jelszó szükséges indításkor");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordForSettings", "Jelszó szükséges a beállításokhoz");
            SafeAddTranslation(hungarianTranslations, "RequirePasswordForManualSync", "Jelszó szükséges manuális szinkronizáláshoz");
            SafeAddTranslation(hungarianTranslations, "ApplicationPassword", "Alkalmazásjelszó");
            SafeAddTranslation(hungarianTranslations, "ResetPassword", "Jelszó visszaállítása");
            SafeAddTranslation(hungarianTranslations, "PasswordResetNote", "Megjegyzés: Ha elfelejti a jelszót, újra kell telepítenie az alkalmazást.");

            SafeAddTranslation(hungarianTranslations, "SyncBehavior", "Szinkronizálás működése");
            SafeAddTranslation(hungarianTranslations, "EnableAutomaticSync", "Automatikus szinkronizálás engedélyezése");
            SafeAddTranslation(hungarianTranslations, "SyncInterval", "Szinkronizálás gyakorisága (óra)");
            SafeAddTranslation(hungarianTranslations, "SyncOnStartup", "Szinkronizálás indításkor");
            SafeAddTranslation(hungarianTranslations, "SyncOnShutdown", "Szinkronizálás leállításkor");

            SafeAddTranslation(hungarianTranslations, "FileFiltering", "Fájlszűrés");
            SafeAddTranslation(hungarianTranslations, "ExcludedPaths", "Kizárt útvonalak (vesszővel elválasztva)");
            SafeAddTranslation(hungarianTranslations, "IncludedPaths", "Tartalmazott Útvonalak (vesszővel elválasztva)");
            SafeAddTranslation(hungarianTranslations, "VerifyTransfers", "Átvitelek ellenőrzése");
            SafeAddTranslation(hungarianTranslations, "PreserveFileTimes", "Fájlidőbélyegek megőrzése");
            SafeAddTranslation(hungarianTranslations, "PreserveFilePermissions", "Fájljogosultságok megőrzése");

            SafeAddTranslation(hungarianTranslations, "BandwidthThrottling", "Sávszélesség-korlátozás");
            SafeAddTranslation(hungarianTranslations, "UploadLimit", "Feltöltési korlát");
            SafeAddTranslation(hungarianTranslations, "DownloadLimit", "Letöltési korlát");

            SafeAddTranslation(hungarianTranslations, "TransferSettings", "Átviteli beállítások");
            SafeAddTranslation(hungarianTranslations, "MaxParallelTransfers", "Párhuzamos átvitelek legnagyobb száma");
            SafeAddTranslation(hungarianTranslations, "EnableDirectoryCaching", "Mappa-gyorsítótár engedélyezése");
            SafeAddTranslation(hungarianTranslations, "CacheExpiration", "Gyorsítótár lejárata (óra)");

            SafeAddTranslation(hungarianTranslations, "TransferSettings", "Átviteli beállítások");
            SafeAddTranslation(hungarianTranslations, "MaxParallelTransfers", "Párhuzamos átvitelek legnagyobb száma");
            SafeAddTranslation(hungarianTranslations, "ParallelTransfers", "Párhuzamos átvitelek");
            SafeAddTranslation(hungarianTranslations, "CheckWorkers", "Ellenőrző szálak");
            SafeAddTranslation(hungarianTranslations, "BufferSize", "Pufferméret (MiB)");
            SafeAddTranslation(hungarianTranslations, "UseMemoryMapping", "Memórialeképezés használata");
            SafeAddTranslation(hungarianTranslations, "BandwidthLimitMiBs", "Sávszélesség-korlát (MiB/s, 0 = korlátlan)");
            SafeAddTranslation(hungarianTranslations, "CutoffMode", "Megszakítási mód");
            SafeAddTranslation(hungarianTranslations, "ErrorHandling", "Hibaellenőrzés");
            SafeAddTranslation(hungarianTranslations, "RetryCount", "Újrapróbálkozások száma");
            SafeAddTranslation(hungarianTranslations, "ConnectionTimeout", "Kapcsolat időtúllépése (másodperc)");
            SafeAddTranslation(hungarianTranslations, "AdvancedTransferOptions", "Speciális átviteli beállítások");
            SafeAddTranslation(hungarianTranslations, "DisableDirectoryTraversal", "Mappabejárás kikapcsolása (--no-traverse)");
            SafeAddTranslation(hungarianTranslations, "PerformanceWarning", "Ezek a beállítások jelentősen befolyásolhatják a teljesítményt. Óvatosan módosítsa.");
            SafeAddTranslation(hungarianTranslations, "TransferSecurity", "Átviteli biztonság");
            SafeAddTranslation(hungarianTranslations, "VerifyChecksumFlag", "Ellenőrzőösszeg ellenőrzése (--checksum)");
            SafeAddTranslation(hungarianTranslations, "CompareModTimeFlag", "Módosítási idő összehasonlítása (--ignore-times)");
            SafeAddTranslation(hungarianTranslations, "VerifyTransfersFlag", "Átvitelek Ellenőrzése (--size-only)");
            SafeAddTranslation(hungarianTranslations, "SecurityPerformanceNote", "Ezek a beállítások befolyásolják a szinkronizálás teljesítményét. Csak szükség esetén engedélyezze az ellenőrzési opciókat.");

            SafeAddTranslation(hungarianTranslations, "FastListFlag", "Gyors Lista (--fast-list)");
            SafeAddTranslation(hungarianTranslations, "FastListTooltip", "Rekurzív lista használata, ha elérhető. Több memóriát használ, de kevesebb tranzakciót.");
            SafeAddTranslation(hungarianTranslations, "UseServerModTimeFlag", "Szerveroldali módosítási idő (--use-server-modtime)");
            SafeAddTranslation(hungarianTranslations, "UseServerModTimeTooltip", "Szerver módosítási idő használata objektum metaadat helyett");
            SafeAddTranslation(hungarianTranslations, "CheckAccessFlag", "Hozzáférés Ellenőrzése (--check-access)");
            SafeAddTranslation(hungarianTranslations, "CheckAccessTooltip", "Forrás és cél megfelelő hozzáférési jogosultságainak ellenőrzése");
            SafeAddTranslation(hungarianTranslations, "CreateEmptyDirsFlag", "Üres forrásmappák létrehozása (--create-empty-src-dirs)");
            SafeAddTranslation(hungarianTranslations, "CreateEmptyDirsTooltip", "Az üres mappák is létrejönnek a célhelyen. Másoláshoz, tükrözéshez és áthelyezéshez.");

            SafeAddTranslation(hungarianTranslations, "VerifyChecksumTooltip", "Ellenőrzőösszeg és méret alapján kihagy, nem módosítási idő és méret alapján");
            SafeAddTranslation(hungarianTranslations, "CompareModTimeTooltip", "Módosítási idők összehasonlítása a fájlváltozásokhoz");
            SafeAddTranslation(hungarianTranslations, "VerifyTransfersTooltip", "Csak méret alapján hagy ki, nem módosítási idő alapján");

            SafeAddTranslation(hungarianTranslations, "Authentication", "Hitelesítés");
            SafeAddTranslation(hungarianTranslations, "TransferSecurity", "Átviteli biztonság");
            SafeAddTranslation(hungarianTranslations, "SecurityPerformanceNote", "Ezek a beállítások befolyásolják a szinkronizálás teljesítményét. Az ellenőrzési opciókat csak szükség esetén engedélyezze.");

            SafeAddTranslation(hungarianTranslations, "DeleteEmptySourceDirsFlag", "Áthelyezés után a forrásban kiürült mappák törlése (--delete-empty-src-dirs)");
            SafeAddTranslation(hungarianTranslations, "DeleteEmptySourceDirsTooltip", "Csak áthelyezéskor: a többi mód soha nem töröl a forrásból.");
            SafeAddTranslation(hungarianTranslations, "IgnoreExistingFlag", "Meglévők kihagyása (--ignore-existing)");
            SafeAddTranslation(hungarianTranslations, "IgnoreExistingTooltip", "A célhelyen már meglévő fájl sosem íródik felül, akkor sem, ha a forrásban megváltozott. Másoláshoz, tükrözéshez és áthelyezéshez.");
            SafeAddTranslation(hungarianTranslations, "CompareSizeOnlyFlag", "Csak a méret összehasonlítása (--size-only)");
            SafeAddTranslation(hungarianTranslations, "CompareSizeOnlyTooltip", "Kihagyás csak méret alapján, nem módosítási idő alapján");
            SafeAddTranslation(hungarianTranslations, "PreservePermissionsFlag", "Jogosultságok megőrzése (--perms)");
            SafeAddTranslation(hungarianTranslations, "PreservePermissionsTooltip", "Fájl jogosultságok megőrzése, ha lehetséges");
            SafeAddTranslation(hungarianTranslations, "PreserveTimestampsFlag", "Időbélyegek megőrzése (--times)");
            SafeAddTranslation(hungarianTranslations, "PreserveTimestampsTooltip", "Fájl módosítási idők megőrzése");
            SafeAddTranslation(hungarianTranslations, "ExcludedPathsTooltip", "Vesszővel elválasztott lista a kizárandó útvonalakról (pl., *.tmp, cache/*)");
            SafeAddTranslation(hungarianTranslations, "AllowedPathsTooltip", "Vesszővel elválasztott lista az engedélyezett útvonalakról (pl., *.jpg, docs/*)");
            SafeAddTranslation(hungarianTranslations, "FilterSyntaxNote", "A minták az rclone szűrőszabályait követik, például *.tmp, Cache/** vagy Fotók/2019/**");

            SafeAddTranslation(hungarianTranslations, "ParallelTransfersTooltip", "Párhuzamosan futó fájlátvitelek száma");
            SafeAddTranslation(hungarianTranslations, "CheckWorkersTooltip", "Ellenőrző folyamatok száma");
            SafeAddTranslation(hungarianTranslations, "BufferSizeTooltip", "Pufferméret a fájlmásoláshoz");
            SafeAddTranslation(hungarianTranslations, "UseMemoryMappingTooltip", "Memória leképezés használata olvasáshoz, ha lehetséges");
            SafeAddTranslation(hungarianTranslations, "BandwidthLimitTooltip", "Sávszélesség korlát MiB/s-ban (0 = korlátlan)");
            SafeAddTranslation(hungarianTranslations, "CutoffModeTooltip", "Sávszélesség korlát kezelési módja");
            SafeAddTranslation(hungarianTranslations, "CutoffModeHard", "Szigorú");
            SafeAddTranslation(hungarianTranslations, "CutoffModeSoft", "Rugalmas");
            SafeAddTranslation(hungarianTranslations, "BandwidthControl", "Sávszélesség-vezérlés");
            SafeAddTranslation(hungarianTranslations, "ParallelTransfers", "Párhuzamos átvitelek");
            SafeAddTranslation(hungarianTranslations, "CheckWorkers", "Ellenőrző szálak");
            SafeAddTranslation(hungarianTranslations, "BufferSize", "Pufferméret (MiB)");
            SafeAddTranslation(hungarianTranslations, "UseMemoryMapping", "Memórialeképezés használata");
            SafeAddTranslation(hungarianTranslations, "BandwidthLimitMiBs", "Sávszélesség-korlát (MiB/s, 0 = korlátlan)");

            // Advanced options section
            SafeAddTranslation(hungarianTranslations, "ErrorHandling", "Hibakezelés");
            SafeAddTranslation(hungarianTranslations, "RetryCount", "Újrapróbálkozások száma");
            SafeAddTranslation(hungarianTranslations, "ConnectionTimeout", "Kapcsolat időtúllépése (másodperc)");
            SafeAddTranslation(hungarianTranslations, "AdvancedTransferOptions", "Speciális átviteli beállítások");
            SafeAddTranslation(hungarianTranslations, "UseFastList", "Gyors listázás használata");
            SafeAddTranslation(hungarianTranslations, "DisableDirectoryTraversal", "Mappabejárás kikapcsolása (--no-traverse)");
            SafeAddTranslation(hungarianTranslations, "PerformanceWarning", "Ezek a beállítások jelentősen befolyásolhatják a teljesítményt. Óvatosan módosítsa.");

            SafeAddTranslation(hungarianTranslations, "LanguageNoteRestart", "A szövegek nagy része mentéskor azonnal átvált; néhány, már kiírt üzenet csak a DriveSync újraindítása után.");

            // In AddHungarianTranslations method
            SafeAddTranslation(hungarianTranslations, "DisableDirectoryTraversalTooltip", "Gyorsítja néhány fájl másolását vagy áthelyezését egy nagyon sok fájlt tartalmazó helyre, mert a célhelyet nem listázza. A tükrözés mindig listáz.");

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