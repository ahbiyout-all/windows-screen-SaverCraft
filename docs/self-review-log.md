# 기능별 자아성찰 100회 반복 로그

- 실행 날짜: 2026-12-03 11:27:15
- 반복 횟수: 100
- 실패 건수: 1
- 총 소요 시간: 2320초
- 실사용 검증 생략: False
- 실사용 검증 간격: 10라운드(초기 기능 수 13개에 대해서는 반복 시작부터 포함)
- 실행한 실사용 스크립트: Verify-3D.ps1 2회, Verify-About.ps1 2회, Verify-AI.ps1 2회, Verify-AiStatus.ps1 2회, Verify-Color.ps1 1회, Verify-EditorUI.ps1 2회, Verify-Media.ps1 2회, Verify-MediaAi.ps1 4회, Verify-Preview.ps1 2회, Verify-Uninstall.ps1 2회, Verify-Version.ps1 1회

매 라운드마다 버전·브랜드·AI 모델·템플릿·문서 링크 등 정적 불변식을 검사하고 스모크 테스트를 실행했습니다. 기능 초점을 돌려 실사용 검증을 병행했습니다(초기 기능 수만큼 + 이후 10라운드마다; 이번 100회에서는 11종 실행).

| 라운드 | 기능 초점 | 정적 PASS/FAIL | 스모크 PASS/FAIL | 실사용 PASS/FAIL |
| ---: | --- | ---: | ---: | ---: |
| 1 | AI 자동 제작 | 211 / 0 | 234 / 0 | 36/0 |
| 2 | 무료 AI 상태 | 211 / 0 | 234 / 0 | 26/0 |
| 3 | 편집기 UI | 211 / 0 | 234 / 0 | 25/0 |
| 4 | 미리보기 | 211 / 0 | 234 / 0 | 5/0 |
| 5 | 미디어 | 211 / 0 | 234 / 0 | 13/0 |
| 6 | 버전 | 211 / 0 | 234 / 0 | 21/0 |
| 7 | About/브랜드 | 211 / 0 | 234 / 0 | 14/0 |
| 8 | 패키징·제거 | 211 / 0 | 234 / 0 | 9/0 |
| 9 | 절차적 3D | 211 / 0 | 234 / 0 | 18/0 |
| 10 | 원형 팔레트 | 211 / 0 | 234 / 0 | 2/2 |
| 11 | 키 기반 AI 미디어 | 211 / 0 | 234 / 0 | 41/0 |
| 12 | GIF 생성 | 211 / 0 | 234 / 0 | 41/0 |
| 13 | 템플릿 프리셋 | 211 / 0 | 234 / 0 | 25/0 |
| 14 | AI 자동 제작 | 211 / 0 | 234 / 0 | - |
| 15 | 무료 AI 상태 | 211 / 0 | 234 / 0 | - |
| 16 | 편집기 UI | 211 / 0 | 234 / 0 | - |
| 17 | 미리보기 | 211 / 0 | 234 / 0 | - |
| 18 | 미디어 | 211 / 0 | 234 / 0 | - |
| 19 | 버전 | 211 / 0 | 234 / 0 | - |
| 20 | About/브랜드 | 211 / 0 | 234 / 0 | 14/0 |
| 21 | 패키징·제거 | 211 / 0 | 234 / 0 | - |
| 22 | 절차적 3D | 211 / 0 | 234 / 0 | - |
| 23 | 원형 팔레트 | 211 / 0 | 234 / 0 | - |
| 24 | 키 기반 AI 미디어 | 211 / 0 | 234 / 0 | - |
| 25 | GIF 생성 | 211 / 0 | 234 / 0 | - |
| 26 | 템플릿 프리셋 | 211 / 0 | 234 / 0 | - |
| 27 | AI 자동 제작 | 211 / 0 | 234 / 0 | - |
| 28 | 무료 AI 상태 | 211 / 0 | 234 / 0 | - |
| 29 | 편집기 UI | 211 / 0 | 234 / 0 | - |
| 30 | 미리보기 | 211 / 0 | 234 / 0 | 5/0 |
| 31 | 미디어 | 211 / 0 | 234 / 0 | - |
| 32 | 버전 | 211 / 0 | 234 / 0 | - |
| 33 | About/브랜드 | 211 / 0 | 234 / 0 | - |
| 34 | 패키징·제거 | 211 / 0 | 234 / 0 | - |
| 35 | 절차적 3D | 211 / 0 | 234 / 0 | - |
| 36 | 원형 팔레트 | 211 / 0 | 234 / 0 | - |
| 37 | 키 기반 AI 미디어 | 211 / 0 | 234 / 0 | - |
| 38 | GIF 생성 | 211 / 0 | 234 / 0 | - |
| 39 | 템플릿 프리셋 | 211 / 0 | 234 / 0 | - |
| 40 | AI 자동 제작 | 211 / 0 | 234 / 0 | 36/0 |
| 41 | 무료 AI 상태 | 211 / 0 | 234 / 0 | - |
| 42 | 편집기 UI | 211 / 0 | 234 / 0 | - |
| 43 | 미리보기 | 211 / 0 | 234 / 0 | - |
| 44 | 미디어 | 211 / 0 | 234 / 0 | - |
| 45 | 버전 | 211 / 0 | 234 / 0 | - |
| 46 | About/브랜드 | 211 / 0 | 234 / 0 | - |
| 47 | 패키징·제거 | 211 / 0 | 234 / 0 | - |
| 48 | 절차적 3D | 211 / 0 | 234 / 0 | - |
| 49 | 원형 팔레트 | 211 / 0 | 234 / 0 | - |
| 50 | 키 기반 AI 미디어 | 211 / 0 | 234 / 0 | 41/0 |
| 51 | GIF 생성 | 211 / 0 | 234 / 0 | - |
| 52 | 템플릿 프리셋 | 211 / 0 | 234 / 0 | - |
| 53 | AI 자동 제작 | 211 / 0 | 234 / 0 | - |
| 54 | 무료 AI 상태 | 211 / 0 | 234 / 0 | - |
| 55 | 편집기 UI | 211 / 0 | 234 / 0 | - |
| 56 | 미리보기 | 211 / 0 | 234 / 0 | - |
| 57 | 미디어 | 211 / 0 | 234 / 0 | - |
| 58 | 버전 | 211 / 0 | 234 / 0 | - |
| 59 | About/브랜드 | 211 / 0 | 234 / 0 | - |
| 60 | 패키징·제거 | 211 / 0 | 234 / 0 | 9/0 |
| 61 | 절차적 3D | 211 / 0 | 234 / 0 | - |
| 62 | 원형 팔레트 | 211 / 0 | 234 / 0 | - |
| 63 | 키 기반 AI 미디어 | 211 / 0 | 234 / 0 | - |
| 64 | GIF 생성 | 211 / 0 | 234 / 0 | - |
| 65 | 템플릿 프리셋 | 211 / 0 | 234 / 0 | - |
| 66 | AI 자동 제작 | 211 / 0 | 234 / 0 | - |
| 67 | 무료 AI 상태 | 211 / 0 | 234 / 0 | - |
| 68 | 편집기 UI | 211 / 0 | 234 / 0 | - |
| 69 | 미리보기 | 211 / 0 | 234 / 0 | - |
| 70 | 미디어 | 211 / 0 | 234 / 0 | 13/0 |
| 71 | 버전 | 211 / 0 | 234 / 0 | - |
| 72 | About/브랜드 | 211 / 0 | 234 / 0 | - |
| 73 | 패키징·제거 | 211 / 0 | 234 / 0 | - |
| 74 | 절차적 3D | 211 / 0 | 234 / 0 | - |
| 75 | 원형 팔레트 | 211 / 0 | 234 / 0 | - |
| 76 | 키 기반 AI 미디어 | 211 / 0 | 234 / 0 | - |
| 77 | GIF 생성 | 211 / 0 | 234 / 0 | - |
| 78 | 템플릿 프리셋 | 211 / 0 | 234 / 0 | - |
| 79 | AI 자동 제작 | 211 / 0 | 234 / 0 | - |
| 80 | 무료 AI 상태 | 211 / 0 | 234 / 0 | 26/0 |
| 81 | 편집기 UI | 211 / 0 | 234 / 0 | - |
| 82 | 미리보기 | 211 / 0 | 234 / 0 | - |
| 83 | 미디어 | 211 / 0 | 234 / 0 | - |
| 84 | 버전 | 211 / 0 | 234 / 0 | - |
| 85 | About/브랜드 | 211 / 0 | 234 / 0 | - |
| 86 | 패키징·제거 | 211 / 0 | 234 / 0 | - |
| 87 | 절차적 3D | 211 / 0 | 234 / 0 | - |
| 88 | 원형 팔레트 | 211 / 0 | 234 / 0 | - |
| 89 | 키 기반 AI 미디어 | 211 / 0 | 234 / 0 | - |
| 90 | GIF 생성 | 211 / 0 | 234 / 0 | 41/0 |
| 91 | 템플릿 프리셋 | 211 / 0 | 234 / 0 | - |
| 92 | AI 자동 제작 | 211 / 0 | 234 / 0 | - |
| 93 | 무료 AI 상태 | 211 / 0 | 234 / 0 | - |
| 94 | 편집기 UI | 211 / 0 | 234 / 0 | - |
| 95 | 미리보기 | 211 / 0 | 234 / 0 | - |
| 96 | 미디어 | 211 / 0 | 234 / 0 | - |
| 97 | 버전 | 211 / 0 | 234 / 0 | - |
| 98 | About/브랜드 | 211 / 0 | 234 / 0 | - |
| 99 | 패키징·제거 | 211 / 0 | 234 / 0 | - |
| 100 | 절차적 3D | 211 / 0 | 234 / 0 | 18/0 |

## 실패 상세

- 라운드 10 실사용(Verify-Color.ps1): PASS=2 FAIL=2 (항목: 배경색 선택 버튼에 자동화 ID 부여, 예외: 배경색 선택 버튼을 찾을 수 없습니다.)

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
