@echo off
chcp 65001 >nul
setlocal EnableExtensions EnableDelayedExpansion
title AhBiYout Screen SaverCraft - Installer Build

set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "APP_PROJECT=%ROOT%\src\ScreenSaverCraft.App\ScreenSaverCraft.App.csproj"
set "SMOKE_PROJECT=%ROOT%\tests\ScreenSaverCraft.SmokeTests\ScreenSaverCraft.SmokeTests.csproj"
set "PUBLISH_DIR=%ROOT%\publish"
set "ISS=%ROOT%\installer\AhBiYout Screen SaverCraft.iss"
set "OUTPUT_DIR=%ROOT%\installer\output"
set "VERSION_FILE=%ROOT%\VERSION"

echo.
echo === AhBiYout Screen SaverCraft installer build ===
echo.

set "APP_VERSION="
rem BOM/공백을 제거하고 SemVer 2.0 형식까지 확인한 값만 ISCC에 전달한다.
powershell -NoProfile -Command "$v=[IO.File]::ReadAllText('%VERSION_FILE%').Trim([char]0xFEFF,[char]13,[char]10,[char]32,[char]9); $p='^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-((?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)(?:\.(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*))*))?(?:\+([0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*))?$'; if($v -cmatch $p){[IO.File]::WriteAllText('%TEMP%\wssc_version_normalized.txt',$v)}else{[IO.File]::WriteAllText('%TEMP%\wssc_version_normalized.txt','')}"
for /f "usebackq delims=" %%V in ("%TEMP%\wssc_version_normalized.txt") do set "APP_VERSION=%%V"
if not defined APP_VERSION goto :no_version
echo [0/6] Version: %APP_VERSION%

echo [1/6] .NET publish (single-file, self-contained)...
rem 개별 파일만 지우면 이전 빌드의 PDB·DLL·임시 산출물이 설치본에 섞인다. 전체를 새로 만든다.
if exist "%PUBLISH_DIR%" rmdir /S /Q "%PUBLISH_DIR%"
if errorlevel 1 goto :fail
mkdir "%PUBLISH_DIR%"
if errorlevel 1 goto :fail
dotnet publish "%APP_PROJECT%" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "%PUBLISH_DIR%"
if errorlevel 1 goto :fail

echo [2/6] Prepare desktop EXE and screensaver SCR...
if exist "%PUBLISH_DIR%\ScreenSaverCraft.App.exe" (
    copy /Y "%PUBLISH_DIR%\ScreenSaverCraft.App.exe" "%PUBLISH_DIR%\AhBiYout Screen SaverCraft.exe" >nul
    copy /Y "%PUBLISH_DIR%\ScreenSaverCraft.App.exe" "%PUBLISH_DIR%\AhBiYout Screen SaverCraft.scr" >nul
    del /Q "%PUBLISH_DIR%\ScreenSaverCraft.App.exe"
) else (
    if not exist "%PUBLISH_DIR%\AhBiYout Screen SaverCraft.scr" goto :no_runtime
    copy /Y "%PUBLISH_DIR%\AhBiYout Screen SaverCraft.scr" "%PUBLISH_DIR%\AhBiYout Screen SaverCraft.exe" >nul
)
if not exist "%PUBLISH_DIR%\AhBiYout Screen SaverCraft.exe" goto :no_runtime
if not exist "%PUBLISH_DIR%\AhBiYout Screen SaverCraft.scr" goto :no_runtime

echo [3/6] Generate installer icon...
dotnet run --project "%SMOKE_PROJECT%" -c Release -- --create-icon "%PUBLISH_DIR%\AhBiYout Screen SaverCraft.ico"
if errorlevel 1 goto :fail
if not exist "%PUBLISH_DIR%\AhBiYout Screen SaverCraft.ico" goto :no_icon

echo [4/6] Copy sample projects and license...
if exist "%PUBLISH_DIR%\samples" rmdir /S /Q "%PUBLISH_DIR%\samples"
xcopy /E /I /Y "%ROOT%\samples\*.ssproj" "%PUBLISH_DIR%\samples\" >nul
if errorlevel 1 goto :fail
copy /Y "%ROOT%\LICENSE" "%PUBLISH_DIR%\LICENSE" >nul
if errorlevel 1 goto :fail
if not exist "%PUBLISH_DIR%\LICENSE" goto :fail

echo [5/6] Locate Inno Setup compiler...
set "ISCC="
if defined INNOSETUP_PATH (
    if exist "%INNOSETUP_PATH%\ISCC.exe" set "ISCC=%INNOSETUP_PATH%\ISCC.exe"
)
if not defined ISCC (
    for /f "usebackq tokens=2*" %%A in (`reg query "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1" /v InstallLocation 2^>nul`) do set "ISCC=%%B\ISCC.exe"
)
if not defined ISCC (
    for /f "usebackq tokens=2*" %%A in (`reg query "HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1" /v InstallLocation 2^>nul`) do set "ISCC=%%B\ISCC.exe"
)
if not defined ISCC (
    if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
)
if not defined ISCC (
    if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
)
if not defined ISCC (
    for /f "delims=" %%I in ('where ISCC 2^>nul') do set "ISCC=%%I"
)
if not defined ISCC goto :no_iscc
if not exist "%ISCC%" goto :no_iscc
echo   ISCC: %ISCC%

echo [6/6] Compile installer...
"%ISCC%" /Q /D"SourceDir=%PUBLISH_DIR%" /D"OutputDir=%OUTPUT_DIR%" /D"MyAppVersion=%APP_VERSION%" "%ISS%"
if errorlevel 1 goto :fail

echo.
echo Complete: %OUTPUT_DIR%\AhBiYout Screen SaverCraft Setup.exe
echo.
endlocal
exit /b 0

:no_version
echo ERROR: VERSION file not found or empty. >&2
endlocal
exit /b 1

:no_runtime
echo ERROR: Publish output not found. >&2
endlocal
exit /b 1

:no_icon
echo ERROR: Icon generation failed. >&2
endlocal
exit /b 1

:no_iscc
echo ERROR: Inno Setup 6 (ISCC.exe) not found. >&2
echo   Set INNOSETUP_PATH to the Inno Setup folder and retry. >&2
endlocal
exit /b 1

:fail
echo ERROR: Build failed. >&2
endlocal
exit /b 1
