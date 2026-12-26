; Inno Setup script for Code-Cascade-<version>-setup.exe: one installer for
; both x64 and ARM64 PCs. Built by build.ps1 after it publishes both
; architectures to dist\win-x64 and dist\win-arm64.
;
; Setup first asks who to install for:
;
;   Everyone    Code-Cascade.scr in System32, the Settings app in Program Files.
;               Windows only lists the screen savers in its own folder plus the
;               selected one, so this is what keeps it in the list for good.
;   Just me     Everything in %LOCALAPPDATA%\Programs\Code-Cascade, with no
;               administrator rights.
;
; Unattended: /VERYSILENT with /ALLUSERS or /CURRENTUSER. Nobody is there to agree to
; a new screen saver, so it's only selected if it already was.

#ifndef Version
  #error Pass /DVersion=x.y.z (build.ps1 does).
#endif
#define Id "{8D1F4B63-2C7E-4E0A-A5D9-6B3E91C7F240}"

[Setup]
AppId={{#Id}
AppName=Code Cascade
AppVersion={#Version}
AppVerName=Code Cascade {#Version}
AppPublisher=WhiskeyTangoFussell
AppPublisherURL=https://github.com/WhiskeyTangoFussell/Code-Cascade
AppCopyright=Copyright © 2026 WhiskeyTangoFussell
VersionInfoVersion={#Version}
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog commandline
; Always ask, so an update can also switch between the two.
UsePreviousPrivileges=no
DefaultDirName={autopf}\Code-Cascade
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
ArchitecturesAllowed=x64compatible or arm64
ArchitecturesInstallIn64BitMode=x64compatible or arm64
MinVersion=10.0.17763
CloseApplications=yes
RestartApplications=no
LicenseFile=..\LICENSE
SetupIconFile=..\assets\Code-Cascade.ico
UninstallDisplayIcon={app}\Settings\CodeCascadeSettings.exe
UninstallDisplayName=Code Cascade
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
OutputDir=..\dist
OutputBaseFilename=Code-Cascade-{#Version}-setup

[Messages]
PrivilegesRequiredOverrideInstruction=Who should Code Cascade be installed for?
PrivilegesRequiredOverrideText1=Installing for everyone needs an administrator's approval, and keeps Code Cascade in Windows' screen saver list even while another screen saver is selected.%n%nInstalling just for you needs no approval, but Windows only lists it while it's selected.
PrivilegesRequiredOverrideAllUsersRecommended=&Everyone on this PC (recommended)
PrivilegesRequiredOverrideCurrentUser=Just &me

[Files]
Source: "..\dist\win-arm64\Code-Cascade.scr"; DestDir: "{code:SaverDir}"; Flags: ignoreversion; Check: IsArm64
Source: "..\dist\win-x64\Code-Cascade.scr"; DestDir: "{code:SaverDir}"; Flags: ignoreversion; Check: not IsArm64
Source: "..\dist\win-arm64\*"; DestDir: "{app}"; Excludes: "\Code-Cascade.scr"; Flags: recursesubdirs ignoreversion; Check: IsArm64
Source: "..\dist\win-x64\*"; DestDir: "{app}"; Excludes: "\Code-Cascade.scr"; Flags: recursesubdirs ignoreversion; Check: not IsArm64

[InstallDelete]
; Updates replace the whole folder, so no stale runtime files linger.
Type: filesandordirs; Name: "{app}\Settings"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Run]
Filename: "{code:SaverDir}\Code-Cascade.scr"; Parameters: "/activate"; Flags: runasoriginaluser; Check: ShouldActivate
Filename: "{sys}\control.exe"; Parameters: "desk.cpl,,@screensaver"; Description: "Open screen saver settings"; Flags: postinstall nowait skipifsilent runasoriginaluser

[Code]
const
  OptionsKey = 'Software\WhiskeyTangoFussell\Code-Cascade';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#Id}_is1';
  SPI_SETSCREENSAVEACTIVE = $0011;
  SPIF_UPDATE_AND_BROADCAST = $03;

var
  WasActive: Boolean;

function SystemParametersInfo(Action, Param: Cardinal; Value: Integer; Flags: Cardinal): BOOL;
  external 'SystemParametersInfoW@user32.dll stdcall';

function SaverDir(Param: String): String;
begin
  if IsAdminInstallMode then
    Result := ExpandConstant('{sys}')
  else
    Result := ExpandConstant('{app}');
end;

function ShouldActivate: Boolean;
begin
  Result := WasActive or not WizardSilent;
end;

function InitializeSetup: Boolean;
var
  Current: String;
begin
  { Asked now, because replacing a copy installed just for this user deselects it. }
  WasActive := RegQueryStringValue(HKCU, 'Control Panel\Desktop', 'SCRNSAVE.EXE', Current)
    and (CompareText(ExtractFileName(Current), 'Code-Cascade.scr') = 0);
  { Two copies would show up twice, and removing the shared one takes an administrator. }
  Result := IsAdminInstallMode or not RegKeyExists(HKLM64, UninstallKey);
  if not Result then
    SuppressibleMsgBox('Code Cascade is already installed for everyone on this PC.' + #13#10#13#10 +
      'To update it, run Setup again and choose "Everyone on this PC". To install it just for you, ' +
      'first uninstall it in Settings > Apps.', mbError, MB_OK, IDOK);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Uninstaller: String;
  ExitCode: Integer;
begin
  Result := '';
  { Moving to an install for everyone: remove this user's own copy first, but not their options. }
  if IsAdminInstallMode and RegQueryStringValue(HKCU, UninstallKey, 'UninstallString', Uninstaller) then
    if not ExecAsOriginalUser(RemoveQuotes(Uninstaller), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /KEEPOPTIONS', '',
        SW_HIDE, ewWaitUntilTerminated, ExitCode) or (ExitCode <> 0) then
      Result := 'The copy installed just for you could not be removed. Uninstall it in Settings > Apps, then run Setup again.';
end;

function KeepOptions: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/KEEPOPTIONS') = 0 then
      Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Current: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    { Only clear the screen saver if it is still ours. }
    if RegQueryStringValue(HKCU, 'Control Panel\Desktop', 'SCRNSAVE.EXE', Current)
       and (CompareText(Current, SaverDir('') + '\Code-Cascade.scr') = 0) then
    begin
      RegDeleteValue(HKCU, 'Control Panel\Desktop', 'SCRNSAVE.EXE');
      SystemParametersInfo(SPI_SETSCREENSAVEACTIVE, 0, 0, SPIF_UPDATE_AND_BROADCAST);
    end;
    if not KeepOptions then
    begin
      RegDeleteKeyIncludingSubkeys(HKCU, OptionsKey);
      RegDeleteKeyIfEmpty(HKCU, ExtractFileDir(OptionsKey));
    end;
  end;
end;
