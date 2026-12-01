; Windows Screen SaverCraft - Inno Setup 6 스크립트
; build-installer.bat가 /D SourceDir, OutputDir를 전달한다.

#define MyAppName "Windows Screen SaverCraft"
; 버전의 유일한 원본은 저장소 루트의 VERSION 파일이다.
; build-installer.bat가 VERSION을 읽어 /DMyAppVersion=...으로 전달한다.
; 직접 ISCC를 실행할 때 버전이 빠지면 조용히 옛 값으로 빌드되지 않도록 중단한다.
#ifndef MyAppVersion
  #error MyAppVersion이 없습니다. build-installer.bat를 실행하거나 /D"MyAppVersion=x.y.z"를 전달하세요.
#endif
#define MyAppPublisher "AhBiYout"
#define MyAppExeName "Windows Screen SaverCraft.exe"
#define MyScrName "Windows Screen SaverCraft.scr"
#define MyIconName "Windows Screen SaverCraft.ico"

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
OutputDir={#OutputDir}
OutputBaseFilename=Windows Screen SaverCraft Setup
SetupIconFile={#SourceDir}\{#MyIconName}
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest

[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"

[Tasks]
Name: "desktopicon"; Description: "바탕화면 바로가기 만들기"; GroupDescription: "추가 작업:"

[Files]
Source: "{#SourceDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\{#MyScrName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\{#MyIconName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\samples\*"; DestDir: "{app}\samples"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyIconName}"
Name: "{group}\화면보호기 설정"; Filename: "{app}\{#MyAppExeName}"; Parameters: "/c"; IconFilename: "{app}\{#MyIconName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyIconName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Windows Screen SaverCraft 실행"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; 파일 삭제 전에 실행해 이 앱의 .scr이 지정돼 있으면 화면보호기 설정을 해제한다.
Filename: "{app}\{#MyAppExeName}"; Parameters: "/u"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: UninstallScreensaver

[UninstallDelete]
Type: filesandordirs; Name: "{app}\samples"
