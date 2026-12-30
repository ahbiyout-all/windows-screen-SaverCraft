#requires -Version 7.0
<#!
    설치 제거 시 화면보호기 설정 정리를 검증한다.
      1. 설치 폴더의 .scr이 지정돼 있으면 /u 호출 시 해제된다.
      2. 사용자가 직접 지정한 다른 화면보호기는 그대로 유지된다.
    레지스트리는 값·형식·존재 여부까지 스냅샷해 복원한다.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$failures = [System.Collections.Generic.List[string]]::new()
function Check([bool]$condition, [string]$name) {
    Write-Host ("{0}  {1}" -f $(if ($condition) { 'PASS' } else { 'FAIL' }), $name)
    if (-not $condition) { $failures.Add($name) }
}

Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class WsscUninstallNative
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam,
        uint flags, uint timeout, out IntPtr result);
}
'@

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
$installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
$installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
$exe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
$scr = Join-Path $installDir 'AhBiYout Screen SaverCraft.scr'
$valueNames = @('ScreenSaveActive', 'SCRNSAVE.EXE', 'ScreenSaveTimeOut')

$snapshot = @{}
$readKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $false)
foreach ($name in $valueNames) {
    $exists = $readKey.GetValueNames() -contains $name
    $snapshot[$name] = [pscustomobject]@{
        Exists = $exists
        Value  = if ($exists) { $readKey.GetValue($name) } else { $null }
        Kind   = if ($exists) { $readKey.GetValueKind($name) } else { $null }
    }
}
$readKey.Close()
if (-not ($snapshot['ScreenSaveActive'].Exists -and $snapshot['ScreenSaveTimeOut'].Exists)) {
    throw '화면보호기 레지스트리 스냅샷을 만들 수 없어 검증을 중단합니다.'
}

try {
    Check (Test-Path $exe) '설치된 편집기 존재'
    Check (Test-Path $scr) '설치된 화면보호기 존재'

    # 설치 프로그램이 제거 직전에 /u를 호출하도록 연결돼 있는지 확인한다.
    $iss = Join-Path $PSScriptRoot '..\..\installer\AhBiYout Screen SaverCraft.iss'
    $issText = if (Test-Path $iss) { Get-Content $iss -Raw } else { '' }
    # 다음 섹션 헤더 전까지만 찾아 다른 섹션의 /u가 오탐되지 않게 한다.
    $uninstallRun = [regex]::Match($issText,
        '(?ms)^\[UninstallRun\]\s*\r?\n(?<body>(?:(?!^\[).*\r?\n?)*)')
    $hasUninstallHook = $uninstallRun.Success -and
        ($uninstallRun.Groups['body'].Value -match 'Parameters:\s*"/u"')
    Check ($hasUninstallHook) '설치 제거 시 /u 호출 연결'

    # 1. 이 앱의 .scr이 지정된 경우
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $true)
    $key.SetValue('SCRNSAVE.EXE', $scr, [Microsoft.Win32.RegistryValueKind]::String)
    $key.SetValue('ScreenSaveActive', '1', [Microsoft.Win32.RegistryValueKind]::String)
    $key.SetValue('ScreenSaveTimeOut', '600', [Microsoft.Win32.RegistryValueKind]::String)
    $key.Close()

    $proc = Start-Process -FilePath $exe -ArgumentList '/u' -PassThru -Wait -WindowStyle Hidden
    Check ($proc.ExitCode -eq 0) '/u 종료 코드'
    $current = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $false)
    Check ($null -eq $current.GetValue('SCRNSAVE.EXE')) '제거 시 설치된 .scr 경로 삭제'
    Check ($current.GetValue('ScreenSaveActive') -eq '0') '제거 시 화면보호기 비활성화'
    $current.Close()

    # 2. 사용자가 지정한 다른 화면보호기는 유지
    $other = Join-Path $env:WINDIR 'system32\Mystify.scr'
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $true)
    $key.SetValue('SCRNSAVE.EXE', $other, [Microsoft.Win32.RegistryValueKind]::String)
    $key.SetValue('ScreenSaveActive', '1', [Microsoft.Win32.RegistryValueKind]::String)
    $key.Close()

    $proc2 = Start-Process -FilePath $exe -ArgumentList '/u' -PassThru -Wait -WindowStyle Hidden
    Check ($proc2.ExitCode -eq 0) '/u 재호출 종료 코드'
    $current2 = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $false)
    Check ($current2.GetValue('SCRNSAVE.EXE') -eq $other) '다른 화면보호기 경로 유지'
    Check ($current2.GetValue('ScreenSaveActive') -eq '1') '다른 화면보호기 활성 상태 유지'
    $current2.Close()
}
catch {
    Write-Host "FAIL  예외: $($_.Exception.Message)"
    $failures.Add('예외 없이 완료')
}
finally {
    $writeKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $true)
    foreach ($name in $valueNames) {
        $item = $snapshot[$name]
        if ($item.Exists) { $writeKey.SetValue($name, $item.Value, $item.Kind) }
        else { $writeKey.DeleteValue($name, $false) }
    }
    $writeKey.Close()
    # /u가 SPI로 세션 값을 0으로 바꾸므로 레지스트리 복원 후 세션에도 다시 반영한다.
    [void][WsscUninstallNative]::SystemParametersInfo(0x0011,
        [uint32]$(if ($snapshot['ScreenSaveActive'].Value -eq '1') { 1 } else { 0 }),
        [IntPtr]::Zero, 3)
    [uint32]$timeoutValue = 0
    if ([uint32]::TryParse([string]$snapshot['ScreenSaveTimeOut'].Value, [ref]$timeoutValue)) {
        [void][WsscUninstallNative]::SystemParametersInfo(0x000F, $timeoutValue, [IntPtr]::Zero, 3)
    }
    $broadcastResult = [IntPtr]::Zero
    [void][WsscUninstallNative]::SendMessageTimeout([IntPtr]0xffff, 0x001A, [IntPtr]::Zero,
        'Control Panel\Desktop', 2, 2000, [ref]$broadcastResult)
    $restored = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $false)
    Write-Host ("RESTORE  Active={0} Scr={1} Timeout={2}" -f $restored.GetValue('ScreenSaveActive'),
        $restored.GetValue('SCRNSAVE.EXE'), $restored.GetValue('ScreenSaveTimeOut'))
    $restored.Close()
}

if ($failures.Count -gt 0) {
    Write-Host "실패: $($failures.Count)건"
    exit 1
}
Write-Host '제거 시 화면보호기 정리 검증 통과'
exit 0
