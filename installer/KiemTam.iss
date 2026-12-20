#ifndef MyAppVersion
  #define MyAppVersion "1.0.1"
#endif

[Setup]
AppId={{B7D5C43F-8C91-4E53-9A7C-9D31A7A5F201}
AppName=Kiếm Tâm
AppVersion={#MyAppVersion}
AppVerName=Kiếm Tâm {#MyAppVersion}
AppPublisher=Kiếm Tâm
DefaultDirName={autopf}\KiemTam
DefaultGroupName=Kiếm Tâm
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=KiemTam-Setup-x64
SetupIconFile=..\src\KiemTam.App\Assets\AppIcon.ico
UninstallDisplayIcon={app}\KiemTam.exe
UninstallDisplayName=Kiếm Tâm
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Tạo lối tắt trên màn hình nền (Desktop)"; GroupDescription: "Lối tắt:"

[InstallDelete]
Type: files; Name: "{userprograms}\Kiếm Tâm.lnk"

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Kiếm Tâm (KiemTam)"; Filename: "{app}\KiemTam.exe"; WorkingDir: "{app}"; IconFilename: "{app}\KiemTam.exe"; IconIndex: 0; Comment: "Kiếm Tâm (KiemTam) - Quản lý việc và bấm giờ cá nhân"; AppUserModelID: "KiemTam.Desktop"
Name: "{userdesktop}\Kiếm Tâm"; Filename: "{app}\KiemTam.exe"; WorkingDir: "{app}"; IconFilename: "{app}\KiemTam.exe"; IconIndex: 0; Comment: "Kiếm Tâm (KiemTam) - Quản lý việc và bấm giờ cá nhân"; AppUserModelID: "KiemTam.Desktop"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\KiemTam.exe"; ValueType: string; ValueName: ""; ValueData: "{app}\KiemTam.exe"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\KiemTam.exe"; ValueType: string; ValueName: "Path"; ValueData: "{app}"; Flags: uninsdeletekey

[Run]
Filename: "{app}\KiemTam.exe"; Description: "Mở Kiếm Tâm sau khi cài xong"; Flags: nowait postinstall skipifsilent
Filename: "{app}\KiemTam.exe"; Flags: nowait postinstall; Check: ShouldRelaunchAfterSilent

[Code]
function ShouldRelaunchAfterSilent: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:RELAUNCH|0}') = '1');
end;

; Lưu ý FR-32: KHÔNG xóa thư mục %LOCALAPPDATA%\KiemTam khi nâng cấp hoặc gỡ cài đặt
; để giữ nguyên kiem-tam.db của từng người dùng Windows.
