#ifndef AppVersion
  #error AppVersion must be supplied by package.ps1
#endif

[Setup]
AppId={{A8015A11-B4C8-43AA-AA24-5437F34D2A10}
AppName=Азимут
AppVersion={#AppVersion}
AppVerName=Азимут {#AppVersion}
AppPublisher=Gavkosmig
AppPublisherURL=https://github.com/Gavkosmig/azimut-eft
AppUpdatesURL=https://github.com/Gavkosmig/azimut-eft/releases
DefaultDirName={localappdata}\Programs\Azimut
DefaultGroupName=Азимут
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
SetupIconFile=..\navigator\Navigator.ico
UninstallDisplayIcon={app}\Azimut.exe
OutputBaseFilename=Azimut-Setup
OutputDir=..\dist
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
MinVersion=10.0
CloseApplications=no
RestartApplications=no
VersionInfoVersion={#AppVersion}.0

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; Flags: unchecked

[Files]
Source: "..\Azimut.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\obj\installed.flag"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\maps\LICENSE.md"; DestDir: "{app}\maps"; Flags: ignoreversion
Source: "..\maps\CREDITS.txt"; DestDir: "{app}\maps"; Flags: ignoreversion
Source: "..\navigator\FloorCredits.txt"; DestDir: "{app}\navigator"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Азимут"; Filename: "{app}\Azimut.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Азимут"; Filename: "{app}\Azimut.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Azimut.exe"; Description: "Запустить Азимут"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Azimut.exe"; Flags: nowait skipifnotsilent; Check: RestartRequested

[Code]
function RestartRequested: Boolean;
begin
  Result := ExpandConstant('{param:AZREOPEN|0}') = '1';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Attempts: Integer;
begin
  Result := '';
  Attempts := 0;
  while CheckForMutexes('Local\Gavkosmig.Azimut.Installed') and (Attempts < 50) do begin
    Sleep(100);
    Attempts := Attempts + 1;
  end;
  if CheckForMutexes('Local\Gavkosmig.Azimut.Installed') then
    Result := 'Закройте Азимут через меню в трее и повторите установку.';
end;
