#requires -Version 7.0
<#!
    절차적 3D 템플릿 3종을 실제 편집기에서 선택하고, 옵션 표시와 미리보기
    프레임 변화를 확인한 뒤 3D 설정이 들어간 독립형 .scr 실행을 검증한다.
    Windows 적용(레지스트리 변경)은 하지 않는다.
#>
[CmdletBinding()]
param(
    [string]$OutputPath = (Join-Path ([IO.Path]::GetTempPath()) 'wssc_ui_verify\ThreeD.scr')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class ThreeDNative
{
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    public static IntPtr Find(uint targetPid, string titlePart)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == targetPid)
            {
                var text = new StringBuilder(512);
                GetWindowText(h, text, text.Capacity);
                if (text.ToString().Contains(titlePart)) { found = h; return false; }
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
function Invoke-Required($parent, [string]$id, [string]$description) {
    $element = Find-ById $parent $id ([System.Windows.Automation.ControlType]::Button)
    if ($null -eq $element) { throw "$description 버튼을 찾을 수 없습니다." }
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Get-FileEdit($parent) {
    $edit = Find-ById $parent '1148' ([System.Windows.Automation.ControlType]::Edit)
    if ($null -eq $edit) { $edit = Find-ById $parent '1001' ([System.Windows.Automation.ControlType]::Edit) }
    return $edit
}
function Set-Value($element, [string]$value) {
    $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
}
function Submit-FileDialog($parent, [string]$path, [string]$description) {
    $edit = Wait-For { Get-FileEdit $parent }
    if ($null -eq $edit) { throw "$description 대화상자가 열리지 않았습니다." }
    Set-Value $edit $path
    Invoke-Required $parent '1' "$description 확인"
    $closed = Wait-For { $null -eq (Get-FileEdit $parent) }
    if (-not $closed) { throw "$description 대화상자가 닫히지 않았습니다." }
}
function Get-Shot([IntPtr]$handle) {
    $rect = [ThreeDNative+RECT]::new()
    [void][ThreeDNative]::GetWindowRect($handle, [ref]$rect)
    $width = [Math]::Max(1, $rect.Right - $rect.Left)
    $height = [Math]::Max(1, $rect.Bottom - $rect.Top)
    $bitmap = [System.Drawing.Bitmap]::new($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $hdc = $graphics.GetHdc()
        try { [void][ThreeDNative]::PrintWindow($handle, $hdc, 2) }
        finally { $graphics.ReleaseHdc($hdc) }
        $stream = [IO.MemoryStream]::new()
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        return [Convert]::ToBase64String($stream.ToArray())
    }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
}
function Select-Template($list, [string]$name) {
    $items = $list.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem))
    foreach ($item in $items) {
        if ($item.Current.Name -like "*$name*") {
            $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            return $true
        }
    }
    return $false
}

$OutputPath = [IO.Path]::GetFullPath($OutputPath)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($OutputPath)) | Out-Null
if (Test-Path $OutputPath) { Remove-Item $OutputPath -Force }

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
$installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
$installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
$exe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
$logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
$logBefore = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
$editor = $null
$runtime = $null

try {
    Check (Test-Path $exe) '설치된 편집기 존재'
    if (-not (Test-Path $exe)) { throw '설치된 편집기가 없습니다.' }
    $editor = Start-Process -FilePath $exe -PassThru
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $editor.Id)
    $win = Wait-For {
        $windows = @($root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond))
        $windows | Where-Object { $_.Current.Name -like '*AhBiYout Screen SaverCraft*' } | Select-Object -First 1
    }
    Check ($null -ne $win) '편집기 창 표시'
    if ($null -eq $win) { throw '편집기 창이 표시되지 않았습니다.' }
    $handle = [ThreeDNative]::Find([uint32]$editor.Id, 'AhBiYout Screen SaverCraft')
    Check ($handle -ne [IntPtr]::Zero) '편집기 창 핸들 확보'

    $list = Find-ById $win 'TemplateList' ([System.Windows.Automation.ControlType]::List)
    Check ($null -ne $list) '템플릿 목록 표시'
    if ($null -eq $list) { throw '템플릿 목록을 찾을 수 없습니다.' }

    $cases = @(
        @{ Name = '3D 도형'; Label = '표현 방식' },
        @{ Name = '3D 은하'; Label = '나선팔 수' },
        @{ Name = '3D 파티클'; Label = '입자 방식' }
    )
    foreach ($case in $cases) {
        $selected = Select-Template $list $case.Name
        Check $selected "$($case.Name) 템플릿 선택"
        $label = Wait-For { Find-ByName $win $case.Label ([System.Windows.Automation.ControlType]::Text) } 8000
        Check ($null -ne $label) "$($case.Name) 전용 옵션 표시 ($($case.Label))"
        Start-Sleep -Milliseconds 600
        $first = Get-Shot $handle
        Start-Sleep -Milliseconds 900
        $second = Get-Shot $handle
        Check ($first -ne $second) "$($case.Name) 미리보기 프레임 변화"
    }

    # 내보낼 설정은 3D 도형으로 고정한다.
    Check (Select-Template $list '3D 도형') '내보내기용 3D 도형 재선택'
    Start-Sleep -Milliseconds 400
    Invoke-Required $win 'ExportButton' '.scr 내보내기'
    Submit-FileDialog $win $OutputPath '.scr 내보내기'
    $exported = Wait-For { if (Test-Path $OutputPath) { Get-Item $OutputPath } } 30000
    Check ($null -ne $exported -and $exported.Length -gt 50MB) '3D 설정이 담긴 독립형 .scr 내보내기'
    if ($exported) {
        $stream = [IO.File]::OpenRead($OutputPath)
        try {
            $footer = [byte[]]::new(16)
            [void]$stream.Seek(-16, [IO.SeekOrigin]::End)
            [void]$stream.ReadExactly($footer, 0, 16)
            $magic = [Text.Encoding]::ASCII.GetString($footer, 0, 8)
            $packageLength = [BitConverter]::ToInt64($footer, 8)
            Check ($magic -eq 'WSSCRAFT' -and $packageLength -gt 100) '3D .scr 푸터와 패키지 확인'
        }
        finally { $stream.Dispose() }
    }

    # 내보낸 파일이 편집기 설치본 없이 자체 실행되는지 확인한다.
    $psi = [Diagnostics.ProcessStartInfo]::new($OutputPath)
    $psi.UseShellExecute = $false
    $psi.ArgumentList.Add('/s')
    $runtime = [Diagnostics.Process]::Start($psi)
    Start-Sleep -Seconds 2
    Check (-not $runtime.HasExited) '내보낸 3D .scr 독립 실행'
    if (-not $runtime.HasExited) { Stop-Process -Id $runtime.Id -Force; $runtime.WaitForExit(5000) | Out-Null }

    $logAfter = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
    Check ($logBefore -eq $logAfter) '3D 실행 중 오류 로그 없음'
}
catch {
    Write-Host "FAIL  예외: $($_.Exception.Message)"
    $failures.Add('예외 없이 완료')
}
finally {
    if ($runtime -and -not $runtime.HasExited) { Stop-Process -Id $runtime.Id -Force }
    if ($editor -and -not $editor.HasExited) {
        $editor.CloseMainWindow() | Out-Null
        Start-Sleep -Milliseconds 600
        if (-not $editor.HasExited) { Stop-Process -Id $editor.Id -Force }
    }
}

if ($failures.Count -gt 0) { Write-Host "실패: $($failures.Count)건"; exit 1 }
Write-Host '3D 실사용 검증 통과'
exit 0
