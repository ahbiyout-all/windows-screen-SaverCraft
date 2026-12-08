# Windows Screen SaverCraft

Windows 화면보호기(`.scr`)를 만들고 등록하는 데스크톱 앱입니다. 템플릿을 선택하고 옵션을 조정한 뒤, 설정이 내장된 독립 실행형 `.scr` 파일로 내보낼 수 있습니다.

- **현재 버전:** 1.21.1 ([Semantic Versioning 2.0.0](docs/VERSIONING.md) 준수)
- **문서:** [문서 목차](docs/README.md) · [변경 로그 / 패치노트](docs/CHANGELOG.md) · [릴리스 절차](docs/RELEASE.md)
- 버전의 유일한 원본은 저장소 루트의 `VERSION` 파일입니다.

## 주요 기능

- **템플릿 + 옵션 편집**: 별빛, 버블, 매트릭스, 파티클, 사진 슬라이드, 영상/GIF, 시계/문구, 오로라, 눈내림, 불꽃놀이, AI 아트, 3D 도형, 3D 은하, 3D 파티클. 각 템플릿마다 마지막으로 사용한 옵션값을 따로 저장하고 템플릿을 오갈 때 저장본을 적용합니다. 각 템플릿마다 기본·잔잔한·화려한 프리셋 3종을 제공하며 선택 시 주요 옵션이 일괄 적용됩니다. 1.20.0은 템플릿별 옵션값을 프로젝트에 저장하도록 확장했습니다.
- **랜덤 주사위·기본값 버튼**: 옵션 영역의 `🎲 랜덤`을 클릭할 때마다 현재 템플릿의 시각 옵션을 새 조합으로 바꾸고, 옆의 `↺ 기본값` 버튼으로 기본값에 되돌립니다. 문구·글꼴·미디어·종료 시 잠금·최대 FPS·템플릿은 유지되며, 무작위 값은 스키마의 범위·형식·허용 값 안에서 선택됩니다.
- **네 가지 색상 테마**: 옵션 영역의 `딥 오로라`, `선셋 네온`, `포레스트 미스트`, `로열 갤럭시` 테마를 누르면 배경·주 색상·보조 색상·강조 색상을 현재 템플릿의 색상 옵션에 바로 적용합니다.
- **공통 후처리**: 블룸·비네트·그레인을 모든 템플릿에 선택적으로 적용합니다. 기본값은 0이라 기존 외형을 유지하고, 느린 장비에서는 해상도와 내부 품질을 자동으로 낮춰 부드럽게 재생합니다.
- **실시간 미리보기**: 편집기에서 즉시 렌더링 확인, 전체화면 테스트 지원
- **원형 색상 팔레트**: 색상 선택 창에서 색조 고리·채도 원·밝기 슬라이더로 색을 고르고, 원형으로 배치된 빠른 색상도 한 번에 선택
- **미디어 관리**: 이미지/영상/GIF 가져오기, 순서 변경, 프로젝트 파일에 자산 포함
- **독립형 `.scr` 내보내기**: 런타임 실행 파일 끝에 프로젝트 ZIP을 붙여 단일 파일로 배포
- **Windows 연동**: `/s`(실행), `/c`(설정), `/p <hwnd>`(설정 창 미리보기) 처리 및 레지스트리 적용/해제
- **AI 자동 제작**: 한국어 요구 사항만 입력하면 키 없는 무료 AI 모델이 템플릿·색상·속도·문구를 제안 (모델별 맞춤 요청, 자동 전환, 일시 오류 재시도, 실패 시 프리셋 대체). 요구 사항에서 빠른 응답·간결·정확한 스키마·창의적 디자인·복잡한 추론·다국어·3D·템플릿 유형을 분석해 모델별 강점·건강도·JSON 품질·응답 속도·현재 가용성·즐겨찾기를 반영한 **자동 배정 1순위와 선정 이유**를 표시하고 실패 시 다음 모델로 자동 전환. 분위기·형용사로 편집기 프리셋도 함께 추천하고 근거에 표시합니다. 원하면 키·가입 없이 실제 이미지나 애니메이션 GIF도 함께 만들어 사진 슬라이드·영상/GIF 템플릿에 바로 반영합니다(기본 해제, opt-in).
- **무료 AI 상태 메뉴**: 모델별 역할·현재 상태·응답 시간 확인, 전체 연결 확인, 키 없는 무료 AI 사이트·접근 방법·machine-readable 소스 모음
- **키 기반 AI 미디어 생성**: 사용자가 등록한 API 키로 실제 이미지·영상을 만들어 프로젝트와 `.scr`에 포함 (opt-in). 키는 DPAPI로 암호화 저장하고 화면에는 마스킹해 표시하며, 생성 결과와 프롬프트에 맞춰 템플릿·전환·재생 옵션을 자동 구성합니다.
- **애니메이션 GIF 생성**: AI 이미지 여러 장, 생성 영상, 사용자가 고른 사진 여러 장을 프레임으로 합쳐 무한 반복 GIF를 만듭니다. 외부 인코더 없이 자체 LZW 인코더로 만들고 프레임 수·간격·최대 크기를 선택할 수 있습니다. 중간 프레임은 정리하고 최종 GIF만 내부 자산으로 프로젝트·`.scr`에 포함됩니다.
- **한국어 UI**, 다중 모니터 전체화면, DPI 인식, 입력 시 종료, 종료 시 잠금 옵션

## 요구 환경

- Windows 10/11 (x64)
- 빌드: .NET 10 SDK

## 빌드

```powershell
# 전체 빌드
dotnet build "Windows Screen SaverCraft.slnx" -c Release

# 검증
dotnet run --project tests/ScreenSaverCraft.SmokeTests -c Release

# 단일 파일 .scr 게시 → publish\Windows Screen SaverCraft.scr
powershell -ExecutionPolicy Bypass -File .\publish.ps1

# 데스크톱 독립형 앱 + Inno Setup 설치 프로그램 자동 빌드
build-installer.bat
```

`build-installer.bat` 한 번으로 게시 → exe/scr 복제 → 아이콘 생성 → 샘플 복사 → Inno Setup 컴파일까지 수행하며, 결과물은 `installer\output\Windows Screen SaverCraft Setup.exe`입니다.

게시 결과 `publish\Windows Screen SaverCraft.scr`은 편집기 겸 기본 런타임입니다. 편집기에서 **내보내기**를 하면 이 파일을 복사하고 프로젝트 설정을 임베드한 새 `.scr`을 만듭니다. 설치 프로그램은 같은 실행 파일을 `Windows Screen SaverCraft.exe`(바탕화면/시작메뉴 실행용)와 `Windows Screen SaverCraft.scr`(화면보호기 등록용)로 함께 설치하며, 사용자 단위(`%LOCALAPPDATA%\Programs`)에 설치되므로 관리자 권한이 필요하지 않습니다.

### 실사용 검증

설치본을 대상으로 UI 자동화 + 프레임 캡처(정적 화면은 `PrintWindow`, 영상 재생은 실제 화면 캡처)로 실제 사용 흐름을 검증합니다. PowerShell 7 이상이 필요합니다.

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-EditorUI.ps1   # 열기/저장/내보내기/Windows 적용·해제 + 레지스트리 원복
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Preview.ps1    # /p <hwnd> 부모 창 임베드 및 미리보기 프레임 변화
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Media.ps1      # 실제 MP4/GIF 가져오기·재생·패키징·기동
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-About.ps1      # 제작자 정보 창 및 공식 채널 링크 표시
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-AI.ps1         # 로컬 스텁 서버로 AI 생성·적용·대체 흐름 검증
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-AiStatus.ps1   # 무료 AI 상태 메뉴·연결 확인·최근 생성 모델 표시 검증
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-MediaAi.ps1    # 사용자 키 등록·DPAPI 저장·이미지 생성·편집기 적용·패키징 검증
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Uninstall.ps1  # 제거(/u) 시 이 앱의 .scr 설정만 정리 검증
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Version.ps1    # SemVer 형식·버전 전파·문서·About 표시 검증
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-3D.ps1         # 3D 템플릿 프레임 변화·옵션·내보내기 검증
```

### 기능별 자아성찰 반복 검증

기능 초점을 돌려 정적 불변식·스모크·실사용 검증을 반복하고 라운드별 결과를 `docs/self-review-log.md`에 기록합니다.

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Invoke-SelfReview.ps1 -Rounds 100
```

`Verify-AI.ps1`은 `http://127.0.0.1:18765`, `Verify-AiStatus.ps1`은 `http://127.0.0.1:18766`, `Verify-MediaAi.ps1`은 `http://127.0.0.1:18767`에 로컬 스텁 서버를 띄워 실제 외부 AI 서비스에 요청하지 않습니다. 실행 중 `WSSC_AI_ENDPOINT`와 `WSSC_AI_MODEL`을 스텁 값으로 지정한 뒤 종료 시 모두 복원합니다. `Verify-MediaAi.ps1`은 등록 전 `media-keys.bin`을 임시 백업하고 종료 시 원래 상태로 되돌립니다. `Verify-Uninstall.ps1`은 설치본의 `/u`만 직접 호출하므로, 설치 프로그램의 `[UninstallRun]` 연결은 별도로 `build-installer.bat` 결과물로 확인합니다.

`Verify-Media.ps1`은 `%TEMP%\wssc_media`의 `flower.mp4`, `animated.gif`를 사용하며 없으면 자동 다운로드합니다. 애니메이션 GIF의 프레임 전환은 엔진 수준에서도 아래 명령으로 결정적으로 확인할 수 있습니다.

```powershell
dotnet run --project tests/ScreenSaverCraft.SmokeTests -c Release -- --check-gif "<animated.gif>"
```

## 템플릿

| 템플릿 | 설명 | 주요 옵션 |
|---|---|---|
| 별빛 | 성운 배경 위를 날아가는 별, 깜빡임과 워프 연출 | 성운 배경, 별 깜빡임, 속도, 퍼짐 |
| 버블 | 그라디언트·림 하이라이트가 있는 방울, 터짐 파동 | 개수, 수명, 터짐 효과, 하이라이트 |
| 매트릭스 | 한글 문자를 포함한 문자 폭포 | 문자 셋, 글로우, 글리치 빈도 |
| 파티클 | 방사·중력·와류·궤도·나비 입자 | 입자 방식, 꼬리 길이, 주/보조 색상, 크기(수명에 따라 보간) |
| 사진 슬라이드 | Ken Burns 줌/패닝과 다양한 전환 | 전환 효과(블러·페이드+줌 포함), 셔플, 표시 시간 |
| 영상 / GIF | 영상 또는 GIF 반복 재생 | 셔플, GIF FPS, 반복, 재생 속도 |
| 시계 / 문구 | 아날로그/디지털 시계와 여러 줄 문구 | 아날로그 시계, 글꼴, 글로우, 위치 |
| 오로라 | 여러 겹의 빛 리본과 배경 별 | 리본 수, 파동 진폭, 팔레트, 글로우 |
| 눈내림 | 깊이별 눈송이와 바람·흔들림 | 눈 개수, 바람, 크기 범위, 배경 그라디언트 |
| 불꽃놀이 | 로켓 발사 → 폭발 → 중력 낙하 | 발사 간격, 폭발 입자 수, 중력, 팔레트 |
| AI 아트 | AI가 제안한 팔레트·문구로 빛이 흐르는 추상 화면 (흐르는 리본/소용돌이/파동) | 팔레트, 빛 방울 수, 움직임, 흐름 강도, 글로우, 문구 |
| 3D 도형 | 깊이감 있게 회전하는 입체 도형 (토러스/매듭/구/정육면체/정이십면체) | 도형, 표현 방식(채우기/와이어프레임/점), 개수, 카메라 거리, 기울기, 글로우, 자동 공전 |
| 3D 은하 | 나선팔과 별 구름이 있는 입체 은하 | 별 개수, 나선팔 수, 회전 속도, 카메라 거리, 기울기, 팔레트, 글로우 |
| 3D 파티클 | 3D 공간을 도는 입자 구름 (궤도/와류/분수) | 입자 수, 방식, 크기, 카메라 거리, 기울기, 글로우, 잔상 |

3D 템플릿은 외부 모델 파일 없이 코드로 만든 도형만 사용합니다. SkiaSharp 소프트웨어 렌더링을 사용하므로 추가 런타임이나 네이티브 DLL이 필요하지 않습니다. 삼각형은 최대 1,200개, 점은 최대 800개로 제한하고, 메시는 옵션이 바뀔 때만 다시 만듭니다.

`시계 / 문구`의 문구는 `|`로 구분해 여러 줄을 표시할 수 있고, 글꼴은 시스템에 설치된 글꼴 목록에서 선택합니다. 색상 팔레트는 `#RRGGBB` 값을 쉼표로 구분해 입력합니다.

## AI 자동 제작

툴바의 **AI 자동 제작** 버튼에서 원하는 분위기(예: "겨울 밤에 반짝이는 눈과 오로라")를 한국어로 입력하면 템플릿, 색상, 속도, 개수, 문구를 제안합니다. **분위기** 항목은 어두운 배경에서도 읽히도록 글자색을 지정했습니다. 생성 결과는 **편집기에 적용**을 누를 때만 반영되며, 이후 저장·내보내기·Windows 적용은 기존 흐름과 같습니다.

- **AI 전용 템플릿**: **AI 아트**는 AI가 제안한 색상 팔레트와 문구를 빛의 흐름(리본·소용돌이·파동)으로 보여줍니다. `AI 아트`로 요청하거나 AI가 직접 선택할 수 있고, 편집기에서도 수동으로 선택·편집할 수 있습니다. **3D 도형/은하/파티클**도 AI가 선택할 수 있으며, 도형 종류·개수·카메라 거리·글로우 같은 3D 파라미터만 제안합니다.

- **키·가입 불필요 무료 모델 여러 개**: 아래 모델을 순서대로 사용합니다. 어느 곳도 API 키나 계정이 필요 없습니다.
  1. Pollinations — `openai-fast`
  2. Kilo Gateway — `kilo-auto/free`
  3. Kilo Gateway — `inclusionai/ling-3.2-flash:free`
  4. Kilo Gateway — `baidu/ernie-5.5-flash-preview:free`
  5. Kilo Gateway — `reflection/beam-free`
  6. Kilo Gateway — `liquid/lfm-3-1.7b:free`
  7. Kilo Gateway — `nvidia/nemotron-3.5-super-vl:free`
  8. Kilo Gateway — `openrouter/free`
  9. Kilo Gateway — `particle-ai/particle-1:free`
  10. Kilo Gateway — `recursive/flint-v1.0:free`
  11. Kilo Gateway — `stealth/glyph-cluster`
- 카탈로그에서 사라진 `dots-studio/dots-3-note-preview:free`, `cohere/north-mini-code:free`는 제거했습니다(404). 새 모델은 Kilo 무료 카탈로그와 최소 JSON 생성 요청으로 확인했습니다.
- **생성 품질**: 템플릿 이름과 ID를 먼저 읽고, 띄어쓰기·비슷한 단어를 정규화한 뒤 분위기와 형용사까지 반영합니다. 잘못된 팔레트·줄바꿈·범위 값은 실제 편집기에서 쓸 수 있는 값으로 보정하고 그 내역을 결과에 표시합니다.
- **모델별 자동작업**: 각 무료 모델에 역할을 지정하고 요청 온도·토큰 상한·프롬프트 지시를 다르게 적용합니다. 엄격 JSON, 간결 생성, 균형 생성, 소형 모델용 단순 JSON 중 해당 성향을 사용하며 결과 메시지와 상태 창의 **역할** 열에서 확인할 수 있습니다.
- **연결성 강화**: 연결 확인이 최소 토큰으로 빈 응답을 받으면 상한 없이 한 번 재시도합니다. 생성과 연결 확인 모두 20초/12초 제한을 두어 한 모델이 멈춰도 다음 모델로 넘어갑니다. Kilo 모델은 주 게이트웨이(`api.kilo.ai`)가 연결되지 않으면 공식 대체 게이트웨이(`ai-gateway.kilo.ai`)로 한 번 다시 시도하며, 상태·결과 메시지에 대체 경로 사용 여부가 표시됩니다. `content`가 텍스트 파트 배열이거나 `choices[].text`, `output_text`로 와도 같은 규칙으로 읽습니다. Pollinations의 실제 모델명(`gpt-oss-20b`)과 자동 라우팅 모델의 다른 응답 모델명은 불일치로 알리지 않습니다.
- **실패 시 자동 전환**: 한 모델이 요청 한도(402/429), 모델 제거(404/410), 네트워크 오류, 빈 응답, 잘못된 JSON, 안전 필터 차단을 반환하면 즉시 다음 모델로 넘어갑니다. 한도 오류는 재시도하지 않아 대기 시간을 늘리지 않습니다. 한도에 도달하거나 카탈로그에서 제거된 모델은 이후 생성 요청에서 잠시 건너뛰고(한도 1분, 제거 10분), **전체 연결 확인** 또는 개별 확인으로 성공하면 바로 다시 사용합니다. 대체 게이트웨이가 있는 모델은 주소별 이중 재시도를 이미 했으므로 같은 주소 재시도를 하지 않습니다. 성공한 모델 이름과 역할이 결과 메시지에 표시되고, 전환 이유는 결과 창과 상태 창에서 최근 이력으로 확인할 수 있습니다. 등록된 모델이 모두 실패하면 그때만 키워드 기반 프리셋으로 대체합니다. AI 사용을 해제하면 네트워크 요청 없이 프리셋만 사용합니다.
- **결과 확인**: 생성 창에서 실제 렌더 미리보기, 출처(AI/규칙 프리셋), 선택 근거, 옵션의 제안·보정·차단 내역을 항목별로 표시하고 이전 결과로 되돌릴 수 있습니다. 차단·종료·한도 회피로 빠진 모델과 그 이유도 생성 전에 확인할 수 있습니다. 사진 슬라이드·영상/GIF는 AI가 미디어를 지정할 수 없으므로 편집기에서 파일을 추가해야 화면에 표시됩니다.
- **전송 데이터**: 입력한 요구 사항, 분위기, 문구 힌트와 템플릿 옵션 스키마(키 이름과 허용 범위)만 전송합니다. 미디어 파일 경로는 전송하지 않습니다.
- **안전장치**: 응답은 JSON만 허용하며, 템플릿은 14개 중 하나, 숫자는 스키마 범위와 Step, 색상은 `#RRGGBB`/`#AARRGGBB`, 선택형은 허용 값으로 보정합니다. `MediaFiles`, `LockOnExit`, 임의 속성, 파일 경로는 적용하지 않습니다. 3D 요청에 모델 파일 경로·셰이더 코드·정점 데이터가 포함되면 거부합니다. 요청에 포함된 명령은 디자인 요구로만 취급합니다.
- **요청 한도**: 익명 요청은 제공자별로 IP 단위 제한이 있습니다(예: Pollinations 약 30~45초 간격, Kilo Gateway 무료 모델 시간당 200회). 한 곳이 막혀도 다음 모델로 자동 전환됩니다.
- 고급 사용자는 `WSSC_AI_ENDPOINT`, `WSSC_AI_MODEL` 환경변수를 **함께** 지정해 OpenAI 호환 엔드포인트 한 곳만 사용할 수 있습니다. 한쪽만 지정하면 모델을 추측하지 않고 위 무료 모델 목록을 사용합니다.
- **무료 AI 상태 메뉴**: 툴바의 **무료 AI 상태**에서 모델별 역할, 상태(사용 가능/한도 도달/연결 실패/응답 형식 오류/미확인), 응답 시간, 마지막 확인 시각을 확인할 수 있습니다. **전체 연결 확인**은 각 모델에 최소 토큰 요청을 보내 상태를 갱신합니다. AI 생성 창의 **모델 상태**에서도 같은 메뉴를 열 수 있습니다. 자동 제작에 실제로 쓴 모델만 **최근 생성 모델**로 표시되며, 연결 확인이나 프리셋 대체는 이 표시를 바꾸지 않습니다. 한도 도달·모델 제거로 최근 실패한 모델은 상태 뒤에 `(잠시 회피 중)`을 붙이고 생성에서 제외됩니다. 10분이 지난 확인 결과는 상태 뒤에 `(오래됨)`을 붙이고 요약의 ‘사용 가능’ 개수에서는 제외하며 ‘오래된 확인’으로 따로 표시합니다. 모델별 응답 시간·상태는 실행 중에만 유지되며 프롬프트·키·생성 결과는 디스크에 기록하지 않습니다.
- **무료 AI 자동 점검**: 편집기를 열면 10분마다(첫 점검은 시작 후 30초) 사용 중인 무료 모델에 최소 요청을 보냅니다. OpenAI 호환 모델 목록을 여러 경로·여러 페이지에서 수집하고, 별칭 중복을 정리한 뒤 모델 ID의 `:free`, `/free`, `free-`, `-free`, `free` 규칙 또는 provider `isFree`/`is_free` 메타데이터로 고른 후보에 최소 요청과 실제 프로젝트 JSON 생성을 모두 확인해 등록합니다. 404/410으로 서비스 종료가 확인된 모델은 사용 목록에서 제외하고, 30분 뒤 다시 확인해 살아나면 복원합니다. 일시적인 429·5xx·네트워크 오류는 제거하지 않고 건강도 점수에만 반영합니다. 상태 창에서 점검 주기·자동 등록 여부·최대 등록 수를 바꾸고, 모델별 차단/해제와 최근 수집 이력을 확인할 수 있습니다. 자동 등록·종료·차단·건강도·즐겨찾기·설정은 앱 데이터 폴더의 `ai-directory.json`에 저장해 다시 실행해도 유지됩니다. 모델이 연속으로 실패하면 후보 탐색 수와 다음 점검 간격을 자동으로 완화해 무료 서비스에 보내는 요청을 줄입니다. 상태 창에서는 이름/건강도/상태 정렬, 검색, 차단 모델 숨기기, 즐겨찾기 고정을 사용할 수 있고 **진단 내보내기**로 프롬프트·키·주소를 제외한 상태 정보를 파일로 저장할 수 있습니다. 고급 사용자가 `WSSC_AI_ENDPOINT`와 `WSSC_AI_MODEL`을 함께 지정하면 이 자동 수집은 사용하지 않고 지정한 모델만 점검합니다.

## 키 기반 AI 미디어 생성

기존 **AI 자동 제작**은 키 없이 설정만 제안합니다. 1.8.0의 **AI 미디어 생성**은 별도 opt-in 기능으로, 사용자가 직접 등록한 API 키로 화면보호기에 넣을 이미지와 영상을 실제로 만듭니다. 키가 없으면 기존 무료 모델 11개와 프리셋 동작은 전혀 바뀌지 않습니다.

- **툴바**: **API 키 관리**에서 제공자별 키를 여러 개 추가·수정·삭제하고 연결을 확인합니다. **AI 미디어 생성**에서 프롬프트, 이미지/영상, 개수·길이, 사용할 키를 골라 생성한 뒤 **편집기에 추가**를 누릅니다.
- **제공자**: Pollinations, OpenAI, Google Gemini, Runway, 사용자 정의 엔드포인트. 기본 모델은 각각 `black-forest-labs/flux.1-schnell`·`google/veo-3.1-fast`, `gpt-image-2.5-sunburst`, `gemini-nano-banana-2.1`, `seedance2_5`이며 창에서 직접 바꿀 수 있습니다.
- **사용자 정의 엔드포인트**: `{prompt}`/`{model}` 자리표시자, GET/POST, Bearer·쿼리·헤더·없음 인증, Base64·URL·원본 응답과 `data.0.b64_json` 같은 응답 경로를 설정할 수 있습니다.
- **자동 전환**: 최근 성공 키부터 시도하고, 실패하면 다음 키·제공자로 넘어갑니다. 오류 메시지의 API 키는 `***`로 마스킹하며, 연결 확인으로 성공하면 즉시 다시 사용합니다.
- **키 보관**: `%LOCALAPPDATA%\Windows Screen SaverCraft\media-keys.bin`에 Windows DPAPI(`CurrentUser`)로 암호화해 저장합니다. 평문 키는 디스크에 쓰지 않고, 목록·오류·결과 UI에는 마스킹된 값만 표시합니다.
- **안전장치**: 서버가 돌려준 경로는 절대 쓰지 않습니다. 앱이 받은 바이트만 PNG/JPEG/GIF/WebP/BMP/MP4/WebM 시그니처와 용량(이미지 32MB, 영상 300MB)으로 검사한 뒤 임시 파일에 기록하고 `ProjectStore.ImportMedia`를 통해 GUID 이름의 내부 자산으로 추가합니다. `file://` 등 http/https가 아닌 다운로드 URL은 거부합니다.
- **프로젝트 적용**: 이미지 결과는 **사진 슬라이드**, 영상 결과는 **영상 / GIF** 템플릿으로 전환하고 미디어 목록에 추가합니다. 이후 저장·`.scr` 내보내기·Windows 적용은 기존 흐름과 같으며 생성 자산은 프로젝트와 `.scr` 안에 포함됩니다.

## 사용 흐름

1. 편집기(`Windows Screen SaverCraft.scr` 더블클릭 또는 인자 없이 실행)를 엽니다.
2. 왼쪽에서 템플릿을 선택하고 오른쪽에서 색상·속도·개수 등의 옵션을 조정합니다. 색상은 **선택** 버튼에서 원형 팔레트(색조 고리 + 채도 원 + 밝기)를 사용하거나 HEX를 직접 입력할 수 있습니다. 또는 **AI 자동 제작**으로 초안을 생성한 뒤 **편집기에 적용**합니다. 실제 이미지·영상이 필요하면 **API 키 관리**에서 키를 등록한 뒤 **AI 미디어 생성**을 사용합니다. 상단 **대기(초)**는 목록에서 클릭해 선택하거나 60~86400 사이의 숫자를 직접 입력할 수 있습니다.
3. 가운데 미리보기에서 결과를 확인하고 **전체화면 테스트**로 실제 환경을 점검합니다.
4. **저장**으로 `*.ssproj` 프로젝트를 보관합니다.
5. **.scr 내보내기**로 배포용 화면보호기를 만듭니다.
6. **Windows에 적용**을 누르면 현재 사용자의 화면보호기로 등록됩니다. **적용 해제**로 비활성화할 수 있습니다(이전 화면보호기 설정은 자동 복원되지 않습니다).

샘플 프로젝트는 `samples/` 폴더에 있습니다. 편집기의 **열기**로 바로 불러올 수 있습니다.

### 문제 해결

실행 중 오류로 종료되면 편집기 화면에 오류 메시지가 표시되고, 상세 내용은 `%LOCALAPPDATA%\Windows Screen SaverCraft\error.log`에 기록됩니다. 설치본을 사용 중이라면 새 설치 프로그램을 다시 실행해 설치 파일을 갱신해야 합니다.

## 구조

```
src/ScreenSaverCraft.Core/   설정 모델, ssproj/ZIP 저장, scr 패키징, 레지스트리 적용
src/ScreenSaverCraft.App/    WPF 편집기 + 런타임 + SkiaSharp 렌더 엔진 + AI 생성
  ├─ Ai/                   키 없는 무료 AI 제공자 순환, 응답 검증, 프리셋 대체
  └─ MediaAi/              사용자 키 기반 이미지·영상 생성, DPAPI 보관, 바이트 검증
tests/...SmokeTests/        저장/불러오기, 패키징 왕복, AI/미디어 생성 가짜 응답 검증
tests/realuse/              설치본 대상 편집기 UI /p 미리보기 / 미디어 실사용 검증
VERSION                    유일한 버전 원본 (SemVer 2.0.0)
Directory.Build.props      VERSION → .NET 어셈블리 버전 전파
docs/                      버전 관리 규칙, 변경 로그, 상세 패치노트, 릴리스 절차
publish.ps1                 단일 파일 게시 스크립트
installer/*.iss             Inno Setup 6 설치 스크립트
build-installer.bat         게시 + 설치 프로그램 자동 빌드
```

### 렌더링 방식

SkiaSharp로 프레임을 그려 `WriteableBitmap`에 복사하고 WPF `Image`로 표시합니다. 영상은 `MediaElement`를 별도 레이어로 겹치고, GIF는 `SKCodec`으로 프레임을 디코딩해 같은 캔버스에 그립니다.

## 알려진 제한

- Windows 전용입니다.
- GIF 프레임 디코딩은 SkiaSharp `SKCodec`에 의존하므로 일부 특수 GIF(불완전 프레임 등)는 표현이 다를 수 있습니다.
- 다중 모니터는 가상 화면 전체를 덮는 단일 전체화면 창으로 처리합니다(모니터별 다른 설정은 미지원).
- `.scr` 등록은 현재 사용자(`HKCU`) 범위입니다.

## 제작자 및 공식 채널

| 항목 | 내용 |
|---|---|
| 개발자 · 저작권 | AhBiYout (Copyright © 2026 AhBiYout. All rights reserved.) |
| 소속회사 | (주)청운정보시스템 — <https://cisnet.co.kr> |
| GitHub 저장소 | <https://github.com/ahbiyout-all/windows-screen-SaverCraft> |
| 소스 복제 | `git clone https://github.com/ahbiyout-all/windows-screen-SaverCraft.git` |
| 공식 구글 블로그 | <https://ahbiyoutvibe.blogspot.com/> |
| 라이선스 | [MIT License](LICENSE) |

편집기 툴바의 **제작자 정보** 버튼에서도 같은 내용을 확인하고 각 링크로 이동할 수 있습니다. 설치본에는 `LICENSE` 파일이 함께 포함됩니다.
