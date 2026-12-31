; AhBiYout Screen SaverCraft - Inno Setup 6 스크립트
; build-installer.bat가 /D SourceDir, OutputDir를 전달한다.

#define MyAppName "AhBiYout Screen SaverCraft"
; 버전의 유일한 원본은 저장소 루트의 VERSION 파일이다.
; build-installer.bat가 VERSION을 읽어 /DMyAppVersion=...으로 전달한다.
; 직접 ISCC를 실행할 때 버전이 빠지면 조용히 옛 값으로 빌드되지 않도록 중단한다.
#ifndef MyAppVersion
  #error MyAppVersion이 없습니다. build-installer.bat를 실행하거나 /D"MyAppVersion=x.y.z"를 전달하세요.
#endif
#define MyAppPublisher "AhBiYout"
#define MyAppExeName "AhBiYout Screen SaverCraft.exe"
#define MyScrName "AhBiYout Screen SaverCraft.scr"
#define MyIconName "AhBiYout Screen SaverCraft.ico"

#ifndef SourceDir
  #define SourceDir "..\publish"
#endif
#ifndef OutputDir
  #define OutputDir ".\output"
#endif

[Setup]
AppId={{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://cisnet.co.kr
AppSupportURL=https://ahbiyoutvibe.blogspot.com/
AppUpdatesURL=https://github.com/ahbiyout-all/windows-screen-SaverCraft
VersionInfoCompany=(주)청운정보시스템
VersionInfoCopyright=Copyright © 2026 AhBiYout. All rights reserved.
VersionInfoVersion={#MyAppVersion}.0
LicenseFile={#SourceDir}\LICENSE
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
; AppId가 같으므로 업그레이드 시 기존 설치 폴더를 그대로 재사용해 구 파일이 고아로 남지 않게 한다.
UsePreviousAppDir=yes
; 시작 메뉴 그룹만큼은 예전 폴더 이름을 재사용하지 않고 새 명칭 폴더로 만든다.
UsePreviousGroup=no
OutputDir={#OutputDir}
OutputBaseFilename=AhBiYout Screen SaverCraft Setup
SetupIconFile={#SourceDir}\{#MyIconName}
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest

[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
korean.DesktopIconTask=바탕화면 바로가기 만들기
korean.AdditionalTasks=추가 작업:
korean.SettingsShortcut=화면보호기 설정
korean.RunApp=AhBiYout Screen SaverCraft 실행
english.DesktopIconTask=Create a desktop shortcut
english.AdditionalTasks=Additional tasks:
english.SettingsShortcut=Screensaver Settings
english.RunApp=Launch AhBiYout Screen SaverCraft

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIconTask}"; GroupDescription: "{cm:AdditionalTasks}"

[Files]
Source: "{#SourceDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\{#MyScrName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\{#MyIconName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\samples\*"; DestDir: "{app}\samples"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyIconName}"
Name: "{group}\{cm:SettingsShortcut}"; Filename: "{app}\{#MyAppExeName}"; Parameters: "/c"; IconFilename: "{app}\{#MyIconName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyIconName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:RunApp}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; 파일 삭제 전에 실행해 이 앱의 .scr이 지정돼 있으면 화면보호기 설정을 해제한다.
Filename: "{app}\{#MyAppExeName}"; Parameters: "/u"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: UninstallScreensaver

[InstallDelete]
; 구 명칭으로 설치돼 있던 파일·바로가기를 업그레이드 설치 시 정리한다.
Type: files; Name: "{app}\Windows Screen SaverCraft.exe"
Type: files; Name: "{app}\Windows Screen SaverCraft.scr"
Type: files; Name: "{app}\Windows Screen SaverCraft.ico"
Type: filesandordirs; Name: "{userprograms}\Windows Screen SaverCraft"
Type: files; Name: "{autodesktop}\Windows Screen SaverCraft.lnk"

[UninstallDelete]
Type: filesandordirs; Name: "{app}\samples"

[Code]
// 구 명칭 .scr이 현재 화면 보호기로 지정돼 있었다면 [InstallDelete]로 지워지므로 새 .scr 경로로 바꿔 준다.
procedure UpdateActiveScreensaverPath;
var
  CurrentScr, OldScr: string;
begin
  if RegQueryStringValue(HKCU, 'Control Panel\Desktop', 'SCRNSAVE.EXE', CurrentScr) then
  begin
    OldScr := ExpandConstant('{app}\Windows Screen SaverCraft.scr');
    if (CompareText(CurrentScr, OldScr) = 0) or (CompareText(CurrentScr, '"' + OldScr + '"') = 0) then
      RegWriteStringValue(HKCU, 'Control Panel\Desktop', 'SCRNSAVE.EXE',
        ExpandConstant('{app}\{#MyScrName}'));
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    UpdateActiveScreensaverPath;
end;
