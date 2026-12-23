#ifndef AppVersion
  #define AppVersion "1.2.1"
#endif

#ifndef AppBuildDir
  #define AppBuildDir "..\dist"
#endif

[Setup]
AppId={{E2B7998B-8255-41A8-A7A4-BB0E0A675B72}
AppName=ICTC Key
AppVersion={#AppVersion}
AppPublisher=ICTC
VersionInfoCompany=ICTC
VersionInfoDescription=Bộ cài ICTC Key
VersionInfoProductName=ICTC Key
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\ICTC\ICTCKey
DefaultGroupName=ICTC Key
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
MinVersion=10.0.17763
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
UninstallDisplayName=ICTC Key
UninstallDisplayIcon={app}\ICTCKey.exe
SetupIconFile=..\assets\ictc-key.ico
OutputDir=..\dist
OutputBaseFilename=ICTCKey-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
CloseApplicationsFilter=ICTCKey.exe,ICTCKeyCpp.exe
RestartApplications=no

[Languages]
Name: "vi"; MessagesFile: "compiler:Default.isl"

[Messages]
SetupAppTitle=Cài đặt
SetupWindowTitle=Cài đặt - %1
UninstallAppTitle=Gỡ cài đặt
UninstallAppFullTitle=Gỡ cài đặt %1
WelcomeLabel1=Chào mừng đến với bộ cài [name]
WelcomeLabel2=Trình cài đặt sẽ cài [name/ver] cho tài khoản Windows hiện tại.
ButtonBack=< &Quay lại
ButtonNext=&Tiếp >
ButtonInstall=&Cài đặt
ButtonCancel=Hủy
ButtonFinish=&Hoàn tất
ButtonBrowse=&Chọn thư mục…
WizardSelectDir=Chọn thư mục cài đặt
SelectDirDesc=Bạn muốn cài [name] ở đâu?
SelectDirLabel3=Trình cài đặt sẽ lưu chương trình vào thư mục sau.
SelectDirBrowseLabel=Chọn Tiếp để tiếp tục hoặc Chọn thư mục để đổi vị trí.
WizardSelectTasks=Tùy chọn cài đặt
SelectTasksDesc=Chọn các tác vụ bổ sung
SelectTasksLabel2=Chọn các tùy chọn bạn muốn dùng rồi bấm Tiếp.
WizardReady=Sẵn sàng cài đặt
ReadyLabel1=[name] đã sẵn sàng để cài đặt.
ReadyLabel2a=Chọn Cài đặt để tiếp tục hoặc Quay lại để thay đổi lựa chọn.
ReadyLabel2b=Chọn Cài đặt để tiếp tục.
ReadyMemoDir=Thư mục cài đặt:
ReadyMemoTasks=Tùy chọn bổ sung:
WizardInstalling=Đang cài đặt
InstallingLabel=Vui lòng chờ trong khi [name] được cài đặt.
DownloadingLabel2=Đang tải tệp…
FinishedHeadingLabel=Đã cài đặt [name]
FinishedLabelNoIcons=Đã cài đặt [name] cho tài khoản này.
FinishedLabel=Bạn có thể mở [name] từ menu Start.
ConfirmUninstall=Gỡ %1 khỏi máy này? Mẫu văn bản và cấu hình cá nhân sẽ được giữ lại.
UninstallStatusLabel=Đang gỡ %1…
UninstalledAll=Đã gỡ %1.

[Tasks]
Name: "desktopicon"; Description: "Tạo lối tắt trên màn hình nền"; Flags: unchecked

[Files]
Source: "{#AppBuildDir}\ICTCKey.exe"; DestDir: "{app}"; Flags: replacesameversion
Source: "{#AppBuildDir}\ICTCKey.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\examples\danh-muc-ictc.json"; DestDir: "{app}\Mau"

[Icons]
Name: "{group}\ICTC Key"; Filename: "{app}\ICTCKey.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\ICTC Key"; Filename: "{app}\ICTCKey.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[InstallDelete]
Type: files; Name: "{group}\Bộ gõ ICTC Key.lnk"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "ICTCKey"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\ICTCKey.exe"; Description: "Mở ICTC Key"; Flags: nowait postinstall skipifsilent
Filename: "{app}\ICTCKey.exe"; Parameters: "--relaunch"; Flags: nowait skipifnotsilent

[Code]
const
  UninstallRoot = 'Software\Microsoft\Windows\CurrentVersion\Uninstall';
  CurrentAppKey = '{E2B7998B-8255-41A8-A7A4-BB0E0A675B72}_is1';

function ExtractExePath(const CmdLine: string): string;
var
  S: string;
  P: Integer;
begin
  S := Trim(CmdLine);
  if S = '' then
  begin
    Result := '';
    Exit;
  end;
  if S[1] = '"' then
  begin
    Delete(S, 1, 1);
    P := Pos('"', S);
    if P > 0 then
      Result := Copy(S, 1, P - 1)
    else
      Result := S;
  end
  else
  begin
    P := Pos('.exe', Lowercase(S));
    if P > 0 then
      Result := Copy(S, 1, P + 3)
    else
      Result := S;
  end;
end;

procedure UninstallOtherIctcKeyVersions;
var
  Names: TArrayOfString;
  I, ResultCode: Integer;
  SubKey, DisplayName, UninstallCmd, ExePath: string;
begin
  if not RegGetSubkeyNames(HKCU, UninstallRoot, Names) then
    Exit;

  for I := 0 to GetArrayLength(Names) - 1 do
  begin
    if CompareText(Names[I], CurrentAppKey) = 0 then
      Continue;

    SubKey := UninstallRoot + '\' + Names[I];
    DisplayName := '';
    if not RegQueryStringValue(HKCU, SubKey, 'DisplayName', DisplayName) then
      Continue;

    if Pos('ictc key', Lowercase(Trim(DisplayName))) <> 1 then
      Continue;

    UninstallCmd := '';
    if not RegQueryStringValue(HKCU, SubKey, 'UninstallString', UninstallCmd) then
      RegQueryStringValue(HKCU, SubKey, 'QuietUninstallString', UninstallCmd);

    ExePath := ExtractExePath(UninstallCmd);
    if (ExePath <> '') and FileExists(ExePath) then
      Exec(ExePath, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;

function InitializeSetup: Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then
    SuppressibleMsgBox('Cần cài .NET Framework 4.8 hoặc mới hơn trước khi cài ICTC Key.',
      mbCriticalError, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    UninstallOtherIctcKeyVersions;
end;
