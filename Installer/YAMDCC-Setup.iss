; Defined when compiled via CI. Uncomment one of the below when compiling locally.
; #define BuildConfig "Debug"
; #define BuildConfig "Release"

; Keep AppVer in sync with Directory.build.props (VersionPrefix).
; AppVer is also used for OutputBaseFilename.
#define AppName "msi_gf63_tuner"
#define AppVer "2.2.0"
#define AppVerFriendly "2.2.0"
#define AppPublisher "kmvishn"
#define AppURL "https://github.com/kmvishn/msi_gf63_tuner"
; The standalone app embeds the fan-control engine; no Windows service is installed.
#define AppExe "msi_gf63_tuner.exe"
#define AppExeCLI "yamdcc.exe"
; Legacy names from the pre-standalone YAMDCC architecture. They are only used
; to clean up installations from before the single-binary architecture.
#define LegacyServiceName "yamdccsvc"
#define LegacyHotkeyTask "msi_gf63_tuner hotkey handler"

; Used to determine which Win32 function to use (ANSI or Unicode version).
; Should resolve to "W" since Inno Setup 6 and later since the Unicode version is always used in that case.
#ifdef UNICODE
  #define AW "W"
#else
  #define AW "A"
#endif

[Setup]
AllowNetworkDrive=no
AllowUNCPath=no
; NOTE: The value of AppId uniquely identifies this application. Do not use the same AppId value in installers for other applications.
AppId={{AFE03526-3AAD-40FA-AF49-03A0150C4229}
AppName={#AppName}
AppVersion={#AppVerFriendly} ({#BuildConfig})
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
ArchitecturesAllowed=x86compatible or x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
Compression=lzma/ultra64
DefaultDirName={autopf}\{#AppPublisher}\{#AppName}
DisableProgramGroupPage=yes
LicenseFile=Installer\LICENSE.rtf
LZMANumFastBytes=273
OutputBaseFilename={#AppName}-v{#AppVer}-{#BuildConfig}-setup
; The app needs elevation, but let the user choose per-user install if desired so
; {userdesktop}/{userprograms} remain valid in least-privilege mode.
PrivilegesRequiredOverridesAllowed=dialog
SetupIconFile=YAMDCC.Updater\fan-update.ico
SetupMutex=YAMDCC-Setup-{{AFE03526-3AAD-40FA-AF49-03A0150C4229}
SolidCompression=yes
SourceDir=..
Uninstallable=not IsPortableMode
UninstallDisplayIcon={app}\{#AppExe}
WizardStyle=modern
WizardImageFile=Installer\setup.bmp
WizardSmallImageFile=Installer\setup-small.bmp

[CustomMessages]
english.StartMenu=Start menu:
english.StartIcons=Create Start menu shortcuts
english.DeskIcons=Create desktop icons
english.DeskIconsCommon=For all users
english.LaunchApp=Launch MSI GF63 Tuner

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Components]
Name: "main"; Description: "MSI GF63 Tuner standalone app (required; embedded fan-control engine)"; Types: full compact custom; Flags: fixed
Name: "cli"; Description: "Command-line interface (yamdcc.exe)"; Types: full

[Tasks]
Name: "starticons"; Description: "{cm:StartIcons}"; GroupDescription: "{cm:StartMenu}"
Name: "deskicons"; Description: "{cm:DeskIcons}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "deskicons\common"; Description: "{cm:DeskIconsCommon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: exclusive

[Files]
; Single-binary standalone app (ILRepack output). Never package WinRing0.
Source: "YAMDCC.ConfigEditor\bin\{#BuildConfig}\net48\msi_gf63_tuner.exe"; DestDir: "{app}"; Flags: ignoreversion; Components: main
Source: "YAMDCC.ConfigEditor\bin\{#BuildConfig}\net48\msi_gf63_tuner.exe.config"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist; Components: main
Source: "YAMDCC.ConfigEditor\fan.ico"; DestDir: "{app}"; Flags: ignoreversion; Components: main
Source: "LICENSE.md"; DestDir: "{app}"; Flags: ignoreversion; Components: main
; Optional CLI. Its support DLLs stay alongside yamdcc.exe; the GUI itself remains single-file.
Source: "YAMDCC.CLI\bin\{#BuildConfig}\net48\*"; DestDir: "{app}"; Excludes: "WinRing0*.sys"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: cli
; Seed ProgramData only when no config exists yet, so upgrades never overwrite user curves.
Source: "Configs-V2\MSI-Thin-GF63-12HW.xml"; DestDir: "{commonappdata}\Sparronator9999\YAMDCC"; DestName: "CurrentConfigV2.xml"; Flags: uninsneveruninstall recursesubdirs createallsubdirs; Check: not IsPortableMode and not ConfigExists; Components: main

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Fan control and tuning for the MSI GF63 Thin 12HW"; Tasks: starticons; Check: not IsPortableMode; Components: main
Name: "{commondesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; IconFilename: "{app}\fan.ico"; Comment: "Fan control and tuning for the MSI GF63 Thin 12HW"; Tasks: deskicons\common; Components: main

[Run]
; Remove leftovers from the legacy service-based architecture. The standalone
; app embeds the engine and talks over the YAMDCC-Server named pipe instead.
Filename: "{sys}\net.exe"; Parameters: "stop {#LegacyServiceName}"; StatusMsg: "Stopping legacy YAMDCC service..."; Check: not IsPortableMode and LegacyServiceExists; Flags: logoutput runhidden
Filename: "{sys}\sc.exe"; Parameters: "delete {#LegacyServiceName}"; StatusMsg: "Removing legacy YAMDCC service..."; Check: not IsPortableMode and LegacyServiceExists; Flags: logoutput runhidden
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""{#LegacyHotkeyTask}"" /F"; StatusMsg: "Removing legacy hotkey-handler task..."; Check: not IsPortableMode; Flags: logoutput runhidden
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall runascurrentuser skipifsilent; Components: main

[UninstallRun]
Filename: "{sys}\net.exe"; Parameters: "stop {#LegacyServiceName}"; RunOnceId: "StopLegacySvc"; Flags: logoutput runhidden
Filename: "{sys}\sc.exe"; Parameters: "delete {#LegacyServiceName}"; RunOnceId: "DeleteLegacySvc"; Flags: logoutput runhidden
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""{#LegacyHotkeyTask}"" /F"; RunOnceId: "DeleteLegacyHHTask"; Flags: logoutput runhidden

[UninstallDelete]
Type: dirifempty; Name: "{commonappdata}\Sparronator9999\YAMDCC\Logs"

[Code]
const
  SC_MANAGER_CONNECT = $0001;
  SERVICE_QUERY_STATUS = $0004;

var
  SetupTypePage: TInputOptionWizardPage;
  PathWarningPage: TOutputMsgWizardPage;

function OpenSCManager(lpMachineName: string; lpDatabaseName: string; dwDesiredAccess: DWORD): THandle;
  external 'OpenSCManager{#AW}@advapi32.dll stdcall';
function OpenService(hSCManager: THandle; lpServiceName: string; dwDesiredAccess: DWORD): THandle;
  external 'OpenService{#AW}@advapi32.dll stdcall';
function CloseServiceHandle(hSCObject: THandle): BOOL;
  external 'CloseServiceHandle@advapi32.dll stdcall';

function IsPortableMode: Boolean;
begin
  Result := SetupTypePage.SelectedValueIndex = 1;
end;

function ConfigExists: Boolean;
begin
  Result := FileExists(ExpandConstant('{commonappdata}\Sparronator9999\YAMDCC\CurrentConfigV2.xml'));
end;

function LegacyServiceExists: Boolean;
var
  hSCM: THandle;
  hService: THandle;
begin
  Result := False;
  hSCM := OpenSCManager('', '', SC_MANAGER_CONNECT);
  if hSCM <> 0 then
  begin
    hService := OpenService(hSCM, '{#LegacyServiceName}', SERVICE_QUERY_STATUS);
    if hService <> 0 then
    begin
      Result := True;
      CloseServiceHandle(hService);
    end;
    CloseServiceHandle(hSCM);
  end;
end;

function InitializeSetup: Boolean;
begin
  // make sure .NET Framework 4.8 or later is installed
  Result := IsDotNetInstalled(net48, 0)
  if not Result then
    SuppressibleMsgBox(FmtMessage(SetupMessage(msgWinVersionTooLowError), ['.NET Framework', '4.8']), mbCriticalError, MB_OK, IDOK);
end;

procedure InitializeWizard;
var
  S: String;
begin
  SetupTypePage := CreateInputOptionPage(wpLicense, 'Setup type', 'How to install MSI GF63 Tuner', 'Should MSI GF63 Tuner be installed like any other app, or just extracted to a selected directory?', True, False);
  SetupTypePage.Add('Standard install (select this option if unsure)');
  SetupTypePage.Add('Portable mode (extract files only)');
  SetupTypePage.Values[0] := True;
  SetupTypePage.Values[1] := False;

  S := SetupMessage(msgPreparingDesc);
  StringChange(S, '[name]', '{#AppName}')

  // Create a custom wizard page to be shown if the CLI is going to be installed
  PathWarningPage := CreateOutputMsgPage(wpSelectComponents, 'Important', 'CLI is not added to PATH (yet)',
    'The yamdcc CLI is not currently added to PATH on install (meaning you can''t just run it from the Command Prompt without first cd-ing into the program directory).' + #10#10 +
    'You will have to add it manually using the Advanced System Settings dialog.');
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  if PageID = PathWarningPage.ID then
  begin
    Result := not WizardIsComponentSelected('cli');
  end
  else if IsPortableMode then
  begin
    case PageID of
      wpSelectComponents, wpSelectProgramGroup, wpSelectTasks, wpReady:
        Result := True;
    else
      Result := False;
    end;
  end
  else
    Result := False;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppDataDir: String;
begin
  // Ask to delete the YAMDCC data directory on successful uninstall.
  if CurUninstallStep = usPostUninstall then
  begin
    AppDataDir := ExpandConstant('{commonappdata}\Sparronator9999\YAMDCC')
    if DirExists(AppDataDir) and (SuppressibleMsgBox('Keep the YAMDCC data directory (located at `' + AppDataDir + '`)?' + #10#10
      'Click "No" if you don''t intend to re-install MSI GF63 Tuner.', mbConfirmation, MB_YESNO, IDYES) = IDNO) then
    begin
      Log('Deleting YAMDCC data directory...');
      DelTree(AppDataDir, True, True, True);
    end
    else
      Log('Leaving YAMDCC data directory untouched.');
  end;
end;
