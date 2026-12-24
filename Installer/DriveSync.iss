; DriveSync installer.
;
; Built by build-installer.ps1 beside this file, which publishes the application into a new folder
; under ..\publish and passes that folder and the version from the project: the WinUI app, or with
; -App Wpf the WPF one. Both are DriveSync.exe, so either installs over the other. Compile it by
; hand only with /DBuildPath set to such a folder.

#define MyAppName "DriveSync"
#ifndef MyAppVersion
  #define MyAppVersion "3.0.0"
#endif
#define MyAppPublisher "Juhász Bálint József"
#define MyAppURL "https://github.com/JuhaszBalint2/DriveSync"
#define MyAppExeName "DriveSync.exe"
#ifndef BuildPath
  #error Pass /DBuildPath=<the folder DriveSync was published into>, or use build-installer.ps1.
#endif
#ifndef OutputDirPath
  #define OutputDirPath "..\release"
#endif

[Setup]
; Identifies DriveSync to Windows across versions; never change it, or a new version installs
; beside the old one instead of over it.
AppId={{36432DB8-7FCE-4071-8ABB-C3016B6615CC}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
VersionInfoVersion={#MyAppVersion}
DefaultDirName={autopf}\{#MyAppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
; The application is published for 64-bit Windows 10 1809 and later, as it is built; the WinUI
; app's look is Windows 11's, and on Windows 10 it works with Windows 10's materials instead.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
; Installed for the whole computer, in Program Files, where only an administrator can change it.
; DriveSync itself runs with the rights of whoever uses it.
PrivilegesRequired=admin
OutputDir={#OutputDirPath}
OutputBaseFilename=DriveSync Setup {#MyAppVersion}
SetupIconFile=..\DriveSync.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=auto
; A copy already open, perhaps only beside the clock, is closed first: its files are in use.
AppMutex=Local\DriveSync.Window
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "hungarian"; MessagesFile: "compiler:Languages\Hungarian.isl"

[CustomMessages]
english.RemoveSchedules=Also remove your scheduled syncs and checks?%n%nThey cannot run without DriveSync. Choose No if you are going to install DriveSync again: it then carries on with them.%n%nYour settings, saved jobs, storage locations and rsync servers are kept either way.
hungarian.RemoveSchedules=Az ütemezett szinkronizálások és ellenőrzések is törlődjenek?%n%nDriveSync nélkül nem tudnak lefutni. Válassza a Nem lehetőséget, ha újra telepíti a DriveSyncet: akkor folytatja őket.%n%nA beállítások, a mentett feladatok, a tárhelyek és az rsync-kiszolgálók mindenképp megmaradnak.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#BuildPath}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
; Started as the person who ran the installer, not with the installer's administrator rights:
; DriveSync runs as the person does, and so must its first start.
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallDelete]
; Written beside the program by DriveSync itself: the language chosen, and rclone's versions.
Type: files; Name: "{app}\localization.json"
Type: files; Name: "{app}\version_history.json"

[Code]
// Before the files go, DriveSync takes away what would point at it afterwards: the Explorer
// menu entry, the task that starts it at sign in, and, if the user agrees, its schedules.
// An uninstall run without questions keeps the schedules, which a later installation repairs.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Parameters: String;
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    Parameters := '--uninstall-cleanup';

    if UninstallSilent() or
       (MsgBox(CustomMessage('RemoveSchedules'), mbConfirmation, MB_YESNO or MB_DEFBUTTON1) = IDNO) then
      Parameters := Parameters + ' --keep-schedules';

    if not Exec(ExpandConstant('{app}\{#MyAppExeName}'), Parameters, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      Log('DriveSync could not be started to tidy up: ' + SysErrorMessage(ResultCode));
  end;
end;
