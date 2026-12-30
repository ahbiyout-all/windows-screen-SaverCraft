# 릴리스 절차

Semantic Versioning 2.0.0 규칙은 [VERSIONING.md](VERSIONING.md)를 따릅니다. 이 문서는 버전을 올려 배포까지 가는 순서와 검증 체크리스트입니다.

## 1. 버전 결정

1. 변경 사항을 [VERSIONING.md](VERSIONING.md)의 증가 기준과 대조해 MAJOR / MINOR / PATCH 중 하나를 고릅니다.
2. 저장소 루트의 `VERSION`을 수정합니다. 앞뒤 공백 없이 `X.Y.Z` 한 줄만 둡니다.
3. 설치 스크립트에는 버전 기본값이 없습니다. `build-installer.bat`가 `VERSION`을 읽어 전달하므로 이 파일은 수정하지 않습니다. 직접 ISCC를 실행하면 버전 누락 오류가 납니다.

## 2. 패치노트 작성

1. [CHANGELOG.md](CHANGELOG.md) 맨 위에 새 섹션을 추가합니다.

   ```markdown
   ## [X.Y.Z] - YYYY-MM-DD

   ### 추가됨 / 변경됨 / 수정됨 / 제거됨
   - 변경 내용
   ```

2. [releases/TEMPLATE.md](releases/TEMPLATE.md)를 복사해 `releases/vX.Y.Z.md`를 작성하고 CHANGELOG의 버전 링크를 연결합니다.
3. 배포된 버전의 문서는 절대 다시 쓰지 않습니다. 정정이 필요하면 새 PATCH 버전으로 올립니다.
4. **검증 결과 수치는 실행 로그를 확인한 뒤에만 기재합니다.** 빌드·스모크·자아성찰·실사용·설치본 버전·레지스트리는 실제 명령 출력과 `docs/self-review-log.md`를 확인한 값으로 적습니다. 아직 끝나지 않은 검증의 예상값이나 목표값을 완료 결과로 쓰지 않고, 미실행 항목은 `미실행`으로 표시합니다. 이미 배포된 패치노트에 잘못된 수치가 있다면 수정하지 않고 새 PATCH 버전의 노트에 정정 사유와 실제값을 명시합니다.

## 3. 빌드 및 검증

```powershell
# 컴파일과 단위/스모크 검증
dotnet build "AhBiYout Screen SaverCraft.slnx" -c Release
dotnet run --project tests/ScreenSaverCraft.SmokeTests -c Release

# 설치 프로그램 생성 및 설치
cmd.exe /c "build-installer.bat"
Start-Process "installer\output\AhBiYout Screen SaverCraft Setup.exe" -ArgumentList "/VERYSILENT","/CLOSEAPPLICATIONS","/NORESTART" -Wait

# 실제 사용 흐름 검증
# Verify-Version.ps1은 설치된 EXE의 버전을 확인하므로 반드시 설치 후에 실행한다.
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Version.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-About.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-EditorUI.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Preview.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Media.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-AI.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-AiStatus.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Color.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File tests\realuse\Verify-Uninstall.ps1
```

## 4. 체크리스트

- [ ] `VERSION`이 SemVer 2.0.0 형식이고 앞 0이 없음
- [ ] `dotnet build` 경고 0 / 오류 0
- [ ] 스모크 테스트 전체 통과
- [ ] `Invoke-SelfReview.ps1 -Rounds 100` 실패 0건 및 `docs/self-review-log.md` 갱신
- [ ] 설치본 파일 버전이 `X.Y.Z.0`, 제품 버전이 `X.Y.Z`로 표시됨
- [ ] About 창에 `버전 X.Y.Z` 표시됨
- [ ] AI 생성 → 편집기 적용 → 저장 → 내보내기 → Windows 적용 흐름 정상
- [ ] 화면 보호기 목록 등록 시 UAC 확인 후 `System32`에 프로젝트 이름 기반의 새 `.scr`가 생기고 Windows 설정 목록에 표시됨 (같은 이름이 있으면 `이름 (2).scr`)
- [ ] **등록 제거** 창에 이 앱이 등록한 항목만 나오고, Windows 기본 화면보호기는 목록에 없으며, 체크한 항목만 삭제됨
- [ ] 등록 제거 시 `System32`의 선택한 등록본과(등록본이 적용돼 있었다면) 레지스트리 설정이 함께 정리됨
- [ ] 화면보호기 레지스트리가 검증 전 백업한 값으로 복원됨 (경로·대기시간·활성 여부; `Mystify.scr`는 테스트 픽스처 예시)
- [ ] 설치 제거 시 이 앱의 `.scr`(설치 폴더·화면 보호기 목록 등록본)만 해제되고 다른 화면보호기는 유지됨
- [ ] `%LOCALAPPDATA%\AhBiYout Screen SaverCraft\error.log`에 새 기록 없음
- [ ] CHANGELOG와 `releases/vX.Y.Z.md`가 최종 코드와 일치
- [ ] 패치노트의 검증 수치가 실제 실행 로그(`docs/self-review-log.md` 포함)와 일치하며 미실행 항목을 완료로 적지 않음
- [ ] 실사용 검증이 실패하면 로그에 실패 항목 이름이 남아 자동 점검 요청 같은 외부 요인과 구분할 수 있음
- [ ] 설치 프로그램(AppId 동일)이 이전 버전 위에 업그레이드 설치되고 제거 시 `/u`가 한 번만 호출됨(`RunOnceId`)
- [ ] Inno Setup 6.3 이상으로 컴파일되고 `.iss`가 UTF-8 BOM으로 저장되어 설치 UI 한글이 깨지지 않음
- [ ] (선택) 코드 서명: `WINDOWS_CERT_BASE64`/`WINDOWS_CERT_PASSWORD` 시크릿 설정 시 Release 워크플로의 `Code sign (optional)` 단계가 실행되어 EXE/SCR/Setup이 서명됨 (미설정 시 건너뜀)

## 5. 호환성 주의

- 설치 프로그램 `AppId`는 `{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}`로 유지합니다. 바꾸면 기존 설치 위에 업그레이드되지 않고 별도 프로그램으로 설치됩니다.
- 이전 `*.ssproj`와 내보낸 `.scr`을 새 버전에서 열 수 있어야 합니다. 깨지는 변경은 MAJOR로 올리고 마이그레이션 방법을 패치노트에 적습니다.
