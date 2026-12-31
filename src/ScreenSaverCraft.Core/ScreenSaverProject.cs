using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScreenSaverCraft.Core;

public sealed class ScreenSaverProject
{
    public string Name { get; set; } = "새 화면보호기";
    public string Version { get; set; } = "1.0";
    public int IdleSeconds { get; set; } = 600;

    /// <summary>
    /// 프로젝트를 식별하는 값. 등록된 .scr이 어느 프로젝트에서 만들어졌는지 구분해
    /// 같은 프로젝트의 이전 등록본만 정리할 때 사용한다. 1.32.0 이하 파일에는 없으며 로드 시 새로 만든다.
    /// </summary>
    public string ProjectId { get; set; } = Guid.NewGuid().ToString("N");

    public SaverOptions Options { get; set; } = new();

    /// <summary>템플릿별로 마지막으로 사용한 옵션 스냅샷. 키는 템플릿 ID다.</summary>
    public Dictionary<string, SaverOptions> TemplateOptions { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 모니터별 개별 템플릿·옵션. 키는 Windows 표시 장치 이름(예: \\.\DISPLAY1)이다.
    /// 이 사전에 항목이 없는 모니터는 공통 설정(<see cref="Options"/>)을 사용한다.
    /// </summary>
    public Dictionary<string, SaverOptions> MonitorOptions { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>화면보호기가 순환 표시할 템플릿 ID 목록. 비어 있으면 현재 템플릿만 표시한다.</summary>
    public List<string> PlaylistTemplates { get; set; } = [];

    /// <summary>재생목록 항목을 바꾸는 간격(초).</summary>
    public int PlaylistSeconds { get; set; } = 30;

    /// <summary>재생목록을 순환마다 섞어서 재생할지 여부.</summary>
    public bool PlaylistShuffle { get; set; } = false;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static ScreenSaverProject CreateDefault(string template = Templates.Starfield)
    {
        var project = new ScreenSaverProject
        {
            Options = new SaverOptions { Template = template }
        };
        project.CaptureCurrentTemplateOptions();
        return project;
    }

    /// <summary>현재 활성 옵션 객체를 해당 템플릿의 스냅샷으로 저장한다.</summary>
    public bool CaptureCurrentTemplateOptions()
    {
        if (Options is null) return false;
        var key = CanonicalTemplate(Options.Template) ?? Options.Template;
        if (string.IsNullOrWhiteSpace(key)) return false;
        TemplateOptions ??= new Dictionary<string, SaverOptions>(StringComparer.OrdinalIgnoreCase);
        var clone = Options.Clone();
        clone.Template = key;
        clone.MediaFiles ??= [];
        TemplateOptions[key] = clone;
        return true;
    }

    /// <summary>
    /// 저장된 템플릿 옵션의 복사본을 돌려준다. 저장본이 없으면 해당 템플릿의 기본값을 사용한다.
    /// 종료 시 잠금과 최대 FPS는 템플릿별 시각 옵션이 아니라 현재 프로젝트의 전역 설정으로 유지한다.
    /// </summary>
    public SaverOptions GetTemplateOptions(string template)
    {
        var key = CanonicalTemplate(template);
        if (key is null) return Options?.Clone() ?? new SaverOptions();

        SaverOptions result;
        if (TemplateOptions is not null &&
            TemplateOptions.TryGetValue(key, out var stored) && stored is not null)
        {
            result = stored.Clone();
        }
        else
        {
            result = new SaverOptions { Template = key };
        }

        result.Template = key;
        result.MediaFiles ??= [];
        if (Options is not null)
        {
            result.LockOnExit = Options.LockOnExit;
            result.MaxFps = Options.MaxFps;
        }
        return result;
    }

    /// <summary>
    /// 현재 템플릿 옵션을 저장한 뒤 대상 템플릿의 저장본(없으면 기본값)을 활성 옵션으로 적용한다.
    /// </summary>
    public bool ApplyTemplateOptions(string template)
    {
        var key = CanonicalTemplate(template);
        if (key is null || Options is null) return false;

        CaptureCurrentTemplateOptions();
        Options = GetTemplateOptions(key);
        CaptureCurrentTemplateOptions();
        return true;
    }

    /// <summary>지정한 모니터에 개별 설정이 있는지 여부.</summary>
    public bool HasMonitorOptions(string? monitorKey)
    {
        var key = NormalizeMonitorKey(monitorKey);
        return key is not null && MonitorOptions is not null &&
               MonitorOptions.TryGetValue(key, out var stored) && stored is not null;
    }

    /// <summary>
    /// 모니터별 설정의 복사본을 돌려준다. 개별 설정이 없으면 공통 설정의 복사본을 쓴다.
    /// 종료 시 잠금과 최대 FPS는 모니터별 시각 옵션이 아니라 프로젝트 전역 설정으로 유지한다.
    /// </summary>
    public SaverOptions GetMonitorOptions(string? monitorKey)
    {
        var key = NormalizeMonitorKey(monitorKey);
        if (key is not null && MonitorOptions is not null &&
            MonitorOptions.TryGetValue(key, out var stored) && stored is not null)
        {
            var result = stored.Clone();
            result.Template = CanonicalTemplate(result.Template) ?? Options?.Template ?? Templates.Starfield;
            result.MediaFiles ??= [];
            if (Options is not null)
            {
                result.LockOnExit = Options.LockOnExit;
                result.MaxFps = Options.MaxFps;
            }
            return result;
        }
        return Options?.Clone() ?? new SaverOptions();
    }

    /// <summary>모니터별 개별 설정을 저장한다. 기존 공통 설정은 그대로 둔다.</summary>
    public bool SetMonitorOptions(string? monitorKey, SaverOptions options)
    {
        var key = NormalizeMonitorKey(monitorKey);
        if (key is null || options is null) return false;
        MonitorOptions ??= new Dictionary<string, SaverOptions>(StringComparer.OrdinalIgnoreCase);
        var clone = options.Clone();
        clone.Template = CanonicalTemplate(clone.Template) ?? Options?.Template ?? Templates.Starfield;
        clone.MediaFiles ??= [];
        MonitorOptions[key] = clone;
        return true;
    }

    /// <summary>모니터별 개별 설정을 제거해 공통 설정을 쓰도록 되돌린다.</summary>
    public bool RemoveMonitorOptions(string? monitorKey)
    {
        var key = NormalizeMonitorKey(monitorKey);
        return key is not null && MonitorOptions is not null && MonitorOptions.Remove(key);
    }

    /// <summary>현재 템플릿·모든 템플릿 스냅샷·모니터별 설정에 들어 있는 미디어·워터마크 자산 이름을 돌려준다.</summary>
    public IEnumerable<string> AllMediaFiles()
    {
        if (Options?.MediaFiles is { } current)
            foreach (var asset in current) yield return asset;
        if (!string.IsNullOrWhiteSpace(Options?.WatermarkImage))
            yield return Options.WatermarkImage;
        if (!string.IsNullOrWhiteSpace(Options?.BackgroundMusic))
            yield return Options.BackgroundMusic;

        if (TemplateOptions is not null)
            foreach (var snapshot in TemplateOptions.Values)
            {
                if (snapshot?.MediaFiles is { } files)
                    foreach (var asset in files) yield return asset;
                if (!string.IsNullOrWhiteSpace(snapshot?.WatermarkImage))
                    yield return snapshot.WatermarkImage;
                if (!string.IsNullOrWhiteSpace(snapshot?.BackgroundMusic))
                    yield return snapshot.BackgroundMusic;
            }

        if (MonitorOptions is not null)
            foreach (var snapshot in MonitorOptions.Values)
            {
                if (snapshot?.MediaFiles is { } files)
                    foreach (var asset in files) yield return asset;
                if (!string.IsNullOrWhiteSpace(snapshot?.WatermarkImage))
                    yield return snapshot.WatermarkImage;
                if (!string.IsNullOrWhiteSpace(snapshot?.BackgroundMusic))
                    yield return snapshot.BackgroundMusic;
            }
    }

    private static string? NormalizeMonitorKey(string? key)
    {
        var trimmed = key?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > 128 ? null : trimmed;
    }

    private static string? CanonicalTemplate(string? template) =>
        Templates.All.FirstOrDefault(t => string.Equals(t, template, StringComparison.OrdinalIgnoreCase));
}
