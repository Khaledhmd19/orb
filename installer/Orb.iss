#ifndef AppName
  #define AppName "Orb"
#endif
#ifndef AppGuid
  #define AppGuid "{{6F3B1C52-8D0E-4B7A-9A41-5E2C7D9F0A13}"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish"
#endif
#define AppVersion "0.6.0"

[Setup]
AppId={#AppGuid}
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
OutputBaseFilename={#AppName}-Setup-{#AppVersion}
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
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\Orb.exe"" --startup"; Flags: uninsdeletevalue; Tasks: startup; Check: NotUpdating
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "{#AppName}"; Flags: deletevalue; Tasks: not startup; Check: NotUpdating

[Run]
Filename: "{app}\Orb.exe"; Description: "Launch Orb"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\Orb.exe"; Parameters: "--restore-banners"; Flags: runhidden; RunOnceId: "RestoreBanners"

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\{#AppName}\updates"
Type: dirifempty; Name: "{localappdata}\{#AppName}"

[Code]
var
  UpdateFolder: String;

function Updating: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

function NotUpdating: Boolean;
begin
  Result := not Updating;
end;

procedure StopApp;
var
  Locator, Service, Items, Item: Variant;
  I: Integer;
  Folder, Path: String;
begin
  Folder := AddBackslash(Lowercase(ExpandConstant('{app}')));
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Items := Service.ExecQuery('SELECT * FROM Win32_Process WHERE Name = ''Orb.exe'' OR Name = ''Orb.Settings.exe''');
    for I := 0 to Items.Count - 1 do
    begin
      Item := Items.ItemIndex(I);
      if not VarIsNull(Item.ExecutablePath) then
      begin
        Path := Item.ExecutablePath;
        if Pos(Folder, Lowercase(Path)) = 1 then
          Item.Terminate(0);
      end;
    end;
    Sleep(400);
  except
    Log('Could not stop Orb: ' + GetExceptionMessage);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Existing: String;
begin
  StopApp;
  if Updating then
    UpdateFolder := ExpandConstant('{app}');
  Existing := ExpandConstant('{app}\Orb.exe');
  if FileExists(Existing) then
    Exec(Existing, '--restore-banners', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;

procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if UpdateFolder = '' then
    Exit;
  if ExpandConstant('{param:STARTAPP|1}') = '1' then
    Exec(UpdateFolder + '\Orb.exe', '', UpdateFolder, SW_SHOWNORMAL, ewNoWait, Code);
  if ExpandConstant('{param:OPENSETTINGS|0}') = '1' then
    Exec(UpdateFolder + '\Orb.Settings.exe', '--page updates', UpdateFolder, SW_SHOWNORMAL, ewNoWait, Code);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    StopApp;
end;
