#requires -Version 7.0
<#!
    AI 자동 제작을 UI Automation으로 실제 조작하여 검증한다.
      1. 로컬 스텁 서버가 OpenAI 호환 응답을 반환
      2. 편집기에서 'AI 자동 제작' → 프롬프트 입력 → 생성 → 결과 확인
      3. '편집기에 적용'으로 템플릿/이름/옵션이 반영되는지 확인
      4. AI 사용 해제 시 프리셋으로 대체되는지 확인
      5. 키 없는 이미지 자동 첨부 → 실제 이미지 요청·내부 자산·편집기 반영 확인
     외부 AI 서비스에 요청하지 않고 로컬 스텁만 사용하며, 편집기 프로세스 종료 후 환경변수를 복원한다.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing

$failures = [System.Collections.Generic.List[string]]::new()
function Check([bool]$condition, [string]$name) {
    Write-Host ("{0}  {1}" -f $(if ($condition) { 'PASS' } else { 'FAIL' }), $name)
    if (-not $condition) { $failures.Add($name) }
}
function Wait-For([scriptblock]$predicate, [int]$timeoutMs = 20000, [int]$intervalMs = 200) {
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
function Invoke-Required($parent, [string]$id, [string]$description) {
    # 창이 자동화 트리에 먼저 나타나고 내용이 늦게 로드될 수 있으므로 버튼은 잠시 기다린다.
    $element = Wait-For { Find-ById $parent $id ([System.Windows.Automation.ControlType]::Button) } 10000
    if ($null -eq $element) { throw "$description 버튼을 찾을 수 없습니다." }
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Set-Value($element, [string]$value) {
    if ($null -eq $element) { throw '입력 요소를 찾을 수 없습니다.' }
    $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
}
function Get-Value($element) {
    return $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
}

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
$installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
$installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
$exe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
$logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
$logBefore = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
$port = 18765
$prefix = "http://127.0.0.1:$port/"
$bodyFile = Join-Path ([IO.Path]::GetTempPath()) 'wssc_ai_request.json'
$imageLogFile = Join-Path ([IO.Path]::GetTempPath()) 'wssc_ai_image_request.log'
$oldEndpoint = $null
$oldModel = $null
$oldImageEndpoint = $null
$envChanged = $false

# 로컬 스텁이 돌려줄 실제 PNG 바이트( System.Drawing 은 Windows 전용이라 실사용 환경에서만 쓴다 ).
$bitmap = [System.Drawing.Bitmap]::new(64, 64)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.Clear([System.Drawing.Color]::FromArgb(42, 88, 156))
$graphics.Dispose()
$imageStream = [IO.MemoryStream]::new()
$bitmap.Save($imageStream, [System.Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()
$pngBase64 = [Convert]::ToBase64String($imageStream.ToArray())
$imageStream.Dispose()

$aiContent = @'
{"name":"AI 검증 프로젝트","template":"aurora","description":"검증용 응답입니다","options":{"BackgroundColor":"#01040C","Count":12,"Speed":0.8,"Palette":"#00E676,#4FC3F7,#7C4DFF"}}
'@
$aiArtContent = @'
{"name":"AI 아트 검증","template":"aiart","description":"AI 전용 템플릿","options":{"BackgroundColor":"#02040A","Count":96,"Speed":1.2,"Palette":"#4FC3F7,#7C4DFF,#FFFFFF","AiArtStyle":"0","AiArtGlow":0.8,"AiArtFlow":1.2,"AiArtShowText":true,"Text":"빛의 문구"}}
'@

$stubScript = {
    param([string]$Prefix, [string]$Content, [string]$ArtContent, [string]$BodyFile,
          [string]$ImageLogFile, [string]$PngBase64)
    $listener = [Net.HttpListener]::new()
    $listener.Prefixes.Add($Prefix)
    $listener.Start()
    $bytes = $null
    $script:count = 0
    while ($listener.IsListening) {
        try { $context = $listener.GetContext() } catch { break }
        try {
            if ($context.Request.Url.AbsolutePath.StartsWith('/image/')) {
                $auth = [string]$context.Request.Headers['Authorization']
                [IO.File]::AppendAllText($ImageLogFile, "URL=$($context.Request.RawUrl) AUTH=$auth`n")
                $bytes = [Convert]::FromBase64String($PngBase64)
                $context.Response.StatusCode = 200
                $context.Response.ContentType = 'image/png'
                $context.Response.ContentLength64 = $bytes.Length
                $context.Response.OutputStream.Write($bytes, 0, $bytes.Length)
                $context.Response.Close()
                continue
            }
            $reader = [IO.StreamReader]::new($context.Request.InputStream, [Text.Encoding]::UTF8)
            $body = $reader.ReadToEnd()
            $script:count++
            # 자동 점검의 최소 연결 요청이 먼저 도착할 수 있으므로 모든 요청을 번호별로 보관한다.
            # 첫 파일만 읽으면 생성 프롬프트 대신 'OK' 연결 확인 본문을 검사하게 된다.
            [IO.File]::WriteAllText("$BodyFile.$script:count", $body)
            # 시스템 프롬프트에도 aiart가 포함되고 요청 본문의 한글은 \uXXXX로 이스케이프되므로
            # JSON을 파싱해 사용자 요구 사항 문구로만 분기한다.
            $userPrompt = ''
            try { $userPrompt = ($body | ConvertFrom-Json).messages[1].content } catch { }
            $chosen = if ($userPrompt -match 'AI 아트로 만들어 줘') { $ArtContent } else { $Content }
            # 작업 중 애니메이션이 실제로 표시되는지 포착할 수 있도록 응답을 잠시 늦춘다.
            Start-Sleep -Milliseconds 1800
            $response = @{ choices = @(@{ message = @{ role = 'assistant'; content = $chosen } }) } |
                ConvertTo-Json -Depth 8 -Compress
            $bytes = [Text.Encoding]::UTF8.GetBytes($response)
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

    # 환경변수 저장·변경도 try 안에서 해야 중간 예외 시 finally가 복원할 수 있다.
    $oldEndpoint = $env:WSSC_AI_ENDPOINT
    $oldModel = $env:WSSC_AI_MODEL
    $oldImageEndpoint = $env:WSSC_AI_IMAGE_ENDPOINT
    $envChanged = $true
    $env:WSSC_AI_ENDPOINT = "${prefix}ai"
    # 스텁이 실제로 받는 모델 ID를 명시한다(엔드포인트만 지정하면 무시되고 기본 목록이 사용됨).
    $env:WSSC_AI_MODEL = 'stub-model'
    # 키 없는 이미지 주소도 앱이 환경 변수로 받으므로 외부 서비스 대신 로컬 스텁을 쓴다.
    $env:WSSC_AI_IMAGE_ENDPOINT = "${prefix}image/"

    Remove-Item "$bodyFile*" -Force -ErrorAction SilentlyContinue
    Remove-Item $imageLogFile -Force -ErrorAction SilentlyContinue
    $job = Start-Job -ScriptBlock $stubScript -ArgumentList `
        $prefix, $aiContent, $aiArtContent, $bodyFile, $imageLogFile, $pngBase64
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
    Check $ready '로컬 AI 스텁 서버 시작'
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
    # 기본 창 폭에서는 오른쪽 툴바 항목(프로젝트 이름 입력 등)이 오버플로로 접히므로
    # 편집기 창을 최대화해 직접 접근 가능한 상태로 만든 뒤 검증한다.
    $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState(
        [System.Windows.Automation.WindowVisualState]::Maximized)
    Start-Sleep -Milliseconds 500

    # 툴바 버튼도 같은 이름이므로 ControlType.Window로 창만 찾는다.
    $dialogCond = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, 'AI 자동 제작'),
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Window))
    function Get-AiDialog {
        $found = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $dialogCond)
        if ($null -eq $found) {
            $both = [System.Windows.Automation.AndCondition]::new($dialogCond, $pidCond)
            $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $both)
        }
        return $found
    }

    # 1. AI 생성 창 열기
    Invoke-Required $win 'AiGenerateButton' 'AI 자동 제작'
    $dlg = Wait-For { Get-AiDialog } 15000
    Check ($null -ne $dlg) 'AI 생성 창 표시'
    if ($null -eq $dlg) { throw 'AI 생성 창이 표시되지 않았습니다.' }

    # 분위기 항목이 다크 테마에서 읽히는지 확인한다. UIA는 글자색을 주지 않으므로
    # 항목 목록 표시 + XAML의 명시적 전경색 설정을 함께 검증한다.
    $moodCombo = Find-ById $dlg 'MoodCombo' ([System.Windows.Automation.ControlType]::ComboBox)
    Check ($null -ne $moodCombo) '분위기 선택 콤보 표시'
    if ($moodCombo) {
        try {
            $moodCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            $moodItem = Wait-For {
                $cond = [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::NameProperty, '차분함')
                $moodCombo.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            } 5000
            Check ($null -ne $moodItem) '분위기 항목 목록 표시'
            $moodCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
        } catch { Check $false '분위기 항목 목록 표시' }
    }
    $globalXaml = Join-Path $PSScriptRoot '..\..\src\ScreenSaverCraft.App\App.xaml'
    if (Test-Path $globalXaml) {
        $xamlText = Get-Content $globalXaml -Raw
        Check ([regex]::IsMatch($xamlText,
            '(?s)TargetType="ComboBoxItem".*?Property="IsHighlighted".*?Property="Foreground"\s+Value="\{DynamicResource HighlightTextBrush\}".*?Property="IsSelected"')) `
            '분위기 항목 선택·강조 글자색 명시'
    }

    Set-Value (Find-ById $dlg 'PromptBox' ([System.Windows.Automation.ControlType]::Edit)) `
        '겨울 밤에 반짝이는 눈과 오로라'
    Set-Value (Find-ById $dlg 'CustomTextBox' ([System.Windows.Automation.ControlType]::Edit)) 'AI 검증 문구'

    # 2. 생성 요청
    Invoke-Required $dlg 'GenerateButton' '생성'
    $busyText = Wait-For {
        $text = Find-ById $dlg 'BusyOverlayText' ([System.Windows.Automation.ControlType]::Text)
        if ($text -and $text.Current.Name -like '*요청 중*') { $text }
    } 8000 100
    Check ($null -ne $busyText) '생성 중 작업 애니메이션 표시'
    $busyOverlay = Find-ById $dlg 'BusyOverlay'
    Check ($null -ne $busyOverlay) '작업 중 오버레이 표시'
    $done = Wait-For {
        $text = Find-ById $dlg 'StatusText' ([System.Windows.Automation.ControlType]::Text)
        if ($text -and $text.Current.Name -like '*AI가 프로젝트를 생성했습니다*') { $text }
    } 30000
    Check ($null -ne $done) 'AI 생성 완료 메시지'
    $busyAfter = Find-ById $dlg 'BusyOverlay'
    Check ($null -eq $busyAfter -or $busyAfter.Current.IsOffscreen) '완료 후 작업 중 표시 숨김'
    Check ((Find-ById $dlg 'ResultName' ([System.Windows.Automation.ControlType]::Text)).Current.Name -eq 'AI 검증 프로젝트') `
        'AI 생성 이름 표시'
    Check ((Find-ById $dlg 'ResultTemplate' ([System.Windows.Automation.ControlType]::Text)).Current.Name -eq '오로라') `
        'AI 선택 템플릿 표시'
    Check ($null -ne (Find-ById $dlg 'ResultPreview')) '생성 결과 실제 미리보기 표시'
    $sourceText = Find-ById $dlg 'ResultSource' ([System.Windows.Automation.ControlType]::Text)
    Check ($null -ne $sourceText -and $sourceText.Current.Name -like '*AI 응답*') '생성 출처 표시'
    $failureText = Find-ById $dlg 'ResultFailures' ([System.Windows.Automation.ControlType]::Text)
    Check ($null -ne $failureText -and $failureText.Current.Name -like '*자동 전환 기록*') '자동 전환 이력 표시'

    # 연결 확인 요청과 생성 요청을 구분하기 위해 저장된 모든 요청을 확인한다.
    $requests = @(Wait-For {
        $found = @(Get-ChildItem "$bodyFile.*" -File -ErrorAction SilentlyContinue |
            ForEach-Object { try { [IO.File]::ReadAllText($_.FullName) | ConvertFrom-Json } catch { $null } } |
            Where-Object { $null -ne $_ })
        if ($found.Count -gt 0) { $found }
    } | Where-Object { $null -ne $_ })
    Check ($requests.Count -gt 0) '스텁 서버가 요청 수신'
    if ($requests.Count -gt 0) {
        $userPrompts = @($requests | ForEach-Object { $_.messages[1].content } | Where-Object { $_ })
        Check (@($userPrompts | Where-Object { $_ -like '*겨울 밤*' }).Count -gt 0) '한국어 프롬프트 전달'
        Check (@($requests | Where-Object { $_.model -eq 'stub-model' }).Count -gt 0) '지정한 사용자 모델 사용'
    }

    # 3. 편집기에 적용
    Invoke-Required $dlg 'ApplyButton' '편집기에 적용'
    $applied = Wait-For {
        $box = Find-ById $win 'NameBox'
        if ($box -and (Get-Value $box) -eq 'AI 검증 프로젝트') { $box }
    } 15000
    Check ($null -ne $applied) '편집기 프로젝트 이름 반영'

    $templateList = Find-ById $win 'TemplateList' ([System.Windows.Automation.ControlType]::List)
    if ($templateList) {
        $selection = $templateList.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        Check ($selection.Count -gt 0 -and $selection[0].Current.Name -like '*오로라*') '편집기 템플릿 반영'
    }
    else { Check $false '편집기 템플릿 반영' }

    # 3-2. AI가 전용 템플릿(aiart)을 선택한 경우
    Invoke-Required $win 'AiGenerateButton' 'AI 자동 제작'
    $artDlg = Wait-For { Get-AiDialog } 15000
    Check ($null -ne $artDlg) 'AI 아트 생성 창 표시'
    if ($artDlg) {
        Set-Value (Find-ById $artDlg 'PromptBox' ([System.Windows.Automation.ControlType]::Edit)) `
            'AI 아트로 만들어 줘'
        Invoke-Required $artDlg 'GenerateButton' '생성'
        $artDone = Wait-For {
            $text = Find-ById $artDlg 'StatusText' ([System.Windows.Automation.ControlType]::Text)
            if ($text -and $text.Current.Name -like '*AI가 프로젝트를 생성했습니다*') { $text }
        } 30000
        Check ($null -ne $artDone) 'AI 아트 생성 완료 메시지'
        Check ((Find-ById $artDlg 'ResultTemplate' ([System.Windows.Automation.ControlType]::Text)).Current.Name -eq 'AI 아트') `
            'AI 전용 템플릿 결과 표시'
        Invoke-Required $artDlg 'ApplyButton' '편집기에 적용'
        # 앞선 적용으로 프로젝트가 변경됐으므로 저장하지 않은 변경 확인(예)에 응답한다.
        $artConfirm = Wait-For { Find-ById $win '6' ([System.Windows.Automation.ControlType]::Button) } 5000
        Check ($null -ne $artConfirm) 'AI 아트 적용 확인 메시지'
        if ($artConfirm) { $artConfirm.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
        $artApplied = Wait-For {
            $list = Find-ById $win 'TemplateList' ([System.Windows.Automation.ControlType]::List)
            if ($null -eq $list) { return $null }
            $selection = $list.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
            if ($selection.Count -gt 0 -and $selection[0].Current.Name -like '*AI 아트*') { $selection[0] }
        } 15000
        Check ($null -ne $artApplied) 'AI 전용 템플릿 편집기 반영'
    }
    else { Check $false 'AI 아트 생성 창 표시' }

    # 4. AI 사용 해제 → 프리셋 대체
    Invoke-Required $win 'AiGenerateButton' 'AI 자동 제작'
    $dlg2 = Wait-For { Get-AiDialog } 15000
    if ($dlg2) {
        Set-Value (Find-ById $dlg2 'PromptBox' ([System.Windows.Automation.ControlType]::Edit)) '별빛'
        $toggle = Find-ById $dlg2 'UseAiCheck' ([System.Windows.Automation.ControlType]::CheckBox)
        $toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
        # 1단계에서 재시도가 있었을 수 있으므로 절대 경로 대신 요청 수 기준선을 비교한다.
        $requestsBefore = @(Get-ChildItem "$bodyFile*" -ErrorAction SilentlyContinue).Count
        Invoke-Required $dlg2 'GenerateButton' '생성'
        $fallback = Wait-For {
            $text = Find-ById $dlg2 'StatusText' ([System.Windows.Automation.ControlType]::Text)
            if ($text -and $text.Current.Name -like '*기본 프리셋*') { $text }
        } 20000
        Check ($null -ne $fallback) 'AI 해제 시 프리셋 대체 메시지'
        $requestsAfter = @(Get-ChildItem "$bodyFile*" -ErrorAction SilentlyContinue).Count
        Check ($requestsAfter -eq $requestsBefore) 'AI 해제 시 추가 요청 없음'
        Invoke-Required $dlg2 'CloseButton' '닫기'
    }
    else { Check $false 'AI 생성 창 재표시' }

    # 5. 키 없는 이미지 자동 첨부: 실제 이미지 요청 → 내부 자산 → 편집기 사진 슬라이드 반영
    Invoke-Required $win 'AiGenerateButton' 'AI 자동 제작'
    $mediaDlg = Wait-For { Get-AiDialog } 15000
    Check ($null -ne $mediaDlg) '미디어 첨부 AI 생성 창 표시'
    if ($mediaDlg) {
        Set-Value (Find-ById $mediaDlg 'PromptBox' ([System.Windows.Automation.ControlType]::Edit)) `
            '별빛 사진을 붙여 줘'
        $attach = Find-ById $mediaDlg 'AttachMediaCheck' ([System.Windows.Automation.ControlType]::CheckBox)
        Check ($null -ne $attach) '미디어 자동 첨부 선택 표시'
        if ($attach) {
            $toggle = $attach.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
            if ($toggle.Current.ToggleState -ne [System.Windows.Automation.ToggleState]::On) { $toggle.Toggle() }
        }
        Invoke-Required $mediaDlg 'GenerateButton' '생성'
        $mediaDone = Wait-For {
            $text = Find-ById $mediaDlg 'ResultMedia' ([System.Windows.Automation.ControlType]::Text)
            if ($text -and $text.Current.Name -like '*첨부 미디어*') { $text }
        } 60000
        Check ($null -ne $mediaDone) '키 없는 이미지 첨부 결과 표시'
        if ($mediaDone) {
            Check ($mediaDone.Current.Name -like '*1개*') '첨부 미디어 개수 표시'
            $mediaTemplate = Find-ById $mediaDlg 'ResultTemplate' ([System.Windows.Automation.ControlType]::Text)
            Check ($null -ne $mediaTemplate -and $mediaTemplate.Current.Name -eq '사진 슬라이드') `
                '미디어 결과 템플릿 표시'
        }

        $imageLines = @()
        if (Test-Path $imageLogFile) { $imageLines = @(Get-Content $imageLogFile) }
        Check (@($imageLines | Where-Object { $_ -like 'URL=*width=768*' }).Count -gt 0) '고정 이미지 주소·크기 요청'
        $authLeaks = @($imageLines | Where-Object { $_ -match 'AUTH=\S' })
        Check ($authLeaks.Count -eq 0) '키 없는 이미지 요청에 인증 헤더 없음'

        Invoke-Required $mediaDlg 'ApplyButton' '편집기에 적용'
        $mediaConfirm = Wait-For { Find-ById $win '6' ([System.Windows.Automation.ControlType]::Button) } 5000
        Check ($null -ne $mediaConfirm) '미디어 적용 확인 메시지'
        if ($mediaConfirm) { $mediaConfirm.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
        $mediaApplied = Wait-For {
            $status = Find-ById $win 'StatusText' ([System.Windows.Automation.ControlType]::Text)
            if ($status -and $status.Current.Name -like '*키 없는 미디어*') { $status }
        } 15000
        Check ($null -ne $mediaApplied) '편집기에 키 없는 미디어 반영'
        $mediaList = Find-ById $win 'TemplateList' ([System.Windows.Automation.ControlType]::List)
        if ($mediaList) {
            $selection = $mediaList.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
            Check ($selection.Count -gt 0 -and $selection[0].Current.Name -like '*사진 슬라이드*') `
                '편집기 미디어 템플릿 반영'
        }
        else { Check $false '편집기 미디어 템플릿 반영' }
    }
    else { Check $false '미디어 첨부 AI 생성 창 표시' }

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
    Remove-Item "$bodyFile*" -Force -ErrorAction SilentlyContinue
    Remove-Item $imageLogFile -Force -ErrorAction SilentlyContinue
    if ($envChanged) {
        if ($null -eq $oldEndpoint) { Remove-Item Env:\WSSC_AI_ENDPOINT -ErrorAction SilentlyContinue }
        else { $env:WSSC_AI_ENDPOINT = $oldEndpoint }
        if ($null -eq $oldModel) { Remove-Item Env:\WSSC_AI_MODEL -ErrorAction SilentlyContinue }
        else { $env:WSSC_AI_MODEL = $oldModel }
        if ($null -eq $oldImageEndpoint) { Remove-Item Env:\WSSC_AI_IMAGE_ENDPOINT -ErrorAction SilentlyContinue }
        else { $env:WSSC_AI_IMAGE_ENDPOINT = $oldImageEndpoint }
    }
}

if ($failures.Count -gt 0) {
    Write-Host "실패: $($failures.Count)건"
    exit 1
}
Write-Host 'AI 자동 제작 실사용 검증 통과'
exit 0
