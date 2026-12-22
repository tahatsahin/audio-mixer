#if Ver < 0x06070400 || Ver >= 0x06070500
  #error AudioMix installer builds require Inno Setup 6.7.4.
#endif
#ifndef AppVersion
  #error AppVersion is required.
#endif
#ifndef AppNumericVersion
  #define AppNumericVersion AppVersion
#endif
#ifndef PublishedDir
  #error PublishedDir is required.
#endif
#ifndef InstallerOutputDir
  #error InstallerOutputDir is required.
#endif
#ifndef TargetArchitecture
  #error TargetArchitecture is required.
#endif
#if TargetArchitecture != "win-x64"
  #error AudioMix installers currently target only win-x64.
#endif

[Setup]
AppId={{8E47D538-57EF-44BC-A18F-502DE2E2783A}
AppName=AudioMix
AppVersion={#AppVersion}
VersionInfoVersion={#AppNumericVersion}.0
VersionInfoProductName=AudioMix
VersionInfoProductVersion={#AppNumericVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoDescription=AudioMix Setup
DefaultDirName={localappdata}\Programs\AudioMix
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
SetupIconFile=..\src\AudioMix.Desktop\Assets\AudioMix.ico
UninstallDisplayIcon={app}\AudioMix.exe
OutputDir={#InstallerOutputDir}
OutputBaseFilename=AudioMix-Setup-{#AppVersion}-{#TargetArchitecture}
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=no
RestartApplications=no
AppMutex=AudioMix.LiveMixer

[Messages]
SetupAppRunningError=AudioMix or its mixing diagnostics is running. Use Exit AudioMix from the tray, or exit the mixing diagnostics, to let it finish restoring audio. Then click OK to continue, or Cancel to stop Setup.
UninstallAppRunningError=AudioMix or its mixing diagnostics is running. Use Exit AudioMix from the tray, or exit the mixing diagnostics, to let it finish restoring audio. Then click OK to continue, or Cancel to stop uninstalling.

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#PublishedDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\AudioMix"; Filename: "{app}\AudioMix.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\AudioMix"; Filename: "{app}\AudioMix.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\AudioMix.exe"; Description: "Launch AudioMix"; WorkingDir: "{app}"; Flags: postinstall unchecked skipifsilent

[Code]
const
  StartupKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CheckForMutexes('AudioMix.LiveMixer') then
    Result := 'Exit AudioMix from the tray or close the mixing diagnostics before continuing.';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  StartupCommand: String;
  InstalledExecutable: String;
begin
  if (CurUninstallStep = usPostUninstall) and
    RegQueryStringValue(HKCU, StartupKey, 'AudioMix', StartupCommand) then
  begin
    InstalledExecutable := ExpandConstant('{app}\AudioMix.exe');
    StartupCommand := Trim(StartupCommand);
    if (CompareText(StartupCommand, InstalledExecutable) = 0) or
      (CompareText(StartupCommand, '"' + InstalledExecutable + '"') = 0) then
      RegDeleteValue(HKCU, StartupKey, 'AudioMix');
  end;
end;
