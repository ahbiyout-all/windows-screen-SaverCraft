# 버전 관리 규칙 (Semantic Versioning 2.0.0)

이 프로젝트의 모든 릴리즈 버전은 [Semantic Versioning 2.0.0](https://semver.org/spec/v2.0.0.html)을 따릅니다. 이 문서는 표준 규칙을 프로젝트에 적용한 것입니다.

## 1. 버전 형식

```
MAJOR.MINOR.PATCH[-사전공개][+빌드메타데이터]
```

- `MAJOR`, `MINOR`, `PATCH`는 음이 아닌 정수이며 **앞에 0을 붙이지 않습니다.** (`1.1.0`은 올바름, `01.1.0` / `1.01.0` / `1.1.00`은 잘못됨)
- 사전공개 식별자는 `-` 뒤에 점으로 구분하며 `[0-9A-Za-z-]`만 사용합니다. 숫자 식별자에는 앞 0을 붙이지 않습니다. (`1.2.0-alpha.1`, `1.2.0-rc.2`는 올바름, `1.2.0-rc.01`은 잘못됨)
- 빌드 메타데이터는 `+` 뒤에 점으로 구분한 식별자이며 **버전 우선순위 계산에 영향을 주지 않습니다.** (`1.2.0+20261119`)

## 2. 버전 증가 기준

이 프로젝트의 "공개 API"는 다음과 같습니다. 이 항목들이 호환되지 않게 바뀌면 MAJOR를 올립니다.

- 명령줄 스위치: `/s`(실행), `/c`(설정), `/p <hwnd>`(미리보기), `/u`(설치 제거 시 정리, 설치 프로그램이 호출)
- 프로젝트 파일 형식: `*.ssproj`(ZIP 기반), 내보낸 `.scr`의 프로젝트 푸터(`WSSCRAFT`, 구 형식 `ABYSFPRJ` 읽기 호환)
- Windows 등록 방식: `HKCU\Control Panel\Desktop` 값, 설치 프로그램 `AppId`

| 변경 내용 | 올리는 자리 | 예시 |
| --- | --- | --- |
| 공개 API 호환성 깨짐 (위 항목 제거·형식 변경) | **MAJOR** | `1.1.0` → `2.0.0` |
| 이전 버전과 호환되는 새 기능 추가 (새 템플릿·옵션·AI 제공자 등) | **MINOR** | `1.1.0` → `1.2.0` |
| 이전 버전과 호환되는 버그 수정 (한글 깨짐, GIF 재생, 문서 오타 등) | **PATCH** | `1.1.0` → `1.1.1` |
| 배포 전 검증용 사전공개 | **사전공개** | `1.2.0-rc.1` |
| 빌드 날짜·커밋 식별 | **빌드 메타데이터** | `1.2.0+20261119` |

> 참고: `ScreenSaverProject.Version`(`"1.0"`)은 **앱 버전이 아니라 프로젝트 파일 형식 버전**입니다. 형식을 바꿀 때만 올리며, 이전 파일을 읽을 수 없게 된다면 동시에 앱의 MAJOR 버전도 올립니다.

## 3. 우선순위

1. `MAJOR`, `MINOR`, `PATCH`를 숫자로 차례대로 비교합니다.
2. 사전공개 버전은 같은 핵심 버전의 일반 버전보다 **낮습니다.** (`1.0.0-rc.1 < 1.0.0`)
3. 사전공개 식별자는 왼쪽부터 비교합니다. 숫자는 숫자끼리, 문자열은 ASCII 순서로 비교하며 숫자가 문자열보다 낮습니다. 식별자가 모두 같으면 식별자가 더 많은 쪽이 높습니다.

```
1.0.0-alpha < 1.0.0-alpha.1 < 1.0.0-alpha.beta < 1.0.0-beta
            < 1.0.0-beta.2 < 1.0.0-beta.11 < 1.0.0-rc.1 < 1.0.0
```

빌드 메타데이터는 우선순위에서 무시합니다. `1.0.0+build.1`과 `1.0.0+build.2`는 동일한 버전입니다.

## 4. 단일 버전 원본과 전파 경로

```
VERSION  (예: 1.1.0)
  ├─ Directory.Build.props  → Version, InformationalVersion,
  │                           AssemblyVersion/FileVersion (1.1.0.0)
  ├─ build-installer.bat    → ISCC /DMyAppVersion → [Setup] AppVersion
  ├─ AboutWindow            → 어셈블리 InformationalVersion → "버전 1.1.0"
  └─ docs/CHANGELOG.md, docs/releases/vX.Y.Z.md
```

- **버전을 바꿀 때는 `VERSION` 파일만 수정합니다.** 다른 파일에 같은 버전을 직접 입력하지 않습니다.
- `installer\AhBiYout Screen SaverCraft.iss`에는 버전 기본값을 두지 않습니다. `#ifndef MyAppVersion`에서 값이 없으면 컴파일을 중단하므로 직접 ISCC를 실행할 때도 반드시 `/D"MyAppVersion=..."`를 전달하거나 `build-installer.bat`를 사용합니다. 옛 버전이 조용히 굳는 것을 막기 위한 장치입니다.
- .NET `AssemblyVersion` / `FileVersion`은 숫자 4구성만 허용하므로 SemVer의 핵심 3자리에 `.0`을 붙여 자동 생성합니다. 사전공개·빌드 메타데이터는 `InformationalVersion`에 그대로 표시됩니다.

## 5. 버전 변경 절차

1. 저장소 루트의 `VERSION`을 새 SemVer 값으로 바꿉니다. (앞뒤 공백 없이 한 줄)
2. `docs/CHANGELOG.md` 맨 위에 `## [X.Y.Z] - YYYY-MM-DD` 항목을 추가합니다.
3. `docs/releases/vX.Y.Z.md`에 상세 패치노트를 작성합니다. (`releases/TEMPLATE.md` 사용)
4. [RELEASE.md](RELEASE.md)의 체크리스트를 수행합니다.
5. 검증 명령: `pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Version.ps1`

## 6. 변경 금지 규칙

한 번 배포한 버전의 내용은 **수정하지 않습니다.** 배포 후 버그를 고치거나 문서를 바로잡아야 하면 반드시 새 버전(PATCH 이상)으로 올려 다시 배포합니다. 사전공개 버전도 배포했다면 동일하게 취급합니다.
