using ScreenSaverCraft.App.Ai;
using ScreenSaverCraft.App.Controls;
using ScreenSaverCraft.Core;
using System.Globalization;

namespace ScreenSaverCraft.App.Options;

/// <summary>
/// 현재 템플릿의 시각 옵션을 무작위로 다시 고르거나 기본값으로 되돌린다.
/// 사용자가 입력한 문구·글꼴, 미디어 목록, 종료 시 잠금, 최대 FPS는 그대로 유지한다.
/// 사용자가 체크해 제외한 옵션(RandomExcludedKeys)은 랜덤 주사위에서도 바꾸지 않는다.
/// </summary>
internal static class OptionRandomizer
{
    private static readonly HashSet<string> PreservedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Text", "FontFamilyName", "MediaFiles", "LockOnExit", "MaxFps", "WatermarkText", "WatermarkImage",
        "BackgroundMusic", "BackgroundMusicVolume", "BackgroundMusicLoop"
    };

    private static readonly HashSet<string> NoExclusions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>랜덤 주사위가 실제로 바꿀 수 있는 필드만 돌려준다(항상 보존되는 키 제외).</summary>
    public static IReadOnlyList<OptionField> RandomizableFields(string template) =>
        OptionSchema.For(template).Where(IsRandomizable).ToArray();

    private static bool IsRandomizable(OptionField field) =>
        !PreservedKeys.Contains(field.Key) &&
        (string.Equals(field.Key, "Palette", StringComparison.OrdinalIgnoreCase) ||
         field.Type is FieldType.Integer or FieldType.Number or FieldType.Boolean or FieldType.Color ||
         field.Type == FieldType.Select && field.Items is { Count: > 0 });

    /// <summary>쉼표로 저장된 랜덤 제외 키 목록을 파싱한다.</summary>
    public static HashSet<string> ParseExcludedKeys(string? value) =>
        new((value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries |
                StringSplitOptions.RemoveEmptyEntries),
            StringComparer.OrdinalIgnoreCase);

    /// <summary>제외 키를 스키마 순서로 정렬해 쉼표 문자열로 만든다. 스키마에 없는 키는 버린다.</summary>
    public static string FormatExcludedKeys(string template, IEnumerable<string> excluded)
    {
        var set = new HashSet<string>(excluded, StringComparer.OrdinalIgnoreCase);
        return string.Join(",", RandomizableFields(template)
            .Where(field => set.Contains(field.Key))
            .Select(field => field.Key));
    }

    /// <summary>
    /// 옵션을 무작위로 바꾸고 실제로 달라진 필드 수를 돌려준다.
    /// <paramref name="excludedKeys"/>가 null이면 옵션에 저장된 제외 목록을 사용한다.
    /// </summary>
    public static int Randomize(SaverOptions options, Random? random = null,
        IEnumerable<string>? excludedKeys = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var rng = random ?? Random.Shared;
        var excluded = excludedKeys is null
            ? ParseExcludedKeys(options.RandomExcludedKeys)
            : new HashSet<string>(excludedKeys, StringComparer.OrdinalIgnoreCase);
        var fields = OptionSchema.For(options.Template);
        var before = fields.ToDictionary(field => field.Key, field => GetValue(options, field.Key));
        var baseHue = rng.NextDouble() * 360;

        foreach (var field in fields)
        {
            if (PreservedKeys.Contains(field.Key) || excluded.Contains(field.Key)) continue;
            // 팔레트는 색 목록을 담는 텍스트 필드라서 일반 텍스트와 다르게 조화로운 색으로 채운다.
            if (string.Equals(field.Key, "Palette", StringComparison.OrdinalIgnoreCase))
            {
                SetValue(options, field.Key, RandomPalette(rng, baseHue));
                continue;
            }

            switch (field.Type)
            {
                case FieldType.Integer:
                case FieldType.Number:
                    SetValue(options, field.Key, RandomNumber(rng, field));
                    break;
                case FieldType.Boolean:
                    SetValue(options, field.Key, rng.Next(2) == 0);
                    break;
                case FieldType.Color:
                    SetValue(options, field.Key, RandomColor(rng, baseHue, field.Key));
                    break;
                case FieldType.Select when field.Items is { Count: > 0 }:
                    SetValue(options, field.Key, field.Items[rng.Next(field.Items.Count)].Value);
                    break;
            }
        }

        AiProjectValidator.NormalizeOptions(options, options.Template);
        NormalizeCrossFields(options, fields, excluded);

        // 확률은 거의 없지만 모든 값이 우연히 그대로면 첫 번째 시각 필드를 강제로 바꾼다.
        if (string.Equals(Signature(options, fields), Signature(options, fields, before), StringComparison.Ordinal))
            ForceChange(options, fields, rng, excluded);

        return fields.Count(field => !Equals(before[field.Key], GetValue(options, field.Key)));
    }

    /// <summary>현재 템플릿의 시각 옵션을 새 프로젝트 기본값으로 되돌린다.</summary>
    public static int ResetToDefaults(SaverOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var fields = OptionSchema.For(options.Template);
        var defaults = ScreenSaverProject.CreateDefault(options.Template).Options;
        AiProjectValidator.NormalizeOptions(defaults, options.Template);
        var before = fields.ToDictionary(field => field.Key, field => GetValue(options, field.Key));

        foreach (var field in fields)
        {
            if (PreservedKeys.Contains(field.Key)) continue;
            if (GetValue(defaults, field.Key) is { } value) SetValue(options, field.Key, value);
        }

        AiProjectValidator.NormalizeOptions(options, options.Template);
        // 기본값 복원은 랜덤 제외 목록을 적용하지 않는다(NoExclusions).
        NormalizeCrossFields(options, fields, NoExclusions);
        return fields.Count(field => !Equals(before[field.Key], GetValue(options, field.Key)));
    }

    private static void NormalizeCrossFields(SaverOptions options, IReadOnlyList<OptionField> fields,
        IReadOnlySet<string> excluded)
    {
        // 눈 크기는 최소가 최대보다 클 수 없다. 제외한 쪽은 건드리지 않고 다른 쪽을 맞춘다.
        if (fields.Any(f => f.Key == "SnowMaxSize") && options.SnowMinSize > options.SnowMaxSize)
        {
            if (!excluded.Contains("SnowMaxSize")) options.SnowMaxSize = options.SnowMinSize;
            else if (!excluded.Contains("SnowMinSize")) options.SnowMinSize = options.SnowMaxSize;
        }

        // 시계/문구에서 표시할 요소가 하나도 남지 않으면 빈 화면이 되므로 표시 요소를 켠다.
        // 시계 표시를 제외했다면 날짜 표시로 대신하고, 둘 다 제외했으면 사용자 선택을 존중한다.
        if (fields.Any(f => f.Key == "ClockDesign") &&
            !options.ShowClock && !options.ShowDate && string.IsNullOrWhiteSpace(options.Text))
        {
            if (!excluded.Contains("ShowClock")) options.ShowClock = true;
            else if (!excluded.Contains("ShowDate")) options.ShowDate = true;
        }
    }

    private static object RandomNumber(Random rng, OptionField field)
    {
        var step = field.Step > 0 ? field.Step : 1;
        var steps = Math.Max(0, (int)Math.Round((field.Max - field.Min) / step));
        var value = field.Min + rng.Next(steps + 1) * step;
        return field.Type == FieldType.Integer
            ? (int)Math.Round(value, MidpointRounding.AwayFromZero)
            : Math.Round(value, 4);
    }

    private static string RandomColor(Random rng, double baseHue, string key)
    {
        var background = key.Contains("Background", StringComparison.OrdinalIgnoreCase);
        var secondary = key.Contains("Secondary", StringComparison.OrdinalIgnoreCase);
        var hue = background
            ? baseHue + rng.NextDouble() * 30 - 15
            : secondary
                ? baseHue + 120 + rng.NextDouble() * 120
                : baseHue + rng.NextDouble() * 40 - 20;
        var saturation = background
            ? 0.35 + rng.NextDouble() * 0.45
            : 0.65 + rng.NextDouble() * 0.35;
        var value = background
            ? 0.04 + rng.NextDouble() * 0.12
            : 0.78 + rng.NextDouble() * 0.22;
        return ToHex(HsvColorConverter.HsvToRgb(hue, saturation, value));
    }

    private static string RandomPalette(Random rng, double baseHue)
    {
        var count = rng.Next(3, 6);
        var spread = rng.Next(3) switch
        {
            0 => 360.0 / count,
            1 => 18 + rng.NextDouble() * 24,
            _ => 150 + rng.NextDouble() * 60
        };
        var colors = new string[count];
        for (var i = 0; i < count; i++)
        {
            var hue = baseHue + i * spread + (rng.NextDouble() * 12 - 6);
            var saturation = 0.7 + rng.NextDouble() * 0.3;
            var value = 0.82 + rng.NextDouble() * 0.18;
            colors[i] = ToHex(HsvColorConverter.HsvToRgb(hue, saturation, value));
        }
        return string.Join(",", colors);
    }

    private static void ForceChange(SaverOptions options, IReadOnlyList<OptionField> fields, Random rng,
        IReadOnlySet<string> excluded)
    {
        foreach (var field in fields)
        {
            if (PreservedKeys.Contains(field.Key) || excluded.Contains(field.Key)) continue;
            var current = GetValue(options, field.Key);
            switch (field.Type)
            {
                case FieldType.Boolean:
                    SetValue(options, field.Key, !(current is bool flag && flag));
                    return;
                case FieldType.Select when field.Items is { Count: > 1 }:
                    var index = field.Items.ToList().FindIndex(item =>
                        string.Equals(item.Value, current?.ToString(), StringComparison.OrdinalIgnoreCase));
                    SetValue(options, field.Key, field.Items[(index + 1 + field.Items.Count) % field.Items.Count].Value);
                    return;
                case FieldType.Integer:
                case FieldType.Number:
                    var step = field.Step > 0 ? field.Step : 1;
                    var value = Convert.ToDouble(current, CultureInfo.InvariantCulture);
                    var next = value + step <= field.Max ? value + step : field.Min;
                    SetValue(options, field.Key, field.Type == FieldType.Integer
                        ? (int)Math.Round(next, MidpointRounding.AwayFromZero)
                        : Math.Round(next, 4));
                    return;
                case FieldType.Color:
                    SetValue(options, field.Key, RandomColor(rng, rng.NextDouble() * 360, field.Key));
                    return;
            }
        }
    }

    private static string Signature(SaverOptions options, IReadOnlyList<OptionField> fields,
        IReadOnlyDictionary<string, object?>? values = null) => string.Join("\u001f", fields.Select(field =>
            Convert.ToString(values is null ? GetValue(options, field.Key) : values[field.Key],
                CultureInfo.InvariantCulture) ?? string.Empty));

    private static object? GetValue(SaverOptions options, string key) =>
        typeof(SaverOptions).GetProperty(key)?.GetValue(options);

    private static void SetValue(SaverOptions options, string key, object value)
    {
        var property = typeof(SaverOptions).GetProperty(key);
        if (property is null || !property.CanWrite) return;
        try
        {
            var target = property.PropertyType;
            object converted;
            if (target == typeof(int)) converted = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            else if (target == typeof(double)) converted = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            else if (target == typeof(bool)) converted = Convert.ToBoolean(value, CultureInfo.InvariantCulture);
            else converted = value;
            property.SetValue(options, converted);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"무작위 옵션 설정 실패({key}): {ex.Message}");
        }
    }

    private static string ToHex((byte R, byte G, byte B) color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}
