#define MyAppName "NITRO TAC"
; Version values come from Directory.Build.props via /D switches (scripts/get-version.ps1).
#ifndef MyAppVersion
  #error MyAppVersion is required. Build through scripts/qa-release.ps1 or pass /DMyAppVersion from Directory.Build.props.
#endif
#ifndef MyAppShortVersion
  #error MyAppShortVersion is required. Pass /DMyAppShortVersion from Directory.Build.props.
#endif
#ifndef MyAppVersion4
  #error MyAppVersion4 is required. Pass /DMyAppVersion4 from Directory.Build.props.
#endif
#ifndef MyPrivilegesRequired
  #define MyPrivilegesRequired "admin"
#endif
#define MyAppPublisher "NITRO TAC"
#define MyAppExeName "NitroTac.exe"
#define MyAppIcon "..\src\NitroTac.App\Assets\app-icon.ico"
#define MyAppIconPng "..\src\NitroTac.App\Assets\app-icon.png"
#define PayloadDir "..\staging\installer\NitroTac"

[Setup]
AppId={{7B5E6C2A-3F4D-4E8B-9A1C-2D6F8E0B4C7A}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppShortVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://github.com/Nitrodz00/NITRO-TAC
AppSupportURL=https://github.com/Nitrodz00/NITRO-TAC
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableDirPage=no
DisableProgramGroupPage=yes
AllowNoIcons=no
PrivilegesRequired={#MyPrivilegesRequired}
; Always run elevated, even when updating an older per-user preflight install. A non-elevated
; Setup cannot close the elevated NitroTac.exe instance or replace loaded runtime DLLs.
UsePreviousPrivileges=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename=NITRO_TAC_{#MyAppShortVersion}_Setup
SetupIconFile={#MyAppIcon}
UninstallDisplayIcon={app}\Assets\app-icon.ico
UninstallDisplayName={#MyAppName} {#MyAppShortVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dark hidebevels includetitlebar
WizardBackColor=#050D0D
WizardBackImageFile=assets\wizard-back.png
WizardImageFile=assets\wizard-side.png
WizardSmallImageFile={#MyAppIconPng}
WizardImageBackColor=#050D0D
WizardSmallImageBackColor=#050D0D
DisableWelcomePage=no
; NITRO TAC can hide in the tray and cancel WM_CLOSE, so Inno's Restart Manager cannot close it.
; CloseApplications is disabled and [Code] terminates any running instance before file replacement.
CloseApplications=no
RestartApplications=no
VersionInfoVersion={#MyAppVersion4}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} {#MyAppShortVersion} Setup
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\Assets\app-icon.ico"; Comment: "{#MyAppName} {#MyAppShortVersion} — GameLoop Optimization Center"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\Assets\app-icon.ico"; Comment: "{#MyAppName} {#MyAppShortVersion} — GameLoop Optimization Center"

[Run]
; Launch through ShellExecuteEx with the "runas" verb instead of CreateProcess. Setup can run
; non-elevated during per-user maintenance (for example when an older current-user install is
; present), and CreateProcess of the requireAdministrator NitroTac.exe then fails with error 740.
; "runas" handles elevation through the normal UAC prompt in both interactive and silent setups.
Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Flags: nowait shellexec; Verb: "runas"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  // Stop any running NITRO TAC instance (including an elevated tray instance) so runtime DLLs
  // such as clrjit.dll are not locked while Setup replaces files.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM NitroTac.exe /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
  Result := '';
end;
