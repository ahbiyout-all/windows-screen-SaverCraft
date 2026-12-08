using ScreenSaverCraft.App.Ai;
using ScreenSaverCraft.App.Options;
using ScreenSaverCraft.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>생성 결과를 프로젝트 옵션에 반영한 내용.</summary>
internal sealed record MediaApplyResult(string Template, int AddedCount, string PresetId, string Summary);

/// <summary>
/// AI가 만든 이미지·영상을 편집기 프로젝트에 연결할 때 옵션까지 함께 구성한다.
/// 생성 자산은 이미 ProjectStore.ImportMedia가 내부 자산 이름으로 저장하므로 여기서는 이름만 다루고,
/// 잠금 설정과 임의 경로는 건드리지 않는다.
/// </summary>
internal static class MediaProjectApplier
{
    private static readonly HashSet<string> ImageExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif" };

    private static readonly HashSet<string> VideoExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".wmv", ".avi", ".mkv", ".webm", ".gif" };

    public static MediaApplyResult Apply(
        SaverOptions options, IReadOnlyList<MediaGeneratedAsset> assets, string prompt)
    {
        if (assets.Count == 0)
            return new MediaApplyResult(options.Template, 0, TemplatePresetCatalog.Base, string.Empty);

        // 옵션을 바꾸기 전에 추가할 수 있는 자산을 먼저 확정한다. 경로형·중복 자산만 있으면
        // 템플릿과 프리셋을 건드리지 않고 그대로 돌려주어야 한다.
        var valid = assets.FirstOrDefault(a => IsInternalAsset(
            a.AssetName, a.Kind == MediaKind.Image ? ImageExtensions : VideoExtensions));
        if (valid is null)
            return new MediaApplyResult(options.Template, 0, TemplatePresetCatalog.Base,
                " (안전한 내부 자산이 없어 미디어 목록과 옵션을 바꾸지 않았습니다.)");

        var kind = valid.Kind;
        var extensions = kind == MediaKind.Image ? ImageExtensions : VideoExtensions;
        var seen = new HashSet<string>(options.MediaFiles, StringComparer.OrdinalIgnoreCase);
        var candidates = assets
            .Where(a => a.Kind == kind && IsInternalAsset(a.AssetName, extensions) && seen.Add(a.AssetName))
            .ToList();
        if (candidates.Count == 0)
            return new MediaApplyResult(options.Template, 0, TemplatePresetCatalog.Base,
                " (이미 모두 추가된 미디어여서 옵션을 바꾸지 않았습니다.)");

        var target = kind == MediaKind.Image ? Templates.Slideshow : Templates.Video;
        var switched = !string.Equals(options.Template, target, StringComparison.Ordinal);
        var analysis = AiPromptAnalyzer.Analyze(prompt);
        var preset = TemplatePresetCatalog.Resolve(target, analysis.Mood, analysis.Adjectives);
        TemplatePresetCatalog.Apply(options, preset, target);

        var text = AiPromptAnalyzer.Normalize(prompt);
        var slow = Contains(text, "천천히", "느리게", "느린");
        var fast = Contains(text, "빠르게", "빨리", "급하게");

        string details;
        if (kind == MediaKind.Image)
        {
            options.Transition = ChooseTransition(text, analysis.Mood);
            options.SlideDuration = slow ? 9.0 : fast ? 3.0 : 5.0;
            options.TransitionDuration = options.Transition == "none"
                ? 0
                : Math.Min(options.SlideDuration / 2, slow ? 1.5 : fast ? 0.4 : 0.8);
            options.KenBurns = !Contains(text, "고정", "정지") && analysis.Mood != "미니멀";
            options.Loop = true;
            options.Shuffle = assets.Count > 1 && Contains(text, "셔플", "무작위");
            details = $"전환 '{TransitionName(options.Transition)}' " +
                      $"{options.TransitionDuration.ToString("0.0", CultureInfo.InvariantCulture)}초, " +
                      $"표시 {options.SlideDuration.ToString("0.0", CultureInfo.InvariantCulture)}초";
        }
        else
        {
            options.Mute = !Contains(text, "소리", "음향", "음소거해제");
            options.PlaybackRate = slow ? 0.5 : fast ? 1.5 : 1.0;
            options.GifFps = 0;
            options.Loop = true;
            options.Shuffle = assets.Count > 1 && Contains(text, "셔플", "무작위");
            details = $"재생 속도 {options.PlaybackRate.ToString("0.##", CultureInfo.InvariantCulture)}배, 음소거 " +
                      (options.Mute ? "사용" : "해제");
        }

        // 프리셋과 키워드 설정을 스키마 범위·step에 다시 맞춘다.
        AiProjectValidator.NormalizeOptions(options, target);

        foreach (var asset in candidates) options.MediaFiles.Add(asset.AssetName);

        var templateName = TemplateCatalog.Get(target).Name;
        var lead = switched
            ? $"미디어 종류에 맞춰 템플릿을 '{templateName}'로 바꾸고"
            : $"'{templateName}' 템플릿에서";
        var summary =
            $" ({lead} AI 프리셋 '{preset.Name}' 기준으로 {details} 설정했습니다.)";
        return new MediaApplyResult(target, candidates.Count, preset.Id, summary);
    }

    /// <summary>
    /// 기존 프로젝트에 미디어를 적용할 때 대상 템플릿의 저장본을 먼저 적용한다.
    /// 추가할 자산이 없으면 현재 템플릿을 바꾸지 않는다.
    /// </summary>
    public static MediaApplyResult Apply(
        ScreenSaverProject project, IReadOnlyList<MediaGeneratedAsset> assets, string prompt)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (assets.Count == 0)
            return new MediaApplyResult(project.Options.Template, 0, TemplatePresetCatalog.Base, string.Empty);

        var valid = assets.FirstOrDefault(a => IsInternalAsset(
            a.AssetName, a.Kind == MediaKind.Image ? ImageExtensions : VideoExtensions));
        if (valid is null)
            return new MediaApplyResult(project.Options.Template, 0, TemplatePresetCatalog.Base,
                " (안전한 내부 자산이 없어 미디어 목록과 옵션을 바꾸지 않았습니다.)");

        var target = valid.Kind == MediaKind.Image ? Templates.Slideshow : Templates.Video;
        var targetOptions = project.GetTemplateOptions(target);
        var extensions = valid.Kind == MediaKind.Image ? ImageExtensions : VideoExtensions;
        var seen = new HashSet<string>(targetOptions.MediaFiles, StringComparer.OrdinalIgnoreCase);
        var hasCandidate = assets.Any(a =>
            a.Kind == valid.Kind && IsInternalAsset(a.AssetName, extensions) && seen.Add(a.AssetName));
        if (!hasCandidate)
            return new MediaApplyResult(project.Options.Template, 0, TemplatePresetCatalog.Base,
                " (이미 모두 추가된 미디어여서 옵션을 바꾸지 않았습니다.)");

        project.ApplyTemplateOptions(target);
        var result = Apply(project.Options, assets, prompt);
        if (result.AddedCount > 0) project.CaptureCurrentTemplateOptions();
        return result;
    }

    private static bool IsInternalAsset(string name, HashSet<string> extensions)
    {
        if (string.IsNullOrWhiteSpace(name) || !Path.GetFileName(name).Equals(name, StringComparison.Ordinal)) return false;
        if (name.Contains("..", StringComparison.Ordinal) || name.Contains(':') ||
            name.Contains('/') || name.Contains('\\')) return false;
        return extensions.Contains(Path.GetExtension(name));
    }

    private static bool Contains(string text, params string[] words) =>
        words.Any(word => text.Contains(word, StringComparison.Ordinal));

    private static string ChooseTransition(string text, string mood)
    {
        if (Contains(text, "전환없")) return "none";
        if (Contains(text, "줌", "확대")) return "zoom";
        if (Contains(text, "블러", "흐리게")) return "blur";
        if (Contains(text, "슬라이드")) return "slide";
        if (Contains(text, "페이드")) return "fade";
        return mood switch
        {
            "차분함" or "미니멀" => "fade",
            "생동감" or "따뜻함" => "fadezoom",
            "신비로움" => "zoom",
            "차가움" => "slide",
            _ => "fade"
        };
    }

    private static string TransitionName(string value) => value switch
    {
        "fade" => "페이드",
        "slide" => "슬라이드",
        "zoom" => "줌",
        "blur" => "블러",
        "fadezoom" => "페이드+줌",
        _ => "없음"
    };
}
