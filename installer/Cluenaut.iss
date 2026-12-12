; The installer of the Cluenaut tray app: docs/INSTALLER.md says why, docs/PLAN.md how.
;
; Build it from the publish folder, which holds both programs (Inno Setup 6.4.3, the last release before
; 6.5's commercial-license policy). Paths are relative to this file:
;   ISCC installer\Cluenaut.iss /DAppVersion=1.2.0 /DPublishDir=../publish /DOutputDir=../package
; CI does this; no path of a person's PC belongs in this file.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\package"
#endif

#define AppName "Cluenaut"
#define AppExe "Cluenaut.Tray.exe"
; The app reads the same name to find the installer in a release: AppUpdate.SetupName.
#define SetupName "Cluenaut-" + AppVersion + "-win-x64-setup"

[Setup]
AppId={{32256D13-D769-4802-8606-8824DF16E083}
AppName={#AppName}
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
AppPublisher=Cluenaut
AppPublisherURL=https://cluenaut.com
; For the current user, in %LOCALAPPDATA%\Programs: no administrator rights, now or at an update. There is no
; installation for all users, because every update would then need them. If a prerequisite runtime is missing
; during an interactive install, Microsoft's signed runtime installer asks for elevation on its own.
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
; The folder page stays, so the user can choose a folder; an update run by the app passes /DIR instead.
DisableDirPage=no
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename={#SetupName}
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
WizardStyle=modern
; Solid compression of an unsigned installer is flagged more often by antivirus programs.
SolidCompression=no
; The tray program and the window hold their files. Setup asks them to close through the Restart Manager, and a
; silent update starts the program again itself (see [Run]).
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
SelectDirLabel3=Setup will install [name] into the following folder, for the current user.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; The app's own update runs this installer silently: open the app again, as the user who ran it.
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: WizardSilent

[Code]
const
  // Microsoft's official evergreen runtime installers (HTTPS, Authenticode-signed by Microsoft).
  DotNetInstallerUrl = 'https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe';
  DotNetInstallerFile = 'windowsdesktop-runtime-10-x64.exe';
  AppRuntimeInstallerUrl = 'https://aka.ms/windowsappsdk/2.7/latest/windowsappruntimeinstall-x64.exe';
  AppRuntimeInstallerFile = 'windowsappruntimeinstall-x64.exe';

  StartupKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  PackagesKey = 'Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages';
  AppRuntimePrefix = 'microsoft.windowsappruntime.2_2.';
  AppRuntimeSuffix = '_x64__8wekyb3d8bbwe';
  TrayHostTitle = 'Cluenaut.Tray.Host';
  AppMutexes = 'Local\Cluenaut.Tray,Local\Cluenaut.Window';
  WM_CLOSE = $0010;

var
  DownloadPage: TDownloadWizardPage;
  InstallDotNet: Boolean;
  InstallAppRuntime: Boolean;

function HasDotNetDesktopIn(const Root: String): Boolean;
var
  Found: TFindRec;
begin
  Result := False;
  if Root = '' then Exit;

  if FindFirst(AddBackslash(Root) + 'shared\Microsoft.WindowsDesktop.App\10.*', Found) then
  begin
    try
      repeat
        if (Found.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          Result := True;
          Exit;
        end;
      until not FindNext(Found);
    finally
      FindClose(Found);
    end;
  end;
end;

// The .NET 10 Desktop Runtime (x64): a folder of its own under the shared runtimes.
function HasDotNetDesktopRuntime(): Boolean;
begin
  Result := HasDotNetDesktopIn(ExpandConstant('{commonpf64}\dotnet')) or
    HasDotNetDesktopIn(GetEnv('DOTNET_ROOT'));
end;

// The Windows App Runtime 2.7 or later (x64) is a framework package, listed for the user by its full name,
// such as Microsoft.WindowsAppRuntime.2_2.7.2.0_x64__8wekyb3d8bbwe.
function HasWindowsAppRuntime(): Boolean;
var
  Names: TArrayOfString;
  I, Stop: Integer;
  LowerName, Rest: String;
begin
  Result := False;
  if not RegGetSubkeyNames(HKCU, PackagesKey, Names) then Exit;

  for I := 0 to GetArrayLength(Names) - 1 do
  begin
    LowerName := Lowercase(Names[I]);
    if (Pos(AppRuntimePrefix, LowerName) = 1) and
       (Pos(AppRuntimeSuffix, LowerName) = Length(LowerName) - Length(AppRuntimeSuffix) + 1) then
    begin
      Rest := Copy(LowerName, Length(AppRuntimePrefix) + 1, Length(LowerName));
      Stop := Pos('.', Rest);
      if (Stop > 1) and (StrToIntDef(Copy(Rest, 1, Stop - 1), 0) >= 7) then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage(
    'Downloading required runtimes',
    'Cluenaut needs these Microsoft runtimes, which Setup is downloading now.',
    nil);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
end;

// Lists any missing runtimes on the Ready to Install page so the user knows before clicking Install.
function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
var
  Runtimes: String;
begin
  Result := '';
  if MemoDirInfo <> '' then
    Result := Result + MemoDirInfo + NewLine + NewLine;
  if MemoTasksInfo <> '' then
    Result := Result + MemoTasksInfo + NewLine + NewLine;

  if not WizardSilent then
  begin
    Runtimes := '';
    if not HasDotNetDesktopRuntime() then
      Runtimes := Runtimes + Space + '.NET 10 Desktop Runtime (x64)' + NewLine;
    if not HasWindowsAppRuntime() then
      Runtimes := Runtimes + Space + 'Windows App Runtime 2.7 (x64)' + NewLine;
    if Runtimes <> '' then
      Result := Result + 'Required Microsoft runtimes to download and install:' + NewLine + Runtimes;
  end;
end;

// Downloads any missing runtimes right after the user clicks Install on the Ready page.
function NextButtonClick(CurPageID: Integer): Boolean;
var
  Error: String;
begin
  Result := True;
  if (CurPageID <> wpReady) or WizardSilent then Exit;

  InstallDotNet := not HasDotNetDesktopRuntime();
  InstallAppRuntime := not HasWindowsAppRuntime();
  if (not InstallDotNet) and (not InstallAppRuntime) then Exit;

  DownloadPage.Clear;
  if InstallDotNet then
    DownloadPage.Add(DotNetInstallerUrl, DotNetInstallerFile, '');
  if InstallAppRuntime then
    DownloadPage.Add(AppRuntimeInstallerUrl, AppRuntimeInstallerFile, '');

  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      Result := True;
    except
      if DownloadPage.AbortedByUser then
        Log('Runtime download aborted by user.')
      else
      begin
        Error := Format('Could not download a required runtime: %s', [GetExceptionMessage]);
        SuppressibleMsgBox(AddPeriod(Error) + #13#10#13#10 +
          'Check your internet connection and try again.', mbCriticalError, MB_OK, IDOK);
      end;
      Result := False;
    end;
  finally
    DownloadPage.Hide;
  end;
end;

// Asks a running Cluenaut tray process to exit cleanly via its hidden host window (which closes the window
// process too when its pipe closes), and waits up to 5 seconds for both mutexes to clear. Restart Manager
// alone classifies a hidden tray app as RmOtherWindow and times out after 30 seconds.
procedure CloseRunningApp();
var
  Wnd: HWND;
  Waited: Integer;
begin
  Wnd := FindWindowByWindowName(TrayHostTitle);
  if Wnd <> 0 then
    PostMessage(Wnd, WM_CLOSE, 0, 0);

  for Waited := 1 to 50 do
  begin
    if (FindWindowByWindowName(TrayHostTitle) = 0) and (not CheckForMutexes(AppMutexes)) then
      Exit;
    Sleep(100);
  end;
end;

// Closes any running copy (including during silent updates), then installs downloaded runtimes before copying
// Cluenaut's files. ShellExec is used instead of Exec so Windows prompts UAC for Microsoft's signed runtime
// installers even though this setup runs with PrivilegesRequired=lowest.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ErrorCode: Integer;
begin
  Result := '';
  CloseRunningApp();
  if WizardSilent then Exit;

  if InstallDotNet then
  begin
    WizardForm.PreparingLabel.Caption := 'Installing the .NET 10 Desktop Runtime (x64)...';
    if (not ShellExec('', ExpandConstant('{tmp}\' + DotNetInstallerFile), '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, ErrorCode)) or
       (not HasDotNetDesktopRuntime()) then
    begin
      Result := 'The .NET 10 Desktop Runtime (x64) could not be installed. Setup cannot continue.';
      Exit;
    end;
  end;

  if InstallAppRuntime then
  begin
    WizardForm.PreparingLabel.Caption := 'Installing the Windows App Runtime 2.7 (x64)...';
    if (not ShellExec('', ExpandConstant('{tmp}\' + AppRuntimeInstallerFile), '--quiet', '', SW_HIDE, ewWaitUntilTerminated, ErrorCode)) or
       (not HasWindowsAppRuntime()) then
    begin
      Result := 'The Windows App Runtime 2.7 (x64) could not be installed. Setup cannot continue.';
      Exit;
    end;
  end;
end;

// Starting with Windows is the app's own setting, a value of the Run key that names this copy: take it away with
// the program. The captures, the token and the settings are never removed.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep <> usUninstall then Exit;

  CloseRunningApp();

  if RegQueryStringValue(HKCU, StartupKey, 'Cluenaut', Command) and
     (CompareText(Command, '"' + ExpandConstant('{app}\{#AppExe}') + '"') = 0) then
    RegDeleteValue(HKCU, StartupKey, 'Cluenaut');
end;
