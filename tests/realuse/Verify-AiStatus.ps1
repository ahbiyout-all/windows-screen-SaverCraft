#requires -Version 7.0
<#!
    무료 AI 모델 상태 메뉴를 UI Automation으로 실제 조작하여 검증한다.
      1. 로컬 스텁 서버를 사용자 지정 엔드포인트로 지정하고 편집기를 실행
      2. 툴바 '무료 AI 상태'로 목록을 열고 기본 11개 + 사용자 지정 모델 표시 확인
      3. '전체 연결 확인'으로 최소 요청을 보내고 상태가 '사용 가능'으로 갱신되는지 확인
      4. AI 생성 창의 '모델 상태'에서도 같은 상태가 유지되는지 확인
    외부 AI 서비스에 요청하지 않으며, 편집기 종료 후 환경변수와 임시 파일을 복원한다.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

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
    $element = Find-ById $parent $id ([System.Windows.Automation.ControlType]::Button)
    if ($null -eq $element) { throw "$description 버튼을 찾을 수 없습니다." }
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Get-StatusText($parent) {
    $element = Find-ById $parent 'SummaryText' ([System.Windows.Automation.ControlType]::Text)
    if ($null -eq $element) { return '' }
    return $element.Current.Name
}

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
$installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
$installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
$exe = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
$logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
$logBefore = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
$port = 18766
$prefix = "http://127.0.0.1:$port/"
$bodyFile = Join-Path ([IO.Path]::GetTempPath()) 'wssc_status_request.json'
$oldEndpoint = $null
$oldModel = $null
$envChanged = $false

$projectContent = @'
{"name":"상태 검증 프로젝트","template":"starfield","description":"상태 검증용","options":{"BackgroundColor":"#01040C","Count":12,"Speed":0.8}}
'@

$stubScript = {
    param([string]$Prefix, [string]$BodyFile, [string]$ProjectContent)
    $listener = [Net.HttpListener]::new()
    $listener.Prefixes.Add($Prefix)
    $listener.Start()
    while ($listener.IsListening) {
        try { $context = $listener.GetContext() } catch { break }
        try {
            $reader = [IO.StreamReader]::new($context.Request.InputStream, [Text.Encoding]::UTF8)
            $body = $reader.ReadToEnd()
            [IO.File]::WriteAllText($BodyFile, $body)
            $request = $body | ConvertFrom-Json
            # 연결 확인(max_tokens:1)은 짧게, 실제 생성은 유효한 프로젝트 JSON을 반환한다.
            $content = if ($request.max_tokens -eq 1) { 'OK' } else { $ProjectContent }
            $response = @{ choices = @(@{ message = @{ role = 'assistant'; content = $content } }) } |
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

    $oldEndpoint = $env:WSSC_AI_ENDPOINT
    $oldModel = $env:WSSC_AI_MODEL
    $envChanged = $true
    $env:WSSC_AI_ENDPOINT = "${prefix}ai"
    # 스텁이 실제로 받는 모델 ID를 명시한다(엔드포인트만 지정하면 무시되고 기본 목록이 사용됨).
    $env:WSSC_AI_MODEL = 'stub-model'
    Remove-Item "$bodyFile*" -Force -ErrorAction SilentlyContinue

    $job = Start-Job -ScriptBlock $stubScript -ArgumentList $prefix, $bodyFile, $projectContent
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
    Check $ready '로컬 상태 확인 스텁 서버 시작'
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

    $statusCond = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, '무료 AI 모델 상태'),
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Window))
    function Get-StatusWindow {
        $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Children,
            [System.Windows.Automation.AndCondition]::new($statusCond, $pidCond))
        if ($null -eq $found) { $found = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $statusCond) }
        return $found
    }

    # 1. 툴바 메뉴로 목록 열기
    Invoke-Required $win 'AiStatusButton' '무료 AI 상태'
    $status = Wait-For { Get-StatusWindow } 15000
    Check ($null -ne $status) '무료 AI 상태 메뉴 표시'
    if ($null -eq $status) { throw '상태 창이 표시되지 않았습니다.' }

    # GridView가 포함된 ListView는 UIA에서 ControlType.DataGrid로 노출된다.
    $list = $status.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'AiStatusList'))
    Check ($null -ne $list) '상태 목록 컨트롤 표시'
    $items = @()
    if ($list) {
        $items = $list.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::DataItem))
        if ($items.Count -eq 0) {
            $items = $list.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.PropertyCondition]::new(
                    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [System.Windows.Automation.ControlType]::ListItem))
        }
    }
    Check ($items.Count -eq 12) "기본 11개 + 사용자 지정 1개 모델 목록 (실제 $($items.Count)개)"
    Check ((Get-StatusText $status) -like '*사용 중 1개*') '사용자 지정 엔드포인트 1개 사용 중 안내'
    $failureText = Find-ById $status 'FailureText' ([System.Windows.Automation.ControlType]::Text)
    Check ($null -ne $failureText -and $failureText.Current.Name -like '*자동 전환 기록*') '자동 전환 이력 표시'
    $autoText = Find-ById $status 'AutoStatusText' ([System.Windows.Automation.ControlType]::Text)
    Check ($null -ne $autoText -and $autoText.Current.Name -like '*자동 점검*') '무료 AI 자동 점검 상태 표시'
    $autoButton = Find-ById $status 'AutoCheckButton' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $autoButton) '자동 점검 실행 버튼 표시'

    # 자동 수집 운영 UI: 주기·자동 등록·상한·이력·차단 버튼
    $intervalBox = Find-ById $status 'IntervalBox' ([System.Windows.Automation.ControlType]::Edit)
    $autoRegister = Find-ById $status 'AutoRegisterCheck' ([System.Windows.Automation.ControlType]::CheckBox)
    $maxAutoBox = Find-ById $status 'MaxAutoBox' ([System.Windows.Automation.ControlType]::Edit)
    $applyButton = Find-ById $status 'ApplySettingsButton' ([System.Windows.Automation.ControlType]::Button)
    $settingsText = Find-ById $status 'SettingsStatusText' ([System.Windows.Automation.ControlType]::Text)
    $history = Find-ById $status 'AiHistoryList' ([System.Windows.Automation.ControlType]::List)
    $blockButton = Find-ById $status 'BlockToggleButton' ([System.Windows.Automation.ControlType]::Button)
    Check ($null -ne $intervalBox -and $null -ne $maxAutoBox) '자동 점검 주기·최대 등록 입력 표시'
    Check ($null -ne $autoRegister -and $null -ne $applyButton) '자동 등록 설정과 적용 버튼 표시'
    Check ($null -ne $settingsText -and $settingsText.Current.Name -like '*설정:*') '자동 수집 설정 상태 표시'
    Check ($null -ne $history) '자동 수집 이력 목록 표시'
    Check ($null -ne $blockButton) '모델 차단·해제 버튼 표시'

    $sourceExpander = Find-ById $status 'KeylessDirectorySourcesExpander'
    Check ($null -ne $sourceExpander) '키 없는 무료 AI 사이트·접근 방법 영역 표시'
    if ($sourceExpander) {
        try {
            $sourceExpander.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            $sourceList = Find-ById $status 'KeylessDirectorySourcesList'
            Check ($null -ne $sourceList) '무료 AI 목록 소스 목록 표시'
            $sourceMatch = Wait-For {
                $found = @($sourceExpander.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                    [System.Windows.Automation.Condition]::TrueCondition)) | Where-Object {
                        $_.Current.Name -like '*Free LLM API Hub*' -or
                        $_.Current.Name -like '*freellmapihub.com*' -or
                        $_.Current.Name -like '*freellmapihub.com/api/v1/providers.json*'
                    } | Select-Object -First 1
                if ($found) { $found }
            } 5000
            Check ($null -ne $sourceMatch) 'Free LLM API Hub·machine-readable·접근 방법 항목 표시'
            $sourceExpander.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
        }
        catch {
            Check $false 'Free LLM API Hub·machine-readable·접근 방법 항목 표시'
        }
    }
    else {
        Check $false '무료 AI 목록 소스 목록 표시'
        Check $false 'Free LLM API Hub·machine-readable·접근 방법 항목 표시'
    }

    if ($intervalBox) {
        $valuePattern = $intervalBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        $originalInterval = $valuePattern.Current.Value
        $valuePattern.SetValue('7')
        Invoke-Required $status 'ApplySettingsButton' '설정 적용'
        $applied = Wait-For {
            $text = Find-ById (Get-StatusWindow) 'AutoStatusText' ([System.Windows.Automation.ControlType]::Text)
            if ($text -and $text.Current.Name -like '*자동 점검:*7분*') { $text }
        } 10000
        Check ($null -ne $applied) '자동 점검 주기 변경이 상태에 반영'
        $valuePattern.SetValue($originalInterval)
        Invoke-Required $status 'ApplySettingsButton' '설정 복원'
    }
    else { Check $false '자동 점검 주기 변경이 상태에 반영' }

    # 2. 전체 연결 확인 → 사용자 지정 모델만 최소 요청
    Invoke-Required $status 'CheckAllButton' '전체 연결 확인'
    $checked = Wait-For {
        $text = Get-StatusText (Get-StatusWindow)
        if ($text -like '*사용 가능 1개*') { $text }
    } 30000
    Check ($null -ne $checked) '연결 확인 후 사용 가능 상태 표시'
    Check ((Get-StatusText (Get-StatusWindow)) -like '*최근 생성 모델: 없음*') `
        '연결 확인만으로는 최근 생성 모델이 바뀌지 않음'

    $received = Wait-For { if (Test-Path $bodyFile) { [IO.File]::ReadAllText($bodyFile) } }
    Check ($null -ne $received) '상태 확인 요청 수신'
    if ($received) {
        $payload = $received | ConvertFrom-Json
        Check ($payload.model -eq 'stub-model') '상태 확인도 지정한 사용자 모델 사용'
        Check ($payload.max_tokens -eq 1) '상태 확인은 최소 토큰 요청'
    }
    else { Check $false '상태 확인도 기본 무료 모델 지정'; Check $false '상태 확인은 최소 토큰 요청' }

    # 3. 실제 생성을 거친 모델만 '최근 생성 모델'로 표시되는지 확인
    Invoke-Required $status 'CloseButton' '상태 창 닫기'
    # 모달이 완전히 닫히기 전에 툴바를 누르면 클릭이 상태 창으로 흡수되어 생성 창이 열리지 않을 수 있다.
    $closed = Wait-For { $null -eq (Get-StatusWindow) } 10000
    if (-not $closed) { throw '상태 창이 닫히지 않았습니다.' }
    $win = Wait-For { $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond) | Select-Object -First 1 } 10000
    if ($null -eq $win) { throw '편집기 창을 다시 찾을 수 없습니다.' }

    $aiCond = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, 'AI 자동 제작'),
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Window))
    $aiDialog = $null
    for ($attempt = 0; $attempt -lt 3 -and $null -eq $aiDialog; $attempt++) {
        if ($attempt -eq 0) {
            Invoke-Required $win 'AiGenerateButton' 'AI 자동 제작'
        }
        else {
            $aiButton = Find-ById $win 'AiGenerateButton' ([System.Windows.Automation.ControlType]::Button)
            if ($null -ne $aiButton) {
                $aiButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            }
        }
        $aiDialog = Wait-For {
            $found = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $aiCond)
            if ($null -eq $found) {
                $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Children,
                    [System.Windows.Automation.AndCondition]::new($aiCond, $pidCond))
            }
            $found
        } 6000
        if ($null -eq $aiDialog) { Start-Sleep -Milliseconds 300 }
    }
    Check ($null -ne $aiDialog) 'AI 생성 창 표시'
    if ($aiDialog) {
        $assignedModel = Find-ById $aiDialog 'AssignedModelText' ([System.Windows.Automation.ControlType]::Text)
        Check ($null -ne $assignedModel -and $assignedModel.Current.Name -like '*자동 배정*' -and
              $assignedModel.Current.Name -like '*사용자 지정*') 'AI 자동 제작 자동 배정 모델 표시'
        $prompt = Find-ById $aiDialog 'PromptBox' ([System.Windows.Automation.ControlType]::Edit)
        $prompt.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('별빛이 반짝이는 밤')
        Invoke-Required $aiDialog 'GenerateButton' '생성'
        $generated = Wait-For {
            $text = Find-ById $aiDialog 'StatusText' ([System.Windows.Automation.ControlType]::Text)
            if ($text -and $text.Current.Name -like '*AI가 프로젝트를 생성했습니다*') { $text }
        } 30000
        Check ($null -ne $generated) 'AI 생성 완료'
        Invoke-Required $aiDialog 'ModelStatusButton' '모델 상태'
        $status2 = Wait-For { Get-StatusWindow } 15000
        Check ($null -ne $status2) 'AI 생성 창에서 상태 메뉴 열기'
        if ($status2) {
            Check ((Get-StatusText $status2) -like '*최근 생성 모델: 사용자 지정*') '생성에 쓴 모델 표시'
            Invoke-Required $status2 'CloseButton' '상태 창 닫기'
        }
        else { Check $false '생성에 쓴 모델 표시' }
        # 모달을 열고 닫은 뒤에는 이전 요소 참조가 무효화될 수 있으므로 다시 찾는다.
        $aiAgain = Wait-For {
            $found = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $aiCond)
            if ($null -eq $found) {
                $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Children,
                    [System.Windows.Automation.AndCondition]::new($aiCond, $pidCond))
            }
            $found
        } 10000
        if ($aiAgain) { Invoke-Required $aiAgain 'CloseButton' 'AI 생성 창 닫기' }
    }
    else { Check $false 'AI 생성 창에서 상태 메뉴 열기'; Check $false '생성에 쓴 모델 표시' }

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
    if ($envChanged) {
        if ($null -eq $oldEndpoint) { Remove-Item Env:\WSSC_AI_ENDPOINT -ErrorAction SilentlyContinue }
        else { $env:WSSC_AI_ENDPOINT = $oldEndpoint }
        if ($null -eq $oldModel) { Remove-Item Env:\WSSC_AI_MODEL -ErrorAction SilentlyContinue }
        else { $env:WSSC_AI_MODEL = $oldModel }
    }
}

if ($failures.Count -gt 0) {
    Write-Host "실패: $($failures.Count)건"
    exit 1
}
Write-Host '무료 AI 상태 메뉴 실사용 검증 통과'
exit 0
