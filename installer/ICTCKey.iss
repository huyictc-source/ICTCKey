#ifndef AppVersion
  #ifndef AppVersion
  #define AppVersion "1.2.0"
#endif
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
UninstallDisplayIcon={app}\ICTCKey.exe
SetupIconFile=..\assets\ictc-key.ico
OutputDir=..\dist
OutputBaseFilename=ICTCKey-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
CloseApplicationsFilter=ICTCKey.exe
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
function InitializeSetup: Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then
    SuppressibleMsgBox('Cần cài .NET Framework 4.8 hoặc mới hơn trước khi cài ICTC Key.',
      mbCriticalError, MB_OK, IDOK);
end;
