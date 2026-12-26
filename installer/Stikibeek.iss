; Built by tools\publish.ps1. Needs administrator approval once, because the app must be where only
; administrators can change it. See docs\DECISIONS.md, section 2.
#define Name "STIKIBEEK"
#define Program "Stikibeek.exe"
#define Helper "Stikibeek.Helper.exe"
#define Source "..\publish\Stikibeek"
#define Version GetVersionNumbersString(Source + "\" + Program)

[Setup]
AppId={{6E0B6E0C-52B6-4B0E-9C39-5B7C6D0F4A11}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name}
AppPublisher={#Name}
VersionInfoVersion={#Version}
DefaultDirName={autopf}\{#Name}
; The helper refuses to work from anywhere else.
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
; The app is asked to exit below, so that it can put moved windows back first.
CloseApplications=no
SetupIconFile=..\src\Stikibeek\Stikibeek.ico
UninstallDisplayIcon={app}\{#Program}
WizardStyle=modern
Compression=lzma2/fast
SolidCompression=yes
OutputDir=..\publish
OutputBaseFilename=Stikibeek-Setup

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#Program}"

[UninstallDelete]
Type: filesandordirs; Name: "{app}\update"

[Run]
; Starts with normal rights, as the user who ran the installer.
Filename: "{app}\{#Program}"; Description: "{cm:StartNow}"; Flags: postinstall nowait runasoriginaluser; Check: not Updating

[CustomMessages]
StartNow=Start {#Name} now
StillRunning={#Name} is still running and could not be closed. Exit it from its tray icon, then try again.
NoHelper={#Name} is installed, but the helper for administrator apps could not be set up. Everything else works. Install again to retry.
ForgetSettings=Also delete your {#Name} settings, such as which apps you share?

[Code]
{ The updater starts the app itself, and checks that it works. }
function Updating(): Boolean;
begin
  Result := Pos('/UPDATE', Uppercase(GetCmdTail)) > 0;
end;

function RunQuietly(FileName, Arguments: String): Integer;
begin
  if not Exec(ExpandConstant('{app}\') + FileName, Arguments, '', SW_HIDE, ewWaitUntilTerminated, Result) then
    Result := -1;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\{#Helper}')) and (RunQuietly('{#Helper}', '--stop-app') <> 0) then
    Result := CustomMessage('StillRunning');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    { A copy may be running from another folder. The installed one takes over from it. }
    RunQuietly('{#Helper}', '--stop-app');
    if RunQuietly('{#Helper}', '--register') <> 0 then
      SuppressibleMsgBox(CustomMessage('NoHelper'), mbError, MB_OK, IDOK);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    { Stops the app, which puts moved windows back, and removes the tasks, startup and Tailscale entries it made. }
    if RunQuietly('{#Helper}', '--unregister') <> 0 then
    begin
      SuppressibleMsgBox(CustomMessage('StillRunning'), mbError, MB_OK, IDOK);
      Abort;
    end;
  end;
  if (CurUninstallStep = usPostUninstall) and
     (SuppressibleMsgBox(CustomMessage('ForgetSettings'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
    DelTree(ExpandConstant('{localappdata}\Stikibeek'), True, True, True);
end;
