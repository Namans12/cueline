; The Cueline for Windows installer (Inno Setup 6). Built by windows\package.ps1, which passes the defines below;
; the defaults let ISCC run on this file alone after build.ps1 and package.ps1 have made the app and the icon.
;
; Per user, no admin rights: installs to %LOCALAPPDATA%\Programs\Cueline, adds a Start menu shortcut and, if
; ticked, starts Cueline when Windows starts (an HKCU Run value). Uninstalls from Settings, Apps. The uninstaller
; removes the app, the shortcut and the Run value; it leaves the user's settings (%APPDATA%\Cueline) and the
; app's data (%LOCALAPPDATA%\Cueline: the log and the strip's WebView2 data) where they are.

#ifndef AppVersion
  #define AppVersion "0.2.3"
#endif
#ifndef AppSource
  #define AppSource "..\build\Cueline"
#endif
#ifndef AppIcon
  #define AppIcon "..\build\installer\Cueline.ico"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif
#ifndef OutputName
  #define OutputName "Cueline-" + AppVersion + "-windows-x64-setup"
#endif

[Setup]
; Never change AppId: it is how a later version finds and replaces this one.
AppId={{9B679FC3-2D27-4C63-BC59-13816CD73F9C}
AppName=Cueline
AppVersion={#AppVersion}
AppVerName=Cueline {#AppVersion}
AppPublisher=Cueline
AppPublisherURL=https://github.com/Namans12/cueline
AppSupportURL=https://github.com/Namans12/cueline/issues
AppUpdatesURL=https://github.com/Namans12/cueline/releases
AppCopyright=Cueline
VersionInfoVersion={#AppVersion}
VersionInfoProductName=Cueline
VersionInfoDescription=Cueline Setup
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Cueline
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
UsePreviousTasks=yes
; Windows 10 version 2004 (build 19041) or later, 64-bit. Windows 11 on Arm runs the x64 build under emulation.
MinVersion=10.0.19041
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename={#OutputName}
SetupIconFile={#AppIcon}
UninstallDisplayIcon={app}\Cueline.exe
UninstallDisplayName=Cueline
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
; Files in use: Restart Manager first; the [Code] below also ends a Cueline running from {app} (a tray app
; has no window to close, so Restart Manager alone cannot always close it).
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "startup"; Description: "Start Cueline when Windows starts"; Flags: unchecked

[InstallDelete]
; An older version's page, model or licences never mix with this one's.
Type: filesandordirs; Name: "{app}\web"
Type: filesandordirs; Name: "{app}\models"
Type: filesandordirs; Name: "{app}\licenses"

[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Cueline"; Filename: "{app}\Cueline.exe"; Comment: "Your script in a strip above your slides, hidden from screen sharing"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Cueline"; ValueData: """{app}\Cueline.exe"""; Flags: uninsdeletevalue; Tasks: startup
; Unticked on a reinstall: take the old value away.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Cueline"; Flags: deletevalue; Tasks: not startup
; Crashes are not reported to Microsoft (a dump could hold the script). Cueline.exe also sets this at every start.
Root: HKCU; Subkey: "Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications"; ValueType: dword; ValueName: "Cueline.exe"; ValueData: 1; Flags: uninsdeletevalue

[Run]
Filename: "{app}\Cueline.exe"; Description: "Open Cueline now"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; The .NET runtime's copy of the app's native helpers (a cache it remakes on the next start).
Type: filesandordirs; Name: "{%TEMP}\.net\Cueline"
; The copy of the plugin's helper that Cueline keeps for Claude Code.
Type: files; Name: "{localappdata}\Cueline\cueline-mcp.exe"
Type: files; Name: "{localappdata}\Cueline\.cueline-mcp.exe-*"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

{ Ends every Cueline.exe started from AppDir (not a copy elsewhere). Returns how many were running. }
function EndCueline(const AppDir: String; Silent: Boolean): Integer;
var
  Locator, Wmi, Procs, P: Variant;
  I, N: Integer;
  Path, Prefix: String;
begin
  Result := 0;
  Prefix := Lowercase(AddBackslash(AppDir));
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Wmi := Locator.ConnectServer('.', 'root\CIMV2');
    Procs := Wmi.ExecQuery('SELECT ProcessId, ExecutablePath FROM Win32_Process WHERE Name = ''Cueline.exe''');
    N := Procs.Count;
    if N = 0 then Exit;
    for I := 0 to N - 1 do
    begin
      P := Procs.ItemIndex(I);
      Path := '';
      if not VarIsNull(P.ExecutablePath) then
      begin
        Path := P.ExecutablePath;
        Path := Lowercase(Path);
      end;
      if Pos(Prefix, Path) = 1 then
      begin
        if (Result = 0) and not Silent then
          MsgBox('Cueline is open. It will be closed now so it can be updated.', mbInformation, MB_OK);
        Result := Result + 1;
        P.Terminate();
      end;
    end;
    if Result > 0 then Sleep(1000);
  except
    Log('Could not check for a running Cueline: ' + GetExceptionMessage);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  EndCueline(ExpandConstant('{app}'), WizardSilent);
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: String;
begin
  { Only now has the user said yes to removing it (InitializeUninstall runs before that question). They have just
    agreed, so there is no second message. }
  if CurUninstallStep = usUninstall then
    EndCueline(ExpandConstant('{app}'), True);
  { The Run value goes even if it was added by a different install of this app (uninsdeletevalue only knows the last one). }
  if CurUninstallStep = usPostUninstall then
    if RegQueryStringValue(HKCU, RunKey, 'Cueline', Value) then
      if Pos(Lowercase(ExpandConstant('{app}\Cueline.exe')), Lowercase(Value)) > 0 then
        RegDeleteValue(HKCU, RunKey, 'Cueline');
end;
