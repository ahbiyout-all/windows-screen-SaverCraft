#requires -Version 7.0
<#!
    설치본 편집기의 '제작자 정보' 버튼이 열리는지, 제작자·소속회사·공식 채널·
    라이선스 정보가 화면에 표시되는지 검증한다.
    모달 창은 소유자 아래에 있어 UIA 최상위 목록에 나오지 않으므로 Win32 핸들로 찾는다.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class AboutNative
{
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);

    public static IntPtr Find(uint targetPid, string titlePart)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == targetPid && IsWindowVisible(h))
            {
                var title = new StringBuilder(512);
                GetWindowText(h, title, title.Capacity);
                if (title.ToString().Contains(titlePart)) { found = h; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@

$failures = [System.Collections.Generic.List[string]]::new()
function Check([bool]$condition, [string]$name) {
    Write-Host ("{0}  {1}" -f $(if ($condition) { 'PASS' } else { 'FAIL' }), $name)
    if (-not $condition) { $failures.Add($name) }
}
function Wait-For([scriptblock]$predicate, [int]$timeoutMs = 15000, [int]$intervalMs = 200) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.ElapsedMilliseconds -lt $timeoutMs) {
        $value = & $predicate
        if ($value) { return $value }
        Start-Sleep -Milliseconds $intervalMs
    }
    return $null
}
function Find-ByType($parent, $type, [string]$name = $null) {
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $type)
    if ($name) {
        $condition = [System.Windows.Automation.AndCondition]::new($condition,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::NameProperty, $name))
    }
    return $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$expectedVersion = (Get-Content (Join-Path $repoRoot 'VERSION') -Raw).Trim()
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
$installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
$installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
$exe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
$logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
$logBefore = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }

$proc = $null
try {
    $proc = Start-Process -FilePath $exe -PassThru -ErrorAction Stop
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $mainReady = Wait-For { [AboutNative]::Find([uint32]$proc.Id, 'AhBiYout Screen SaverCraft') -ne [IntPtr]::Zero }
    $mainHandle = [AboutNative]::Find([uint32]$proc.Id, 'AhBiYout Screen SaverCraft')
    Check ($null -ne $mainReady -and $mainHandle -ne [IntPtr]::Zero) '편집기 창 표시'
    if ($mainHandle -eq [IntPtr]::Zero) { throw '편집기 창이 표시되지 않았습니다.' }
    $main = [System.Windows.Automation.AutomationElement]::FromHandle($mainHandle)

    $aboutButton = Find-ByType $main ([System.Windows.Automation.ControlType]::Button) '제작자 정보'
    Check ($null -ne $aboutButton) '제작자 정보 버튼 존재'
    if ($null -eq $aboutButton) { throw '제작자 정보 버튼을 찾을 수 없습니다.' }
    $aboutButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

    $aboutReady = Wait-For { [AboutNative]::Find([uint32]$proc.Id, '제작자 및 공식 채널') -ne [IntPtr]::Zero }
    $aboutHandle = [AboutNative]::Find([uint32]$proc.Id, '제작자 및 공식 채널')
    Check ($null -ne $aboutReady -and $aboutHandle -ne [IntPtr]::Zero) '제작자 정보 창 표시'
    if ($aboutHandle -eq [IntPtr]::Zero) { throw '제작자 정보 창이 표시되지 않았습니다.' }
    $about = [System.Windows.Automation.AutomationElement]::FromHandle($aboutHandle)

    $names = @($about.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }) -join "`n"
    Check ($names -match 'AhBiYout') '개발자 이름 표시'
    Check ($names -match 'Copyright © 2026 AhBiYout\. All rights reserved\.') '저작권 문구 표시'
    Check ($names -match '\(주\)청운정보시스템') '소속회사 표시'
    Check ($names -match 'cisnet\.co\.kr') '회사 사이트 링크 표시'
    Check ($names -match 'github\.com/ahbiyout-all/windows-screen-SaverCraft') 'GitHub 저장소 링크 표시'
    Check ($names -match 'ahbiyoutvibe\.blogspot\.com') '공식 블로그 링크 표시'
    Check ($names -match 'MIT License') '라이선스 표시'
    Check ($names -match [regex]::Escape("버전 $expectedVersion")) "버전 표시 ($expectedVersion)"

    $closeButton = Find-ByType $about ([System.Windows.Automation.ControlType]::Button) '닫기'
    Check ($null -ne $closeButton) '닫기 버튼 존재'
    if ($closeButton) {
        $closeButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $closed = Wait-For { [AboutNative]::Find([uint32]$proc.Id, '제작자 및 공식 채널') -eq [IntPtr]::Zero }
        Check ($null -ne $closed) '제작자 정보 창 닫힘'
    }

    $logAfter = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
    Check ($logBefore -eq $logAfter) '오류 로그 미기록'
}
catch {
    Write-Host "FAIL  예외: $($_.Exception.Message)"
    $failures.Add('예외 없이 완료')
}
finally {
    if ($proc -and -not $proc.HasExited) {
        $proc.CloseMainWindow() | Out-Null
        Start-Sleep -Milliseconds 600
        if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    }
}

if ($failures.Count -gt 0) { Write-Host "실패: $($failures.Count)건"; exit 1 }
Write-Host '제작자 정보 실사용 검증 통과'
exit 0
