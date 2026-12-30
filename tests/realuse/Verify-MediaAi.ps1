#requires -Version 7.0
<#!
    사용자 API 키 기반 미디어 생성 기능을 설치본 UI로 실제 조작하여 검증한다.
      1. 로컬 스텁 서버를 사용자 정의 엔드포인트로 지정하고 DPAPI 키 파일에 등록
      2. 'AI 미디어 생성'으로 PNG를 생성하고 편집기에 적용
      3. 프로젝트 저장·.scr 내보내기에 생성 자산이 포함되는지 확인
      4. 키 파일의 평문 비노출과 마스킹 표시 확인
    외부 AI 서비스에는 요청하지 않으며, 종료 시 키 파일·미디어·임시 파일을 복원한다.
#>
[CmdletBinding()]
param(
    [string]$WorkDir = (Join-Path ([IO.Path]::GetTempPath()) 'wssc_mediaai_verify')
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class MediaAiNative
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
function Wait-For([scriptblock]$predicate, [int]$timeoutMs = 20000, [int]$intervalMs = 200) {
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
function Get-Value($element) {
    if ($null -eq $element) { return '' }
    try {
        return $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    }
    catch {
        # TextBlock은 Name에 표시 문구를 노출한다.
        try { return $element.Current.Name } catch { return '' }
    }
}
function Set-Value($element, [string]$value, [string]$name) {
    if ($null -eq $element) { Check $false "$name 입력 요소"; return $false }
    try {
        $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
        Check $true $name
        return $true
    }
    catch {
        Check $false $name
        return $false
    }
}
function Invoke-Required($parent, [string]$id, [string]$description) {
    $element = Find-ById $parent $id ([System.Windows.Automation.ControlType]::Button)
    if ($null -eq $element) { throw "$description 버튼을 찾을 수 없습니다." }
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Select-Combo($combo, [string]$itemName, [string]$description) {
    if ($null -eq $combo) { Check $false $description; return $false }
    try {
        $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        $item = Wait-For {
            $condition = [System.Windows.Automation.AndCondition]::new(
                [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::NameProperty, $itemName),
                [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [System.Windows.Automation.ControlType]::ListItem))
            $combo.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        } 6000
        if ($item) {
            $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        }
        $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
        Check ($null -ne $item) $description
        return $null -ne $item
    }
    catch {
        Check $false $description
        return $false
    }
}
function Get-FileEdit($parent) {
    $edit = Find-ById $parent '1148' ([System.Windows.Automation.ControlType]::Edit)
    if ($null -eq $edit) { $edit = Find-ById $parent '1001' ([System.Windows.Automation.ControlType]::Edit) }
    return $edit
}
function Submit-FileDialog($parent, [string]$path, [string]$description) {
    Submit-MultiFileDialog $parent @($path) $description
}
function Submit-MultiFileDialog($parent, [string[]]$paths, [string]$description) {
    $edit = Wait-For { Get-FileEdit $parent }
    if ($null -eq $edit) { throw "$description 대화상자가 열리지 않았습니다." }
    $value = ($paths | ForEach-Object { '"' + $_ + '"' }) -join ' '
    $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
    $ok = Find-ById $parent '1' ([System.Windows.Automation.ControlType]::Button)
    if ($null -eq $ok) { throw "$description 확인 버튼을 찾을 수 없습니다." }
    $ok.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $closed = Wait-For { $null -eq (Get-FileEdit $parent) }
    if (-not $closed) { throw "$description 대화상자가 닫히지 않았습니다: $($paths -join ', ')" }
}

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
$installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
$installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
$exe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
$logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
$keyFile = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\media-keys.bin'
$mediaDir = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\Media'
$port = 18767
$prefix = "http://127.0.0.1:$port/"
$secretKey = 'wssc-media-verify-key-1234'
$modelName = 'stub-media-model'
$promptText = '파란 파도의 기하학 무늬'

New-Item -ItemType Directory -Force -Path $WorkDir | Out-Null
$projectPath = Join-Path $WorkDir 'ai-media.ssproj'
$exportPath = Join-Path $WorkDir 'ai-media.scr'
$requestLog = Join-Path $WorkDir 'requests.log'
$keyBackup = Join-Path $WorkDir 'media-keys.backup'
Remove-Item $projectPath, $exportPath, $requestLog -Force -ErrorAction SilentlyContinue

$hadKeyFile = Test-Path $keyFile
if ($hadKeyFile) { [IO.File]::Copy($keyFile, $keyBackup, $true) }
$mediaBefore = @()
if (Test-Path $mediaDir) { $mediaBefore = @(Get-ChildItem $mediaDir -File | Select-Object -ExpandProperty Name) }
$logBefore = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }

$bitmap = [Drawing.Bitmap]::new(24, 24)
$graphics = [Drawing.Graphics]::FromImage($bitmap)
try {
    $graphics.Clear([Drawing.Color]::FromArgb(255, 18, 42, 88))
    $graphics.FillRectangle([Drawing.Brushes]::Cyan, 4, 4, 16, 16)
    $stream = [IO.MemoryStream]::new()
    try {
        $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
        $pngBase64 = [Convert]::ToBase64String($stream.ToArray())
    }
    finally { $stream.Dispose() }
}
finally { $graphics.Dispose(); $bitmap.Dispose() }

$gifPhotoPaths = @()
foreach ($index in 0..2) {
    $photoPath = Join-Path $WorkDir "gif-photo-$index.png"
    $photo = [Drawing.Bitmap]::new(48, 48)
    $photoGraphics = [Drawing.Graphics]::FromImage($photo)
    try {
        $photoGraphics.Clear([Drawing.Color]::FromArgb(255, 40 + $index * 70, 90, 140))
        $photo.Save($photoPath, [Drawing.Imaging.ImageFormat]::Png)
    }
    finally { $photoGraphics.Dispose(); $photo.Dispose() }
    $gifPhotoPaths += $photoPath
}

$stubScript = {
    param([string]$Prefix, [string]$LogFile, [string]$Base64)
    $listener = [Net.HttpListener]::new()
    $listener.Prefixes.Add($Prefix)
    $listener.Start()
    while ($listener.IsListening) {
        try { $context = $listener.GetContext() } catch { break }
        try {
            [IO.File]::AppendAllText($LogFile, $context.Request.RawUrl + "`n")
            $bytes = [Text.Encoding]::UTF8.GetBytes('{"data":"' + $Base64 + '"}')
            $context.Response.StatusCode = 200
            $context.Response.ContentType = 'application/json; charset=utf-8'
            $context.Response.ContentLength64 = $bytes.Length
            $context.Response.OutputStream.Write($bytes, 0, $bytes.Length)
            $context.Response.Close()
        }
        catch {
            try { $context.Response.Abort() } catch { }
        }
    }
    $listener.Stop()
    $listener.Close()
}

$job = $null
$proc = $null
try {
    Check (Test-Path $exe) '설치된 편집기 존재'
    if (-not (Test-Path $exe)) { throw '설치된 편집기가 없습니다.' }

    $job = Start-Job -ScriptBlock $stubScript -ArgumentList $prefix, $requestLog, $pngBase64
    $ready = Wait-For {
        if ($job.State -ne 'Running') { return $false }
        try {
            $client = [Net.Sockets.TcpClient]::new()
            $client.Connect('127.0.0.1', $port)
            $client.Dispose()
            $true
        }
        catch { $false }
    } 15000
    Check $ready '로컬 미디어 생성 스텁 서버 시작'
    if (-not $ready) { throw '스텁 서버가 시작되지 않았습니다.' }

    $proc = Start-Process -FilePath $exe -PassThru
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $win = Wait-For {
        $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond) | Select-Object -First 1
    } 15000
    Check ($null -ne $win) '편집기 창 표시'
    if ($null -eq $win) { throw '편집기 창이 표시되지 않았습니다.' }

    Check ($null -ne (Find-ById $win 'ApiKeysButton' ([System.Windows.Automation.ControlType]::Button))) `
        '툴바 API 키 관리 버튼 표시'
    Check ($null -ne (Find-ById $win 'MediaGenerateButton' ([System.Windows.Automation.ControlType]::Button))) `
        '툴바 AI 미디어 생성 버튼 표시'

    function Get-Dialog([string]$title) {
        # 모달은 소유자 UIA 트리의 자손이 아닐 수 있으므로 Win32 핸들로 찾는다.
        $handle = [MediaAiNative]::Find([uint32]$proc.Id, $title)
        if ($handle -eq [IntPtr]::Zero) { return $null }
        return [System.Windows.Automation.AutomationElement]::FromHandle($handle)
    }

    # 1. 사용자 정의 키 등록
    Invoke-Required $win 'ApiKeysButton' 'API 키 관리'
    $keys = Wait-For { Get-Dialog 'API 키 관리' } 15000
    Check ($null -ne $keys) 'API 키 관리 창 표시'
    if ($null -eq $keys) { throw 'API 키 관리 창이 표시되지 않았습니다.' }

    $provider = Find-ById $keys 'ProviderCombo' ([System.Windows.Automation.ControlType]::ComboBox)
    $selected = Select-Combo $provider '사용자 정의' '사용자 정의 제공자 선택'
    if (-not $selected) { throw '사용자 정의 제공자를 선택할 수 없습니다.' }

    [void](Set-Value (Find-ById $keys 'LabelBox' ([System.Windows.Automation.ControlType]::Edit)) `
        '검증용 키' '키 이름 입력')
    [void](Set-Value (Find-ById $keys 'KeyBox' ([System.Windows.Automation.ControlType]::Edit)) `
        $secretKey 'API 키 입력')
    [void](Set-Value (Find-ById $keys 'ModelBox' ([System.Windows.Automation.ControlType]::Edit)) `
        $modelName '모델 입력')
    [void](Set-Value (Find-ById $keys 'EndpointBox' ([System.Windows.Automation.ControlType]::Edit)) `
        "$prefix`image/{model}/{prompt}" '엔드포인트 입력')
    [void](Set-Value (Find-ById $keys 'ResponsePathBox' ([System.Windows.Automation.ControlType]::Edit)) `
        'data' '응답 경로 입력')

    Invoke-Required $keys 'SaveKeyButton' '키 저장'
    $savedKey = Wait-For {
        $text = Get-Value (Find-ById $keys 'StatusText' ([System.Windows.Automation.ControlType]::Text))
        if ($text -like '*등록*' -or $text -like '*수정*') { $text }
    } 10000
    Check ($null -ne $savedKey) 'API 키 등록 완료 안내'

    $keyTexts = $keys.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Text))
    $labelTexts = @($keyTexts | Where-Object { $_.Current.Name -eq '검증용 키' })
    $maskedTexts = @($keyTexts | Where-Object {
        $_.Current.Name -match '\*+' -and $_.Current.Name -like '*1234'
    })
    $plainTexts = @($keyTexts | Where-Object { $_.Current.Name.Contains($secretKey) })
    Check ($labelTexts.Count -ge 1 -and $maskedTexts.Count -ge 1 -and $plainTexts.Count -eq 0) `
        'UI에 마스킹된 키만 표시'
    Check (Test-Path $keyFile) 'DPAPI 키 파일 생성'
    if (Test-Path $keyFile) {
        $raw = [IO.File]::ReadAllBytes($keyFile)
        $rawText = [Text.Encoding]::UTF8.GetString($raw)
        Check (-not $rawText.Contains($secretKey)) '키 파일에 평문 키가 남지 않음'
    }
    else { Check $false '키 파일에 평문 키가 남지 않음' }

    Invoke-Required $keys 'CloseButton' 'API 키 관리 창 닫기'
    $keysClosed = Wait-For { $null -eq (Get-Dialog 'API 키 관리') } 10000
    Check $keysClosed 'API 키 관리 창 닫힘'

    # 2. 이미지 생성과 편집기 적용
    Invoke-Required $win 'MediaGenerateButton' 'AI 미디어 생성'
    $generate = Wait-For { Get-Dialog 'AI 미디어 생성' } 15000
    Check ($null -ne $generate) 'AI 미디어 생성 창 표시'
    if ($null -eq $generate) { throw 'AI 미디어 생성 창이 표시되지 않았습니다.' }

    [void](Set-Value (Find-ById $generate 'PromptBox' ([System.Windows.Automation.ControlType]::Edit)) `
        $promptText '미디어 프롬프트 입력')
    Invoke-Required $generate 'GenerateButton' '미디어 생성'
    $generated = Wait-For {
        $text = Get-Value (Find-ById $generate 'StatusText' ([System.Windows.Automation.ControlType]::Text))
        if ($text -like '*준비가 되었습니다*') { $text }
    } 30000
    Check ($null -ne $generated) 'AI 미디어 생성 완료 안내'
    $resultTexts = $generate.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Text))
    Check (@($resultTexts | Where-Object { $_.Current.Name -match '^[0-9a-f]{32}\.png$' }).Count -ge 1) `
        '생성 결과 자산 표시'

    $requests = Wait-For {
        if (Test-Path $requestLog) {
            $text = [IO.File]::ReadAllText($requestLog)
            if ($text.Contains($modelName)) { $text }
        }
    } 10000
    Check ($null -ne $requests -and $requests.Contains([uri]::EscapeDataString($promptText))) `
        '스텁 서버가 프롬프트·모델이 포함된 요청을 수신'

    Invoke-Required $generate 'ApplyButton' '편집기에 추가'
    $applied = Wait-For {
        $text = Get-Value (Find-ById $win 'StatusText' ([System.Windows.Automation.ControlType]::Text))
        if ($text -like '*AI가 생성한 1개 미디어*') { $text }
    } 15000
    Check ($null -ne $applied) '생성 자산이 편집기에 적용됨'
    Check ($applied -like '*AI 프리셋*전환*표시*') '생성 결과에 전환·표시 옵션 자동 구성 안내'
    $mediaPreset = Find-ById $win 'PresetCombo' ([System.Windows.Automation.ControlType]::ComboBox)
    if ($mediaPreset) {
        $mediaPresetSelection = @($mediaPreset.GetCurrentPattern(
            [System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection())
        Check ($mediaPresetSelection.Count -gt 0 -and $mediaPresetSelection[0].Current.Name -ne '') `
            '자동 구성된 프리셋이 편집기에 표시됨'
    }
    else { Check $false '자동 구성된 프리셋이 편집기에 표시됨' }

    $templates = Find-ById $win 'TemplateList' ([System.Windows.Automation.ControlType]::List)
    if ($templates) {
        $selection = $templates.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        Check ($selection.Count -gt 0 -and $selection[0].Current.Name -like '*사진 슬라이드*') `
            '미디어 종류에 맞춰 사진 슬라이드 템플릿 선택'
    }
    else { Check $false '미디어 종류에 맞춰 사진 슬라이드 템플릿 선택' }

    $editorItems = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem))
    $newAssets = @($editorItems | Where-Object { $_.Current.Name -match '^[0-9a-f]{32}\.png$' })
    Check ($newAssets.Count -ge 1) '편집기 미디어 목록에 생성 자산 표시'

    # 3. 사용자 사진 여러 장으로 애니메이션 GIF 생성·편집기 적용
    Invoke-Required $win 'MediaGenerateButton' 'AI 미디어 생성(GIF)'
    $gifWindow = Wait-For { Get-Dialog 'AI 미디어 생성' } 15000
    Check ($null -ne $gifWindow) 'GIF 생성 창 표시'
    if ($null -eq $gifWindow) { throw 'GIF 생성 창이 표시되지 않았습니다.' }

    $kindCombo = Find-ById $gifWindow 'KindCombo' ([System.Windows.Automation.ControlType]::ComboBox)
    if (-not (Select-Combo $kindCombo 'GIF' 'GIF 미디어 종류 선택')) {
        throw 'GIF 미디어 종류를 선택할 수 없습니다.'
    }
    $sourceCombo = Find-ById $gifWindow 'GifSourceCombo' ([System.Windows.Automation.ControlType]::ComboBox)
    if (-not (Select-Combo $sourceCombo '사용자 사진' 'GIF 프레임 출처 선택')) {
        throw 'GIF 프레임 출처를 선택할 수 없습니다.'
    }
    Invoke-Required $gifWindow 'PickPhotosButton' '사진 선택'
    Submit-MultiFileDialog $gifWindow $gifPhotoPaths 'GIF 프레임용 사진 선택'
    $photoText = Get-Value (Find-ById $gifWindow 'PhotoStatusText' ([System.Windows.Automation.ControlType]::Text))
    Check ($photoText -like '*3장 선택*') 'GIF 프레임용 사진 3장 선택'

    Invoke-Required $gifWindow 'GenerateButton' 'GIF 생성'
    $gifGenerated = Wait-For {
        $text = Get-Value (Find-ById $gifWindow 'StatusText' ([System.Windows.Automation.ControlType]::Text))
        if ($text -like '*준비가 되었습니다*') { $text }
    } 30000
    Check ($null -ne $gifGenerated) '애니메이션 GIF 생성 완료 안내'
    $gifTexts = $gifWindow.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Text))
    Check (@($gifTexts | Where-Object { $_.Current.Name -match '^[0-9a-f]{32}\.gif$' }).Count -ge 1) `
        'GIF 결과 자산 표시'

    Invoke-Required $gifWindow 'ApplyButton' 'GIF 편집기에 추가'
    $gifApplied = Wait-For {
        $text = Get-Value (Find-ById $win 'StatusText' ([System.Windows.Automation.ControlType]::Text))
        if ($text -like '*AI가 생성한 1개 미디어*') { $text }
    } 15000
    Check ($null -ne $gifApplied) 'GIF 자산이 편집기에 적용됨'
    $gifTemplates = Find-ById $win 'TemplateList' ([System.Windows.Automation.ControlType]::List)
    if ($gifTemplates) {
        $gifSelection = $gifTemplates.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        Check ($gifSelection.Count -gt 0 -and $gifSelection[0].Current.Name -like '*영상 / GIF*') `
            'GIF 결과에 맞춰 영상/GIF 템플릿 선택'
    }
    else { Check $false 'GIF 결과에 맞춰 영상/GIF 템플릿 선택' }
    $editorItemsAfter = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem))
    Check (@($editorItemsAfter | Where-Object { $_.Current.Name -match '^[0-9a-f]{32}\.gif$' }).Count -ge 1) `
        '편집기 미디어 목록에 GIF 자산 표시'

    # 4. 프로젝트 저장·.scr 내보내기
    Invoke-Required $win 'SaveButton' '프로젝트 저장'
    Submit-FileDialog $win $projectPath '프로젝트 저장'
    $savedProject = Wait-For { if (Test-Path $projectPath) { $projectPath } } 10000
    Check ($null -ne $savedProject) 'AI 미디어 프로젝트 저장'
    if ($savedProject) {
        $archive = [IO.Compression.ZipFile]::OpenRead($projectPath)
        try {
            $assetEntries = @($archive.Entries | Where-Object { $_.Name -match '^[0-9a-f]{32}\.(png|gif)$' })
            Check ($assetEntries.Count -ge 2) '저장된 프로젝트에 생성 이미지와 GIF 자산 포함'
            Check (@($assetEntries | Where-Object { $_.Name -like '*.gif' }).Count -ge 1) `
                '저장된 프로젝트에 GIF 자산 포함'
        }
        finally { $archive.Dispose() }
    }
    else { Check $false '저장된 프로젝트에 생성 자산 포함' }

    Invoke-Required $win 'ExportButton' '스크린세이버 내보내기'
    Submit-FileDialog $win $exportPath '.scr 내보내기'
    $exported = Wait-For { if (Test-Path $exportPath) { Get-Item $exportPath } } 15000
    Check ($null -ne $exported -and $exported.Length -gt 1024) '생성 미디어가 포함된 .scr 내보내기'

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
    if ($job) {
        Stop-Job $job -ErrorAction SilentlyContinue
        Remove-Job $job -Force -ErrorAction SilentlyContinue
    }
    if ($hadKeyFile) { [IO.File]::Copy($keyBackup, $keyFile, $true) }
    else { Remove-Item $keyFile -Force -ErrorAction SilentlyContinue }
    if (Test-Path $mediaDir) {
        Get-ChildItem $mediaDir -File | Where-Object { $mediaBefore -notcontains $_.Name } |
            Remove-Item -Force -ErrorAction SilentlyContinue
    }
    Remove-Item $WorkDir -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures.Count -gt 0) {
    Write-Host "실패: $($failures.Count)건"
    exit 1
}
Write-Host '키 기반 AI 미디어 생성 실사용 검증 통과'
exit 0
