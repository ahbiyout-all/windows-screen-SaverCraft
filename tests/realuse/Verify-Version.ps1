#requires -Version 7.0
<#!
    버전 관리가 Semantic Versioning 2.0.0을 따르는지, VERSION 파일이
    어셈블리·설치본·문서·About 창에 동일하게 전파되는지 검증한다.
    외부 서비스에 요청하지 않는다.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class VersionNative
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
function Find-ById($parent, [string]$id, $type) {
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id),
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $type))
    return $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}
function Find-ByName($parent, [string]$name, $type) {
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $name),
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $type))
    return $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$versionFile = Join-Path $repoRoot 'VERSION'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
$installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
$installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
$installedExe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
$logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
$logBefore = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }

$semVerPattern = '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-((?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)(?:\.(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*))*))?(?:\+([0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*))?$'

$proc = $null
try {
    Check (Test-Path $versionFile) 'VERSION 파일 존재'
    if (-not (Test-Path $versionFile)) { throw 'VERSION 파일이 없습니다.' }

    $version = (Get-Content $versionFile -Raw).Trim()
    Check ($version -cmatch $semVerPattern) "SemVer 2.0.0 형식 ($version)"
    $core = [regex]::Match($version, '^\d+\.\d+\.\d+').Value

    $docs = @(
        'docs\README.md', 'docs\VERSIONING.md', 'docs\CHANGELOG.md', 'docs\RELEASE.md',
        "docs\releases\v$core.md", 'docs\releases\TEMPLATE.md'
    )
    foreach ($doc in $docs) {
        Check (Test-Path (Join-Path $repoRoot $doc)) "문서 존재: $doc"
    }

    $changelog = Get-Content (Join-Path $repoRoot 'docs\CHANGELOG.md') -Raw
    Check ($changelog -match "(?m)^## \[$([regex]::Escape($version))\] - \d{4}-\d{2}-\d{2}") `
        "CHANGELOG에 $version 항목 존재"
    $releaseNote = Get-Content (Join-Path $repoRoot "docs\releases\v$core.md") -Raw
    Check ($releaseNote -match [regex]::Escape($version)) '상세 패치노트에 현재 버전 기재'

    $props = Get-Content (Join-Path $repoRoot 'Directory.Build.props') -Raw
    Check ($props -match 'ReadAllText.*VERSION' -and $props -match '\$\(SemVer\)') `
        'Directory.Build.props가 VERSION을 읽어 어셈블리에 전파'

    $iss = Get-Content (Join-Path $repoRoot 'installer\AhBiYout Screen SaverCraft.iss') -Raw
    Check ($iss -match '#ifndef MyAppVersion' -and $iss -match '#error MyAppVersion') `
        '설치 스크립트가 /D 버전 누락 시 중단'

    $bat = Get-Content (Join-Path $repoRoot 'build-installer.bat') -Raw
    Check ($bat -match '/D"MyAppVersion=%APP_VERSION%"' -and $bat -match 'VERSION_FILE') `
        '빌드 스크립트가 VERSION을 읽어 ISCC에 전달'

    if (-not (Test-Path $installedExe)) {
        Check $false '설치된 편집기 존재'
        return
    }
    Check $true '설치된 편집기 존재'
    if (Test-Path $installedExe) {
        $info = (Get-Item $installedExe).VersionInfo
        Check ($info.ProductVersion -eq $version) "EXE 제품 버전 일치 ($($info.ProductVersion))"
        Check ($info.FileVersion -eq "$core.0") "EXE 파일 버전 일치 ($($info.FileVersion))"

        # 설치본 실행 파일(.scr 포함)과 설치된 아이콘 파일이 앱 아이콘을 갖는지 확인한다.
        Add-Type -AssemblyName System.Drawing
        $icon = $null
        try {
            $icon = [System.Drawing.Icon]::ExtractAssociatedIcon($installedExe)
            Check ($null -ne $icon -and $icon.Width -ge 16 -and $icon.Height -ge 16) `
                "EXE에 앱 아이콘 포함 ($($icon.Width)x$($icon.Height))"
        }
        finally {
            if ($icon) { $icon.Dispose() }
        }
        $installedIco = Join-Path (Split-Path -Parent $installedExe) 'AhBiYout Screen SaverCraft.ico'
        Check ((Test-Path $installedIco) -and (Get-Item $installedIco).Length -gt 1024) `
            '설치 폴더에 앱 아이콘 파일 포함'
    }

    # About 창에 표시되는 버전 확인
    $proc = Start-Process -FilePath $installedExe -PassThru
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $win = Wait-For {
        $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond) | Select-Object -First 1
    } 15000
    Check ($null -ne $win) '편집기 창 표시'
    if ($null -eq $win) { throw '편집기 창이 표시되지 않았습니다.' }

    $aboutButton = Find-ByName $win '제작자 정보' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $aboutButton) '제작자 정보 버튼 존재'
    if ($null -eq $aboutButton) { throw '제작자 정보 버튼을 찾을 수 없습니다.' }
    $aboutButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

    # 모달은 UIA 트리에서 소유자 자손이 아닐 수 있으므로 Win32 핸들로 찾는다.
    $aboutHandle = Wait-For {
        $handle = [VersionNative]::Find([uint32]$proc.Id, '제작자 및 공식 채널')
        if ($handle -ne [IntPtr]::Zero) { $handle }
    } 15000
    $about = if ($aboutHandle -and $aboutHandle -ne [IntPtr]::Zero) {
        [System.Windows.Automation.AutomationElement]::FromHandle($aboutHandle)
    } else { $null }
    Check ($null -ne $about) '제작자 정보 창 표시'
    if ($null -ne $about) {
        $versionText = Find-ById $about 'AboutVersionText' ([System.Windows.Automation.ControlType]::Text)
        Check ($null -ne $versionText -and $versionText.Current.Name -eq "버전 $version") `
            "About 창 버전 표시 (버전 $version)"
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
        Start-Sleep -Milliseconds 500
        if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    }
}

if ($failures.Count -gt 0) { Write-Host "실패: $($failures.Count)건"; exit 1 }
Write-Host '버전 관리 검증 통과'
exit 0
