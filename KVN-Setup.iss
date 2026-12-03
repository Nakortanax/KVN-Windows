; KVN Windows 1.0 installer
[Setup]
AppId={{B356D4B5-CBF0-4F62-A73E-A68F9496C924}
AppName=КВН
AppVersion=1.0
AppVerName=КВН 1.0
AppPublisher=Sazhaev-IA
AppPublisherURL=https://github.com/Nakortanax/KVN-Windows
DefaultDirName={autopf}\KVN
DisableDirPage=yes
UsePreviousAppDir=no
DefaultGroupName=КВН
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=dist
OutputBaseFilename=KVN-Windows-1.0-Setup-x64
SetupIconFile=windows-client\Assets\KVN.ico
UninstallDisplayIcon={app}\KVN.Windows.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=no
RestartApplications=no
VersionInfoVersion=1.0.0.0
VersionInfoProductName=KVN
VersionInfoProductVersion=1.0.0.0
[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{autodesktop}\КВН"; Filename: "{app}\KVN.Windows.exe"; WorkingDir: "{app}"; IconFilename: "{app}\KVN.Windows.exe"
Name: "{group}\КВН"; Filename: "{app}\KVN.Windows.exe"; WorkingDir: "{app}"
[Code]
function KvnIsBusy(): Boolean;
var
  Locator, Wmi, Items, Item: Variant;
begin
  Result := True;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Wmi := Locator.ConnectServer('.', 'root\cimv2');
    Items := Wmi.ExecQuery('SELECT ProcessId FROM Win32_Process WHERE Name = ''KVN.Windows.exe''');
    if Items.Count > 0 then Exit;
    Items := Wmi.ExecQuery('SELECT Name FROM Win32_Service WHERE Name LIKE ''AmneziaWGTunnel$KVN-%'' AND State <> ''Stopped''');
    if Items.Count > 0 then Exit;
    Result := False;
  except
    Result := True;
  end;
end;

function HasDotNet8Desktop(): Boolean;
var
  FindRec: TFindRec;
  Base: String;
begin
  Result := False;
  Base := ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\');
  if FindFirst(Base + '8.*', FindRec) then
  begin
    try
      repeat
        if DirExists(Base + FindRec.Name) and FileExists(Base + FindRec.Name + '\PresentationFramework.dll') then
        begin
          Result := True;
          Exit;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if KvnIsBusy() then
    Result := 'Отключите VPN и полностью закройте все экземпляры КВН. Установщик не остановит рабочий туннель автоматически.'
  else if not HasDotNet8Desktop() then
    Result := 'Требуется Microsoft .NET Desktop Runtime 8 (x64). Установите его с https://dotnet.microsoft.com/download/dotnet/8.0 и повторите установку.';
end;

function InitializeUninstall(): Boolean;
begin
  Result := not KvnIsBusy();
  if not Result then
    MsgBox('Отключите VPN и закройте КВН перед удалением.', mbError, MB_OK);
end;
