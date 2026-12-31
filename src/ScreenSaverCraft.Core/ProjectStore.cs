using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace ScreenSaverCraft.Core;

/// <summary>프로젝트 파일(*.ssproj) 및 미디어 자산 관리.</summary>
public static class ProjectStore
{
    public const string FileExtension = ".ssproj";
    public const string BackupExtension = ".bak";
    public const string ConfigEntry = "config.json";
    public const string AssetsFolder = "assets/";

    // 신뢰하지 않는 *.ssproj / 내장 패키지를 펼칠 때의 상한. 동영상처럼 큰 파일도 허용하도록 넉넉하게 잡는다.
    private const long MaxConfigBytes = 2 * 1024 * 1024;
    private const long MaxAssetBytes = 500L * 1024 * 1024;
    private const long MaxTotalAssetBytes = 2L * 1024 * 1024 * 1024;

    public static string AppDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AhBiYout Screen SaverCraft");

    /// <summary>1.43.1 이하(구 명칭)가 설정·미디어를 저장하던 폴더.</summary>
    public static string LegacyAppDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Windows Screen SaverCraft");

    public static string MediaDirectory => Path.Combine(AppDataRoot, "Media");

    private static int _legacyMigrationDone;

    /// <summary>
    /// 프로세스당 한 번만 구 명칭 데이터 폴더의 내용을 새 폴더로 비파괴 복사한다.
    /// 이미 새 폴더에 있는 파일은 덮어쓰지 않고, 구 폴더는 지우지 않는다.
    /// AppDataRoot getter 안에서는 호출하지 않아 재진입을 방지한다.
    /// </summary>
    public static void EnsureLegacyDataMigrated()
    {
        if (Interlocked.Exchange(ref _legacyMigrationDone, 1) != 0) return;
        try { MigrateLegacyData(LegacyAppDataRoot, AppDataRoot); }
        catch { /* 마이그레이션 실패가 앱 시작이나 프로젝트 저장을 막지 않게 한다. */ }
    }

    /// <summary>
    /// legacyRoot 아래의 파일을 newRoot로 비파괴 복사하고 복사한 파일 수를 돌려준다.
    /// 대상에 이미 있는 파일은 건너뛰며, 원본 파일은 삭제하지 않는다. 테스트할 수 있게 경로를 인자로 받는다.
    /// </summary>
    public static int MigrateLegacyData(string? legacyRoot, string? newRoot)
    {
        if (string.IsNullOrWhiteSpace(legacyRoot) || string.IsNullOrWhiteSpace(newRoot)) return 0;
        string legacyFull, newFull;
        try
        {
            legacyFull = Path.GetFullPath(legacyRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            newFull = Path.GetFullPath(newRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch { return 0; }

        var separator = Path.DirectorySeparatorChar;
        if (string.Equals(legacyFull, newFull, StringComparison.OrdinalIgnoreCase) ||
            newFull.StartsWith(legacyFull + separator, StringComparison.OrdinalIgnoreCase))
            return 0;
        if (!Directory.Exists(legacyFull)) return 0;

        string[] files;
        try
        {
            files = Directory.EnumerateFiles(legacyFull, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true
            }).ToArray();
        }
        catch
        {
            return 0;
        }

        var copied = 0;
        foreach (var source in files)
        {
            try
            {
                var fileName = Path.GetFileName(source);
                if (fileName.Equals("error.log", StringComparison.OrdinalIgnoreCase) ||
                    fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                    fileName.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                    continue;

                var relative = Path.GetRelativePath(legacyFull, source);
                var target = Path.Combine(newFull, relative);
                if (File.Exists(target)) continue;

                var targetDirectory = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(targetDirectory)) Directory.CreateDirectory(targetDirectory);
                File.Copy(source, target, overwrite: false);
                copied++;
            }
            catch
            {
                // 잠긴 파일이나 권한 오류는 건너뛰고 나머지 파일의 복사를 계속한다.
            }
        }
        return copied;
    }

    public static void EnsureDirectories()
    {
        EnsureLegacyDataMigrated();
        Directory.CreateDirectory(AppDataRoot);
        Directory.CreateDirectory(MediaDirectory);
    }

    public static string ImportMedia(string sourcePath)
    {
        EnsureDirectories();
        if (!File.Exists(sourcePath))
            throw new FileNotFoundException("미디어 파일을 찾을 수 없습니다.", sourcePath);

        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        var name = $"{Guid.NewGuid():N}{extension}";
        File.Copy(sourcePath, Path.Combine(MediaDirectory, name), overwrite: true);
        return name;
    }

    public static string? ResolveMedia(string? assetName)
    {
        if (string.IsNullOrWhiteSpace(assetName)) return null;
        var name = Path.GetFileName(assetName);
        var path = Path.Combine(MediaDirectory, name);
        if (File.Exists(path)) return path;
        // 마이그레이션 중 복사가 실패한 자산도 구 미디어 폴더에서 바로 찾는다.
        var legacyPath = Path.Combine(LegacyAppDataRoot, "Media", name);
        return File.Exists(legacyPath) ? legacyPath : null;
    }

    /// <summary>
    /// 생성 요청을 취소하거나 되돌릴 때 버려진 내부 자산만 정리한다.
    /// 파일 이름만 받고 경로가 섞인 값은 거부하므로 임의 위치를 삭제할 수 없다.
    /// </summary>
    public static bool DeleteMedia(string? assetName)
    {
        if (string.IsNullOrWhiteSpace(assetName)) return false;
        var name = Path.GetFileName(assetName);
        if (!string.Equals(name, assetName, StringComparison.Ordinal) ||
            name.Contains("..", StringComparison.Ordinal) ||
            name.Contains(':') || name.Contains('/') || name.Contains('\\')) return false;
        var path = Path.Combine(MediaDirectory, name);
        if (!File.Exists(path)) return false;
        try { File.Delete(path); return true; }
        catch { return false; }
    }

    /// <summary>신뢰할 수 없는 설정에서 로드한 프로젝트를 최소한 사용 가능한 상태로 보정한다.</summary>
    internal static ScreenSaverProject Normalize(ScreenSaverProject project)
    {
        project.Name ??= "새 화면보호기";
        project.Version ??= "1.0";
        // 1.32.0 이하에서 만든 프로젝트 파일·패키지는 식별자가 없다. 같은 프로젝트로 다시 저장하면 유지된다.
        if (string.IsNullOrWhiteSpace(project.ProjectId) ||
            project.ProjectId.Length > 64)
            project.ProjectId = Guid.NewGuid().ToString("N");
        if (project.IdleSeconds < 60 || project.IdleSeconds > 86400) project.IdleSeconds = 600;
        project.Options ??= new SaverOptions();
        project.Options.MediaFiles ??= [];
        project.Options.MediaFiles = project.Options.MediaFiles
            .Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
        SanitizeWatermarkImage(project.Options);
        SanitizeBackgroundMusic(project.Options);
        SanitizeRandomExcludedKeys(project.Options);
        if (string.IsNullOrWhiteSpace(project.Options.Template) ||
            !Templates.All.Contains(project.Options.Template, StringComparer.Ordinal))
            project.Options.Template = Templates.Starfield;
        SanitizeNumbers(project.Options);
        NormalizeTemplateOptions(project);
        NormalizeMonitorOptions(project);
        NormalizePlaylist(project);
        project.CaptureCurrentTemplateOptions();
        return project;
    }

    /// <summary>모니터별 설정의 키와 옵션 값을 신뢰할 수 없는 입력에서도 안전하게 보정한다.</summary>
    private static void NormalizeMonitorOptions(ScreenSaverProject project)
    {
        project.MonitorOptions ??= new Dictionary<string, SaverOptions>(StringComparer.OrdinalIgnoreCase);
        var cleaned = new Dictionary<string, SaverOptions>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in project.MonitorOptions.Take(16))
        {
            var key = pair.Key?.Trim();
            if (string.IsNullOrEmpty(key) || key.Length > 128) continue;
            var options = pair.Value ?? new SaverOptions();
            // 비정상 숫자(1e999 -> Infinity 등)는 JSON 복제 자체를 깨뜨리므로 먼저 보정한다.
            SanitizeNumbers(options);
            options = options.Clone();
            options.Template = Templates.All.FirstOrDefault(t =>
                string.Equals(t, options.Template, StringComparison.OrdinalIgnoreCase))
                ?? project.Options.Template;
            options.MediaFiles ??= [];
            options.MediaFiles = options.MediaFiles
                .Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
            SanitizeWatermarkImage(options);
            SanitizeBackgroundMusic(options);
            SanitizeRandomExcludedKeys(options);
            SanitizeNumbers(options);
            options.LockOnExit = project.Options.LockOnExit;
            options.MaxFps = project.Options.MaxFps;
            cleaned[key] = options;
        }
        project.MonitorOptions = cleaned;
    }

    private static void NormalizeTemplateOptions(ScreenSaverProject project)
    {
        project.TemplateOptions ??= new Dictionary<string, SaverOptions>(StringComparer.OrdinalIgnoreCase);
        var cleaned = new Dictionary<string, SaverOptions>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in project.TemplateOptions)
        {
            var key = Templates.All.FirstOrDefault(t =>
                string.Equals(t, pair.Key, StringComparison.OrdinalIgnoreCase));
            if (key is null) continue;
            var snapshot = pair.Value ?? new SaverOptions { Template = key };
            snapshot.Template = key;
            snapshot.MediaFiles ??= [];
            snapshot.MediaFiles = snapshot.MediaFiles
                .Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
            SanitizeWatermarkImage(snapshot);
            SanitizeBackgroundMusic(snapshot);
            SanitizeRandomExcludedKeys(snapshot);
            SanitizeNumbers(snapshot);
            cleaned[key] = snapshot;
        }
        project.TemplateOptions = cleaned;
    }

    /// <summary>재생목록 항목을 실제 템플릿 ID로 정리하고, 간격을 보정하며 옵션 스냅샷을 보장한다.</summary>
    private static void NormalizePlaylist(ScreenSaverProject project)
    {
        project.PlaylistTemplates ??= [];
        project.PlaylistTemplates = project.PlaylistTemplates
            .Where(template => !string.IsNullOrWhiteSpace(template))
            .Select(template => Templates.All.FirstOrDefault(t =>
                string.Equals(t, template, StringComparison.OrdinalIgnoreCase)))
            .Where(template => template is not null)
            .Select(template => template!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (project.PlaylistSeconds < 5 || project.PlaylistSeconds > 3600)
            project.PlaylistSeconds = 30;
        // 재생목록에 들어간 템플릿도 옵션 스냅샷을 갖게 해 미디어 자산이 패키지에서 빠지지 않게 한다.
        foreach (var template in project.PlaylistTemplates)
        {
            if (project.TemplateOptions.ContainsKey(template)) continue;
            project.TemplateOptions[template] = new SaverOptions { Template = template };
        }
    }

    /// <summary>워터마크 이미지는 내부 자산 파일 이름만 허용하고 경로가 섞인 값은 버린다.</summary>
    private static void SanitizeWatermarkImage(SaverOptions options)
    {
        var value = options.WatermarkImage?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            options.WatermarkImage = string.Empty;
            return;
        }
        var name = Path.GetFileName(value);
        options.WatermarkImage = IsSafeAssetName(name) &&
            string.Equals(name, value, StringComparison.OrdinalIgnoreCase)
            ? name
            : string.Empty;
    }

    /// <summary>배경 음악은 내부 자산 파일 이름만 허용하고 볼륨 범위를 보정한다.</summary>
    private static void SanitizeBackgroundMusic(SaverOptions options)
    {
        var value = options.BackgroundMusic?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            options.BackgroundMusic = string.Empty;
        }
        else
        {
            var name = Path.GetFileName(value);
            options.BackgroundMusic = IsSafeAssetName(name) &&
                string.Equals(name, value, StringComparison.OrdinalIgnoreCase)
                ? name
                : string.Empty;
        }
        if (!double.IsFinite(options.BackgroundMusicVolume))
            options.BackgroundMusicVolume = 0.5;
        options.BackgroundMusicVolume = Math.Clamp(options.BackgroundMusicVolume, 0, 1);
    }

    /// <summary>랜덤 제외 키는 식별자 형태 토큰만 남기고 중복을 제거한다.</summary>
    private static void SanitizeRandomExcludedKeys(SaverOptions options)
    {
        var value = options.RandomExcludedKeys ?? string.Empty;
        var keys = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(key => key.Length <= 64 && key.All(ch => char.IsLetterOrDigit(ch) || ch == '_'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(64);
        options.RandomExcludedKeys = string.Join(",", keys);
    }

    /// <summary>
    /// JSON의 1e999 같은 지수 표기는 double.PositiveInfinity로 deserialize될 수 있다.
    /// 신뢰할 수 없는 프로젝트에서 비정상 숫자가 렌더 루프·SkiaSharp로 흘러가지 않게 기본값으로 되돌린다.
    /// </summary>
    private static void SanitizeNumbers(SaverOptions options)
    {
        var defaults = new SaverOptions();
        foreach (var property in typeof(SaverOptions).GetProperties())
        {
            if (!property.CanRead || !property.CanWrite) continue;
            if (property.PropertyType == typeof(double))
            {
                var value = property.GetValue(options) as double? ?? 0;
                if (double.IsFinite(value) && Math.Abs(value) <= 1_000_000) continue;
                var fallback = property.GetValue(defaults) as double? ?? 0;
                property.SetValue(options, double.IsFinite(fallback) ? fallback : 0);
            }
            else if (property.PropertyType == typeof(int))
            {
                var value = property.GetValue(options) as int? ?? 0;
                if (Math.Abs((long)value) <= 10_000_000) continue;
                property.SetValue(options, property.GetValue(defaults) as int? ?? 0);
            }
        }
    }

    public static void Save(ScreenSaverProject project, string filePath)
    {
        Normalize(project);
        EnsureDirectories();
        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var configJson = System.Text.Json.JsonSerializer.Serialize(project, ScreenSaverProject.JsonOptions);
        // 고정 임시 이름은 동시 저장에서 충돌하므로 GUID를 붙인다.
        var temp = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = File.Create(temp))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                var configEntry = zip.CreateEntry(ConfigEntry, CompressionLevel.Optimal);
                using (var writer = new StreamWriter(configEntry.Open()))
                    writer.Write(configJson);

                // 엔트리 이름은 파일명이므로 중복 제거도 파일명 기준으로 해야 ZIP에 같은 엔트리가 두 번 생기지 않는다.
                // 템플릿별 스냅샷에 남은 미디어도 현재 템플릿과 함께 패키지에 포함한다.
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var asset in project.AllMediaFiles())
                {
                    var name = Path.GetFileName(asset);
                    var source = ResolveMedia(asset);
                    if (source is null || !seen.Add(name)) continue;
                    var entry = zip.CreateEntry(AssetsFolder + name, CompressionLevel.Optimal);
                    using var input = File.OpenRead(source);
                    using var output = entry.Open();
                    input.CopyTo(output);
                }
            }

            // 기존 파일은 교체 전에 .bak으로 보관한다. 백업 실패가 본 저장을 막지는 않는다.
            if (File.Exists(filePath))
            {
                var backup = filePath + BackupExtension;
                var backupTemp = $"{backup}.{Guid.NewGuid():N}.tmp";
                try
                {
                    File.Copy(filePath, backupTemp, overwrite: true);
                    File.Move(backupTemp, backup, overwrite: true);
                }
                catch
                {
                    try { File.Delete(backupTemp); } catch { /* 임시 백업 정리 실패는 무시 */ }
                }
            }
            // 삭제 후 이동하면 그 사이 실패 시 기존 파일이 사라진다. 덮어쓰기 이동으로 원자적으로 교체한다.
            File.Move(temp, filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static ScreenSaverProject Load(string filePath)
    {
        if (!File.Exists(filePath)) throw new FileNotFoundException("프로젝트 파일을 찾을 수 없습니다.", filePath);

        try
        {
            return LoadCore(filePath);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException
                                       or UnauthorizedAccessException or NotSupportedException)
        {
            // 원본이 손상되었거나 읽을 수 없으면 직전 저장본(.bak)으로 자동 복구한다.
            var backup = filePath + BackupExtension;
            if (!File.Exists(backup)) throw;
            try
            {
                return LoadCore(backup);
            }
            catch
            {
                // 백업도 실패하면 아래에서 원본 예외를 그대로 전달한다.
            }
            throw;
        }
    }

    private static ScreenSaverProject LoadCore(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var configEntry = zip.GetEntry(ConfigEntry)
            ?? throw new InvalidDataException("올바른 AhBiYout Screen SaverCraft 프로젝트 파일이 아닙니다.");
        if (configEntry.Length > MaxConfigBytes) throw new InvalidDataException("프로젝트 설정 파일이 너무 큽니다.");
        string json;
        using (var configStream = configEntry.Open())
            json = ReadBoundedText(configStream, MaxConfigBytes);

        var project = Normalize(
            System.Text.Json.JsonSerializer.Deserialize<ScreenSaverProject>(json, ScreenSaverProject.JsonOptions)
            ?? throw new InvalidDataException("프로젝트 설정을 읽을 수 없습니다."));

        ExtractAssets(zip);
        return project;
    }

    /// <summary>임베드된 프로젝트(zip)를 임시 폴더에 펼치고 프로젝트를 로드한다.</summary>
    public static ScreenSaverProject LoadFromPackage(byte[] packageBytes)
    {
        EnsureDirectories();
        using var stream = new MemoryStream(packageBytes);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var configEntry = zip.GetEntry(ConfigEntry)
            ?? throw new InvalidDataException("화면보호기에 포함된 설정을 찾을 수 없습니다.");
        if (configEntry.Length > MaxConfigBytes) throw new InvalidDataException("화면보호기 설정 파일이 너무 큽니다.");
        string json;
        using (var configStream = configEntry.Open())
            json = ReadBoundedText(configStream, MaxConfigBytes);
        var project = Normalize(
            System.Text.Json.JsonSerializer.Deserialize<ScreenSaverProject>(json, ScreenSaverProject.JsonOptions)
            ?? throw new InvalidDataException("화면보호기 설정을 읽을 수 없습니다."));

        ExtractAssets(zip);
        return project;
    }

    /// <summary>
    /// 등록된 .scr에 들어 있는 설정 요약. 목록 표시·적용에 필요한 값만 읽고 미디어 자산은 풀지 않는다.
    /// HasProjectId가 false면 1.32.0 이하에서 만든 패키지이므로 이름으로만 같은 프로젝트를 추정한다.
    /// </summary>
    public sealed record ScreensaverPackageSummary(
        string Name, string Version, int IdleSeconds, string ProjectId, bool HasProjectId);

    /// <summary>
    /// .scr 파일에서 임베드된 패키지의 설정 요약을 읽는다. 파일 전체를 메모리에 올리지 않도록
    /// 패키지 구간만 잘라 ZIP으로 연다.
    /// </summary>
    public static ScreensaverPackageSummary? TryReadPackageSummary(string scrPath)
    {
        try
        {
            if (!File.Exists(scrPath)) return null;
            using var file = File.OpenRead(scrPath);
            if (!ScrPacker.TryGetEmbeddedPackageRange(file, out var start, out var length)) return null;
            using var segment = new PackageSegmentStream(file, start, length);
            return ReadPackageSummary(segment);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    public static ScreensaverPackageSummary? ReadPackageSummary(byte[] packageBytes)
    {
        using var stream = new MemoryStream(packageBytes, writable: false);
        return ReadPackageSummary(stream);
    }

    public static ScreensaverPackageSummary? ReadPackageSummary(Stream packageStream)
    {
        try
        {
            using var zip = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: true);
            var configEntry = zip.GetEntry(ConfigEntry);
            if (configEntry is null || configEntry.Length > MaxConfigBytes) return null;
            string json;
            using (var configStream = configEntry.Open())
                json = ReadBoundedText(configStream, MaxConfigBytes);

            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var projectId = ReadStringProperty(root, "ProjectId")?.Trim() ?? string.Empty;
            var name = ReadStringProperty(root, "Name")?.Trim() ?? string.Empty;
            var version = ReadStringProperty(root, "Version")?.Trim() ?? string.Empty;
            var idle = 600;
            if (TryGetProperty(root, "IdleSeconds", out var idleElement) &&
                idleElement.ValueKind == JsonValueKind.Number &&
                idleElement.TryGetInt32(out var parsed))
                idle = Math.Clamp(parsed, 60, 86400);

            return new ScreensaverPackageSummary(
                name, version, idle, projectId, projectId.Length > 0);
        }
        catch (InvalidDataException) { return null; }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    private static string? ReadStringProperty(JsonElement root, string name) =>
        TryGetProperty(root, name, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;

    // 프로젝트 JSON은 기본적으로 PascalCase지만, 직접 만든 파일은 camelCase일 수 있어 대소문자를 무시한다.
    private static bool TryGetProperty(JsonElement root, string name, out JsonElement value)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            value = property.Value;
            return true;
        }
        value = default;
        return false;
    }

    /// <summary>ZIP으로 열 수 있도록 .scr 안의 패키지 구간만 파일처럼 보이게 하는 읽기 전용 스트림.</summary>
    private sealed class PackageSegmentStream : Stream
    {
        private readonly Stream _source;
        private readonly long _start;
        private readonly long _length;
        private long _position;

        public PackageSegmentStream(Stream source, long start, long length)
        {
            if (!source.CanRead || !source.CanSeek)
                throw new ArgumentException("읽기·탐색 가능한 스트림이 필요합니다.", nameof(source));
            if (start < 0 || length < 0 || start + length > source.Length)
                throw new ArgumentOutOfRangeException(nameof(length));
            _source = source;
            _start = start;
            _length = length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set
            {
                if (value < 0 || value > _length)
                    throw new ArgumentOutOfRangeException(nameof(value));
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = _length - _position;
            if (remaining <= 0) return 0;
            if (count > remaining) count = (int)remaining;
            _source.Position = _start + _position;
            var read = _source.Read(buffer, offset, count);
            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            var target = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };
            if (target < 0 || target > _length)
                throw new IOException("스트림 범위를 벗어난 위치입니다.");
            _position = target;
            return _position;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static void ExtractAssets(ZipArchive zip)
    {
        EnsureDirectories();
        var installed = new List<string>();
        var backups = new List<(string Backup, string Target)>();
        // 같은 이름(대소문자 포함)의 엔트리가 여러 개면 마지막 것이 덮어쓰고 롤백도 꼬인다. 첫 것만 적용한다.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        try
        {
            foreach (var entry in zip.Entries.Where(e =>
                         e.FullName.StartsWith(AssetsFolder, StringComparison.OrdinalIgnoreCase)))
            {
                var name = Path.GetFileName(entry.FullName);
                if (!IsSafeAssetName(name) || !seen.Add(name)) continue;
                if (entry.Length > MaxAssetBytes)
                    throw new InvalidDataException("프로젝트에 포함된 미디어 파일이 너무 큽니다.");

                var target = Path.Combine(MediaDirectory, name);
                var isNew = !File.Exists(target);
                // 기존 파일은 나중 엔트리 실패 시 되돌릴 수 있게 백업한다.
                if (!isNew)
                {
                    // 대상 이름이 길어도 임시 이름은 짧게 유지해 Windows 파일명 컴포넌트 제한을 넘지 않게 한다.
                    var backup = Path.Combine(MediaDirectory, Guid.NewGuid().ToString("N") + ".bak");
                    File.Copy(target, backup, overwrite: false);
                    backups.Add((backup, target));
                }
                // 헤더의 Length는 위조될 수 있다. 임시 파일에 실제로 받은 바이트를 쓰고 상한을 검사한다.
                var temp = Path.Combine(MediaDirectory, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using (var input = entry.Open())
                    using (var output = File.Create(temp))
                        total += CopyBounded(input, output, MaxAssetBytes, total, MaxTotalAssetBytes);
                    File.Move(temp, target, overwrite: true);
                    if (isNew) installed.Add(target);
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }

            foreach (var (backup, _) in backups)
            {
                try { File.Delete(backup); } catch { /* 백업 정리 실패는 무시 */ }
            }
        }
        catch
        {
            // 부분 실패 시 새 파일은 지우고 덮어쓴 파일은 원래 내용으로 되돌린다.
            foreach (var file in installed)
            {
                try { File.Delete(file); } catch { /* 롤백 실패는 무시 */ }
            }
            foreach (var (backup, target) in backups.AsEnumerable().Reverse())
            {
                try
                {
                    if (File.Exists(backup)) File.Move(backup, target, overwrite: true);
                }
                catch { /* 롤백 실패는 무시 */ }
            }
            throw;
        }
    }

    private static readonly HashSet<string> ReservedNames = new(
        new[] { "CON", "PRN", "AUX", "NUL" }
            .Concat(Enumerable.Range(1, 9).Select(i => $"COM{i}"))
            .Concat(Enumerable.Range(1, 9).Select(i => $"LPT{i}")),
        StringComparer.OrdinalIgnoreCase);

    // Windows는 첫 점 앞의 이름이 예약 이름이면 확장자가 여러 개여도 같은 장치로 처리한다.
    // 예: NUL.txt.tmp, CON.foo.bar. COM¹/LPT¹ 같은 위첨자 형태도 예약된다.
    private static string DeviceStem(string name) => name.Split('.', 2)[0]
        .TrimEnd(' ', '.')
        .Replace('¹', '1').Replace('²', '2').Replace('³', '3');

    private static bool IsSafeAssetName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name is not ("." or "..") &&
        name.Length <= 255 &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !ReservedNames.Contains(DeviceStem(name)) &&
        name[^1] is not ('.' or ' ');

    private static long CopyBounded(Stream input, Stream output, long maxBytes,
        long totalSoFar = 0, long totalMax = long.MaxValue)
    {
        var buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            copied += read;
            if (copied > maxBytes)
                throw new InvalidDataException("프로젝트에 포함된 파일이 허용 크기를 초과했습니다.");
            if (totalSoFar + copied > totalMax)
                throw new InvalidDataException("프로젝트에 포함된 미디어 총 크기가 너무 큽니다.");
            output.Write(buffer, 0, read);
        }
        return copied;
    }

    private static string ReadBoundedText(Stream input, long maxBytes)
    {
        using var buffer = new MemoryStream();
        CopyBounded(input, buffer, maxBytes);
        var bytes = buffer.ToArray();
        // PowerShell 5.1 등이 저장한 BOM 있는 UTF-8도 그대로 읽을 수 있게 한다.
        var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
    }

    public static byte[] CreatePackage(ScreenSaverProject project)
    {
        Normalize(project);
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var json = System.Text.Json.JsonSerializer.Serialize(project, ScreenSaverProject.JsonOptions);
            var configEntry = zip.CreateEntry(ConfigEntry, CompressionLevel.Optimal);
            using (var writer = new StreamWriter(configEntry.Open())) writer.Write(json);

            // 엔트리 이름은 파일명이므로 중복 제거도 파일명 기준으로 해야 ZIP에 같은 엔트리가 두 번 생기지 않는다.
            // 템플릿별 스냅샷에 남은 미디어도 현재 템플릿과 함께 패키지에 포함한다.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var asset in project.AllMediaFiles())
            {
                var name = Path.GetFileName(asset);
                var source = ResolveMedia(asset);
                if (source is null || !seen.Add(name)) continue;
                var entry = zip.CreateEntry(AssetsFolder + name, CompressionLevel.Optimal);
                using var input = File.OpenRead(source);
                using var output = entry.Open();
                input.CopyTo(output);
            }
        }
        return stream.ToArray();
    }
}
