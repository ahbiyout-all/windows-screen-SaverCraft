#requires -Version 7.0
<#!
    편집기 UI를 UI Automation으로 실제 조작하여 다음을 검증한다.
      1. 샘플 프로젝트 열기
      2. '.scr 내보내기' 버튼으로 독립형 .scr 생성
      3. 'Windows에 적용' 버튼으로 HKCU 레지스트리 변경
      4. '적용 해제' 버튼으로 해제
    레지스트리는 검증 전 상태로 반드시 복원한다.
#>
[CmdletBinding()]
param(
    [string]$ProjectPath = (Join-Path $PSScriptRoot '..\..\samples\버블.ssproj'),
    [string]$OutputPath = (Join-Path ([IO.Path]::GetTempPath()) 'wssc_ui_verify\UIExport.scr')
)

$ErrorActionPreference = 'Stop'
if (Test-Path $OutputPath) { Remove-Item $OutputPath -Force }
$outDir = Split-Path $OutputPath -Parent
if (-not (Test-Path $outDir)) { [IO.Directory]::CreateDirectory($outDir) | Out-Null }
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class WsscNative
{
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam,
        uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint flags);

    public static IntPtr Find(uint targetPid, string title) => FindExcept(targetPid, title, IntPtr.Zero);
    public static IntPtr FindExcept(uint targetPid, string title, IntPtr excludeHandle)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (h == excludeHandle) return true;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == targetPid)
            {
                var text = new StringBuilder(512);
                GetWindowText(h, text, text.Capacity);
                if (text.ToString() == title) { found = h; return false; }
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
function Wait-For([scriptblock]$predicate, [int]$timeoutMs = 12000, [int]$intervalMs = 200) {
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
    $found = $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    if ($found) { return $found }
    # ToolBar 오버플로(좁은 창/높은 DPI)로 접힌 컨트롤은 팝업을 열어야 UIA 트리에 나타난다.
    try {
        $overflowCond = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'OverflowButton'),
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button))
        $overflow = $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $overflowCond)
        if ($overflow) {
            $toggle = $overflow.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
            if ($toggle.Current.ToggleState -ne [System.Windows.Automation.ToggleState]::On) {
                $toggle.Toggle()
                Start-Sleep -Milliseconds 150
            }
            $found = $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
            if ($found) { return $found }
        }
    } catch { }
    return $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}
function Invoke-Required($parent, [string]$id, [string]$description) {
    $element = Find-ById $parent $id ([System.Windows.Automation.ControlType]::Button)
    if ($null -eq $element) { throw "$description 버튼을 찾을 수 없습니다." }
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Get-FileEdit($parent) {
    # 파일 대화상자의 '파일 이름' 입력란: 열기=1148, 저장=1001
    $edit = Find-ById $parent '1148' ([System.Windows.Automation.ControlType]::Edit)
    if ($null -eq $edit) { $edit = Find-ById $parent '1001' ([System.Windows.Automation.ControlType]::Edit) }
    return $edit
}
function Set-Value($element, [string]$value) {
    if ($null -eq $element) { throw '입력 요소를 찾을 수 없습니다.' }
    $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
}
function Get-Value($element) {
    return $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
}
function Submit-FileDialog($parent, [string]$buttonId, [string]$path, [string]$description) {
    # 첫 실행 직후에는 단추 클릭이 UI 스레드 초기화와 겹쳐 무시될 수 있어 몇 번 다시 시도한다.
    $edit = $null
    for ($attempt = 0; $attempt -lt 3 -and $null -eq $edit; $attempt++) {
        $edit = Get-FileEdit $parent
        if ($null -ne $edit) { break }
        Invoke-Required $parent $buttonId $description
        $edit = Wait-For { Get-FileEdit $parent } 8000
    }
    if ($null -eq $edit) { throw "$description 대화상자가 열리지 않았습니다." }
    Set-Value $edit $path
    Invoke-Required $parent '1' "$description 확인"
    $closed = Wait-For { $null -eq (Get-FileEdit $parent) }
    if (-not $closed) { throw "$description 대화상자가 닫히지 않았습니다. (경로 확인: $path)" }
}

$ProjectPath = [IO.Path]::GetFullPath($ProjectPath)
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($OutputPath)) | Out-Null

# 레지스트리 스냅샷 (값 + 형식 + 존재 여부)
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

$logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
$logBefore = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
$installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
$installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
$exe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
$proc = $null

try {
    Check (Test-Path $ProjectPath) '샘플 프로젝트 존재'
    Check (Test-Path $exe) '설치된 편집기 존재'

    $proc = Start-Process -FilePath $exe -PassThru
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $win = Wait-For {
        $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond) | Select-Object -First 1
    } 15000
    Check ($null -ne $win) '편집기 창 표시'
    if ($null -eq $win) { throw '편집기 창이 표시되지 않았습니다.' }
    $editorHandleValue = [int64]$win.Current.NativeWindowHandle
    $editorHandle = [IntPtr]$editorHandleValue

    # 0. 창 하단 푸터에 제작자·공식 채널·소속사 정보가 항상 보여야 한다.
    $footerText = Find-ById $win 'DeveloperFooterText' ([System.Windows.Automation.ControlType]::Text)
    Check ($null -ne $footerText) '하단 개발자 푸터 표시'
    if ($footerText) {
        $footerName = $footerText.Current.Name
        Check ($footerName -match 'AhBiYout' -and $footerName -match 'AhBiYout-all' -and
            $footerName -match 'ahbiyoutvibe' -and $footerName -match '청운정보시스템') `
            '하단 푸터에 제작자·공식 채널·소속사 표시'
    }
    else {
        Check $false '하단 푸터에 제작자·공식 채널·소속사 표시'
    }

    # 0-1. Windows 화면 보호기 목록 등록·제거 컨트롤이 상태 표시줄에 있어야 한다.
    #      실제 등록은 관리자 권한(UAC) 확인이 필요하므로 자동 검증에서는 표시만 확인한다.
    $versionText = Find-ById $win 'AppVersionText' ([System.Windows.Automation.ControlType]::Text)
    $updateButton = Find-ById $win 'UpdateButton' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $versionText -and $versionText.Current.Name -match '^v\d+\.\d+\.\d+$') '하단 앱 버전 표시'
    Check ($null -ne $updateButton) '업데이트 버튼 표시'

    $registrationText = Find-ById $win 'RegistrationText' ([System.Windows.Automation.ControlType]::Text)
    Check ($null -ne $registrationText -and $registrationText.Current.Name -match '화면 보호기 목록') `
        '상태 표시줄에 화면 보호기 목록 등록 상태 표시'
    $registerButton = Find-ById $win 'RegisterButton' ([System.Windows.Automation.ControlType]::Button)
    $unregisterButton = Find-ById $win 'UnregisterButton' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $registerButton -and $null -ne $unregisterButton -and
        $registerButton.Current.Name -match '등록|Register' -and $unregisterButton.Current.Name -match '제거|해제|Unregister') `
        '화면 보호기 목록 등록·제거 버튼 표시'

    # 0-2. 등록 제거는 목록 창에서 항목을 골라 지운다. 실제 등록은 관리자 권한이 필요하므로
    #      목록 창이 열리는지, 이 앱 항목만 보여 주는지, Windows 기본 화면보호기가 빠지는지 확인하고 닫는다.
    if ($unregisterButton) {
        $unregisterButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $dialogHandle = Wait-For {
            $h = [WsscNative]::Find([uint32]$proc.Id, '등록된 화면 보호기 관리')
            if ($h -ne [IntPtr]::Zero) { $h }
        }
        Check ($null -ne $dialogHandle) '등록 제거 목록 창 열림'
        if ($dialogHandle) {
            $dialog = [System.Windows.Automation.AutomationElement]::FromHandle($dialogHandle)
            $summary = Find-ById $dialog 'RegisteredSummaryText' ([System.Windows.Automation.ControlType]::Text)
            $list = Find-ById $dialog 'RegisteredList' ([System.Windows.Automation.ControlType]::List)
            $removeSelected = Find-ById $dialog 'RemoveSelectedButton' ([System.Windows.Automation.ControlType]::Button)
            $selectAll = Find-ById $dialog 'SelectAllButton' ([System.Windows.Automation.ControlType]::Button)
            $applySelected = Find-ById $dialog 'ApplySelectedButton' ([System.Windows.Automation.ControlType]::Button)
            $refreshList = Find-ById $dialog 'RefreshButton' ([System.Windows.Automation.ControlType]::Button)
            $searchBox = Find-ById $dialog 'RegisteredSearchBox' ([System.Windows.Automation.ControlType]::Edit)
            $sortBox = Find-ById $dialog 'RegisteredSortBox' ([System.Windows.Automation.ControlType]::ComboBox)
            $openSettings = Find-ById $dialog 'OpenSettingsButton' ([System.Windows.Automation.ControlType]::Button)
            $closeDialog = Find-ById $dialog 'CloseButton' ([System.Windows.Automation.ControlType]::Button)
            Check ($null -ne $summary -and $summary.Current.Name -match '등록된 항목') `
                '등록 제거 목록 요약 표시'
            Check ($null -ne $list -and $null -ne $removeSelected -and $null -ne $selectAll) `
                '등록 제거 목록·선택 제거·모두 선택 표시'
            Check ($null -ne $applySelected -and $null -ne $refreshList -and $null -ne $searchBox -and
                $null -ne $sortBox -and $null -ne $openSettings) `
                '등록 목록 검색·정렬·적용·새로 고침·Windows 설정 표시'
            $listItems = @()
            if ($list) {
                $listItems = @($list.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                    [System.Windows.Automation.PropertyCondition]::new(
                        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                        [System.Windows.Automation.ControlType]::ListItem)))
            }
            $builtInVisible = $false
            foreach ($item in $listItems) {
                foreach ($builtIn in 'Mystify', 'Bubbles', 'PhotoScreensaver', 'Ribbons', 'scrnsave', 'ssText3d') {
                    if ($item.Current.Name -match [regex]::Escape($builtIn)) { $builtInVisible = $true }
                }
            }
            Check (-not $builtInVisible) 'Windows 기본 화면보호기는 제거 목록에서 제외'
            if ($closeDialog) {
                $closeDialog.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            }
            $closed = Wait-For {
                ([WsscNative]::Find([uint32]$proc.Id, '등록된 화면 보호기 관리')) -eq [IntPtr]::Zero
            }
            Check $closed '등록 제거 목록 창 닫힘'
        }
        else {
            Check $false '등록 제거 목록 요약 표시'
            Check $false '등록 제거 목록·선택 제거·모두 선택 표시'
            Check $false '등록 목록 검색·정렬·적용·새로 고침·Windows 설정 표시'
            Check $false 'Windows 기본 화면보호기는 제거 목록에서 제외'
            Check $false '등록 제거 목록 창 닫힘'
        }
    }

    # 1. 프로젝트 열기
    Submit-FileDialog $win 'OpenButton' $ProjectPath '열기'
    $nameBox = Wait-For {
        $box = Find-ById $win 'NameBox'
        if ($box -and (Get-Value $box) -eq '버블') { $box }
    }
    Check ($null -ne $nameBox) '샘플 프로젝트 열림 (이름=버블)'

    # 1-0. 템플릿 프리셋을 실제로 펼쳐 선택할 수 있어야 한다.
    $presetCombo = Find-ById $win 'PresetCombo' ([System.Windows.Automation.ControlType]::ComboBox)
    Check ($null -ne $presetCombo) '템플릿 프리셋 선택형 표시'
    if ($null -eq $presetCombo) {
        Check $false '프리셋 3종 목록 표시'
        Check $false '프리셋 선택값 변경 반영'
    }
    else {
        try {
            $presetCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            $presetItems = @($presetCombo.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [System.Windows.Automation.ControlType]::ListItem)))
            Check ($presetItems.Count -ge 3) "프리셋 3종 목록 표시 ($($presetItems.Count)개)"
            $selectionPattern = [System.Windows.Automation.SelectionPattern]::Pattern
            $beforePreset = @($presetCombo.GetCurrentPattern($selectionPattern).Current.GetSelection())
            $beforeName = if ($beforePreset.Count -gt 0) { $beforePreset[0].Current.Name } else { '' }
            if ($presetItems.Count -ge 3) {
                $presetItems[1].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            }
            $presetCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
            $afterPreset = @($presetCombo.GetCurrentPattern($selectionPattern).Current.GetSelection())
            $afterName = if ($afterPreset.Count -gt 0) { $afterPreset[0].Current.Name } else { '' }
            Check ($afterName -ne '' -and $afterName -ne $beforeName) '프리셋 선택값 변경 반영'
            if ($presetItems.Count -ge 3) {
                $presetColor = Wait-For {
                    $box = Find-ById $win 'OptionPrimaryColor' ([System.Windows.Automation.ControlType]::Edit)
                    if ($box -and (Get-Value $box) -eq '#4FC3F7') { $box }
                } 5000
                Check ($null -ne $presetColor) '프리셋이 색상 옵션도 함께 적용'
            }
        }
        catch {
            Check $false '프리셋 3종 목록 표시'
            Check $false '프리셋 선택값 변경 반영'
        }
    }

    # 1-0b. 1.15.0 신규 옵션 컨트롤이 자동화 ID로 노출되고 값 변경이 반영되어야 한다.
    $depthSlider = Find-ById $win 'OptionBubbleDepth' ([System.Windows.Automation.ControlType]::Slider)
    $bloomSlider = Find-ById $win 'OptionBloom' ([System.Windows.Automation.ControlType]::Slider)
    Check ($null -ne $depthSlider -and $null -ne $bloomSlider) '신규 옵션 슬라이더 자동화 ID 노출'
    if ($depthSlider) {
        try {
            $range = $depthSlider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
            $range.SetValue(3)
            Check ([math]::Round($range.Current.Value) -eq 3) '깊이 층 슬라이더 값 변경 반영'
        }
        catch { Check $false '깊이 층 슬라이더 값 변경 반영' }
    }
    else { Check $false '깊이 층 슬라이더 값 변경 반영' }

    # 1-0c. 옵션 패널 랜덤 주사위는 클릭할 때마다 새 조합을 적용하되 잠금은 유지한다.
    $randomizeButton = Find-ById $win 'RandomizeButton' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $randomizeButton) '옵션 랜덤 주사위 버튼 표시'
    $resetDefaultsButton = Find-ById $win 'ResetDefaultsButton' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $resetDefaultsButton) '기본값 버튼 표시'
    if ($randomizeButton) {
        try {
            $countSlider = Find-ById $win 'OptionCount' ([System.Windows.Automation.ControlType]::Slider)
            if ($null -eq $countSlider) { throw 'OptionCount 슬라이더를 찾을 수 없습니다.' }
            $countRange = $countSlider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
            $countBefore = [math]::Round($countRange.Current.Value)
            $lockCheck = Find-ById $win 'OptionLockOnExit' ([System.Windows.Automation.ControlType]::CheckBox)
            $lockBefore = if ($lockCheck) {
                $lockCheck.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
            } else { $null }

            $randomizeButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $countSliderAfter = Wait-For {
                $element = Find-ById $win 'OptionCount' ([System.Windows.Automation.ControlType]::Slider)
                if ($null -eq $element) { return }
                $range = $element.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
                $value = [math]::Round($range.Current.Value)
                if ($value -ne $countBefore) { $element }
            } 5000
            if ($null -eq $countSliderAfter) { throw '랜덤 주사위 후 OptionCount 값이 바뀌지 않았습니다.' }
            $countRangeAfter = $countSliderAfter.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
            $countAfter = [math]::Round($countRangeAfter.Current.Value)
            Check ($countAfter -ne $countBefore) '랜덤 주사위 클릭으로 옵션 값 변경'

            if ($lockCheck -and $null -ne $lockBefore) {
                $lockAfter = Find-ById $win 'OptionLockOnExit' ([System.Windows.Automation.ControlType]::CheckBox)
                $lockStateAfter = $lockAfter.GetCurrentPattern(
                    [System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
                Check ($lockStateAfter -eq $lockBefore) '랜덤 주사위가 종료 시 잠금 설정 보존'
            }
            else { Check $false '랜덤 주사위가 종료 시 잠금 설정 보존' }

            # 같은 버튼을 다시 굴려도 현재 조합과 다른 새 조합을 받아야 한다.
            $beforeSecond = $countAfter
            # 새로 찾은 버튼 참조를 사용해 WPF 컨트롤 재구성 뒤에도 안전하게 다시 호출한다.
            $randomizeButton = Find-ById $win 'RandomizeButton' ([System.Windows.Automation.ControlType]::Button)
            $randomizeButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $countSliderAfter = Wait-For {
                $element = Find-ById $win 'OptionCount' ([System.Windows.Automation.ControlType]::Slider)
                if ($null -eq $element) { return }
                $range = $element.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
                $value = [math]::Round($range.Current.Value)
                if ($value -ne $beforeSecond) { $element }
            } 5000
            if ($null -eq $countSliderAfter) { throw '재클릭 후 OptionCount 값이 바뀌지 않았습니다.' }
            $countRangeAfter = $countSliderAfter.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
            $countSecond = [math]::Round($countRangeAfter.Current.Value)
            Check ($countSecond -ne $beforeSecond) '랜덤 주사위 재클릭으로 새로운 옵션'

            # 기본값 버튼은 현재 개수를 새 프로젝트 기본값(160)으로 되돌려야 한다.
            $resetDefaultsButton = Find-ById $win 'ResetDefaultsButton' ([System.Windows.Automation.ControlType]::Button)
            if ($null -eq $resetDefaultsButton) { throw '기본값 버튼을 찾을 수 없습니다.' }
            $countBeforeReset = Find-ById $win 'OptionCount' ([System.Windows.Automation.ControlType]::Slider)
            if ($null -eq $countBeforeReset) { throw '기본값 확인용 OptionCount를 찾을 수 없습니다.' }
            $countBeforeReset.GetCurrentPattern(
                [System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(321)
            $resetDefaultsButton.GetCurrentPattern(
                [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $countAfterReset = Wait-For {
                $element = Find-ById $win 'OptionCount' ([System.Windows.Automation.ControlType]::Slider)
                if ($null -eq $element) { return }
                $range = $element.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
                if ([math]::Round($range.Current.Value) -eq 160) { $element }
            } 5000
            Check ($null -ne $countAfterReset) '기본값 버튼으로 옵션 되돌림'

            if ($lockCheck -and $null -ne $lockBefore) {
                $lockAfterReset = Find-ById $win 'OptionLockOnExit' ([System.Windows.Automation.ControlType]::CheckBox)
                $lockStateAfterReset = $lockAfterReset.GetCurrentPattern(
                    [System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
                Check ($lockStateAfterReset -eq $lockBefore) '기본값 버튼이 종료 시 잠금 설정 보존'
            }
            else { Check $false '기본값 버튼이 종료 시 잠금 설정 보존' }

            # 랜덤 제외: 개수를 제외로 체크하면 주사위를 굴려도 개수는 유지된다.
            $excludeExpander = Wait-For {
                Find-ById $win 'RandomExcludeExpander'
            } 5000
            Check ($null -ne $excludeExpander) '랜덤 제외 옵션 영역 표시'
            if ($null -eq $excludeExpander) { throw '랜덤 제외 영역을 찾을 수 없습니다.' }
            $excludeExpander.GetCurrentPattern(
                [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            $excludeCount = Wait-For {
                Find-ById $win 'RandomExcludeCount' ([System.Windows.Automation.ControlType]::CheckBox)
            } 5000
            Check ($null -ne $excludeCount) '랜덤 제외 개수 체크박스 표시'
            if ($null -eq $excludeCount) { throw '랜덤 제외 개수 체크박스를 찾을 수 없습니다.' }
            $excludePattern = $excludeCount.GetCurrentPattern(
                [System.Windows.Automation.TogglePattern]::Pattern)
            if ($excludePattern.Current.ToggleState -ne [System.Windows.Automation.ToggleState]::On) {
                $excludePattern.Toggle()
            }
            $countBeforeExcludeRoll = [math]::Round((Find-ById $win 'OptionCount' `
                ([System.Windows.Automation.ControlType]::Slider)).GetCurrentPattern(
                [System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value)
            $randomizeButton2 = Find-ById $win 'RandomizeButton' ([System.Windows.Automation.ControlType]::Button)
            $randomizeButton2.GetCurrentPattern(
                [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $rolledHint = Wait-For {
                $hint = Find-ById $win 'PresetHint' ([System.Windows.Automation.ControlType]::Text)
                if ($hint -and $hint.Current.Name -like '*무작위 조합*') { $hint }
            } 5000
            Check ($null -ne $rolledHint) '랜덤 제외 상태에서 주사위 적용'
            $countAfterExcludeRoll = [math]::Round((Find-ById $win 'OptionCount' `
                ([System.Windows.Automation.ControlType]::Slider)).GetCurrentPattern(
                [System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value)
            Check ($countAfterExcludeRoll -eq $countBeforeExcludeRoll) '랜덤 제외한 개수는 주사위에서도 유지'
            # 이후 기본값·템플릿 흐름에 영향이 없도록 제외를 해제한다.
            $excludeCountAfter = Find-ById $win 'RandomExcludeCount' `
                ([System.Windows.Automation.ControlType]::CheckBox)
            $excludeCountAfter.GetCurrentPattern(
                [System.Windows.Automation.TogglePattern]::Pattern).Toggle()
            $excludeExpander.GetCurrentPattern(
                [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
        }
        catch {
            Check $false '랜덤 주사위 클릭으로 옵션 값 변경'
            Check $false '랜덤 주사위가 종료 시 잠금 설정 보존'
            Check $false '랜덤 주사위 재클릭으로 새로운 옵션'
            Check $false '기본값 버튼으로 옵션 되돌림'
            Check $false '기본값 버튼이 종료 시 잠금 설정 보존'
            Check $false '랜덤 제외한 개수는 주사위에서도 유지'
        }
    }
    else {
        Check $false '랜덤 주사위 클릭으로 옵션 값 변경'
        Check $false '랜덤 주사위가 종료 시 잠금 설정 보존'
        Check $false '랜덤 주사위 재클릭으로 새로운 옵션'
        Check $false '기본값 버튼으로 옵션 되돌림'
        Check $false '기본값 버튼이 종료 시 잠금 설정 보존'
        Check $false '랜덤 제외한 개수는 주사위에서도 유지'
    }

    # 1-0d. 템플릿마다 마지막 옵션값을 따로 저장하고 복귀 시 적용한다.
    try {
        $templateLock = Find-ById $win 'OptionLockOnExit' ([System.Windows.Automation.ControlType]::CheckBox)
        if ($null -eq $templateLock) { throw '템플릿 전환 확인용 잠금 옵션을 찾을 수 없습니다.' }
        $templateLockBefore = $templateLock.GetCurrentPattern(
            [System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState

        $templateList = Find-ById $win 'TemplateList'
        if ($null -eq $templateList) { throw '템플릿 목록을 찾을 수 없습니다.' }
        $templateItems = @($templateList.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem)))
        if ($templateItems.Count -lt 2) { throw '템플릿 목록 항목을 찾을 수 없습니다.' }

        $templateItems[0].GetCurrentPattern(
            [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $starSlider = Wait-For {
            Find-ById $win 'OptionCount' ([System.Windows.Automation.ControlType]::Slider)
        } 5000
        if ($null -eq $starSlider) { throw '별빛 옵션 개수를 찾을 수 없습니다.' }
        $starSlider.GetCurrentPattern(
            [System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(320)
        $starSet = Wait-For {
            $element = Find-ById $win 'OptionCount' ([System.Windows.Automation.ControlType]::Slider)
            if ($null -eq $element) { return }
            $range = $element.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
            if ([math]::Round($range.Current.Value) -eq 320) { $element }
        } 5000
        Check ($null -ne $starSet) '템플릿별 옵션 저장: 별빛 개수 변경'

        $templateList = Find-ById $win 'TemplateList'
        $templateItems = @($templateList.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem)))
        $templateItems[1].GetCurrentPattern(
            [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $bubbleSlider = Wait-For {
            $element = Find-ById $win 'OptionCount' ([System.Windows.Automation.ControlType]::Slider)
            if ($null -eq $element) { return }
            $range = $element.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
            if ([math]::Round($range.Current.Value) -eq 160) { $element }
        } 5000
        Check ($null -ne $bubbleSlider) '템플릿 전환 시 버블 옵션 복원'

        $templateList = Find-ById $win 'TemplateList'
        $templateItems = @($templateList.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem)))
        $templateItems[0].GetCurrentPattern(
            [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $starRestored = Wait-For {
            $element = Find-ById $win 'OptionCount' ([System.Windows.Automation.ControlType]::Slider)
            if ($null -eq $element) { return }
            $range = $element.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
            if ([math]::Round($range.Current.Value) -eq 320) { $element }
        } 5000
        Check ($null -ne $starRestored) '템플릿 복귀 시 별빛 옵션 복원'

        $templateList = Find-ById $win 'TemplateList'
        $templateItems = @($templateList.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem)))
        $templateItems[1].GetCurrentPattern(
            [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $templateLockAfter = Find-ById $win 'OptionLockOnExit' ([System.Windows.Automation.ControlType]::CheckBox)
        $templateLockStateAfter = $templateLockAfter.GetCurrentPattern(
            [System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
        Check ($templateLockStateAfter -eq $templateLockBefore) '템플릿 전환 시 종료 시 잠금 유지'
    }
    catch {
        Check $false '템플릿별 옵션 저장: 별빛 개수 변경'
        Check $false '템플릿 전환 시 버블 옵션 복원'
        Check $false '템플릿 복귀 시 별빛 옵션 복원'
        Check $false '템플릿 전환 시 종료 시 잠금 유지'
    }

    # 1-0e. 열두 가지 색상 테마를 풀다운에서 골라 현재 템플릿 색상에 적용한다.
    $themeCombo = Find-ById $win 'ColorThemeCombo' ([System.Windows.Automation.ControlType]::ComboBox)
    Check ($null -ne $themeCombo) '색상 테마 풀다운 표시'
    if ($themeCombo) {
        try {
            $themeCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            $themeItems = @($themeCombo.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [System.Windows.Automation.ControlType]::ListItem)))
            Check ($themeItems.Count -ge 12) "색상 테마 12종 목록 표시 ($($themeItems.Count)개)"
            $sunsetTheme = $themeItems | Where-Object { $_.Current.Name -like '*선셋 네온*' } | Select-Object -First 1
            if ($sunsetTheme) {
                $sunsetTheme.GetCurrentPattern(
                    [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            }
            $themeCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
            if ($null -eq $sunsetTheme) { throw '선셋 네온 테마 항목을 찾을 수 없습니다.' }
            $primaryAfterTheme = Wait-For {
                $box = Find-ById $win 'OptionPrimaryColor'
                if ($box -and (Get-Value $box) -eq '#FF8A65') { $box }
            } 5000
            Check ($null -ne $primaryAfterTheme) '색상 테마 선택으로 주 색상 적용'
            $lockAfterTheme = Find-ById $win 'OptionLockOnExit' ([System.Windows.Automation.ControlType]::CheckBox)
            $lockStateAfterTheme = if ($lockAfterTheme) {
                $lockAfterTheme.GetCurrentPattern(
                    [System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
            } else { $null }
            Check ($null -ne $templateLockBefore -and $lockStateAfterTheme -eq $templateLockBefore) `
                '색상 테마가 종료 시 잠금 설정 보존'
        }
        catch {
            Check $false '색상 테마 12종 목록 표시'
            Check $false '색상 테마 선택으로 주 색상 적용'
            Check $false '색상 테마가 종료 시 잠금 설정 보존'
        }
    }
    else {
        Check $false '색상 테마 12종 목록 표시'
        Check $false '색상 테마 선택으로 주 색상 적용'
        Check $false '색상 테마가 종료 시 잠금 설정 보존'
    }

    # 1-0f. 워터마크 문구를 입력하고 위치를 선택할 수 있어야 한다.
    $watermarkText = Find-ById $win 'OptionWatermarkText' ([System.Windows.Automation.ControlType]::Edit)
    Check ($null -ne $watermarkText) '워터마크 문구 입력 표시'
    $watermarkOpacity = Find-ById $win 'OptionWatermarkOpacity' ([System.Windows.Automation.ControlType]::Slider)
    Check ($null -ne $watermarkOpacity) '워터마크 불투명도 슬라이더 표시'
    $watermarkRotation = Find-ById $win 'OptionWatermarkRotation' ([System.Windows.Automation.ControlType]::Slider)
    Check ($null -ne $watermarkRotation) '워터마크 회전 슬라이더 표시'
    $watermarkMargin = Find-ById $win 'OptionWatermarkMargin' ([System.Windows.Automation.ControlType]::Slider)
    Check ($null -ne $watermarkMargin) '워터마크 여백 슬라이더 표시'
    Check ($null -ne (Find-ById $win 'OptionWatermarkBold' ([System.Windows.Automation.ControlType]::CheckBox))) `
        '워터마크 굵게 체크박스 표시'
    Check ($null -ne (Find-ById $win 'OptionWatermarkItalic' ([System.Windows.Automation.ControlType]::CheckBox))) `
        '워터마크 기울임 체크박스 표시'
    Check ($null -ne (Find-ById $win 'OptionWatermarkShadow' ([System.Windows.Automation.ControlType]::CheckBox))) `
        '워터마크 그림자 체크박스 표시'
    Check ($null -ne (Find-ById $win 'OptionWatermarkFontFamily' ([System.Windows.Automation.ControlType]::ComboBox))) `
        '워터마크 글꼴 선택형 표시'

    # 워터마크 옵션은 트리 순서상 옵션 목록의 맨 끝에 있어야 한다.
    $optionIds = @($win.FindAll(
            [System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.Condition]::TrueCondition) |
        ForEach-Object { $_.Current.AutomationId } |
        Where-Object { $_ -like 'Option*' })
    $firstWatermarkIndex = -1
    for ($i = 0; $i -lt $optionIds.Count; $i++) {
        if ($optionIds[$i] -like 'OptionWatermark*') { $firstWatermarkIndex = $i; break }
    }
    $watermarkOrderOk = $optionIds.Count -gt 0 -and $firstWatermarkIndex -ge 0
    if ($watermarkOrderOk) {
        for ($i = $firstWatermarkIndex; $i -lt $optionIds.Count; $i++) {
            if ($optionIds[$i] -notlike 'OptionWatermark*') { $watermarkOrderOk = $false; break }
        }
    }
    Check $watermarkOrderOk '워터마크 옵션이 옵션 목록 맨 끝에 정렬'
    if ($watermarkRotation) {
        try {
            $watermarkRotation.GetCurrentPattern(
                [System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(-35)
            $rotationSet = Wait-For {
                $element = Find-ById $win 'OptionWatermarkRotation' ([System.Windows.Automation.ControlType]::Slider)
                if ($null -eq $element) { return }
                $range = $element.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
                if ([math]::Round($range.Current.Value) -eq -35) { $element }
            } 5000
            Check ($null -ne $rotationSet) '워터마크 회전 값 변경 반영'
        }
        catch { Check $false '워터마크 회전 값 변경 반영' }
    }
    else { Check $false '워터마크 회전 값 변경 반영' }
    if ($watermarkText) {
        try {
            Set-Value $watermarkText 'UI 워터마크'
            $watermarkPosition = Find-ById $win 'OptionWatermarkPosition' ([System.Windows.Automation.ControlType]::ComboBox)
            if ($null -eq $watermarkPosition) { throw '워터마크 위치 선택형을 찾을 수 없습니다.' }
            $watermarkPosition.GetCurrentPattern(
                [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            $bottomRight = Wait-For {
                $items = @($watermarkPosition.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                    [System.Windows.Automation.PropertyCondition]::new(
                        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                        [System.Windows.Automation.ControlType]::ListItem)))
                $items | Where-Object { $_.Current.Name -like '*Value = bottomright*' } | Select-Object -First 1
            } 5000
            if ($bottomRight) {
                $bottomRight.GetCurrentPattern(
                    [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            }
            $watermarkPosition.GetCurrentPattern(
                [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
            $selection = @($watermarkPosition.GetCurrentPattern(
                [System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection())
            $selectedName = if ($selection.Count -gt 0) { $selection[0].Current.Name } else { '' }
            Check ($selectedName -like '*Value = bottomright*') '워터마크 위치 선택 반영'
        }
        catch {
            Check $false '워터마크 위치 선택 반영'
        }
    }
    else { Check $false '워터마크 위치 선택 반영' }

    # 1-0g. 앱 테마 콤보에서 라이트를 고르면 선택이 반영되고, 다시 다크로 되돌릴 수 있어야 한다.
    $appThemeCombo = Find-ById $win 'AppThemeCombo' ([System.Windows.Automation.ControlType]::ComboBox)
    Check ($null -ne $appThemeCombo) '앱 테마 선택형 표시'
    if ($appThemeCombo) {
        try {
            $appThemeCombo.GetCurrentPattern(
                [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            $appThemeItems = @($appThemeCombo.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [System.Windows.Automation.ControlType]::ListItem)))
            Check ($appThemeItems.Count -ge 4) "앱 테마 4종 목록 표시 ($($appThemeItems.Count)개)"
            $lightItem = $appThemeItems | Where-Object { $_.Current.Name -like '*라이트*' } | Select-Object -First 1
            if ($lightItem) {
                $lightItem.GetCurrentPattern(
                    [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            }
            $appThemeCombo.GetCurrentPattern(
                [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
            if ($null -eq $lightItem) { throw '라이트 테마 항목을 찾을 수 없습니다.' }
            $themeSelected = Wait-For {
                $comboNow = Find-ById $win 'AppThemeCombo' ([System.Windows.Automation.ControlType]::ComboBox)
                if ($null -eq $comboNow) { return }
                $sel = @($comboNow.GetCurrentPattern(
                    [System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection())
                if ($sel.Count -gt 0 -and $sel[0].Current.Name -like '*라이트*') { $comboNow }
            } 5000
            Check ($null -ne $themeSelected) '앱 테마 라이트 선택 반영'
            # 이후 검증은 기존 다크 테마 기준으로 되돌린다.
            $appThemeCombo.GetCurrentPattern(
                [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            $darkItem = Wait-For {
                $items = @($appThemeCombo.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                    [System.Windows.Automation.PropertyCondition]::new(
                        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                        [System.Windows.Automation.ControlType]::ListItem)))
                $items | Where-Object { $_.Current.Name -like '*다크*' } | Select-Object -First 1
            } 5000
            if ($darkItem) {
                $darkItem.GetCurrentPattern(
                    [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            }
            $appThemeCombo.GetCurrentPattern(
                [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
            Check ($null -ne $darkItem) '앱 테마 다크 복귀 항목 표시'
        }
        catch {
            Check $false '앱 테마 4종 목록 표시'
            Check $false '앱 테마 라이트 선택 반영'
            Check $false '앱 테마 다크 복귀 항목 표시'
        }
    }
    else {
        Check $false '앱 테마 4종 목록 표시'
        Check $false '앱 테마 라이트 선택 반영'
        Check $false '앱 테마 다크 복귀 항목 표시'
    }

    # 1-1. 상단 대기(초)를 마우스로 선택할 수 있어야 한다.
    $idleBox = Find-ById $win 'IdleBox' ([System.Windows.Automation.ControlType]::ComboBox)
    Check ($null -ne $idleBox) '대기(초) 클릭 선택형 콤보박스 표시'
    $idleSeconds = 600
    if ($idleBox) {
        try { $idleSeconds = [int](Get-Value $idleBox) } catch { }
        try {
            $idleBox.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            $idleItem = Wait-For {
                $cond = [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::NameProperty, '900')
                $idleBox.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            } 5000
            Check ($null -ne $idleItem) '대기(초) 목록에서 900 선택 항목 표시'
            if ($idleItem) {
                $idleItem.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
                $idleBox.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
                $idleSeconds = 900
                Check ((Get-Value $idleBox) -eq '900') '대기(초) 선택 값 반영'
            }
        }
        catch { Check $false '대기(초) 목록 선택 조작' }
    }

    # 1-2. 전체화면 테스트 창을 닫아도 편집기가 함께 종료되지 않는지 확인
    # RuntimeWindow와 편집기 창 모두 AppTitle('AhBiYout Screen SaverCraft')을 제목으로 쓰므로
    # 편집기 핸들을 제외하고 테스트 창만 찾는다. 늦게 뜨는 세션을 고려해 짧게 재시도한다.
    $testWindow = $null
    for ($attempt = 0; $attempt -lt 3 -and $null -eq $testWindow; $attempt++) {
        if ($attempt -eq 0) { Invoke-Required $win 'TestButton' '전체화면 테스트' }
        else { Invoke-Required $win 'TestButton' '전체화면 테스트 재시도' }
        $testWindow = Wait-For {
        $windows = @($root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond))
        $found = $windows | Where-Object { $_.Current.Name -eq 'AhBiYout Screen SaverCraft' -and [int64]$_.Current.NativeWindowHandle -ne $editorHandleValue } | Select-Object -First 1
        if ($found) { return $found }
        # 전체화면 창은 UIA 컨트롤 뷰 최상위 목록에 잡히지 않는 세션이 있다. Win32 핸들로 찾아 element를 만든다.
        $handle = [WsscNative]::FindExcept([uint32]$proc.Id, 'AhBiYout Screen SaverCraft', $editorHandle)
        if ($handle -ne [IntPtr]::Zero) {
            try { return [System.Windows.Automation.AutomationElement]::FromHandle($handle) } catch { }
        }
            $null
        } 8000
    }
    Check ($null -ne $testWindow) '전체화면 테스트 창 표시'
    # 예전에는 이 창이 닫히면 Application.Shutdown()이 호출되어 편집기까지 종료되었다.
    # UIA Close가 간헐적으로 적용되지 않으면 Win32 WM_CLOSE로 재시도한다.
    $testClosed = $false
    for ($attempt = 0; $null -ne $testWindow -and $attempt -lt 25 -and -not $testClosed; $attempt++) {
        $windows = @($root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond))
        $runtime = $windows | Where-Object { $_.Current.Name -eq 'AhBiYout Screen SaverCraft' -and [int64]$_.Current.NativeWindowHandle -ne $editorHandleValue } | Select-Object -First 1
        if ($null -eq $runtime) { $testClosed = $true; break }
        if ($attempt -eq 0) {
            try { $runtime.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() }
            catch { }
        } else {
            $handle = [WsscNative]::FindExcept([uint32]$proc.Id, 'AhBiYout Screen SaverCraft', $editorHandle)
            if ($handle -ne [IntPtr]::Zero) {
                [void][WsscNative]::PostMessage($handle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
            }
        }
        Start-Sleep -Milliseconds 400
    }
    Check ($null -ne $testWindow -and $testClosed) '테스트 창 닫힘'
    Check (-not $proc.HasExited) '테스트 창 종료 후에도 편집기 프로세스 유지'
    Check ($null -ne (Find-ById $win 'NameBox')) '테스트 종료 후 편집기 UI 유지'

    # 2. .scr 내보내기
    Submit-FileDialog $win 'ExportButton' $OutputPath '내보내기'
    $exported = Wait-For { if (Test-Path $OutputPath) { Get-Item $OutputPath } } 30000
    Check ($null -ne $exported -and $exported.Length -gt 50MB) 'UI 내보내기로 .scr 생성'
    if ($exported) {
        $fs = [IO.File]::OpenRead($OutputPath)
        try {
            $footer = [byte[]]::new(16)
            [void]$fs.Seek(-16, [IO.SeekOrigin]::End)
            [void]$fs.ReadExactly($footer, 0, 16)
            $magic = [Text.Encoding]::ASCII.GetString($footer, 0, 8)
            $packageLength = [BitConverter]::ToInt64($footer, 8)
            Check ($magic -eq 'WSSCRAFT' -and $packageLength -gt 100) '내보낸 .scr 푸터/패키지 확인'
        }
        finally { $fs.Dispose() }
    }

    # 3. Windows에 적용
    Invoke-Required $win 'ApplyButton' '적용'
    $applyConfirm = Wait-For { Find-ById $win '1' ([System.Windows.Automation.ControlType]::Button) }
    if ($applyConfirm) { $applyConfirm.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
    Start-Sleep -Milliseconds 700
    $current = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $false)
    Check ($current.GetValue('SCRNSAVE.EXE') -eq $OutputPath) 'Windows 적용 경로'
    Check ($current.GetValue('ScreenSaveActive') -eq '1') 'Windows 적용 활성화'
    Check ($current.GetValue('ScreenSaveTimeOut') -eq [string]$idleSeconds) "Windows 적용 대기시간 ($idleSeconds 초)"
    $current.Close()

    # 4. 적용 해제
    Invoke-Required $win 'RemoveButton' '적용 해제'
    $yes = Wait-For { Find-ById $win '6' ([System.Windows.Automation.ControlType]::Button) }
    Check ($null -ne $yes) '해제 확인 메시지 박스'
    if ($yes) { $yes.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
    Start-Sleep -Milliseconds 700
    $current = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $false)
    Check ($current.GetValue('ScreenSaveActive') -eq '0') '적용 해제 후 비활성화'
    Check ($null -eq $current.GetValue('SCRNSAVE.EXE')) '적용 해제 후 경로 삭제'
    $current.Close()

    # 5. 시계 디자인 선택형 옵션을 실제 UI로 바꿔 반영되는지 확인한다.
    #    앞 단계에서 프로젝트를 수정했으므로 열기 확인 메시지의 '예'를 눌러 변경을 버리고 연다.
    $clockProject = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\samples\시계.ssproj'))
    Check (Test-Path $clockProject) '시계 샘플 프로젝트 존재'
    if (Test-Path $clockProject) {
        Submit-FileDialog $win 'OpenButton' $clockProject '시계 샘플 열기'
        $discard = Wait-For { Find-ById $win '6' ([System.Windows.Automation.ControlType]::Button) } 5000
        if ($discard) { $discard.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
        $clockName = Wait-For {
            $box = Find-ById $win 'NameBox'
            if ($box -and (Get-Value $box) -eq '시계') { $box }
        }
        Check ($null -ne $clockName) '시계 샘플 프로젝트 열림 (이름=시계)'

        $designCombo = Find-ById $win 'OptionClockDesign' ([System.Windows.Automation.ControlType]::ComboBox)
        Check ($null -ne $designCombo) '시계 디자인 선택형 표시'
        if ($designCombo) {
            $neonFound = $false
            $selectedName = ''
            try {
                $designCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
                $neon = Wait-For {
                    $items = @($designCombo.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                        [System.Windows.Automation.PropertyCondition]::new(
                            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                            [System.Windows.Automation.ControlType]::ListItem)))
                    # WPF 콤보 항목의 UIA 이름은 데이터 객체의 ToString()을 따르므로 값으로 찾는다.
                    $items | Where-Object { $_.Current.Name -like '*Value = neon*' } | Select-Object -First 1
                } 5000
                $neonFound = $null -ne $neon
                if ($neon) {
                    $neon.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
                }
                $designCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
                $selection = @($designCombo.GetCurrentPattern(
                    [System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection())
                $selectedName = if ($selection.Count -gt 0) { $selection[0].Current.Name } else { '' }
            }
            catch {
                try { $designCombo.GetCurrentPattern(
                    [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { }
            }
            Check $neonFound '시계 디자인 목록에 네온 사인 표시'
            Check ($selectedName -like '*Value = neon*') '시계 디자인 선택 값 반영'
        }
        else {
            Check $false '시계 디자인 목록에 네온 사인 표시'
            Check $false '시계 디자인 선택 값 반영'
        }
    }

    $clockModeCombo = Find-ById $win 'OptionClockMode' ([System.Windows.Automation.ControlType]::ComboBox)
    $clockSpan = Find-ById $win 'OptionClockSpanMinutes'
    $clockZones = Find-ById $win 'OptionClockExtraZones'
    Check ($null -ne $clockModeCombo -and $null -ne $clockSpan -and $null -ne $clockZones) `
        '시계 모드·카운트다운·추가 시간대 옵션 표시'

    # 0-3. 재생목록 창: 템플릿 추가·간격·섞기 저장, 다시 열었을 때 유지, 제거까지 확인한다.
    $playlistButton = Find-ById $win 'PlaylistButton' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $playlistButton) '재생목록 버튼 표시'
    if ($playlistButton) {
        $playlistCond = [System.Windows.Automation.AndCondition]::new(
            $pidCond,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'PlaylistWindow'))
        $openPlaylist = {
            $playlistButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            # 소유된 모달 창은 데스크톱 루트가 아니라 편집기 창의 UIA 하위 트리에 나타난다.
            Wait-For {
                $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $playlistCond)
            } 10000
        }
        $playlistWin = & $openPlaylist
        Check ($null -ne $playlistWin) '재생목록 창 열림'
        if ($playlistWin) {
            $available = Find-ById $playlistWin 'PlaylistAvailableList' ([System.Windows.Automation.ControlType]::List)
            $items = Find-ById $playlistWin 'PlaylistItemsList' ([System.Windows.Automation.ControlType]::List)
            $addButton = Find-ById $playlistWin 'PlaylistAddButton' ([System.Windows.Automation.ControlType]::Button)
            $intervalBox = Find-ById $playlistWin 'PlaylistIntervalBox' ([System.Windows.Automation.ControlType]::Edit)
            $shuffleCheck = Find-ById $playlistWin 'PlaylistShuffleCheck' ([System.Windows.Automation.ControlType]::CheckBox)
            $okButton = Find-ById $playlistWin 'PlaylistOkButton' ([System.Windows.Automation.ControlType]::Button)
            Check ($null -ne $available -and $null -ne $items -and $null -ne $addButton -and
                $null -ne $intervalBox -and $null -ne $shuffleCheck -and $null -ne $okButton) `
                '재생목록 목록·버튼·간격·섞기 UI 표시'
            if ($available -and $addButton -and $intervalBox -and $okButton) {
                $firstAvailable = $available.FindFirst(
                    [System.Windows.Automation.TreeScope]::Descendants,
                    [System.Windows.Automation.PropertyCondition]::new(
                        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                        [System.Windows.Automation.ControlType]::ListItem))
                if ($firstAvailable) {
                    $firstAvailable.GetCurrentPattern(
                        [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
                }
                $addButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                $intervalBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('15')
                if ($shuffleCheck) {
                    $shuffleCheck.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
                }
                $okButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                Start-Sleep -Milliseconds 600
                $reopened = & $openPlaylist
                Check ($null -ne $reopened) '재생목록 창 다시 열림'
                if ($reopened) {
                    $itemsAgain = Find-ById $reopened 'PlaylistItemsList' ([System.Windows.Automation.ControlType]::List)
                    $intervalAgain = Find-ById $reopened 'PlaylistIntervalBox' ([System.Windows.Automation.ControlType]::Edit)
                    $shuffleAgain = Find-ById $reopened 'PlaylistShuffleCheck' ([System.Windows.Automation.ControlType]::CheckBox)
                    $removeAgain = Find-ById $reopened 'PlaylistRemoveButton' ([System.Windows.Automation.ControlType]::Button)
                    $okAgain = Find-ById $reopened 'PlaylistOkButton' ([System.Windows.Automation.ControlType]::Button)
                    $countAgain = 0
                    if ($itemsAgain) {
                        $countAgain = @($itemsAgain.FindAll(
                            [System.Windows.Automation.TreeScope]::Descendants,
                            [System.Windows.Automation.PropertyCondition]::new(
                                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                                [System.Windows.Automation.ControlType]::ListItem))).Count
                    }
                    $intervalValue = if ($intervalAgain) {
                        $intervalAgain.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
                    } else { '' }
                    $shuffleState = if ($shuffleAgain) {
                        $shuffleAgain.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
                    } else { 'Off' }
                    Check ($countAgain -eq 1 -and $intervalValue -eq '15' -and "$shuffleState" -eq 'On') `
                        '재생목록 항목·간격·섞기가 다시 열어도 유지'
                    if ($itemsAgain -and $removeAgain -and $okAgain) {
                        $firstItem = $itemsAgain.FindFirst(
                            [System.Windows.Automation.TreeScope]::Descendants,
                            [System.Windows.Automation.PropertyCondition]::new(
                                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                                [System.Windows.Automation.ControlType]::ListItem))
                        if ($firstItem) {
                            $firstItem.GetCurrentPattern(
                                [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
                        }
                        $removeAgain.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                        $okAgain.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                    }
                }
            }
        }
    }

    $logAfter = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
    Check ($logBefore -eq $logAfter) '오류 로그 미기록'
}
catch {
    Write-Host "FAIL  예외: $($_.Exception.Message)"
    $failures.Add('예외 없이 완료')
}
finally {
    # 적용 상태 원복 (값 종류까지 유지)
    $writeKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $true)
    foreach ($name in $valueNames) {
        $item = $snapshot[$name]
        if ($item.Exists) { $writeKey.SetValue($name, $item.Value, $item.Kind) }
        else { $writeKey.DeleteValue($name, $false) }
    }
    $writeKey.Close()
    # 레지스트리만 되돌리면 현재 세션은 적용된 값으로 남으므로 SPI로도 복원한다.
    [void][WsscNative]::SystemParametersInfo(0x0011,
        [uint32]$(if ($snapshot['ScreenSaveActive'].Value -eq '1') { 1 } else { 0 }),
        [IntPtr]::Zero, 3)
    [uint32]$timeoutValue = 0
    if ([uint32]::TryParse([string]$snapshot['ScreenSaveTimeOut'].Value, [ref]$timeoutValue)) {
        [void][WsscNative]::SystemParametersInfo(0x000F, $timeoutValue, [IntPtr]::Zero, 3)
    }
    $result = [IntPtr]::Zero
    [void][WsscNative]::SendMessageTimeout([IntPtr]0xffff, 0x001A, [IntPtr]::Zero,
        'Control Panel\Desktop', 2, 2000, [ref]$result)
    $restored = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Desktop', $false)
    Write-Host ("RESTORE  Active={0} Scr={1} Timeout={2}" -f $restored.GetValue('ScreenSaveActive'),
        $restored.GetValue('SCRNSAVE.EXE'), $restored.GetValue('ScreenSaveTimeOut'))
    $restored.Close()

    if ($proc -and -not $proc.HasExited) {
        $proc.CloseMainWindow() | Out-Null
        Start-Sleep -Milliseconds 600
        if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    }
}

if ($failures.Count -gt 0) {
    Write-Host "실패: $($failures.Count)건"
    exit 1
}
Write-Host '편집기 UI 실사용 검증 통과'
exit 0
