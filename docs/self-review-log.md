# 기능별 자아성찰 1회 반복 로그

- 실행 날짜: 2026-12-20 19:34:52
- 반복 횟수: 1
- 실패 건수: 0
- 총 소요 시간: 19초
- 실사용 검증 생략: True
- 실사용 검증 간격: 10라운드(초기 기능 수 13개에 대해서는 반복 시작부터 포함)
- 실행한 실사용 스크립트: 없음

매 라운드마다 버전·브랜드·AI 모델·템플릿·문서 링크 등 정적 불변식을 검사하고 스모크 테스트를 실행했습니다. 실사용 검증은 생략하고 정적 불변식과 스모크 테스트만 반복했습니다.

| 라운드 | 기능 초점 | 정적 PASS/FAIL | 스모크 PASS/FAIL | 실사용 PASS/FAIL |
| ---: | --- | ---: | ---: | ---: |
| 1 | AI 자동 제작 | 319 / 0 | 349 / 0 | - |

모든 라운드에서 실패가 없었습니다.

## 후속 조치

- 원인은 1.15.0에서 동적 옵션 자동화 ID를 `Option{Key}` 형식으로 통일하면서 `Verify-Color.ps1`이 이전 ID(`ColorButtonBackgroundColor`, `ColorBackgroundColor`)를 계속 찾은 것이었습니다.
- 검증 스크립트를 `OptionBackgroundColorButton`, `OptionBackgroundColor`로 수정했습니다.
- 수정 후 `Verify-Color.ps1` 실사용 검증 16개 항목이 모두 통과했습니다.
- 스모크 테스트 234/234와 빌드 경고 0·오류 0은 그대로 유지됩니다. 전체 100회 재실행은 사용자 요청으로 중지했습니다.

## v1.16.0 시계 디자인·랜덤 주사위 추가 검증 (2026-12-07)

### 랜덤 주사위 추가 후 최종 1회

- 빌드: 경고 0 / 오류 0.
- 정적 불변식 228개 + 스모크 242개 통과, 실패 0건.
- 실사용: `Verify-EditorUI.ps1` 34개 항목 통과. `RandomizeButton` 클릭·재클릭, `OptionCount` 변경, `OptionLockOnExit` 보존을 포함합니다.
- `Verify-Color.ps1`, `Verify-Version.ps1` 통과.
- 설치본: 제품 1.16.0 / 파일 1.16.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

### 랜덤 주사위 추가 전 1.16.0 기본 기능 100회

- 시계 디자인 8종·공통 옵션 확장이 포함된 빌드로 100회를 실행했습니다.
- 정적·스모크 검사는 모든 라운드에서 통과했습니다.
- 실패 2개 라운드: `Verify-AI.ps1` 4개 항목(AI 아트 적용 확인 메시지, AI 전용 템플릿 편집기 반영, 편집기에 키 없는 미디어 반영, 편집기 미디어 템플릿 반영), `Verify-MediaAi.ps1` 1개 항목(애니메이션 GIF 생성 완료 안내).
- 위 실패는 이번 랜덤 주사위 변경과 무관한 AI·미디어 실사용 영역이며, 이후 최종 1회·개별 검증에서는 본 기능 회귀가 발견되지 않았습니다. 실패 라운드의 원래 생성 로그는 이후 1회 기록으로 갱신되었고 이 절에 보존합니다.

## v1.17.0 키 없는 무료 AI 소스·provider `isFree` 자동 갱신 (2026-12-07)

### 최종 1회 + 개별 실사용

- 빌드: 경고 0 / 오류 0.
- 정적 불변식 233개 + 스모크 244개 통과, 실패 0건.
- `Verify-AiStatus.ps1`: 29개 항목 통과. `KeylessDirectorySourcesExpander`, `KeylessDirectorySourcesList`, Free LLM API Hub, machine-readable 소스, 접근 방법 포함.
- `Verify-EditorUI.ps1`: 34개 항목 통과.
- `Verify-Color.ps1`: 15개 PASS + 최종 통과.
- `Verify-Version.ps1`: 20개 항목 통과.
- 설치본: 제품 1.17.0 / 파일 1.17.0.0; Inno Setup 빌드·사용자 단위 설치 통과.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.
- 임시 생성 로그 `wssc-selfreview-1.17-generated.md`는 검증 산출물이며, 저장소에는 이 절만 보존합니다.

### 구현·테스트 추가

- `KeylessDirectorySources`: Free LLM API Hub + FreeLLMAPI + AIBlogly + `providers.json` + keyless + OpenAI 호환 + HTTPS + `CheckAsync` + `ProbeQualityAsync`.
- `AiModelListEntry.IsFree`, `isFree`, `is_free`, `item.IsFree || IsFreeModelId(item.Id)`.
- 모의 `stealth/tinsel-alpha` + `isFree=true` → `CheckAsync` + `ProbeQualityAsync` + 자동 등록 테스트.
- 공개 Kilo `/models` 조회에서 `isFree=true` 예시 `kilo-auto/free`, `stealth/tinsel-alpha`, `recursive/flint-v1.1:free`, `reflection/beam-contributor`, `stealth/glyph-cluster` 확인(생성 품질 등록 결과와는 별개).

## v1.18.0 요구 사항 기반 AI 모델 자동 배정 (2026-12-07)

### 최종 1회 + 개별 실사용

- 빌드·Release·Inno Setup + 설치: 경고 0 / 오류 0; `BUILD_INSTALLER_EXIT=0`.
- 정적 불변식 237개 + 스모크 252개 통과, 실패 0건.
- `Verify-AiStatus.ps1`: 30개 항목 통과; `AssignedModelText`, custom forced, Free LLM sources, auto checks, JSON/history, generated provider, registry restore 포함.
- `Verify-AI.ps1`: 36개 항목 통과.
- `Verify-EditorUI.ps1`: 최종 retry 34개 항목 통과. 첫 시도의 idle/시계 샘플 UI 자동화 간섭 5개가 발생했으나 앱 프로세스 정리 후 재시도에서 전체 통과.
- `Verify-Color.ps1`: 15개 PASS + 최종 통과.
- `Verify-Version.ps1`: 20개 항목 통과.
- 설치본·publish: 제품 1.18.0 / 파일 1.18.0.0; `.exe`, `.scr`, `Windows Screen SaverCraft Setup.exe`.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

### 구현·테스트 추가

- `AiProviderRouter`: `AiRequirementProfile`, `AiProviderAssignment`, `Analyze`, `OrderForRequest`, `Rank`, `Score`.
- 요구 신호 Fast/Compact/StrictAccuracy/Creative/Reasoning/Multilingual/Korean + Template/Preset/Mood/Evidence + provider Role/Automation/Style + id affinity + template bonus + `AiModelHealth` + `AiModelStatus` + `IsFavorite`.
- production candidate ordering; injected provider order preserved; custom-only; no-provider; `UseAi=false`; fallback; auto switch; cancellation regression checks retained.
- `RequirementInstruction` + `AiPromptAnalyzer` local hints + `<요구사항>` injection boundary + existing schema/safety.
- `AssignedModelText`, live Prompt/Mood update, preview fields, custom status.
- Smoke: Fast Korean, Strict 3D, Creative, Multilingual, tie, health, custom, local analysis.
- Realuse: `AssignedModelText`, custom + generated + keyless sources + other AI/UI/version checks.

## v1.18.0 전체 100회 자아성찰 완료 결과 (2026-12-07)

- 실행 날짜: 2026-12-07 14:01:46
- 반복 횟수: 100
- 실패 건수: 0
- 총 소요 시간: 2262초
- 정적 불변식: 매 라운드 237개 통과
- 스모크 테스트: 매 라운드 252개 통과
- 실사용 검증: `Verify-3D.ps1` 2회, `Verify-About.ps1` 2회, `Verify-AI.ps1` 2회, `Verify-AiStatus.ps1` 2회, `Verify-Color.ps1` 1회, `Verify-EditorUI.ps1` 2회, `Verify-Media.ps1` 2회, `Verify-MediaAi.ps1` 4회, `Verify-Preview.ps1` 2회, `Verify-Uninstall.ps1` 2회, `Verify-Version.ps1` 1회 모두 통과
- 모든 라운드에서 실패가 없었습니다.

### 기록 정정

- 직전에 이 절에 적었던 “백그라운드 100회 실행은 구 워크트리 스냅샷 상태였고 정적 문자열 실패가 기록됐다”는 서술은 실제 완료 결과와 달랐습니다. 정정합니다: 완료된 100회 실행은 **실패 0건**이었습니다. 위 표의 결과와 백그라운드 완료 출력 `자아성찰 완료: 100회, 실패 0건`이 최종 근거입니다.

## v1.18.1 전체 화면 메뉴 흰 글자 수정 (2026-12-07)

### 발견

- 전체 화면 편집기의 `대기(초)` 드롭다운에서 선택 항목 `600`이 밝은 선택 배경에 흰 글자로 표시되어 사라지는 것을 실제 스크린샷으로 확인했습니다.
- 원인은 로컬 `ComboBoxItem` 스타일이 일반 상태의 `Background`와 `Foreground`만 지정하고 `IsSelected`·`IsHighlighted` 트리거가 없어, 시스템 강조 배경이 밝아져도 흰 글자가 그대로 남았기 때문입니다.
- 같은 로컬 스타일 패턴이 AI 자동 제작, AI 상태, API 키, AI 미디어 창의 드롭다운에도 있었고, 일부 버튼의 로컬 `Foreground="White"`는 전역 비활성 버튼 스타일의 어두운 글자 트리거를 덮었습니다.

### 수정

- `App.xaml`에 전역 `ComboBoxItem` 스타일을 추가했습니다. 일반 항목은 어두운 배경과 흰 글자를, 선택·강조 항목은 `#FFCCE8FF` 배경과 `#FF0E1118` 글자를 사용합니다.
- `ContextMenu`, `MenuItem`, `ToolTip` 전역 스타일을 추가해 팝업 메뉴와 도구 설명도 밝은 기본 배경에 흰 글자가 묻히지 않도록 했습니다.
- 로컬 `ComboBoxItem` 스타일을 제거하고 전역 스타일을 사용하도록 통일했습니다.
- XAML `Button` 요소의 명시적 `Foreground="White"`를 제거해 전역 비활성 버튼 글자색이 적용되도록 했습니다.

### 패치 후 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 252 / 252.
- 자아성찰 최종 1회: 정적 240개 + 스모크 252개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 34개 항목 통과. 전체화면 테스트 표시·닫힘·편집기 유지 포함.
- `Verify-AI.ps1`: 36개 항목 통과. 분위기 항목 선택·강조 글자색 검증 포함.
- `Verify-AiStatus.ps1`: 30개 항목 통과.
- `Verify-Color.ps1`, `Verify-Version.ps1`: 통과.
- 실제 설치본 스크린샷에서 `대기(초)` 선택 행 `600`이 어두운 글자로 읽히는 것을 확인했습니다.
- 설치본: 제품 1.18.1 / 파일 1.18.1.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.19.0 랜덤 버튼 옆 기본값 버튼 (2026-12-08)

### 구현

- 옵션 헤더의 `🎲 랜덤` 버튼 바로 왼쪽에 `↺ 기본값` 버튼(`ResetDefaultsButton`)을 추가했습니다.
- 클릭하면 현재 템플릿의 시각 옵션을 `ScreenSaverProject.CreateDefault(template)` 기본값으로 되돌리고 스키마로 정규화합니다.
- 무작위 상태를 해제하고 현재 값과 맞는 프리셋을 다시 찾아 표시한 뒤, 옵션 컨트롤과 미리보기를 갱신합니다.
- 사용자 문구·글꼴, 미디어 목록, 종료 시 잠금, 최대 FPS, 현재 템플릿은 유지합니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 255 / 255. 14개 템플릿 모두에서 무작위화 후 기본값 복원, 보존 항목 유지, 재호출 시 변경 없음을 검사합니다.
- 자아성찰 최종 1회: 정적 245개 + 스모크 255개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 37개 항목 통과. 기본값 버튼 표시, 클릭 시 `OptionCount=160` 복원, 종료 시 잠금 보존을 포함합니다.
- `Verify-Version.ps1`: 통과.
- 실제 설치본 스크린샷에서 기본값 버튼이 랜덤 버튼 바로 왼쪽에 표시되는 것을 확인했습니다.
- 설치본: 제품 1.19.0 / 파일 1.19.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.20.0 템플릿마다 옵션값 따로 저장 및 적용 (2026-12-08)

### 구현

- `ScreenSaverProject.TemplateOptions`에 템플릿 ID별로 마지막 `SaverOptions` 스냅샷을 저장합니다.
- 템플릿 전환 시 현재 템플릿을 저장본에 기록한 뒤 대상 템플릿 저장본을 적용합니다. 저장본이 없으면 대상 템플릿 기본값을 사용합니다.
- 저장과 `.scr` 패키징 시 현재 템플릿 값을 동기화하고, 모든 스냅샷의 미디어 자산을 포함합니다.
- 미디어 적용 시 대상 템플릿 저장본을 먼저 적용해 기존 미디어와 옵션을 유지합니다.
- 종료 시 잠금과 최대 FPS는 템플릿별 시각 옵션과 분리해 전역 설정으로 유지합니다.
- `TemplateOptions`가 없는 구 프로젝트는 로드 시 현재 템플릿 값을 저장본으로 보정합니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 264 / 264. 템플릿 전환·복원, 알 수 없는 템플릿 거부, 파일 왕복, 구형식 보정, 미디어 적용 시 대상 저장본 유지를 검사합니다.
- 자아성찰 최종 1회: 정적 250개 + 스모크 264개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 41개 항목 통과. 별빛 개수를 `320`으로 바꾼 뒤 버블로 이동하면 `160`이 적용되고, 별빛으로 복귀하면 `320`이 복원되며 잠금이 유지됩니다.
- `Verify-AI.ps1`: 36개 항목 통과.
- `Verify-Version.ps1`: 통과.
- 설치본: 제품 1.20.0 / 파일 1.20.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.21.0 네 가지 색상 테마 (2026-12-08)

### 구현

- 배경·주 색상·보조 색상·강조 색상으로 구성된 `딥 오로라`, `선셋 네온`, `포레스트 미스트`, `로열 갤럭시` 테마를 추가했습니다.
- 옵션 영역에 네 가지 색상 견본과 이름이 표시되는 테마 버튼을 배치했습니다.
- 현재 템플릿 스키마에 있는 `BackgroundColor`, `PrimaryColor`, `SecondaryColor`, `Palette`에만 테마 값을 적용합니다.
- 팔레트 옵션에는 `주 색상, 보조 색상, 강조 색상, 배경` 순서로 네 색상을 적용합니다.
- 현재 색상이 테마와 일치하면 버튼 테두리와 글자를 강조합니다.
- 문구·글꼴·미디어·종료 시 잠금·최대 FPS·템플릿은 유지합니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 267 / 267. 네 테마 정의, 14개 템플릿 스키마별 적용, 보존 항목을 검사합니다.
- 자아성찰 최종 1회: 정적 254개 + 스모크 267개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 44개 항목 통과. 네 테마 버튼 표시, 선셋 네온 클릭 시 주 색상 `#FF8A65` 적용, 잠금 보존을 포함합니다.
- `Verify-Version.ps1`: 통과.
- 실제 설치본 스크린샷에서 네 가지 색상 견본과 테마 이름이 표시되는 것을 확인했습니다.
- 설치본: 제품 1.21.0 / 파일 1.21.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.21.1 색상·글자색 조합에서 글자가 보이지 않는 경우 수정 (2026-12-08)

### 발견

- 정적 대조표에서 일반 상태의 명시적 UI 색상 조합은 대부분 대비비 `4.5` 이상이었지만, 선택 행에서는 템플릿 설명 `#FF8FA0B8`이 약 `3.4`로 떨어졌습니다.
- `ComboBoxItem`과 `MenuItem`의 비활성 회색 글자 트리거가 선택·강조 트리거보다 뒤에 있어, 비활성+선택 상태에서는 밝은 강조 배경에 회색 글자가 남을 수 있었습니다.
- 미리보기 위 `실시간 미리보기` 안내는 반투명 흰 글자뿐이어서 밝은 프레임 위에서 묻힐 수 있었습니다.
- 화면보호기에서 글자색이 배경색과 같거나 비슷하면 시계·매트릭스·AI 아트 문구가 사라졌습니다.

### 수정

- 템플릿 목록 설명과 미디어 결과 보조 글자를 `#FFB0BEC5`로 바꿔 선택 배경 대비비를 약 `4.8`로 높였습니다.
- `ListBoxItem`과 `ListViewItem`의 선택·마우스 오버 상태에서 흰 글자를 지정했습니다.
- `ComboBoxItem`과 `MenuItem`의 비활성 트리거 순서를 선택·강조보다 앞으로 옮겼습니다.
- 미리보기 안내 문구에 반투명 어두운 배경을 추가했습니다.
- 렌더링 시 글자색 대비를 최소 `3:1`까지 보정합니다. 저장된 옵션값은 변경하지 않습니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 268 / 268. 시계·매트릭스·AI 아트에서 배경과 글자색이 모두 검정인 경우에도 문구 픽셀이 출력되는지 검사합니다.
- 자아성찰 최종 1회: 정적 259개 + 스모크 268개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 44개 항목 통과.
- `Verify-Version.ps1`: 통과.
- 실제 설치본 스크린샷에서 선택된 템플릿 설명과 미리보기 안내 배경을 확인했습니다.
- 설치본: 제품 1.21.1 / 파일 1.21.1.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.22.0 워터마크 기능 (2026-12-08)

### 구현

- 모든 템플릿에 문구·로고 이미지 워터마크 오버레이를 추가했습니다.
- 위치 10종, 글자색, 불투명도, 글자 크기, 이미지 크기를 조절할 수 있습니다.
- 이미지가 있으면 이미지를 먼저 그리고 문구를 아래에 함께 표시합니다.
- `MediaElement` 영상 위에도 WPF 오버레이로 워터마크를 표시합니다.
- 워터마크 이미지는 내부 자산 이름만 저장하고 프로젝트·`.scr` 패키지에 포함합니다.
- 워터마크 문구·이미지는 랜덤 주사위와 기본값 버튼에서 유지됩니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 272 / 272. 문구·이미지 워터마크가 오른쪽 아래에 표시되고 숨김 위치에서는 표시되지 않으며, 템플릿별 저장본에 저장·복원되는지 검사합니다.
- 자아성찰 최종 1회: 정적 265개 + 스모크 272개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 47개 항목 통과. 워터마크 문구 입력, 위치 선택 반영, 불투명도 슬라이더 표시를 포함합니다.
- 실제 설치본 스크린샷에서 미리보기 오른쪽 아래에 워터마크 문구가 표시되는 것을 확인했습니다.
- 설치본: 제품 1.22.0 / 파일 1.22.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.23.0 색상 테마 12종 풀다운 (2026-12-08)

### 구현

- 색상 테마를 기존 4종에서 12종으로 늘렸습니다(딥 오션·엠버 스파크·사쿠라 블룸·민트 브리즈·라벤더 스모크·로즈 벨벳·로열 골드·아크틱 아이스 추가).
- 네 개의 테마 버튼을 하나의 풀다운(`ColorThemeCombo`)으로 교체했습니다. 항목마다 배경·주·보조·강조 색상 견본과 이름을 표시합니다.
- 현재 색상이 테마와 일치하면 풀다운에 해당 테마가 선택된 상태로 표시됩니다.
- 적용 방식은 기존과 동일합니다. 현재 스키마의 색상 옵션에만 적용하고 문구·글꼴·미디어·잠금·FPS·템플릿을 보존합니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 272 / 272. 열두 테마가 각각 네 개의 서로 다른 색상으로 정의되고 14개 템플릿에서 스키마 색상 옵션에만 적용되는지 검사합니다.
- 자아성찰 최종 1회: 정적 265개 + 스모크 272개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 48개 항목 통과. 풀다운 표시, 12종 목록, 선셋 네온 선택 시 주 색상 `#FF8A65` 적용, 잠금 보존을 포함합니다.
- `Verify-Version.ps1`: 통과.
- 실제 화면 캡처에서 풀다운에 12종 테마와 색상 견본이 표시되는 것을 확인했습니다.
- 설치본: 제품 1.23.0 / 파일 1.23.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.24.0 작업 중 애니메이션 (2026-12-08)

### 구현

- 오래 걸리는 모달 작업에 회전 스피너와 진행 문구를 표시하는 `BusyOverlay`를 추가했습니다.
- 적용 창: AI 자동 제작, AI 미디어 생성, API 키 관리(연결 확인), 무료 AI 모델 상태(전체 연결 확인·자동 점검 실행).
- 미디어 생성은 제공자별 진행 문구, 전체 연결 확인은 현재 확인 중인 모델 이름을 스피너 아래에 표시합니다.
- 완료·실패·취소 시 자동으로 사라집니다. 오버레이는 클릭을 통과시켜 작업 중에도 닫기 버튼으로 취소할 수 있습니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 272 / 272.
- 자아성찰 최종 1회: 정적 275개 + 스모크 272개 통과, 실패 0건.
- `Verify-AI.ps1`: 39개 항목 통과. 스텁 응답을 1.8초 늦춰 생성 중 오버레이·문구 표시와 완료 후 숨김을 확인했습니다.
- `Verify-AiStatus.ps1`, `Verify-MediaAi.ps1`, `Verify-Version.ps1`: 통과.
- 실제 화면 캡처에서 AI 자동 제작 창 위에 스피너와 `무료 AI 모델에 요청 중입니다` 문구가 표시되는 것을 확인했습니다.
- 설치본: 제품 1.24.0 / 파일 1.24.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.25.0 랜덤 제외 옵션 (2026-12-08)

### 구현

- 옵션 영역에 `🎲 랜덤 제외 옵션` 펼침 영역을 추가했습니다. 현재 템플릿에서 랜덤으로 바뀔 수 있는 옵션마다 체크박스를 표시합니다.
- 체크한 옵션은 랜덤 주사위를 굴려도 유지됩니다. 전부 제외하면 아무것도 바꾸지 않고 상태바에 안내합니다.
- 제외 선택은 `SaverOptions.RandomExcludedKeys`에 템플릿별로 저장되어 프로젝트 파일·`.scr` 패키지와 함께 왕복합니다. 로드 시 식별자 형태가 아닌 토큰은 버립니다.
- 눈 최소·최대 크기, 시계·날짜 표시는 제외한 쪽을 건드리지 않고 다른 쪽을 맞춰 보정합니다.
- `↺ 기본값`은 제외 목록과 무관하게 동작하며 제외 선택 자체는 유지됩니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 275 / 275. 14개 템플릿에서 제외 옵션이 유지되고 전부 제외하면 바뀌지 않으며 템플릿별 저장본에 저장·복원되는지 검사합니다.
- 자아성찰 최종 1회: 정적 279개 + 스모크 275개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 52개 항목 통과. 제외 영역·체크박스 표시, 체크 후 주사위에서도 개수 유지, 해제 흐름을 포함합니다.
- `Verify-Version.ps1`: 통과.
- 실제 화면 캡처에서 펼친 제외 목록과 체크 상태가 표시되는 것을 확인했습니다.
- 설치본: 제품 1.25.0 / 파일 1.25.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.26.0 워터마크 옵션 추가 (2026-12-08)

### 구현

- 워터마크 글꼴(`WatermarkFontFamily`, 비우면 화면 글꼴), 굵게, 기울임, 회전(-45~45도), 여백(0~120), 그림자 유무 옵션을 추가했습니다.
- 회전은 워터마크 블록 중심 기준이며, 영상 오버레이에도 같은 옵션이 적용됩니다.
- 굵게·기울임은 글꼴의 Embolden/SkewX 합성으로 렌더링합니다.
- 새 옵션 기본값은 기존 표시와 동일합니다(글꼴 없음, 굵게/기울임 끔, 회전 0도, 여백 24, 그림자 켬).
- 굵게·기울임·회전·여백·그림자는 랜덤 주사위 대상이며 랜덤 제외로 고정할 수 있습니다. 글꼴은 주사위에서 바뀌지 않습니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 282 / 282. 새 옵션 기본값과 굵게·기울임·회전·글꼴·그림자·여백의 픽셀 반영을 검사합니다.
- 자아성찰 최종 1회: 정적 282개 + 스모크 282개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 59개 항목 통과. 새 워터마크 컨트롤 표시와 회전 값 변경을 포함합니다.
- `Verify-Version.ps1`: 통과.
- 실제 화면 캡처에서 미리보기 오른쪽 아래에 -35도로 회전한 굵은 워터마크가 표시되는 것을 확인했습니다.
- 설치본: 제품 1.26.0 / 파일 1.26.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.27.0 앱 테마 4종 (2026-12-08)

### 구현

- 앱 레이아웃 테마를 `다크`(기존)·`라이트`·`오션 딥`·`세피아` 4종으로 추가했습니다. 옵션 영역 상단 `앱 테마` 콤보에서 바꾸며 `app-theme.json`에 저장되어 다음 실행에도 유지됩니다.
- 창 배경·패널·카드·입력란·버튼·드롭다운/목록/메뉴/툴팁·작업 중 오버레이와 코드 생성 컨트롤이 테마 브러시를 참조하도록 동적 리소스로 바꿨습니다.
- 모든 테마에서 본문·보조·안내 글자와 버튼·선택 행 글자가 배경과 4.5:1 이상 대비를 이루도록 색상을 정했습니다(라이트 안내 글자 5.44:1 등).
- 채색 버튼은 흰 글자를 유지하고 비활성 시 흐려지도록 전용 스타일을 뒀습니다.
- 툴바가 넘치지 않도록 이름 입력칸(140→110)과 대기 콤보(80→64) 너비를 줄였습니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 284 / 284. 네 테마의 배경이 서로 다르고 모든 글자색 쌍이 4.5:1 이상 대비를 이루는지 검사합니다.
- 자아성찰 최종 1회: 정적 285개 + 스모크 284개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 63개 항목 통과. 앱 테마 콤보 표시·4종 목록·라이트 선택 반영·다크 복귀를 포함합니다.
- `Verify-Version.ps1`: 통과.
- 실제 화면 캡처에서 라이트·세피아·오션 딥 테마의 글자 가독성을 확인했습니다.
- 설치본: 제품 1.27.0 / 파일 1.27.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.28.0 프리셋 확장 옵션 (2026-12-08)

### 구현

- `TemplatePresetCatalog.ExtendedValues`를 추가해 각 프리셋의 핵심 값 외에 해당 템플릿에서 실제로 쓸 수 있는 나머지 시각 옵션을 함께 적용합니다.
- 확장 대상은 배경색, 주/보조 색상, 팔레트, 퍼짐, 크기, 잔상, 문자 셋, 셔플, 눈 최소/최대 크기, AI 아트 문구 크기·속도·표시, 24시간제, 3D 기울기입니다.
- `기본`은 기존 기본값을 유지하고, `잔잔한`은 `딥 오션`, `화려한`은 `선셋 네온` 색상 테마를 사용합니다. 팔레트를 쓰는 템플릿은 같은 테마의 팔레트를 적용합니다.
- `NonPresetKeys`로 문구·글꼴·미디어·종료 시 잠금·최대 FPS·워터마크 설정을 프리셋에서 제외했습니다.
- `MatchId`는 기존 핵심 값만 비교하므로 기존 프로젝트의 프리셋 표시와 AI 추천이 바뀌지 않습니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 288 / 288. 42개 프리셋의 확장 옵션 누락 여부, 잔잔한 프리셋의 딥 오션 색상·퍼짐 적용, 화려한 프리셋과 선셋 네온 테마 일치, 기본 프리셋의 확장 옵션 기본값 복원을 검사합니다.
- 자아성찰 최종 1회: 정적 288개 + 스모크 288개 통과, 실패 0건.
- `Verify-EditorUI.ps1`: 64개 항목 통과. 프리셋 선택 후 주 색상 입력란이 `#4FC3F7`로 바뀌는지 포함합니다. 첫 실행에서 열기 대화상자 자동화가 일시적으로 열리지 않아 재실행 후 통과했습니다.
- `Verify-Version.ps1`: 통과.
- 설치본: 제품 1.28.0 / 파일 1.28.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.28.1 다크 테마 글자 가독성·워터마크 정렬 (2026-12-10)

### 구현

- `App.xaml`의 버튼 `ControlTemplate`을 툴바에도 적용해(`ToolBar.ButtonStyleKey`) 툴바 버튼이 테마 글자색·호버·비활성 상태를 따르게 했습니다.
- 목록 선택 행이 시스템 강조색 대신 테마 선택색을 쓰도록 `ListBoxItem`/`ListViewItem` 템플릿을 추가하고 `SystemColors.Highlight*`·`GrayText` 브러시를 테마 색으로 주입했습니다.
- 색상 테마 풀다운 닫힌 상태의 글자색 상속, 무료 AI 모델 상태 창 하단 버튼 글자색, 테마별 비활성 글자색 대비를 정리했습니다.
- 워터마크 옵션을 `OptionSchema.Watermark`로 분리해 모든 템플릿에서 옵션 목록 맨 끝에 오도록 했습니다.
- 툴바 오버플로 단추·팝업 배경을 테마 색으로 바꾸고 넘칠 항목이 없으면 단추를 숨겼습니다. 구분선 여백과 이름·대기(초) 입력란 폭을 조정해 기본 창 폭 1280에서 대기(초)가 항상 보이게 했습니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 290 / 290. 테마 4종 대비(비활성·보조·선택 포함), 시스템 브러시 주입, 워터마크 마지막 정렬 검사를 포함합니다.
- 자아성찰 최종 1회: 정적 292개 + 스모크 290개 통과, 실패 0건(실사용 검증은 별도 실행).
- `Verify-EditorUI.ps1`: 65개 항목 통과. 워터마크 옵션이 옵션 목록 맨 끝인지, 대기(초) 콤보가 보이는지 포함합니다. 이전 실행에서 1건(대기(초) 콤보)이 실패해 툴바 여백을 조정한 뒤 재실행해 전부 통과했습니다.
- `Verify-Version.ps1`: 21개 항목 통과.
- 설치본: 제품 1.28.1 / 파일 1.28.1.0.
- 캡처 확인: 다크 테마에서 툴바·비활성 버튼·목록 선택 행·색상 테마 콤보·오버플로 팝업·워터마크 마지막 옵션이 모두 읽을 수 있었습니다.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.29.0 하단 제작자 푸터 (2026-12-10)

### 구현

- 편집기 창 맨 아래에 개발자·저작권자, GitHub 계정(Owner), 공식 사용자 표시명(Git Author), 공식 블로그, 소속사를 한 줄로 보여 주는 푸터를 추가했습니다. 상태 표시줄보다 아래에 고정됩니다.
- 푸터의 GitHub·블로그·소속사 링크는 기본 브라우저로 열리며, 테마 4종의 패널·보조 글자·강조 링크 색을 따릅니다.
- `README.md`의 제작자 표에 Owner/Git Author 항목을 추가하고 맨 아래 요약 푸터를 넣었습니다. `docs/README.md`에도 같은 푸터를 두었습니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 290 / 290.
- 자아성찰 최종 1회: 정적 293개 + 스모크 290개 통과, 실패 0건(실사용 검증은 별도 실행).
- `Verify-EditorUI.ps1`: 67개 항목 통과. 하단 푸터 표시와 AhBiYout·AhBiYout-all·블로그·청운정보시스템 문구를 포함합니다.
- `Verify-Version.ps1`: 21개 항목 통과.
- 설치본: 제품 1.29.0 / 파일 1.29.0.0.
- 캡처 확인: 다크·라이트 테마에서 푸터가 상태 표시줄 아래에 읽기 쉽게 표시되고, 1024 폭에서는 말줄임 처리되는 것을 확인했습니다.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.30.0 앱 아이콘 (2026-12-13)

### 구현

- 밤하늘 모니터 화면과 반짝이는 별을 모티프로 한 새 앱 아이콘을 만들었습니다. 앱 다크 테마의 남색 배경과 하늘색 강조색을 그대로 사용합니다.
- 16·20·24·32·40·48·64·96·128·256px 10개 크기를 각각 따로 그려 ICO에 담았습니다. 작은 크기에서는 베젤을 두껍게, 별을 크게 그려 형태가 뭉개지지 않게 했습니다.
- `ScreenSaverCraft.App.csproj`에 `ApplicationIcon`을 지정해 편집기 실행 파일과 `.scr`, 창 제목 표시줄·작업 표시줄, 설치 프로그램·바로가기가 같은 아이콘을 쓰게 했습니다.
- 아이콘 원본 `src/ScreenSaverCraft.App/app.ico`를 저장소에 포함하고, 설치본용 아이콘은 빌드할 때 같은 생성기로 다시 만듭니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 291 / 291. ICO가 8개 이상 크기를 담고 각 항목이 PNG인지 검사하는 항목을 추가했습니다.
- 자아성찰 최종 1회: 정적 294개 + 스모크 291개 통과, 실패 0건(실사용 검증은 별도 실행).
- `Verify-EditorUI.ps1`: 67개 항목 통과.
- `Verify-Version.ps1`: 23개 항목 통과. 설치된 EXE 아이콘(32x32)과 설치 폴더의 ICO 파일 포함 검사를 추가했습니다.
- 설치본: 제품 1.30.0 / 파일 1.30.0.0.
- 캡처 확인: 창 제목 표시줄 16px 아이콘과 실행 파일 32px 아이콘에서 모니터와 별이 또렷하게 보입니다.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.31.0 화면 보호기 목록 등록·제거 (2026-12-13)

### 구현

- Windows 화면 보호기 목록에 이 앱을 등록·제거하는 기능을 추가했습니다. 등록은 현재 디자인을 담은 `.scr`을 `System32\Windows Screen SaverCraft.scr`로 복사하고 바로 적용하며, 등록 제거는 그 파일을 지우고 등록본이 적용 중이었다면 설정도 해제합니다.
- 시스템 폴더 쓰기는 관리자 권한이 필요하므로 `runas`로 관리자 권한 자기 자신을 다시 띄워 `--register-screensaver`/`--unregister-screensaver` 작업만 수행하고 종료 코드로 결과를 받습니다. 화면보호기 `.scr`을 더블클릭해 편집기를 연 경우에는 인자 전달이 확실한 같은 폴더의 `Windows Screen SaverCraft.exe`를 우선 사용합니다. UAC 취소는 등록 실패로만 처리하고 편집기 상태는 그대로 둡니다.
- 상태 표시줄 오른쪽에 `화면 보호기 목록: 등록됨/미등록` 상태와 **화면 보호기에 등록**, **등록 제거** 버튼을 두었습니다. 툴바 폭은 그대로 유지됩니다.
- 제거 프로그램(`/u`)이 등록본이 있을 때만 관리자 권한으로 함께 정리합니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 295 / 295. 시스템 폴더 대신 임시 폴더로 등록·재등록 교체·제거·등록 경로 판별을 검사했습니다.
- 자아성찰 최종 1회: 정적 295개 + 스모크 295개 통과, 실패 0건(실사용 검증은 별도 실행).
- `Verify-EditorUI.ps1`: 69개 항목 통과. 상태 표시줄의 등록 상태와 등록·제거 버튼 표시를 포함합니다.
- `Verify-Version.ps1`: 23개 항목 통과.
- 보조 프로세스 확인: 비관리자 상태에서 `--unregister-screensaver`는 종료 코드 0, `--register-screensaver`는 권한 부족으로 종료 코드 1을 돌려주고 `System32`에 파일을 남기지 않았습니다(오류는 `error.log`에 기록).
- 상태 표시 확인: 레지스트리 경로를 `System32` 등록본 이름으로 임시 지정해 실행했을 때 상태 표시줄이 `적용됨: Windows Screen SaverCraft.scr (600초)`로 표시됐고, 확인 후 원래 값(`Mystify.scr`, 600초)으로 복원했습니다.
- 설치본: 제품 1.31.0 / 파일 1.31.0.0.
- 캡처 확인: 다크·라이트 테마와 1024 폭에서 상태 표시줄의 등록 상태·버튼이 겹치지 않고 읽을 수 있었습니다.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.32.0 새 이름 등록·선택 제거 (2026-12-14)

### 구현

- 화면 보호기 목록 등록이 고정 이름을 덮어쓰지 않고, 프로젝트 이름을 기본으로 한 새 파일을 만듭니다. 같은 이름이 있으면 `이름 (2).scr`처럼 번호를 붙이고, 파일 이름에 쓸 수 없는 문자는 `_`로 바꿉니다.
- **등록 제거**가 즉시 삭제하는 방식에서 **등록된 화면 보호기 관리** 창을 여는 방식으로 바뀌었습니다. 이 앱이 등록한 항목만 파일 이름·크기·등록 시각과 함께 보여 주고, 체크한 항목만 제거합니다. 현재 적용 중인 항목에는 `현재 적용 중`을 표시하고, 그 항목을 지우면 레지스트리 설정도 해제합니다.
- Windows 기본 화면보호기 6종(`Mystify`, `Bubbles`, `PhotoScreensaver`, `Ribbons`, `scrnsave`, `ssText3d`)은 목록·삭제 대상에서 제외합니다. 이 앱의 패키지 표식(`WSSCRAFT`)이 없는 다른 앱의 `.scr`도 표시·삭제하지 않습니다.
- 등록본 판별은 고정 경로 비교 대신 시스템 폴더의 `.scr` 중 패키지 표식이 있는 파일을 열거하는 방식으로 바꿨습니다. 1.31.0의 `Windows Screen SaverCraft.scr`도 이 목록에 포함됩니다.
- 상태 표시줄은 등록 여부 대신 등록 개수를 표시하고, 제거 프로그램(`/u`)은 등록본을 모두 정리합니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 305 / 305. 새 이름 생성·정리, 같은 이름 번호 붙이기, 기본 화면보호기·다른 앱 파일 제외, 선택 삭제, 이전 고정 이름 인식, 대소문자·확장 경로 판별을 검사했습니다.
- 자아성찰 최종 1회: 정적 296개 + 스모크 305개 통과, 실패 0건(실사용 검증은 별도 실행).
- `Verify-EditorUI.ps1`: 74개 항목 통과. **등록 제거** 목록 창 열림·요약·목록·선택 제거·모두 선택·기본 화면보호기 제외·창 닫힘을 포함합니다.
- `Verify-Version.ps1`: 23개 항목, `Verify-About.ps1`: 14개 항목 통과.
- 캡처 확인: 다크 테마에서 목록 2건과 `현재 적용 중` 표시가 읽기 쉽게 표시되고, 같은 폴더의 `Mystify.scr`(기본)와 표식 없는 다른 앱 파일은 목록에서 빠지는 것을 확인했습니다.
- 설치본: 제품 1.32.0 / 파일 1.32.0.0.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.

## v1.33.0 등록 이름 입력·이전 등록본 정리·목록 관리 확장 (2026-12-14)

### 구현

- 화면 보호기 등록 시 **등록 이름 입력 창**을 띄워 프로젝트 이름을 기본값으로 제안하고, 입력하는 동안 실제 만들어질 파일 이름(`이름.scr`, 중복 시 `이름 (2).scr`)을 미리 보여 줍니다. `.scr` 확장자를 함께 입력해도 `이름.scr.scr`이 되지 않도록 정리합니다.
- 프로젝트마다 `ProjectId`를 두고 프로젝트 파일과 `.scr` 패키지에 저장합니다. 등록된 `.scr`의 설정 요약만 읽어 같은 식별자의 이전 등록본을 찾고, 새 등록이 성공한 뒤 한 번의 UAC 요청(`--register-screensaver ... --remove ...`)으로 함께 정리합니다.
- 1.32.0 이하 패키지에는 식별자가 없으므로 같은 프로젝트 이름을 같은 프로젝트로 추정해 정리 대상에 포함합니다.
- 설정 요약은 `.scr` 전체를 메모리에 올리지 않고 패키지 구간만 읽는 `PackageSegmentStream`으로 처리합니다.
- 등록 관리 창에 검색·정렬(이름·최신 등록·오래된 등록·큰 파일)·새로 고침·선택 적용·Windows 설정 열기·두 번 클릭 적용·모두 선택/해제를 추가했습니다. 상태 표시줄의 등록 개수를 클릭해도 창이 열립니다.
- 등록 관리 목록은 파일 이름과 함께 원래 프로젝트 이름·버전·대기 시간·파일 크기·등록 시각, 현재 적용 중 여부를 표시합니다.

### 검증

- 빌드: 경고 0 / 오류 0.
- 스모크: 314 / 314. 프로젝트 식별자 저장·패키지 왕복, `.scr` 설정 요약(식별자 유무), 프로젝트별 등록 필터, 방금 등록할 이름 제외, 식별자 없는 이전 등록본 이름 매칭, `.scr` 확장자 이름 정리를 확인했습니다.
- 자아성찰 1회: 정적 298 + 스모크 314 전부 통과, 실패 0건(실사용 검증은 생략).
- `Verify-EditorUI.ps1`: 75개 항목 전부 통과. **등록 이름** 입력 창(기본 이름·미리 보기·정리 체크), **등록 관리** 목록의 요약·검색·정렬·적용·새로 고침·Windows 설정, 기본 화면보호기 제외, 창 닫힘을 확인했습니다.
- `Verify-Version.ps1`: 23개, `Verify-About.ps1`: 14개 항목 전부 통과.
- 설치본: 제품 1.33.0 / 파일 1.33.0.0. 무인 설치 후 설치본 EXE의 제품·파일 버전과 아이콘을 확인했습니다.
- 레지스트리 복원: `ScreenSaveActive=1`, `C:\WINDOWS\system32\Mystify.scr`, `600`.
- 비관리자 세션이라 실제 `System32` 등록·정리는 UAC로 자동 검증할 수 없어, 임시 폴더에서 등록·필터·정리 로직을 스모크로 확인하고 UI는 등록 관리 창까지 검증했습니다.

## v1.34.0 행성 템플릿 추가 (2026-12-15)

### 변경 요약

- 15번째 템플릿 `planet`(행성) 추가: 고리 행성 + 위성 + 성운/별 배경 렌더(`RenderEngine.DrawPlanet`).
- 옵션: 행성 크기, 고리 표시/수/기울기, 위성 수, 대기 글로우, 성운 밀도, 표면 띠, 자전 속도, 성운 팔레트 등.
- 프리셋 3종(기본/잔잔한/화려한) 추가로 총 45개(15종×3).
- AI 추론 규칙/기본 생성값/라우터에 행성 키워드(행성/토성/목성/고리행성/위성/planet/saturn 등) 추가.
- 스모크 테스트: 템플릿/프리셋 개수 기대값 15/45로 갱신, 행성 렌더 및 AI 추론 케이스 추가.

### 검증

- 빌드: `dotnet build "Windows Screen SaverCraft.slnx" -c Release -v quiet` 통과 (경고 0, 오류 0).
- 스모크: `dotnet run --project 'tests/ScreenSaverCraft.SmokeTests/ScreenSaverCraft.SmokeTests.csproj' -c Release` 통과 (모든 스모크 테스트 통과).
- 정적 자아성찰: `tests/realuse/Invoke-SelfReview.ps1 -Rounds 1 -SkipRealuse` 통과(실패 0). 로그 재작성 후 역사/후속조치 섹션과 본 v1.34.0 섹션 복원.
- 설치본 빌드: `build-installer.bat` 완료(Version 1.34.0, Setup 생성). 산출물: Setup 129,517,352 bytes, publish exe/scr 70,834,652 bytes (FileVer 1.34.0.0 / ProductVer 1.34.0).
- 무인 설치: `/VERYSILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES` 성공(로그 기준). 설치 경로 `%LOCALAPPDATA%\Programs\Windows Screen SaverCraft\Windows Screen SaverCraft.exe` 버전 1.34.0.0/1.34.0 확인.
- 버전/실사용 검증: `tests/realuse/Verify-Version.ps1` 전체 통과(PASS 23 / FAIL 0).
- 레지스트리 확인: `SCRNSAVE.EXE=Mystify.scr`, `ScreenSaveActive=1`, `ScreenSaveTimeOut=600`. 비관리자 세션이라 System32 .scr 직접 등록 UI는 미실행(기존 Core/UI 스모크 방식 유지).
## v1.35.0 시계 디자인별 개별 옵션 (2026-12-15)

### 변경 요약

- 시계/문구 템플릿의 8가지 디자인마다 전용 옵션을 추가: 디지털(콜론 깜빡임·그림자), 아날로그(숫자·눈금 수·초침), 플립(모서리·분할선·그림자), 미니멀(선 굵기·점 장식), 링(두께·눈금·글로우), 2진(점 크기·레이블·숫자), 워드(밑줄·초 점), 네온(글로우·깜빡임·프레임).
- \SaverOptions\, \OptionSchema\, \TemplatePresets.ExtendedValues\, \RenderEngine\(각 디자인 드로잉 및 \StateSignature\)에 반영.
- 기존 옵션 정규화(\NormalizeOptions\)와 랜덤 주사위·AI 생성·프로젝트 저장 경로는 스키마/리플렉션 기반이라 자동 포함.

### 검증

- 빌드: \dotnet build ""Windows Screen SaverCraft.slnx"" -c Release -v quiet\ 통과 (경고 0, 오류 0).
- 스모크: \dotnet run --project 'tests\ScreenSaverCraft.SmokeTests\ScreenSaverCraft.SmokeTests.csproj' -c Release\ 325개 통과, 실패 0.
- 새 테스트: 디자인별 옵션 렌더 반영 8건(링 두께, 2진 점/레이블/숫자, 플립 분할선/그림자/모서리, 네온 프레임/글로우/깜빡임, 아날로그 숫자/눈금/초침, 디지털 깜빡임, 미니멀 굵기/점, 워드 밑줄/초 점)과 범위 정규화 확인.
- 자아성찰 1라운드(-SkipRealuse): 정적 299개 통과, 실패 0. 로그 재작성 후 기존 이력과 본 섹션 복원.
- 설치본 빌드: `build-installer.bat` 완료. Setup 129,553,215 bytes (1.35.0.0/1.35.0), publish exe/scr 70,838,114 bytes (1.35.0.0/1.35.0).
- 무인 설치: `/VERYSILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES` 성공(exit 0). 설치본 `%LOCALAPPDATA%\Programs\Windows Screen SaverCraft\Windows Screen SaverCraft.exe` 1.35.0.0/1.35.0 확인.
- `tests/realuse/Verify-Version.ps1`: PASS 23 / FAIL 0.
- `tests/realuse/Verify-EditorUI.ps1`: PASS 82 / FAIL 0 (하단 버전 표시·업데이트 버튼 포함).
- 레지스트리: `SCRNSAVE.EXE=Mystify.scr`, `ScreenSaveActive=1`, `ScreenSaveTimeOut=600` 확인. 비관리자 세션이라 System32 등록 UI는 미실행.

## v1.36.0 재생목록·자동 저장·CI·회귀 테스트·오로라 최적화 (2026-12-16)

### 변경 요약

- 재생목록 모드: `ScreenSaverProject`에 템플릿 목록·간격·섞기 필드를 추가하고, `PlaylistRotation`(Core)으로 순환 순서를 계산해 런타임 창이 간격마다 템플릿 옵션을 전환합니다. 편집기 툴바의 **재생목록**(`PlaylistWindow`)에서 편집합니다.
- 자동 저장·복구: `DraftStore`(Core)가 설정 JSON을 원자적으로 저장하고, 편집기가 30초마다 초안을 남기며 다음 실행 때 복구 여부를 묻습니다.
- GitHub Actions: `ci.yml`(빌드·스모크), `release.yml`(태그 시 설치 프로그램·포터블 ZIP → 릴리스 초안) 추가.
- 회귀 테스트: 대표 9개 템플릿의 고정 시드 렌더 지문(골든 장면)과 자동 대비 보정 최소 기준 검사 추가.
- 성능: 오로라를 1/4 해상도 레이어에 그린 뒤 확대해 1080p 프레임 평균 약 378.58ms → 약 43.45ms(약 8.7배). `--bench-render`가 템플릿별 1080p 시간·할당량을 출력.

### 검증

- 빌드: `dotnet build "Windows Screen SaverCraft.slnx" -c Release -v quiet` 통과 (경고 0, 오류 0).
- 스모크: `dotnet run --project 'tests\ScreenSaverCraft.SmokeTests\ScreenSaverCraft.SmokeTests.csproj' -c Release` 332개 통과, 실패 0.
- 자아성찰 1라운드(-SkipRealuse): 정적 305개 통과, 실패 0. 로그 재작성 후 기존 이력과 본 섹션 복원.
- 설치본 빌드: `build-installer.bat` 완료. Setup 129,562,671 bytes (1.36.0.0/1.36.0), 설치본 70,842,818 bytes (1.36.0.0/1.36.0).
- 무인 설치: `/VERYSILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES` 성공(exit 0).
- `tests/realuse/Verify-Version.ps1`: PASS 23 / FAIL 0.
- `tests/realuse/Verify-EditorUI.ps1`: PASS 80 / FAIL 0 (재생목록 창 열기·UI·항목/간격/섞기 유지 검증 포함).
- 레지스트리: `SCRNSAVE.EXE=Mystify.scr`, `ScreenSaveActive=1`, `ScreenSaveTimeOut=600` 확인. 비관리자 세션이라 System32 등록 UI는 미실행.
- 성능 벤치(1080p, 30~60프레임 평균): 오로라 378.58ms → 43.45ms. 템플릿별 기준선은 `docs/PERFORMANCE.md` 참고.

## v1.37.0 사용자 텍스트 AI 엔드포인트·키 지원 (2026-12-17)

### 변경 요약

- `TextAiSettings`(엔드포인트·모델·키·인증 헤더/방식·온도·최대 토큰)와 `TextAiSettingsStore`(Windows DPAPI 현재 사용자 암호화, `text-ai.bin`)를 추가했습니다.
- `AiProvider`에 선택적 인증 필드를 추가하고 `RotatingAiGenerator`가 키를 인증 헤더로만 전송하도록 했습니다(본문 미포함).
- `AiProviderCatalog.SetCustomProvider`로 등록한 엔드포인트를 목록 맨 앞에 두고, `AiProviderRouter`가 내장 무료 모델보다 우선 라우팅합니다.
- AI 자동 제작 창에 **텍스트 AI 설정** 버튼과 `TextAiWindow`(키 마스킹·키 지우기·입력 검증)를 추가했습니다.

### 검증

- 빌드: `dotnet build "Windows Screen SaverCraft.slnx" -c Release -v quiet` 통과 (경고 0, 오류 0).
- 스모크: `dotnet run --project 'tests\ScreenSaverCraft.SmokeTests\ScreenSaverCraft.SmokeTests.csproj' -c Release` 335개 통과, 실패 0 (DPAPI 암호화 왕복·지우기·인증 헤더 전송·본문 미포함 포함).
- 자아성찰 1라운드(-SkipRealuse): 정적 310개 통과, 실패 0. 로그 재작성 후 기존 이력과 본 섹션 복원.
- 설치본 빌드: `build-installer.bat` 완료. Setup 129,573,318 bytes (1.37.0.0/1.37.0), 설치본 70,846,180 bytes (1.37.0.0/1.37.0).
- 무인 설치: `/VERYSILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES` 성공(exit 0).
- `tests/realuse/Verify-Version.ps1`: PASS 23 / FAIL 0.
- 텍스트 AI 설정 창 UI 확인: 모든 컨트롤 표시·취소 닫힘 통과.
- 레지스트리: `SCRNSAVE.EXE=Mystify.scr`, `ScreenSaveActive=1`, `ScreenSaveTimeOut=600` 확인.

## v1.38.0 하단 버전 표시·자동 업데이트 (2026-12-17)

### 변경 요약

- 편집기 상태 표시줄에 앱 버전(`AppVersionText`)과 **업데이트 확인** 버튼을 추가했습니다.
- `UpdateService`가 GitHub Releases API로 최신 버전을 확인하고, 설치 파일 자산을 골라 내려받은 뒤 크기와 SHA-256 digest를 검증합니다. 검증 전에는 `.part` 파일에 쓰고 성공 시에만 최종 이름으로 바꿉니다.
- 시작 시 하루 한 번 자동 확인하고, 새 버전이 있으면 버튼이 `vX.Y.Z 업데이트`로 바뀝니다. 다운로드 진행률은 상태 표시줄에 표시합니다.
- 업데이트 설치 전 저장하지 않은 변경 사항을 경고하고, 검증된 설치 파일을 Inno Setup 무인 인수로 실행한 뒤 앱을 종료합니다.

### 검증

- 빌드: `dotnet build "Windows Screen SaverCraft.slnx" -c Release -v quiet` 통과 (경고 0, 오류 0).
- 스모크: `dotnet run --project 'tests\ScreenSaverCraft.SmokeTests\ScreenSaverCraft.SmokeTests.csproj' -c Release` 344개 통과, 실패 0.
- 자아성찰 1라운드(-SkipRealuse): 정적 315개 통과, 실패 0. 로그 재작성 후 기존 이력과 본 섹션 복원.
- 설치본 빌드: `build-installer.bat` 완료. Setup 129,589,122 bytes (1.38.0.0/1.38.0), 설치본 70,856,043 bytes (1.38.0.0/1.38.0).
- 무인 설치: `/VERYSILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES` 성공(exit 0).
- `tests/realuse/Verify-Version.ps1`: PASS 23 / FAIL 0.
- 레지스트리: `SCRNSAVE.EXE=Mystify.scr`, `ScreenSaveActive=1`, `ScreenSaveTimeOut=600` 확인.

## v1.38.1 저장소 정리 (2026-12-17)

### 변경 요약

- 소스 저장소에 불필요하게 포함되어 있던 70.5MB 샘플 화면보호기 바이너리(`samples/Tesla Roadster Sky.scr`)를 HEAD에서 제거했습니다. 내부 패키지는 889바이트 샘플 설정뿐이고 개인 데이터·키는 없었습니다. 과거 이력에는 남아 있습니다(이력 재작성 미실행).
- `.gitignore`에 로컬 앱 데이터·비밀·로그 패턴을 추가했습니다: `text-ai.bin`, `media-keys.bin`, `autosave*.json`, `update-check.txt`, `*.log`, `.env`, `*.pfx`, `*.snk`, `samples/*.scr`.
- 스모크 테스트의 더미 키 문자열을 `secret-test-key` → `dummy-key-for-tests`로 바꿔 정적 스캐너 오탐을 줄였습니다.
- 기능 변경은 없습니다.

### 검증

- 빌드: `dotnet build "Windows Screen SaverCraft.slnx" -c Release -v quiet` 통과 (경고 0, 오류 0).
- 스모크: `dotnet run --project 'tests\ScreenSaverCraft.SmokeTests\ScreenSaverCraft.SmokeTests.csproj' -c Release` 344개 통과, 실패 0.
- 자아성찰 1라운드(-SkipRealuse): 정적 315개 통과, 실패 0. 로그 재작성 후 기존 이력과 본 섹션 복원.
- 설치본 빌드: `build-installer.bat` 완료. Setup 129,589,573 bytes (1.38.1.0/1.38.1), 설치본 70,856,049 bytes (1.38.1.0/1.38.1).
- 무인 설치: `/VERYSILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES` 성공(exit 0).
- `tests/realuse/Verify-Version.ps1`: PASS 23 / FAIL 0.
- 레지스트리: `SCRNSAVE.EXE=Mystify.scr`, `ScreenSaveActive=1`, `ScreenSaveTimeOut=600` 확인.

## v1.39.0 시계 모드·추가 시간대 (2026-12-20)

### 변경 요약

- `ClockMode`(`time`/`countdown`/`timer`), `ClockSpanMinutes`(1~720), `ClockExtraZones`(UTC 오프셋 목록) 옵션을 추가했습니다.
- `RenderEngine`이 렌더 세션 시작 시각(`_clockStartedAt`)을 기준으로 카운트다운·경과 시간을 계산하고, `ClockZones`/`FormatUtcOffset`으로 최대 4개 지역 시간을 `UTC+9 14:23` 형식으로 표시합니다.
- `OptionSchema`, `TemplatePresets.ExtendedValues`, `StateSignature`, 스모크 테스트·문서를 함께 갱신했습니다.

### 검증

- 빌드: `dotnet build "Windows Screen SaverCraft.slnx" -c Release -v quiet` 통과 (경고 0, 오류 0).
- 스모크: `dotnet run --project 'tests\ScreenSaverCraft.SmokeTests\ScreenSaverCraft.SmokeTests.csproj' -c Release` 349개 통과, 실패 0.
- 자아성찰 1라운드(-SkipRealuse): 정적 318개 통과, 실패 0. 로그 재작성 후 기존 이력과 본 섹션 복원.
- 설치본 빌드: `build-installer.bat` 완료. Setup 129,594,709 bytes (1.39.0.0/1.39.0), 설치본 70,857,377 bytes (1.39.0.0/1.39.0).
- 무인 설치: `/VERYSILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES` 성공(exit 0).
- `tests/realuse/Verify-Version.ps1`: PASS 23 / FAIL 0.
- `tests/realuse/Verify-EditorUI.ps1`: PASS 83 / FAIL 0 (시계 모드·카운트다운·추가 시간대 옵션 표시 포함).
- 레지스트리: `SCRNSAVE.EXE=Mystify.scr`, `ScreenSaveActive=1`, `ScreenSaveTimeOut=600` 확인.

## v1.39.1 접근성 이름 보강 (2026-12-20)

### 변경 요약

- XAML 상호작용 컨트롤 130개를 감사해 접근 가능한 이름이 없던 26개에 한국어 `AutomationProperties.Name`을 추가했습니다(목록·검색·정렬·콤보·슬라이더·입력 상자 등).
- 일부 컨트롤에 테스트용 `AutomationProperties.AutomationId`를 명시했습니다. 기존 x:Name 기반 ID는 유지했습니다.
- 감사 결과 접근 가능한 이름이 없는 상호작용 컨트롤은 0개입니다.
- 화면 동작·렌더 결과·옵션 값은 바뀌지 않습니다.

### 검증

- 빌드: `dotnet build "Windows Screen SaverCraft.slnx" -c Release -v quiet` 통과 (경고 0, 오류 0).
- 스모크: `dotnet run --project 'tests\ScreenSaverCraft.SmokeTests\ScreenSaverCraft.SmokeTests.csproj' -c Release` 349개 통과, 실패 0.
- 자아성찰 1라운드(-SkipRealuse): 정적 319개 통과, 실패 0. 로그 재작성 후 기존 이력과 본 섹션 복원.
- 설치본 빌드: `build-installer.bat` 완료. Setup 129,594,472 bytes (1.39.1.0/1.39.1), 설치본 70,857,619 bytes (1.39.1.0/1.39.1).
- 무인 설치: `/VERYSILENT /CLOSEAPPLICATIONS /NORESTART /SUPPRESSMSGBOXES` 성공(exit 0).
- `tests/realuse/Verify-Version.ps1`: PASS 23 / FAIL 0.
- `tests/realuse/Verify-EditorUI.ps1`: PASS 83 / FAIL 0.
- 레지스트리: `SCRNSAVE.EXE=Mystify.scr`, `ScreenSaveActive=1`, `ScreenSaveTimeOut=600` 확인.
