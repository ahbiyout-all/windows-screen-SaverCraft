#requires -Version 7.0
<#!
    기능별 자아성찰 100회 반복 검증.

    각 라운드는 기능 초점을 돌려 다음을 수행한다.
      1. 버전·브랜드·AI 모델·문서 링크 등 정적 불변식 검사
      2. 스모크 테스트 전체 실행
      3. 초점 기능의 실사용 검증(초기 기능 수만큼과 -RealuseEvery 간격마다, 기본 10라운드)

    결과는 docs/self-review-log.md에 라운드별로 기록한다.
    외부 AI 서비스에는 요청하지 않는다.
#>
[CmdletBinding()]
param(
    [int]$Rounds = 100,
    [int]$RealuseEvery = 10,
    [switch]$SkipRealuse
)

$ErrorActionPreference = 'Stop'
if ($RealuseEvery -lt 0) { $RealuseEvery = 10 }
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Text.UTF8Encoding]::new($false)

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $repo

$focus = @(
    @{ Name = 'AI 자동 제작'; Script = 'Verify-AI.ps1' },
    @{ Name = '무료 AI 상태'; Script = 'Verify-AiStatus.ps1' },
    @{ Name = '편집기 UI'; Script = 'Verify-EditorUI.ps1' },
    @{ Name = '미리보기'; Script = 'Verify-Preview.ps1' },
    @{ Name = '미디어'; Script = 'Verify-Media.ps1' },
    @{ Name = '버전'; Script = 'Verify-Version.ps1' },
    @{ Name = 'About/브랜드'; Script = 'Verify-About.ps1' },
    @{ Name = '패키징·제거'; Script = 'Verify-Uninstall.ps1' },
    @{ Name = '절차적 3D'; Script = 'Verify-3D.ps1' },
    @{ Name = '원형 팔레트'; Script = 'Verify-Color.ps1' },
    @{ Name = '키 기반 AI 미디어'; Script = 'Verify-MediaAi.ps1' },
    @{ Name = 'GIF 생성'; Script = 'Verify-MediaAi.ps1' },
    @{ Name = '템플릿 프리셋'; Script = 'Verify-EditorUI.ps1' }
)

function Read-Text([string]$relative) {
    return [IO.File]::ReadAllText((Join-Path $repo $relative), [Text.UTF8Encoding]::new($false))
}

function Test-StaticInvariants {
    $state = @{ Pass = 0; Failed = [Collections.Generic.List[string]]::new() }
    function Assert([bool]$condition, [string]$name) {
        if ($condition) { $state.Pass++ } else { $state.Failed.Add($name) }
    }

    $version = (Read-Text 'VERSION').Trim()
    $semVer = '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-((?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)(?:\.(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*))*))?(?:\+([0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*))?$'
    $coreVersion = [regex]::Match($version, '^\d+\.\d+\.\d+').Value
    Assert ($version -cmatch $semVer) 'VERSION SemVer 2.0.0 형식'
    Assert ((Read-Text 'README.md') -match "현재 버전:\*\* $version") 'README 현재 버전 일치'
    Assert ((Read-Text 'docs/README.md') -match "현재 버전: \*\*$version\*\*") '문서 목차 현재 버전 일치'
    $noteFile = if (Test-Path (Join-Path $repo "docs\releases\v$version.md")) { $version } else { $coreVersion }
    Assert (Test-Path (Join-Path $repo "docs\releases\v$noteFile.md")) '패치노트 파일 존재'
    Assert ((Read-Text 'docs/CHANGELOG.md') -match "## \[$version\]") 'CHANGELOG 최신 섹션'
    Assert ((Read-Text 'docs/CHANGELOG.md') -match "\[$version\]: releases/v$noteFile.md") 'CHANGELOG 패치노트 링크'

    $providers = Read-Text 'src\ScreenSaverCraft.App\Ai\AiProviders.cs'
    # KeylessDirectorySources의 사이트 항목과 섞이지 않게 KeylessDefaults 블록만 센다.
    $keylessBody = [regex]::Match($providers,
        '(?s)KeylessDefaults\s*=\s*\[\s*(.*?)\n\s{4}\];').Groups[1].Value
    $newCount = [regex]::Matches($keylessBody, 'new\("').Count
    Assert ($newCount -eq 11) "키 없는 무료 모델 11개 등록 (실제 $newCount개)"
    Assert ($providers -notmatch 'sk-[A-Za-z0-9]|Authorization|ApiKey\s*=\s*"[^"]+"') 'AI 소스에 비밀 키·인증 헤더 없음'
    foreach ($id in @('pollinations', 'kilo-auto', 'kilo-baidu', 'kilo-beam', 'kilo-lfm',
                      'kilo-super', 'kilo-openrouter', 'kilo-particle', 'kilo-flint', 'kilo-glyph')) {
        Assert ($providers -match "new\(\""$id\""") "무료 모델 ID $id 등록"
    }
    foreach ($id in @('kilo-dots', 'kilo-north')) {
        Assert ($providers -notmatch "new\(\""$id\""") "404 모델 ID $id 제거"
    }
    Assert ($providers -match 'KiloAltEndpoint') 'Kilo 대체 게이트웨이 등록'

    $directoryModels = Read-Text 'src\ScreenSaverCraft.App\Ai\AiDirectoryModels.cs'
    Assert ($directoryModels -match 'enum AiDirectoryEventKind' -and $directoryModels -match 'record AiModelHealth' -and
            $directoryModels -match 'record AiDirectorySettings' -and $directoryModels -match 'record struct AiQualityProbe') `
        '자동 수집 이벤트·건강도·품질·설정 모델 정의'
    $directoryStore = Read-Text 'src\ScreenSaverCraft.App\Ai\AiDirectoryStore.cs'
    Assert ($directoryStore -match 'ai-directory\.json' -and $directoryStore -match 'File\.Move' -and
            $directoryStore -match 'Uri\.UriSchemeHttps' -and $directoryStore -match 'StoredHealth' -and
            $directoryStore -match 'StoredEvent') '자동 모델 카탈로그 영속 저장·건강도·이력·안전한 URL 검증'
    $directoryCatalog = Read-Text 'src\ScreenSaverCraft.App\Ai\AiProviderCatalog.cs'
    Assert ($directoryCatalog -match 'MaxDiscoveredProviders' -and $directoryCatalog -match 'MaxRetiredProviders' -and
            $directoryCatalog -match 'UsesCustomEndpoint' -and $directoryCatalog -match 'IsBlockedId' -and
            $directoryCatalog -match 'ApplyCycle' -and $directoryCatalog -match 'NextHealth') `
        '자동 등록·종료 제거·차단·건강도 카탈로그와 사용자 지정 예외'
    $directoryMonitor = Read-Text 'src\ScreenSaverCraft.App\Ai\AiDirectoryMonitor.cs'
    Assert ($directoryMonitor -match 'PeriodicTimer' -and $directoryMonitor -match 'Parallel\.ForEachAsync' -and
            $directoryMonitor -match 'AiFailureKind\.ModelUnavailable' -and $directoryMonitor -match 'IsFreeModelId') `
        '주기 점검·무료 모델 수집·404/410 종료 제거 로직'
    Assert ($directoryMonitor -match 'FetchPageAsync' -and $directoryMonitor -match 'NormalizeKey' -and
            $directoryMonitor -match 'ModelListUrls' -and $directoryMonitor -match 'ReviveAsync') `
        '모델 목록 페이지 추적·별칭 정규화·종료 모델 재활성화 로직'
    Assert ($directoryMonitor -match 'FailureScale' -and $directoryMonitor -match 'AiCycleBudget\.ForScale' -and
            $directoryMonitor -match 'EffectiveInterval') '연속 실패 기반 요청 예산·적응형 점검 간격'
    Assert ($directoryMonitor -match '매 대기마다 현재 EffectiveInterval') `
        '예산 변경이 다음 대기 간격에 반영'
    Assert ($directoryModels -match 'record struct AiCycleBudget') '요청 예산 모델 정의'
    Assert ((Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match
            '연속 실패 비율에 따라 요청 예산을 100/50/25%로 축소') '요청 예산 축소 스모크 테스트 포함'
    $diagnostics = Read-Text 'src\ScreenSaverCraft.App\Ai\AiDiagnostics.cs'
    Assert ($diagnostics -match 'Build\(AiDirectoryMonitor' -and $diagnostics -match '기록하지 않는 항목' -and
            $diagnostics -match 'UsesCustomEndpoint' -and $diagnostics -match 'SnapshotFailures') `
        '프롬프트·키·주소를 제외한 지원용 진단 정보 생성'
    $statusXaml = Read-Text 'src\ScreenSaverCraft.App\Windows\AiStatusWindow.xaml'
    Assert ($statusXaml -match 'AutomationProperties.AutomationId="ExportDiagnosticsButton"') `
        '무료 AI 상태 창 진단 내보내기 버튼'
    Assert ((Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match
            '진단 내보내기는 상태만 남기고 프롬프트·키·사용자 지정 주소를 제외') '진단 비밀 정보 제외 스모크 테스트 포함'
    foreach ($id in @('ModelSearchBox', 'ModelSortCombo', 'SortDirectionButton', 'HideBlockedCheck',
                      'FavoriteToggleButton', 'FilterSummaryText')) {
        Assert ($statusXaml -match [regex]::Escape('AutomationProperties.AutomationId="' + $id + '"')) `
            "상태 창 정렬·검색·즐겨찾기 자동화 ID $id"
    }
    $catalogCode = Read-Text 'src\ScreenSaverCraft.App\Ai\AiProviderCatalog.cs'
    Assert ($catalogCode -match 'ToggleFavorite' -and $catalogCode -match 'IsFavoriteId' -and
            $catalogCode -match 'MaxFavoriteProviders') '즐겨찾기 모델 영속 관리'
    $storeCode = Read-Text 'src\ScreenSaverCraft.App\Ai\AiDirectoryStore.cs'
    Assert ($storeCode -match 'Favorites' -and $storeCode -match 'Version = 3') `
        '즐겨찾기 목록을 포함한 자동 점검 저장 스키마'
    Assert ((Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match
            '즐겨찾기 모델은 재시작 후에도 목록 맨 위에 고정') '즐겨찾기 영속 스모크 테스트 포함'
    $generateXaml = Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml'
    Assert ($generateXaml -match 'AutomationProperties.AutomationId="ModelReasonText"') `
        'AI 생성 창 제외·회피 모델 사유 표시 영역'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml.cs') -match
            'AiStatusTracker\.DescribeUnavailable' -and
            (Read-Text 'src\ScreenSaverCraft.App\Ai\AiStatus.cs') -match 'DescribeUnavailable') `
        'AI 생성 창에 차단·비활성 사유 연결'
    Assert ((Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match
            '생성 창에서 차단·비활성 사유 노출') '생성 창 사유 표시 스모크 테스트 포함'
    Assert ($directoryMonitor -notmatch 'sk-[A-Za-z0-9]|Authorization') '자동 점검에 비밀 키·인증 헤더 없음'
    $qualityGenerator = Read-Text 'src\ScreenSaverCraft.App\Ai\RotatingAiGenerator.cs'
    Assert ($qualityGenerator -match 'ProbeQualityAsync' -and $qualityGenerator -match 'AiProjectValidator\.Validate') `
        '자동 등록 전 실제 프로젝트 JSON 품질 탐사'
    Assert ((Read-Text 'tests\ScreenSaverCraft.SmokeTests\ScreenSaverCraft.SmokeTests.csproj') -match
            'AiDirectoryModels\.cs') '자동 수집 모델 소스의 스모크 테스트 링크'
    $aiStatusState = Read-Text 'src\ScreenSaverCraft.App\Ai\AiStatus.cs'
    Assert ($aiStatusState -match 'IsBlocked' -and $aiStatusState -match 'InactiveReason' -and
            $aiStatusState -match 'IReadOnlyList<AiProvider>\? visible') '차단·종료 사유를 표시하는 상태 목록'
    $aiApp = Read-Text 'src\ScreenSaverCraft.App\App.xaml.cs'
    Assert ($aiApp -match 'StartAiDirectoryMonitor' -and $aiApp -match 'OnExit' -and
            $aiApp -match '_aiDirectoryMonitor\?\.Stop') '앱 시작·종료 시 자동 점검 서비스 관리'
    $autoWindow = Read-Text 'src\ScreenSaverCraft.App\Windows\AiStatusWindow.xaml'
    foreach ($id in @('AutoStatusText', 'AutoCheckButton', 'IntervalBox', 'AutoRegisterCheck',
                      'MaxAutoBox', 'ApplySettingsButton', 'SettingsStatusText', 'AiHistoryList',
                      'BlockToggleButton')) {
        Assert ($autoWindow -match [regex]::Escape('AutomationProperties.AutomationId="' + $id + '"')) `
            "자동 점검 UI 자동화 ID $id"
    }
    $smokeForAiDirectory = Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs'
    Assert ($smokeForAiDirectory -match '모델 목록에서 사용 가능한 무료 모델만 자동 등록' -and
            $smokeForAiDirectory -match '404/410 모델은 사용 목록에서 제거' -and
            $smokeForAiDirectory -match '일시적인 5xx 오류는 모델을 제거하지 않고 건강도만 낮춤') `
        '자동 점검·등록·제거 스모크 테스트 포함'
    Assert ($smokeForAiDirectory -match '페이지 모델 목록을 따라가고' -and
            $smokeForAiDirectory -match '연결은 되지만 JSON 생성이 실패한 모델은 자동 등록하지 않음' -and
            $smokeForAiDirectory -match '404로 제외된 모델도 일정 시간 뒤 연결·품질 확인으로 복원' -and
            $smokeForAiDirectory -match '사용자 차단 모델은 다음 점검과 재시작 후에도 자동 등록되지 않음' -and
            $smokeForAiDirectory -match '점검 주기·자동 등록·상한 설정과 변경 이력을 재시작 후 유지') `
        '발견 범위·품질·재활성화·차단·설정 고도화 스모크 테스트 포함'
    $realuseAiDirectory = Read-Text 'tests\realuse\Verify-AiStatus.ps1'
    Assert ($realuseAiDirectory -match '무료 AI 자동 점검 상태 표시' -and
            $realuseAiDirectory -match '자동 점검 주기 변경이 상태에 반영' -and
            $realuseAiDirectory -match '자동 수집 이력 목록 표시' -and
            $realuseAiDirectory -match '모델 차단·해제 버튼 표시') `
        '자동 점검·설정 UI 실사용 검증 포함'

    $wheel = Read-Text 'src\ScreenSaverCraft.App\Controls\ColorWheel.cs'
    Assert ($wheel -match 'class ColorWheel' -and $wheel -match 'OnCreateAutomationPeer') `
        '원형 팔레트 컨트롤과 자동화 노출 등록'
    $converter = Read-Text 'src\ScreenSaverCraft.App\Controls\HsvColorConverter.cs'
    Assert ($converter -match 'RgbToHsv' -and $converter -match 'HsvToRgb') 'HSV 변환기 구현'
    $picker = Read-Text 'src\ScreenSaverCraft.App\Windows\ColorPickerWindow.xaml'
    Assert ($picker -match 'ColorWheel' -and $picker -match 'PresetColorRing') '색상 선택 창에 원형 팔레트 배치'
    Assert (Test-Path (Join-Path $repo 'tests\realuse\Verify-Color.ps1')) '원형 팔레트 실사용 검증 스크립트 존재'

    $mediaModels = Read-Text 'src\ScreenSaverCraft.App\MediaAi\MediaAiModels.cs'
    foreach ($provider in @('Pollinations', 'OpenAI', 'Gemini', 'Runway', 'Custom')) {
        Assert ($mediaModels -match "enum MediaProviderKind[\s\S]*?\b$provider\b") "미디어 제공자 $provider 등록"
    }
    foreach ($model in @('flux.1-schnell', 'veo-3.1-fast', 'gpt-image-2.5-sunburst',
                         'gemini-nano-banana-2.1', 'seedance2_5')) {
        Assert ($mediaModels -match [regex]::Escape($model)) "미디어 기본 모델 $model 등록"
    }
    $keyStore = Read-Text 'src\ScreenSaverCraft.App\MediaAi\ApiKeyStore.cs'
    Assert ($keyStore -match 'ProtectedData\.Protect' -and
            $keyStore -match 'DataProtectionScope\.CurrentUser' -and
            $keyStore -match 'media-keys\.bin') 'DPAPI CurrentUser 키 파일 저장'
    Assert ($keyStore -notmatch 'File\.WriteAllText') '키 파일에 평문 기록 없음'
    $generation = Read-Text 'src\ScreenSaverCraft.App\MediaAi\MediaGenerationService.cs'
    Assert ($generation -match 'ProjectStore\.ImportMedia' -and
            $generation -match 'wssc-media-\{Guid\.NewGuid\(\):N\}') '생성 바이트만 내부 자산으로 가져오기'
    Assert ($generation -match 'Uri\.UriSchemeHttp' -and
            $generation -match 'Uri\.UriSchemeHttps' -and
            $generation -match '안전하지 않은 미디어 URL') 'http/https 미디어 URL만 허용'
    Assert ($generation -match 'Replace\(key, "\*\*\*"') '오류 메시지의 API 키 마스킹'
    foreach ($pair in @(
        @('src\ScreenSaverCraft.App\Windows\ApiKeysWindow.xaml', 'ProviderCombo', '키 관리 제공자 선택'),
        @('src\ScreenSaverCraft.App\Windows\ApiKeysWindow.xaml', 'SaveKeyButton', '키 저장 버튼'),
        @('src\ScreenSaverCraft.App\Windows\MediaGenerateWindow.xaml', 'GenerateButton', '미디어 생성 버튼'),
        @('src\ScreenSaverCraft.App\Windows\MediaGenerateWindow.xaml', 'ResultList', '미디어 생성 결과 목록'),
        @('src\ScreenSaverCraft.App\Windows\EditorWindow.xaml', 'ApiKeysButton', '편집기 키 관리 버튼'),
        @('src\ScreenSaverCraft.App\Windows\EditorWindow.xaml', 'MediaGenerateButton', '편집기 미디어 생성 버튼'))) {
        Assert ((Read-Text $pair[0]) -match [regex]::Escape('AutomationProperties.AutomationId="' + $pair[1] + '"')) `
            "$($pair[2]) 자동화 ID"
    }
    Assert (Test-Path (Join-Path $repo 'tests\realuse\Verify-MediaAi.ps1')) '키 기반 미디어 실사용 검증 스크립트 존재'
    Assert ((Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match 'DPAPI 키 파일 왕복') `
        'DPAPI 키 저장소 스모크 테스트 포함'

    $gifModels = Read-Text 'src\ScreenSaverCraft.App\MediaAi\GifModels.cs'
    Assert ($gifModels -match 'enum GifFrameSource' -and $gifModels -match 'AiImages' -and
            $gifModels -match 'Video' -and $gifModels -match 'UserPhotos') 'GIF 프레임 출처 3종 정의'
    $gifEncoder = Read-Text 'src\ScreenSaverCraft.App\MediaAi\GifEncoder.cs'
    Assert ($gifEncoder -match 'GIF89a' -and $gifEncoder -match 'NETSCAPE2\.0' -and
            $gifEncoder -match 'WriteLzw') '외부 의존성 없는 애니메이션 GIF 인코더'
    Assert ($gifEncoder -match 'nextCode > \(1 << codeSize\)') 'GIF LZW 코드 폭 증가 규칙'
    $gifLoader = Read-Text 'src\ScreenSaverCraft.App\MediaAi\GifFrameLoader.cs'
    Assert ($gifLoader -match 'AllowedExtensions' -and $gifLoader -match 'File\.Exists') '사용자 사진 경로·확장자 검증'
    $gifService = Read-Text 'src\ScreenSaverCraft.App\MediaAi\GifGenerationService.cs'
    Assert ($gifService -match 'ProjectStore\.ImportMedia' -and
            $gifService -match 'ValidateAndGetExtension' -and $gifService -match 'File\.Delete') `
        'GIF 결과만 내부 자산으로 유지하고 중간 파일 정리'
    $gifWindow = Read-Text 'src\ScreenSaverCraft.App\Windows\MediaGenerateWindow.xaml'
    foreach ($id in @('KindCombo', 'GifSourceCombo', 'GifFrameCombo', 'GifDelayBox', 'GifSizeCombo', 'PickPhotosButton')) {
        Assert ($gifWindow -match [regex]::Escape('AutomationProperties.AutomationId="' + $id + '"')) `
            "GIF 생성 UI 자동화 ID $id"
    }
    $gifCode = Read-Text 'src\ScreenSaverCraft.App\Windows\MediaGenerateWindow.xaml.cs'
    Assert ($gifCode -match 'GifGenerationService' -and $gifCode -match 'GifGenerateRequest' -and
            $gifCode -match 'OpenFileDialog') 'GIF 생성 UI와 서비스·사진 선택 연결'
    $smokeForGif = Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs'
    Assert ($smokeForGif -match 'GIF 프레임별로 서로 다른 픽셀이 복원' -and
            $smokeForGif -match '사용자 사진 여러 장을 애니메이션 GIF로 합성' -and
            $smokeForGif -match 'AI 이미지 프레임을 GIF로 합성' -and
            $smokeForGif -match '생성 영상에서 프레임을 추출해 GIF로 합성') 'GIF 3출처 스모크 테스트 포함'
    Assert ((Read-Text 'tests\realuse\Verify-MediaAi.ps1') -match '사용자 사진 여러 장으로 애니메이션 GIF') `
        'GIF UI 실사용 검증 포함'

    # AI 자동 제작의 키 없는 이미지·애니메이션 첨부
    $keylessService = Read-Text 'src\ScreenSaverCraft.App\MediaAi\KeylessImageGenerationService.cs'
    Assert ($keylessService -match 'DefaultImageEndpoint' -and $keylessService -match 'image\.pollinations\.ai' -and
            $keylessService -notmatch 'Authorization|Bearer|AddBearer') `
        '키 없는 이미지 서비스는 고정 주소만 사용하고 인증 헤더 없음'
    Assert ($keylessService -match 'MediaByteValidator\.ValidateAndGetExtension' -and
            $keylessService -match 'ProjectStore\.ImportMedia' -and
            $keylessService -match 'wssc-media-\{Guid\.NewGuid\(\):N\}') `
        '키 없는 이미지도 시그니처 검증 후 GUID 내부 자산으로 저장'
    Assert ($keylessService -match '안전하지 않은 이미지 생성 주소' -and
            $keylessService -match 'string\.Empty') '키 없는 이미지 주소 검증과 빈 키 ID 유지'
    Assert ($generateXaml -match 'AutomationProperties.AutomationId="AttachMediaCheck"' -and
            $generateXaml -match 'AutomationProperties.AutomationId="MediaKindCombo"' -and
            $generateXaml -match 'AutomationProperties.AutomationId="ResultMedia"') `
        'AI 생성 창의 키 없는 미디어 옵션·결과 표시 자동화 ID'
    $generateCode = Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml.cs'
    Assert ($generateCode -match 'KeylessImageGenerationService' -and
            $generateCode -match 'GifFrameSource\.SingleImageMotion' -and
            $generateCode -match 'MediaProjectApplier\.Apply' -and
            $generateCode -match 'ReleaseGeneratedAssets') `
        'AI 생성 창이 키 없는 이미지/GIF를 편집기에 안전하게 연결'
    Assert ($generateCode -match 'BuildMediaPrompt' -and $generateCode -notmatch 'result\.MediaFiles') `
        '이미지 프롬프트는 사용자 입력에서 만들고 AI가 파일을 지정할 수 없음'
    Assert ($gifModels -match 'SingleImageMotion' -and
            (Read-Text 'src\ScreenSaverCraft.App\MediaAi\GifFrameLoader.cs') -match 'MotionFrames') `
        '한 장의 이미지에서 모션 프레임을 만드는 애니메이션 GIF 경로'
    $projectStore = Read-Text 'src\ScreenSaverCraft.Core\ProjectStore.cs'
    Assert ($projectStore -match 'public static bool DeleteMedia' -and
            $projectStore -match 'name\.Contains\("\.\."') '취소·되돌리기 자산 정리도 내부 파일 이름만 허용'
    $keylessSmoke = Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs'
    Assert ($keylessSmoke -match '키 없는 이미지가 내부 자산으로 저장되고 키 ID가 없음' -and
            $keylessSmoke -match '키 없는 이미지 한 장으로 애니메이션 GIF 생성') `
        '키 없는 미디어 스모크 테스트 포함'
    $realuseAi = Read-Text 'tests\realuse\Verify-AI.ps1'
    Assert ($realuseAi -match 'AttachMediaCheck' -and $realuseAi -match 'WSSC_AI_IMAGE_ENDPOINT' -and
            $realuseAi -match '키 없는 이미지 요청에 인증 헤더 없음') '키 없는 미디어 실사용 검증 포함'

    # 1.14.1 자아성찰 수정: 누수·표시 불일치·프로젝트 유실·선택 UI 연동
    Assert ($keylessService -match 'static readonly HttpClient SharedClient' -and
            $keylessService -match 'httpClient \?\? SharedClient' -and
            $keylessService -match 'TimeSpan\.FromSeconds\(120\)') `
        '키 없는 이미지 서비스가 공용 HTTP 클라이언트를 재사용'
    Assert ($generateCode -match 'BuildOptionSummary\(options' -and
            $generateCode -match 'mediaApplied') `
        'AI 생성 결과 옵션 요약이 실제 적용본 기준으로 계산됨'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml.cs') -match 'mediaWarning' -and
            (Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml.cs') -notmatch '생성된 미디어를 추가할 수 없습니다[\s\S]{0,160}return;') `
        '미디어를 붙이지 못해도 AI 텍스트 프로젝트는 유지'
    Assert ($generateXaml -match 'x:Name="MediaKindCombo"[\s\S]{0,320}IsEnabled="\{Binding IsChecked, ElementName=AttachMediaCheck\}"') `
        '미디어 종류 콤보가 자동 첨부 선택과 연동'
    Assert ($keylessSmoke -match '내부 자산을 파일 이름으로 삭제' -and
            $keylessSmoke -match '자산 정리에서 드라이브·구분자·빈 값 거부') `
        '자산 정리 경계 스모크 테스트 포함'

    $presets = Read-Text 'src\ScreenSaverCraft.App\Options\TemplatePresets.cs'
    Assert ([regex]::Matches($presets, 'P\(Templates\.').Count -eq 45) '15종 템플릿 × 3종 프리셋 카탈로그'
    Assert ($presets -match 'ForbiddenKeys[\s\S]{0,240}MediaFiles[\s\S]{0,120}LockOnExit' -and
            $presets -match 'MatchId' -and $presets -match 'IdFromName' -and $presets -match 'ResolveId') `
        '프리셋의 차단 키·복원·추천 규칙'
    Assert ($presets -match 'ExtendedValues' -and $presets -match 'NonPresetKeys' -and
            $presets -match 'TryExtendedValue' -and $presets -match 'ColorThemeCatalog\.Find') `
        '프리셋 확장 시각 옵션·색상 테마 연결'
    Assert ($presets -match 'WatermarkText' -and $presets -match 'MaxFps' -and
            $presets -match 'FontFamilyName') '프리셋이 사용자·전역 설정을 보존'
    $optionsXaml = Read-Text 'src\ScreenSaverCraft.App\Controls\OptionsPanel.xaml'
    Assert ($optionsXaml -match 'AutomationProperties.AutomationId="PresetCombo"') '옵션 패널 프리셋 자동화 ID'
    $optionsCode = Read-Text 'src\ScreenSaverCraft.App\Controls\OptionsPanel.xaml.cs'
    Assert ($optionsCode -match 'Preset_SelectionChanged' -and
            $optionsCode -match 'TemplatePresetCatalog\.Apply' -and
            $optionsCode -match 'TemplatePresetCatalog\.MatchId') '프리셋 선택·템플릿 전환 복원 구현'
    $editorXaml = Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml'
    $editorCode = Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml.cs'
    Assert ($editorXaml -match 'AutomationProperties.AutomationId="RandomizeButton"' -and
            $editorXaml -match 'Click="Randomize_Click"') '옵션 랜덤 주사위 버튼'
    Assert ($editorXaml -match 'AutomationProperties.AutomationId="ResetDefaultsButton"' -and
            $editorXaml -match 'Click="ResetDefaults_Click"') '옵션 기본값 버튼'
    Assert ($editorCode -match 'Randomize_Click' -and $editorCode -match 'OptionsPane\.RandomizeOptions') `
        '옵션 랜덤 주사위 클릭 처리'
    Assert ($editorCode -match 'ResetDefaults_Click' -and $editorCode -match 'OptionsPane\.ResetDefaultOptions') `
        '옵션 기본값 버튼 클릭 처리'
    Assert ($optionsCode -match 'public int RandomizeOptions' -and
            $optionsCode -match 'OptionRandomizer\.Randomize' -and
            $optionsCode -match 'Rebuild\(\);' -and $optionsCode -match 'Notify\(\);') `
        '랜덤 옵션 재생성·UI 반영·프리뷰 알림'
    Assert ($optionsCode -match 'public int ResetDefaultOptions' -and
            $optionsCode -match 'OptionRandomizer\.ResetToDefaults' -and
            $optionsCode -match 'TemplatePresetCatalog\.MatchId') `
        '기본값 복원·프리셋 매칭·UI 반영'
    $randomizerSource = Read-Text 'src\ScreenSaverCraft.App\Options\OptionRandomizer.cs'
    Assert ($randomizerSource -match '"Text"' -and $randomizerSource -match '"FontFamilyName"' -and
            $randomizerSource -match '"MediaFiles"' -and $randomizerSource -match '"LockOnExit"' -and
            $randomizerSource -match '"MaxFps"') '랜덤 주사위 보존 항목'
    Assert ((Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match 'RandomizeButton') `
        '랜덤 주사위 UI 실사용 검증 포함'
    Assert ((Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match 'ResetDefaultsButton') `
        '기본값 버튼 UI 실사용 검증 포함'
    Assert ($editorCode -match 'ApplyTemplateOptions\(info\.Id\)' -and
            $editorCode -match 'PreviewView\.Options = _project\.Options') `
        '템플릿 전환 시 저장본 적용과 프리뷰 바인딩'
    $projectSource = Read-Text 'src\ScreenSaverCraft.Core\ScreenSaverProject.cs'
    Assert ($projectSource -match 'TemplateOptions' -and
            $projectSource -match 'CaptureCurrentTemplateOptions' -and
            $projectSource -match 'ApplyTemplateOptions' -and
            $projectSource -match 'GetTemplateOptions' -and
            $projectSource -match 'LockOnExit' -and $projectSource -match 'MaxFps') `
        '템플릿별 옵션 스냅샷 저장·적용, 잠금·FPS 전역 유지'
    Assert ((Read-Text 'src\ScreenSaverCraft.Core\ProjectStore.cs') -match 'NormalizeTemplateOptions' -and
            (Read-Text 'src\ScreenSaverCraft.Core\ProjectStore.cs') -match 'AllMediaFiles') `
        '템플릿별 옵션 정규화와 스냅샷 미디어 포함'
    Assert ((Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match '템플릿 복귀 시 별빛 옵션 복원') `
        '템플릿별 옵션 UI 실사용 검증 포함'
    $colorThemeSource = Read-Text 'src\ScreenSaverCraft.App\Options\ColorThemes.cs'
    Assert ($colorThemeSource -match '"aurora"' -and $colorThemeSource -match '"sunset"' -and
            $colorThemeSource -match '"forest"' -and $colorThemeSource -match '"galaxy"' -and
            $colorThemeSource -match '"ocean"' -and $colorThemeSource -match '"ember"' -and $colorThemeSource -match '"sakura"' -and
            $colorThemeSource -match '"mint"' -and $colorThemeSource -match '"lavender"' -and
            $colorThemeSource -match '"rose"' -and $colorThemeSource -match '"gold"' -and
            $colorThemeSource -match '"arctic"' -and
            $colorThemeSource -match 'OptionSchema\.For' -and
            $colorThemeSource -match 'AiProjectValidator\.SetOption') `
        '열두 가지 색상 테마 정의와 스키마 기반 적용'
    Assert ($optionsXaml -match 'ColorThemeCombo' -and
            $optionsCode -match 'RefreshColorThemeCombo' -and
            $optionsCode -match 'ColorTheme_SelectionChanged' -and
            $optionsCode -match 'int ApplyColorTheme' -and
            $optionsCode -match 'ColorThemeCatalog\.Apply') `
        '색상 테마 풀다운 UI와 적용 처리'
    Assert ((Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match 'ColorThemeCombo') `
        '색상 테마 UI 실사용 검증 포함'
    $watermarkSchema = (Read-Text 'src\ScreenSaverCraft.App\Options\OptionSchema.cs') +
        (Read-Text 'src\ScreenSaverCraft.Core\SaverOptions.cs')
    Assert ($watermarkSchema -match 'WatermarkText' -and $watermarkSchema -match 'WatermarkImage' -and
            $watermarkSchema -match 'WatermarkPosition' -and $watermarkSchema -match 'WatermarkOpacity' -and
            $watermarkSchema -match 'WatermarkFontFamily' -and $watermarkSchema -match 'WatermarkBold' -and
            $watermarkSchema -match 'WatermarkItalic' -and $watermarkSchema -match 'WatermarkRotation' -and
            $watermarkSchema -match 'WatermarkMargin' -and $watermarkSchema -match 'WatermarkShadow') `
        '워터마크 옵션 스키마 정의'
    Assert ($watermarkSchema -match 'private static readonly OptionField\[\] Watermark' -and
            $watermarkSchema -match 'fields\.AddRange\(Watermark\)') `
        '워터마크 옵션이 모든 템플릿에서 맨 끝에 정렬'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Rendering\RenderEngine.cs') -match 'RotateDegrees' -and
            (Read-Text 'src\ScreenSaverCraft.App\Rendering\RenderEngine.cs') -match 'WatermarkShadow' -and
            (Read-Text 'src\ScreenSaverCraft.App\Rendering\RenderEngine.cs') -match 'WatermarkFontFamily') `
        '워터마크 추가 옵션 렌더링 반영'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Controls\SaverView.xaml.cs') -match 'WatermarkRotation' -and
            (Read-Text 'src\ScreenSaverCraft.App\Controls\SaverView.xaml.cs') -match 'WatermarkFontFamily') `
        '영상 위 워터마크 추가 옵션 반영'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Rendering\RenderEngine.cs') -match 'DrawWatermark' -and
            (Read-Text 'src\ScreenSaverCraft.App\Rendering\RenderEngine.cs') -match '_watermarkBitmap') `
        '워터마크 렌더링 오버레이'
    Assert ($optionsCode -match 'CreateImageAssetField' -and $optionsCode -match 'FieldType\.ImageAsset') `
        '워터마크 이미지 선택 UI'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Controls\SaverView.xaml.cs') -match 'ConfigureWatermarkOverlay') `
        '영상 레이어 위 워터마크 오버레이'
    Assert ((Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match 'OptionWatermarkText') `
        '워터마크 UI 실사용 검증 포함'
    $busyOverlayXaml = Read-Text 'src\ScreenSaverCraft.App\Controls\BusyOverlay.xaml'
    $busyOverlayCode = Read-Text 'src\ScreenSaverCraft.App\Controls\BusyOverlay.xaml.cs'
    Assert ($busyOverlayXaml -match 'BusySpinnerStoryboard' -and
            $busyOverlayXaml -match 'RepeatBehavior="Forever"' -and
            $busyOverlayXaml -match 'BusyOverlaySpinner' -and
            $busyOverlayXaml -match 'IsHitTestVisible="False"' -and
            $busyOverlayCode -match 'void SetBusy' -and
            $busyOverlayCode -match 'storyboard\.Begin') `
        '작업 중 애니메이션 오버레이 정의'
    foreach ($busyWindow in @('AiGenerateWindow', 'MediaGenerateWindow', 'ApiKeysWindow', 'AiStatusWindow')) {
        Assert ((Read-Text "src\ScreenSaverCraft.App\Windows\$busyWindow.xaml") -match 'BusyOverlay') `
            "$busyWindow 작업 중 표시 배치"
        Assert ((Read-Text "src\ScreenSaverCraft.App\Windows\$busyWindow.xaml.cs") -match 'BusyOverlay\.SetBusy' -and
                (Read-Text "src\ScreenSaverCraft.App\Windows\$busyWindow.xaml.cs") -match 'private void SetBusy\(bool busy') `
            "$busyWindow 작업 중 표시 전환"
    }
    Assert ((Read-Text 'tests\realuse\Verify-AI.ps1') -match 'BusyOverlayText' -and
            (Read-Text 'tests\realuse\Verify-AI.ps1') -match 'BusyOverlay') `
        '작업 중 애니메이션 UI 실사용 검증 포함'
    $appThemeCode = Read-Text 'src\ScreenSaverCraft.App\Themes\AppTheme.cs'
    Assert ($appThemeCode -match '"dark"' -and $appThemeCode -match '"light"' -and
            $appThemeCode -match '"ocean"' -and $appThemeCode -match '"sepia"' -and
            $appThemeCode -match 'ContrastRatio' -and
            $appThemeCode -match 'DynamicResource|MergedDictionaries') `
        '앱 테마 4종 정의와 적용'
    $appXaml = Read-Text 'src\ScreenSaverCraft.App\App.xaml'
    Assert ($appXaml -match 'ButtonTextBrush' -and
            $appXaml -match 'HighlightTextBrush' -and
            (Read-Text 'src\ScreenSaverCraft.App\Controls\OptionsPanel.xaml') -match 'AppThemeCombo' -and
            (Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match 'AppThemeCombo') `
        '앱 테마 선택 UI와 동적 리소스 연결'
    Assert ($appXaml -match 'ToolBar\.ButtonStyleKey' -and
            $appXaml -match 'StateOverlay' -and
            $appXaml -match 'TargetName="Chrome" Property="Opacity"' -and
            $appXaml -match 'DisabledTextBrush') `
        '툴바 버튼 글자색·호버·비활성 상태 테마 적용'
    Assert ($appXaml -match 'ThemedToolBarOverflowButtonStyle' -and
            $appXaml -match 'ToolBar\.SeparatorStyleKey' -and
            (Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml') -match 'MainToolBar_Loaded' -and
            (Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml.cs') -match 'ThemeOverflowPopup') `
        '툴바 오버플로 단추·팝업 테마 적용'
    $editorXaml = Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml'
    $readme = Read-Text 'README.md'
    Assert ($editorXaml -match 'DeveloperFooterText' -and
            $editorXaml -match 'AhBiYout-all' -and
            $editorXaml -match 'ahbiyoutvibe\.blogspot\.com' -and
            $editorXaml -match '청운정보시스템' -and
            $readme -match 'GitHub 계정 \(Owner\)' -and
            $readme -match '공식 사용자 표시명 \(Git Author\)') `
        '하단 푸터 제작자·공식 채널 정보'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\ScreenSaverCraft.App.csproj') -match '<ApplicationIcon>app\.ico</ApplicationIcon>' -and
            (Test-Path 'src\ScreenSaverCraft.App\app.ico') -and
            (Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match 'sizes = \[16, 20, 24, 32, 40, 48, 64, 96, 128, 256\]') `
        '앱 아이콘(실행 파일·.scr 공용) 정의'
    $registration = Read-Text 'src\ScreenSaverCraft.Core\ScreensaverRegistration.cs'
    $editorCode = Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml.cs'
    $registeredWindowXaml = Read-Text 'src\ScreenSaverCraft.App\Windows\RegisteredScreensaversWindow.xaml'
    $registeredWindowCode = Read-Text 'src\ScreenSaverCraft.App\Windows\RegisteredScreensaversWindow.xaml.cs'
    Assert ($registration -match 'CreateUniqueFileName' -and
            $registration -match 'GetRegisteredFiles' -and
            $registration -match 'TryDelete' -and
            $registration -match 'IsBuiltIn' -and
            $registration -match '"scrnsave\.scr"' -and
            $registration -match '"Mystify\.scr"' -and
            $editorXaml -match 'RegisterButton' -and
            $editorXaml -match 'UnregisterButton' -and
            $editorXaml -match 'RegistrationText' -and
            $editorCode -match 'ScreensaverRegistration\.CreateUniqueFileName' -and
            $editorCode -match 'new RegisteredScreensaversWindow' -and
            $registeredWindowXaml -match 'RegisteredList' -and
            $registeredWindowXaml -match 'RemoveSelectedButton' -and
            $registeredWindowXaml -match 'SelectAllButton' -and
            $registeredWindowCode -match 'ScreensaverElevation\.TryUnregister' -and
            (Read-Text 'src\ScreenSaverCraft.App\ScreensaverElevation.cs') -match 'Verb = "runas"' -and
            (Read-Text 'src\ScreenSaverCraft.App\ScreensaverElevation.cs') -match 'ResolveHostExecutable') `
        '화면 보호기 목록 새 이름 등록·선택 제거 기능'
    Assert ((Read-Text 'src\ScreenSaverCraft.Core\ScreenSaverProject.cs') -match 'ProjectId' -and
            (Read-Text 'src\ScreenSaverCraft.Core\ProjectStore.cs') -match 'ScreensaverPackageSummary' -and
            (Read-Text 'src\ScreenSaverCraft.Core\ProjectStore.cs') -match 'TryReadPackageSummary' -and
            (Read-Text 'src\ScreenSaverCraft.Core\ProjectStore.cs') -match 'PackageSegmentStream' -and
            $registration -match 'GetRegisteredFilesForProject' -and
            $registration -match 'GetCleanupFileNames' -and
            (Test-Path 'src\ScreenSaverCraft.App\Windows\RegisterScreensaverWindow.xaml') -and
            (Read-Text 'src\ScreenSaverCraft.App\Windows\RegisterScreensaverWindow.xaml') -match 'RegisterNameInput' -and
            (Read-Text 'src\ScreenSaverCraft.App\Windows\RegisterScreensaverWindow.xaml') -match 'RegisterPreviewText' -and
            (Read-Text 'src\ScreenSaverCraft.App\Windows\RegisterScreensaverWindow.xaml') -match 'RegisterCleanupCheck' -and
            $editorCode -match 'new RegisterScreensaverWindow' -and
            $editorCode -match 'GetCleanupFileNames' -and
            (Read-Text 'src\ScreenSaverCraft.App\ScreensaverElevation.cs') -match 'RemoveArgument' -and
            $registeredWindowXaml -match 'RegisteredSearchBox' -and
            $registeredWindowXaml -match 'RegisteredSortBox' -and
            $registeredWindowXaml -match 'ApplySelectedButton' -and
            $registeredWindowXaml -match 'RefreshButton' -and
            $registeredWindowCode -match 'ScreensaverInstaller\.Apply' -and
            $registeredWindowCode -match 'OpenSettings_Click') `
        '등록 이름 입력·이전 등록본 정리·목록 검색/정렬/적용 기능'
    Assert ((Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match '프로젝트 식별자 저장·패키지 왕복' -and
            (Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match '프로젝트 식별자로 같은 프로젝트의 등록본만 구분' -and
            (Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match '방금 등록할 이름은 정리 대상에서 제외' -and
            (Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match '식별자 없는 이전 등록본은 같은 프로젝트 이름으로 정리 대상에 포함') `
        '프로젝트 식별자·이전 등록본 정리 스모크 테스트 포함'
    Assert ((Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match '등록할 새 화면 보호기 이름 생성·정리' -and
            (Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match '같은 이름 등록 시 기존 등록본을 덮어쓰지 않고 새 이름 사용' -and
            (Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match 'Windows 기본 화면보호기는 삭제 차단' -and
            (Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match '등록 목록에는 이 앱 항목만 표시' -and
            (Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match '등록 제거 목록 창 열림' -and
            (Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match 'Windows 기본 화면보호기는 제거 목록에서 제외') `
        '새 이름 등록·선택 제거 스모크/실사용 검증 포함'
    Assert ($appThemeCode -match 'SystemColors\.HighlightBrushKey' -and
            $appThemeCode -match 'InactiveSelectionHighlightBrushKey' -and
            $appThemeCode -match 'SystemColors\.GrayTextBrushKey') `
        '목록 선택·비활성 글자 시스템 브러시 테마 적용'
    Assert ((Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match '앱 테마 4종이 모두 가독성 있는 대비로 정의됨' -and
            (Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs') -match '앱 테마가 목록 선택·비활성 글자 시스템 브러시까지 덮음') `
        '앱 테마 대비·시스템 브러시 스모크 테스트 포함'
    $randomizerCode = Read-Text 'src\ScreenSaverCraft.App\Options\OptionRandomizer.cs'
    Assert ($randomizerCode -match 'RandomizableFields' -and
            $randomizerCode -match 'ParseExcludedKeys' -and
            $randomizerCode -match 'RandomExcludedKeys' -and
            $randomizerCode -match 'excluded\.Contains\(field\.Key\)') `
        '랜덤 제외 옵션 처리'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Controls\OptionsPanel.xaml') -match 'RandomExcludeExpander' -and
            $optionsCode -match 'BuildRandomExcludePanel' -and
            $optionsCode -match 'RandomExclude_Toggled' -and
            (Read-Text 'src\ScreenSaverCraft.Core\SaverOptions.cs') -match 'RandomExcludedKeys' -and
            (Read-Text 'src\ScreenSaverCraft.Core\ProjectStore.cs') -match 'SanitizeRandomExcludedKeys') `
        '랜덤 제외 선택 UI와 저장'
    Assert ((Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match 'RandomExcludeCount') `
        '랜덤 제외 UI 실사용 검증 포함'

    $validatorCode = Read-Text 'src\ScreenSaverCraft.App\Ai\AiProjectValidator.cs'
    Assert ($validatorCode -match 'string PresetId' -and $validatorCode -match 'preset\.Name') `
        'AI 추천 근거에 프리셋 포함'
    $generatorCode = Read-Text 'src\ScreenSaverCraft.App\Ai\PresetProjectGenerator.cs'
    Assert ($generatorCode -match 'TemplatePresetCatalog\.Apply' -and $generatorCode -match 'preset\.Name') `
        '규칙 기반 생성도 프리셋에서 시작'
    $mediaApplier = Read-Text 'src\ScreenSaverCraft.App\MediaAi\MediaProjectApplier.cs'
    Assert ($mediaApplier -match 'IsInternalAsset' -and $mediaApplier -match 'seen\.Add' -and
            $mediaApplier -match 'applied\.PresetId|MediaApplyResult\(target, candidates\.Count, preset\.Id') `
        '생성 미디어의 안전한 자산 검사와 프리셋 전달'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\MediaGenerateWindow.xaml.cs') -match 'GenerationPrompt') `
        '생성 프롬프트를 옵션 추천에 재사용'

    $providerRouter = Read-Text 'src\ScreenSaverCraft.App\Ai\AiProviderRouter.cs'
    Assert ($providerRouter -match 'Analyze\(AiGenerateRequest' -and
            $providerRouter -match 'OrderForRequest' -and
            $providerRouter -match 'Fast' -and $providerRouter -match 'Compact' -and
            $providerRouter -match 'StrictAccuracy' -and $providerRouter -match 'Creative' -and
            $providerRouter -match 'Reasoning' -and $providerRouter -match 'Multilingual' -and
            $providerRouter -match 'AiModelHealth' -and $providerRouter -match 'AiModelStatus') `
        '요구 사항 기반 모델 자동 배정 + 건강도·가용성·즐겨찾기'
    $rotatingCode = Read-Text 'src\ScreenSaverCraft.App\Ai\RotatingAiGenerator.cs'
    Assert ($rotatingCode -match 'AiProviderRouter\.OrderForRequest' -and
            $rotatingCode -match 'RequirementInstruction' -and
            $rotatingCode -match 'providers is null') '요구 사항 순서 배정 + 모델 힌트 + injected order 보존'
    $generateCode0 = Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml.cs'
    Assert ($generateCode0 -match 'AiProviderRouter\.Rank' -and
            $generateCode0 -match 'AssignedModelText' -and
            $generateCode0 -match 'PromptBox\.TextChanged' -and
            $generateCode0 -match 'MoodCombo\.SelectionChanged') 'AI 자동 제작 자동 배정 모델 실시간 표시'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml') -match 'AutomationProperties.AutomationId="AssignedModelText"') `
        '자동 배정 모델 자동화 ID'
    Assert ($editorCode -match 'applied\.PresetId' -and $editorCode -match 'IdFromName') `
        '편집기가 AI·미디어 프리셋을 패널에 반영'
    $aiGenerate = Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml'
    foreach ($id in @('ResultChanges', 'UndoButton')) {
        Assert ($aiGenerate -match [regex]::Escape('AutomationProperties.AutomationId="' + $id + '"')) `
            "AI 생성 결과 미리보기 자동화 ID $id"
    }
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml.cs') -match 'Undo_Click' -and
            (Read-Text 'src\ScreenSaverCraft.App\Ai\AiProjectValidator.cs') -match 'DescribeChanges') `
        'AI 생성 결과 되돌리기·변경 내역 연결'
    $generateCode = Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml.cs'
    Assert ($generateCode -match 'Catalog\.SettingsChanged' -and $generateCode -match 'Catalog_SettingsChanged') `
        '상태 창 설정 변경 시 생성 창 모델 목록 즉시 갱신'
    $reviewScript = Read-Text 'tests\realuse\Invoke-SelfReview.ps1'
    Assert ($reviewScript -match [regex]::Escape('$RealuseEvery') -and
            $reviewScript -match [regex]::Escape('$round % $RealuseEvery -eq 0')) `
        '자아성찰의 실사용 검증 병행 간격 설정'
    Assert ($reviewScript -match '항목: ' -and
            $reviewScript.Contains('$_ -replace ''^FAIL')) `
        '실사용 실패 시 실패 항목 이름 기록'
    $smokeCode = Read-Text 'tests\ScreenSaverCraft.SmokeTests\Program.cs'
    $aiProvidersCode = Read-Text 'src\ScreenSaverCraft.App\Ai\AiProviders.cs'
    $directoryMonitorCode = Read-Text 'src\ScreenSaverCraft.App\Ai\AiDirectoryMonitor.cs'
    $aiStatusXaml = Read-Text 'src\ScreenSaverCraft.App\Windows\AiStatusWindow.xaml'
    Assert ($aiProvidersCode -match 'KeylessDirectorySources' -and
            $aiProvidersCode -match 'Free LLM API Hub' -and
            $aiProvidersCode -match 'freellmapihub\.com/api/v1/providers\.json' -and
            $aiProvidersCode -match 'MachineReadableUrl' -and $aiProvidersCode -match 'AccessMethod') `
        '키 없는 무료 AI 목록 사이트·machine-readable 소스·접근 방법'
    Assert ($directoryMonitorCode -match 'ReadBool\(item, "isFree"\)' -and
            $directoryMonitorCode -match 'ReadBool\(item, "is_free"\)' -and
            $directoryMonitorCode -match 'item\.IsFree \|\| IsFreeModelId\(item\.Id\)' -and
            $directoryMonitorCode -match 'ProbeQualityAsync') `
        'provider 무료 메타데이터 + 연결·JSON 품질 검증 자동 갱신'
    Assert ($aiStatusXaml -match 'KeylessDirectorySourcesList' -and
            $aiStatusXaml -match 'Loc Auto\.Ai\.FreeSites' -and
            (Read-Text 'src\ScreenSaverCraft.App\Properties\Resources.resx') -match 'name="Auto\.Ai\.FreeSites"') `
        '무료 AI 소스·접근 방법 UI 표시'
    Assert ($smokeCode -match '키 없는 무료 AI 목록 사이트·machine-readable 소스·접근 방법' -and
        ($smokeCode -match 'Free LLM API Hub' -or
         $smokeCode -match 'freellmapihub\.com')) '키 없는 무료 AI 목록 소스 스모크 테스트 포함'
    Assert ($smokeCode -match 'ID 이름이 아닌 provider `isFree` 메타데이터로 무료 모델 자동 갱신' -and
            $smokeCode -match 'isFree') 'provider 무료 메타데이터 스모크 테스트 포함'
    Assert ($smokeCode -match '14종 템플릿 × 3종 프리셋 등록' -and
            $smokeCode -match '안전한 자산이 없으면 템플릿·프리셋·잠금 설정을 바꾸지 않음') `
        '프리셋·미디어 안전성 스모크 테스트 포함'
    Assert ($smokeCode -match '모든 프리셋이 템플릿별 적용 가능한 시각 옵션을 빠짐없이 다룸' -and
            $smokeCode -match '잔잔한 프리셋이 색상·퍼짐 확장 옵션까지 적용' -and
            $smokeCode -match '화려한 프리셋 색상이 선셋 네온 테마와 일치') `
        '프리셋 확장 옵션 스모크 테스트 포함'
    Assert ((Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match 'PresetCombo' -and
            (Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match '프리셋이 색상 옵션도 함께 적용') `
        '프리셋 UI 실사용 검증 포함'

    foreach ($url in @('https://github.com/ahbiyout-all/windows-screen-SaverCraft',
                       'https://ahbiyoutvibe.blogspot.com/')) {
        Assert ((Read-Text 'README.md') -match [regex]::Escape($url)) "브랜드 링크 $url"
    }
    $about = Read-Text 'src\ScreenSaverCraft.App\Windows\AboutWindow.xaml'
    Assert ($about -match 'AhBiYout|청운정보시스템') 'About 창 제작자 표기'
    Assert ((Read-Text 'README.md') -match 'MIT License|MIT 라이선스') 'MIT 라이선스 표기'
    $releaseGuide = Read-Text 'docs\RELEASE.md'
    Assert ($releaseGuide -match '검증 결과 수치는 실행 로그를 확인한 뒤에만 기재' -and
            $releaseGuide -match '미실행 항목은 `미실행`으로 표시' -and
            $releaseGuide -match '실제 실행 로그') '배포 문서의 검증 결과 기재 규칙'
    Assert ((Read-Text 'docs\releases\TEMPLATE.md') -match '검증을 실제로 실행한 뒤') `
        '패치노트 템플릿의 검증 결과 기재 규칙'

    $appXaml = Read-Text 'src\ScreenSaverCraft.App\App.xaml'
    Assert ($appXaml -match 'IsEnabled" Value="False"[\s\S]{0,120}DisabledTextBrush') `
        '비활성 버튼의 어두운 글자 지정'
    Assert ($appXaml -match 'TargetType="ComboBoxItem"' -and
            $appXaml -match 'Property="IsHighlighted"' -and
            $appXaml -match 'Property="IsSelected"' -and
            $appXaml -match 'HighlightBrush' -and $appXaml -match 'HighlightTextBrush') `
        '드롭다운 선택·강조 항목의 어두운 글자 지정'
    Assert ($appXaml -match 'TargetType="MenuItem"' -and $appXaml -match 'TargetType="ContextMenu"' -and
            $appXaml -match 'TargetType="ToolTip"') '팝업 메뉴·툴팁 어두운 배경 지정'
    Assert ($appXaml -match 'TargetType="ListBoxItem"' -and $appXaml -match 'TargetType="ListViewItem"' -and
            $appXaml -match 'Property="IsMouseOver"') '목록 선택·마우스 오버 글자 지정'
    $renderEngineCode = Read-Text 'src\ScreenSaverCraft.App\Rendering\RenderEngine.cs'
    Assert ($renderEngineCode -match 'EnsureTextContrast' -and
            $renderEngineCode -match 'ContrastRatio' -and
            ([regex]::Matches($renderEngineCode, 'EnsureTextContrast\(').Count -ge 5)) `
        '화면보호기 글자색 대비 보정'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml') -match 'Description[^\r\n]*SecondaryTextBrush') `
        '선택된 템플릿 설명 글자색 대비 개선'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml') -match 'Background="#99000000"') `
        '미리보기 안내 글자 배경 지정'
    $buttonForegrounds = @()
    Get-ChildItem 'src\ScreenSaverCraft.App\Windows\*.xaml' | ForEach-Object {
        $buttonForegrounds += [regex]::Matches([IO.File]::ReadAllText($_.FullName), '<Button\b[^>]*Foreground="White"')
    }
    Assert ($buttonForegrounds.Count -eq 0) '비활성 버튼에 흰 글자를 강제하지 않음'
    $aiXaml = Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml'
    $moodCombo = [regex]::Match($aiXaml, '<ComboBox x:Name="MoodCombo"[\s\S]*?</ComboBox>').Value
    Assert ($moodCombo -ne '' -and $moodCombo -notmatch 'Foreground="White"') `
        '분위기 콤보의 밝은 배경에 흰 글자 금지'
    $statusXaml = Read-Text 'src\ScreenSaverCraft.App\Windows\AiStatusWindow.xaml'
    Assert ($statusXaml -match 'GridViewColumnHeader[\s\S]{0,400}Foreground" Value="(\{DynamicResource [A-Za-z]+Brush\}|White)"') `
        'AI 상태 열 머리글의 대비색 지정'
    Assert ($statusXaml -match 'VirtualizingStackPanel\.IsVirtualizing="False"') `
        'AI 상태 목록의 전체 행 UI 자동화 노출'

    $options = Read-Text 'src\ScreenSaverCraft.Core\SaverOptions.cs'
    foreach ($template in @('starfield', 'bubbles', 'matrix', 'particles', 'slideshow', 'video',
                            'clocktext', 'aurora', 'snow', 'fireworks', 'aiart',
                            'threedshape', 'threedgalaxy', 'threedparticles', 'planet')) {
        Assert ($options -match [regex]::Escape("`"$template`"")) "템플릿 $template 등록"
    }

    foreach ($key in @('Bloom', 'Vignette', 'Grain', 'NebulaDrift', 'ShootingStars', 'BubbleDepth',
                       'MatrixMutation', 'ParticleWind', 'ParticleGlow', 'AuroraReflection',
                       'SnowGust', 'SnowAccumulate', 'FireworkShape', 'FireworkSecondary', 'FireworkFinale',
                       'BlurBackground', 'KenBurnsStyle', 'ShowSeconds', 'TextAlignment', 'LineSpacing',
                       'DateFormat', 'AnalogSweep', 'TextOutline', 'AiArtPulse', 'AiArtTextMotion',
                       'AiArtPaletteCycle', 'ThreeDMaterial', 'ThreeDOutline', 'ThreeDReflection',
                       'ThreeDDifferential', 'ThreeDDust', 'ThreeDConnect', 'ThreeDDepthFog')) {
        Assert ($options -match "(?m)^\s*public \S+ $key \{") "1.15.0 옵션 $key 정의"
    }
    $frameEffects = Read-Text 'src\ScreenSaverCraft.App\Rendering\FrameEffects.cs'
    Assert ($frameEffects -match 'FitScene' -and $frameEffects -match 'MaxSceneWidth = 3840' -and
            $frameEffects -match 'DrawBloom' -and $frameEffects -match 'EnsureVignette' -and
            $frameEffects -match 'EnsureGrain' -and $frameEffects -match 'RenderScale') `
        '블룸·비네트·그레인 후처리와 4K 제한·자동 해상도'
    $renderEngine = Read-Text 'src\ScreenSaverCraft.App\Rendering\RenderEngine.cs'
    Assert ($renderEngine -match '_frameScale' -and $renderEngine -match 'FrameEffects\.FitScene' -and
            $renderEngine -match 'ExplodeAt' -and $renderEngine -match 'ThreeDDifferential' -and
            $renderEngine -match 'DrawConnections') '시간 기반 렌더·불꽃·3D 확장 연결'
    $presetSource = Read-Text 'src\ScreenSaverCraft.App\Options\TemplatePresets.cs'
    Assert ($presetSource -match 'NewKeys' -and $presetSource -match 'ignoreNewKeys') `
        '1.15.0 이전 프로젝트 프리셋 호환'
    $schemaSource = Read-Text 'src\ScreenSaverCraft.App\Options\OptionSchema.cs'
    foreach ($value in @('topleft', 'top', 'topright', 'left', 'center', 'right',
                         'bottomleft', 'bottom', 'bottomright')) {
        Assert ($schemaSource -match [regex]::Escape("SelectItem(`"$value`"")) "시계 위치 $value"
    }
    foreach ($design in @('auto', 'digital', 'analog', 'flip', 'minimal', 'rings', 'binary', 'word', 'neon')) {
        Assert ($schemaSource -match [regex]::Escape("SelectItem(`"$design`"")) "시계 디자인 $design"
    }
    Assert ($renderEngine -match 'ResolveClockDesign' -and $renderEngine -match 'DrawFlipClock' -and
            $renderEngine -match 'DrawRingClock' -and $renderEngine -match 'DrawBinaryClock' -and
            $renderEngine -match 'DrawWordClock' -and $renderEngine -match 'DrawNeonClock') `
        '시계 디자인 8종 렌더러 연결'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Controls\OptionsPanel.xaml.cs') -match '"Option" \+ field\.Key') `
        '동적 옵션 자동화 ID'
    Assert ($smokeCode -match '30fps와 120fps가 같은 시간에 같은 시뮬레이션 상태' -and
            $smokeCode -match '1.15.0 신규 옵션이 45개 프리셋에 모두 명시됨' -and
            $smokeCode -match '비네트가 화면 가장자리를 어둡게 만듦' -and
            $smokeCode -match '시계 디자인 8종이 모두 실제 픽셀 출력' -and
            $smokeCode -match '자동 시계 디자인은 기존 아날로그 스위치를 그대로 따름') `
        '1.15.0 후처리·시간·프리셋·시계 디자인 스모크 테스트 포함'
    Assert ((Read-Text 'tests\realuse\Verify-EditorUI.ps1') -match 'OptionClockDesign') `
        '시계 디자인 UI 실사용 검증 포함'
    Assert ($smokeCode -match '랜덤 주사위 클릭할 때마다 새로운 옵션 조합' -and
            $smokeCode -match '랜덤 주사위가 스키마 범위·형식·허용 값 유지') `
        '랜덤 주사위 스모크 테스트 포함'
    Assert ($smokeCode -match '랜덤 제외 옵션이 주사위에서도 유지됨' -and
            $smokeCode -match '랜덤 제외 후에도 나머지 옵션은 무작위로 바뀜' -and
            $smokeCode -match '랜덤 제외 선택이 템플릿별 저장본에 저장·복원됨') `
        '랜덤 제외 옵션 스모크 테스트 포함'
    Assert ($smokeCode -match '기본값 버튼이 모든 템플릿의 시각 옵션을 기본값으로 복원' -and
            $smokeCode -match '기본값 버튼이 문구·글꼴·미디어·잠금·성능·템플릿 보존') `
        '기본값 버튼 스모크 테스트 포함'
    Assert ($smokeCode -match '템플릿별 옵션이 프로젝트 파일에 저장·복원' -and
            $smokeCode -match 'TemplateOptions 없는 구 프로젝트를 현재 템플릿 저장본으로 보정') `
        '템플릿별 옵션 저장·구형식 호환 스모크 테스트 포함'
    Assert ($smokeCode -match '열두 가지 색상 테마가 네 색상으로 정의됨' -and
            $smokeCode -match '색상 테마가 현재 템플릿의 색상 옵션에만 적용됨') `
        '열두 가지 색상 테마 스모크 테스트 포함'
    Assert ($smokeCode -match '배경과 같은 글자색도 대비를 보정해 표시') `
        '화면보호기 글자 대비 보정 스모크 테스트 포함'
    Assert ($smokeCode -match '워터마크 문구가 오른쪽 아래에 표시됨' -and
            $smokeCode -match '워터마크 이미지가 오른쪽 아래에 표시됨' -and
            $smokeCode -match '워터마크가 템플릿별 저장본에 저장·복원됨') `
        '워터마크 스모크 테스트 포함'
    Assert ($smokeCode -match '워터마크 새 옵션 기본값은 기존 표시와 동일' -and
            $smokeCode -match '워터마크 굵게가 렌더에 반영됨' -and
            $smokeCode -match '워터마크 회전 각도가 렌더에 반영됨' -and
            $smokeCode -match '워터마크 여백이 커지면 모서리에서 떨어져 표시됨') `
        '워터마크 추가 옵션 스모크 테스트 포함'

    foreach ($file in @('publish\AhBiYout Screen SaverCraft.exe', 'publish\AhBiYout Screen SaverCraft.scr',
                        'installer\output\AhBiYout Screen SaverCraft Setup.exe')) {
        # 릴리스 산출물은 환경에 따라 없을 수 있으므로 존재할 때만 확인한다.
        if (Test-Path (Join-Path $repo $file)) { $state.Pass++ }
    }

    $uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}_is1'
    $installLoc = if (Test-Path $uninstallKey) { (Get-ItemProperty -Path $uninstallKey -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation } else { $null }
    $installDir = if ($installLoc) { ([string]$installLoc).TrimEnd('\') } else { Join-Path $env:LOCALAPPDATA 'Programs\AhBiYout Screen SaverCraft' }
    $installed = Join-Path $installDir 'AhBiYout Screen SaverCraft.exe'
    if (Test-Path $installed) {
        $fileVersion = (Get-Item $installed).VersionInfo.ProductVersion
        # 설치본이 현재 작업 버전과 다를 수 있음(이전 릴리스 설치). 설치된 경우 버전 형식만 확인.
        Assert ($fileVersion -match '^\d+\.\d+\.\d+') "설치본 제품 버전 형식 $fileVersion"
    }

    Assert ((Test-Path (Join-Path $repo '.github\workflows\ci.yml')) -and
            (Read-Text '.github\workflows\ci.yml') -match 'Smoke tests') 'GitHub Actions CI 빌드·스모크 워크플로'
    Assert ((Test-Path (Join-Path $repo '.github\workflows\release.yml')) -and
            (Read-Text '.github\workflows\release.yml') -match 'softprops/action-gh-release') 'GitHub Actions 릴리스 초안 워크플로'
    Assert ((Read-Text 'src\ScreenSaverCraft.Core\ScreenSaverProject.cs') -match 'PlaylistTemplates' -and
            (Read-Text 'src\ScreenSaverCraft.App\Windows\RuntimeWindow.xaml.cs') -match 'PlaylistRotation' -and
            (Test-Path (Join-Path $repo 'src\ScreenSaverCraft.App\Windows\PlaylistWindow.xaml'))) '재생목록 편집·런타임 순환 구현'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml.cs') -match 'DraftStore\.Save' -and
            (Read-Text 'src\ScreenSaverCraft.Core\DraftStore.cs') -match 'MaxDraftBytes') '자동 저장·복구 구현'
    Assert ($smokeCode -match '재생목록 순환 순서' -and $smokeCode -match '자동 저장 초안 왕복' -and
            $smokeCode -match '대표 템플릿 골든 장면 지문 유지') '재생목록·자동 저장·골든 테스트 스모크'
    Assert ($renderEngineCode -match '_auroraLayer') '오로라 저해상도 레이어 최적화'

    Assert ((Read-Text 'src\ScreenSaverCraft.App\Ai\TextAiSettings.cs') -match 'ProtectedData' -and
            (Read-Text 'src\ScreenSaverCraft.App\Ai\TextAiSettings.cs') -match 'DataProtectionScope.CurrentUser') '텍스트 AI 키 DPAPI 보호'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\AiGenerateWindow.xaml') -match 'TextAiSettingsButton' -and
            (Test-Path (Join-Path $repo 'src\ScreenSaverCraft.App\Windows\TextAiWindow.xaml'))) '텍스트 AI 설정 UI'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Ai\RotatingAiGenerator.cs') -match 'provider.AuthHeader' -and
            (Read-Text 'src\ScreenSaverCraft.App\Ai\RotatingAiGenerator.cs') -match 'TryAddWithoutValidation') '텍스트 AI 인증 헤더 적용'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Ai\AiProviderRouter.cs') -match 'TextAiSettings.ProviderId') '사용자 텍스트 AI 우선 라우팅'
    Assert ($smokeCode -match '텍스트 AI 설정 DPAPI 암호화 왕복' -and
            $smokeCode -match '사용자 텍스트 AI 인증 헤더 전송·본문 미포함') '텍스트 AI 설정·인증 스모크'

    Assert ((Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'https://api\.github\.com/repos/' -and
            (Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'Owner = "ahbiyout-all"' -and
            (Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'Repository = "windows-screen-SaverCraft"' -and
            (Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'UriSchemeHttps') '업데이트 확인 HTTPS API'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'SHA256' -and
            (Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'AssetSha256' -and
            (Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'MaxDownloadBytes') '업데이트 자산 해시·크기 검증'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml') -match 'AppVersionText' -and
            (Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml') -match 'UpdateButton') '하단 버전 표시·업데이트 버튼'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml.cs') -match 'ShouldAutoCheck' -and
            (Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml.cs') -match 'DownloadAsync') '자동 확인·업데이트 다운로드'
    Assert ($smokeCode -match '업데이트 버전 비교' -and $smokeCode -match '업데이트 릴리스 자산 선택' -and
            $smokeCode -match '업데이트 SHA-256 불일치 거부') '업데이트 확인·검증 스모크'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\App.xaml.cs') -match 'EditorMutexName' -and
            (Read-Text 'src\ScreenSaverCraft.App\App.xaml.cs') -match 'EventWaitHandle' -and
            (Read-Text 'src\ScreenSaverCraft.App\App.xaml.cs') -match 'TryEnterEditorSingleInstance' -and
            (Read-Text 'src\ScreenSaverCraft.App\App.xaml.cs') -match 'MainWindow = editor') `
        '편집기 단일 인스턴스 가드·기존 창 활성화'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'BuildUpdateLauncherScript' -and
            (Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'AppendUpdateLog' -and
            (Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match 'run-update\.ps1' -and
            (Read-Text 'src\ScreenSaverCraft.App\Update\UpdateService.cs') -match '/LOG=') `
        '업데이트 설치 로그·실패 시 자동 재실행 스크립트'
    Assert ((Read-Text 'src\ScreenSaverCraft.Core\ProjectStore.cs') -match 'BackupExtension' -and
            (Read-Text 'src\ScreenSaverCraft.Core\ProjectStore.cs') -match 'LoadCore\(backup\)') `
        '프로젝트 저장 백업(.bak)·손상 시 자동 폴백'
    Assert ((Read-Text 'src\ScreenSaverCraft.Core\SaverOptions.cs') -match 'BackgroundMusicVolume' -and
            (Read-Text 'src\ScreenSaverCraft.App\Controls\SaverView.xaml.cs') -match 'ConfigureBgmLayer' -and
            (Read-Text 'src\ScreenSaverCraft.App\Controls\SaverView.xaml.cs') -match 'MediaPlayer') `
        '슬라이드·영상 배경 음악 옵션·재생'
    Assert ((Read-Text 'installer\AhBiYout Screen SaverCraft.iss') -match 'Name: "english"' -and
            (Read-Text 'installer\AhBiYout Screen SaverCraft.iss') -match '\[CustomMessages\]' -and
            (Read-Text 'installer\AhBiYout Screen SaverCraft.iss') -match '\{cm:SettingsShortcut\}') `
        'Inno 설치 스크립트 한국어·영어 언어 및 사용자 메시지'
    Assert ($smokeCode -match '손상된 프로젝트는 \.bak 자동 폴백으로 복구' -and
            $smokeCode -match '배경 음악 옵션 프로젝트 저장·로드 왕복' -and
            $smokeCode -match '업데이트 실행 스크립트가 설치 대기·종료 코드 로그·앱 재실행을 포함' -and
            $smokeCode -match 'KO/EN 리소스 키 일치·편집기 영문 번역 누락 없음') `
        '백업 복구·배경 음악·업데이트 스크립트·다국어 스모크'
    Assert ((Read-Text 'src\ScreenSaverCraft.App\Rendering\RenderEngine.cs') -match '_matrixGlyphs' -and
            (Read-Text 'src\ScreenSaverCraft.App\Rendering\RenderEngine.cs') -match 'PlanetCloudLayout' -and
            (Read-Text 'src\ScreenSaverCraft.App\Rendering\FrameEffects.cs') -match 'divisor' -and
            (Read-Text 'src\ScreenSaverCraft.App\Rendering\FrameEffects.cs') -match 'EffectiveOverlayScale') `
        '매트릭스 글리프 캐시·행성 레이아웃/할당 감소·4K 후처리 적응'

    Assert ($options -match 'ClockMode' -and $options -match 'ClockSpanMinutes' -and
            $options -match 'ClockExtraZones') '시계 모드·시간대 옵션'
    Assert ($schemaSource -match 'ClockMode' -and $schemaSource -match 'ClockExtraZones') '시계 모드·시간대 스키마'
    Assert ($smokeCode -match '카운트다운 시간이 경과에 따라 감소' -and
            $smokeCode -match '추가 시간대 파싱') '시계 모드·시간대 스모크'

    Assert (((Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml') -match 'AutomationProperties.Name="프로젝트 이름"' -or
             (Read-Text 'src\ScreenSaverCraft.App\Windows\EditorWindow.xaml') -match 'Loc Auto\.ProjectName') -and
            ((Read-Text 'src\ScreenSaverCraft.App\Windows\PlaylistWindow.xaml') -match 'AutomationProperties.Name="재생 순서"' -or
             (Read-Text 'src\ScreenSaverCraft.App\Windows\PlaylistWindow.xaml') -match 'Loc Auto\.Playlist\.Order') -and
            ((Read-Text 'src\ScreenSaverCraft.App\Windows\TextAiWindow.xaml') -match 'AutomationProperties.Name="최대 토큰"' -or
             (Read-Text 'src\ScreenSaverCraft.App\Windows\TextAiWindow.xaml') -match 'Loc Auto\.TextAi\.MaxTokens')) '주요 입력 컨트롤 접근성 이름'

    $broken = @()
    Get-ChildItem -Recurse -Include *.md -Path $repo |
        Where-Object { $_.FullName -notmatch '\\(bin|obj|publish|installer)\\' } |
        ForEach-Object {
            foreach ($m in [regex]::Matches([IO.File]::ReadAllText($_.FullName), '\[[^\]]*\]\(([^)\s]+)\)')) {
                $target = ($m.Groups[1].Value -split '#')[0]
                if ($target -eq '' -or $target -match '^(https?:|mailto:)') { continue }
                $path = [IO.Path]::GetFullPath((Join-Path $_.Directory.FullName ($target -replace '%20', ' ')))
                if (-not (Test-Path $path)) { $broken += $target }
            }
        }
    Assert ($broken.Count -eq 0) "깨진 문서 링크 $($broken.Count)건"

    return @{ Pass = $state.Pass; Failed = $state.Failed.ToArray() }
}

function Invoke-Smoke {
    try {
        $out = & dotnet run --project tests/ScreenSaverCraft.SmokeTests -c Release --no-build 2>&1
        $code = $LASTEXITCODE
        $passes = @($out | Select-String -SimpleMatch 'PASS').Count
        $fails = @($out | Select-String -SimpleMatch 'FAIL').Count
        return @{ Ok = ($code -eq 0 -and $fails -eq 0); Pass = $passes; Fail = $fails }
    }
    catch {
        return @{ Ok = $false; Pass = 0; Fail = 1 }
    }
}

function Invoke-Realuse([string]$script) {
    try {
        $out = @(& pwsh -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo "tests\realuse\$script") 2>&1 |
            ForEach-Object { $_.ToString() })
        $code = $LASTEXITCODE
        $passes = @($out | Where-Object { $_ -like 'PASS *' }).Count
        $failLines = @($out | Where-Object { $_ -like 'FAIL *' })
        # 어느 검증 항목이 실패했는지 로그에 남겨 간헐적 실패의 원인을 추적할 수 있게 한다.
        $names = @($failLines | ForEach-Object { ($_ -replace '^FAIL\s+', '').Trim() } | Where-Object { $_ -ne '' })
        return @{ Ok = ($code -eq 0 -and $failLines.Count -eq 0); Pass = $passes; Fail = $failLines.Count; Names = $names }
    }
    catch {
        return @{ Ok = $false; Pass = 0; Fail = 1; Names = @('스크립트 예외') }
    }
}

# --no-build로 반복 실행하므로 최신 소스를 한 번 빌드해 둔다.
& dotnet build 'AhBiYout Screen SaverCraft.slnx' -c Release 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw '사전 빌드에 실패했습니다.' }

$rows = [Collections.Generic.List[string]]::new()
$allFailed = [Collections.Generic.List[string]]::new()
$executedReal = [Collections.Generic.List[string]]::new()
$sw = [Diagnostics.Stopwatch]::StartNew()

for ($round = 1; $round -le $Rounds; $round++) {
    $item = $focus[($round - 1) % $focus.Count]
    $static = Test-StaticInvariants
    $smoke = Invoke-Smoke
    $real = $null
    $shouldRunReal = -not $SkipRealuse -and
        ($round -le $focus.Count -or ($RealuseEvery -gt 0 -and $round % $RealuseEvery -eq 0))
    if ($shouldRunReal) {
        $real = Invoke-Realuse $item.Script
        $executedReal.Add($item.Script)
    }

    foreach ($f in $static.Failed) {
        $message = "라운드 $round 정적: $f"
        $allFailed.Add($message)
        Write-Host "FAIL $message"
    }
    if (-not $smoke.Ok) {
        $message = "라운드 $round 스모크: PASS=$($smoke.Pass) FAIL=$($smoke.Fail)"
        $allFailed.Add($message)
        Write-Host "FAIL $message"
    }
    if ($real -and -not $real.Ok) {
        $items = if ($real.Names.Count -gt 0) { " (항목: $(($real.Names | Select-Object -Unique) -join ', '))" } else { '' }
        $message = "라운드 $round 실사용($($item.Script)): PASS=$($real.Pass) FAIL=$($real.Fail)$items"
        $allFailed.Add($message)
        # 로그는 마지막에 기록되므로 장시간 실행 도중 실패해도 즉시 확인할 수 있게 출력한다.
        Write-Host "FAIL $message"
    }

    $realText = if ($real) { "$($real.Pass)/$($real.Fail)" } else { '-' }
    $rows.Add("| $round | $($item.Name) | $($static.Pass) / $($static.Failed.Count) | $($smoke.Pass) / $($smoke.Fail) | $realText |")
    if ($round % 10 -eq 0 -or $round -eq $Rounds) {
        Write-Host ("라운드 {0}/{1} 완료 ({2:N0}초, 누적 실패 {3})" -f $round, $Rounds, $sw.Elapsed.TotalSeconds, $allFailed.Count)
    }
}

$lines = [Collections.Generic.List[string]]::new()
$lines.Add("# 기능별 자아성찰 ${Rounds}회 반복 로그")
$lines.Add('')
$lines.Add("- 실행 날짜: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$lines.Add("- 반복 횟수: $Rounds")
$lines.Add("- 실패 건수: $($allFailed.Count)")
$lines.Add("- 총 소요 시간: $([math]::Round($sw.Elapsed.TotalSeconds))초")
$lines.Add("- 실사용 검증 생략: $($SkipRealuse.IsPresent)")
$lines.Add("- 실사용 검증 간격: ${RealuseEvery}라운드(초기 기능 수 $($focus.Count)개에 대해서는 반복 시작부터 포함)")
$lines.Add("- 실행한 실사용 스크립트: $(if ($executedReal.Count -eq 0) { '없음' } else { (($executedReal | Group-Object | ForEach-Object { "$($_.Name) $($_.Count)회" }) -join ', ') })")
$lines.Add('')
$realNote = if ($SkipRealuse) {
    '실사용 검증은 생략하고 정적 불변식과 스모크 테스트만 반복했습니다.'
} else {
    "기능 초점을 돌려 실사용 검증을 병행했습니다(초기 기능 수만큼 + 이후 ${RealuseEvery}라운드마다; 이번 ${Rounds}회에서는 $(@($executedReal | Select-Object -Unique).Count)종 실행)."
}
$lines.Add("매 라운드마다 버전·브랜드·AI 모델·템플릿·문서 링크 등 정적 불변식을 검사하고 스모크 테스트를 실행했습니다. $realNote")
$lines.Add('')
$lines.Add('| 라운드 | 기능 초점 | 정적 PASS/FAIL | 스모크 PASS/FAIL | 실사용 PASS/FAIL |')
$lines.Add('| ---: | --- | ---: | ---: | ---: |')
foreach ($r in $rows) { $lines.Add($r) }
$lines.Add('')
if ($allFailed.Count -eq 0) {
    $lines.Add('모든 라운드에서 실패가 없었습니다.')
} else {
    $lines.Add('## 실패 상세')
    $lines.Add('')
    foreach ($f in $allFailed) { $lines.Add("- $f") }
}
[IO.File]::WriteAllText((Join-Path $repo 'docs\self-review-log.md'), (($lines -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))

Write-Host ("자아성찰 완료: {0}회, 실패 {1}건, 로그 docs/self-review-log.md" -f $Rounds, $allFailed.Count)
if ($allFailed.Count -gt 0) { exit 1 }
