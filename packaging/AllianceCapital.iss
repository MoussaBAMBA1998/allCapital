; AllianceCapital Gestion V1 — configuration candidate, not Windows-qualified.
; Compile with Inno Setup 6.3+ only after publishing and validating a CLEAN win-x64 directory.
; PublishDir and InstallerOutput are required absolute paths supplied via ISCC /D.
; Never point PublishDir at user data, the source tree, or a previous installation.
#ifndef PublishDir
  #error PublishDir must be supplied as an absolute path to the verified self-contained win-x64 publish directory.
#endif
#ifndef InstallerOutput
  #error InstallerOutput must be supplied as an absolute path to a separate persistent output directory.
#endif

#define ProductName "AllianceCapital Gestion"
#define ProductVersion "1.0.0"
#define ProductExe "AllianceCapital.Desktop.exe"

[Setup]
; Stable identity for future upgrades built from this configuration. Do not change it.
AppId={{B48A271F-347C-45EE-B693-3C0D622B9158}
AppName={#ProductName}
AppVersion={#ProductVersion}
AppPublisher=AllianceCapital
DefaultDirName={localappdata}\Programs\AllianceCapital Gestion
DisableDirPage=yes
DefaultGroupName={#ProductName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
UsePreviousAppDir=yes
CloseApplications=yes
UninstallDisplayName={#ProductName}
UninstallDisplayIcon={app}\{#ProductExe}
SetupIconFile=..\src\AllianceCapital.Desktop\Assets\AllianceCapital.ico
OutputDir={#InstallerOutput}
OutputBaseFilename=AllianceCapital-Gestion-1.0.0-win-x64-CANDIDATE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Files]
; Application binaries only; the SQLite database and documents are NOT copied here.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\src\AllianceCapital.Desktop\Assets\AllianceCapital.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#ProductName}"; Filename: "{app}\{#ProductExe}"; IconFilename: "{app}\AllianceCapital.ico"; WorkingDir: "{app}"
Name: "{userdesktop}\{#ProductName}"; Filename: "{app}\{#ProductExe}"; IconFilename: "{app}\AllianceCapital.ico"; WorkingDir: "{app}"

[Run]
Filename: "{app}\{#ProductExe}"; Description: "Lancer {#ProductName}"; Flags: nowait postinstall skipifsilent

; Intentionally no [UninstallDelete], [InstallDelete], backup, restore or data reset.
; Data live in the launching Windows user's %LOCALAPPDATA%\AllianceCapital, not {app}.
