$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root 'src/ScreenSaverCraft.App/ScreenSaverCraft.App.csproj'
$output = Join-Path $root 'publish'

Write-Host 'Windows Screen SaverCraft 게시 시작...' -ForegroundColor Cyan
# 이전 게시물의 PDB/DLL이 설치본에 섞이지 않도록 전체를 새로 만든다.
if (Test-Path $output) { Remove-Item $output -Recurse -Force }
dotnet publish $project -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o $output

if ($LASTEXITCODE -ne 0) { throw "게시 실패 (exit $LASTEXITCODE)" }

$source = Join-Path $output 'ScreenSaverCraft.App.exe'
$target = Join-Path $output 'Windows Screen SaverCraft.scr'
if (-not (Test-Path $source)) { throw "실행 파일을 찾을 수 없습니다: $source" }
if (Test-Path $target) { Remove-Item $target -Force }
Move-Item $source $target
Write-Host "완료: $target" -ForegroundColor Green
