#define AppName "Orb"
#define AppVersion "0.5.0"
#define PublishDir "..\artifacts\publish"

[Setup]
AppId={{6F3B1C52-8D0E-4B7A-9A41-5E2C7D9F0A13}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Orb
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts
OutputBaseFilename=Orb-Setup-{#AppVersion}
SetupIconFile=..\src\Orb\Assets\orb.ico
UninstallDisplayIcon={app}\Orb.exe
UninstallDisplayName={#AppName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
RestartApplications=no
MinVersion=10.0.19041

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "startup"; Description: "Start Orb when Windows starts"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\Orb.exe"
Name: "{autoprograms}\{#AppName} Settings"; Filename: "{app}\Orb.Settings.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\Orb.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Orb"; ValueData: """{app}\Orb.exe"" --startup"; Flags: uninsdeletevalue; Tasks: startup
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "Orb"; Flags: deletevalue; Tasks: not startup

[Run]
Filename: "{app}\Orb.exe"; Description: "Launch Orb"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM Orb.exe /IM Orb.Settings.exe"; Flags: runhidden; RunOnceId: "StopOrb"
Filename: "{app}\Orb.exe"; Parameters: "--restore-banners"; Flags: runhidden; RunOnceId: "RestoreBanners"
