#requires -Version 7.0
<#!
    실제 MP4/GIF 파일을 편집기 UI로 가져와 미리보기 재생, 프로젝트 저장,
    독립형 .scr 패키징/기동을 검증한다.
#>
[CmdletBinding()]
param(
    [string]$MediaDir = (Join-Path ([IO.Path]::GetTempPath()) 'wssc_media'),
    [string]$WorkDir = (Join-Path ([IO.Path]::GetTempPath()) 'wssc_media_verify')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class MediaNative
{
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
}
'@

$failures = [System.Collections.Generic.List[string]]::new()
function Check([bool]$condition, [string]$name) {
    Write-Host ("{0}  {1}" -f $(if ($condition) { 'PASS' } else { 'FAIL' }), $name)
    if (-not $condition) { $failures.Add($name) }
}
function Wait-For([scriptblock]$predicate, [int]$timeoutMs = 12000, [int]$intervalMs = 200) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.ElapsedMilliseconds -lt $timeoutMs) {
        $value = & $predicate
        if ($value) { return $value }
        Start-Sleep -Milliseconds $intervalMs
    }
    return $null
}
function Find-ById($parent, [string]$id, $controlType = $null) {
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    if ($controlType) {
        $condition = [System.Windows.Automation.AndCondition]::new($condition,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $controlType))
    }
    return $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}
function Find-ByName($parent, [string]$name, $controlType) {
    return $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::NameProperty, $name),
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $controlType)))
}
function Invoke-Required($parent, $element, [string]$description) {
    if ($null -eq $element) { throw "$description 요소를 찾을 수 없습니다." }
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Get-FileEdit($parent) {
    $edit = Find-ById $parent '1148' ([System.Windows.Automation.ControlType]::Edit)
    if ($null -eq $edit) { $edit = Find-ById $parent '1001' ([System.Windows.Automation.ControlType]::Edit) }
    return $edit
}
function Submit-FileDialog($parent, [string]$path, [string]$description) {
    $edit = Wait-For { Get-FileEdit $parent }
    if ($null -eq $edit) { throw "$description 대화상자가 열리지 않았습니다." }
    $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($path)
    $ok = Find-ById $parent '1' ([System.Windows.Automation.ControlType]::Button)
    Invoke-Required $parent $ok "$description 확인"
    $closed = Wait-For { $null -eq (Get-FileEdit $parent) }
    if (-not $closed) { throw "$description 대화상자가 닫히지 않았습니다: $path" }
}
function Get-AssetItems($parent) {
    $items = $parent.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem))
    $assets = @()
    foreach ($item in $items) {
        if ($item.Current.Name -match '^[0-9a-f]{32}\.(mp4|gif)$') { $assets += $item }
    }
    return $assets
}
function Shot($window) {
    $rect = [MediaNative+RECT]::new()
    [void][MediaNative]::GetWindowRect([IntPtr]$window.Current.NativeWindowHandle, [ref]$rect)
    $size = [Drawing.Size]::new([Math]::Max(1, $rect.Right - $rect.Left),
                                [Math]::Max(1, $rect.Bottom - $rect.Top))
    $bitmap = [Drawing.Bitmap]::new($size.Width, $size.Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        # PrintWindow는 하드웨어 가속 MediaElement 프레임을 비워/정지시켜 MP4 재생을 오판한다.
        # 전면 창을 실제 화면에서 캡처해 합성된 비디오 프레임을 비교한다.
        $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $size,
                                 [Drawing.CopyPixelOperation]::SourceCopy)
        $stream = [IO.MemoryStream]::new()
        $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
        return [Convert]::ToBase64String($stream.ToArray())
    }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
}
function Test-AssetMagic([string]$path, [string]$magic, [int]$offset) {
    if (-not (Test-Path $path)) { return $false }
    try {
        $stream = [IO.File]::OpenRead($path)
        try {
            if ($stream.Length -lt ($offset + $magic.Length)) { return $false }
            [void]$stream.Seek($offset, [IO.SeekOrigin]::Begin)
            $bytes = [byte[]]::new($magic.Length)
            [void]$stream.ReadExactly($bytes, 0, $bytes.Length)
            return ([Text.Encoding]::ASCII.GetString($bytes) -eq $magic)
        }
        finally { $stream.Dispose() }
    }
    catch { return $false }
}
function Ensure-Asset([string]$uri, [string]$target, [string]$magic, [int]$offset = 0) {
    if (Test-AssetMagic $target $magic $offset) { return }
    if (Test-Path $target) { Remove-Item $target -Force }
    $partial = "$target.partial"
    if (Test-Path $partial) { Remove-Item $partial -Force }
    try {
        Invoke-WebRequest -Uri $uri -OutFile $partial -TimeoutSec 90 -UseBasicParsing
        if (-not (Test-AssetMagic $partial $magic $offset)) { throw "자산 형식이 올바르지 않습니다: $target" }
        Move-Item $partial $target -Force
    }
    finally {
        if (Test-Path $partial) { Remove-Item $partial -Force -ErrorAction SilentlyContinue }
    }
}
function Check-Animation($window, [string]$name) {
    [void][MediaNative]::SetForegroundWindow([IntPtr]$window.Current.NativeWindowHandle)
    Start-Sleep -Milliseconds 600
    $shots = @()
    foreach ($i in 1..6) {
        $shots += (Shot $window)
        Start-Sleep -Milliseconds 400
    }
    $unique = @($shots | Select-Object -Unique).Count
    Check ($unique -gt 1) "$name (고유 프레임=$unique)"
}

$mp4 = Join-Path $MediaDir 'flower.mp4'
$gif = Join-Path $MediaDir 'animated.gif'
[IO.Directory]::CreateDirectory($MediaDir) | Out-Null
[IO.Directory]::CreateDirectory($WorkDir) | Out-Null
$projectPath = Join-Path $WorkDir 'MediaTest.ssproj'
$exportPath = Join-Path $WorkDir 'MediaTest.scr'
foreach ($stale in @($projectPath, $exportPath)) {
    if (Test-Path $stale) { Remove-Item $stale -Force }
}
# 이 테스트가 저장한 active.ssproj로 사용자의 기본 프로젝트가 바뀌지 않도록 백업한다.
$activeProject = Join-Path (Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft') 'active.ssproj'
$activeBackup = Join-Path $WorkDir 'active.ssproj.bak'
$hadActive = Test-Path $activeProject
if ($hadActive) { Copy-Item $activeProject $activeBackup -Force }
# 기존 active.ssproj에 미디어가 있으면 목록이 섞여 '추가' 결과를 오판하므로 빈 상태에서 시작한다.
if (Test-Path $activeProject) { Remove-Item $activeProject -Force }

try {
    Ensure-Asset 'https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4' $mp4 'ftyp' 4
    Ensure-Asset 'https://media.giphy.com/media/3o7btPCcdNniyf0ArS/giphy.gif' $gif 'GIF8' 0
    Check ((Test-Path $mp4) -and (Test-Path $gif)) '실제 MP4/GIF 자산 준비'

    $uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
    $installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
    $installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
    $exe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
    $proc = Start-Process -FilePath $exe -PassThru
    try {
        Start-Sleep -Seconds 4
        $root = [System.Windows.Automation.AutomationElement]::RootElement
        $pidCond = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
        $win = Wait-For {
            $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond) | Select-Object -First 1
        } 15000
        Check ($null -ne $win) '편집기 창 표시'
        if ($null -eq $win) { throw '편집기 창이 표시되지 않았습니다.' }

        # 영상/GIF 템플릿 선택
        $listItems = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem))
        $templateItem = $null
        foreach ($item in $listItems) { if ($item.Current.Name -like '*GIF*') { $templateItem = $item; break } }
        Check ($null -ne $templateItem) '영상/GIF 템플릿 선택 항목 찾음'
        if ($templateItem) {
            $templateItem.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        }
        Start-Sleep -Milliseconds 500

        # MP4 추가
        $addButton = Find-ByName $win '추가' ([System.Windows.Automation.ControlType]::Button)
        Invoke-Required $win $addButton '미디어 추가'
        Submit-FileDialog $win $mp4 'MP4 열기'
        $assets = Wait-For { if ((Get-AssetItems $win).Count -ge 1) { Get-AssetItems $win } }
        Check ($null -ne $assets -and $assets.Count -eq 1) 'MP4 UI 가져오기'
        Check-Animation $win 'MP4 미리보기 재생'

        # MP4 제거 후 GIF 추가
        $assets = Get-AssetItems $win
        $assets[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $removeButton = Find-ByName $win '제거' ([System.Windows.Automation.ControlType]::Button)
        Invoke-Required $win $removeButton '미디어 제거'
        Start-Sleep -Milliseconds 300
        $addButton = Find-ByName $win '추가' ([System.Windows.Automation.ControlType]::Button)
        Invoke-Required $win $addButton '미디어 추가'
        Submit-FileDialog $win $gif 'GIF 열기'
        $assets = Wait-For { if ((Get-AssetItems $win).Count -ge 1) { Get-AssetItems $win } }
        Check ($null -ne $assets -and $assets.Count -eq 1 -and $assets[0].Current.Name -like '*.gif') 'GIF UI 가져오기'
        Check-Animation $win 'GIF 미리보기 프레임 재생'

        # 프로젝트 저장 + .scr 내보내기
        Invoke-Required $win (Find-ById $win 'SaveButton' ([System.Windows.Automation.ControlType]::Button)) '저장'
        Submit-FileDialog $win $projectPath '프로젝트 저장'
        Check (Test-Path $projectPath) '미디어 포함 프로젝트 저장'

        Invoke-Required $win (Find-ById $win 'ExportButton' ([System.Windows.Automation.ControlType]::Button)) '내보내기'
        Submit-FileDialog $win $exportPath '내보내기'
        $exported = Wait-For { if (Test-Path $exportPath) { Get-Item $exportPath } } 30000
        Check ($null -ne $exported) '미디어 포함 .scr 내보내기'

        if ($exported) {
            $fs = [IO.File]::OpenRead($exportPath)
            try {
                $footer = [byte[]]::new(16)
                [void]$fs.Seek(-16, [IO.SeekOrigin]::End)
                [void]$fs.ReadExactly($footer, 0, 16)
                $magic = [Text.Encoding]::ASCII.GetString($footer, 0, 8)
                $length = [BitConverter]::ToInt64($footer, 8)
                if ($magic -ne 'WSSCRAFT' -or $length -le 0 -or $length -ge $fs.Length - 16) {
                    throw "잘못된 .scr 푸터: magic=$magic length=$length"
                }
                [void]$fs.Seek(-(16 + $length), [IO.SeekOrigin]::End)
                $package = [byte[]]::new($length)
                [void]$fs.ReadExactly($package, 0, $package.Length)
                $zip = [IO.Compression.ZipArchive]::new([IO.MemoryStream]::new($package), [IO.Compression.ZipArchiveMode]::Read)
                $entries = @($zip.Entries | ForEach-Object { $_.FullName })
                Check ($entries -contains 'config.json') '내보낸 패키지 설정 확인'
                Check (@($entries | Where-Object { $_ -like 'assets/*.gif' }).Count -eq 1) '내보낸 패키지에 GIF 자산 포함'
                $zip.Dispose()
            }
            finally { $fs.Dispose() }

            $logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
            $before = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
            $psi = [Diagnostics.ProcessStartInfo]::new($exportPath)
            $psi.Arguments = '/s'
            $psi.UseShellExecute = $false
            $runtime = [Diagnostics.Process]::Start($psi)
            Start-Sleep -Milliseconds 700
            $alive = -not $runtime.HasExited
            if ($alive) { Stop-Process -Id $runtime.Id -Force }
            $after = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
            Check $alive '미디어 포함 독립형 .scr 기동'
            Check ($before -eq $after) '미디어 재생 중 오류 로그 없음'
        }
    }
    finally {
        if ($proc -and -not $proc.HasExited) {
            $proc.CloseMainWindow() | Out-Null
            Start-Sleep -Milliseconds 600
            if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
        }
    }
}
catch {
    Write-Host "FAIL  예외: $($_.Exception.Message)"
    $failures.Add('예외 없이 완료')
}
finally {
    if ($hadActive -and (Test-Path $activeBackup)) { Copy-Item $activeBackup $activeProject -Force }
    elseif (-not $hadActive) { Remove-Item $activeProject -Force -ErrorAction SilentlyContinue }
    foreach ($file in @($projectPath, $exportPath, $activeBackup)) {
        Remove-Item $file -Force -ErrorAction SilentlyContinue
    }
}

if ($failures.Count -gt 0) { Write-Host "실패: $($failures.Count)건"; exit 1 }
Write-Host '미디어 실사용 검증 통과'
exit 0
