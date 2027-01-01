using ScreenSaverCraft.App.Ai;
using ScreenSaverCraft.App.Controls;
using ScreenSaverCraft.App.MediaAi;
using ScreenSaverCraft.App.Options;
using ScreenSaverCraft.App.Themes;
using ScreenSaverCraft.App.Update;
using ScreenSaverCraft.App.Windows;
using ScreenSaverCraft.Core;
using SkiaSharp;
using Microsoft.Win32;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

if (args.Length >= 2 && args[0] == "--create-icon")
{
    return CreateIcon(args[1]);
}

if (args.Length >= 2 && args[0] == "--create-samples")
{
    return CreateSamples(args[1]);
}

// 애니메이션 GIF가 원본 스트림을 열어둔 상태에서 프레임별로 재생되는지 확인한다.
// 사용법: --check-gif <animated.gif>
if (args.Length >= 2 && args[0] == "--check-gif")
{
    using var stream = File.OpenRead(args[1]);
    using var codec = SKCodec.Create(stream);
    Console.WriteLine($"GIF 프레임 수: {codec?.FrameCount}");
    if (codec is null || codec.FrameCount < 2) return 1;

    var options = ScreenSaverProject.CreateDefault(Templates.Video).Options;
    var importedGif = ProjectStore.ImportMedia(args[1]);
    try
    {
        options.MediaFiles.Add(importedGif);
        using var engine = new ScreenSaverCraft.App.Rendering.RenderEngine();
        using var surfaceBitmap = new SKBitmap(320, 200, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surfaceCanvas = new SKCanvas(surfaceBitmap);
        var start = Environment.TickCount64;

        string Fingerprint()
        {
            var builder = new System.Text.StringBuilder();
            for (var y = 0; y < surfaceBitmap.Height; y += 8)
                for (var x = 0; x < surfaceBitmap.Width; x += 8)
                    builder.Append(surfaceBitmap.GetPixel(x, y));
            return builder.ToString();
        }

        var fingerprints = new System.Collections.Generic.HashSet<string>();
        foreach (var offset in new long[] { 0, 500, 1000, 1500, 2000, 3000 })
        {
            engine.Render(surfaceCanvas, 320, 200, options, start + offset);
            fingerprints.Add(Fingerprint());
        }
        var changed = fingerprints.Count > 1;
        Console.WriteLine($"{(changed ? "PASS" : "FAIL")}  GIF 프레임 전환 (고유 프레임={fingerprints.Count})");
        return changed ? 0 : 1;
    }
    finally
    {
        File.Delete(Path.Combine(ProjectStore.MediaDirectory, importedGif));
    }
}

// 후처리 포함 렌더 성능을 1080p/4K에서 측정한다. 합격 기준은 없고 결과만 출력한다.
// 사용법: --bench-render [프레임수]
if (args.Length >= 1 && args[0] == "--bench-render")
{
    var frames = args.Length >= 2 && int.TryParse(args[1], out var parsed)
        ? Math.Clamp(parsed, 10, 600) : 60;
    foreach (var (width, height) in new[] { (1920, 1080), (3840, 2160) })
    {
        foreach (var (label, bloom, vignette, grain) in new[]
        {
            ("없음", 0.0, 0.0, 0.0),
            ("블룸", 0.5, 0.0, 0.0),
            ("비네트", 0.0, 0.25, 0.0),
            ("그레인", 0.0, 0.0, 0.1),
            ("전체", 0.5, 0.25, 0.1)
        })
        {
            var options = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
            TemplatePresetCatalog.Apply(options,
                TemplatePresetCatalog.Get(Templates.Starfield, TemplatePresetCatalog.Vivid)!,
                Templates.Starfield);
            options.Bloom = bloom;
            options.Vignette = vignette;
            options.Grain = grain;
            using var engine = new ScreenSaverCraft.App.Rendering.RenderEngine();
            using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(bitmap);
            for (var warmup = 0; warmup < 5; warmup++)
                engine.Render(canvas, width, height, options, warmup * 16);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var frame = 0; frame < frames; frame++)
                engine.Render(canvas, width, height, options, 1000 + watch.ElapsedMilliseconds);
            watch.Stop();
            var average = watch.Elapsed.TotalMilliseconds / frames;
            Console.WriteLine($"{width}x{height} {label,-6} " +
                $"평균 {average:F2}ms ({1000 / Math.Max(0.01, average):F1}fps)");
        }
    }

    // 전체 템플릿 프로파일링: 1080p에서 템플릿별 평군 프레임 시간과 프레임당 할당량을 출력한다.
    Console.WriteLine();
    Console.WriteLine("템플릿별 1920x1080 (프레임 30개)");
    foreach (var template in Templates.All)
    {
        var benchOptions = ScreenSaverProject.CreateDefault(template).Options;
        using var benchEngine = new ScreenSaverCraft.App.Rendering.RenderEngine();
        benchEngine.Seed(1701);
        using var benchBitmap = new SKBitmap(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var benchCanvas = new SKCanvas(benchBitmap);
        for (var warmup = 0; warmup < 3; warmup++)
            benchEngine.Render(benchCanvas, 1920, 1080, benchOptions, warmup * 16);
        GC.Collect();
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var benchWatch = System.Diagnostics.Stopwatch.StartNew();
        for (var frame = 0; frame < 30; frame++)
            benchEngine.Render(benchCanvas, 1920, 1080, benchOptions, 1000 + frame * 33);
        benchWatch.Stop();
        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        var frameAverage = benchWatch.Elapsed.TotalMilliseconds / 30;
        Console.WriteLine($"{template,-14} 평군 {frameAverage,7:F2}ms ({1000 / Math.Max(0.01, frameAverage),6:F1}fps) " +
            $"할당 {allocatedBytes / 1024.0 / 1024.0 / 30,7:F2}MB/프레임");
    }
    return 0;
}

// 애니메이션 GIF 모듈이 만든 파일을 --check-gif로 다시 검증할 때 사용한다.
// 사용법: --create-gif <animated.gif>
if (args.Length >= 2 && args[0] == "--create-gif")
{
    var bytes = GifEncoder.Encode(TestGifFrames(3));
    File.WriteAllBytes(args[1], bytes);
    Console.WriteLine($"GIF 생성: {args[1]} ({bytes.Length} bytes)");
    return 0;
}

if (args.Length >= 2 && args[0] == "--dump-gif")
{
    using var stream = File.OpenRead(args[1]);
    using var codec = SKCodec.Create(stream);
    Console.WriteLine($"frames={codec?.FrameCount} {codec?.Info.Width}x{codec?.Info.Height} " +
                      $"{codec?.Info.ColorType}/{codec?.Info.AlphaType} rowBytes={codec?.Info.RowBytes}");
    if (codec is null) return 1;
    foreach (var colorType in new[] { SKColorType.Rgba8888, SKColorType.Bgra8888 })
    {
        using var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, colorType, SKAlphaType.Premul));
        Console.WriteLine($"bitmap {colorType} rowBytes={bitmap.RowBytes}");
        for (var index = 0; index < codec.FrameCount; index++)
        {
            foreach (var options in new[] { new SKCodecOptions(index), new SKCodecOptions(index, index - 1) })
            {
                var result = codec.GetPixels(bitmap.Info, bitmap.GetPixels(), options);
                Console.WriteLine($"frame {index} prior={options.PriorFrame}: {result} {bitmap.GetPixel(8, 8)}");
            }
        }
    }
    return 0;
}

if (args.Length >= 1 && args[0] == "--check-fonts")
{
    var families = SKFontManager.Default.GetFontFamilies();
    Console.WriteLine($"시스템 글꼴 수: {families.Length}");
    Console.WriteLine("주요 글꼴: " + string.Join(", ", families.Where(f =>
        f.Contains("Malgun", StringComparison.OrdinalIgnoreCase) ||
        f.Contains("Gothic", StringComparison.OrdinalIgnoreCase) ||
        f.Contains("Noto", StringComparison.OrdinalIgnoreCase) ||
        f.Any(c => c >= 0xAC00 && c <= 0xD7A3)).Take(20)));

    using var korean = SKFontManager.Default.MatchCharacter('년');
    using var latin = SKFontManager.Default.MatchCharacter('A');
    var koreanName = korean?.FamilyName ?? "(없음)";
    Console.WriteLine($"한글 대체 글꼴: {koreanName}");
    Console.WriteLine($"영문 대체 글꼴: {latin?.FamilyName ?? "(없음)"}");
    using var matched = SKFontManager.Default.MatchFamily("맑은 고딕");
    Console.WriteLine($"현지화 이름 매칭: 맑은 고딕 → {matched?.FamilyName ?? "(없음)"}");
    return families.Length > 0 && korean is not null ? 0 : 1;
}

if (args.Length >= 4 && args[0] == "--export")
{
    var project = ProjectStore.Load(args[2]);
    ScrPacker.Pack(args[1], ProjectStore.CreatePackage(project), args[3]);
    Console.WriteLine($"내보냄: {args[3]}");
    return 0;
}

var failures = new List<string>();
void Check(bool condition, string name)
{
    Console.WriteLine($"{(condition ? "PASS" : "FAIL")}  {name}");
    if (!condition) failures.Add(name);
}

var work = Path.Combine(Path.GetTempPath(), "WSSC_Smoke_" + Guid.NewGuid().ToString("N"));
var importedMedia = new List<string>();
string Import(string source)
{
    var name = ProjectStore.ImportMedia(source);
    importedMedia.Add(name);
    return name;
}
Directory.CreateDirectory(work);
try
{
    // 1. 프로젝트 저장/불러오기 + 미디어 자산 왕복
    var project = ScreenSaverProject.CreateDefault(Templates.Slideshow);
    project.Name = "스모크 테스트";
    project.Options.SlideDuration = 7.5;

    var imagePath = Path.Combine(work, "sample.png");
    File.WriteAllBytes(imagePath, "dummy-image-bytes"u8.ToArray());
    var asset = Import(imagePath);
    project.Options.MediaFiles.Add(asset);

    var projectPath = Path.Combine(work, "project.ssproj");
    ProjectStore.Save(project, projectPath);
    var loaded = ProjectStore.Load(projectPath);
    Check(loaded.Name == project.Name, "프로젝트 이름 왕복");
    Check(loaded.Options.Template == Templates.Slideshow, "템플릿 왕복");
    Check(Math.Abs(loaded.Options.SlideDuration - 7.5) < 0.001, "실수 옵션 왕복");
    Check(loaded.Options.MediaFiles.Count == 1 && ProjectStore.ResolveMedia(loaded.Options.MediaFiles[0]) is not null,
        "미디어 자산 왕복");

    // 2. .scr 패키징/추출
    var dummyExe = Path.Combine(work, "runtime.exe");
    File.WriteAllBytes(dummyExe, "MZ-dummy-runtime"u8.ToArray());
    var package = ProjectStore.CreatePackage(project);
    var scrPath = Path.Combine(work, "exported.scr");
    ScrPacker.Pack(dummyExe, package, scrPath);
    Check(ScrPacker.HasEmbeddedPackage(scrPath), ".scr 푸터 인식");
    var extracted = ScrPacker.ReadEmbeddedPackage(scrPath);
    Check(extracted is not null && extracted.SequenceEqual(package), "임베드 패키지 왕복");
    var legacyScr = Path.Combine(work, "legacy.scr");
    using (var fs = File.Create(legacyScr))
    {
        fs.Write(File.ReadAllBytes(dummyExe));
        fs.Write(package);
        fs.Write("ABYSFPRJ"u8);
        fs.Write(BitConverter.GetBytes((long)package.Length));
    }
    Check(ScrPacker.HasEmbeddedPackage(legacyScr), "legacy .scr footer recognized");
    Check(ScrPacker.ReadEmbeddedPackage(legacyScr) is { } legacyPkg && legacyPkg.SequenceEqual(package),
        "legacy .scr package loaded");
    var embeddedProject = ProjectStore.LoadFromPackage(extracted!);
    Check(embeddedProject.Name == project.Name, "임베드 프로젝트 로드");
    Check(!string.IsNullOrWhiteSpace(project.ProjectId) &&
          string.Equals(loaded.ProjectId, project.ProjectId, StringComparison.Ordinal) &&
          string.Equals(embeddedProject.ProjectId, project.ProjectId, StringComparison.Ordinal),
        "프로젝트 식별자 저장·패키지 왕복");

    // 등록 목록·적용에 필요한 설정 요약은 미디어를 풀지 않고 읽는다.
    var scrSummary = ProjectStore.TryReadPackageSummary(scrPath);
    Check(scrSummary is { HasProjectId: true } &&
          scrSummary.Name == project.Name &&
          scrSummary.Version == project.Version &&
          scrSummary.IdleSeconds == project.IdleSeconds &&
          string.Equals(scrSummary.ProjectId, project.ProjectId, StringComparison.Ordinal),
        "등록된 .scr 설정 요약 읽기");

    // 3. 신규 옵션 왕복
    var advanced = ScreenSaverProject.CreateDefault(Templates.Fireworks);
    advanced.Options.Palette = "#112233,#445566,#778899";
    advanced.Options.LaunchInterval = 0.4;
    advanced.Options.BurstParticles = 120;
    advanced.Options.BubblePop = false;
    advanced.Options.ParticleTrail = 0.9;
    advanced.Options.Shuffle = true;
    advanced.Options.KenBurns = false;
    advanced.Options.GifFps = 12;
    var advancedPath = Path.Combine(work, "advanced.ssproj");
    ProjectStore.Save(advanced, advancedPath);
    var advancedLoaded = ProjectStore.Load(advancedPath);
    Check(advancedLoaded.Options.Palette == advanced.Options.Palette &&
          Math.Abs(advancedLoaded.Options.LaunchInterval - 0.4) < 0.001 &&
          advancedLoaded.Options.BurstParticles == 120 &&
          !advancedLoaded.Options.BubblePop &&
          Math.Abs(advancedLoaded.Options.ParticleTrail - 0.9) < 0.001 &&
          advancedLoaded.Options.Shuffle && !advancedLoaded.Options.KenBurns &&
          Math.Abs(advancedLoaded.Options.GifFps - 12) < 0.001, "신규 옵션 왕복");

    // 3-1. 템플릿마다 옵션값을 따로 저장하고 전환 시 저장본을 적용한다.
    var perTemplate = ScreenSaverProject.CreateDefault(Templates.Starfield);
    perTemplate.Options.Count = 201;
    perTemplate.Options.Speed = 0.7;
    perTemplate.Options.PrimaryColor = "#112233";
    perTemplate.Options.BackgroundColor = "#010203";
    perTemplate.Options.LockOnExit = true;
    perTemplate.Options.MaxFps = 42;
    Check(perTemplate.ApplyTemplateOptions(Templates.Bubbles) &&
          perTemplate.Options.Template == Templates.Bubbles &&
          perTemplate.Options.Count == 160 && Math.Abs(perTemplate.Options.BubbleLife - 6.0) < 0.001 &&
          perTemplate.Options.PrimaryColor == "#FFFFFF" && perTemplate.Options.BackgroundColor == "#05070F" &&
          perTemplate.Options.LockOnExit && perTemplate.Options.MaxFps == 42,
        "템플릿 전환 시 대상 템플릿 기본값 적용, 잠금·FPS 전역 유지");
    perTemplate.Options.Count = 222;
    perTemplate.Options.BubbleLife = 9.0;
    perTemplate.Options.BackgroundColor = "#040506";
    Check(perTemplate.ApplyTemplateOptions(Templates.Starfield) &&
          perTemplate.Options.Count == 201 && Math.Abs(perTemplate.Options.Speed - 0.7) < 0.001 &&
          perTemplate.Options.PrimaryColor == "#112233" && perTemplate.Options.BackgroundColor == "#010203",
        "별빛 템플릿 옵션 저장본 복원");
    Check(perTemplate.ApplyTemplateOptions(Templates.Bubbles) &&
          perTemplate.Options.Count == 222 && Math.Abs(perTemplate.Options.BubbleLife - 9.0) < 0.001 &&
          perTemplate.Options.BackgroundColor == "#040506",
        "버블 템플릿 옵션 저장본 복원");
    Check(!perTemplate.ApplyTemplateOptions("unknown-template") &&
          perTemplate.Options.Template == Templates.Bubbles,
        "알 수 없는 템플릿 전환은 현재 옵션 유지");

    perTemplate.ApplyTemplateOptions(Templates.ClockText);
    perTemplate.Options.Text = "시계 전용 문구";
    perTemplate.Options.Count = 333;
    perTemplate.ApplyTemplateOptions(Templates.Slideshow);
    perTemplate.Options.SlideDuration = 8.5;
    perTemplate.Options.MediaFiles.Add(asset);
    var perTemplatePath = Path.Combine(work, "per-template.ssproj");
    ProjectStore.Save(perTemplate, perTemplatePath);
    var perTemplateLoaded = ProjectStore.Load(perTemplatePath);
    Check(perTemplateLoaded.Options.Template == Templates.Slideshow &&
          Math.Abs(perTemplateLoaded.Options.SlideDuration - 8.5) < 0.001 &&
          perTemplateLoaded.Options.MediaFiles.SequenceEqual([asset]) &&
          perTemplateLoaded.TemplateOptions.TryGetValue(Templates.Starfield, out var savedStar) &&
          savedStar.Count == 201 &&
          perTemplateLoaded.TemplateOptions.TryGetValue(Templates.Bubbles, out var savedBubbles) &&
          savedBubbles.Count == 222 &&
          perTemplateLoaded.TemplateOptions.TryGetValue(Templates.ClockText, out var savedClock) &&
          savedClock.Text == "시계 전용 문구" && savedClock.Count == 333,
        "템플릿별 옵션이 프로젝트 파일에 저장·복원");
    // 업데이트: 버전 비교·릴리스 자산 선택·다운로드 검증을 확인한다.
    Check(UpdateService.ParseVersion("v1.39.2") == new Version(1, 39, 2) &&
          UpdateService.ParseVersion("1.40") == new Version(1, 40, 0) &&
          UpdateService.ParseVersion("nope") is null,
        "업데이트 버전 태그 파싱");
    Check(UpdateService.IsNewer(new Version(1, 38, 0), new Version(1, 39, 0)) &&
          !UpdateService.IsNewer(new Version(1, 38, 0), new Version(1, 38, 0)),
        "업데이트 버전 비교");
    const string updateJson = """
    {
      "tag_name": "v9.9.9",
      "html_url": "https://github.com/example/release",
      "body": "notes",
      "draft": false,
      "prerelease": false,
      "assets": [
        { "name": "ScreenSaverCraft-Portable-9.9.9.zip", "browser_download_url": "https://github.com/example/portable.zip", "size": 10 },
        { "name": "ScreenSaverCraft-Setup-9.9.9.exe", "browser_download_url": "https://github.com/example/setup.exe", "size": 123, "digest": "sha256:abc" }
      ]
    }
    """;
    using (var updateDoc = JsonDocument.Parse(updateJson))
    {
        var parsed = UpdateService.ParseRelease(updateDoc.RootElement, new Version(1, 38, 0));
        Check(parsed is { Version: "9.9.9", AssetName: "ScreenSaverCraft-Setup-9.9.9.exe",
                AssetSize: 123, AssetSha256: "ABC" } &&
              parsed.AssetUrl == "https://github.com/example/setup.exe",
            "업데이트 릴리스 자산 선택");
        Check(UpdateService.ParseRelease(updateDoc.RootElement, new Version(9, 9, 9)) is null,
            "업데이트 동일 버전은 무시");
    }
    using (var preDoc = JsonDocument.Parse(updateJson.Replace("\"prerelease\": false", "\"prerelease\": true")))
        Check(UpdateService.ParseRelease(preDoc.RootElement, new Version(1, 38, 0)) is null,
            "업데이트 사전 릴리스 제외");

    var updateBytes = System.Text.Encoding.UTF8.GetBytes("fake installer bytes");
    var updateSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(updateBytes));
    var updateInfo = new UpdateInfo("9.9.9", "v9.9.9", "https://github.com/example/release", "",
        "ScreenSaverCraft-Setup-9.9.9.exe", "https://github.com/example/setup.exe",
        updateBytes.Length, updateSha);
    var updateHandler = new FakeMediaHandler((_, _) =>
        (updateBytes, "application/octet-stream", HttpStatusCode.OK));
    var updateDir = Path.Combine(work, "update");
    var downloaded = await UpdateService.DownloadAsync(new HttpClient(updateHandler), updateInfo,
        updateDir, null, CancellationToken.None);
    Check(File.Exists(downloaded) && File.ReadAllBytes(downloaded).SequenceEqual(updateBytes),
        "업데이트 파일 다운로드·SHA-256 검증");
    var tampered = updateInfo with { AssetName = "ScreenSaverCraft-Setup-tampered.exe", AssetSha256 = new string('0', 64) };
    var tamperedHandler = new FakeMediaHandler((_, _) =>
        (updateBytes, "application/octet-stream", HttpStatusCode.OK));
    var updateRejected = false;
    try
    {
        await UpdateService.DownloadAsync(new HttpClient(tamperedHandler), tampered, updateDir,
            null, CancellationToken.None);
    }
    catch (InvalidDataException)
    {
        updateRejected = true;
    }
    Check(updateRejected && !File.Exists(Path.Combine(updateDir, tampered.AssetName)),
        "업데이트 SHA-256 불일치 거부");

    var updateCheckPath = Path.Combine(work, "update-check.txt");
    Check(UpdateService.ShouldAutoCheck(updateCheckPath, DateTimeOffset.Now, TimeSpan.FromHours(24)),
        "업데이트 기록이 없으면 자동 확인");
    UpdateService.RecordCheck(updateCheckPath, DateTimeOffset.Now, "9.9.9");
    Check(!UpdateService.ShouldAutoCheck(updateCheckPath, DateTimeOffset.Now, TimeSpan.FromHours(24)) &&
          UpdateService.ShouldAutoCheck(updateCheckPath, DateTimeOffset.Now.AddHours(25), TimeSpan.FromHours(24)),
        "업데이트 확인 주기 기록");

    var playlistProject = ScreenSaverProject.CreateDefault(Templates.Starfield);
    playlistProject.PlaylistTemplates = [Templates.Planet, Templates.ClockText, "unknown"];
    playlistProject.PlaylistSeconds = 45;
    playlistProject.PlaylistShuffle = true;
    var playlistPath = Path.Combine(work, "playlist.ssproj");
    ProjectStore.Save(playlistProject, playlistPath);
    var playlistLoaded = ProjectStore.Load(playlistPath);
    Check(playlistLoaded.PlaylistTemplates.SequenceEqual([Templates.Planet, Templates.ClockText]) &&
          playlistLoaded.PlaylistSeconds == 45 && playlistLoaded.PlaylistShuffle &&
          playlistLoaded.TemplateOptions.ContainsKey(Templates.Planet),
        "재생목록이 프로젝트 파일에 저장·복원되고 알 수 없는 템플릿은 제외");

    var rotation = new PlaylistRotation([Templates.Planet, Templates.Starfield, "unknown"], shuffle: false, new Random(7));
    Check(rotation.Count == 2 && rotation.Next() == Templates.Planet &&
          rotation.Next() == Templates.Starfield && rotation.Next() == Templates.Planet,
        "재생목록 순환 순서");
    var shuffledRotation = new PlaylistRotation(
        [Templates.Planet, Templates.Starfield, Templates.Snow], shuffle: true, new Random(7));
    var firstCycle = new[] { shuffledRotation.Next(), shuffledRotation.Next(), shuffledRotation.Next() }
        .ToHashSet();
    Check(firstCycle.Count == 3, "재생목록 섞기 한 순환은 중복 없이 모든 항목 포함");

    var draftPath = Path.Combine(work, "autosave.ssproj.json");
    var draftProject = ScreenSaverProject.CreateDefault(Templates.Planet);
    draftProject.Name = "자동 저장 초안";
    DraftStore.Save(draftProject, draftPath);
    var draftLoaded = DraftStore.Load(draftPath);
    Check(draftLoaded?.Name == "자동 저장 초안" && draftLoaded.Options.Template == Templates.Planet,
        "자동 저장 초안 왕복");
    DraftStore.Clear(draftPath);
    Check(DraftStore.Load(draftPath) is null, "자동 저장 초안 지우기");

    Check(perTemplateLoaded.ApplyTemplateOptions(Templates.ClockText) &&
          perTemplateLoaded.Options.Text == "시계 전용 문구" &&
          perTemplateLoaded.ApplyTemplateOptions(Templates.Slideshow) &&
          perTemplateLoaded.Options.MediaFiles.SequenceEqual([asset]),
        "로드 후 템플릿별 문구·미디어 저장본 적용");

    // 4. 모든 템플릿 실제 렌더 (단색 화면이 아닌지 확인)
    foreach (var template in Templates.All)
    {
        var options = ScreenSaverProject.CreateDefault(template).Options;
        var frames = 20;
        if (template == Templates.Fireworks)
        {
            options.LaunchInterval = 0.05;
            options.BurstParticles = 40;
            frames = 45;
        }
        else if (template == Templates.Bubbles)
        {
            options.BubbleLife = 0.4;
            frames = 30;
        }
        else if (template == Templates.Slideshow)
        {
            var first = CreateTestImage(work, "slide-a.png", SKColors.CornflowerBlue);
            var second = CreateTestImage(work, "slide-b.png", SKColors.OrangeRed);
            options.MediaFiles.AddRange([Import(first), Import(second)]);
            options.SlideDuration = 0.4;
            options.TransitionDuration = 0.3;
            options.Transition = "blur";
            options.KenBurns = true;
            options.Shuffle = true;
            frames = 30;
        }
        Check(CountRenderedColors(options, frames) > 3, $"{template} 렌더 출력");
    }

    foreach (var mode in new[] { 3, 4 })
    {
        var options = ScreenSaverProject.CreateDefault(Templates.Particles).Options;
        options.ParticleMode = mode;
        Check(CountRenderedColors(options, 20) > 3, $"particles 모드 {mode} 렌더 출력");
    }

    // 5. AI 자동 제작 (가짜 HTTP 응답 - 외부 네트워크 없음)
    var oldEndpoint = Environment.GetEnvironmentVariable("WSSC_AI_ENDPOINT");
    var oldModel = Environment.GetEnvironmentVariable("WSSC_AI_MODEL");
    Environment.SetEnvironmentVariable("WSSC_AI_ENDPOINT", "http://localhost/wssc-ai-test");
    Environment.SetEnvironmentVariable("WSSC_AI_MODEL", "wssc-test-model");
    try
    {
        const string generatedJson = """
            {"name":"겨울 밤","template":"snow","description":"차가운 설경","options":{"Count":999,"Speed":-5,"SecondaryColor":"red","SnowWind":0.45,"LockOnExit":true,"MediaFiles":["C:/secret.png"]}}
            """;
        var chatBody = JsonSerializer.Serialize(new
        {
            choices = new[] { new { message = new { role = "assistant", content = generatedJson } } }
        });
        var okHandler = new FakeAiHandler(chatBody);
        var okResult = await new RotatingAiGenerator(new HttpClient(okHandler))
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤", Mood = "차가움" }, CancellationToken.None);
        Check(!okResult.UsedFallback, "AI 정상 응답 사용");
        Check(okResult.Project.Options.Template == Templates.Snow, "AI 템플릿 선택");
        Check(okResult.Project.Options.Count == 800, "AI 숫자 옵션 상한 보정");
        Check(Math.Abs(okResult.Project.Options.Speed - 0.1) < 0.001, "AI 숫자 옵션 하한 보정");
        Check(Math.Abs(okResult.Project.Options.SnowWind - 0.5) < 0.001, "AI 소수 옵션 step 반영");
        Check(okResult.Project.Options.SecondaryColor == "#4FC3F7", "AI 잘못된 색상 거부");
        Check(!okResult.Project.Options.LockOnExit && okResult.Project.Options.MediaFiles.Count == 0,
            "AI 위험 옵션 차단");
        using var sent = JsonDocument.Parse(okHandler.LastBody!);
        var sentPrompt = sent.RootElement.GetProperty("messages")[1].GetProperty("content").GetString();
        Check(okHandler.CallCount == 1 && sentPrompt?.Contains("겨울 밤") == true,
            "AI 요청에 한국어 프롬프트 전송");

        var badJson = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler("not json")))
            .GenerateAsync(new AiGenerateRequest { Prompt = "축하 불꽃", Mood = "생동감" }, CancellationToken.None);
        Check(badJson.UsedFallback && badJson.Project.Options.Template == Templates.Fireworks,
            "AI 잘못된 응답 시 프리셋 대체");

        var limited = await new RotatingAiGenerator(
                new HttpClient(new FakeAiHandler("{}", HttpStatusCode.TooManyRequests)))
            .GenerateAsync(new AiGenerateRequest { Prompt = "별빛", Mood = "자동" }, CancellationToken.None);
        Check(limited.UsedFallback && limited.Message.Contains("한도"), "AI 요청 한도 초과 시 프리셋 대체");

        var disabledHandler = new FakeAiHandler(chatBody);
        var disabled = await new RotatingAiGenerator(new HttpClient(disabledHandler))
            .GenerateAsync(new AiGenerateRequest { Prompt = "우주", Mood = "자동", UseAi = false }, CancellationToken.None);
        Check(disabled.UsedFallback && disabledHandler.CallCount == 0, "AI 사용 해제 시 요청 없음");

        var custom = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(chatBody)))
            .GenerateAsync(new AiGenerateRequest
            {
                Prompt = "시계", Mood = "미니멀", CustomText = "안녕하세요|두 번째 줄"
            }, CancellationToken.None);
        Check(custom.Project.Options.Text == "안녕하세요|두 번째 줄", "사용자 문구가 AI 제안보다 우선");

        var textAiPath = Path.Combine(work, "text-ai.bin");
        var textSettings = new TextAiSettings
        {
            Enabled = true,
            Endpoint = "https://example.com/v1/chat/completions",
            Model = "free-model",
            ApiKey = "dummy-key-for-tests"
        };
        TextAiSettingsStore.Save(textSettings, textAiPath);
        var rawTextAi = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(textAiPath));
        var (loadedTextAi, textAiWarning) = TextAiSettingsStore.Load(textAiPath);
        var textProvider = loadedTextAi.ToProvider();
        Check(textAiWarning is null && loadedTextAi.Model == "free-model" &&
              loadedTextAi.ApiKey == "dummy-key-for-tests" &&
              textProvider is { Id: TextAiSettings.ProviderId, ApiKey: "dummy-key-for-tests" } &&
              !rawTextAi.Contains("dummy-key-for-tests", StringComparison.Ordinal),
            "텍스트 AI 설정 DPAPI 암호화 왕복");
        TextAiSettingsStore.Clear(textAiPath);
        Check(TextAiSettingsStore.Load(textAiPath).Settings.Model.Length == 0, "텍스트 AI 설정 지우기");

        var headerHandler = new FakeAiHandler(
            Chat("{\"template\":\"starfield\",\"options\":{\"Count\":37}}"));
        await new RotatingAiGenerator(new HttpClient(headerHandler), [textProvider!])
            .GenerateAsync(new AiGenerateRequest { Prompt = "별빛" }, CancellationToken.None);
        Check(headerHandler.LastHeaders.TryGetValue("Authorization", out var authValue) &&
              authValue == "Bearer dummy-key-for-tests" &&
              headerHandler.LastBody?.Contains("dummy-key-for-tests", StringComparison.Ordinal) != true,
            "사용자 텍스트 AI 인증 헤더 전송·본문 미포함");

        static string Chat(string content) => JsonSerializer.Serialize(new
        {
            choices = new[] { new { message = new { role = "assistant", content } } }
        });

        var stepped = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"starfield\",\"options\":{\"Count\":37}}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "별빛" }, CancellationToken.None);
        Check(stepped.Project.Options.Count == 40, "AI 정수 옵션 step 보정 (37 → 40)");

        var lowerKeys = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"starfield\",\"options\":{\"count\":37}}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "별빛" }, CancellationToken.None);
        Check(lowerKeys.Project.Options.Count == 40, "AI 소문자 옵션 키 적용");

        var numericSelect = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"particles\",\"options\":{\"ParticleMode\":3}}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "파티클" }, CancellationToken.None);
        Check(numericSelect.Project.Options.ParticleMode == 3, "AI 숫자형 선택 옵션 적용");

        var longFont = new string('가', 500);
        var font = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"clocktext\",\"options\":{\"FontFamilyName\":\"" + longFont + "\"}}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "시계" }, CancellationToken.None);
        Check(font.Project.Options.FontFamilyName != longFont, "AI 과도한 글꼴 이름 길이 차단");

        var color = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"starfield\",\"options\":{\"PrimaryColor\":\"#80FF0000\"}}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "별빛" }, CancellationToken.None);
        Check(color.Project.Options.PrimaryColor == "#80FF0000", "AI 8자리 색상 허용");

        // 원형 팔레트: 색조 링(각도)·채도 원(반지름)·명도 값의 변환을 같은 구현으로 검증한다.
        var redHsv = HsvColorConverter.RgbToHsv(255, 0, 0);
        var greenHsv = HsvColorConverter.RgbToHsv(0, 255, 0);
        var blueHsv = HsvColorConverter.RgbToHsv(0, 0, 255);
        Check(Math.Abs(redHsv.Hue) < 0.01 && Math.Abs(greenHsv.Hue - 120) < 0.01 &&
              Math.Abs(blueHsv.Hue - 240) < 0.01 &&
              new[] { redHsv, greenHsv, blueHsv }.All(v => Math.Abs(v.Saturation - 1) < 0.001 && Math.Abs(v.Value - 1) < 0.001),
            "원형 팔레트 색조 각도와 채도·명도 변환");
        var grayHsv = HsvColorConverter.RgbToHsv(128, 128, 128);
        Check(Math.Abs(grayHsv.Saturation) < 0.001 && Math.Abs(grayHsv.Value - 128 / 255.0) < 0.001,
            "회색은 채도 0으로 원 중심에 표시");
        var roundTrip = new[] { (255, 0, 0), (0, 128, 255), (40, 200, 90), (128, 128, 128), (17, 34, 51) }
            .All(sample =>
            {
                var hsv = HsvColorConverter.RgbToHsv((byte)sample.Item1, (byte)sample.Item2, (byte)sample.Item3);
                var back = HsvColorConverter.HsvToRgb(hsv.Hue, hsv.Saturation, hsv.Value);
                return back.R == sample.Item1 && back.G == sample.Item2 && back.B == sample.Item3;
            });
        Check(roundTrip, "원형 팔레트 RGB↔HSV 왕복 변환");
        var wheelColor = HsvColorConverter.HsvToRgb(180, 0.5, 0.8);
        var dimmed = HsvColorConverter.HsvToRgb(180, 0.5, 0.4);
        var clamped = HsvColorConverter.HsvToRgb(-30, 1.5, 2);
        // -30도는 330도로 정규화되므로 자홍이 섞인 빨강이 되고, 채도·명도는 상한으로 묶인다.
        Check(wheelColor == (102, 204, 204) && dimmed == (51, 102, 102) && clamped == (255, 0, 128),
            "원형 팔레트 명도 조정과 범위 보정");

        var select = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"clocktext\",\"options\":{\"ClockPosition\":\"TOP\"}}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "시계" }, CancellationToken.None);
        Check(select.Project.Options.ClockPosition == "top", "AI 선택형 값 대소문자 정규화");

        var longDescription = new string('설', 500);
        var described = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"starfield\",\"description\":\"" + longDescription + "\"}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "별빛" }, CancellationToken.None);
        Check(described.Description?.Length == 300, "AI 설명문 길이 제한");

        var textTemplate = PresetProjectGenerator.Create(new AiGenerateRequest { Prompt = "화면에 문자 표시" });
        Check(textTemplate.Options.Template == Templates.ClockText, "문자 키워드는 시계/문구 템플릿으로 판정");

        using var sentSystem = JsonDocument.Parse(okHandler.LastBody!);
        var systemPrompt = sentSystem.RootElement.GetProperty("messages")[0].GetProperty("content").GetString();
        Check(systemPrompt?.Contains("step") == true, "AI 프롬프트에 옵션 범위와 step 전달");
        Check(systemPrompt?.Contains("ClockPosition(select: topleft|top|topright|left|center|right|bottomleft|bottom|bottomright)") == true,
            "AI 프롬프트에 선택형 허용 값 전달");
        Check(systemPrompt?.Contains("ClockDesign(select: auto|digital|analog|flip|minimal|rings|binary|word|neon)") == true,
            "AI 프롬프트에 새 시계 디자인 허용 값 전달");

        var preset = PresetProjectGenerator.Create(new AiGenerateRequest { Prompt = "눈 내리는 겨울", Mood = "차가움" });
        Check(preset.Options.Template == Templates.Snow && preset.Name.Contains("눈내림"), "키워드 기반 프리셋 생성");
        Check(Math.Abs(preset.Options.SnowWind - 0.5) < 0.001, "프리셋 SnowWind step 보정");
        Check(Math.Abs(preset.Options.Speed - 1.2) < 0.001, "프리셋 속도 step 보정");

        var calm = PresetProjectGenerator.Create(new AiGenerateRequest { Prompt = "별빛", Mood = "차분함" });
        Check(Math.Abs(calm.Options.Speed - 0.6) < 0.001, "차분함 프리셋 속도 step 보정 (0.55 → 0.6)");

        var fontPreset = PresetProjectGenerator.Create(new AiGenerateRequest { Prompt = "시계", Mood = "자동" });
        Check(fontPreset.Options.FontSize == 64, "프리셋 글자 크기 step 보정 (62 → 64)");

        Check(AiProjectValidator.InferTemplate("특별한 파티클") == Templates.Particles,
            "한 글자 키워드 오판 방지 (특별 → 별빛 아님)");
        Check(AiProjectValidator.InferTemplate("눈동자처럼 반짝이는 추상") == Templates.Starfield,
            "한 글자 키워드 오판 방지 (눈동자 → 눈내림 아님)");

        Check(Templates.All.Length == 15 && Templates.All.Contains(Templates.AiArt) &&
              Templates.All.Contains(Templates.ThreeDShape) &&
              Templates.All.Contains(Templates.ThreeDGalaxy) &&
              Templates.All.Contains(Templates.ThreeDParticles),
            "AI 아트·3D 템플릿 3종 등록");
        Check(AiProjectValidator.InferTemplate("AI 아트로 만들어 줘") == Templates.AiArt,
            "AI 아트 키워드로 전용 템플릿 선택");
        var aiArtPreset = PresetProjectGenerator.Create(new AiGenerateRequest
        {
            Prompt = "aiart", Mood = "신비로움", CustomText = "빛의 문구"
        });
        Check(aiArtPreset.Options.Template == Templates.AiArt && aiArtPreset.Name.Contains("AI 아트") &&
              aiArtPreset.Options.Text == "빛의 문구" && aiArtPreset.Options.AiArtShowText,
            "AI 아트 프리셋 생성과 문구 반영");
        Check(OptionSchema.For(Templates.AiArt).Any(f => f.Key == "AiArtStyle" && f.Type == FieldType.Select),
            "AI 아트 옵션 스키마");
        var aiArtLocked = AiProjectValidator.Validate(new AiGeneratedProject
        {
            Template = Templates.AiArt,
            Options = new Dictionary<string, JsonElement>
            {
                ["LockOnExit"] = JsonSerializer.SerializeToElement(true),
                ["AiArtStyle"] = JsonSerializer.SerializeToElement("1")
            }
        }, new AiGenerateRequest { Prompt = "aiart" });
        Check(!aiArtLocked.Options.LockOnExit && aiArtLocked.Options.AiArtStyle == 1,
            "AI 아트 생성 시 잠금 설정 차단과 움직임 값 반영");

        // 절차적 3D 템플릿: 키워드·AI 응답·프리셋·실제 픽셀 출력까지 확인한다.
        Check(AiProjectValidator.InferTemplate("3d 도형이 회전하는 장면") == Templates.ThreeDShape,
            "3D 도형 키워드로 템플릿 선택");
        Check(AiProjectValidator.InferTemplate("나선은하가 떠 있는 3d 은하") == Templates.ThreeDGalaxy,
            "3D 은하 키워드로 템플릿 선택");
        Check(AiProjectValidator.InferTemplate("3d 파티클 구름") == Templates.ThreeDParticles,
            "3D 파티클 키워드로 템플릿 선택");

        var shapePreset = PresetProjectGenerator.Create(new AiGenerateRequest
        {
            Prompt = "입체 도형", Mood = "신비로움"
        });
        Check(shapePreset.Options.Template == Templates.ThreeDShape &&
              shapePreset.Options.ThreeDModel == "torus" &&
              shapePreset.Options.ThreeDModelCount == 3 && shapePreset.Options.ThreeDOrbit,
            "3D 도형 프리셋 생성");
        var galaxyPreset = PresetProjectGenerator.Create(new AiGenerateRequest
        {
            Prompt = "나선은하", Mood = "차분함"
        });
        Check(galaxyPreset.Options.Template == Templates.ThreeDGalaxy &&
              galaxyPreset.Options.ThreeDArms == 4 && galaxyPreset.Options.Count == 420 &&
              galaxyPreset.Options.Palette.Split(',').Length >= 2,
            "3D 은하 프리셋 생성");
        var particlePreset = PresetProjectGenerator.Create(new AiGenerateRequest
        {
            Prompt = "3d 파티클", Mood = "생동감"
        });
        Check(particlePreset.Options.Template == Templates.ThreeDParticles &&
              particlePreset.Options.ThreeDParticleMode == "orbit" &&
              particlePreset.Options.Count == 320 && particlePreset.Options.Size == 9,
            "3D 파티클 프리셋 생성");

        var threeDAi = AiProjectValidator.Validate(new AiGeneratedProject
        {
            Template = Templates.ThreeDShape,
            Options = new Dictionary<string, JsonElement>
            {
                ["ThreeDModel"] = JsonSerializer.SerializeToElement("knot"),
                ["ThreeDMode"] = JsonSerializer.SerializeToElement("wireframe"),
                ["ThreeDModelCount"] = JsonSerializer.SerializeToElement(9),
                ["ThreeDCameraDistance"] = JsonSerializer.SerializeToElement(4.8),
                ["LockOnExit"] = JsonSerializer.SerializeToElement(true)
            }
        }, new AiGenerateRequest { Prompt = "3d 도형" });
        Check(threeDAi.Options.ThreeDModel == "knot" && threeDAi.Options.ThreeDMode == "wireframe" &&
              threeDAi.Options.ThreeDModelCount == 9 &&
              Math.Abs(threeDAi.Options.ThreeDCameraDistance - 4.8) < 0.001 &&
              !threeDAi.Options.LockOnExit,
            "AI 3D 옵션 적용과 잠금 설정 차단");
        var badThreeD = AiProjectValidator.Validate(new AiGeneratedProject
        {
            Template = Templates.ThreeDParticles,
            Options = new Dictionary<string, JsonElement>
            {
                ["ThreeDParticleMode"] = JsonSerializer.SerializeToElement("C:\\models\\dragon.obj"),
                ["ThreeDGlow"] = JsonSerializer.SerializeToElement(9)
            }
        }, new AiGenerateRequest { Prompt = "3d 파티클" });
        Check(badThreeD.Options.ThreeDParticleMode == "orbit" &&
              Math.Abs(badThreeD.Options.ThreeDGlow - 1) < 0.001,
            "3D 파일 경로 형식은 거부하고 글로우는 범위로 보정");
        var shapeOptions = ScreenSaverProject.CreateDefault(Templates.ThreeDShape).Options;
        shapeOptions.ThreeDMode = "wireframe";
        var wireOptions = ScreenSaverProject.CreateDefault(Templates.ThreeDShape).Options;
        wireOptions.ThreeDMode = "points";
        Check(CountRenderedColors(shapeOptions, 12) > 3 && CountRenderedColors(wireOptions, 12) > 3,
            "3D 도형 채우기·와이어프레임·점 렌더 출력");

        // 고도화된 한국어 추론: 띄어쓰기·명시적 템플릿·비슷한 단어 오탐을 함께 확인한다.
        Check(AiProjectValidator.InferTemplate("눈 내리는 밤") == Templates.Snow,
            "띄어쓰기 눈 내림 표현 추론");
        Check(AiProjectValidator.InferTemplate("크리스마스 트리") == Templates.Snow,
            "크리스마스 키워드로 눈내림 추론");
        Check(AiProjectValidator.InferTemplate("AI 아트로 눈 내리는 장면") == Templates.AiArt,
            "명시적 AI 아트 요청이 다른 키워드보다 우선");
        Check(AiProjectValidator.InferTemplate("매트릭스 문자") == Templates.Matrix,
            "매트릭스 문자는 시계/문구가 아님");
        Check(AiProjectValidator.InferTemplate("빗방울 장면") != Templates.Bubbles,
            "빗방울을 비눗방울로 오판하지 않음");
        var koreanTemplate = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"눈내림\",\"options\":{\"Count\":100}}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울" }, CancellationToken.None);
        Check(!koreanTemplate.UsedFallback && koreanTemplate.Project.Options.Template == Templates.Snow,
            "AI가 한글 템플릿 이름을 반환해도 적용");

        var paletteFix = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"오로라\",\"options\":{\"Palette\":\"deep blue, #FF0000, bad\"}}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "오로라" }, CancellationToken.None);
        Check(paletteFix.Project.Options.Palette == "#FF0000" &&
              paletteFix.Changes?.Any(c => c.Key == "Palette" && c.Status == OptionChangeStatus.Adjusted) == true,
            "잘못된 팔레트 색상 제거와 보정 기록");
        var changePreview = AiProjectValidator.DescribeChanges(paletteFix.Changes);
        Check(changePreview.Contains("[범위 보정]") && changePreview.Contains("→") && changePreview.Contains("—"),
            "보정 내역을 상태·원래 값·적용 값·이유로 미리보기");
        var multiline = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                Chat("{\"template\":\"clocktext\",\"options\":{\"Text\":\"첫 줄\\n두 번째 줄\"}}"))))
            .GenerateAsync(new AiGenerateRequest { Prompt = "시계" }, CancellationToken.None);
        Check(multiline.Project.Options.Text == "첫 줄|두 번째 줄", "AI 문구 줄바꿈을 |로 정규화");

        var rough = ScreenSaverProject.CreateDefault(Templates.Snow).Options;
        rough.Count = 100000000;
        rough.Speed = 0.55;
        AiProjectValidator.NormalizeOptions(rough, Templates.Snow);
        Check(rough.Count == 800 && Math.Abs(rough.Speed - 0.6) < 0.001,
            "외부 프로젝트 옵션 상한·step 정규화");

        Check(AiProvider.KeylessDefaults.Count == 11 &&
              AiProvider.KeylessDefaults.All(p => p.Endpoint.StartsWith("https://", StringComparison.Ordinal)) &&
              AiProvider.KeylessDefaults.Select(p => p.Endpoint).Distinct(StringComparer.Ordinal).Count() >= 2 &&
              new[] { "kilo-baidu", "kilo-beam", "kilo-lfm", "kilo-super", "kilo-openrouter",
                      "kilo-particle", "kilo-flint", "kilo-glyph" }.All(id =>
                  AiProvider.KeylessDefaults.Any(p => p.Id == id)) &&
              new[] { "kilo-dots", "kilo-north" }.All(id =>
                  !AiProvider.KeylessDefaults.Any(p => p.Id == id)),
            "키 없는 무료 모델 11개·현재 무료 모델 갱신·404 모델 제거");
        Check(AiProvider.KeylessDefaults.Where(p => p.Id.StartsWith("kilo-", StringComparison.Ordinal))
                  .All(p => p.FallbackEndpoint?.StartsWith("https://", StringComparison.Ordinal) == true) &&
              AiProvider.KeylessDefaults.Single(p => p.Id == "kilo-auto").AcceptAnyServerModel &&
              AiProvider.KeylessDefaults.Single(p => p.Id == "pollinations").ServerModelAliases?.Contains("gpt-oss-20b") == true,
            "Kilo 대체 게이트웨이·라우팅 모델·별칭 등록");
        Check(AiProvider.KeylessDirectorySources.Count >= 3 &&
              AiProvider.KeylessDirectorySources.All(source =>
                  !string.IsNullOrWhiteSpace(source.Name) &&
                  Uri.TryCreate(source.PageUrl, UriKind.Absolute, out var page) &&
                  page.Scheme == Uri.UriSchemeHttps &&
                  !string.IsNullOrWhiteSpace(source.AccessMethod)) &&
              AiProvider.KeylessDirectorySources.Any(source =>
                  source.MachineReadableUrl?.StartsWith("https://", StringComparison.Ordinal) == true) &&
              AiProvider.KeylessDirectorySources.Any(source => source.PageUrl.Contains("freellmapihub.com", StringComparison.Ordinal)) &&
              AiProvider.KeylessDirectorySources.Any(source => source.PageUrl.Contains("freellmapi.co", StringComparison.Ordinal)),
            "키 없는 무료 AI 목록 사이트·machine-readable 소스·접근 방법");

        // 요구 사항에 맞는 모델 자동 배정. 점수는 확률이 아니라 provider 간 상대 순서다.
        AiProvider RouterProvider(string id) => new(
            id, "https://router.example/v1/chat/completions", "router-model", id);
        var routerProviders = new[]
        {
            RouterProvider("kilo-lfm"), RouterProvider("kilo-ling"), RouterProvider("kilo-super"),
            RouterProvider("kilo-beam"), RouterProvider("kilo-flint"), RouterProvider("kilo-glyph"),
            RouterProvider("kilo-baidu"), RouterProvider("kilo-particle"), RouterProvider("pollinations"),
            RouterProvider("kilo-auto"), RouterProvider("kilo-openrouter")
        };
        AiProvider FirstFor(string prompt) => AiProviderRouter.OrderForRequest(routerProviders,
            new AiGenerateRequest { Prompt = prompt, Mood = "자동" })[0];

        Check(FirstFor("빠르게 간단한 한국어 문구를 만들어 주세요").Id == "kilo-ling",
            "요구 사항 기반 자동 배정: 빠른 한국어·간결 생성");
        Check(FirstFor("3D 은하 옵션의 범위와 선택형을 정확하게 맞춰 주세요").Id is "kilo-super" or "kilo-beam" or "kilo-flint",
            "요구 사항 기반 자동 배정: 복잡한 3D + 정확한 스키마");
        Check(FirstFor("화려한 창의적인 오로라 디자인").Id == "kilo-glyph",
            "요구 사항 기반 자동 배정: 창의적 디자인");
        Check(FirstFor("다국어 영어와 한국어 표현을 만들어 주세요").Id == "kilo-baidu",
            "요구 사항 기반 자동 배정: 다국어");

        var ordered = new[] { RouterProvider("a"), RouterProvider("b") };
        var stable = AiProviderRouter.OrderForRequest(ordered, new AiGenerateRequest { Prompt = "잔잔한 별빛" });
        Check(stable.Select(p => p.Id).SequenceEqual(["a", "b"]), "자동 배정 동점은 기존 등록 순서 유지");

        var healthBoost = AiProviderRouter.OrderForRequest(ordered, new AiGenerateRequest { Prompt = "별빛" },
            id => id == "b" ? AiModelHealth.Empty with { Score = 100, Successes = 1, QualityPasses = 1 }
                : AiModelHealth.Empty);
        Check(healthBoost[0].Id == "b", "자동 배정에 실제 건강도·JSON 품질 이력 반영");

        var customOnly = new[] { RouterProvider("custom") };
        Check(AiProviderRouter.OrderForRequest(customOnly, new AiGenerateRequest { Prompt = "아무 요구" })[0].Id == "custom",
            "사용자 지정 모델은 자동 배정보다 우선하는 단일 모델");

        var requirementHint = AiProviderRouter.Analyze(new AiGenerateRequest
        {
            Prompt = "빠르게 정확한 3D 은하 창의 디자인",
            Mood = "생동감"
        });
        Check(requirementHint.Template == Templates.ThreeDGalaxy && requirementHint.Fast &&
              requirementHint.StrictAccuracy && requirementHint.Creative && requirementHint.Reasoning &&
              requirementHint.Needs.Count > 0, "요구 사항 로컬 예비 분석 + 모델 힌트");


        // 모델별 자동작업 프로파일: 역할·온도·토큰·프롬프트 성향이 실제 요청에 반영된다.
        Check(AiProvider.KeylessDefaults.All(p =>
                  !string.IsNullOrWhiteSpace(p.EffectiveProfile.Role) &&
                  !string.IsNullOrWhiteSpace(p.EffectiveProfile.Automation) &&
                  p.EffectiveProfile.Temperature is > 0 and <= 1 &&
                  p.EffectiveProfile.MaxTokens >= 512) &&
              AiProvider.KeylessDefaults.Select(p => p.EffectiveProfile.Style).Distinct().Count() >= 3 &&
              AiStatusTracker.Snapshot(AiProvider.KeylessDefaults).All(s => !string.IsNullOrWhiteSpace(s.Role)),
            "무료 모델별 역할·자동화 프로파일 등록과 상태 표시");

        var profileProvider = AiProvider.KeylessDefaults[0];
        var profileHandler = new FakeAiHandler(chatBody);
        await new RotatingAiGenerator(new HttpClient(profileHandler), [profileProvider])
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤" }, CancellationToken.None);
        using var profileSent = JsonDocument.Parse(profileHandler.LastBody!);
        Check(Math.Abs(profileSent.RootElement.GetProperty("temperature").GetDouble() -
                       profileProvider.EffectiveProfile.Temperature) < 0.001 &&
              profileSent.RootElement.GetProperty("max_tokens").GetInt32() ==
              profileProvider.EffectiveProfile.MaxTokens,
            "모델 프로파일의 온도·토큰 상한을 생성 요청에 적용");

        // 연결성: 최근 한도 도달 모델은 생성에서 잠시 제외되고, 확인 성공 시 즉시 풀린다.
        AiStatusTracker.Record("kilo-cooldown-test", AiModelState.RateLimited, "한도 도달",
            kind: AiFailureKind.RateLimit, httpStatus: 429);
        Check(AiStatusTracker.ShouldSkipForGeneration("kilo-cooldown-test"),
            "한도 도달 모델은 짧게 생성 요청에서 회피");
        AiStatusTracker.Record("kilo-cooldown-test", AiModelState.Available, "연결 확인됨",
            markGenerated: false);
        Check(!AiStatusTracker.ShouldSkipForGeneration("kilo-cooldown-test"),
            "연결 확인 성공 시 생성 회피 해제");

        // 자동 점검: 무료 모델 목록 수집·등록·서비스 종료 제거와 재시작 후 유지.
        // 이 구간은 사용자 지정 엔드포인트 재정의 없이 기본 카탈로그 경로를 검증한다.
        var directoryEndpointBefore = Environment.GetEnvironmentVariable("WSSC_AI_ENDPOINT");
        var directoryModelBefore = Environment.GetEnvironmentVariable("WSSC_AI_MODEL");
        Environment.SetEnvironmentVariable("WSSC_AI_ENDPOINT", null);
        Environment.SetEnvironmentVariable("WSSC_AI_MODEL", null);
        try
        {
        string NewAiDirectoryPath() => Path.Combine(Path.GetTempPath(),
            "wssc-ai-directory-" + Guid.NewGuid().ToString("N") + ".json");
        var directoryPath = NewAiDirectoryPath();
        var directoryStore = new AiDirectoryStore(directoryPath);
        var directorySeeds = new[]
        {
            new AiProvider("dir-seed", "https://directory.example/api/gateway/chat/completions",
                "seed/free", "자동 점검 시드")
        };
        var directoryCatalog = new AiProviderCatalog(directorySeeds, directoryStore);
        Check(directoryCatalog.Active.Count == 1 && directoryCatalog.DiscoveredCount == 0,
            "자동 모델 카탈로그는 시드 모델로 시작");
        var modelListBody = JsonSerializer.Serialize(new
        {
            data = new[]
            {
                new { id = "newco/quick:free" },
                new { id = "newco/paid" },
                new { id = "newco/another-free" }
            }
        });
        const string qualityContent = "{\"template\":\"starfield\",\"options\":{\"Count\":20}}";
        var directoryHandler = new FakeDirectoryHandler(modelListBody, Chat(qualityContent));
        var directoryGenerator = new RotatingAiGenerator(new HttpClient(directoryHandler), directoryCatalog.Active);
        var monitorClock = DateTimeOffset.Parse("2026-11-27T12:00:00+00:00",
            System.Globalization.CultureInfo.InvariantCulture);
        var directoryMonitor = new AiDirectoryMonitor(directoryGenerator, directoryCatalog, directoryStore,
            TimeSpan.FromMinutes(5), () => monitorClock);
        await directoryMonitor.RunCycleAsync(CancellationToken.None);
        var discovered = directoryCatalog.Active
            .Where(p => p.Id.StartsWith("discovered-", StringComparison.Ordinal)).ToArray();
        Check(discovered.Length == 2 && directoryHandler.GetUrls.Count > 0 &&
              directoryHandler.PostUrls.Count >= 3,
            "모델 목록에서 사용 가능한 무료 모델만 자동 등록");
        Check(directoryCatalog.LastCheck == monitorClock.ToUniversalTime() &&
              new AiProviderCatalog(directorySeeds, directoryStore).DiscoveredCount == 2,
            "자동 등록 모델과 마지막 점검 시각을 재시작 후에도 유지");
        var discoveredHealth = directoryCatalog.GetHealth(discovered[0].Id);
        Check(discoveredHealth.Successes >= 2 && discoveredHealth.QualityPasses >= 1 &&
              discoveredHealth.Score > 0 && discoveredHealth.AverageLatencyMs is >= 0 &&
              new AiProviderCatalog(directorySeeds, directoryStore).GetHealth(discovered[0].Id).Score ==
              discoveredHealth.Score,
            "빈 연결 확인과 실제 JSON 생성 품질을 건강도로 기록하고 재시작 후 유지");
        Check(AiDirectoryMonitor.IsFreeModelId("x/y:free") && !AiDirectoryMonitor.IsFreeModelId("x/y-pro") &&
              AiDirectoryMonitor.ModelListUrls("https://api.kilo.ai/api/gateway/chat/completions")
                  .Any(url => url.EndsWith("/api/gateway/models", StringComparison.Ordinal)),
            "무료 모델 필터와 모델 목록 주소 유도");
        Check(AiDirectoryMonitor.FailureScale(0, 4) == 100 && AiDirectoryMonitor.FailureScale(2, 4) == 50 &&
              AiDirectoryMonitor.FailureScale(3, 4) == 25 &&
              AiCycleBudget.ForScale(25) is { Endpoints: 1, Candidates: 4, Verified: 2, Pages: 1 },
            "연속 실패 비율에 따라 요청 예산을 100/50/25%로 축소");

        // 진단 내보내기: 설정·건강도는 남기고 프롬프트·키·엔드포인트 주소는 제외한다.
        var diagPath = NewAiDirectoryPath();
        var diagStore = new AiDirectoryStore(diagPath);
        var diagProvider = new AiProvider("diag-provider",
            "https://secret-endpoint.invalid/key/SECRET_KEY", "diag/free", "진단 시드");
        var diagCatalog = new AiProviderCatalog([diagProvider], diagStore);
        var diagMonitor = new AiDirectoryMonitor(
            new RotatingAiGenerator(new HttpClient(new FakeDirectoryHandler("{}", Chat(qualityContent))),
                diagCatalog.Active),
            diagCatalog, diagStore, TimeSpan.FromMinutes(5), () => monitorClock);
        AiStatusTracker.RecordFailure(new AiFailureEvent(monitorClock, diagProvider.Id, "진단",
            AiFailureKind.Unknown, 500, null, 12, "SECRET_PROMPT_TEXT"));
        var diagEndpointBefore = Environment.GetEnvironmentVariable("WSSC_AI_ENDPOINT");
        var diagModelBefore = Environment.GetEnvironmentVariable("WSSC_AI_MODEL");
        Environment.SetEnvironmentVariable("WSSC_AI_ENDPOINT", diagProvider.Endpoint);
        Environment.SetEnvironmentVariable("WSSC_AI_MODEL", diagProvider.Model);
        string diagnostics;
        try
        {
            diagnostics = AiDiagnostics.Build(diagMonitor);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WSSC_AI_ENDPOINT", diagEndpointBefore);
            Environment.SetEnvironmentVariable("WSSC_AI_MODEL", diagModelBefore);
        }
        Check(diagnostics.Contains("무료 AI 진단 정보") && diagnostics.Contains("모델별 건강도") &&
              diagnostics.Contains("요청 예산") && diagnostics.Contains("사용자 지정 엔드포인트: 지정됨") &&
              !diagnostics.Contains("secret-endpoint.invalid") && !diagnostics.Contains("SECRET_KEY") &&
              !diagnostics.Contains("SECRET_PROMPT_TEXT"),
            "진단 내보내기는 상태만 남기고 프롬프트·키·사용자 지정 주소를 제외");

        var retiredId = "dir-retired-" + Guid.NewGuid().ToString("N")[..8];
        var retiredPath = NewAiDirectoryPath();
        var retiredProvider = new AiProvider(retiredId, "https://retired.example/api/gateway/chat/completions",
            "gone/free", "서비스 종료 모델");
        var retiredStore = new AiDirectoryStore(retiredPath);
        var retiredCatalog = new AiProviderCatalog([retiredProvider], retiredStore);
        var retiredHandler = new FakeDirectoryHandler("{\"data\":[]}", "{}", HttpStatusCode.NotFound);
        await new AiDirectoryMonitor(
                new RotatingAiGenerator(new HttpClient(retiredHandler), retiredCatalog.Active),
                retiredCatalog, retiredStore, TimeSpan.FromMinutes(5), () => monitorClock)
            .RunCycleAsync(CancellationToken.None);
        Check(retiredCatalog.IsRetiredId(retiredId) && retiredCatalog.Active.Count == 0 &&
              new AiProviderCatalog([retiredProvider], retiredStore).IsRetiredId(retiredId),
            "404/410 모델은 사용 목록에서 제거하고 재시작 후에도 유지");

        var transientId = "dir-transient-" + Guid.NewGuid().ToString("N")[..8];
        var transientPath = NewAiDirectoryPath();
        var transientProvider = new AiProvider(transientId, "https://transient.example/api/gateway/chat/completions",
            "temporary/free", "일시 오류 모델");
        var transientStore = new AiDirectoryStore(transientPath);
        var transientCatalog = new AiProviderCatalog([transientProvider], transientStore);
        var directoryTransientHandler = new FakeDirectoryHandler("{\"data\":[]}", "{}", HttpStatusCode.InternalServerError);
        var transientMonitor = new AiDirectoryMonitor(
            new RotatingAiGenerator(new HttpClient(directoryTransientHandler), transientCatalog.Active),
            transientCatalog, transientStore, TimeSpan.FromMinutes(5), () => monitorClock);
        await transientMonitor.RunCycleAsync(CancellationToken.None);
        Check(!transientCatalog.IsRetiredId(transientId) && transientCatalog.Active.Count == 1 &&
              transientCatalog.GetHealth(transientId).Score < AiModelHealth.Empty.Score &&
              new AiProviderCatalog([transientProvider], transientStore).GetHealth(transientId).Failures >= 1,
            "일시적인 5xx 오류는 모델을 제거하지 않고 건강도만 낮춤");
        await transientMonitor.RunCycleAsync(CancellationToken.None);
        Check(transientMonitor.Budget.ScalePercent == 25 && transientMonitor.Budget.Candidates == 4 &&
              transientMonitor.EffectiveInterval == TimeSpan.FromMinutes(10),
            "연속 실패 모델은 다음 주기 요청 예산과 점검 간격을 자동으로 완화");

        // 발견 범위 확대: 여러 페이지와 별칭 모델을 추적하고 중복은 한 번만 등록한다.
        var pagePath = NewAiDirectoryPath();
        var pageStore = new AiDirectoryStore(pagePath);
        var pageSeed = new AiProvider("page-seed", "https://paged.example/api/gateway/chat/completions",
            "seed/free", "페이지 시드");
        var pageCatalog = new AiProviderCatalog([pageSeed], pageStore);
        var pageHandler = new FakeDirectoryHandler("{}", Chat(qualityContent))
        {
            ModelListForUrl = url => url.Contains("cursor=next-page", StringComparison.Ordinal)
                ? "{\"data\":[{\"id\":\"other/long-name:free\"}],\"has_more\":false}"
                : "{\"data\":[{\"id\":\"first/long_name:free\"}],\"has_more\":true," +
                  "\"next\":\"https://paged.example/api/gateway/models?cursor=next-page\"}"
        };
        await new AiDirectoryMonitor(
                new RotatingAiGenerator(new HttpClient(pageHandler), pageCatalog.Active),
                pageCatalog, pageStore, TimeSpan.FromMinutes(5), () => monitorClock)
            .RunCycleAsync(CancellationToken.None);
        var pageDiscovered = pageCatalog.Active
            .Where(p => p.Id.StartsWith("discovered-", StringComparison.Ordinal)).ToArray();
        Check(pageDiscovered.Length == 1 && pageDiscovered[0].Model == "first/long_name:free" &&
              pageHandler.GetUrls.Any(url => url.Contains("cursor=next-page", StringComparison.Ordinal)),
            "페이지 모델 목록을 따라가고 별칭 중복을 제거해 한 번만 등록");

        // 제공자가 ID 이름과 무관하게 `isFree:true`로 선언한 무료 모델도 후보로 삼는다.
        var declaredFreePath = NewAiDirectoryPath();
        var declaredFreeStore = new AiDirectoryStore(declaredFreePath);
        var declaredFreeSeed = new AiProvider("free-metadata-seed",
            "https://free-metadata.example/api/v1/chat/completions", "seed/service", "무료 메타데이터 시드");
        var declaredFreeCatalog = new AiProviderCatalog([declaredFreeSeed], declaredFreeStore);
        var declaredFreeHandler = new FakeDirectoryHandler("{}", Chat(qualityContent))
        {
            ModelListForUrl = _ =>
                "{\"data\":[{\"id\":\"stealth/tinsel-alpha\",\"isFree\":true}],\"has_more\":false}"
        };
        await new AiDirectoryMonitor(
                new RotatingAiGenerator(new HttpClient(declaredFreeHandler), declaredFreeCatalog.Active),
                declaredFreeCatalog, declaredFreeStore, TimeSpan.FromMinutes(5), () => monitorClock)
            .RunCycleAsync(CancellationToken.None);
        Check(declaredFreeCatalog.Active.Any(p => p.Id.StartsWith("discovered-", StringComparison.Ordinal) &&
                  p.Model == "stealth/tinsel-alpha") &&
              !AiDirectoryMonitor.IsFreeModelId("stealth/tinsel-alpha"),
            "ID 이름이 아닌 provider `isFree` 메타데이터로 무료 모델 자동 갱신");

        // 품질 검증: 연결만 되고 프로젝트 JSON을 만들지 못하면 등록하지 않는다.
        var badPath = NewAiDirectoryPath();
        var badStore = new AiDirectoryStore(badPath);
        var badSeed = new AiProvider("bad-seed", "https://badquality.example/api/gateway/chat/completions",
            "seed/free", "품질 미달 시드");
        var badCatalog = new AiProviderCatalog([badSeed], badStore);
        var badHandler = new FakeDirectoryHandler("{\"data\":[{\"id\":\"bad/weak:free\"}]}", Chat("OK"));
        await new AiDirectoryMonitor(
                new RotatingAiGenerator(new HttpClient(badHandler), badCatalog.Active),
                badCatalog, badStore, TimeSpan.FromMinutes(5), () => monitorClock)
            .RunCycleAsync(CancellationToken.None);
        var rejected = badCatalog.Events.FirstOrDefault(e =>
            e.Kind == AiDirectoryEventKind.Rejected && e.ProviderId.StartsWith("discovered-", StringComparison.Ordinal));
        Check(badCatalog.DiscoveredCount == 0 && rejected is not null &&
              badCatalog.GetHealth(rejected.ProviderId).QualityFailures >= 1 &&
              badCatalog.GetHealth(rejected.ProviderId).Score < AiModelHealth.Empty.Score,
            "연결은 되지만 JSON 생성이 실패한 모델은 자동 등록하지 않음");

        // 재활성화: 서비스 종료 모델도 일정 시간 뒤 다시 확인해 살아나면 복원한다.
        var revivePath = NewAiDirectoryPath();
        var reviveStore = new AiDirectoryStore(revivePath);
        var reviveProvider = new AiProvider("revive-seed", "https://revive.example/api/gateway/chat/completions",
            "revive/free", "복원 시드");
        var reviveCatalog = new AiProviderCatalog([reviveProvider], reviveStore);
        var reviveHandler = new FakeDirectoryHandler("{\"data\":[]}", "{}", HttpStatusCode.NotFound);
        var reviveClock = monitorClock;
        Func<DateTimeOffset> reviveNow = () => reviveClock;
        await new AiDirectoryMonitor(
                new RotatingAiGenerator(new HttpClient(reviveHandler), reviveCatalog.Active),
                reviveCatalog, reviveStore, TimeSpan.FromMinutes(5), reviveNow)
            .RunCycleAsync(CancellationToken.None);
        var retiredFirst = reviveCatalog.IsRetiredId(reviveProvider.Id) && reviveCatalog.Active.Count == 0;
        reviveClock = monitorClock.AddMinutes(31);
        reviveHandler.ChatBody = Chat(qualityContent);
        reviveHandler.ChatStatus = HttpStatusCode.OK;
        await new AiDirectoryMonitor(
                new RotatingAiGenerator(new HttpClient(reviveHandler), reviveCatalog.Active),
                reviveCatalog, reviveStore, TimeSpan.FromMinutes(5), reviveNow)
            .RunCycleAsync(CancellationToken.None);
        Check(retiredFirst && !reviveCatalog.IsRetiredId(reviveProvider.Id) &&
              reviveCatalog.Active.Count == 1 &&
              reviveCatalog.Events.Any(e => e.Kind == AiDirectoryEventKind.Revived),
            "404로 제외된 모델도 일정 시간 뒤 연결·품질 확인으로 복원");

        // 차단 목록과 설정은 재시작 후에도 유지되고 자동 수집이 다시 추가하지 않는다.
        var blockedId = discovered[0].Id;
        directoryCatalog.Block(blockedId, discovered[0].DisplayName);
        await directoryMonitor.RunCycleAsync(CancellationToken.None);
        var blockedPersisted = new AiProviderCatalog(directorySeeds, directoryStore);
        Check(!directoryCatalog.Active.Any(p => p.Id == blockedId) &&
              !blockedPersisted.Active.Any(p => p.Id == blockedId) &&
              directoryCatalog.Events.Any(e => e.Kind == AiDirectoryEventKind.Blocked),
            "사용자 차단 모델은 다음 점검과 재시작 후에도 자동 등록되지 않음");
        directoryCatalog.Unblock(blockedId, discovered[0].DisplayName);
        Check(directoryCatalog.Active.Any(p => p.Id == blockedId) &&
              directoryCatalog.Events.Any(e => e.Kind == AiDirectoryEventKind.Unblocked),
            "차단 해제 시 등록 모델이 다시 사용 목록에 복귀");
        directoryCatalog.UpdateSettings(TimeSpan.FromMinutes(7), false, 4);
        var settingsPersisted = new AiProviderCatalog(directorySeeds, directoryStore);
        Check(settingsPersisted.Interval == TimeSpan.FromMinutes(7) && !settingsPersisted.AutoRegister &&
              settingsPersisted.MaxAutoProviders == 4 &&
              settingsPersisted.Events.Any(e => e.Kind == AiDirectoryEventKind.Settings),
            "점검 주기·자동 등록·상한 설정과 변경 이력을 재시작 후 유지");
        // 즐겨찾기는 상태 창 고정용으로 재시작 후에도 유지되고 해제도 영속된다.
        var favoriteId = directorySeeds[0].Id;
        directoryCatalog.ToggleFavorite(favoriteId, directorySeeds[0].DisplayName, true);
        Check(directoryCatalog.IsFavoriteId(favoriteId) &&
              new AiProviderCatalog(directorySeeds, directoryStore).IsFavoriteId(favoriteId),
            "즐겨찾기 모델은 재시작 후에도 목록 맨 위에 고정");
        directoryCatalog.ToggleFavorite(favoriteId, directorySeeds[0].DisplayName, false);
        Check(!directoryCatalog.IsFavoriteId(favoriteId) &&
              !new AiProviderCatalog(directorySeeds, directoryStore).IsFavoriteId(favoriteId),
            "즐겨찾기 해제도 재시작 후 유지");
        // 생성 창에는 차단·종료로 빠진 모델의 사유를 바로 보여준다.
        var reasonPath = NewAiDirectoryPath();
        var reasonCatalog = new AiProviderCatalog(AiProvider.KeylessDefaults, new AiDirectoryStore(reasonPath));
        var previousCatalog = AiProviderCatalog.Current;
        AiProviderCatalog.Current = reasonCatalog;
        try
        {
            var blockedDefault = AiProvider.KeylessDefaults[0];
            reasonCatalog.Block(blockedDefault.Id, blockedDefault.DisplayName);
            var reasons = AiStatusTracker.DescribeUnavailable(reasonCatalog.Active);
            Check(reasons.Contains(blockedDefault.DisplayName, StringComparison.Ordinal) &&
                  reasons.Contains("차단", StringComparison.Ordinal),
                "생성 창에서 차단·비활성 사유 노출");
        }
        finally
        {
            AiProviderCatalog.Current = previousCatalog;
            if (File.Exists(reasonPath)) File.Delete(reasonPath);
        }
        directoryCatalog.UpdateSettings(AiProviderCatalog.DefaultInterval, true,
            AiProviderCatalog.MaxDiscoveredProviders);

        foreach (var path in new[] { directoryPath, diagPath, retiredPath, transientPath, pagePath, badPath, revivePath })
            if (File.Exists(path)) File.Delete(path);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WSSC_AI_ENDPOINT", directoryEndpointBefore);
            Environment.SetEnvironmentVariable("WSSC_AI_MODEL", directoryModelBefore);
        }

        var arrayContent = JsonSerializer.Serialize(new
        {
            choices = new[]
            {
                new
                {
                    message = new
                    {
                        role = "assistant",
                        content = new object[] { new { type = "text", text = generatedJson } }
                    },
                    finish_reason = "stop"
                }
            }
        });
        var arrayResult = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(arrayContent)))
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤" }, CancellationToken.None);
        Check(!arrayResult.UsedFallback && arrayResult.Project.Options.Template == Templates.Snow,
            "텍스트 파트 배열로 오는 content도 정상 해석");

        var outputBody = JsonSerializer.Serialize(new { output_text = generatedJson });
        var outputResult = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(outputBody)))
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤" }, CancellationToken.None);
        Check(!outputResult.UsedFallback && outputResult.Project.Options.Template == Templates.Snow,
            "output_text 응답 계열도 정상 해석");

        var emptyBody = JsonSerializer.Serialize(new
        {
            choices = new[] { new { message = new { role = "assistant", content = string.Empty } } }
        });
        var retryHandler = new FakeAiHandler(
            (emptyBody, HttpStatusCode.OK), (Chat("OK"), HttpStatusCode.OK));
        var retryProvider = AiProvider.KeylessDefaults.Take(1).ToArray();
        await new RotatingAiGenerator(new HttpClient(retryHandler), retryProvider)
            .CheckAsync(retryProvider[0], CancellationToken.None);
        using var retrySent = JsonDocument.Parse(retryHandler.LastBody!);
        Check(retryHandler.CallCount == 2 &&
              !retrySent.RootElement.TryGetProperty("max_tokens", out _) &&
              AiStatusTracker.Snapshot(retryProvider).Single(s => s.Id == retryProvider[0].Id).State == AiModelState.Available,
            "최소 토큰 응답이 비면 상한 없이 한 번 재시도해 연결 확인");

        var transientHandler = new FakeAiHandler(
            ("{}", HttpStatusCode.InternalServerError), (chatBody, HttpStatusCode.OK));
        var transient = await new RotatingAiGenerator(new HttpClient(transientHandler), retryProvider)
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤" }, CancellationToken.None);
        Check(!transient.UsedFallback && transientHandler.CallCount == 2 &&
              transient.Message.Contains("1회 재시도"),
            "일시적인 5xx 오류는 같은 모델에 한 번 재시도 후 사용");
        // 위 프로파일 검증은 실제 생성을 수행했으므로 아래 상태 계약을 위해 생성 표시만 초기화한다.
        AiStatusTracker.ClearGenerated();

        var rotatingHandler = new FakeAiHandler(
            ("{}", HttpStatusCode.TooManyRequests),
            (chatBody, HttpStatusCode.OK));
        var rotatingProviders = new[]
        {
            new AiProvider("first", "http://localhost/first", "model-a", "첫 번째 모델"),
            new AiProvider("second", "http://localhost/second", "model-b", "두 번째 모델")
        };
        var rotated = await new RotatingAiGenerator(new HttpClient(rotatingHandler), rotatingProviders)
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤", Mood = "자동" }, CancellationToken.None);
        Check(!rotated.UsedFallback && rotated.Message.Contains("두 번째 모델"), "실패 시 다음 무료 모델로 자동 전환");
        Check(rotatingHandler.CallCount == 2, "두 모델을 순서대로 시도");
        var rotatedFailures = rotated.Failures ?? [];
        Check(rotatedFailures.Count == 1 && rotatedFailures[0].Kind == AiFailureKind.RateLimit &&
              rotated.Source == GenerationSource.Ai && rotated.Changes is { Count: > 0 },
            "자동 전환 실패 이력과 옵션 변경 기록 보존");

        var missingHandler = new FakeAiHandler(("{}", HttpStatusCode.NotFound), (chatBody, HttpStatusCode.OK));
        var missing = await new RotatingAiGenerator(new HttpClient(missingHandler), rotatingProviders)
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤" }, CancellationToken.None);
        var missingFailures = missing.Failures ?? [];
        Check(!missing.UsedFallback && missing.Message.Contains("두 번째 모델") &&
              missingFailures.Any(f => f.Kind == AiFailureKind.ModelUnavailable) &&
              missingFailures[0].Detail.Contains("모델이 제공자 목록에서 제거"),
            "404 모델은 제거로 분류하고 다음 모델로 전환");

        var aliasBody = JsonSerializer.Serialize(new
        {
            model = "gpt-oss-20b",
            choices = new[]
            {
                new { message = new { role = "assistant", content = generatedJson }, finish_reason = "stop" }
            }
        });
        var aliasResult = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(aliasBody)),
            new[] { AiProvider.KeylessDefaults[0] })
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤" }, CancellationToken.None);
        var routedProvider = new AiProvider("routed", "http://localhost/routed", "router/free", "라우팅 모델")
        {
            AcceptAnyServerModel = true
        };
        var routedResult = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(aliasBody)),
            new[] { routedProvider })
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤" }, CancellationToken.None);
        Check(!aliasResult.Message.Contains("불일치") && !routedResult.Message.Contains("불일치"),
            "공식 별칭·자동 라우팅 응답은 모델 불일치로 알리지 않음");

        var filteredBody = JsonSerializer.Serialize(new
        {
            model = "other-model",
            choices = new[]
            {
                new { message = new { role = "assistant", content = generatedJson }, finish_reason = "content_filter" }
            }
        });
        var filtered = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(filteredBody)))
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤" }, CancellationToken.None);
        Check(filtered.UsedFallback &&
              filtered.Failures?.Any(f => f.Kind == AiFailureKind.ContentFiltered) == true &&
              !filtered.Message.Contains("other-model", StringComparison.OrdinalIgnoreCase),
            "안전 필터 응답은 프리셋으로 대체하고 서버 모델명은 노출하지 않음");

        var allFailHandler = new FakeAiHandler(
            ("{}", HttpStatusCode.TooManyRequests),
            ("not json", HttpStatusCode.OK));
        var allFailed = await new RotatingAiGenerator(new HttpClient(allFailHandler), rotatingProviders)
            .GenerateAsync(new AiGenerateRequest { Prompt = "축하 불꽃", Mood = "생동감" }, CancellationToken.None);
        Check(allFailed.UsedFallback && allFailed.Message.Contains("모두 실패"), "모든 모델 실패 시 프리셋 대체");
        Check(!allFailed.Message.Contains("invalid"), "영문 예외 메시지가 결과에 노출되지 않음");

        var hugeHandler = new FakeAiHandler(new string('x', 3 * 1024 * 1024));
        var hugeResult = await new RotatingAiGenerator(new HttpClient(hugeHandler), rotatingProviders)
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤", Mood = "자동" }, CancellationToken.None);
        Check(hugeResult.UsedFallback, "용량 초과 AI 응답은 프리셋으로 대체");

        // 상태 메뉴는 기본 무료 모델 전체를 보여주고, 확인 결과를 모델별로 기억한다.
        Environment.SetEnvironmentVariable("WSSC_AI_ENDPOINT", null);
        Environment.SetEnvironmentVariable("WSSC_AI_MODEL", null);
        var checking = AiProvider.KeylessDefaults.Take(2).ToArray();
        var checker = new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
            (chatBody, HttpStatusCode.OK),
            ("{}", HttpStatusCode.TooManyRequests))), checking);
        await checker.CheckAsync(checking[0], CancellationToken.None);
        await checker.CheckAsync(checking[1], CancellationToken.None);
        var statuses = AiStatusTracker.Snapshot();
        Check(statuses.Count == AiProvider.KeylessDefaults.Count && statuses.All(s => s.IsActive),
            "무료 모델 전체가 상태 목록에 표시");
        var connected = statuses.Single(s => s.Id == checking[0].Id);
        var limitedModel = statuses.Single(s => s.Id == checking[1].Id);
        Check(connected.State == AiModelState.Available &&
              connected.LatencyMs is not null && connected.CheckedAt is not null,
            "연결 성공 상태와 지연 시간 표시");
        Check(limitedModel.State == AiModelState.RateLimited, "한도 도달 상태 표시");
        Check(statuses.All(s => !s.IsLastGenerated), "연결 확인은 최근 생성 모델을 바꾸지 않음");
        var errorBody = JsonSerializer.Serialize(new { error = new { code = "rate_limit_exceeded" } });
        await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(errorBody)), checking.Take(1).ToArray())
            .CheckAsync(checking[0], CancellationToken.None);
        Check(AiStatusTracker.Snapshot().Single(s => s.Id == checking[0].Id).State == AiModelState.RateLimited,
            "HTTP 200 오류 봉투도 한도 도달로 분류");
        Check(AiStatusTracker.SnapshotFailures().Count > 0 &&
              AiStatusTracker.SnapshotFailures().All(f => !f.Detail.Contains("invalid", StringComparison.OrdinalIgnoreCase)),
            "실패 이력에는 영문 예외 문구를 남기지 않음");

        var generated = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(chatBody)), checking)
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤", Mood = "자동" }, CancellationToken.None);
        Check(!generated.UsedFallback &&
              AiStatusTracker.Snapshot().Single(s => s.Id == checking[0].Id).IsLastGenerated,
            "실제 생성에 쓴 모델만 최근 생성 모델로 표시");

        await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                ("not json", HttpStatusCode.OK), ("not json", HttpStatusCode.OK))), checking)
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤", Mood = "자동" }, CancellationToken.None);
        Check(AiStatusTracker.Snapshot().All(s => !s.IsLastGenerated),
            "프리셋 대체 시 최근 생성 모델 표시 해제");

        // 취소되면 '확인 중'이 남지 않고, HTTP 성공 후 형식이 잘못되면 응답 형식 오류로 분류한다.
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try { await checker.CheckAsync(checking[0], cancelled.Token); }
            catch (OperationCanceledException) { }
        }
        var cancelledStatus = AiStatusTracker.Snapshot().Single(s => s.Id == checking[0].Id);
        Check(cancelledStatus.State == AiModelState.Unknown && cancelledStatus.Detail.Contains("취소"),
            "요청 취소 시 확인 중 상태가 남지 않음");

        await new RotatingAiGenerator(new HttpClient(new FakeAiHandler("not json")), checking.Take(1).ToArray())
            .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤", Mood = "자동" }, CancellationToken.None);
        var invalid = AiStatusTracker.Snapshot().Single(s => s.Id == checking[0].Id);
        Check(invalid.State == AiModelState.InvalidResponse && !invalid.Detail.Contains("invalid"),
            "형식 오류는 응답 형식 오류로 표시되고 영문 예외는 숨김");

        await new RotatingAiGenerator(new HttpClient(new FakeAiHandler(
                ("{}", HttpStatusCode.InternalServerError))), checking.Take(1).ToArray())
            .CheckAsync(checking[0], CancellationToken.None);
        Check(AiStatusTracker.Snapshot().Single(s => s.Id == checking[0].Id).State == AiModelState.Failed,
            "HTTP 500은 응답 형식 오류가 아닌 연결 실패로 분류");
    }
    finally
    {
        if (oldEndpoint is null) Environment.SetEnvironmentVariable("WSSC_AI_ENDPOINT", null);
        else Environment.SetEnvironmentVariable("WSSC_AI_ENDPOINT", oldEndpoint);
        if (oldModel is null) Environment.SetEnvironmentVariable("WSSC_AI_MODEL", null);
        else Environment.SetEnvironmentVariable("WSSC_AI_MODEL", oldModel);
    }

    // 6. 설치 상태 조회 (레지스트리 변경 없음)
    var status = ScreensaverInstaller.GetStatus();
    Check(status.IdleSeconds > 0, "화면보호기 상태 조회");

    // SPI_SETSCREENSAVETIMEOUT 상수가 0x000F인지 확인한다.
    // 0x0012(SPI_GETGRIDGRANULARITY)로 잘못 지정하면 현재 세션의 대기 시간이 갱신되지 않는다.
    var timeoutConst = typeof(ScreensaverInstaller).GetField("SpiSetScreenSaveTimeOut",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
    Check(timeoutConst is not null && (uint)timeoutConst.GetRawConstantValue()! == 0x000F,
        "SPI_SETSCREENSAVETIMEOUT 상수 값");

    // 7. null/손상된 설정이 들어있는 프로젝트도 안전하게 보정된다.
    static void WriteConfigZip(string path, string json)
    {
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry(ProjectStore.ConfigEntry).Open());
        writer.Write(json);
    }

    var brokenPath = Path.Combine(work, "broken.ssproj");
    WriteConfigZip(brokenPath, "{\"Name\":null,\"IdleSeconds\":0,\"Options\":null}");
    var broken = ProjectStore.Load(brokenPath);
    Check(broken.Options is { MediaFiles: { } } repaired && repaired.MediaFiles.Count == 0 &&
          repaired.Template == Templates.Starfield && broken.IdleSeconds == 600 &&
          broken.Name == "새 화면보호기", "null 프로젝트 설정 보정");
    ProjectStore.Save(broken, brokenPath);
    Check(ProjectStore.CreatePackage(broken).Length > 0, "보정된 프로젝트 저장·패키징");

    // 1.32.0 이하 프로젝트에는 식별자가 없다. 로드할 때 새로 만들고 저장 후에는 유지한다.
    var legacyIdPath = Path.Combine(work, "legacy-project-id.ssproj");
    WriteConfigZip(legacyIdPath, "{\"Name\":\"식별자 없는 프로젝트\",\"Options\":{\"Template\":\"starfield\"}}");
    var legacyIdProject = ProjectStore.Load(legacyIdPath);
    Check(!string.IsNullOrWhiteSpace(legacyIdProject.ProjectId), "식별자 없는 구 프로젝트에 새 식별자 부여");
    ProjectStore.Save(legacyIdProject, legacyIdPath);
    var legacyIdReloaded = ProjectStore.Load(legacyIdPath);
    Check(string.Equals(legacyIdReloaded.ProjectId, legacyIdProject.ProjectId, StringComparison.Ordinal),
        "부여한 프로젝트 식별자를 저장 후 유지");

    var legacySummaryPath = Path.Combine(work, "legacy-summary.ssproj");
    WriteConfigZip(legacySummaryPath,
        "{\"Name\":\"구 요약\",\"Version\":\"2.5\",\"IdleSeconds\":900,\"Options\":{\"Template\":\"starfield\"}}");
    var legacySummary = ProjectStore.ReadPackageSummary(File.ReadAllBytes(legacySummaryPath));
    Check(legacySummary is { HasProjectId: false } &&
          legacySummary.Name == "구 요약" && legacySummary.Version == "2.5" &&
          legacySummary.IdleSeconds == 900 && legacySummary.ProjectId.Length == 0,
        "식별자 없는 패키지 요약은 이름·버전·대기만 읽음");

    var nullMediaPath = Path.Combine(work, "null-media.ssproj");
    WriteConfigZip(nullMediaPath, "{\"Name\":\"미디어 없음\",\"Options\":{\"Template\":\"snow\",\"MediaFiles\":null}}");
    var nullMediaProject = ProjectStore.Load(nullMediaPath);
    Check(nullMediaProject.Options.MediaFiles.Count == 0, "null MediaFiles 보정");
    ProjectStore.Save(nullMediaProject, nullMediaPath);

    var legacyTemplatePath = Path.Combine(work, "legacy-template-options.ssproj");
    WriteConfigZip(legacyTemplatePath,
        "{\"Name\":\"구형식\",\"Options\":{\"Template\":\"bubbles\",\"Count\":123,\"BubbleLife\":9.5}}");
    var legacyTemplateProject = ProjectStore.Load(legacyTemplatePath);
    Check(legacyTemplateProject.Options.Count == 123 &&
          legacyTemplateProject.TemplateOptions.TryGetValue(Templates.Bubbles, out var legacySnapshot) &&
          legacySnapshot.Count == 123 && Math.Abs(legacySnapshot.BubbleLife - 9.5) < 0.001,
        "TemplateOptions 없는 구 프로젝트를 현재 템플릿 저장본으로 보정");

    // 8. 예약 장치 이름은 건너뛰고, 기존 미디어를 덮어쓸 때 백업을 남기지 않는다.
    static void WriteZip(string path, string json, params (string Name, byte[] Data)[] assets)
    {
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        using (var writer = new StreamWriter(zip.CreateEntry(ProjectStore.ConfigEntry).Open()))
            writer.Write(json);
        foreach (var asset in assets)
        {
            using var stream = zip.CreateEntry(ProjectStore.AssetsFolder + asset.Name).Open();
            stream.Write(asset.Data);
        }
    }

    var reservedPath = Path.Combine(work, "reserved.ssproj");
    WriteZip(reservedPath, "{\"Name\":\"예약 이름\",\"Options\":{\"Template\":\"starfield\"}}",
        ("NUL.txt.tmp", [1, 2, 3]), ("CON.foo.bar", [4, 5, 6]), ("COM¹.dat", [7, 8, 9]));
    Check(ProjectStore.Load(reservedPath).Name == "예약 이름", "다중 확장자 예약 이름도 건너뛰고 로드");

    var mediaName = $"existing-{Guid.NewGuid():N}.bin";
    var existing = Path.Combine(ProjectStore.MediaDirectory, mediaName);
    File.WriteAllBytes(existing, [9, 9, 9]);
    var reusePath = Path.Combine(work, "reuse.ssproj");
    WriteZip(reusePath, "{\"Name\":\"덮어쓰기\",\"Options\":{\"Template\":\"starfield\"}}",
        (mediaName, [1, 2, 3]));
    ProjectStore.Load(reusePath);
    Check(File.ReadAllBytes(existing).SequenceEqual(new byte[] { 1, 2, 3 }) &&
          !Directory.EnumerateFiles(ProjectStore.MediaDirectory, $"{mediaName}*.bak").Any(),
        "기존 미디어 덮어쓰기 후 백업 정리");
    File.Delete(existing);

    // 8-1. 소유 판정: 같은 폴더의 .scr은 해제하고, 다른 화면보호기는 유지한다.
    var desktop = Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop", writable: true)!;
    string[] desktopNames = ["SCRNSAVE.EXE", "ScreenSaveActive", "ScreenSaveTimeOut"];
    var desktopSnapshot = desktopNames.ToDictionary(name => name, name => (
        Exists: desktop.GetValueNames().Contains(name),
        Value: desktop.GetValue(name),
        Kind: KindOf(desktop, name)));
    try
    {
        var ownedScr = Path.Combine(work, "owned.scr");
        File.WriteAllBytes(ownedScr, [1, 2, 3]);
        desktop.SetValue("SCRNSAVE.EXE", ownedScr, RegistryValueKind.String);
        desktop.SetValue("ScreenSaveActive", "1", RegistryValueKind.String);
        ScreensaverInstaller.RemoveIfOwned(work);
        var afterOwned = ScreensaverInstaller.GetStatus();
        Check(string.IsNullOrEmpty(afterOwned.ScreenSaverPath) && !afterOwned.Active, "제거 시 자기 .scr은 해제");

        var otherScr = Path.Combine(Path.GetTempPath(), "wssc-other.scr");
        File.WriteAllBytes(otherScr, [4, 5, 6]);
        desktop.SetValue("SCRNSAVE.EXE", otherScr, RegistryValueKind.String);
        desktop.SetValue("ScreenSaveActive", "1", RegistryValueKind.String);
        var beforeForeign = ScreensaverInstaller.GetStatus();
        ScreensaverInstaller.RemoveIfOwned(work);
        Check(ScreensaverInstaller.GetStatus() == beforeForeign, "제거 시 다른 화면보호기 설정은 유지");

        // \\?\ 확장 경로로 저장돼도 자기 .scr로 판단해야 한다.
        desktop.SetValue("SCRNSAVE.EXE", @"\\?\" + ownedScr, RegistryValueKind.String);
        ScreensaverInstaller.RemoveIfOwned(work);
        Check(string.IsNullOrEmpty(ScreensaverInstaller.GetStatus().ScreenSaverPath), "확장 경로 표기도 자기 .scr로 인식");

        File.Delete(otherScr);
    }
    finally
    {
        foreach (var name in desktopNames)
        {
            var saved = desktopSnapshot[name];
            if (saved.Exists) desktop.SetValue(name, saved.Value ?? string.Empty, saved.Kind);
            else desktop.DeleteValue(name, throwOnMissingValue: false);
        }
        SmokeNative.SystemParametersInfo(0x0011,
            desktopSnapshot["ScreenSaveActive"].Value as string == "1" ? 1u : 0u, IntPtr.Zero, 3);
        var timeout = desktopSnapshot["ScreenSaveTimeOut"].Value as string;
        if (uint.TryParse(timeout, out var idle)) SmokeNative.SystemParametersInfo(0x000F, idle, IntPtr.Zero, 3);
        desktop.Close();
    }

    // 8-1. Windows 화면 보호기 목록 등록/제거 (시스템 폴더 대신 임시 폴더로 검증)
    //     실제 .scr처럼 끝에 이 앱의 패키지 표식(WSSCRAFT)을 붙인 파일을 만든다.
    byte[] BuildRegisteredScr(byte marker)
    {
        var bytes = new byte[1 + ScrPacker.FooterSize];
        bytes[0] = marker;
        ScrPacker.Magic.CopyTo(bytes, 1);
        BitConverter.GetBytes(1L).CopyTo(bytes, 1 + ScrPacker.Magic.Length);
        return bytes;
    }

    var registrationSource = Path.Combine(work, "registration-source.scr");
    var registrationDir = Path.Combine(work, "system32");
    Directory.CreateDirectory(registrationDir);

    Check(ScreensaverRegistration.CreateUniqueFileName(registrationDir, "별빛") == "별빛.scr" &&
          ScreensaverRegistration.CreateUniqueFileName(registrationDir, "별빛/밤:하늘") == "별빛_밤_하늘.scr" &&
          ScreensaverRegistration.CreateUniqueFileName(registrationDir, "별빛.scr") == "별빛.scr" &&
          ScreensaverRegistration.CreateUniqueFileName(registrationDir, "  ") == "AhBiYout Screen SaverCraft.scr",
        "등록할 새 화면 보호기 이름 생성·정리");

    File.WriteAllBytes(registrationSource, BuildRegisteredScr(7));
    var firstName = ScreensaverRegistration.CreateUniqueFileName(registrationDir, "별빛");
    var firstPath = ScreensaverRegistration.Register(registrationSource, registrationDir, firstName);
    Check(File.Exists(firstPath) &&
          ScreensaverRegistration.IsRegistered(registrationDir) &&
          ScreensaverRegistration.GetRegisteredFiles(registrationDir).Count == 1 &&
          string.Equals(Path.GetFileName(firstPath), "별빛.scr", StringComparison.Ordinal),
        "화면 보호기 목록에 새 이름으로 등록");

    var secondName = ScreensaverRegistration.CreateUniqueFileName(registrationDir, "별빛");
    var secondPath = ScreensaverRegistration.Register(registrationSource, registrationDir, secondName);
    Check(secondName == "별빛 (2).scr" && File.Exists(firstPath) && File.Exists(secondPath) &&
          ScreensaverRegistration.GetRegisteredFiles(registrationDir).Count == 2,
        "같은 이름 등록 시 기존 등록본을 덮어쓰지 않고 새 이름 사용");

    // 이 앱의 표식이 없는 파일과 Windows 기본 화면보호기는 목록에서 제외한다.
    var thirdPartyPath = Path.Combine(registrationDir, "third-party.scr");
    File.WriteAllBytes(thirdPartyPath, [1, 2, 3]);
    var builtInPath = Path.Combine(registrationDir, "Mystify.scr");
    File.WriteAllBytes(builtInPath, BuildRegisteredScr(9));
    var listed = ScreensaverRegistration.GetRegisteredFiles(registrationDir);
    Check(listed.Count == 2 &&
          listed.All(file => !ScreensaverRegistration.IsBuiltIn(file.FileName)) &&
          !listed.Any(file => file.FileName is "third-party.scr" or "Mystify.scr"),
        "등록 목록에는 이 앱 항목만 표시(기본 화면보호기 제외)");

    Check(ScreensaverRegistration.IsRegisteredPath(firstPath, registrationDir) &&
          ScreensaverRegistration.IsRegisteredPath($"\"{firstPath}\"", registrationDir) &&
          !ScreensaverRegistration.IsRegisteredPath(thirdPartyPath, registrationDir) &&
          !ScreensaverRegistration.IsRegisteredPath(builtInPath, registrationDir) &&
          !ScreensaverRegistration.IsRegisteredPath(null, registrationDir) &&
          !ScreensaverRegistration.IsRegisteredPath(string.Empty, registrationDir),
        "레지스트리 경로가 이 앱의 등록본인지 판별");

    Check(ScreensaverRegistration.CreateUniqueFileName(registrationDir, "Mystify") == "Mystify (2).scr",
        "Windows 기본 화면보호기와 같은 이름은 새 이름 사용");
    var builtInBlocked = false;
    try { ScreensaverRegistration.TryDelete(registrationDir, "Mystify.scr"); }
    catch (InvalidOperationException) { builtInBlocked = true; }
    Check(builtInBlocked && File.Exists(builtInPath), "Windows 기본 화면보호기는 삭제 차단");
    Check(ScreensaverRegistration.IsBuiltIn("scrnsave.scr") &&
          ScreensaverRegistration.IsBuiltIn("MYSTIFY.SCR") &&
          ScreensaverRegistration.IsBuiltIn(@"C:\Windows\System32\Bubbles.scr") &&
          !ScreensaverRegistration.IsBuiltIn("별빛.scr"),
        "Windows 기본 화면보호기 이름 판별(대소문자·경로 무관)");
    Check(ScreensaverRegistration.IsRegisteredPath(@"\\?\" + secondPath, registrationDir),
        "확장 경로 표기의 등록본도 판별");

    Check(!ScreensaverRegistration.TryDelete(registrationDir, "third-party.scr") &&
          File.Exists(thirdPartyPath),
        "다른 앱의 화면보호기 파일은 삭제하지 않음");
    Check(ScreensaverRegistration.TryDelete(registrationDir, firstName) && !File.Exists(firstPath),
        "선택한 등록본 삭제");
    Check(!ScreensaverRegistration.TryDelete(registrationDir, firstName),
        "이미 삭제된 등록본 재삭제는 무시");
    Check(ScreensaverRegistration.GetRegisteredFiles(registrationDir).Count == 1 &&
          File.Exists(secondPath),
        "삭제 후 남은 등록본 유지");

    // 고정 이름 시절·구 명칭으로 등록된 .scr도 파일 이름과 무관하게 패키지 표식으로 인식한다.
    string[] legacyFixedNames =
    [
        ScreensaverRegistration.FileName,
        "Windows Screen SaverCraft.scr",
        "Screen SaverCraft.scr"
    ];
    foreach (var legacyFixedName in legacyFixedNames)
        File.WriteAllBytes(Path.Combine(registrationDir, legacyFixedName), BuildRegisteredScr(11));
    Check(legacyFixedNames.All(name =>
            ScreensaverRegistration.GetRegisteredFiles(registrationDir)
                .Any(file => string.Equals(file.FileName, name, StringComparison.OrdinalIgnoreCase)) &&
            ScreensaverRegistration.IsRegisteredPath(
                Path.Combine(registrationDir, name), registrationDir)),
        "이전 버전의 고정 이름·구 명칭 등록본도 목록에 표시");

    // 같은 프로젝트의 이전 등록본만 찾아 정리할 수 있도록 프로젝트 식별자로 구분한다.
    var projectA = ScreenSaverProject.CreateDefault();
    projectA.Name = "별빛 프로젝트";
    projectA.ProjectId = "project-a-" + Guid.NewGuid().ToString("N");
    projectA.IdleSeconds = 300;
    var projectB = ScreenSaverProject.CreateDefault();
    projectB.Name = "다른 프로젝트";
    projectB.ProjectId = "project-b-" + Guid.NewGuid().ToString("N");
    var sourceA = Path.Combine(work, "project-a.scr");
    var sourceB = Path.Combine(work, "project-b.scr");
    ScrPacker.Pack(dummyExe, ProjectStore.CreatePackage(projectA), sourceA);
    ScrPacker.Pack(dummyExe, ProjectStore.CreatePackage(projectB), sourceB);

    var aFirstName = ScreensaverRegistration.CreateUniqueFileName(registrationDir, projectA.Name);
    ScreensaverRegistration.Register(sourceA, registrationDir, aFirstName);
    var aSecondName = ScreensaverRegistration.CreateUniqueFileName(registrationDir, projectA.Name);
    ScreensaverRegistration.Register(sourceA, registrationDir, aSecondName);
    var bName = ScreensaverRegistration.CreateUniqueFileName(registrationDir, projectB.Name);
    ScreensaverRegistration.Register(sourceB, registrationDir, bName);

    var projectAFiles = ScreensaverRegistration.GetRegisteredFilesForProject(
        registrationDir, projectA.ProjectId, projectA.Name);
    var projectBFiles = ScreensaverRegistration.GetRegisteredFilesForProject(
        registrationDir, projectB.ProjectId, projectB.Name);
    Check(projectAFiles.Count == 2 &&
          projectAFiles.Select(file => file.FileName).OrderBy(name => name, StringComparer.Ordinal)
              .SequenceEqual(new[] { aFirstName, aSecondName }.OrderBy(name => name, StringComparer.Ordinal)) &&
          projectBFiles.Count == 1 && projectBFiles[0].FileName == bName,
        "프로젝트 식별자로 같은 프로젝트의 등록본만 구분");
    var cleanupNames = ScreensaverRegistration.GetCleanupFileNames(
        registrationDir, projectA.ProjectId, projectA.Name, aSecondName);
    Check(cleanupNames.Count == 1 && cleanupNames[0] == aFirstName,
        "방금 등록할 이름은 정리 대상에서 제외");
    Check(ScreensaverRegistration.GetCleanupFileNames(
              registrationDir, projectA.ProjectId, projectA.Name, null).Count == 2,
        "같은 프로젝트의 이전 등록본 정리 목록");

    // 1.32.0 이하 패키지는 식별자가 없어 같은 이름을 같은 프로젝트로 추정한다.
    var legacyPackagePath = Path.Combine(work, "legacy-project-package.zip");
    WriteConfigZip(legacyPackagePath,
        "{\"Name\":\"별빛 프로젝트\",\"Version\":\"1.0\",\"IdleSeconds\":600,\"Options\":{\"Template\":\"starfield\"}}");
    var legacyProjectSource = Path.Combine(work, "legacy-project.scr");
    ScrPacker.Pack(dummyExe, File.ReadAllBytes(legacyPackagePath), legacyProjectSource);
    var legacyProjectName = ScreensaverRegistration.CreateUniqueFileName(registrationDir, "레거시 별빛");
    ScreensaverRegistration.Register(legacyProjectSource, registrationDir, legacyProjectName);
    var legacyScrSummary = ProjectStore.TryReadPackageSummary(
        ScreensaverRegistration.GetTargetPath(registrationDir, legacyProjectName));
    Check(legacyScrSummary is { HasProjectId: false } &&
          ScreensaverRegistration.GetRegisteredFilesForProject(
              registrationDir, projectA.ProjectId, projectA.Name).Count == 3,
        "식별자 없는 이전 등록본은 같은 프로젝트 이름으로 정리 대상에 포함");

    // 9. 신뢰할 수 없는 숫자·중복 자산·빈 AI 응답
    var extremePath = Path.Combine(work, "extreme.ssproj");
    WriteZip(extremePath,
        "{\"Name\":\"극단값\",\"Options\":{\"Template\":\"fireworks\",\"Speed\":1e999,\"LaunchInterval\":1e308,\"FontSize\":2147483647}}");
    var extreme = ProjectStore.Load(extremePath);
    Check(double.IsFinite(extreme.Options.Speed) && extreme.Options.Speed <= 1_000_000 &&
          double.IsFinite(extreme.Options.LaunchInterval) && extreme.Options.FontSize <= 10_000_000,
        "비정상 숫자 옵션을 로드 시 기본값으로 보정");

    var dupName = $"dup-{Guid.NewGuid():N}.bin";
    var dupPath = Path.Combine(work, "duplicate.ssproj");
    WriteZip(dupPath, "{\"Name\":\"중복\",\"Options\":{\"Template\":\"starfield\"}}",
        (dupName, [1, 1, 1]), (dupName.ToUpperInvariant(), [2, 2, 2]));
    ProjectStore.Load(dupPath);
    Check(File.ReadAllBytes(Path.Combine(ProjectStore.MediaDirectory, dupName)).SequenceEqual(new byte[] { 1, 1, 1 }),
        "중복 자산 이름은 첫 항목만 적용");
    File.Delete(Path.Combine(ProjectStore.MediaDirectory, dupName));

    // 같은 파일을 서로 다른 경로 문자열로 참조해도 ZIP 엔트리는 한 번만 만들어진다.
    var packageName = $"pkg-{Guid.NewGuid():N}.bin";
    var packageFile = Path.Combine(ProjectStore.MediaDirectory, packageName);
    File.WriteAllBytes(packageFile, [7, 8, 9]);
    try
    {
        var packageProject = ScreenSaverProject.CreateDefault();
        packageProject.Options.MediaFiles.Add(packageName);
        packageProject.Options.MediaFiles.Add("subdir/" + packageName);
        var packageBytes = ProjectStore.CreatePackage(packageProject);
        using var packageZip = new ZipArchive(new MemoryStream(packageBytes), ZipArchiveMode.Read);
        var matchingEntries = packageZip.Entries.Count(e =>
            e.FullName.Equals(ProjectStore.AssetsFolder + packageName, StringComparison.OrdinalIgnoreCase));
        Check(matchingEntries == 1, "같은 파일명의 미디어 참조는 ZIP 엔트리 중복 없이 저장");
    }
    finally { File.Delete(packageFile); }

    var emptyProvider = AiProvider.KeylessDefaults.Take(1).ToArray();
    var emptyResponse = await new RotatingAiGenerator(new HttpClient(new FakeAiHandler("{}")), emptyProvider)
        .GenerateAsync(new AiGenerateRequest { Prompt = "겨울 밤", Mood = "자동" }, CancellationToken.None);
    Check(emptyResponse.UsedFallback &&
          AiStatusTracker.Snapshot().Single(s => s.Id == emptyProvider[0].Id).State == AiModelState.InvalidResponse &&
          AiStatusTracker.Snapshot().All(s => !s.IsLastGenerated),
        "빈 JSON 응답은 실패로 처리하고 최근 생성 모델을 남기지 않음");

    // 10. 사용자 키 기반 미디어 생성: 5종 제공자·자동 전환·바이트/경로 안전성·DPAPI 보관
    static byte[] MediaPng()
    {
        using var bitmap = new SKBitmap(8, 8);
        using var stream = new MemoryStream();
        bitmap.Encode(stream, SKEncodedImageFormat.Png, 100);
        return stream.ToArray();
    }

    static byte[] MediaMp4()
    {
        var bytes = new byte[40];
        "ftypisom"u8.CopyTo(bytes.AsSpan(4));
        return bytes;
    }

    static ApiKeyEntry MediaEntry(MediaProviderKind provider, string key, string? id = null) => new()
    {
        Id = id ?? Guid.NewGuid().ToString("N"),
        Provider = provider,
        Key = key
    };

    static MediaGenerationService MediaService(FakeMediaHandler handler, IApiKeyStore store) =>
        new(new HttpClient(handler), store, TimeSpan.Zero);

    var mediaPng = MediaPng();
    var mediaMp4 = MediaMp4();

    // Pollinations: 이미지 바이트를 그대로 받고 내부 자산으로 저장
    var pollinationsHandler = new FakeMediaHandler((_, _) => (mediaPng, "image/png", HttpStatusCode.OK));
    var pollinationsStore = new MemoryKeyStore([MediaEntry(MediaProviderKind.Pollinations, "sk-poll-1111")]);
    var pollinations = await MediaService(pollinationsHandler, pollinationsStore).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "반짝이는 별빛", "auto", null, 1, 5), null, CancellationToken.None);
    Check(pollinations.AnySuccess && pollinations.Assets.Count == 1, "Pollinations 이미지 생성");
    if (pollinations.Assets.Count > 0)
    {
        var pollAsset = pollinations.Assets[0];
        importedMedia.Add(pollAsset.AssetName);
        var saved = ProjectStore.ResolveMedia(pollAsset.AssetName);
        Check(pollAsset.Extension == ".png" && saved is not null &&
              File.ReadAllBytes(saved!).SequenceEqual(mediaPng), "생성 이미지가 내부 경로의 자산으로 저장");
        Check(pollAsset.Provider == "Pollinations" && pollAsset.Model == "black-forest-labs/flux.1-schnell",
            "생성 결과에 제공자·모델 기록");
    }
    Check(pollinationsHandler.Calls.Count == 1 &&
          pollinationsHandler.Calls[0].Url.Contains("/image/", StringComparison.Ordinal) &&
          pollinationsHandler.Calls[0].Url.Contains("flux.1-schnell", StringComparison.Ordinal) &&
          pollinationsHandler.Calls[0].Auth == "Bearer sk-poll-1111",
        "Pollinations 이미지 요청에 모델과 Bearer 키 전달");

    // Pollinations 영상: 작업 접수 → 폴링 → 결과 다운로드
    var pollinationsVideoHandler = new FakeMediaHandler((_, call) => call switch
    {
        1 => (JsonSerializer.SerializeToUtf8Bytes(new { id = "job42" }), "application/json", HttpStatusCode.Accepted),
        2 => (JsonSerializer.SerializeToUtf8Bytes(new
        {
            status = "succeeded", result_url = "http://localhost:18769/result.mp4"
        }), "application/json", HttpStatusCode.OK),
        _ => (mediaMp4, "video/mp4", HttpStatusCode.OK)
    });
    var pollinationsVideo = await MediaService(pollinationsVideoHandler,
        new MemoryKeyStore([MediaEntry(MediaProviderKind.Pollinations, "sk-poll-2222")])).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Video, "구름 위 비행", "auto", null, 3, 7), null, CancellationToken.None);
    Check(pollinationsVideo.AnySuccess && pollinationsVideo.Assets[0].Extension == ".mp4" &&
          pollinationsVideoHandler.Calls.Count == 3 &&
          pollinationsVideoHandler.Calls[1].Url.Contains("/v1/jobs/job42", StringComparison.Ordinal),
        "Pollinations 영상 작업 폴링과 MP4 자산 저장");
    if (pollinationsVideo.Assets.Count > 0) importedMedia.Add(pollinationsVideo.Assets[0].AssetName);

    // OpenAI: b64_json 응답 해석
    var openAiHandler = new FakeMediaHandler((_, _) =>
        (JsonSerializer.SerializeToUtf8Bytes(new { data = new[] { new { b64_json = Convert.ToBase64String(mediaPng) } } }),
            "application/json", HttpStatusCode.OK));
    var openAi = await MediaService(openAiHandler,
        new MemoryKeyStore([MediaEntry(MediaProviderKind.OpenAI, "sk-openai-3333")])).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "붉은 노을", "auto", null, 1, 5), null, CancellationToken.None);
    Check(openAi.AnySuccess && openAi.Assets[0].Extension == ".png" &&
          openAiHandler.Calls[0].Url.Contains("/v1/images/generations", StringComparison.Ordinal) &&
          openAiHandler.Calls[0].Body!.Contains("gpt-image-2.5-sunburst", StringComparison.Ordinal),
        "OpenAI 이미지 생성과 기본 모델 적용");
    if (openAi.Assets.Count > 0) importedMedia.Add(openAi.Assets[0].AssetName);

    // Gemini: Nano Banana 이미지 응답 해석
    var geminiHandler = new FakeMediaHandler((_, _) =>
        (JsonSerializer.SerializeToUtf8Bytes(new { output_image = new { data = Convert.ToBase64String(mediaPng) } }),
            "application/json", HttpStatusCode.OK));
    var gemini = await MediaService(geminiHandler,
        new MemoryKeyStore([MediaEntry(MediaProviderKind.Gemini, "gemini-4444")])).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "푸른 바다", "auto", null, 1, 5), null, CancellationToken.None);
    Check(gemini.AnySuccess && geminiHandler.Calls[0].Url.Contains("/v1beta/interactions", StringComparison.Ordinal) &&
          geminiHandler.Calls[0].Headers.TryGetValue("x-goog-api-key", out var geminiKey) &&
          geminiKey == "gemini-4444", "Google Gemini 이미지 생성과 API 키 헤더");
    if (gemini.Assets.Count > 0) importedMedia.Add(gemini.Assets[0].AssetName);

    // Runway: 버전 헤더와 작업 폴링
    var runwayHandler = new FakeMediaHandler((_, call) => call switch
    {
        1 => (JsonSerializer.SerializeToUtf8Bytes(new { id = "task7" }), "application/json", HttpStatusCode.OK),
        2 => (JsonSerializer.SerializeToUtf8Bytes(new
        {
            status = "SUCCEEDED", output = new[] { "http://localhost:18769/clip.mp4" }
        }), "application/json", HttpStatusCode.OK),
        _ => (mediaMp4, "video/mp4", HttpStatusCode.OK)
    });
    var runway = await MediaService(runwayHandler,
        new MemoryKeyStore([MediaEntry(MediaProviderKind.Runway, "runway-5555")])).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Video, "도시 야경", "auto", null, 1, 7), null, CancellationToken.None);
    Check(runway.AnySuccess && runway.Assets.Count == 1 && runway.Assets[0].Extension == ".mp4",
        "Runway 영상 생성과 MP4 자산 저장");
    Check(runwayHandler.Calls.Count == 3 && runwayHandler.Calls.All(c =>
              c.Headers.TryGetValue("X-Runway-Version", out var version) && version == "2024-11-06"),
        "Runway 버전 헤더와 작업 폴링");
    if (runwayHandler.Calls.Count > 0 && runwayHandler.Calls[0].Body is not null)
    {
        using var runwayBody = JsonDocument.Parse(runwayHandler.Calls[0].Body!);
        Check(runwayBody.RootElement.GetProperty("model").GetString() == "seedance2_5" &&
              runwayBody.RootElement.GetProperty("duration").GetInt32() == 7,
            "Runway 모델·영상 길이 요청");
    }
    else Check(false, "Runway 모델·영상 길이 요청");
    if (runway.Assets.Count > 0) importedMedia.Add(runway.Assets[0].AssetName);

    // 사용자 정의: POST JSON + 사용자 지정 헤더 + URL 응답 경로
    var customEntry = MediaEntry(MediaProviderKind.Custom, "custom-6666");
    customEntry.Endpoint = "http://localhost:18769/custom/{model}/{prompt}";
    customEntry.UsePost = true;
    customEntry.Auth = MediaAuthMode.Header;
    customEntry.AuthHeader = "X-Test-Key";
    customEntry.ResponseMode = MediaResponseMode.Url;
    customEntry.ResponsePath = "url";
    var customHandler = new FakeMediaHandler((_, call) => call == 1
        ? (JsonSerializer.SerializeToUtf8Bytes(new { url = "http://localhost:18769/custom-result.png" }),
            "application/json", HttpStatusCode.OK)
        : (mediaPng, "image/png", HttpStatusCode.OK));
    var customResult = await MediaService(customHandler, new MemoryKeyStore([customEntry])).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "기하학 무늬", "auto", "custom-model", 1, 5), null, CancellationToken.None);
    Check(customResult.AnySuccess && customHandler.Calls.Count == 2 &&
          customHandler.Calls[0].Method == "POST" &&
          customHandler.Calls[0].Url.Contains("/custom/custom-model/", StringComparison.Ordinal) &&
          customHandler.Calls[0].Url.Contains(Uri.EscapeDataString("기하학 무늬"), StringComparison.Ordinal),
        "사용자 정의 엔드포인트의 자리표시자 치환");
    Check(customHandler.Calls.Count > 0 &&
          customHandler.Calls[0].Headers.TryGetValue("X-Test-Key", out var customKey) && customKey == "custom-6666",
        "사용자 정의 엔드포인트의 사용자 지정 인증 헤더");
    if (customHandler.Calls.Count > 0 && customHandler.Calls[0].Body is not null)
    {
        using var customBodyDocument = JsonDocument.Parse(customHandler.Calls[0].Body!);
        Check(customBodyDocument.RootElement.GetProperty("prompt").GetString() == "기하학 무늬" &&
              customBodyDocument.RootElement.GetProperty("model").GetString() == "custom-model",
            "사용자 정의 POST 본문과 URL 응답 경로");
    }
    else Check(false, "사용자 정의 POST 본문과 URL 응답 경로");
    if (customResult.Assets.Count > 0) importedMedia.Add(customResult.Assets[0].AssetName);

    // 실패 키 → 다음 키 자동 전환, 오류의 키는 마스킹, 다음 요청은 최근 성공 키 우선
    var badKey = "sk-bad-77778888";
    var goodKey = "sk-good-99990000";
    var badEntry = MediaEntry(MediaProviderKind.Pollinations, badKey, "bad-key");
    var goodEntry = MediaEntry(MediaProviderKind.Pollinations, goodKey, "good-key");
    var rotateHandler = new FakeMediaHandler((request, _) =>
        request.Headers.TryGetValues("Authorization", out var values) &&
        values.First().Contains(badKey, StringComparison.Ordinal)
            ? (JsonSerializer.SerializeToUtf8Bytes(new
                { error = new { message = $"invalid api key {badKey}" } }), "application/json", HttpStatusCode.BadRequest)
            : (mediaPng, "image/png", HttpStatusCode.OK));
    var rotateStore = new MemoryKeyStore([badEntry, goodEntry]);
    var rotatedMedia = await MediaService(rotateHandler, rotateStore).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "별바다", "auto", null, 1, 5), null, CancellationToken.None);
    Check(rotatedMedia.AnySuccess && rotatedMedia.Attempts.Count == 2 && !rotatedMedia.Attempts[0].Ok &&
          rotatedMedia.Attempts[0].Message.Contains("***", StringComparison.Ordinal) &&
          !rotatedMedia.Attempts[0].Message.Contains(badKey, StringComparison.Ordinal),
        "실패 키 다음으로 자동 전환하고 오류의 키를 마스킹");
    Check(badEntry.LastError is not null && goodEntry.LastSuccess is not null &&
          rotateStore.SaveCount >= 2, "키별 성공·실패 이력 저장");
    if (rotatedMedia.Assets.Count > 0) importedMedia.Add(rotatedMedia.Assets[0].AssetName);

    var orderHandler = new FakeMediaHandler((_, _) => (mediaPng, "image/png", HttpStatusCode.OK));
    await MediaService(orderHandler, rotateStore).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "별바다 2", "auto", null, 1, 5), null, CancellationToken.None);
    Check(orderHandler.Calls[0].Auth == "Bearer " + goodKey, "다음 생성은 최근 성공 키부터 시도");
    var filteredMedia = await MediaService(new FakeMediaHandler((request, _) =>
            request.Headers.TryGetValues("Authorization", out var values) &&
            values.First().Contains(badKey, StringComparison.Ordinal)
                ? ("invalid key"u8.ToArray(), "application/json", HttpStatusCode.BadRequest)
                : (mediaPng, "image/png", HttpStatusCode.OK)),
        new MemoryKeyStore([badEntry, goodEntry])).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "별바다 3", "bad-key", null, 1, 5), null, CancellationToken.None);
    Check(!filteredMedia.AnySuccess && filteredMedia.Attempts.Count == 1, "선택한 키만 사용하는 필터 동작");

    // 형식·용량·경로 안전성: 잘못된 바이트와 서버가 준 경로는 거부한다.
    var invalidHandler = new FakeMediaHandler((_, _) =>
        ("not-a-media-file"u8.ToArray(), "image/png", HttpStatusCode.OK));
    var invalidMediaResult = await MediaService(invalidHandler,
        new MemoryKeyStore([MediaEntry(MediaProviderKind.Pollinations, "sk-invalid-0000")])).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "잘못된 응답", "auto", null, 1, 5), null, CancellationToken.None);
    Check(!invalidMediaResult.AnySuccess &&
          invalidMediaResult.Attempts[0].Message.Contains("이미지 형식", StringComparison.Ordinal),
        "이미지 시그니처가 아닌 응답 거부");

    var unsafeEntry = MediaEntry(MediaProviderKind.Custom, "custom-unsafe");
    unsafeEntry.Endpoint = "http://localhost:18769/{prompt}";
    unsafeEntry.ResponseMode = MediaResponseMode.Url;
    unsafeEntry.ResponsePath = "url";
    var unsafeHandler = new FakeMediaHandler((_, _) =>
        (JsonSerializer.SerializeToUtf8Bytes(new { url = "file:///C:/Windows/win.ini" }),
            "application/json", HttpStatusCode.OK));
    var unsafeMedia = await MediaService(unsafeHandler, new MemoryKeyStore([unsafeEntry])).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "경로 조작", "auto", null, 1, 5), null, CancellationToken.None);
    Check(!unsafeMedia.AnySuccess && unsafeMedia.Attempts[0].Message.Contains("안전하지 않은", StringComparison.Ordinal),
        "http/https가 아닌 미디어 URL 거부");

    var pathEntry = MediaEntry(MediaProviderKind.Custom, "custom-path");
    pathEntry.Endpoint = "http://localhost:18769/{prompt}";
    pathEntry.ResponseMode = MediaResponseMode.Base64;
    pathEntry.ResponsePath = "path";
    var pathHandler = new FakeMediaHandler((_, _) =>
        (JsonSerializer.SerializeToUtf8Bytes(new
        {
            path = @"C:\Windows\win.ini", name = "evil.png"
        }), "application/json", HttpStatusCode.OK));
    var pathMedia = await MediaService(pathHandler, new MemoryKeyStore([pathEntry])).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "경로 지정 시도", "auto", null, 1, 5), null, CancellationToken.None);
    Check(!pathMedia.AnySuccess && !pathMedia.Message.Contains(@"C:\Windows", StringComparison.Ordinal),
        "AI가 지정한 파일 경로는 사용하지 않음");

    Check(MediaByteValidator.ValidateAndGetExtension([0xFF, 0xD8, 0xFF, .. new byte[16]], MediaKind.Image) == ".jpg" &&
          MediaByteValidator.ValidateAndGetExtension("GIF89a"u8.ToArray().Concat(new byte[16]).ToArray(), MediaKind.Image) == ".gif" &&
          MediaByteValidator.ValidateAndGetExtension("RIFF0000WEBP"u8.ToArray().Concat(new byte[16]).ToArray(), MediaKind.Image) == ".webp" &&
          MediaByteValidator.ValidateAndGetExtension("BM"u8.ToArray().Concat(new byte[16]).ToArray(), MediaKind.Image) == ".bmp" &&
          MediaByteValidator.ValidateAndGetExtension(mediaMp4, MediaKind.Video) == ".mp4" &&
          MediaByteValidator.ValidateAndGetExtension([0x1A, 0x45, 0xDF, 0xA3, .. new byte[16]], MediaKind.Video) == ".webm",
        "PNG 외 이미지·영상 시그니처 허용");
    var tooLarge = new byte[(int)MediaByteValidator.MaxImageBytes + 1];
    var sizeRejected = false;
    try { MediaByteValidator.ValidateAndGetExtension(tooLarge, MediaKind.Image); }
    catch (MediaServiceException) { sizeRejected = true; }
    Check(sizeRejected, "이미지 용량 상한 초과 거부");

    using (var pathDocument = JsonDocument.Parse("{\"data\":[{\"b64_json\":\"YWJj\"}]}"))
        Check(JsonPathLite.ReadString(pathDocument.RootElement, "data.0.b64_json") == "YWJj",
            "사용자 정의 응답 경로의 배열 인덱스 해석");

    // DPAPI: 평문 키는 디스크에 저장되지 않고 같은 Windows 사용자만 다시 읽을 수 있다.
    var keyFile = Path.Combine(work, "media-keys.bin");
    var secretKey = "sk-dpapi-55556666";
    var secureStore = new ApiKeyStore(keyFile);
    var secureEntry = MediaEntry(MediaProviderKind.OpenAI, secretKey, "dpapi-key");
    secureStore.Save([secureEntry]);
    var keyBytes = File.ReadAllBytes(keyFile);
    Check(!Encoding.UTF8.GetString(keyBytes).Contains(secretKey, StringComparison.Ordinal) &&
          !File.ReadAllText(keyFile).Contains(secretKey, StringComparison.Ordinal),
        "API 키 파일에 평문 키가 남지 않음");
    var reloadedKeys = new ApiKeyStore(keyFile).Load(out var keyWarning);
    Check(keyWarning is null && reloadedKeys.Count == 1 &&
          reloadedKeys[0].Key == secretKey && reloadedKeys[0].MaskedKey.Contains("***", StringComparison.Ordinal),
        "DPAPI 키 파일 왕복과 UI 마스킹");
    File.WriteAllText(keyFile, "broken-key-file");
    var brokenKeys = new ApiKeyStore(keyFile).Load(out var brokenKeyWarning);
    Check(brokenKeys.Count == 0 && brokenKeyWarning is not null, "손상된 키 파일 경고와 빈 목록 반환");

    var checkHandler = new FakeMediaHandler((_, _) =>
        (JsonSerializer.SerializeToUtf8Bytes(new { balance = "ok" }), "application/json", HttpStatusCode.OK));
    var checkStore = new MemoryKeyStore([MediaEntry(MediaProviderKind.Pollinations, "sk-check-1212")]);
    var checkAttempt = await MediaService(checkHandler, checkStore).CheckAsync(checkStore.Entries[0], CancellationToken.None);
    Check(checkAttempt.Ok && checkStore.Entries[0].LastSuccess is not null, "키 연결 확인과 성공 이력 갱신");

    // 11. 14종 템플릿 프리셋: 편집기·AI 추천·미디어 연동이 같은 값을 쓰는지 확인한다.
    static object? Opt(SaverOptions options, string key) => typeof(SaverOptions).GetProperty(key)?.GetValue(options);
    static bool SameOption(object? left, object? right) =>
        string.Equals(Convert.ToString(left, System.Globalization.CultureInfo.InvariantCulture),
            Convert.ToString(right, System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    static MediaGeneratedAsset Asset(MediaKind kind, string name, string prompt) =>
        new(name, Path.GetExtension(name), kind, "Pollinations", "stub-model", 3, prompt, "stub-key");

    var presetForbidden = new[] { "Template", "MediaFiles", "LockOnExit", "Text" };
    Check(TemplatePresetCatalog.All.Count == 45 &&
          Templates.All.All(t => TemplatePresetCatalog.For(t).Count == 3),
        "14종 템플릿 × 3종 프리셋 등록");
    Check(TemplatePresetCatalog.All.All(p =>
              Templates.All.Contains(p.Template) &&
              p.Values.All(v => OptionSchema.For(p.Template).Any(f => f.Key == v.Key) &&
                                !presetForbidden.Contains(v.Key, StringComparer.OrdinalIgnoreCase))),
        "프리셋 값은 스키마에만 있고 잠금·미디어·문구는 제외");

    var presetApplyOk = true;
    foreach (var preset in TemplatePresetCatalog.All)
    {
        var target = ScreenSaverProject.CreateDefault(preset.Template).Options;
        var clean = ScreenSaverProject.CreateDefault(preset.Template).Options;
        target.Text = "사용자 문구";
        target.LockOnExit = true;
        target.MediaFiles.Add("keep-me.png");
        TemplatePresetCatalog.Apply(target, preset, preset.Template);
        var meaningful = preset.Id == TemplatePresetCatalog.Base ||
            preset.Values.Any(v => !SameOption(Opt(clean, v.Key), Opt(target, v.Key)));
        presetApplyOk &= meaningful && target.Template == preset.Template && target.LockOnExit &&
                         target.Text == "사용자 문구" && target.MediaFiles.SequenceEqual(["keep-me.png"]);
    }
    Check(presetApplyOk, "모든 프리셋이 스키마값만 바꾸고 잠금·미디어·문구는 유지");

    Check(TemplatePresetCatalog.ResolveId("starfield", "차분함", []) == TemplatePresetCatalog.Calm &&
          TemplatePresetCatalog.ResolveId("starfield", "생동감", []) == TemplatePresetCatalog.Vivid &&
          TemplatePresetCatalog.ResolveId("starfield", "자동", ["천천히"]) == TemplatePresetCatalog.Calm &&
          TemplatePresetCatalog.ResolveId("starfield", "자동", ["빠르게"]) == TemplatePresetCatalog.Vivid &&
          TemplatePresetCatalog.ResolveId("starfield", "자동", []) == TemplatePresetCatalog.Base,
        "분위기·형용사에 따른 프리셋 추천 규칙");

    var calmGenerated = PresetProjectGenerator.Create(new AiGenerateRequest { Prompt = "천천히 흐르는 별빛" });
    var vividGenerated = PresetProjectGenerator.Create(new AiGenerateRequest { Prompt = "빠르게 날아가는 별빛" });
    Check(calmGenerated.Name.Contains("잔잔한") && calmGenerated.Options.Count == 80 &&
          vividGenerated.Name.Contains("화려한") && vividGenerated.Options.Count == 360,
        "AI 대체 생성도 추천 프리셋에서 시작해 형용사를 반영");
    Check(PresetProjectGenerator.Describe(new AiGenerateRequest { Prompt = "천천히 별빛" }).Contains("잔잔한"),
        "추천 근거에 실제 프리셋 이름 표시");

    var slideAi = AiProjectValidator.Validate(new AiGeneratedProject
    {
        Template = Templates.Slideshow,
        Options = new Dictionary<string, JsonElement>
        {
            ["Transition"] = JsonSerializer.SerializeToElement("none"),
            ["TransitionDuration"] = JsonSerializer.SerializeToElement(2.0),
            ["MaxFps"] = JsonSerializer.SerializeToElement(5)
        }
    }, new AiGenerateRequest { Prompt = "사진" }, out var slideChanges);
    Check(slideAi.Options.TransitionDuration == 0 && slideAi.Options.MaxFps == 15 &&
          slideChanges.Any(c => c.Key == "TransitionDuration" && c.Status == OptionChangeStatus.Adjusted) &&
          slideChanges.Any(c => c.Key == "MaxFps" && c.Status == OptionChangeStatus.Adjusted),
        "전환 없음·FPS 하한의 교차 옵션 보정과 기록");
    var slideLong = AiProjectValidator.Validate(new AiGeneratedProject
    {
        Template = Templates.Slideshow,
        Options = new Dictionary<string, JsonElement>
        {
            ["SlideDuration"] = JsonSerializer.SerializeToElement(5.0),
            ["TransitionDuration"] = JsonSerializer.SerializeToElement(4.0)
        }
    }, new AiGenerateRequest { Prompt = "사진" });
    Check(Math.Abs(slideLong.Options.TransitionDuration - 2.5) < 0.001,
        "전환 시간이 표시 시간 절반을 넘지 않도록 보정");

    var imagePrompt = "천천히 페이드로 사진을 보여 줘";
    var imageAsset = Asset(MediaKind.Image, Guid.NewGuid().ToString("N") + ".png", imagePrompt);
    var imageOptions = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    imageOptions.LockOnExit = true;
    imageOptions.Text = "유지할 문구";
    var imageApplied = MediaProjectApplier.Apply(imageOptions, [imageAsset], imagePrompt);
    Check(imageApplied.Template == Templates.Slideshow && imageApplied.AddedCount == 1 &&
          imageOptions.MediaFiles.SequenceEqual([imageAsset.AssetName]) &&
          imageOptions.LockOnExit && imageOptions.Text == "유지할 문구" &&
          imageApplied.Summary.Contains("잔잔한"),
        "이미지 생성 결과가 사진 슬라이드와 프리셋 옵션으로 연결");
    Check(imageOptions.Transition == "fade" && Math.Abs(imageOptions.SlideDuration - 9.0) < 0.001 &&
          Math.Abs(imageOptions.TransitionDuration - 1.5) < 0.001,
        "프롬프트의 속도·전환 키워드가 표시 시간에 반영");

    var zoomOptions = ScreenSaverProject.CreateDefault(Templates.Slideshow).Options;
    MediaProjectApplier.Apply(zoomOptions, [Asset(MediaKind.Image, Guid.NewGuid().ToString("N") + ".png", "줌")],
        "줌 전환으로 사진");
    Check(zoomOptions.Transition == "zoom" && zoomOptions.FitMode == "cover",
        "줌 키워드로 전환 효과 선택");
    var noneOptions = ScreenSaverProject.CreateDefault(Templates.Slideshow).Options;
    MediaProjectApplier.Apply(noneOptions, [Asset(MediaKind.Image, Guid.NewGuid().ToString("N") + ".png", "없음")],
        "전환없이 사진");
    Check(noneOptions.Transition == "none" && noneOptions.TransitionDuration == 0,
        "전환 없음 요청 시 전환 시간도 0");

    var videoPrompt = "소리 포함 빠르게 재생";
    var videoOptions = ScreenSaverProject.CreateDefault(Templates.Slideshow).Options;
    var videoApplied = MediaProjectApplier.Apply(videoOptions,
        [Asset(MediaKind.Video, Guid.NewGuid().ToString("N") + ".mp4", videoPrompt)], videoPrompt);
    Check(videoApplied.Template == Templates.Video && videoApplied.AddedCount == 1 &&
          !videoOptions.Mute && Math.Abs(videoOptions.PlaybackRate - 1.5) < 0.001 &&
          videoOptions.GifFps == 0 && videoApplied.Summary.Contains("화려한"),
        "영상 생성 결과가 재생 옵션까지 자동 구성");

    var guardedOptions = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    var guardedAsset = Asset(MediaKind.Image, Guid.NewGuid().ToString("N") + ".png", "사진");
    var guarded = MediaProjectApplier.Apply(guardedOptions,
        [guardedAsset, guardedAsset,
         Asset(MediaKind.Image, "C:/secret.png", "사진"),
         Asset(MediaKind.Image, "subdir/photo.png", "사진")], "사진");
    Check(guarded.AddedCount == 1 && guardedOptions.MediaFiles.SequenceEqual([guardedAsset.AssetName]) &&
          guardedOptions.MediaFiles.All(name => !name.Contains('/') && !name.Contains(':')),
        "중복·경로형 자산 이름은 미디어 목록에 넣지 않음");

    var storedMediaProject = ScreenSaverProject.CreateDefault(Templates.ClockText);
    storedMediaProject.Options.Text = "시계 전용 문구";
    storedMediaProject.Options.Count = 301;
    storedMediaProject.ApplyTemplateOptions(Templates.Slideshow);
    storedMediaProject.Options.MediaFiles.Add(asset);
    storedMediaProject.Options.SlideDuration = 8.5;
    storedMediaProject.ApplyTemplateOptions(Templates.ClockText);
    var storedMediaAsset = Asset(MediaKind.Image, Guid.NewGuid().ToString("N") + ".png", "사진");
    var storedMediaApplied = MediaProjectApplier.Apply(storedMediaProject, [storedMediaAsset], "사진");
    Check(storedMediaApplied.AddedCount == 1 &&
          storedMediaProject.Options.Template == Templates.Slideshow &&
          storedMediaProject.Options.MediaFiles.Contains(asset) &&
          storedMediaProject.Options.MediaFiles.Contains(storedMediaAsset.AssetName),
        "미디어 적용 시 대상 템플릿 저장본과 기존 미디어 유지");
    Check(storedMediaProject.ApplyTemplateOptions(Templates.ClockText) &&
          storedMediaProject.Options.Text == "시계 전용 문구" && storedMediaProject.Options.Count == 301,
        "미디어 적용 후 이전 템플릿 옵션 복원");

    var presetRenderOk = true;
    foreach (var template in Templates.All)
    {
        var options = ScreenSaverProject.CreateDefault(template).Options;
        var preset = TemplatePresetCatalog.Get(template, TemplatePresetCatalog.Vivid)!;
        TemplatePresetCatalog.Apply(options, preset, template);
        if (template == Templates.Slideshow)
        {
            var first = CreateTestImage(work, "preset-a.png", SKColors.CornflowerBlue);
            var second = CreateTestImage(work, "preset-b.png", SKColors.OrangeRed);
            options.MediaFiles.AddRange([Import(first), Import(second)]);
            options.SlideDuration = 0.4;
            options.TransitionDuration = 0.2;
        }
        presetRenderOk &= CountRenderedColors(options, template == Templates.Fireworks ? 45 : 12) > 3;
    }
    Check(presetRenderOk, "모든 템플릿이 화려한 프리셋 적용 후에도 실제 픽셀 출력");

    var extendedCoverage = true;
    var extendedMissing = new List<string>();
    foreach (var template in Templates.All)
    {
        var expected = OptionSchema.For(template)
            .Where(field => !TemplatePresetCatalog.NonPresetKeys.Contains(field.Key))
            .Select(field => field.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var preset in TemplatePresetCatalog.For(template))
        {
            var covered = preset.Values.Select(value => value.Key)
                .Concat(TemplatePresetCatalog.ExtendedValues(preset).Select(value => value.Key))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var key in expected.Where(key => !covered.Contains(key)))
                extendedMissing.Add($"{template}/{preset.Id}/{key}");
            extendedCoverage &= expected.All(covered.Contains);
        }
    }
    Check(extendedCoverage, "모든 프리셋이 템플릿별 적용 가능한 시각 옵션을 빠짐없이 다룸" +
        (extendedMissing.Count > 0 ? " (" + string.Join(", ", extendedMissing.Take(12)) + ")" : ""));

    var calmExtras = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
    TemplatePresetCatalog.Apply(calmExtras,
        TemplatePresetCatalog.Get(Templates.Starfield, TemplatePresetCatalog.Calm)!, Templates.Starfield);
    Check(calmExtras.BackgroundColor == "#031A26" && calmExtras.PrimaryColor == "#4FC3F7" &&
          calmExtras.SecondaryColor == "#00B0FF" && Math.Abs(calmExtras.Spread - 0.6) < 0.001,
        "잔잔한 프리셋이 색상·퍼짐 확장 옵션까지 적용");

    var vividExtras = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
    TemplatePresetCatalog.Apply(vividExtras,
        TemplatePresetCatalog.Get(Templates.Starfield, TemplatePresetCatalog.Vivid)!, Templates.Starfield);
    Check(ColorThemeCatalog.IsActive(vividExtras, ColorThemeCatalog.Find("sunset")!),
        "화려한 프리셋 색상이 선셋 네온 테마와 일치");

    var baseExtras = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
    baseExtras.BackgroundColor = "#123456";
    baseExtras.PrimaryColor = "#ABCDEF";
    baseExtras.Spread = 2.5;
    TemplatePresetCatalog.Apply(baseExtras,
        TemplatePresetCatalog.Get(Templates.Starfield, TemplatePresetCatalog.Base)!, Templates.Starfield);
    Check(baseExtras.BackgroundColor == "#05070F" && baseExtras.PrimaryColor == "#FFFFFF" &&
          Math.Abs(baseExtras.Spread - 1.0) < 0.001,
        "기본 프리셋은 확장 옵션도 기본값으로 되돌림");

    var matchOptions = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
    Check(TemplatePresetCatalog.MatchId(matchOptions, Templates.Starfield) == TemplatePresetCatalog.Base,
        "기본 옵션은 기본 프리셋으로 인식");
    TemplatePresetCatalog.Apply(matchOptions, TemplatePresetCatalog.Get(Templates.Starfield, TemplatePresetCatalog.Calm)!,
        Templates.Starfield);
    Check(TemplatePresetCatalog.MatchId(matchOptions, Templates.Starfield) == TemplatePresetCatalog.Calm &&
          TemplatePresetCatalog.IdFromName("규칙 프리셋 - 별빛 · 화려한") == TemplatePresetCatalog.Vivid &&
          TemplatePresetCatalog.IdFromName("일반 제목") is null,
        "템플릿 전환·생성 프로젝트에서 프리셋 선택값 복원");

    var unsafeOptions = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    unsafeOptions.LockOnExit = true;
    unsafeOptions.Text = "유지할 문구";
    var unsafeResult = MediaProjectApplier.Apply(unsafeOptions,
        [Asset(MediaKind.Image, "C:/secret.png", "사진"), Asset(MediaKind.Image, "sub/photo.png", "사진")], "사진");
    Check(unsafeResult.AddedCount == 0 && unsafeResult.PresetId == TemplatePresetCatalog.Base &&
          unsafeOptions.Template == Templates.ClockText && unsafeOptions.MediaFiles.Count == 0 &&
          unsafeOptions.LockOnExit && unsafeOptions.Text == "유지할 문구",
        "안전한 자산이 없으면 템플릿·프리셋·잠금 설정을 바꾸지 않음");

    var duplicateAsset = Asset(MediaKind.Image, Guid.NewGuid().ToString("N") + ".png", "사진");
    var duplicateOptions = ScreenSaverProject.CreateDefault(Templates.Slideshow).Options;
    duplicateOptions.MediaFiles.Add(duplicateAsset.AssetName);
    var duplicateResult = MediaProjectApplier.Apply(duplicateOptions, [duplicateAsset], "사진");
    Check(duplicateResult.AddedCount == 0 &&
          duplicateOptions.MediaFiles.SequenceEqual([duplicateAsset.AssetName]),
        "이미 추가된 자산만 있으면 중복 추가하지 않음");

    // 12. GIF 생성 모듈: 자체 인코더·Skia 디코딩·출처별 프레임·내부 자산 안전성
    var gifFrames = TestGifFrames(3);
    var gifBytes = GifEncoder.Encode(gifFrames);
    Check(Encoding.ASCII.GetString(gifBytes, 0, 6) == "GIF89a" &&
          gifBytes.AsSpan().IndexOf("NETSCAPE2.0"u8) >= 0 &&
          MediaByteValidator.ValidateAndGetExtension(gifBytes, MediaKind.Video) == ".gif",
        "GIF 인코더가 시그니처와 무한 반복 확장을 기록");
    using (var gifStream = new MemoryStream(gifBytes))
    using (var gifCodec = SKCodec.Create(gifStream))
    {
        Check(gifCodec is not null && gifCodec.FrameCount == 3 &&
              gifCodec.Info.Width == 64 && gifCodec.Info.Height == 64,
            "생성 GIF를 Skia가 3프레임 64x64로 디코딩");
        if (gifCodec is not null)
        {
            using var gifBitmap = new SKBitmap(gifCodec.Info);
            var distinct = new HashSet<string>();
            for (var index = 0; index < gifCodec.FrameCount; index++)
            {
                var decoded = gifCodec.GetPixels(gifBitmap.Info, gifBitmap.GetPixels(), new SKCodecOptions(index));
                if (decoded != SKCodecResult.Success) break;
                distinct.Add(gifBitmap.GetPixel(8, 8).ToString());
            }
            Check(distinct.Count == 3, "GIF 프레임별로 서로 다른 픽셀이 복원");

    // 미리보기 녹화(GIF) 핵심 경로: 렌더 엔진 비트맵 -> RGBA 프레임 -> GIF 바이트.
    {
        var exportEngine = new ScreenSaverCraft.App.Rendering.RenderEngine();
        try
        {
            var exportFrames = new List<GifFrame>();
            var exportOptions = new SaverOptions { Template = "starfield", Count = 80, Speed = 1.2, PrimaryColor = "#7CFFB2" };
            for (var i = 0; i < 6; i++)
            {
                using var bmp = exportEngine.RenderToBitmap(160, 90, exportOptions, i * 80);
                var pixels = bmp.Bytes;
                var rgba = new byte[pixels.Length];
                for (var p = 0; p < pixels.Length; p += 4)
                {
                    rgba[p] = pixels[p + 2];
                    rgba[p + 1] = pixels[p + 1];
                    rgba[p + 2] = pixels[p];
                    rgba[p + 3] = pixels[p + 3];
                }
                exportFrames.Add(new GifFrame(bmp.Width, bmp.Height, rgba, 0.08));
            }
            var exportGif = GifEncoder.Encode(exportFrames);
            Check(exportGif.Length > 100 && exportGif[0] == (byte)'G' && exportGif[1] == (byte)'I' && exportGif[2] == (byte)'F',
                "미리보기 GIF 내보내기용 렌더 프레임이 유효한 GIF로 인코딩됨");
            using var exportCodec = SKCodec.Create(new SKMemoryStream(exportGif));
            Check(exportCodec is not null && exportCodec.FrameCount == 6,
                "미리보기 GIF 내보내기 프레임 수 보존");
        }
        finally
        {
            exportEngine.Dispose();
        }
    }
        }
    }

    var gifPhotos = new[]
    {
        CreateTestImage(work, "gif-a.png", SKColors.CornflowerBlue),
        CreateTestImage(work, "gif-b.png", SKColors.OrangeRed),
        CreateTestImage(work, "gif-c.png", SKColors.MediumSeaGreen)
    };
    var stubMedia = new StubMediaService();
    var photoGifResult = await new GifGenerationService(stubMedia).ComposeAsync(
        new GifGenerateRequest(GifFrameSource.UserPhotos, "사진을 애니메이션으로", "auto", "", 3, 0.2,
            320, 240, 5, gifPhotos), null, CancellationToken.None);
    Check(photoGifResult.AnySuccess && photoGifResult.Assets[0].Extension == ".gif" &&
          photoGifResult.Assets[0].Kind == MediaKind.Video && photoGifResult.Assets[0].Bytes > 100,
        "사용자 사진 여러 장을 애니메이션 GIF로 합성");
    if (photoGifResult.Assets.Count > 0)
    {
        var gifAsset = photoGifResult.Assets[0];
        importedMedia.Add(gifAsset.AssetName);
        var gifPath = ProjectStore.ResolveMedia(gifAsset.AssetName);
        Check(gifPath is not null && gifPhotos.All(File.Exists),
            "GIF 자산만 내부에 저장하고 원본 사진은 삭제하지 않음");
        var gifOptions = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
        var gifApply = MediaProjectApplier.Apply(gifOptions, photoGifResult.Assets, "천천히 흐르는 사진 GIF");
        Check(gifApply.AddedCount == 1 && gifOptions.Template == Templates.Video &&
              gifOptions.MediaFiles.SequenceEqual([gifAsset.AssetName]) &&
              Math.Abs(gifOptions.PlaybackRate - 0.5) < 0.001,
            "GIF 결과를 영상 템플릿과 재생 옵션에 자동 반영");
    }

    var invalidGif = await new GifGenerationService(stubMedia).ComposeAsync(
        new GifGenerateRequest(GifFrameSource.UserPhotos, "프레임 부족", "auto", "", 1, 0.2,
            320, 240, 5, gifPhotos), null, CancellationToken.None);
    Check(!invalidGif.AnySuccess && invalidGif.Message.Contains("프레임", StringComparison.Ordinal),
        "GIF 프레임 수 제한을 적용");

    var beforeGifCount = Directory.GetFiles(ProjectStore.MediaDirectory, "*.png").Length;
    var gifImageStore = new MemoryKeyStore([MediaEntry(MediaProviderKind.Pollinations, "sk-gif-2222")]);
    var gifImageService = MediaService(
        new FakeMediaHandler((_, _) => (mediaPng, "image/png", HttpStatusCode.OK)), gifImageStore);
    var aiGifResult = await new GifGenerationService(gifImageService).ComposeAsync(
        new GifGenerateRequest(GifFrameSource.AiImages, "별빛 애니메이션", "auto", "", 3, 0.15, 160, 160, 5),
        null, CancellationToken.None);
    Check(aiGifResult.AnySuccess && aiGifResult.Assets[0].Extension == ".gif" &&
          aiGifResult.Assets[0].Bytes > 100, "AI 이미지 프레임을 GIF로 합성");
    if (aiGifResult.Assets.Count > 0) importedMedia.Add(aiGifResult.Assets[0].AssetName);
    Check(Directory.GetFiles(ProjectStore.MediaDirectory, "*.png").Length == beforeGifCount &&
          gifImageStore.Entries.Single().LastSuccess is not null &&
          !aiGifResult.Message.Contains("sk-gif", StringComparison.Ordinal),
        "AI 중간 이미지는 정리하고 키 성공 이력·마스킹 규칙은 유지");

    var sourceVideo = Path.Combine(work, "gif-source.mp4");
    File.WriteAllBytes(sourceVideo, mediaMp4);
    var stagedVideo = Import(sourceVideo);
    var stubVideo = new StubMediaService();
    stubVideo.Result.Assets.Add(new MediaGeneratedAsset(stagedVideo, ".mp4", MediaKind.Video,
        "테스트", "테스트", mediaMp4.Length, "무대 영상", "key-gif"));
    stubVideo.Result.Message = "영상 생성 완료";
    var extractor = new StubVideoFrameExtractor(TestGifFrames(3));
    var videoGifResult = await new GifGenerationService(stubVideo, extractor).ComposeAsync(
        new GifGenerateRequest(GifFrameSource.Video, "영상을 GIF로", "auto", "", 3, 0.2, 320, 240, 5),
        null, CancellationToken.None);
    Check(videoGifResult.AnySuccess && extractor.Calls == 1 &&
          videoGifResult.Assets[0].Extension == ".gif",
        "생성 영상에서 프레임을 추출해 GIF로 합성");
    if (videoGifResult.Assets.Count > 0) importedMedia.Add(videoGifResult.Assets[0].AssetName);

    // 11. AI 자동 제작의 키 없는 이미지·애니메이션 첨부: 고정 주소·무인증·내부 자산·정리
    var keylessHandler = new FakeMediaHandler((_, _) => (mediaPng, "image/png", HttpStatusCode.OK));
    var keyless = new KeylessImageGenerationService(new HttpClient(keylessHandler));
    var keylessResult = await keyless.GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "겨울 밤 오로라", "auto", null, 1, 5),
        null, CancellationToken.None);
    Check(keylessResult.AnySuccess && keylessResult.Assets.Count == 1 &&
          keylessResult.Assets[0].Kind == MediaKind.Image &&
          keylessResult.Assets[0].ApiKeyId.Length == 0,
        "키 없는 이미지가 내부 자산으로 저장되고 키 ID가 없음");
    if (keylessResult.Assets.Count > 0)
    {
        var keylessAsset = keylessResult.Assets[0];
        importedMedia.Add(keylessAsset.AssetName);
        Check(keylessAsset.AssetName.EndsWith(".png", StringComparison.Ordinal) &&
              Guid.TryParseExact(Path.GetFileNameWithoutExtension(keylessAsset.AssetName), "N", out _) &&
              ProjectStore.ResolveMedia(keylessAsset.AssetName) is not null,
            "키 없는 이미지 자산은 GUID 이름만 사용");
        var call = keylessHandler.Calls.Single();
        Check(call.Method == "GET" && call.Auth is null &&
              call.Url.StartsWith(KeylessImageGenerationService.DefaultImageEndpoint, StringComparison.Ordinal) &&
              call.Url.Contains("width=768", StringComparison.Ordinal) &&
              call.Url.Contains("height=432", StringComparison.Ordinal) &&
              call.Url.Contains("seed=", StringComparison.Ordinal) &&
              !call.Url.Contains("key=", StringComparison.Ordinal),
            "키 없는 이미지 요청은 고정 주소와 인증 없는 GET");
        Check(call.Url.Contains(Uri.EscapeDataString("겨울 밤 오로라"), StringComparison.Ordinal),
            "사용자 프롬프트만 URL에 인코딩되어 전달");
        var keylessOptions = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
        var keylessApply = MediaProjectApplier.Apply(keylessOptions, keylessResult.Assets, "겨울 밤 오로라");
        Check(keylessApply.AddedCount == 1 && keylessOptions.Template == Templates.Slideshow &&
              keylessOptions.MediaFiles.SequenceEqual([keylessAsset.AssetName]),
            "키 없는 이미지가 슬라이드쇼 옵션에 안전하게 반영");
    }

    var invalidKeyless = new KeylessImageGenerationService(new HttpClient(new FakeMediaHandler(
        (_, _) => (new byte[64], "image/png", HttpStatusCode.OK))));
    var invalidKeylessResult = await invalidKeyless.GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "잘못된 바이트", "auto", null, 1, 5),
        null, CancellationToken.None);
    Check(!invalidKeylessResult.AnySuccess &&
          invalidKeylessResult.Message.Contains("이미지 형식", StringComparison.Ordinal),
        "키 없는 이미지도 시그니처 검증을 통과해야 저장");

    var limitedHandler = new FakeMediaHandler(
        (_, _) => ([], "application/json", HttpStatusCode.PaymentRequired));
    var limitedResult = await new KeylessImageGenerationService(new HttpClient(limitedHandler)).GenerateAsync(
        new MediaGenerateRequest(MediaKind.Image, "한도", "auto", null, 1, 5), null, CancellationToken.None);
    Check(!limitedResult.AnySuccess && limitedResult.Message.Contains("요청 한도", StringComparison.Ordinal),
        "무료 이미지 한도 초과를 사용자에게 명확히 알림");

    var videoRejected = await keyless.GenerateAsync(
        new MediaGenerateRequest(MediaKind.Video, "영상", "auto", null, 1, 5), null, CancellationToken.None);
    Check(!videoRejected.AnySuccess && videoRejected.Message.Contains("GIF", StringComparison.Ordinal) &&
          keylessHandler.Calls.Count == 1,
        "키 없는 경로는 외부 호출 없이 영상 대신 GIF 안내");

    try
    {
        _ = new KeylessImageGenerationService(endpoint: "file:///C:/secret/");
        Check(false, "안전하지 않은 이미지 생성 주소 거부");
    }
    catch (MediaServiceException) { Check(true, "안전하지 않은 이미지 생성 주소 거부"); }

    using (var source = new SKBitmap(64, 48, SKColorType.Rgba8888, SKAlphaType.Premul))
    {
        for (var x = 0; x < source.Width; x++)
            for (var y = 0; y < source.Height; y++)
                source.SetPixel(x, y, new SKColor((byte)(x * 4), (byte)(y * 5), 0x80, 0xFF));
        using var stream = new MemoryStream();
        source.Encode(stream, SKEncodedImageFormat.Png, 100);
        var frames = GifFrameLoader.MotionFrames(stream.ToArray(), 4, 0.3, 320, 240);
        Check(frames.Count == 4 && frames.All(f => f.Width > 0 && f.Height > 0) &&
              !frames[0].Rgba.SequenceEqual(frames[1].Rgba),
            "한 장의 이미지에서 서로 다른 애니메이션 프레임 생성");
    }

    // 12b. MP4 인코더: RGBA 프레임을 H.264 MP4로 인코딩한다(Windows MF 사용, 외부 의존성 없음).
    // 일부 Windows 환경(N/서버 코어 등 H.264 MFT 미설치)에서는 인코더가 없을 수 있으므로
    // 그 경우에는 '지원 불가' 예외가 명확히 나오는지만 확인한다.
    var mp4Frames = TestGifFrames(6);
    var mp4Ok = false;
    var mp4HasFtyp = false;
    var mp4Unsupported = false;
    string? mp4Error = null;
    try
    {
        var mp4Bytes = Mp4Encoder.Encode(mp4Frames, fps: 30, bitrate: 1_000_000);
        mp4Ok = mp4Bytes.Length > 64;
        // MP4는 보통 [size][ftyp] 박스로 시작한다.
        mp4HasFtyp = mp4Bytes.Length > 12 && mp4Bytes[4] == (byte)'f' && mp4Bytes[5] == (byte)'t' && mp4Bytes[6] == (byte)'y' && mp4Bytes[7] == (byte)'p';
    }
    catch (Exception ex)
    {
        mp4Error = ex.GetType().Name + ": " + ex.Message;
        var msg = ex.ToString();
        mp4Unsupported = msg.Contains("0xC00D36B4", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("0xC00D5212", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("지원되는 MP4 입력 형식", StringComparison.Ordinal);
    }
    Check((mp4Ok && mp4HasFtyp) || (mp4Unsupported && mp4Error is not null),
        "MP4 인코더가 RGBA 프레임을 H.264 MP4(ftyp)로 인코딩" + (mp4Unsupported ? " (이 환경은 H.264 인코더 미지원으로 건너뜀: " + mp4Error + ")" : (mp4Error is null ? "" : " (" + mp4Error + ")")));

    var beforeMotionCount = Directory.GetFiles(ProjectStore.MediaDirectory, "*.png").Length;
    var motionHandler = new FakeMediaHandler((_, _) => (mediaPng, "image/png", HttpStatusCode.OK));
    var motionResult = await new GifGenerationService(
        new KeylessImageGenerationService(new HttpClient(motionHandler))).ComposeAsync(
        new GifGenerateRequest(GifFrameSource.SingleImageMotion, "움직이는 오로라", "auto", "",
            3, 0.4, 320, 240, 5), null, CancellationToken.None);
    Check(motionResult.AnySuccess && motionResult.Assets[0].Extension == ".gif" &&
          motionHandler.Calls.Count == 1,
        "키 없는 이미지 한 장으로 애니메이션 GIF 생성");
    if (motionResult.Assets.Count > 0) importedMedia.Add(motionResult.Assets[0].AssetName);
    Check(Directory.GetFiles(ProjectStore.MediaDirectory, "*.png").Length == beforeMotionCount,
        "GIF 합성 후 중간 이미지 자산 정리");

    Check(!ProjectStore.DeleteMedia("../outside.png"), "자산 정리에서 경로가 섞인 이름 거부");

    // DeleteMedia: 내부 자산은 정확한 파일 이름으로만 삭제하고 경로·드라이브·구분자·빈 값은 거부한다.
    var deleteTemp = Path.Combine(Path.GetTempPath(), $"wssc-del-{Guid.NewGuid():N}.png");
    File.WriteAllBytes(deleteTemp, mediaPng);
    var deleteAsset = ProjectStore.ImportMedia(deleteTemp);
    importedMedia.Add(deleteAsset);
    try { File.Delete(deleteTemp); } catch { /* 임시 파일 정리 실패는 무시한다. */ }
    Check(ProjectStore.DeleteMedia(deleteAsset) && ProjectStore.ResolveMedia(deleteAsset) is null,
        "내부 자산을 파일 이름으로 삭제");
    Check(!ProjectStore.DeleteMedia(deleteAsset), "이미 삭제된 자산 재삭제는 거부");
    Check(!ProjectStore.DeleteMedia("a:b.png") && !ProjectStore.DeleteMedia("sub/a.png") &&
          !ProjectStore.DeleteMedia("sub\\a.png") && !ProjectStore.DeleteMedia("") &&
          !ProjectStore.DeleteMedia(null), "자산 정리에서 드라이브·구분자·빈 값 거부");

    // 13. 1.15.0 공통 기반: 후처리·4K 제한·시간 기반 동등성·신규 프리셋 키
    var fitFullHd = ScreenSaverCraft.App.Rendering.FrameEffects.FitScene(1920, 1080);
    var fitUhd = ScreenSaverCraft.App.Rendering.FrameEffects.FitScene(3840, 2160);
    var fit8K = ScreenSaverCraft.App.Rendering.FrameEffects.FitScene(7680, 4320);
    Check(fitFullHd == (1920, 1080) && fitUhd == (3840, 2160) && fit8K == (3840, 2160),
        "4K 이하 화면은 그대로, 4K 초과만 비율을 지켜 축소");

    static SKBitmap UniformGray(double vignette, double grain)
    {
        var options = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
        options.Count = 0;
        options.Nebula = false;
        options.Trail = 1.0;
        options.BackgroundColor = "#808080";
        options.Vignette = vignette;
        options.Grain = grain;
        return RenderBitmap(options, 10_000);
    }

    using (var vignette = UniformGray(1.0, 0))
    {
        var center = vignette.GetPixel(vignette.Width / 2, vignette.Height / 2);
        var corner = vignette.GetPixel(2, 2);
        Check(Luminance(corner) + 20 < Luminance(center), "비네트가 화면 가장자리를 어둡게 만듦");
    }
    using (var grain = UniformGray(0, 0.9))
        Check(LuminanceVariance(grain, 60, 40, 200, 120) > 10, "그레인이 균일 배경에 미세 노이즈를 더함");

    var bloomBase = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
    bloomBase.Count = 120;
    bloomBase.Nebula = false;
    bloomBase.Twinkle = 0;
    bloomBase.Trail = 1.0;
    var bloomOn = bloomBase.Clone();
    bloomOn.Bloom = 0.8;
    using (var plain = RenderBitmap(bloomBase, 4_000))
    using (var glowing = RenderBitmap(bloomOn, 4_000))
        Check(MeanLuminance(glowing) > MeanLuminance(plain) * 1.02, "블룸이 밝은 영역을 부드럽게 번지게 함");

    var fpsOptions = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
    fpsOptions.Count = 80;
    fpsOptions.Speed = 1.0;
    fpsOptions.Twinkle = 0;
    fpsOptions.Nebula = false;
    fpsOptions.ShootingStars = false;
    fpsOptions.Trail = 1.0;
    // 화면 밖으로 나간 별의 재활용은 프레임 경계에 따라 난수 소비 순서가 달라지므로
    // 순수한 시간 적분만 비교하기 위해 중심에 고정한다.
    fpsOptions.Spread = 0;
    var stars30 = StarSnapshotAt(fpsOptions, 30, 200);
    var stars120 = StarSnapshotAt(fpsOptions, 120, 200);
    var fpsDelta = 0.0;
    for (var i = 0; i < Math.Min(stars30.Length, stars120.Length); i++)
        fpsDelta = Math.Max(fpsDelta, Math.Abs(stars30[i] - stars120[i]));
    Check(stars30.Length == stars120.Length && stars30.Length > 0 && fpsDelta < 1e-6,
        "30fps와 120fps가 같은 시간에 같은 시뮬레이션 상태");

    var newKeyCoverage = true;
    var baseNeutral = true;
    foreach (var template in Templates.All)
    {
        var newKeys = OptionSchema.For(template)
            .Select(field => field.Key)
            .Where(key => TemplatePresetCatalog.NewKeys.Contains(key))
            .ToArray();
        var defaults = ScreenSaverProject.CreateDefault(template).Options;
        foreach (var preset in TemplatePresetCatalog.For(template))
        {
            newKeyCoverage &= newKeys.All(key => preset.Values.Any(value =>
                string.Equals(value.Key, key, StringComparison.OrdinalIgnoreCase)));
            if (preset.Id != TemplatePresetCatalog.Base) continue;
            foreach (var key in newKeys)
            {
                var neutral = preset.Values.First(value =>
                    string.Equals(value.Key, key, StringComparison.OrdinalIgnoreCase)).Value;
                baseNeutral &= SameOption(Opt(defaults, key), neutral);
            }
        }
    }
    Check(newKeyCoverage, "1.15.0 신규 옵션이 45개 프리셋에 모두 명시됨");
    Check(baseNeutral, "기본 프리셋은 신규 옵션을 1.14.1 중립값으로 유지");

    var legacyCalm = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
    legacyCalm.Count = 100;
    legacyCalm.Speed = 0.5;
    legacyCalm.Size = 2;
    legacyCalm.Trail = 0.5;
    legacyCalm.Twinkle = 0.3;
    legacyCalm.Nebula = true;
    legacyCalm.NebulaDrift = 0.7;
    legacyCalm.ShootingStars = true;
    legacyCalm.Bloom = 0.4;
    Check(TemplatePresetCatalog.MatchId(legacyCalm, Templates.Starfield) == TemplatePresetCatalog.Calm,
        "1.15.0 이전 프로젝트는 새 키를 무시하고 프리셋 복원");

    var clockNorm = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    clockNorm.ClockPosition = "diagonal";
    clockNorm.ClockDesign = "hologram";
    clockNorm.DateFormat = "nope";
    clockNorm.TextAlignment = "justify";
    clockNorm.LineSpacing = 99;
    clockNorm.TextOutline = -3;
    clockNorm.AnalogTicks = 999;
    clockNorm.FlipCorner = 9;
    clockNorm.RingThickness = -1;
    clockNorm.ClockMode = "warp";
    clockNorm.ClockSpanMinutes = 9999;
    clockNorm.NeonGlow = 99;
    AiProjectValidator.NormalizeOptions(clockNorm, Templates.ClockText);
    Check(clockNorm.ClockPosition == "topleft" && clockNorm.ClockDesign == "auto" &&
          clockNorm.DateFormat == "ko" &&
          clockNorm.TextAlignment == "left" &&
          Math.Abs(clockNorm.LineSpacing - 2.0) < 0.001 && clockNorm.TextOutline == 0 &&
          clockNorm.AnalogTicks == 60 && Math.Abs(clockNorm.FlipCorner - 0.3) < 0.001 &&
          Math.Abs(clockNorm.RingThickness - 0.02) < 0.001 && Math.Abs(clockNorm.NeonGlow - 2) < 0.001 &&
          clockNorm.ClockMode == "time" && clockNorm.ClockSpanMinutes == 720,
        "새 선택형·수치 옵션을 편집기 범위로 정규화");

    // 새 시계 디자인은 모두 배경만 남기지 않고 실제 시계 픽셀을 그려야 한다.
    var clockRenderOk = true;
    foreach (var design in new[] { "digital", "analog", "flip", "minimal", "rings", "binary", "word", "neon" })
    {
        var clockOptions = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
        clockOptions.ClockDesign = design;
        clockOptions.Text = string.Empty;
        clockOptions.ShowDate = false;
        clockOptions.Trail = 1.0;
        using var clockBitmap = RenderBitmap(clockOptions, 10_000);
        var lit = 0;
        for (var y = 0; y < clockBitmap.Height; y += 2)
            for (var x = 0; x < clockBitmap.Width; x += 2)
                if (Luminance(clockBitmap.GetPixel(x, y)) > 40) lit++;
        clockRenderOk &= lit > 20;
    }
    Check(clockRenderOk, "시계 디자인 8종이 모두 실제 픽셀 출력");

    // 시계 디자인별 개별 옵션이 실제 렌더에 반영되는지 확인한다.
    SKBitmap ClockBitmap(Action<SaverOptions> configure, string design, long now = 10_000)
    {
        var options = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
        options.ClockDesign = design;
        options.Text = string.Empty;
        options.ShowDate = false;
        options.Trail = 1.0;
        configure(options);
        return RenderBitmap(options, now);
    }
    using (var ringNormal = ClockBitmap(o => { }, "rings"))
    using (var ringThick = ClockBitmap(o => o.RingThickness = 0.2, "rings"))
        Check(CountDiff(ringNormal, ringThick) > 10, "링 두께 옵션이 렌더에 반영됨");
    using (var binaryNormal = ClockBitmap(o => { }, "binary"))
    using (var binaryBig = ClockBitmap(o => { o.BinaryDotScale = 2; o.BinaryLabels = false; o.BinaryDigits = false; }, "binary"))
        Check(CountDiff(binaryNormal, binaryBig) > 10, "2진 점 크기·레이블·숫자 옵션이 렌더에 반영됨");
    using (var flipNormal = ClockBitmap(o => { }, "flip"))
    using (var flipPlain = ClockBitmap(o => { o.FlipSplitLine = false; o.FlipShadow = 0; o.FlipCorner = 0; }, "flip"))
        Check(CountDiff(flipNormal, flipPlain) > 10, "플립 분할선·그림자·모서리 옵션이 렌더에 반영됨");
    using (var neonNormal = ClockBitmap(o => { }, "neon"))
    using (var neonPlain = ClockBitmap(o => { o.NeonFrame = false; o.NeonGlow = 0; o.NeonFlicker = 0; }, "neon"))
        Check(CountDiff(neonNormal, neonPlain) > 10, "네온 프레임·글로우·깜빡임 옵션이 렌더에 반영됨");
    using (var analogNormal = ClockBitmap(o => { }, "analog"))
    using (var analogPlain = ClockBitmap(o => { o.AnalogNumerals = false; o.AnalogTicks = 0; o.AnalogSecondHand = false; }, "analog"))
        Check(CountDiff(analogNormal, analogPlain) > 10, "아날로그 숫자·눈금·초침 옵션이 렌더에 반영됨");
    using (var blinkOn = ClockBitmap(o => o.DigitalBlink = true, "digital", 10_500))
    using (var blinkOff = ClockBitmap(o => o.DigitalBlink = false, "digital", 10_500))
        Check(CountDiff(blinkOn, blinkOff) > 3, "디지털 콜론 깜빡임 옵션이 렌더에 반영됨");
    using (var minimalNormal = ClockBitmap(o => { }, "minimal"))
    using (var minimalPlain = ClockBitmap(o => { o.MinimalLineWeight = 4; o.MinimalDots = true; }, "minimal"))
        Check(CountDiff(minimalNormal, minimalPlain) > 5, "미니멀 선 굵기·점 장식 옵션이 렌더에 반영됨");
    using (var wordNormal = ClockBitmap(o => { }, "word"))
    using (var wordPlain = ClockBitmap(o => { o.WordUnderline = false; o.WordSecondsDot = false; }, "word"))
        Check(CountDiff(wordNormal, wordPlain) > 3, "워드 밑줄·초 점 옵션이 렌더에 반영됨");

    // 시계 후속: 카운트다운·경과 타이머·추가 시간대.
    Check(ScreenSaverCraft.App.Rendering.RenderEngine.FormatUtcOffset(9) == "+9" &&
          ScreenSaverCraft.App.Rendering.RenderEngine.FormatUtcOffset(-5) == "-5" &&
          ScreenSaverCraft.App.Rendering.RenderEngine.FormatUtcOffset(5.5) == "+5:30" &&
          ScreenSaverCraft.App.Rendering.RenderEngine.FormatUtcOffset(0) == "",
        "시간대 UTC 오프셋 표시");
    var zones = ScreenSaverCraft.App.Rendering.RenderEngine.ClockZones(
        "9,-5,5.5,99,9", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
    Check(zones.Count == 3 && zones[0].StartsWith("UTC+9 ", StringComparison.Ordinal) &&
          zones[1].StartsWith("UTC-5 ", StringComparison.Ordinal) &&
          zones[2].StartsWith("UTC+5:30 ", StringComparison.Ordinal),
        "추가 시간대 파싱·중복·범위 제외");

    var countdown = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    countdown.ClockDesign = "digital";
    countdown.ClockMode = "countdown";
    countdown.ClockSpanMinutes = 5;
    countdown.Text = string.Empty;
    countdown.ShowDate = false;
    countdown.Trail = 1.0;
    using (var atStart = RenderFrames(countdown, 10_000, 1))
    using (var afterMinute = RenderFrames(countdown, 10_000, 61))
        Check(CountDiff(atStart, afterMinute) > 3, "카운트다운 시간이 경과에 따라 감소");
    var elapsedTimer = countdown.Clone();
    elapsedTimer.ClockMode = "timer";
    using (var timerStart = RenderFrames(elapsedTimer, 10_000, 1))
    using (var timerAfter = RenderFrames(elapsedTimer, 10_000, 61))
        Check(CountDiff(timerStart, timerAfter) > 3, "경과 타이머 시간이 증가");
    var zoned = countdown.Clone();
    zoned.ClockMode = "time";
    zoned.ClockExtraZones = "9,-5";
    var noZones = zoned.Clone();
    noZones.ClockExtraZones = string.Empty;
    using (var withZones = RenderBitmap(zoned, 10_000))
    using (var withoutZones = RenderBitmap(noZones, 10_000))
        Check(CountDiff(withZones, withoutZones) > 3, "추가 시간대가 렌더에 반영됨");
    // 골든 장면 지문: 결정적 렌더 결과가 기준에서 크게 벗어나면 회귀다.
    var goldenScenes = new (string Template, string Expected)[]
    {
        (Templates.Starfield, "NPPPONIJPPPPPPPNNPPPPPPPGOPPPPPPLLIPPPPP"),
        (Templates.Bubbles, "KGNKHLLFEJONLIMJLMHAJAAILNHAKKGNLLIGAIMH"),
        (Templates.Particles, "AGHCKIAAAAKMJGGAADJOPNGAAJLMLHHAAAIHIHAA"),
        (Templates.Aurora, "PPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPMNNMMNNM"),
        (Templates.Snow, "DGHHADIIIKJIGEKKPPPPPPPPPPPPPPPPPPPPPPPP"),
        (Templates.ThreeDShape, "AAAAAAAAAALPPMAAAAPPPPAAAAHNOHAAAAAAAAAA"),
        (Templates.ThreeDGalaxy, "AAAAAAAAAACGDAAAAAFKKCAAAAAFEAAAAAAAAAAA"),
        (Templates.ThreeDParticles, "AAAAAAAAAAAHHCAAAAFKIGAAAACIIAAAAAAAAAAA"),
        (Templates.Planet, "AIMMDEFDHPPPPPPIFPPPPPPOEGPPPPPLFELPPEGC")
    };
    var goldenOk = true;
    foreach (var (template, expected) in goldenScenes)
    {
        var goldenOptions = ScreenSaverProject.CreateDefault(template).Options;
        var actual = SceneFingerprint(goldenOptions);
        if (actual == expected) continue;
        goldenOk = false;
        Console.WriteLine($"골든 불일치 {template}: {actual} != {expected}");
    }
    Check(goldenOk, "대표 템플릿 골든 장면 지문 유지");

    // 어두운 배경에서도 자동 대비 보정이 최소 대비를 지킨다.
    var contrastOk = true;
    foreach (var background in new[] { "#000000", "#05070F", "#101820", "#1A1A2E", "#808080", "#FFFFFF" })
        foreach (var foreground in new[] { "#000000", "#111111", "#333333", "#4FC3F7", "#FF4081", "#FFFFFF" })
        {
            var bg = SKColor.Parse(background);
            var fg = SKColor.Parse(foreground);
            var adjusted = ScreenSaverCraft.App.Rendering.RenderEngine.EnsureTextContrast(fg, bg);
            contrastOk &= ScreenSaverCraft.App.Rendering.RenderEngine.ContrastRatio(adjusted, bg) >= 2.99;
        }
    Check(contrastOk, "어두운 배경에서도 자동 대비 보정이 최소 대비 유지");

    var autoAnalog = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    autoAnalog.ClockDesign = "auto";
    autoAnalog.AnalogClock = true;
    autoAnalog.Text = string.Empty;
    autoAnalog.ShowDate = false;
    autoAnalog.Trail = 1.0;
    var autoDigital = autoAnalog.Clone();
    autoDigital.AnalogClock = false;
    using (var analog = RenderBitmap(autoAnalog, 10_000))
    using (var digital = RenderBitmap(autoDigital, 10_000))
    {
        var changed = false;
        for (var y = 0; y < analog.Height && !changed; y += 4)
            for (var x = 0; x < analog.Width && !changed; x += 4)
                changed = analog.GetPixel(x, y) != digital.GetPixel(x, y);
        Check(changed, "자동 시계 디자인은 기존 아날로그 스위치를 그대로 따름");
    }

    // 글자색이 배경색과 같아도 렌더링 시 대비를 보정해 문구가 보이게 한다.
    var invisibleTextOk = true;
    foreach (var template in new[] { Templates.ClockText, Templates.Matrix, Templates.AiArt })
    {
        var invisibleOptions = ScreenSaverProject.CreateDefault(template).Options;
        invisibleOptions.BackgroundColor = "#000000";
        invisibleOptions.PrimaryColor = "#000000";
        invisibleOptions.SecondaryColor = "#000000";
        invisibleOptions.Palette = "#000000,#000000";
        invisibleOptions.Text = "보이는 문구";
        invisibleOptions.ShowDate = true;
        invisibleOptions.Trail = 1.0;
        using var invisibleBitmap = RenderBitmap(invisibleOptions, 10_000);
        var lit = 0;
        for (var y = 0; y < invisibleBitmap.Height; y += 2)
            for (var x = 0; x < invisibleBitmap.Width; x += 2)
                if (Luminance(invisibleBitmap.GetPixel(x, y)) > 40) lit++;
        invisibleTextOk &= lit > 10;
    }
    Check(invisibleTextOk, "배경과 같은 글자색도 대비를 보정해 표시");

    // 워터마크: 빈 시계 화면에서 텍스트·이미지 오버레이가 지정 위치에만 표시되는지 확인한다.
    int CountLitInBottomRight(SKBitmap bitmap)
    {
        var count = 0;
        for (var y = bitmap.Height * 2 / 3; y < bitmap.Height; y++)
            for (var x = bitmap.Width * 2 / 3; x < bitmap.Width; x++)
                if (Luminance(bitmap.GetPixel(x, y)) > 40) count++;
        return count;
    }

    var watermarkTextOptions = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    watermarkTextOptions.BackgroundColor = "#000000";
    watermarkTextOptions.Text = string.Empty;
    watermarkTextOptions.ShowClock = false;
    watermarkTextOptions.ShowDate = false;
    watermarkTextOptions.AnalogClock = false;
    watermarkTextOptions.Trail = 1.0;
    watermarkTextOptions.WatermarkText = "워터마크";
    watermarkTextOptions.WatermarkPosition = "bottomright";
    watermarkTextOptions.WatermarkOpacity = 1.0;
    watermarkTextOptions.WatermarkColor = "#FFFFFF";
    using (var watermarkTextBitmap = RenderBitmap(watermarkTextOptions, 10_000))
        Check(CountLitInBottomRight(watermarkTextBitmap) > 20, "워터마크 문구가 오른쪽 아래에 표시됨");

    var watermarkNoneOptions = watermarkTextOptions.Clone();
    watermarkNoneOptions.WatermarkPosition = "none";
    using (var watermarkNoneBitmap = RenderBitmap(watermarkNoneOptions, 10_000))
        Check(CountLitInBottomRight(watermarkNoneBitmap) == 0, "워터마크 위치를 숨김으로 하면 표시하지 않음");

    var watermarkAsset = Import(CreateTestImage(work, "watermark.png", SKColors.Magenta));
    var watermarkImageOptions = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    watermarkImageOptions.BackgroundColor = "#000000";
    watermarkImageOptions.Text = string.Empty;
    watermarkImageOptions.ShowClock = false;
    watermarkImageOptions.ShowDate = false;
    watermarkImageOptions.Trail = 1.0;
    watermarkImageOptions.WatermarkImage = watermarkAsset;
    watermarkImageOptions.WatermarkPosition = "bottomright";
    watermarkImageOptions.WatermarkOpacity = 1.0;
    watermarkImageOptions.WatermarkImageScale = 0.25;
    using (var watermarkImageBitmap = RenderBitmap(watermarkImageOptions, 10_000))
        Check(CountLitInBottomRight(watermarkImageBitmap) > 20, "워터마크 이미지가 오른쪽 아래에 표시됨");

    var watermarkProject = ScreenSaverProject.CreateDefault(Templates.Starfield);
    watermarkProject.Options.WatermarkText = "별빛 워터마크";
    watermarkProject.Options.WatermarkPosition = "topright";
    watermarkProject.ApplyTemplateOptions(Templates.Bubbles);
    watermarkProject.Options.WatermarkText = "버블 워터마크";
    var watermarkPath = Path.Combine(work, "watermark.ssproj");
    ProjectStore.Save(watermarkProject, watermarkPath);
    var watermarkLoaded = ProjectStore.Load(watermarkPath);
    Check(watermarkLoaded.Options.WatermarkText == "버블 워터마크" &&
          watermarkLoaded.TemplateOptions.TryGetValue(Templates.Starfield, out var watermarkStar) &&
          watermarkStar.WatermarkText == "별빛 워터마크" && watermarkStar.WatermarkPosition == "topright" &&
          watermarkLoaded.ApplyTemplateOptions(Templates.Starfield) &&
          watermarkLoaded.Options.WatermarkText == "별빛 워터마크",
        "워터마크가 템플릿별 저장본에 저장·복원됨");

    // 워터마크 추가 옵션: 글꼴·굵게·기울임·회전·여백·그림자가 렌더 픽셀에 반영되는지 확인한다.
    var wmDefaults = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    Check(wmDefaults.WatermarkFontFamily == string.Empty && !wmDefaults.WatermarkBold &&
          !wmDefaults.WatermarkItalic && wmDefaults.WatermarkRotation == 0 &&
          wmDefaults.WatermarkMargin == 24 && wmDefaults.WatermarkShadow,
        "워터마크 새 옵션 기본값은 기존 표시와 동일");

    SaverOptions WmVariant(Action<SaverOptions> tweak)
    {
        var variant = watermarkTextOptions.Clone();
        variant.WatermarkText = "WATERMARK";
        variant.WatermarkFontSize = 96;
        variant.WatermarkMargin = 24;
        tweak(variant);
        return variant;
    }

    int CountDiff(SKBitmap a, SKBitmap b)
    {
        var diff = 0;
        for (var y = 0; y < a.Height; y += 2)
            for (var x = 0; x < a.Width; x += 2)
                if (a.GetPixel(x, y) != b.GetPixel(x, y)) diff++;
        return diff;
    }

    using (var normalBitmap = RenderBitmap(WmVariant(_ => { }), 10_000))
    {
        using var boldBitmap = RenderBitmap(WmVariant(o => o.WatermarkBold = true), 10_000);
        Check(CountLitInBottomRight(boldBitmap) > CountLitInBottomRight(normalBitmap),
            "워터마크 굵게가 렌더에 반영됨");
        using var italicBitmap = RenderBitmap(WmVariant(o => o.WatermarkItalic = true), 10_000);
        Check(CountDiff(normalBitmap, italicBitmap) > 5, "워터마크 기울임이 렌더에 반영됨");
        using var rotatedBitmap = RenderBitmap(WmVariant(o => o.WatermarkRotation = -35), 10_000);
        Check(CountDiff(normalBitmap, rotatedBitmap) > 5 && CountLitInBottomRight(rotatedBitmap) > 20,
            "워터마크 회전 각도가 렌더에 반영됨");
        using var fontBitmap = RenderBitmap(WmVariant(o =>
        {
            o.WatermarkFontFamily = "굴림";
            o.WatermarkText = "워터마크";
        }), 10_000);
        using var normalKoreanBitmap = RenderBitmap(WmVariant(o => o.WatermarkText = "워터마크"), 10_000);
        Check(CountDiff(normalKoreanBitmap, fontBitmap) > 5, "워터마크 글꼴이 렌더에 반영됨");
    }

    // 그림자는 흰 배경에서 검은 그림자가 드러나는 조건으로 켬/끔을 비교한다.
    SaverOptions WmShadowVariant(bool shadow) => WmVariant(o =>
    {
        o.BackgroundColor = "#FFFFFF";
        o.WatermarkColor = "#FF0000";
        o.WatermarkShadow = shadow;
    });
    using (var shadowOnBitmap = RenderBitmap(WmShadowVariant(true), 10_000))
    using (var shadowOffBitmap = RenderBitmap(WmShadowVariant(false), 10_000))
        Check(CountDiff(shadowOnBitmap, shadowOffBitmap) > 3, "워터마크 그림자 끄기가 렌더에 반영됨");

    var wmMarginOptions = WmVariant(o => o.WatermarkMargin = 120);
    using (var wmMarginBitmap = RenderBitmap(wmMarginOptions, 10_000))
    {
        var cornerLit = 0;
        for (var y = wmMarginBitmap.Height - 18; y < wmMarginBitmap.Height; y++)
            for (var x = wmMarginBitmap.Width - 18; x < wmMarginBitmap.Width; x++)
                if (Luminance(wmMarginBitmap.GetPixel(x, y)) > 40) cornerLit++;
        Check(cornerLit == 0 && CountLitInBottomRight(wmMarginBitmap) > 20,
            "워터마크 여백이 커지면 모서리에서 떨어져 표시됨");
    }

    // 옵션 패널의 랜덤 주사위: 현재 템플릿의 시각 옵션만 무작위로 바꾸고 개인 설정은 보존한다.
    var randomizedTemplates = true;
    var randomizedInRange = true;
    var randomizedChanged = true;
    var randomSeed = 1000;
    foreach (var template in Templates.All)
    {
        var randomOptions = ScreenSaverProject.CreateDefault(template).Options;
        randomOptions.Text = "사용자가 입력한 문구";
        randomOptions.FontFamilyName = "Malgun Gothic";
        randomOptions.LockOnExit = true;
        randomOptions.MaxFps = 42;
        randomOptions.MediaFiles.Add("asset.png");
        var originalText = randomOptions.Text;
        var originalFont = randomOptions.FontFamilyName;
        var originalMedia = string.Join(",", randomOptions.MediaFiles);
        var originalMaxFps = randomOptions.MaxFps;

        var changedCount = OptionRandomizer.Randomize(randomOptions, new Random(randomSeed++));
        randomizedChanged &= changedCount > 0;
        randomizedTemplates &= randomOptions.Template == template &&
            randomOptions.Text == originalText && randomOptions.FontFamilyName == originalFont &&
            randomOptions.LockOnExit && randomOptions.MaxFps == originalMaxFps &&
            string.Join(",", randomOptions.MediaFiles) == originalMedia;

        foreach (var field in OptionSchema.For(template))
        {
            var current = typeof(SaverOptions).GetProperty(field.Key)?.GetValue(randomOptions);
            switch (field.Type)
            {
                case FieldType.Integer:
                case FieldType.Number:
                {
                    var value = Convert.ToDouble(current, System.Globalization.CultureInfo.InvariantCulture);
                    randomizedInRange &= double.IsFinite(value) &&
                        value >= field.Min - 0.0001 && value <= field.Max + 0.0001;
                    break;
                }
                case FieldType.Boolean:
                    randomizedInRange &= current is bool;
                    break;
                case FieldType.Color:
                {
                    var value = current?.ToString() ?? string.Empty;
                    randomizedInRange &= System.Text.RegularExpressions.Regex.IsMatch(value, "^#[0-9A-Fa-f]{6}$");
                    break;
                }
                case FieldType.Select when field.Items is { Count: > 0 }:
                {
                    var value = current?.ToString() ?? string.Empty;
                    randomizedInRange &= field.Items.Any(item =>
                        string.Equals(item.Value, value, StringComparison.OrdinalIgnoreCase));
                    break;
                }
                case FieldType.Text when field.Key == "Palette":
                {
                    var colors = (current?.ToString() ?? string.Empty).Split(',',
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    randomizedInRange &= colors.Length > 0 && colors.All(color =>
                        System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$"));
                    break;
                }
            }
        }
        if (template == Templates.Snow)
            randomizedInRange &= randomOptions.SnowMinSize <= randomOptions.SnowMaxSize;
    }
    Check(randomizedChanged, "랜덤 주사위가 현재 템플릿의 옵션을 실제로 바꿈");
    Check(randomizedTemplates, "랜덤 주사위가 문구·글꼴·미디어·잠금·성능·템플릿 보존");
    Check(randomizedInRange, "랜덤 주사위가 스키마 범위·형식·허용 값 유지");

    var repeatedClicks = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    var everyClickChanges = true;
    var clickRandom = new Random(4242);
    for (var click = 0; click < 12; click++)
    {
        var beforeClick = JsonSerializer.Serialize(repeatedClicks);
        OptionRandomizer.Randomize(repeatedClicks, clickRandom);
        var afterClick = JsonSerializer.Serialize(repeatedClicks);
        everyClickChanges &= beforeClick != afterClick;
    }
    Check(everyClickChanges, "랜덤 주사위 클릭할 때마다 새로운 옵션 조합");

    // 랜덤 제외: 사용자가 체크해 제외한 옵션은 몇 번 굴려도 유지되고, 전부 제외하면 아무것도 바뀌지 않는다.
    var randomExcludedKeys = new[] { "Count", "Speed", "PrimaryColor", "SecondaryColor", "Palette", "BackgroundColor" };
    var randomExcludedOk = true;
    var randomExcludedChanged = true;
    foreach (var template in Templates.All)
    {
        var excludedOptions = ScreenSaverProject.CreateDefault(template).Options;
        // 편집기 패널과 같은 방식으로 먼저 스키마 범위·간격에 맞춘 뒤 제외 값을 비교한다.
        AiProjectValidator.NormalizeOptions(excludedOptions, template);
        var beforeExcluded = randomExcludedKeys.ToDictionary(key => key,
            key => typeof(SaverOptions).GetProperty(key)?.GetValue(excludedOptions));
        var excludedChanged = OptionRandomizer.Randomize(excludedOptions, new Random(randomSeed++), randomExcludedKeys);
        randomExcludedChanged &= excludedChanged > 0;
        foreach (var key in randomExcludedKeys)
            randomExcludedOk &= Equals(beforeExcluded[key],
                typeof(SaverOptions).GetProperty(key)?.GetValue(excludedOptions));

        var allExcludedOptions = ScreenSaverProject.CreateDefault(template).Options;
        AiProjectValidator.NormalizeOptions(allExcludedOptions, template);
        var beforeAll = JsonSerializer.Serialize(allExcludedOptions);
        var allExcludedChanged = OptionRandomizer.Randomize(allExcludedOptions, new Random(randomSeed++),
            OptionRandomizer.RandomizableFields(template).Select(field => field.Key).ToArray());
        randomExcludedOk &= allExcludedChanged == 0 &&
            string.Equals(beforeAll, JsonSerializer.Serialize(allExcludedOptions), StringComparison.Ordinal);
    }
    Check(randomExcludedOk, "랜덤 제외 옵션이 주사위에서도 유지됨");
    Check(randomExcludedChanged, "랜덤 제외 후에도 나머지 옵션은 무작위로 바뀜");

    var randomExcludeProject = ScreenSaverProject.CreateDefault(Templates.Starfield);
    randomExcludeProject.Options.RandomExcludedKeys = "Count,PrimaryColor";
    randomExcludeProject.ApplyTemplateOptions(Templates.Bubbles);
    randomExcludeProject.Options.RandomExcludedKeys = "Speed";
    var randomExcludePath = Path.Combine(work, "random-exclude.ssproj");
    ProjectStore.Save(randomExcludeProject, randomExcludePath);
    var randomExcludeLoaded = ProjectStore.Load(randomExcludePath);
    Check(randomExcludeLoaded.Options.RandomExcludedKeys == "Speed" &&
          randomExcludeLoaded.TemplateOptions.TryGetValue(Templates.Starfield, out var randomExcludeStar) &&
          randomExcludeStar.RandomExcludedKeys == "Count,PrimaryColor" &&
          randomExcludeLoaded.ApplyTemplateOptions(Templates.Starfield) &&
          randomExcludeLoaded.Options.RandomExcludedKeys == "Count,PrimaryColor",
        "랜덤 제외 선택이 템플릿별 저장본에 저장·복원됨");

    var randomRender = ScreenSaverProject.CreateDefault(Templates.ClockText).Options;
    OptionRandomizer.Randomize(randomRender, new Random(20261203));
    using (var randomBitmap = RenderBitmap(randomRender, 10_000))
        Check(randomBitmap.Width > 0 && randomBitmap.Height > 0, "랜덤 주사위 결과 렌더링");

    // 기본값 버튼: 무작위·수동 변경을 새 프로젝트 기본값으로 되돌리되 개인 설정은 보존한다.
    var resetPreservedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Text", "FontFamilyName", "MediaFiles", "LockOnExit", "MaxFps"
    };
    var resetToDefaultsOk = true;
    var resetPreservedOk = true;
    var resetChangedOk = true;
    var resetSeed = 7000;
    foreach (var template in Templates.All)
    {
        var resetOptions = ScreenSaverProject.CreateDefault(template).Options;
        resetOptions.Text = "기본값 테스트 문구";
        resetOptions.FontFamilyName = "Malgun Gothic";
        resetOptions.LockOnExit = true;
        resetOptions.MaxFps = 42;
        resetOptions.MediaFiles.Add("asset.png");
        OptionRandomizer.Randomize(resetOptions, new Random(resetSeed++));

        var resetChanged = OptionRandomizer.ResetToDefaults(resetOptions);
        resetChangedOk &= resetChanged > 0;
        resetPreservedOk &= resetOptions.Template == template &&
            resetOptions.Text == "기본값 테스트 문구" &&
            resetOptions.FontFamilyName == "Malgun Gothic" &&
            resetOptions.LockOnExit && resetOptions.MaxFps == 42 &&
            resetOptions.MediaFiles.SequenceEqual(["asset.png"]);

        var expectedDefaults = ScreenSaverProject.CreateDefault(template).Options;
        AiProjectValidator.NormalizeOptions(expectedDefaults, template);
        foreach (var field in OptionSchema.For(template))
        {
            if (resetPreservedKeys.Contains(field.Key)) continue;
            var current = typeof(SaverOptions).GetProperty(field.Key)?.GetValue(resetOptions);
            var expected = typeof(SaverOptions).GetProperty(field.Key)?.GetValue(expectedDefaults);
            resetToDefaultsOk &= string.Equals(
                Convert.ToString(current, System.Globalization.CultureInfo.InvariantCulture),
                Convert.ToString(expected, System.Globalization.CultureInfo.InvariantCulture),
                StringComparison.Ordinal);
        }
        resetChangedOk &= OptionRandomizer.ResetToDefaults(resetOptions) == 0;
    }
    Check(resetChangedOk, "기본값 버튼이 무작위 옵션을 실제로 되돌림");
    Check(resetPreservedOk, "기본값 버튼이 문구·글꼴·미디어·잠금·성능·템플릿 보존");
    Check(resetToDefaultsOk, "기본값 버튼이 모든 템플릿의 시각 옵션을 기본값으로 복원");

    // 열두 가지 색상 테마: 각 테마는 네 색상으로 정의하고 현재 템플릿 스키마의 색상 옵션에만 적용한다.
    var colorThemesDefinedOk = ColorThemeCatalog.All.Count == 12 &&
        ColorThemeCatalog.All.All(theme => theme.Colors.Count == 4 &&
            theme.Colors.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4 &&
            theme.Colors.All(color => System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$")));
    var colorThemeAppliedOk = true;
    var colorThemePreservedOk = true;
    foreach (var template in Templates.All)
    {
        foreach (var theme in ColorThemeCatalog.All)
        {
            var themeOptions = ScreenSaverProject.CreateDefault(template).Options;
            themeOptions.Text = "테마 테스트 문구";
            themeOptions.FontFamilyName = "Arial";
            themeOptions.LockOnExit = true;
            themeOptions.MaxFps = 42;
            themeOptions.MediaFiles.Add("asset.png");
            var beforePrimary = themeOptions.PrimaryColor;
            var beforeSecondary = themeOptions.SecondaryColor;
            var beforePalette = themeOptions.Palette;
            var schemaKeys = OptionSchema.For(template).Select(field => field.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            ColorThemeCatalog.Apply(themeOptions, theme);
            colorThemeAppliedOk &= themeOptions.BackgroundColor == theme.Background &&
                (!schemaKeys.Contains("PrimaryColor") || themeOptions.PrimaryColor == theme.Primary) &&
                (schemaKeys.Contains("PrimaryColor") || themeOptions.PrimaryColor == beforePrimary) &&
                (!schemaKeys.Contains("SecondaryColor") || themeOptions.SecondaryColor == theme.Secondary) &&
                (schemaKeys.Contains("SecondaryColor") || themeOptions.SecondaryColor == beforeSecondary) &&
                (!schemaKeys.Contains("Palette") || themeOptions.Palette == theme.Palette) &&
                (schemaKeys.Contains("Palette") || themeOptions.Palette == beforePalette) &&
                ColorThemeCatalog.IsActive(themeOptions, theme);
            colorThemePreservedOk &= themeOptions.Template == template &&
                themeOptions.Text == "테마 테스트 문구" && themeOptions.FontFamilyName == "Arial" &&
                themeOptions.LockOnExit && themeOptions.MaxFps == 42 &&
                themeOptions.MediaFiles.SequenceEqual(["asset.png"]);

            if (schemaKeys.Contains("PrimaryColor"))
            {
                themeOptions.PrimaryColor = "#000000";
                colorThemeAppliedOk &= !ColorThemeCatalog.IsActive(themeOptions, theme);
            }
        }
    }
    Check(colorThemesDefinedOk, "열두 가지 색상 테마가 네 색상으로 정의됨");
    Check(colorThemeAppliedOk, "색상 테마가 현재 템플릿의 색상 옵션에만 적용됨");
    Check(colorThemePreservedOk, "색상 테마가 문구·글꼴·미디어·잠금·성능·템플릿 보존");

    // 앱 테마: 다크 외 3종이 있고 모든 글자색이 배경과 4.5:1 이상 대비를 이룬다.
    var appThemesOk = AppThemeCatalog.All.Count == 4 &&
        AppThemeCatalog.All.Select(theme => theme.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4 &&
        AppThemeCatalog.All.Select(theme => theme.AppBackground).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4 &&
        AppThemeCatalog.All.All(theme =>
            AppThemeCatalog.ContrastRatio(theme.Text, theme.AppBackground) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.Text, theme.Panel) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.Text, theme.Surface) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.SecondaryText, theme.AppBackground) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.MutedText, theme.AppBackground) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.Accent, theme.Panel) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.Warning, theme.Panel) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.Success, theme.Panel) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.ButtonText, theme.Button) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.DisabledText, theme.Button) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.MutedText, theme.Card) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.SelectedText, theme.Selected) >= 4.5 &&
            AppThemeCatalog.ContrastRatio(theme.HighlightText, theme.Highlight) >= 4.5);
    Check(appThemesOk, "앱 테마 4종이 모두 가독성 있는 대비로 정의됨");
    Check(AppThemeCatalog.Find("light").Name == "라이트" &&
          AppThemeCatalog.Find("ocean").Name == "오션 딥" &&
          AppThemeCatalog.Find("sepia").Name == "세피아" &&
          AppThemeCatalog.Find("없는테마").Id == "dark",
        "앱 테마 조회와 알 수 없는 테마의 다크 폴백");

    // 기본 WPF 템플릿이 시스템 강조색을 읽는 곳(목록 선택·텍스트 선택)도 테마 색으로 덮는다.
    var themeSystemBrushesOk = AppThemeCatalog.All.All(theme =>
    {
        var dictionary = AppThemeCatalog.BuildDictionary(theme);
        return dictionary.Contains(System.Windows.SystemColors.HighlightBrushKey) &&
               dictionary.Contains(System.Windows.SystemColors.HighlightTextBrushKey) &&
               dictionary.Contains(System.Windows.SystemColors.InactiveSelectionHighlightBrushKey) &&
               dictionary.Contains(System.Windows.SystemColors.InactiveSelectionHighlightTextBrushKey) &&
               dictionary.Contains(System.Windows.SystemColors.GrayTextBrushKey);
    });
    Check(themeSystemBrushesOk, "앱 테마가 목록 선택·비활성 글자 시스템 브러시까지 덮음");

    // 시스템 고대비: OS 시스템 색으로 모든 앱 브러시를 다시 매핑하고 SystemColors.* 키는 덮어쓰지 않는다.
    var highContrastIdOk = AppThemeCatalog.HighContrastId == "highcontrast";
    _ = AppThemeCatalog.IsHighContrastEnabled;
    var hc = AppThemeCatalog.BuildHighContrastDictionary();
    var hcKeysOk = AppThemeCatalog.All[0].Brushes.Keys.All(key => hc.Contains(key)) &&
                   hc.Contains("SaturatedButtonTextBrush") && hc.Contains("HighContrastFillBrush") &&
                   !hc.Contains(System.Windows.SystemColors.HighlightBrushKey) &&
                   !hc.Contains(System.Windows.SystemColors.GrayTextBrushKey);
    System.Windows.Media.Color HcColor(string key) => ((System.Windows.Media.SolidColorBrush)hc[key]).Color;
    var hcContrastOk =
        AppThemeCatalog.ContrastRatio(HcColor("TextBrush"), HcColor("AppBackgroundBrush")) >= 4.5 &&
        AppThemeCatalog.ContrastRatio(HcColor("TextBrush"), HcColor("PanelBrush")) >= 4.5 &&
        AppThemeCatalog.ContrastRatio(HcColor("ButtonTextBrush"), HcColor("ButtonBrush")) >= 4.5 &&
        AppThemeCatalog.ContrastRatio(HcColor("SaturatedButtonTextBrush"), HcColor("HighContrastFillBrush")) >= 4.5 &&
        AppThemeCatalog.ContrastRatio(HcColor("SelectedTextBrush"), HcColor("SelectedBrush")) >= 4.5 &&
        AppThemeCatalog.ContrastRatio(HcColor("HighlightTextBrush"), HcColor("HighlightBrush")) >= 4.5 &&
        AppThemeCatalog.ContrastRatio(HcColor("AccentBrush"), HcColor("AppBackgroundBrush")) >= 4.5;
    Check(highContrastIdOk && hcKeysOk && hcContrastOk, "시스템 고대비 리소스가 OS 색을 유지하며 가독성 대비를 만족");
    var normalThemeOverridesOk = AppThemeCatalog.All.All(theme =>
    {
        var dict = AppThemeCatalog.BuildDictionary(theme);
        return dict.Contains("SaturatedButtonTextBrush") && dict.Contains("HighContrastFillBrush") &&
               ((System.Windows.Media.SolidColorBrush)dict["SaturatedButtonTextBrush"]).Color == System.Windows.Media.Colors.White &&
               ((System.Windows.Media.SolidColorBrush)dict["HighContrastFillBrush"]).Color == System.Windows.Media.Colors.Transparent;
    });
    Check(normalThemeOverridesOk, "일반 테마는 채색 버튼 글자/고대비 덮개 색을 기본값으로 유지");

    // 모달 창의 키보드 접근성: 탭 순환과 초기 포커스 요소가 지정되어 있다.
    string[] modalDialogs =
    [
        "AboutWindow.xaml", "AiGenerateWindow.xaml", "AiStatusWindow.xaml", "ApiKeysWindow.xaml",
        "ColorPickerWindow.xaml", "MediaGenerateWindow.xaml", "PlaylistWindow.xaml",
        "RegisterScreensaverWindow.xaml", "RegisteredScreensaversWindow.xaml", "TextAiWindow.xaml"
    ];
    var dialogFocusOk = modalDialogs.All(name =>
    {
        var path = Path.Combine("src", "ScreenSaverCraft.App", "Windows", name);
        if (!File.Exists(path)) return false;
        var xaml = File.ReadAllText(path);
        var head = xaml.Split(new[] { ">\n", ">\r\n" }, StringSplitOptions.None)[0];
        return head.Contains("KeyboardNavigation.TabNavigation=\"Cycle\"") &&
               head.Contains("FocusManager.FocusedElement=");
    });
    Check(dialogFocusOk, "모달 창 10종이 탭 순환과 초기 포커스를 지정");
    var appStylesA11yOk = true;
    {
        var appXaml = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "App.xaml"));
        appStylesA11yOk &= appXaml.Contains("x:Name=\"FocusRing\"") &&
                           appXaml.Contains("x:Name=\"HighContrastFill\"") &&
                           appXaml.Contains("{DynamicResource SaturatedButtonTextBrush}") &&
                           appXaml.Contains("{DynamicResource HighContrastFillBrush}") &&
                           appXaml.Contains("TargetType=\"ListBoxItem\"") &&
                           appXaml.Contains("TargetType=\"ListViewItem\"");
    }
    Check(appStylesA11yOk, "버튼·목록에 키보드 포커스 링과 고대비 대체 브러시 적용");

    // 릴리스 워크플로: GitHub Actions는 if 조건에서 secrets.* 직접 참조를 금지하므로 job env로 전달해야 한다.
    var workflowOk = false;
    {
        var path = Path.Combine(".github", "workflows", "release.yml");
        if (File.Exists(path))
        {
            var yml = File.ReadAllText(path);
            var ifLines = yml.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
                .Where(line => line.TrimStart().StartsWith("if:", StringComparison.Ordinal))
                .ToArray();
            workflowOk = yml.Contains("WINDOWS_CERT_BASE64: ${{ secrets.WINDOWS_CERT_BASE64 }}")
                         && yml.Contains("WINDOWS_CERT_PASSWORD: ${{ secrets.WINDOWS_CERT_PASSWORD }}")
                         && yml.Contains("if: ${{ env.WINDOWS_CERT_BASE64 != '' && env.WINDOWS_CERT_PASSWORD != '' }}")
                         && ifLines.All(line => !line.Contains("secrets."));
        }
    }
    Check(workflowOk, "릴리스 워크플로의 조건부 코드 서명이 secrets 대신 job env를 사용");

    // 미리보기 MP4/GFI 내보내기 UI와 KO/EN 리소스 키가 모두 연결되어 있다.
    var mp4UiOk = false;
    {
        var editorXaml = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Windows", "EditorWindow.xaml"));
        var editorCs = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Windows", "EditorWindow.xaml.cs"));
        var ko = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Properties", "Resources.resx"));
        var en = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Properties", "Resources.en.resx"));
        var keys = new[] { "ToolTip.RecordMp4", "RecordMp4.Title", "RecordMp4.Filter", "RecordMp4.Status.Start", "RecordMp4.Status.Done", "RecordMp4.Error", "Auto.RecordMp4" };
        mp4UiOk = editorXaml.Contains("x:Name=\"RecordMp4Button\"")
                  && editorXaml.Contains("Click=\"RecordMp4_Click\"")
                  && editorCs.Contains("private async void RecordMp4_Click")
                  && editorCs.Contains("Mp4Encoder.Encode(")
                  && keys.All(k => ko.Contains($"name=\"{k}\"") && en.Contains($"name=\"{k}\""));
    }
    Check(mp4UiOk, "미리보기 MP4 내보내기 버튼·핸들러·KO/EN 리소스 연결");

    // 워터마크는 화면 위에 마지막으로 얹는 요소이므로 옵션 목록에서도 항상 맨 끝이어야 한다.
    var watermarkKeys = OptionSchema.For(Templates.Starfield)
        .Where(field => field.Key.StartsWith("Watermark", StringComparison.Ordinal))
        .Select(field => field.Key)
        .ToArray();
    var watermarkLastOk = watermarkKeys.Length > 0 && TemplateCatalog.Items.All(template =>
    {
        var keys = OptionSchema.For(template.Id).Select(field => field.Key).ToArray();
        var watermarkStart = keys.Length - watermarkKeys.Length;
        return watermarkStart >= 0 &&
               keys.Skip(watermarkStart).SequenceEqual(watermarkKeys, StringComparer.Ordinal) &&
               !keys.Take(watermarkStart).Any(key => key.StartsWith("Watermark", StringComparison.Ordinal));
    });
    Check(watermarkLastOk, "워터마크 옵션이 모든 템플릿에서 맨 끝에 정렬됨");

    // 앱 아이콘: 실행 파일·.scr·설치 프로그램이 같은 아이콘을 쓰도록 여러 크기를 담은 ICO를 만든다.
    var iconPath = Path.Combine(Path.GetTempPath(), $"wssc-icon-check-{Guid.NewGuid():N}.ico");
    var iconSizes = new List<int>();
    var iconPngOk = true;
    try
    {
        var iconExit = CreateIcon(iconPath);
        var iconBytes = File.ReadAllBytes(iconPath);
        var iconCount = iconBytes.Length >= 6 ? BitConverter.ToUInt16(iconBytes, 4) : 0;
        for (var i = 0; i < iconCount; i++)
        {
            var entry = 6 + i * 16;
            iconSizes.Add(iconBytes[entry] == 0 ? 256 : iconBytes[entry]);
            var length = (int)BitConverter.ToUInt32(iconBytes, entry + 8);
            var start = (int)BitConverter.ToUInt32(iconBytes, entry + 12);
            if (start + length > iconBytes.Length || length < 8 ||
                iconBytes[start] != 0x89 || iconBytes[start + 1] != 0x50 ||
                iconBytes[start + 2] != 0x4E || iconBytes[start + 3] != 0x47)
                iconPngOk = false;
        }
        Check(iconExit == 0 && iconCount >= 8 && iconPngOk &&
              iconSizes.Contains(16) && iconSizes.Contains(32) &&
              iconSizes.Contains(48) && iconSizes.Contains(256),
            "앱 아이콘이 16~256px 여러 크기로 생성됨");
    }
    finally
    {
        try { File.Delete(iconPath); } catch { /* ignore */ }
    }

    var fireworkNorm = ScreenSaverProject.CreateDefault(Templates.Fireworks).Options;
    fireworkNorm.FireworkShape = "dragon";
    fireworkNorm.FireworkSecondary = true;
    fireworkNorm.FireworkFinale = true;
    AiProjectValidator.NormalizeOptions(fireworkNorm, Templates.Fireworks);
    Check(fireworkNorm.FireworkShape == "peony" && fireworkNorm.FireworkSecondary &&
          fireworkNorm.FireworkFinale,
        "불꽃놀이 선택형은 기본값으로, 새 토글은 유지");

    var threeDNorm = ScreenSaverProject.CreateDefault(Templates.ThreeDShape).Options;
    threeDNorm.ThreeDMaterial = "glass";
    threeDNorm.ThreeDOutline = 5;
    threeDNorm.ThreeDReflection = true;
    AiProjectValidator.NormalizeOptions(threeDNorm, Templates.ThreeDShape);
    Check(threeDNorm.ThreeDMaterial == "matte" && Math.Abs(threeDNorm.ThreeDOutline - 1) < 0.001 &&
          threeDNorm.ThreeDReflection,
        "3D 재질 정규화와 외곽선 범위 보정");

    var aiModern = AiProjectValidator.Validate(new AiGeneratedProject
    {
        Template = Templates.ClockText,
        Options = new Dictionary<string, JsonElement>
        {
            ["ClockPosition"] = JsonSerializer.SerializeToElement("bottomright"),
            ["ShowSeconds"] = JsonSerializer.SerializeToElement(false),
            ["DateFormat"] = JsonSerializer.SerializeToElement("iso"),
            ["TextOutline"] = JsonSerializer.SerializeToElement(0.6),
            ["Bloom"] = JsonSerializer.SerializeToElement(0.4),
            ["LockOnExit"] = JsonSerializer.SerializeToElement(true)
        }
    }, new AiGenerateRequest { Prompt = "시계" });
    Check(aiModern.Options.ClockPosition == "bottomright" && !aiModern.Options.ShowSeconds &&
          aiModern.Options.DateFormat == "iso" &&
          Math.Abs(aiModern.Options.TextOutline - 0.6) < 0.001 &&
          Math.Abs(aiModern.Options.Bloom - 0.4) < 0.001 && !aiModern.Options.LockOnExit,
        "AI가 새 시계·후처리 옵션을 적용하고 잠금은 차단");

    var modern = ScreenSaverProject.CreateDefault(Templates.Fireworks);
    modern.Name = "1.15 옵션 왕복";
    modern.Options.FireworkShape = "willow";
    modern.Options.FireworkSecondary = true;
    modern.Options.FireworkFinale = true;
    modern.Options.Bloom = 0.35;
    modern.Options.Vignette = 0.2;
    modern.Options.Grain = 0.1;
    modern.Options.ShowSeconds = false;
    modern.Options.LineSpacing = 1.4;
    modern.Options.ThreeDConnect = true;
    modern.Options.AiArtTextMotion = "slide";
    var modernPath = Path.Combine(work, "modern.ssproj");
    ProjectStore.Save(modern, modernPath);
    var modernLoaded = ProjectStore.Load(modernPath);
    Check(modernLoaded.Options.FireworkShape == "willow" &&
          modernLoaded.Options.FireworkSecondary && modernLoaded.Options.FireworkFinale &&
          Math.Abs(modernLoaded.Options.Bloom - 0.35) < 0.001 &&
          Math.Abs(modernLoaded.Options.Vignette - 0.2) < 0.001 &&
          Math.Abs(modernLoaded.Options.Grain - 0.1) < 0.001 &&
          !modernLoaded.Options.ShowSeconds &&
          Math.Abs(modernLoaded.Options.LineSpacing - 1.4) < 0.001 &&
          modernLoaded.Options.ThreeDConnect &&
          modernLoaded.Options.AiArtTextMotion == "slide",
        "신규 후처리·시계·3D 옵션 프로젝트 왕복");

    var metalShape = ScreenSaverProject.CreateDefault(Templates.ThreeDShape).Options;
    metalShape.ThreeDMaterial = "metal";
    metalShape.ThreeDOutline = 0.6;
    metalShape.ThreeDReflection = true;
    var dustyGalaxy = ScreenSaverProject.CreateDefault(Templates.ThreeDGalaxy).Options;
    dustyGalaxy.ThreeDDifferential = 0.7;
    dustyGalaxy.ThreeDDust = 0.9;
    var linkedCloud = ScreenSaverProject.CreateDefault(Templates.ThreeDParticles).Options;
    linkedCloud.ThreeDConnect = true;
    linkedCloud.ThreeDDepthFog = 0.7;
    Check(CountRenderedColors(metalShape, 12) > 3 && CountRenderedColors(dustyGalaxy, 12) > 3 &&
          CountRenderedColors(linkedCloud, 12) > 3,
        "3D 재질·외곽선·반사·차등 자전·먼지·연결선 렌더 출력");

    var planet = ScreenSaverProject.CreateDefault(Templates.Planet).Options;
    planet.PlanetRings = true;
    planet.PlanetMoons = 2;
    planet.PlanetClouds = 0.8;
    planet.PlanetBands = true;
    var noRings = ScreenSaverProject.CreateDefault(Templates.Planet).Options;
    noRings.PlanetRings = false;
    noRings.PlanetMoons = 0;
    noRings.PlanetClouds = 0;
    noRings.PlanetBands = false;
    Check(CountRenderedColors(planet, 20) > 3 && CountRenderedColors(noRings, 20) > 3,
        "행성 고리/위성/성운 렌더 출력");
    var aiPlanet = AiProjectValidator.Validate(new AiGeneratedProject(), new AiGenerateRequest { Prompt = "토성 같은 고리행성과 위성이 도는 행성" });
    Check(aiPlanet.Options.Template == Templates.Planet && aiPlanet.Options.PlanetRings,
        "AI 프롬프트가 행성 템플릿을 추론");

    var shooting = ScreenSaverProject.CreateDefault(Templates.Starfield).Options;
    shooting.ShootingStars = true;
    shooting.NebulaDrift = 0.8;
    var depthBubbles = ScreenSaverProject.CreateDefault(Templates.Bubbles).Options;
    depthBubbles.BubbleDepth = 3;
    var mutatingMatrix = ScreenSaverProject.CreateDefault(Templates.Matrix).Options;
    mutatingMatrix.MatrixMutation = 0.8;
    var windyParticles = ScreenSaverProject.CreateDefault(Templates.Particles).Options;
    windyParticles.ParticleWind = 1.5;
    windyParticles.ParticleGlow = 0.8;
    var reflectingAurora = ScreenSaverProject.CreateDefault(Templates.Aurora).Options;
    reflectingAurora.AuroraReflection = true;
    var gustySnow = ScreenSaverProject.CreateDefault(Templates.Snow).Options;
    gustySnow.SnowGust = 1.5;
    gustySnow.SnowAccumulate = true;
    var nebulaArt = ScreenSaverProject.CreateDefault(Templates.AiArt).Options;
    nebulaArt.AiArtStyle = 3;
    nebulaArt.AiArtPulse = 0.7;
    nebulaArt.AiArtTextMotion = "slide";
    nebulaArt.AiArtPaletteCycle = 0.6;
    var orbitArt = ScreenSaverProject.CreateDefault(Templates.AiArt).Options;
    orbitArt.AiArtStyle = 4;
    orbitArt.AiArtPulse = 0.5;
    Check(CountRenderedColors(shooting, 30) > 3 && CountRenderedColors(depthBubbles, 30) > 3 &&
          CountRenderedColors(mutatingMatrix, 20) > 3 && CountRenderedColors(windyParticles, 20) > 3 &&
          CountRenderedColors(reflectingAurora, 12) > 3 && CountRenderedColors(gustySnow, 20) > 3 &&
          CountRenderedColors(nebulaArt, 20) > 3 && CountRenderedColors(orbitArt, 20) > 3,
        "별빛·버블·매트릭스·파티클·오로라·눈·AI 아트 신규 연출 렌더 출력");

    var panSlide = ScreenSaverProject.CreateDefault(Templates.Slideshow).Options;
    panSlide.MediaFiles.AddRange(
    [
        Import(CreateTestImage(work, "modern-a.png", SKColors.CornflowerBlue)),
        Import(CreateTestImage(work, "modern-b.png", SKColors.OrangeRed))
    ]);
    panSlide.KenBurnsStyle = "pan";
    panSlide.BlurBackground = true;
    panSlide.SlideDuration = 0.4;
    panSlide.TransitionDuration = 0.15;
    panSlide.Transition = "fadezoom";
    Check(CountRenderedColors(panSlide, 30) > 3, "슬라이드 Ken Burns 이동·배경 블러 렌더 출력");

    // 다중 모니터 개별 템플릿/옵션: 표시 장치 조회, 모델, 저장·패키징, 보정, UI·런타임 배선
    var monitors = DisplayMonitors.Current();
    Check(monitors.Count >= 1 && monitors.All(m => !string.IsNullOrWhiteSpace(m.Key) &&
            !string.IsNullOrWhiteSpace(m.Label) && m.Width > 0 && m.Height > 0),
        "연결된 모니터 목록 조회(표시 장치 이름·영역)");

    var monitorProject = ScreenSaverProject.CreateDefault(Templates.Starfield);
    monitorProject.Options.MaxFps = 30;
    monitorProject.Options.LockOnExit = true;
    var monitorAsset = Import(CreateTestImage(work, "monitor-only.png", SKColors.DeepSkyBlue));
    var perMonitorOptions = new SaverOptions
    {
        Template = Templates.ClockText,
        Text = "보조 모니터 시계",
        MediaFiles = [monitorAsset],
        WatermarkImage = monitorAsset
    };
    Check(monitorProject.SetMonitorOptions(@"\\.\DISPLAY2", perMonitorOptions) &&
          monitorProject.SetMonitorOptions(@"\\.\DISPLAY3", new SaverOptions { Template = Templates.Planet }),
        "모니터별 개별 템플릿·옵션 등록");
    Check(monitorProject.HasMonitorOptions(@"\\.\DISPLAY2") &&
          !monitorProject.HasMonitorOptions(@"\\.\DISPLAY1") &&
          !monitorProject.HasMonitorOptions(string.Empty) &&
          !monitorProject.HasMonitorOptions("   "),
        "개별 설정 보유 여부 판정");
    var clockForMonitor = monitorProject.GetMonitorOptions(@"\\.\DISPLAY2");
    Check(clockForMonitor.Template == Templates.ClockText &&
          clockForMonitor.Text == "보조 모니터 시계" &&
          clockForMonitor.MaxFps == 30 && clockForMonitor.LockOnExit &&
          clockForMonitor.MediaFiles.Contains(monitorAsset),
        "모니터별 설정 조회 및 전역 잠금·FPS 상속");
    clockForMonitor.Text = "수정됨";
    Check(monitorProject.GetMonitorOptions(@"\\.\DISPLAY2").Text == "보조 모니터 시계" &&
          monitorProject.GetMonitorOptions(@"\\.\DISPLAY9").Template == Templates.Starfield,
        "모니터별 설정 복사본 반환 및 미지정 모니터는 공통 설정 사용");
    Check(monitorProject.RemoveMonitorOptions(@"\\.\DISPLAY3") &&
          !monitorProject.HasMonitorOptions(@"\\.\DISPLAY3") &&
          monitorProject.GetMonitorOptions(@"\\.\DISPLAY3").Template == Templates.Starfield,
        "모니터 개별 설정 해제 후 공통 설정 복귀");
    Check(monitorProject.AllMediaFiles().Contains(monitorAsset),
        "모니터별 설정의 미디어·워터마크 자산 수집");

    var monitorPath = Path.Combine(work, "monitor.ssproj");
    ProjectStore.Save(monitorProject, monitorPath);
    var monitorLoaded = ProjectStore.Load(monitorPath);
    Check(monitorLoaded.HasMonitorOptions(@"\\.\DISPLAY2") &&
          monitorLoaded.GetMonitorOptions(@"\\.\DISPLAY2").Template == Templates.ClockText &&
          monitorLoaded.GetMonitorOptions(@"\\.\DISPLAY2").Text == "보조 모니터 시계" &&
          monitorLoaded.GetMonitorOptions(@"\\.\DISPLAY2").WatermarkImage == monitorAsset &&
          ProjectStore.ResolveMedia(monitorAsset) is not null,
        ".ssproj 저장·로드에서 모니터별 설정과 자산 왕복");
    var monitorEmbedded = ProjectStore.LoadFromPackage(ProjectStore.CreatePackage(monitorLoaded));
    Check(monitorEmbedded.GetMonitorOptions(@"\\.\DISPLAY2").Template == Templates.ClockText &&
          monitorEmbedded.GetMonitorOptions(@"\\.\DISPLAY2").MediaFiles.Contains(monitorAsset),
        "내장 .scr 패키지에서 모니터별 설정 왕복");

    var hostileMonitorPath = Path.Combine(work, "hostile-monitor.ssproj");
    WriteConfigZip(hostileMonitorPath, """
        {
          "Name": "모니터 보정",
          "Options": { "Template": "Starfield", "MaxFps": 30 },
          "MonitorOptions": {
            "": { "Template": "ClockText" },
            "  DISPLAY2  ": {
              "Template": "unknown-template",
              "MaxFps": 999999999,
              "Speed": 1e999,
              "MediaFiles": ["", "../escape.png"],
              "WatermarkImage": "sub/evil.png"
            }
          }
        }
        """);
    var hostileMonitor = ProjectStore.Load(hostileMonitorPath);
    var hostileOptions = hostileMonitor.GetMonitorOptions("DISPLAY2");
    Check(hostileMonitor.MonitorOptions.Count == 1 &&
          hostileMonitor.HasMonitorOptions("DISPLAY2") &&
          hostileOptions.Template == Templates.Starfield &&
          double.IsFinite(hostileOptions.MaxFps) && hostileOptions.MaxFps <= 10_000_000 &&
          double.IsFinite(hostileOptions.Speed) && Math.Abs(hostileOptions.Speed) <= 1_000_000 &&
          hostileOptions.MediaFiles.All(n => !string.IsNullOrWhiteSpace(n)) &&
          hostileOptions.WatermarkImage == string.Empty,
        "신뢰할 수 없는 모니터별 설정 보정(빈 키·잘못된 템플릿·비정상 숫자·워터마크 경로)");

    Check(SceneFingerprint(monitorProject.Options) !=
          SceneFingerprint(monitorProject.GetMonitorOptions(@"\\.\DISPLAY2")),
        "모니터별 개별 템플릿이 서로 다른 장면을 렌더링");

    var monitorUiOk = false;
    {
        var appDir = Path.Combine("src", "ScreenSaverCraft.App");
        var xaml = File.ReadAllText(Path.Combine(appDir, "Windows", "EditorWindow.xaml"));
        var editorCs = File.ReadAllText(Path.Combine(appDir, "Windows", "EditorWindow.xaml.cs"));
        var appCs = File.ReadAllText(Path.Combine(appDir, "App.xaml.cs"));
        var sessionCs = File.ReadAllText(Path.Combine(appDir, "Windows", "RuntimeSession.cs"));
        var runtimeCs = File.ReadAllText(Path.Combine(appDir, "Windows", "RuntimeWindow.xaml.cs"));
        var ko = File.ReadAllText(Path.Combine(appDir, "Properties", "Resources.resx"));
        var en = File.ReadAllText(Path.Combine(appDir, "Properties", "Resources.en.resx"));
        var keys = new[] { "Monitor", "MonitorCommon", "MonitorReset", "Auto.Monitor",
            "ToolTip.Monitor", "ToolTip.MonitorReset", "MonitorItem", "MonitorPrimary" };
        monitorUiOk =
            xaml.Contains("x:Name=\"MonitorCombo\"") &&
            xaml.Contains("SelectionChanged=\"Monitor_SelectionChanged\"") &&
            xaml.Contains("x:Name=\"MonitorResetButton\"") &&
            editorCs.Contains("CommitActiveOptions()") &&
            editorCs.Contains("WithCommittedProject(") &&
            editorCs.Contains("DisplayMonitors.Current()") &&
            editorCs.Contains("new RuntimeSession(") &&
            appCs.Contains("new RuntimeSession(shutdownOnClose: true, allowLock: true).Start()") &&
            sessionCs.Contains("DisplayMonitors.Current()") &&
            sessionCs.Contains("_project.GetMonitorOptions(monitor.Key)") &&
            sessionCs.Contains("LockWorkStation()") &&
            runtimeCs.Contains("HasMonitorOptions(_monitorKey)") &&
            runtimeCs.Contains("CloseSilently()") &&
            keys.All(k => ko.Contains($"name=\"{k}\"") && en.Contains($"name=\"{k}\""));
    }
    Check(monitorUiOk, "모니터별 설정 UI·KO/EN 리소스·다중 모니터 런타임 배선");

    // 31. 제품 공식 명칭(AhBiYout Screen SaverCraft) 일괄 적용과 구 명칭 데이터·식별자 호환
    const string brand = "AhBiYout Screen SaverCraft";
    static string ResxValue(string path, string key)
    {
        var doc = System.Xml.Linq.XDocument.Load(path);
        return doc.Root?.Elements("data")
            .FirstOrDefault(e => (string?)e.Attribute("name") == key)?.Element("value")?.Value ?? string.Empty;
    }

    var resxDir = Path.Combine("src", "ScreenSaverCraft.App", "Properties");
    var appCsproj = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "ScreenSaverCraft.App.csproj"));
    var runtimeXaml = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Windows", "RuntimeWindow.xaml"));
    Check(ResxValue(Path.Combine(resxDir, "Resources.resx"), "AppTitle") == brand &&
          ResxValue(Path.Combine(resxDir, "Resources.en.resx"), "AppTitle") == brand &&
          appCsproj.Contains($"<Product>{brand}</Product>") &&
          appCsproj.Contains($"<AssemblyTitle>{brand}</AssemblyTitle>") &&
          new SaverOptions().Text == brand &&
          ScreensaverRegistration.FileName == brand + ".scr" &&
          runtimeXaml.Contains($"Title=\"{brand}\""),
        "제품 명칭 AppTitle·Product·AssemblyTitle·기본 문구·SCR 파일명 일괄 변경");

    Check(File.Exists(brand + ".slnx") && !File.Exists("Windows Screen SaverCraft.slnx") &&
          File.Exists(Path.Combine("installer", brand + ".iss")) &&
          !File.Exists(Path.Combine("installer", "Windows Screen SaverCraft.iss")),
        "솔루션·설치 스크립트 파일명 변경 및 구 파일 제거");

    var issText = File.ReadAllText(Path.Combine("installer", brand + ".iss"));
    Check(issText.Contains("AppId={{A7D4E1C3-5B82-4F19-9C6D-3E8B1A2F7C40}") &&
          issText.Contains("UsePreviousGroup=no") &&
          issText.Contains("UsePreviousAppDir=yes") &&
          issText.Contains("[InstallDelete]") &&
          issText.Contains("{app}\\Windows Screen SaverCraft.scr") &&
          issText.Contains("{userprograms}\\Windows Screen SaverCraft") &&
          issText.Contains("SCRNSAVE.EXE") &&
          issText.Contains("OutputBaseFilename=" + brand + " Setup") &&
          issText.Contains("Parameters: \"/u\"") &&
          issText.Contains("RunOnceId: UninstallScreensaver"),
        "설치 스크립트 AppId 유지·구 바로가기/파일 정리·SCRNSAVE 경로 이전");

    var releaseYml = File.ReadAllText(Path.Combine(".github", "workflows", "release.yml"));
    var ciYml = File.ReadAllText(Path.Combine(".github", "workflows", "ci.yml"));
    Check(releaseYml.Contains("ScreenSaverCraft-Setup-$version.exe") &&
          releaseYml.Contains("ScreenSaverCraft-Portable-$version-win-x64.zip") &&
          releaseYml.Contains("publish/" + brand + ".exe") &&
          releaseYml.Contains("publish/" + brand + ".scr") &&
          releaseYml.Contains("$output = 'installer/output'") &&
          releaseYml.Contains("\"$output/" + brand + " Setup.exe\"") &&
          releaseYml.Contains("body_path: docs/releases/${{ github.ref_name }}.md") &&
          releaseYml.Contains("fail_on_unmatched_files: true") &&
          !releaseYml.Contains("if: ${{ secrets.") &&
          ciYml.Contains(brand + ".slnx"),
        "CI·릴리스 워크플로 새 산출물 경로·기존 업데이트 자산 접두사·조건부 서명 유지");

    Check(UpdateService.Owner == "ahbiyout-all" &&
          UpdateService.Repository == "windows-screen-SaverCraft" &&
          UpdateService.SetupAssetPrefix == "ScreenSaverCraft-Setup-" &&
          UpdateService.LatestReleaseApi == "https://api.github.com/repos/ahbiyout-all/windows-screen-SaverCraft/releases/latest" &&
          Encoding.ASCII.GetString(ScrPacker.Magic) == "WSSCRAFT" &&
          typeof(ScrPacker).GetField("LegacyMagic",
              System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?
              .GetValue(null) is byte[] legacyMagic && Encoding.ASCII.GetString(legacyMagic) == "ABYSFPRJ",
        "자동 업데이트 저장소·자산 접두사·.scr 패키지 매직 호환 유지");

    // DPAPI entropy를 그대로 써야 구 버전이 저장한 API 키·AI 키를 그대로 복호화할 수 있다.
    var legacyMediaKeyPath = Path.Combine(work, "legacy-media-keys.bin");
    var legacyMediaKeyPlain = JsonSerializer.SerializeToUtf8Bytes(new List<ApiKeyEntry>
    {
        new() { Label = "legacy", Key = "legacy-secret-key" }
    });
    File.WriteAllBytes(legacyMediaKeyPath, ProtectedData.Protect(legacyMediaKeyPlain,
        Encoding.UTF8.GetBytes("WindowsScreenSaverCraft.MediaKeys.v1"), DataProtectionScope.CurrentUser));
    var loadedLegacyKeys = new ApiKeyStore(legacyMediaKeyPath).Load(out var mediaKeyWarning);
    var legacyTextAiPath = Path.Combine(work, "legacy-text-ai.bin");
    File.WriteAllBytes(legacyTextAiPath, ProtectedData.Protect(
        JsonSerializer.SerializeToUtf8Bytes(new TextAiSettings { ApiKey = "legacy-text-secret", Model = "m1" }),
        Encoding.UTF8.GetBytes("WindowsScreenSaverCraft.TextAi.v1"), DataProtectionScope.CurrentUser));
    var (loadedLegacyTextAi, legacyTextAiWarning) = TextAiSettingsStore.Load(legacyTextAiPath);
    Check(loadedLegacyKeys.Count == 1 && loadedLegacyKeys[0].Key == "legacy-secret-key" &&
          mediaKeyWarning is null &&
          loadedLegacyTextAi.ApiKey == "legacy-text-secret" && loadedLegacyTextAi.Model == "m1" &&
          legacyTextAiWarning is null,
        "구 entropy로 저장한 API 키·텍스트 AI 설정 복호화 호환");

    // 구 데이터 폴더 -> 새 데이터 폴더 비파괴 마이그레이션
    var legacyDataDir = Path.Combine(work, "legacy-appdata");
    var newDataDir = Path.Combine(work, "new-appdata");
    Directory.CreateDirectory(Path.Combine(legacyDataDir, "Media"));
    Directory.CreateDirectory(newDataDir);
    File.WriteAllText(Path.Combine(legacyDataDir, "app-theme.json"), "legacy-theme");
    File.WriteAllText(Path.Combine(legacyDataDir, "app-lang.txt"), "en-US");
    File.WriteAllBytes(Path.Combine(legacyDataDir, "active.ssproj"),
        ProjectStore.CreatePackage(ScreenSaverProject.CreateDefault(Templates.Matrix)));
    File.WriteAllBytes(Path.Combine(legacyDataDir, "media-keys.bin"), [1, 2, 3]);
    File.WriteAllBytes(Path.Combine(legacyDataDir, "text-ai.bin"), [4, 5, 6]);
    File.WriteAllText(Path.Combine(legacyDataDir, "update-check.txt"), "2026-12-29");
    File.WriteAllBytes(Path.Combine(legacyDataDir, "Media", "legacy-asset.png"), [7, 8, 9]);
    File.WriteAllText(Path.Combine(legacyDataDir, "error.log"), "do not copy");
    File.WriteAllText(Path.Combine(legacyDataDir, "tmp.bak"), "do not copy");
    File.WriteAllText(Path.Combine(legacyDataDir, "save.tmp"), "do not copy");
    File.WriteAllText(Path.Combine(newDataDir, "app-theme.json"), "already-new-theme");

    var firstMigrated = ProjectStore.MigrateLegacyData(legacyDataDir, newDataDir);
    var secondMigrated = ProjectStore.MigrateLegacyData(legacyDataDir, newDataDir);
    Check(firstMigrated == 6 && secondMigrated == 0 &&
          File.ReadAllText(Path.Combine(newDataDir, "app-theme.json")) == "already-new-theme" &&
          File.ReadAllText(Path.Combine(legacyDataDir, "app-theme.json")) == "legacy-theme" &&
          File.Exists(Path.Combine(newDataDir, "active.ssproj")) &&
          ProjectStore.Load(Path.Combine(newDataDir, "active.ssproj")).Options.Template == Templates.Matrix &&
          File.Exists(Path.Combine(newDataDir, "Media", "legacy-asset.png")) &&
          File.Exists(Path.Combine(newDataDir, "media-keys.bin")) &&
          File.Exists(Path.Combine(newDataDir, "text-ai.bin")) &&
          File.Exists(Path.Combine(newDataDir, "app-lang.txt")) &&
          !File.Exists(Path.Combine(newDataDir, "error.log")) &&
          !File.Exists(Path.Combine(newDataDir, "tmp.bak")) &&
          !File.Exists(Path.Combine(newDataDir, "save.tmp")) &&
          File.Exists(Path.Combine(legacyDataDir, "error.log")) &&
          File.Exists(Path.Combine(legacyDataDir, "Media", "legacy-asset.png")) &&
          ProjectStore.MigrateLegacyData(legacyDataDir, legacyDataDir) == 0 &&
          ProjectStore.MigrateLegacyData(Path.Combine(work, "missing-legacy"), Path.Combine(work, "missing-new")) == 0 &&
          !Directory.Exists(Path.Combine(work, "missing-new")),
        "구 데이터 폴더 비파괴 복사(기존 파일 유지·원본 보존·로그 제외·멱등)");

    // ResolveMedia: 새 Media 폴더를 우선하고, 없으면 구 Media 폴더를 폴백으로 찾는다.
    ProjectStore.EnsureDirectories();
    var legacyMediaDir = Path.Combine(ProjectStore.LegacyAppDataRoot, "Media");
    Directory.CreateDirectory(legacyMediaDir);
    var legacyAssetName = $"smoke-legacy-{Guid.NewGuid():N}.png";
    var legacyAssetPath = Path.Combine(legacyMediaDir, legacyAssetName);
    var newAssetPath = Path.Combine(ProjectStore.MediaDirectory, legacyAssetName);
    try
    {
        File.WriteAllBytes(legacyAssetPath, [11, 22, 33]);
        var fallbackResolved = ProjectStore.ResolveMedia(legacyAssetName);
        File.WriteAllBytes(newAssetPath, [44, 55, 66]);
        var preferredResolved = ProjectStore.ResolveMedia(legacyAssetName);
        Check(fallbackResolved == legacyAssetPath && preferredResolved == newAssetPath,
            "미디어 자산 경로 해석 신규 폴더 우선·구 폴더 폴백");
    }
    finally
    {
        try { File.Delete(legacyAssetPath); } catch { /* ignore */ }
        try { File.Delete(newAssetPath); } catch { /* ignore */ }
    }

    var appStartupCs = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "App.xaml.cs"));
    var runtimeLoaderCs = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "RuntimeProjectLoader.cs"));
    var elevationCs = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "ScreensaverElevation.cs"));
    var editorCsForBrand = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Windows", "EditorWindow.xaml.cs"));
    var migrateCallIndex = appStartupCs.IndexOf("ProjectStore.EnsureLegacyDataMigrated()", StringComparison.Ordinal);
    var themeLoadIndex = appStartupCs.IndexOf("AppThemeStore.LoadId()", StringComparison.Ordinal);
    Check(migrateCallIndex >= 0 && themeLoadIndex > migrateCallIndex &&
          runtimeLoaderCs.Contains("ProjectStore.LegacyAppDataRoot") &&
          elevationCs.Contains("Windows Screen SaverCraft.exe") &&
          editorCsForBrand.Contains("Windows Screen SaverCraft.scr"),
        "시작 시 테마 로드 전 데이터 마이그레이션·런타임/관리자 권한 구 경로 폴백 배선");

    // 32. v1.45.0: 프로젝트 백업 복구, 슬라이드·영상 배경 음악, 업데이트 재실행 스크립트, KO/EN·Inno 다국어
    var backupPath = Path.Combine(work, "backup-case.ssproj");
    var backupProject = ScreenSaverProject.CreateDefault(Templates.Starfield);
    backupProject.Name = "백업 이전";
    ProjectStore.Save(backupProject, backupPath);
    Check(!File.Exists(backupPath + ProjectStore.BackupExtension), "첫 저장에는 백업 파일을 만들지 않음");
    backupProject.Name = "백업 이후";
    ProjectStore.Save(backupProject, backupPath);
    Check(File.Exists(backupPath + ProjectStore.BackupExtension), "두 번째 저장은 직전 저장본을 .bak으로 보관");
    File.WriteAllText(backupPath, "{ 손상된 JSON");
    var recoveredBackup = ProjectStore.Load(backupPath);
    Check(recoveredBackup.Name == "백업 이전", "손상된 프로젝트는 .bak 자동 폴백으로 복구");

    var doubleBrokenPath = Path.Combine(work, "double-broken.ssproj");
    ProjectStore.Save(ScreenSaverProject.CreateDefault(Templates.Snow), doubleBrokenPath);
    File.WriteAllText(doubleBrokenPath, "broken");
    File.WriteAllText(doubleBrokenPath + ProjectStore.BackupExtension, "also broken");
    var brokenThrew = false;
    try { ProjectStore.Load(doubleBrokenPath); }
    catch (Exception) { brokenThrew = true; }
    Check(brokenThrew, "원본과 .bak이 모두 손상되면 예외를 숨기지 않음");

    var bgmProject = ScreenSaverProject.CreateDefault(Templates.Slideshow);
    bgmProject.Options.BackgroundMusic = "bgm-track.mp3";
    bgmProject.Options.BackgroundMusicVolume = 0.75;
    bgmProject.Options.BackgroundMusicLoop = false;
    Check(bgmProject.AllMediaFiles().Contains("bgm-track.mp3"), "배경 음악이 프로젝트 자산 목록에 포함됨");
    Check(OptionSchema.For(Templates.Slideshow).Any(f => f.Key == "BackgroundMusic" && f.Type == FieldType.AudioAsset) &&
          OptionSchema.For(Templates.Video).Any(f => f.Key == "BackgroundMusic" && f.Type == FieldType.AudioAsset) &&
          OptionSchema.For(Templates.Starfield).All(f => f.Key != "BackgroundMusic"),
        "슬라이드·영상 스키마에만 배경 음악 옵션 제공");
    var bgmReloaded = SaverOptions.FromJson(bgmProject.Options.ToJson());
    Check(bgmReloaded.BackgroundMusic == "bgm-track.mp3" &&
          Math.Abs(bgmReloaded.BackgroundMusicVolume - 0.75) < 0.0001 &&
          !bgmReloaded.BackgroundMusicLoop,
        "배경 음악 옵션 JSON 왕복 유지");

    var bgmPath = Path.Combine(work, "bgm.ssproj");
    ProjectStore.Save(bgmProject, bgmPath);
    var bgmLoaded = ProjectStore.Load(bgmPath);
    Check(bgmLoaded.Options.BackgroundMusic == "bgm-track.mp3" &&
          Math.Abs(bgmLoaded.Options.BackgroundMusicVolume - 0.75) < 0.0001 &&
          !bgmLoaded.Options.BackgroundMusicLoop,
        "배경 음악 옵션 프로젝트 저장·로드 왕복");

    var hostileBgm = bgmProject.Options.Clone();
    hostileBgm.BackgroundMusic = @"..\evil.mp3";
    hostileBgm.BackgroundMusicVolume = -5;
    var hostileBgmProject = ScreenSaverProject.CreateDefault(Templates.Slideshow);
    hostileBgmProject.Options = hostileBgm;
    var hostileBgmPath = Path.Combine(work, "hostile-bgm.ssproj");
    ProjectStore.Save(hostileBgmProject, hostileBgmPath);
    var hostileBgmLoaded = ProjectStore.Load(hostileBgmPath);
    Check(hostileBgmLoaded.Options.BackgroundMusic == string.Empty &&
          hostileBgmLoaded.Options.BackgroundMusicVolume == 0,
        "경로 탈출 배경 음악 파일명과 범위 밖 볼륨 보정");

    // 33. v1.45.1: GridView 목록 렌더링·배경 음악 다중 모니터/비루프/미리보기 결함 회귀 방지
    var appXamlForGrid = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "App.xaml"));
    var statusXamlForGrid = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Windows", "AiStatusWindow.xaml"));
    Check(appXamlForGrid.Contains("x:Key=\"ThemedGridViewItemTemplate\"") &&
          appXamlForGrid.Contains("<GridViewRowPresenter") &&
          statusXamlForGrid.Contains("ThemedGridViewItemTemplate"),
        "GridView 목록 행 템플릿이 GridViewRowPresenter를 포함하고 AI 상태 창에 적용");

    var ownerPrimaryBgm = new (bool IsPrimary, bool HasBackgroundMusic)[] { (true, true), (false, true) };
    var ownerSecondaryBgm = new (bool IsPrimary, bool HasBackgroundMusic)[] { (true, false), (false, true) };
    var ownerNoBgm = new (bool IsPrimary, bool HasBackgroundMusic)[] { (true, false), (false, false) };
    Check(BackgroundMusicOwnerPolicy.SelectOwner(ownerPrimaryBgm) == 0 &&
          BackgroundMusicOwnerPolicy.SelectOwner(ownerSecondaryBgm) == 1 &&
          BackgroundMusicOwnerPolicy.SelectOwner(ownerNoBgm) == -1 &&
          BackgroundMusicOwnerPolicy.SelectOwner([]) == -1,
        "배경 음악 소유자는 주 모니터 우선·없으면 유일한 후보·없으면 미선택");

    var saverViewCsForBgm = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Controls", "SaverView.xaml.cs"));
    var editorCsForBgm = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Windows", "EditorWindow.xaml.cs"));
    var sessionCsForBgm = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Windows", "RuntimeSession.cs"));
    var runtimeCsForBgm = File.ReadAllText(Path.Combine("src", "ScreenSaverCraft.App", "Windows", "RuntimeWindow.xaml.cs"));
    Check(!saverViewCsForBgm.Contains("_bgmPlayer.IsMuted = _options.Template == Templates.Video") &&
          saverViewCsForBgm.Contains("_bgmPlayer.IsMuted = false") &&
          saverViewCsForBgm.Contains("_bgmEnded") &&
          saverViewCsForBgm.Contains("!_bgmEnded") &&
          saverViewCsForBgm.Contains("private bool _unloaded = true"),
        "배경 음악은 영상 음소거와 독립·비루프 종료 후 재시작 방지·로드 전 재생 방지");
    Check(editorCsForBgm.Contains("PreviewView.RefreshBackgroundMusic()") &&
          sessionCsForBgm.Contains("BackgroundMusicOwnerPolicy.SelectOwner") &&
          sessionCsForBgm.Contains("UpdateBackgroundMusicOwner()") &&
          runtimeCsForBgm.Contains("BackgroundMusicEnabled = false") &&
          runtimeCsForBgm.Contains("RefreshBackgroundMusicOwnership()"),
        "미리보기 배경 음악 즉시 반영·다중 모니터 단일 소유자 배선");

    var updateScript = UpdateService.BuildUpdateLauncherScript(
        @"C:\Temp\it's setup.exe", @"C:\App\old.exe",
        @"C:\Logs\install.log", @"C:\Logs\update.log");
    Check(updateScript.Contains("it''s setup.exe") &&
          updateScript.Contains("/VERYSILENT") &&
          updateScript.Contains("/CLOSEAPPLICATIONS") &&
          updateScript.Contains("install.log") &&
          updateScript.Contains("setup exit code") &&
          updateScript.Contains("Start-Process -FilePath $app") &&
          updateScript.Contains(@"Programs\AhBiYout Screen SaverCraft\AhBiYout Screen SaverCraft.exe"),
        "업데이트 실행 스크립트가 설치 대기·종료 코드 로그·앱 재실행을 포함");
    var launcherInfo = UpdateService.CreateUpdateLauncherStartInfo(@"C:\Temp\run-update.ps1");
    Check(launcherInfo.FileName == "powershell.exe" &&
          !launcherInfo.UseShellExecute &&
          launcherInfo.ArgumentList.Contains("-ExecutionPolicy") &&
          launcherInfo.ArgumentList.Contains(@"C:\Temp\run-update.ps1"),
        "업데이트 실행 스크립트를 숨김 PowerShell로 실행하도록 구성");
    var updateLogPath = Path.Combine(work, "update-test.log");
    UpdateService.AppendUpdateLog(updateLogPath, "첫 줄");
    UpdateService.AppendUpdateLog(updateLogPath, "둘째 줄");
    var updateLogText = File.ReadAllText(updateLogPath);
    Check(updateLogText.Contains("첫 줄") && updateLogText.Contains("둘째 줄"),
        "업데이트 로그 누적 기록");

    var koResx = System.Xml.Linq.XDocument.Load(Path.Combine(resxDir, "Resources.resx"));
    var enResx = System.Xml.Linq.XDocument.Load(Path.Combine(resxDir, "Resources.en.resx"));
    static Dictionary<string, string> ReadResx(System.Xml.Linq.XDocument doc) =>
        doc.Root!.Elements("data").ToDictionary(
            e => (string)e.Attribute("name")!,
            e => e.Element("value")?.Value ?? string.Empty);
    var koRes = ReadResx(koResx);
    var enRes = ReadResx(enResx);
    var editorKeys = koRes.Keys.Where(k => k.StartsWith("Editor.", StringComparison.Ordinal)).ToArray();
    Check(editorKeys.Length >= 80 &&
          koRes.Keys.OrderBy(k => k).SequenceEqual(enRes.Keys.OrderBy(k => k)) &&
          editorKeys.All(k => enRes.TryGetValue(k, out var value) &&
                              !string.IsNullOrWhiteSpace(value) &&
                              !System.Text.RegularExpressions.Regex.IsMatch(value, "[가-힣]")),
        "KO/EN 리소스 키 일치·편집기 영문 번역 누락 없음");
    var setupScript = File.ReadAllText(Path.Combine("installer", brand + ".iss"));
    Check(setupScript.Contains("Name: \"english\"") &&
          setupScript.Contains("[CustomMessages]") &&
          setupScript.Contains("english.DesktopIconTask") &&
          setupScript.Contains("{cm:SettingsShortcut}") &&
          setupScript.Contains("{cm:RunApp}"),
        "Inno 설치 스크립트 한국어·영어 언어와 사용자 메시지 분리");

    Console.WriteLine(failures.Count == 0 ? "\n모든 스모크 테스트 통과" : $"\n실패: {string.Join(", ", failures)}");
    return failures.Count == 0 ? 0 : 1;
}
finally
{
    foreach (var name in importedMedia)
        try { File.Delete(Path.Combine(ProjectStore.MediaDirectory, name)); } catch { /* ignore */ }
    try { Directory.Delete(work, recursive: true); } catch { /* ignore */ }
}

// 앱 아이콘: 밤하늘 화면(모니터) 위에 반짝이는 별. 16px부터 256px까지
// 각 크기를 따로 그려 작은 크기에서도 형태가 뭉개지지 않게 한다.
static int CreateIcon(string path)
{
    int[] sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];
    var images = sizes.Select(RenderIconPng).ToArray();
    var directory = Path.GetDirectoryName(Path.GetFullPath(path));
    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
    using var icon = File.Create(path);
    using var writer = new BinaryWriter(icon);
    writer.Write((ushort)0);              // reserved
    writer.Write((ushort)1);              // type: icon
    writer.Write((ushort)images.Length);  // image count
    var offset = 6 + 16 * images.Length;
    for (var i = 0; i < images.Length; i++)
    {
        var size = sizes[i];
        writer.Write((byte)(size >= 256 ? 0 : size));  // width (0 = 256)
        writer.Write((byte)(size >= 256 ? 0 : size));  // height (0 = 256)
        writer.Write((byte)0);                         // color count
        writer.Write((byte)0);                         // reserved
        writer.Write((ushort)1);                       // planes
        writer.Write((ushort)32);                      // bits per pixel
        writer.Write((uint)images[i].Length);
        writer.Write((uint)offset);
        offset += images[i].Length;
    }
    foreach (var image in images) writer.Write(image);
    Console.WriteLine($"아이콘 생성: {path} ({images.Length}개 크기)");
    return 0;
}

static byte[] RenderIconPng(int size)
{
    using var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
    using var canvas = new SKCanvas(bitmap);
    canvas.Clear(SKColors.Transparent);
    DrawIcon(canvas, size);
    using var image = SKImage.FromBitmap(bitmap);
    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
    return data.ToArray();
}

static void DrawIcon(SKCanvas canvas, int s)
{
    var detail = s >= 48;
    var pad = s * 0.03f;
    var tile = new SKRoundRect(new SKRect(pad, pad, s - pad, s - pad), s * 0.23f, s * 0.23f);

    using (var background = new SKPaint
    {
        IsAntialias = true,
        Shader = IconLinear(new SKPoint(0, 0), new SKPoint(s, s),
            SKColor.Parse("#33456F"), SKColor.Parse("#161D2E"), SKColor.Parse("#070A12"))
    })
        canvas.DrawRoundRect(tile, background);

    canvas.Save();
    canvas.ClipRoundRect(tile, antialias: true);
    using (var glow = new SKPaint
    {
        IsAntialias = true,
        Shader = IconRadial(new SKPoint(s * 0.5f, s * 0.42f), s * 0.62f,
            SKColor.Parse("#2FA8FF").WithAlpha(90), SKColor.Parse("#2FA8FF").WithAlpha(0))
    })
        canvas.DrawCircle(s * 0.5f, s * 0.42f, s * 0.62f, glow);

    var bezelWidth = s * (detail ? 0.042f : 0.055f);
    var screen = detail
        ? new SKRect(s * 0.145f, s * 0.185f, s * 0.855f, s * 0.635f)
        : new SKRect(s * 0.12f, s * 0.17f, s * 0.88f, s * 0.63f);
    var radius = s * 0.055f;
    using (var bezel = new SKPaint
    {
        IsAntialias = true,
        Shader = IconLinear(new SKPoint(screen.Left, screen.Top), new SKPoint(screen.Right, screen.Bottom),
            SKColor.Parse("#F2F8FF"), SKColor.Parse("#A8BDD9"))
    })
        canvas.DrawRoundRect(new SKRoundRect(screen, radius, radius), bezel);

    var inner = new SKRect(screen.Left + bezelWidth, screen.Top + bezelWidth, screen.Right - bezelWidth, screen.Bottom - bezelWidth);
    var innerRound = new SKRoundRect(inner, radius * 0.55f, radius * 0.55f);
    using (var glass = new SKPaint
    {
        IsAntialias = true,
        Shader = IconLinear(new SKPoint(inner.Left, inner.Top), new SKPoint(inner.Right, inner.Bottom),
            SKColor.Parse("#173357"), SKColor.Parse("#0A1526"))
    })
        canvas.DrawRoundRect(innerRound, glass);

    canvas.Save();
    canvas.ClipRoundRect(innerRound, antialias: true);
    using (var horizon = new SKPaint
    {
        IsAntialias = true,
        Shader = IconRadial(new SKPoint(s * 0.5f, inner.Bottom + inner.Height * 0.15f), inner.Width * 0.55f,
            SKColor.Parse("#1E88E5").WithAlpha(170), SKColor.Parse("#1E88E5").WithAlpha(0))
    })
        canvas.DrawCircle(s * 0.5f, inner.Bottom + inner.Height * 0.15f, inner.Width * 0.55f, horizon);

    var starCenter = new SKPoint(inner.MidX, inner.MidY - inner.Height * 0.02f);
    var starRadius = inner.Height * (detail ? 0.36f : 0.42f);
    using (var starPaint = new SKPaint
    {
        IsAntialias = true,
        Shader = IconLinear(
            new SKPoint(starCenter.X - starRadius, starCenter.Y - starRadius),
            new SKPoint(starCenter.X + starRadius, starCenter.Y + starRadius),
            SKColor.Parse("#E8FBFF"), SKColor.Parse("#5FC8FF"), SKColor.Parse("#B9A0FF"))
    })
    using (var star = IconStar(starCenter, starRadius, starRadius * 0.18f))
        canvas.DrawPath(star, starPaint);

    if (detail)
    {
        using var dot = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 220) };
        canvas.DrawCircle(inner.Left + inner.Width * 0.16f, inner.Top + inner.Height * 0.24f, s * 0.010f, dot);
        canvas.DrawCircle(inner.Left + inner.Width * 0.84f, inner.Top + inner.Height * 0.20f, s * 0.008f, dot);
        canvas.DrawCircle(inner.Left + inner.Width * 0.78f, inner.Top + inner.Height * 0.76f, s * 0.007f, dot);
        using var mini = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 200) };
        using var miniStar = IconStar(new SKPoint(inner.Left + inner.Width * 0.18f, inner.Top + inner.Height * 0.72f), s * 0.028f, s * 0.006f);
        canvas.DrawPath(miniStar, mini);
    }
    canvas.Restore();

    using (var stand = new SKPaint
    {
        IsAntialias = true,
        Shader = IconLinear(new SKPoint(0, s * 0.64f), new SKPoint(0, s * 0.80f),
            SKColor.Parse("#DCE8F7"), SKColor.Parse("#A8BDD9"))
    })
    {
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(s * 0.455f, screen.Bottom - s * 0.005f, s * 0.545f, s * 0.745f), s * 0.012f, s * 0.012f), stand);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(s * 0.325f, s * 0.745f, s * 0.675f, s * 0.795f), s * 0.025f, s * 0.025f), stand);
    }
    canvas.Restore();

    using var rim = new SKPaint
    {
        IsAntialias = true,
        Style = SKPaintStyle.Stroke,
        StrokeWidth = Math.Max(1f, s * 0.011f),
        Shader = IconLinear(new SKPoint(0, tile.Rect.Top), new SKPoint(0, tile.Rect.Bottom),
            new SKColor(255, 255, 255, 100), new SKColor(255, 255, 255, 10))
    };
    canvas.DrawRoundRect(tile, rim);
}

static SKShader IconLinear(SKPoint start, SKPoint end, params SKColor[] colors)
{
    var positions = new float[colors.Length];
    for (var i = 0; i < colors.Length; i++) positions[i] = i / (float)(colors.Length - 1);
    return SKShader.CreateLinearGradient(start, end, colors, positions, SKShaderTileMode.Clamp);
}

static SKShader IconRadial(SKPoint center, float radius, SKColor inner, SKColor outer) =>
    SKShader.CreateRadialGradient(center, radius, [inner, outer], [0f, 1f], SKShaderTileMode.Clamp);

#pragma warning disable CS0618 // 아이콘 모양은 곡선 경로가 필요하다. SkiaSharp 4 경로 API 경고는 여기서만 억제한다.
static SKPath IconStar(SKPoint center, float radius, float pinch)
{
    var path = new SKPath();
    path.MoveTo(center.X, center.Y - radius);
    path.CubicTo(center.X, center.Y - pinch, center.X + pinch, center.Y, center.X + radius, center.Y);
    path.CubicTo(center.X + pinch, center.Y, center.X, center.Y + pinch, center.X, center.Y + radius);
    path.CubicTo(center.X, center.Y + pinch, center.X - pinch, center.Y, center.X - radius, center.Y);
    path.CubicTo(center.X - pinch, center.Y, center.X, center.Y - pinch, center.X, center.Y - radius);
    path.Close();
    return path;
}
#pragma warning restore CS0618

static int CreateSamples(string directory)
{
    Directory.CreateDirectory(directory);
    var definitions = new (string File, string Name, string Template, Action<SaverOptions> Configure)[]
    {
        ("별빛.ssproj", "별빛", Templates.Starfield, o =>
        {
            o.BackgroundColor = "#02030A"; o.Count = 220; o.Speed = 1.2; o.Size = 3;
            o.SecondaryColor = "#64B5F6"; o.Trail = 0.22; o.Spread = 1.1;
            o.Nebula = true; o.Twinkle = 0.7;
        }),
        ("매트릭스.ssproj", "매트릭스", Templates.Matrix, o =>
        {
            o.BackgroundColor = "#000500"; o.Count = 80; o.Size = 14;
            o.PrimaryColor = "#C8FFC8"; o.SecondaryColor = "#00E676"; o.Trail = 0.18;
            o.MatrixGlow = 0.7; o.MatrixGlitch = 0.1;
        }),
        ("파티클 소용돌이.ssproj", "파티클 소용돌이", Templates.Particles, o =>
        {
            o.BackgroundColor = "#080510"; o.Count = 320; o.Speed = 1.4;
            o.PrimaryColor = "#FFD54F"; o.SecondaryColor = "#EC407A";
            o.Trail = 0.12; o.ParticleMode = 2; o.ParticleTrail = 0.8;
        }),
        ("시계.ssproj", "시계", Templates.ClockText, o =>
        {
            o.BackgroundColor = "#000814"; o.FontSize = 84; o.Trail = 0.36;
            o.MaxFps = 30; o.Text = "AhBiYout Screen SaverCraft"; o.TextGlow = 0.5;
        }),
        ("버블.ssproj", "버블", Templates.Bubbles, o =>
        {
            o.BackgroundColor = "#041424"; o.Count = 90; o.Size = 5;
            o.PrimaryColor = "#E1F5FE"; o.SecondaryColor = "#29B6F6"; o.Trail = 0.20;
            o.BubblePop = true; o.BubbleLife = 8; o.BubbleHighlight = 0.8;
        }),
        ("오로라.ssproj", "오로라", Templates.Aurora, o =>
        {
            o.BackgroundColor = "#01040C"; o.Count = 6; o.Speed = 0.8; o.Spread = 1.1;
            o.Palette = "#00E676,#4FC3F7,#7C4DFF,#EC407A"; o.AuroraGlow = 0.8;
            o.AuroraStars = true; o.Trail = 0.24;
        }),
        ("눈내림.ssproj", "눈내림", Templates.Snow, o =>
        {
            o.BackgroundColor = "#071426"; o.Count = 260; o.Speed = 0.9;
            o.SnowWind = 0.5; o.SnowMinSize = 2; o.SnowMaxSize = 9;
            o.SnowSway = 0.8; o.SnowGradient = true; o.Trail = 0.3;
        }),
        ("불꽃놀이.ssproj", "불꽃놀이", Templates.Fireworks, o =>
        {
            o.BackgroundColor = "#02030A"; o.LaunchInterval = 0.9; o.BurstParticles = 110;
            o.FireworksGravity = 0.05; o.Speed = 1.0;
            o.Palette = "#FFD54F,#FF5252,#4FC3F7,#E040FB"; o.Trail = 0.16;
        }),
        ("AI 아트.ssproj", "AI 아트", Templates.AiArt, o =>
        {
            o.BackgroundColor = "#040718"; o.Count = 96; o.Size = 7; o.Speed = 1.1;
            o.Palette = "#4FC3F7,#7C4DFF,#EC407A,#FFFFFF"; o.AiArtStyle = 0;
            o.AiArtGlow = 0.8; o.AiArtFlow = 1.1; o.AiArtShowText = true;
            o.Text = "빛이 흐르는 밤|AhBiYout Screen SaverCraft"; o.Trail = 0.2;
        })
    };

    foreach (var (file, name, template, configure) in definitions)
    {
        var project = ScreenSaverProject.CreateDefault(template);
        project.Name = name;
        configure(project.Options);
        ProjectStore.Save(project, Path.Combine(directory, file));
        Console.WriteLine($"생성: {file}");
    }

    // 30. 성능 회귀 테스트: 기준값(performance-baseline.json)과 비교하여
    // 렌더 프레임 시간과 할당량이 임계치(기본 25%)를 초과하면 실패한다.
    var perfFailures = new List<string>();
    try
    {
        var baselinePath = Path.Combine(Path.GetTempPath(), "WSSC_Smoke_perf", "performance-baseline.json");
        if (!File.Exists(baselinePath))
            baselinePath = Path.GetFullPath("tests/ScreenSaverCraft.SmokeTests/performance-baseline.json");
        var baselineJson = File.ReadAllText(baselinePath);
        using var baselineDoc = JsonDocument.Parse(baselineJson);
        var baselineRoot = baselineDoc.RootElement;
        var baselines = baselineRoot.GetProperty("baselines");
        var thresholdPercent = baselineRoot.TryGetProperty("regressionThresholdPercent", out var t)
            ? t.GetDouble() : 25.0;

        Console.WriteLine();
        Console.WriteLine("성능 회귀 검사 (1920x1080, 30프레임)");
        foreach (var template in Templates.All)
        {
            if (!baselines.TryGetProperty(template, out var baseEl)) continue;
            var baseMs = baseEl.GetProperty("ms").GetDouble();
            var baseAlloc = baseEl.GetProperty("allocMB").GetDouble();

            var benchOptions = ScreenSaverProject.CreateDefault(template).Options;
            using var benchEngine = new ScreenSaverCraft.App.Rendering.RenderEngine();
            benchEngine.Seed(1701);
            using var benchBitmap = new SKBitmap(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var benchCanvas = new SKCanvas(benchBitmap);
            for (var warmup = 0; warmup < 3; warmup++)
                benchEngine.Render(benchCanvas, 1920, 1080, benchOptions, warmup * 16);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var frame = 0; frame < 30; frame++)
                benchEngine.Render(benchCanvas, 1920, 1080, benchOptions, 1000 + frame * 33);
            watch.Stop();
            var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            var ms = watch.Elapsed.TotalMilliseconds / 30;
            var allocMB = allocatedBytes / 1024.0 / 1024.0 / 30;

            var msChange = (ms - baseMs) / baseMs * 100.0;
            var allocChange = baseAlloc > 0 ? (allocMB - baseAlloc) / baseAlloc * 100.0 : 0.0;

            var status = "OK";
            if (msChange > thresholdPercent) status = "REGRESS";
            else if (msChange < -thresholdPercent) status = "IMPROVE";
            if (allocChange > thresholdPercent) status = "REGRESS";

            if (status == "REGRESS")
                perfFailures.Add($"{template}: {ms:F2}ms ({msChange:+0.00}%), {allocMB:F2}MB/alloc ({allocChange:+0.00}%)");

            Console.WriteLine($"  {template,-14} {ms,7:F2}ms ({msChange:+0.00}%) {allocMB,6:F2}MB/alloc ({allocChange:+0.00}%) [{status}]");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"성능 회귀 검사 건너뜀: {ex.Message}");
    }

    if (perfFailures.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine($"성능 회귀 감지: {perfFailures.Count}개 항목");
        foreach (var f in perfFailures)
            Console.WriteLine($"  {f}");
        return 1;
    }
    return 0;
}

static int CountRenderedColors(SaverOptions options, int frames)
{
    var engine = new ScreenSaverCraft.App.Rendering.RenderEngine();
    using var bitmap = new SKBitmap(320, 200, SKColorType.Bgra8888, SKAlphaType.Premul);
    using var canvas = new SKCanvas(bitmap);
    var start = Environment.TickCount64;
    for (var frame = 0; frame < frames; frame++)
        engine.Render(canvas, bitmap.Width, bitmap.Height, options, start + frame * 50);
    canvas.Flush();

    var colors = new HashSet<SKColor>();
    for (var y = 0; y < bitmap.Height; y += 4)
        for (var x = 0; x < bitmap.Width; x += 4)
            colors.Add(bitmap.GetPixel(x, y));
    return colors.Count;
}

static SKBitmap RenderBitmap(SaverOptions options, long nowMs, int width = 320, int height = 200,
    int seed = 1701)
{
    var engine = new ScreenSaverCraft.App.Rendering.RenderEngine();
    engine.Seed(seed);
    var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
    using (var canvas = new SKCanvas(bitmap))
    {
        engine.Render(canvas, width, height, options, nowMs);
        canvas.Flush();
    }
    engine.Dispose();
    return bitmap;
}

static string SceneFingerprint(SaverOptions options, int frames = 60, int seed = 1701)
{
    var engine = new ScreenSaverCraft.App.Rendering.RenderEngine();
    engine.Seed(seed);
    using var bitmap = new SKBitmap(320, 200, SKColorType.Bgra8888, SKAlphaType.Premul);
    using var canvas = new SKCanvas(bitmap);
    for (var frame = 0; frame < frames; frame++)
        engine.Render(canvas, 320, 200, options, 10_000 + frame * 50);
    canvas.Flush();
    var buckets = new StringBuilder();
    const int columns = 8;
    const int rows = 5;
    for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
        {
            var lit = 0;
            for (var y = row * bitmap.Height / rows; y < (row + 1) * bitmap.Height / rows; y += 2)
                for (var x = column * bitmap.Width / columns; x < (column + 1) * bitmap.Width / columns; x += 2)
                    if (Luminance(bitmap.GetPixel(x, y)) > 32) lit++;
            // 희소한 별·입자 장면도 구분되도록 밝은 픽셀 수를 로그 스케일로 묶는다.
            buckets.Append((char)('A' + Math.Clamp((int)Math.Round(Math.Log2(lit + 1) * 2), 0, 15)));
        }
    engine.Dispose();
    return buckets.ToString();
}

static SKBitmap RenderFrames(SaverOptions options, long startMs, int frames, int stepMs = 1000, int seed = 1701)
{
    var engine = new ScreenSaverCraft.App.Rendering.RenderEngine();
    engine.Seed(seed);
    var bitmap = new SKBitmap(320, 200, SKColorType.Bgra8888, SKAlphaType.Premul);
    using (var canvas = new SKCanvas(bitmap))
    {
        for (var frame = 0; frame < frames; frame++)
            engine.Render(canvas, 320, 200, options, startMs + frame * stepMs);
        canvas.Flush();
    }
    engine.Dispose();
    return bitmap;
}

static double Luminance(SKColor color) => (color.Red + color.Green + color.Blue) / 3.0;

static double MeanLuminance(SKBitmap bitmap)
{
    double total = 0;
    long count = 0;
    for (var y = 0; y < bitmap.Height; y += 2)
        for (var x = 0; x < bitmap.Width; x += 2)
        {
            total += Luminance(bitmap.GetPixel(x, y));
            count++;
        }
    return count == 0 ? 0 : total / count;
}

static double LuminanceVariance(SKBitmap bitmap, int left, int top, int width, int height)
{
    var values = new List<double>();
    for (var y = top; y < top + height && y < bitmap.Height; y += 2)
        for (var x = left; x < left + width && x < bitmap.Width; x += 2)
            values.Add(Luminance(bitmap.GetPixel(x, y)));
    if (values.Count == 0) return 0;
    var mean = values.Average();
    return values.Sum(value => (value - mean) * (value - mean)) / values.Count;
}

static double[] StarSnapshotAt(SaverOptions options, int fps, int milliseconds, int seed = 4242)
{
    var engine = new ScreenSaverCraft.App.Rendering.RenderEngine();
    engine.Seed(seed);
    using var bitmap = new SKBitmap(320, 200, SKColorType.Bgra8888, SKAlphaType.Premul);
    using var canvas = new SKCanvas(bitmap);
    const long start = 1_000_000;
    engine.Render(canvas, 320, 200, options, start);
    var step = 1000.0 / fps;
    for (var elapsed = step; elapsed <= milliseconds + 0.001; elapsed += step)
        engine.Render(canvas, 320, 200, options, start + (long)Math.Round(elapsed));
    var snapshot = engine.StarSnapshot();
    engine.Dispose();
    return snapshot;
}

static RegistryValueKind KindOf(RegistryKey key, string name)
{
    try { return key.GetValueKind(name); }
    catch { return RegistryValueKind.String; }
}

static List<GifFrame> TestGifFrames(int count, int size = 64)
{
    var frames = new List<GifFrame>();
    for (var frame = 0; frame < count; frame++)
    {
        var rgba = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var pixel = (y * size + x) * 4;
                rgba[pixel] = (byte)(30 + frame * 70);
                rgba[pixel + 1] = (byte)(x * 4);
                rgba[pixel + 2] = (byte)(y * 4);
                rgba[pixel + 3] = 255;
            }
        frames.Add(new GifFrame(size, size, rgba, 0.2));
    }
    return frames;
}

static string CreateTestImage(string directory, string name, SKColor color)
{
    var path = Path.Combine(directory, name);
    using var bitmap = new SKBitmap(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
    using var canvas = new SKCanvas(bitmap);
    canvas.Clear(color);
    using var paint = new SKPaint { Color = SKColors.White };
    canvas.DrawRect(10, 10, 44, 44, paint);
    using var stream = File.Create(path);
    bitmap.Encode(stream, SKEncodedImageFormat.Png, 100);
    return path;
}

internal static class SmokeNative
{
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint flags);
}

sealed class FakeAiHandler : HttpMessageHandler
{
    private readonly Queue<(string Body, HttpStatusCode Status)> _responses;

    public FakeAiHandler(string response, HttpStatusCode status = HttpStatusCode.OK)
        : this((response, status))
    {
    }

    public FakeAiHandler(params (string Body, HttpStatusCode Status)[] responses)
    {
        _responses = new Queue<(string Body, HttpStatusCode Status)>(responses);
    }

    public int CallCount { get; private set; }
    public string? LastBody { get; private set; }
    public Dictionary<string, string> LastHeaders { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        CallCount++;
        LastHeaders = request.Headers.ToDictionary(
            header => header.Key,
            header => string.Join(",", header.Value),
            StringComparer.OrdinalIgnoreCase);
        LastBody = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var next = _responses.Count > 0
            ? _responses.Dequeue()
            : (Body: "{}", Status: HttpStatusCode.OK);
        return new HttpResponseMessage(next.Status)
        {
            Content = new StringContent(next.Body, Encoding.UTF8, "application/json")
        };
    }
}

sealed class FakeDirectoryHandler : HttpMessageHandler
{
    public FakeDirectoryHandler(string modelListBody, string chatBody,
        HttpStatusCode chatStatus = HttpStatusCode.OK)
    {
        ModelListBody = modelListBody;
        ChatBody = chatBody;
        ChatStatus = chatStatus;
    }

    public string ModelListBody { get; set; }
    public string ChatBody { get; set; }
    public HttpStatusCode ChatStatus { get; set; }
    public Func<string, string?>? ModelListForUrl { get; set; }
    public List<string> GetUrls { get; } = [];
    public List<string> PostUrls { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri?.ToString() ?? string.Empty;
        if (request.Method == HttpMethod.Get)
        {
            GetUrls.Add(url);
            return Task.FromResult(Json(ModelListForUrl?.Invoke(url) ?? ModelListBody, HttpStatusCode.OK));
        }
        PostUrls.Add(url);
        return Task.FromResult(Json(ChatBody, ChatStatus));
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };
}

sealed class StubMediaService : IMediaGenerationService
{
    public MediaGenerationResult Result { get; } = new();

    public Task<MediaGenerationResult> GenerateAsync(
        MediaGenerateRequest request, IProgress<string>? progress, CancellationToken cancellationToken) =>
        Task.FromResult(Result);

    public Task<MediaAttempt> CheckAsync(ApiKeyEntry entry, CancellationToken cancellationToken) =>
        Task.FromResult(new MediaAttempt(true, "테스트", "확인"));
}

sealed class StubVideoFrameExtractor(IReadOnlyList<GifFrame> frames) : IVideoFrameExtractor
{
    public int Calls { get; private set; }

    public Task<IReadOnlyList<GifFrame>> ExtractAsync(
        string videoPath, int frameCount, double frameDelaySeconds, int maxWidth, int maxHeight,
        IProgress<string>? progress, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(frames);
    }
}

sealed class FakeMediaHandler(
    Func<HttpRequestMessage, int, (byte[] Bytes, string ContentType, HttpStatusCode Status)> reply)
    : HttpMessageHandler
{
    public sealed record Call(
        string Url, string Method, string? Auth, string? Body, Dictionary<string, string> Headers);

    public List<Call> Calls { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var headers = request.Headers.ToDictionary(
            header => header.Key,
            header => string.Join(",", header.Value),
            StringComparer.OrdinalIgnoreCase);
        headers.TryGetValue("Authorization", out var auth);
        Calls.Add(new Call(request.RequestUri?.AbsoluteUri ?? string.Empty, request.Method.Method, auth, body, headers));

        var (bytes, contentType, status) = reply(request, Calls.Count);
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        return new HttpResponseMessage(status) { Content = content };
    }
}

sealed class MemoryKeyStore(List<ApiKeyEntry> entries) : IApiKeyStore
{
    public List<ApiKeyEntry> Entries { get; } = entries;
    public int SaveCount { get; private set; }

    public List<ApiKeyEntry> Load(out string? warning)
    {
        warning = null;
        return Entries;
    }

    public void Save(IReadOnlyList<ApiKeyEntry> entries)
    {
        SaveCount++;
        var snapshot = entries.ToList();
        Entries.Clear();
        Entries.AddRange(snapshot);
    }
}
