using ScreenSaverCraft.App.Ai;
using ScreenSaverCraft.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ScreenSaverCraft.App.Options;

/// <summary>배경·주 색상·보조 색상·강조 색상으로 구성된 네 가지 색상 테마.</summary>
internal sealed record ColorTheme(
    string Id,
    string Name,
    string Description,
    string Background,
    string Primary,
    string Secondary,
    string Accent)
{
    public IReadOnlyList<string> Colors => [Background, Primary, Secondary, Accent];

    public string Palette => string.Join(",", [Primary, Secondary, Accent, Background]);
}

/// <summary>
/// 현재 템플릿에서 실제로 쓰는 색상 옵션에만 테마를 적용한다.
/// 예를 들어 사진 슬라이드쇼에는 배경색만, 오로라에는 배경색과 팔레트만 바뀐다.
/// </summary>
internal static class ColorThemeCatalog
{
    public static readonly IReadOnlyList<ColorTheme> All =
    [
        new("aurora", "딥 오로라", "깊은 남색 배경에 청록·초록·보라빛",
            "#04121F", "#00E5FF", "#00E676", "#B388FF"),
        new("sunset", "선셋 네온", "어두운 자줏빛 배경에 주황·분홍·노랑",
            "#1A0B12", "#FF8A65", "#EC407A", "#FFD54F"),
        new("forest", "포레스트 미스트", "짙은 숲 배경에 민트·청록·연두",
            "#071A12", "#69F0AE", "#009688", "#D4E157"),
        new("galaxy", "로열 갤럭시", "깊은 보라 배경에 라벤더·보라·하늘빛",
            "#12081F", "#B388FF", "#7C4DFF", "#40C4FF")
    ];

    public static ColorTheme? Find(string? id) =>
        All.FirstOrDefault(theme => string.Equals(theme.Id, id, StringComparison.OrdinalIgnoreCase));

    public static bool IsActive(SaverOptions options, ColorTheme theme)
    {
        var keys = OptionSchema.For(options.Template).Select(field => field.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Matches(options.BackgroundColor, theme.Background) &&
               (!keys.Contains("PrimaryColor") || Matches(options.PrimaryColor, theme.Primary)) &&
               (!keys.Contains("SecondaryColor") || Matches(options.SecondaryColor, theme.Secondary)) &&
               (!keys.Contains("Palette") || Matches(options.Palette, theme.Palette));
    }

    public static int Apply(SaverOptions options, ColorTheme theme)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(theme);
        var keys = OptionSchema.For(options.Template).Select(field => field.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var before = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in RelevantKeys)
            before[key] = typeof(SaverOptions).GetProperty(key)?.GetValue(options);

        if (keys.Contains("BackgroundColor"))
            AiProjectValidator.SetOption(options, "BackgroundColor", theme.Background);
        if (keys.Contains("PrimaryColor"))
            AiProjectValidator.SetOption(options, "PrimaryColor", theme.Primary);
        if (keys.Contains("SecondaryColor"))
            AiProjectValidator.SetOption(options, "SecondaryColor", theme.Secondary);
        if (keys.Contains("Palette"))
            AiProjectValidator.SetOption(options, "Palette", theme.Palette);

        AiProjectValidator.NormalizeOptions(options, options.Template);
        return RelevantKeys.Count(key =>
            keys.Contains(key) && !Equals(before[key], typeof(SaverOptions).GetProperty(key)?.GetValue(options)));
    }

    private static readonly string[] RelevantKeys = ["BackgroundColor", "PrimaryColor", "SecondaryColor", "Palette"];

    private static bool Matches(string? actual, string expected) =>
        string.Equals(actual?.Trim(), expected, StringComparison.OrdinalIgnoreCase);
}
