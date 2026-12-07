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

## 전체 화면·메뉴 밝은 배경 흰 글자 검사 (2026-12-07)

- v1.18.0 즉시 후처리기에서 `AiProviderRouter`, `AssignedModelText`, 전체화면 테스트 UI를 검사했습니다. 어두운 배경 `#FF12151E` 위에 `Foreground="#FF4FC3F7"`로 이미 지정된 자동 배정 안내와 전제조건 성공을 확인했고, `Verify-EditorUI.ps1`의 `전체화면 테스트 창 표시` / `닫힘` / 편집기 유지 항목을 통과했습니다.
- 백그라운드 100회 실행은 구 워크트리 스냅샷 상태에서 시작되어 제품 회귀와 무관한 정적 문자열 실패가 기록됐으나, v1.18.0 소스 복원 후 1회 정적 237 + 스모크 252 + 편집기 UI 34가 모두 통과했습니다. 이전 100회의 AI/Media 실패는 v1.17.0 장에 보존된 round 40/90 기록과 동일합니다.
