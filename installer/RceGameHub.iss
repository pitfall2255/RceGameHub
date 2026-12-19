; Installer voor RCE Game Hub (Inno Setup 6)
; Bouwen: ISCC.exe installer\RceGameHub.iss  (na dotnet publish naar publish\)

#define AppName "RCE Game Hub"
#define AppExe "RceGameHub.exe"
#define AppVersion RemoveFileExt(GetVersionNumbersString(AddBackslash(SourcePath) + "..\publish\" + AppExe))

[Setup]
AppId={{B7E4D1A6-3C92-4F58-8D07-5A1E6C2F9B43}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=pitfall2255
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
; per gebruiker, zonder beheerdersrechten
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
UsePreviousAppDir=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\publish
OutputBaseFilename=RceGameHub-Setup-{#AppVersion}
SetupIconFile=..\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; draait de app nog, dan vraagt de installer om hem te sluiten
CloseApplications=yes
AppMutex=RceGameHub.SingleInstance
RestartApplications=no
ShowLanguageDialog=auto

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

; Gegevens in %APPDATA%\RceGameHub blijven bij verwijderen bewust staan.
