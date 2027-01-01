#requires -Version 7.0
<#!
    색상 선택 창의 원형 팔레트를 UI Automation으로 실제 조작하여 검증한다.
      1. 편집기에서 '배경색 선택'을 열고 원형 팔레트·빠른 색상 링 표시 확인
      2. 원 안쪽을 눌러 채도/색조가 HEX에 반영되고, 바깥 고리에서 색조가 바뀌는지 확인
      3. 원형 빠른 색상과 밝기 슬라이더가 HEX를 갱신하는지 확인
      4. 확인을 누르면 편집기 색상 값이 실제로 바뀌는지 확인
    외부 서비스에 요청하지 않으며 편집기 종료 후 오류 로그를 확인한다.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class WsscColorNative
{
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    public static void Click(int x, int y)
    {
        SetCursorPos(x, y);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }
}
'@

$failures = [System.Collections.Generic.List[string]]::new()
function Check([bool]$condition, [string]$name) {
    Write-Host ("{0}  {1}" -f $(if ($condition) { 'PASS' } else { 'FAIL' }), $name)
    if (-not $condition) { $failures.Add($name) }
}
function Wait-For([scriptblock]$predicate, [int]$timeoutMs = 15000, [int]$intervalMs = 200) {
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    while ($deadline.ElapsedMilliseconds -lt $timeoutMs) {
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
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $name),
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $controlType))
    return $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}
function Get-Value($element) {
    return $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
}
function Set-Range($element, [double]$value) {
    $element.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue($value)
}
function Get-Hex($dialog) {
    return Get-Value (Find-ById $dialog 'ColorHexBox' ([System.Windows.Automation.ControlType]::Edit))
}

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
$installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
$installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
$exe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
$logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
$logBefore = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
$proc = $null

try {
    Check (Test-Path $exe) '설치된 편집기 존재'
    if (-not (Test-Path $exe)) { throw '설치된 편집기가 없습니다.' }

    $proc = Start-Process -FilePath $exe -PassThru
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $win = Wait-For {
        $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond) | Select-Object -First 1
    } 15000
    Check ($null -ne $win) '편집기 창 표시'
    if ($null -eq $win) { throw '편집기 창이 표시되지 않았습니다.' }

    # 배경색 옵션의 '선택' 버튼으로 색상 선택 창을 연다.
    $colorButton = Find-ById $win 'OptionBackgroundColorButton' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $colorButton) '배경색 선택 버튼에 자동화 ID 부여'
    if ($null -eq $colorButton) { throw '배경색 선택 버튼을 찾을 수 없습니다.' }
    $colorButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

    $dialogCond = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, '색상 선택'),
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Window))
    $dialog = Wait-For {
        $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Children,
            [System.Windows.Automation.AndCondition]::new($dialogCond, $pidCond))
        if ($null -eq $found) { $found = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $dialogCond) }
        return $found
    } 10000
    Check ($null -ne $dialog) '색상 선택 창 표시'
    if ($null -eq $dialog) { throw '색상 선택 창이 표시되지 않았습니다.' }

    $wheel = Find-ById $dialog 'ColorWheel'
    Check ($null -ne $wheel) '원형 팔레트 표시'
    if ($null -eq $wheel) { throw '원형 팔레트를 찾을 수 없습니다.' }
    $presetHexes = @('F44336', 'FF9800', 'FFEB3B', '4CAF50', '00BCD4', '2196F3', '9C27B0', 'E91E63')
    $presetCount = @($presetHexes | Where-Object {
        $null -ne (Find-ById $dialog ('Preset' + $_) ([System.Windows.Automation.ControlType]::Button))
    }).Count
    Check ($presetCount -eq 8) "원형 빠른 색상 8종 표시 (실제 ${presetCount}개)"

    $initialHex = Get-Hex $dialog
    Check ($initialHex -match '^#([0-9A-F]{8})$') "초기 HEX 표시 ($initialHex)"

    [WsscColorNative]::SetForegroundWindow([IntPtr]$dialog.Current.NativeWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 200
    $rect = $wheel.Current.BoundingRectangle
    $cx = [int]($rect.X + $rect.Width / 2)
    $cy = [int]($rect.Y + $rect.Height / 2)
    $radius = [int]($rect.Width / 2)

    # 안쪽 원 오른쪽: 채도가 높은 빨강 계열이 되어야 한다.
    [WsscColorNative]::Click($cx + [int]($radius * 0.52), $cy)
    Start-Sleep -Milliseconds 200
    $discHex = Get-Hex $dialog
    $discR = [Convert]::ToInt32($discHex.Substring(3, 2), 16)
    $discG = [Convert]::ToInt32($discHex.Substring(5, 2), 16)
    $discB = [Convert]::ToInt32($discHex.Substring(7, 2), 16)
    Check ($discHex -ne $initialHex -and $discR -gt $discG -and $discR -gt $discB) `
        "원 안쪽 선택이 채도와 색조에 반영됨 ($discHex)"

    # 바깥 고리 위쪽: 색조 90도(초록 계열)로 바뀌어야 한다.
    [WsscColorNative]::Click($cx, $cy - [int]($radius * 0.85))
    Start-Sleep -Milliseconds 200
    $ringHex = Get-Hex $dialog
    $ringR = [Convert]::ToInt32($ringHex.Substring(3, 2), 16)
    $ringG = [Convert]::ToInt32($ringHex.Substring(5, 2), 16)
    $ringB = [Convert]::ToInt32($ringHex.Substring(7, 2), 16)
    Check ($ringHex -ne $discHex -and $ringG -gt $ringR -and $ringG -gt $ringB) `
        "바깥 고리 선택이 색조에 반영됨 ($ringHex)"

    $preset = Find-ById $dialog 'Preset00BCD4' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $preset) '원형 빠른 색상 버튼 표시'
    if ($preset) {
        $preset.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Milliseconds 200
        Check ((Get-Hex $dialog) -eq '#FF00BCD4') '빠른 색상 선택이 HEX에 반영됨'
    }

    $valueSlider = Find-ById $dialog 'ColorValueSlider' ([System.Windows.Automation.ControlType]::Slider)
    Check ($null -ne $valueSlider) '밝기 슬라이더 표시'
    if ($valueSlider) {
        Set-Range $valueSlider 50
        Start-Sleep -Milliseconds 200
        $dimHex = Get-Hex $dialog
        Check ($dimHex -ne '#FF00BCD4' -and $dimHex -match '^#FF[0-9A-F]{6}$') `
            "밝기 조정이 팔레트 색에 반영됨 ($dimHex)"
    }

    $okButton = Find-ByName $dialog '확인' ([System.Windows.Automation.ControlType]::Button)
    if ($null -eq $okButton) { throw '확인 버튼을 찾을 수 없습니다.' }
    $chosen = Get-Hex $dialog
    $okButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

    $field = Wait-For {
        $element = Find-ById $win 'OptionBackgroundColor' ([System.Windows.Automation.ControlType]::Edit)
        if ($element -and (Get-Value $element) -eq $chosen) { $element }
    } 8000
    Check ($null -ne $field) "선택한 색이 편집기에 적용됨 ($chosen)"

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
Write-Host '원형 팔레트 검증 통과'
exit 0
