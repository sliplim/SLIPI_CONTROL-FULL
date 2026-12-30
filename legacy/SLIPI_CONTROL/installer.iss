[Setup]
AppName=SLIPI CONTROL
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
AppVersion={#AppVersion}
CloseApplications=force
DefaultDirName={autopf}\SLIPI CONTROL
DefaultGroupName=SLIPI CONTROL
OutputBaseFilename=SLIPI_CONTROL_Setup
SetupIconFile=slipi.ico
UninstallDisplayIcon={app}\SLIPI_CONTROL.exe
ArchitecturesInstallIn64BitMode=x64compatible

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{group}\SLIPI CONTROL"; Filename: "{app}\SLIPI_CONTROL.exe"
Name: "{autodesktop}\SLIPI CONTROL"; Filename: "{app}\SLIPI_CONTROL.exe"

[Run]
Filename: "{app}\SLIPI_CONTROL.exe"; Description: "SLIPI CONTROL"; Flags: nowait postinstall skipifsilent shellexec

[Code]
// Программа живёт в трее, и установщик не может закрыть её сам.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM SLIPI_CONTROL.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(800);
  Result := '';
end;
