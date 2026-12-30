using ScreenSaverCraft.App.Options;
using ScreenSaverCraft.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ScreenSaverCraft.App.Ai;

/// <summary>
/// AI 응답을 기존 옵션 스키마에 맞춰 검증·보정한다. 스키마에 없는 키와 경로성 값은 절대 통과시키지 않는다.
/// 보정 내용은 변경 기록으로 남겨 결과 창에서 '제안'과 '보정'을 구분할 수 있게 한다.
/// </summary>
internal static partial class AiProjectValidator
{
    private const int MaxNameLength = 60;
    private const int MaxTextLength = 200;
    private const int MaxDescriptionLength = 300;
    private const int MaxTextLines = 4;
    private const int MaxTextLineLength = 40;

    /// <summary>검증기가 바꾼 값과 이유를 한 항목씩 보여준다(차단·거부 항목 포함).</summary>
    public static string DescribeChanges(IReadOnlyList<OptionChange>? changes)
    {
        if (changes is null || changes.Count == 0)
            return "AI 응답의 변경 기록 없음(규칙 프리셋 또는 기본값 사용)";
        return string.Join("\n", changes.Select(change =>
        {
            var raw = string.IsNullOrWhiteSpace(change.Raw) ? "(없음)" : change.Raw;
            return $"· [{change.StatusText}] {change.Label}: {raw} → {change.Final} — {change.Detail}";
        }));
    }

    public static ScreenSaverProject Validate(AiGeneratedProject? generated, AiGenerateRequest request) =>
        Validate(generated, request, out _);

    public static ScreenSaverProject Validate(
        AiGeneratedProject? generated, AiGenerateRequest request, out IReadOnlyList<OptionChange> changes)
    {
        var analysis = AiPromptAnalyzer.Analyze(request.Prompt, request.Mood);
        var template = NormalizeTemplate(generated?.Template) ?? analysis.Template;
        var project = ScreenSaverProject.CreateDefault(template);
        var recorded = new List<OptionChange>();
        project.Name = NormalizeName(generated?.Name) ?? "AI 생성 화면보호기";
        project.Options.Text = "AhBiYout Screen SaverCraft";

        if (generated?.Options is { Count: > 0 } options)
        {
            // 모델이 소문자 키를 반환해도 스키마 필드에 적용되도록 한 번만 대소문자 무시 사전을 만든다.
            var byKey = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in options) byKey[pair.Key] = pair.Value;
            var accepted = 0;
            foreach (var field in OptionSchema.For(template))
            {
                // 잠금 설정과 미디어 경로는 AI가 건드릴 수 없다.
                if (field.Key is "LockOnExit" or "MediaFiles" or "WatermarkImage" || field.Type == FieldType.MediaList)
                {
                    if (byKey.TryGetValue(field.Key, out _))
                        recorded.Add(new OptionChange(field.Key, field.Label, "AI 응답에 포함됨", "-",
                            OptionChangeStatus.Blocked, "AI가 지정할 수 없는 옵션입니다."));
                    continue;
                }
                if (!byKey.TryGetValue(field.Key, out var value)) continue;
                if (!TryConvert(value, field, out var converted, out var status, out var detail))
                {
                    recorded.Add(new OptionChange(field.Key, field.Label, RawText(value), "-",
                        OptionChangeStatus.Rejected, detail));
                    continue;
                }
                SetOption(project.Options, field.Key, converted);
                if (status != OptionChangeStatus.Rejected) accepted++;
                recorded.Add(new OptionChange(field.Key, field.Label, RawText(value),
                    converted?.ToString() ?? "-", status, detail));
            }

            // 옵션을 하나도 적용할 수 없다면 응답으로 프로젝트를 만든 것이 아니므로 다음 모델로 넘어간다.
            if (accepted == 0)
                throw new AiServiceException("응답 옵션을 하나도 적용할 수 없습니다.",
                    isResponseError: true, kind: AiFailureKind.InvalidJson);
        }

        // 사용자가 직접 입력한 문구는 AI 제안보다 우선한다.
        if (request.CustomText is { Length: > 0 } custom)
        {
            var cleaned = CleanMultilineText(custom, MaxTextLength);
            project.Options.Text = cleaned;
            recorded.Add(new OptionChange("Text", "문구", custom, cleaned,
                OptionChangeStatus.UserOverridden, "사용자가 직접 입력한 문구를 사용했습니다."));
        }

        NormalizeCrossFields(project.Options, template, recorded);
        project.CaptureCurrentTemplateOptions();
        changes = recorded;
        return project;
    }

    /// <summary>AI 설명문도 이름·문구와 같은 기준으로 정리해 과도한 문자열이 UI에 들어가지 않게 한다.</summary>
    internal static string? CleanDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        var text = description.Trim();
        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = text.IndexOf('\n');
            if (firstNewline >= 0) text = text[(firstNewline + 1)..];
            var lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
            if (lastFence >= 0) text = text[..lastFence];
        }
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return CleanText(string.Join(" ", lines), MaxDescriptionLength);
    }

    private static string? NormalizeTemplate(string? template)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        var normalized = AiPromptAnalyzer.Normalize(template);
        foreach (var id in Templates.All)
            if (AiPromptAnalyzer.Normalize(id) == normalized) return id;
        // AI가 영문 ID 대신 한글 템플릿 이름을 보내도 그대로 사용한다.
        var info = TemplateCatalog.Items.FirstOrDefault(t =>
            AiPromptAnalyzer.Normalize(t.Name) == normalized || AiPromptAnalyzer.Normalize(t.Id) == normalized);
        return info?.Id;
    }

    private static string RawText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "null",
        _ => value.ToString()
    };

    private static bool TryConvert(
        JsonElement value, OptionField field, out object? result,
        out OptionChangeStatus status, out string detail)
    {
        result = null;
        status = OptionChangeStatus.Rejected;
        detail = "허용되지 않은 값입니다.";
        try
        {
            switch (field.Type)
            {
                case FieldType.Integer:
                case FieldType.Number:
                {
                    if (value.ValueKind != JsonValueKind.Number) return false;
                    var raw = value.GetDouble();
                    if (!double.IsFinite(raw)) return false;
                    var snapped = ClampAndSnap(raw, field);
                    result = field.Type == FieldType.Integer
                        ? (int)Math.Round(snapped, MidpointRounding.AwayFromZero)
                        : snapped;
                    if (Math.Abs(raw - snapped) < 0.000001)
                    {
                        status = OptionChangeStatus.Accepted;
                        detail = "제안값을 그대로 적용했습니다.";
                    }
                    else
                    {
                        status = OptionChangeStatus.Adjusted;
                        detail = raw < field.Min || raw > field.Max
                            ? $"허용 범위({field.Min}~{field.Max})에 맞춰 보정했습니다."
                            : $"슬라이더 step {field.Step}에 맞춰 보정했습니다.";
                    }
                    return true;
                }

                case FieldType.Boolean:
                    if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
                    result = value.GetBoolean();
                    status = OptionChangeStatus.Accepted;
                    detail = "제안값을 그대로 적용했습니다.";
                    return true;

                case FieldType.Color:
                {
                    if (value.ValueKind != JsonValueKind.String) return false;
                    var color = value.GetString()?.Trim() ?? string.Empty;
                    if (!HexColorRegex().IsMatch(color)) return false;
                    result = color.ToUpperInvariant();
                    if (string.Equals(result as string, color, StringComparison.Ordinal))
                    {
                        status = OptionChangeStatus.Accepted;
                        detail = "제안 색상을 그대로 적용했습니다.";
                    }
                    else
                    {
                        status = OptionChangeStatus.Normalized;
                        detail = "16진수 색상 형식으로 정규화했습니다.";
                    }
                    return true;
                }

                case FieldType.Select:
                {
                    // 숫자형 선택지(입자 방식·AI 아트 움직임)는 JSON 숫자로 오는 경우도 허용한다.
                    var selected = value.ValueKind switch
                    {
                        JsonValueKind.String => value.GetString()?.Trim() ?? string.Empty,
                        JsonValueKind.Number => value.ToString(),
                        _ => string.Empty
                    };
                    if (selected.Length == 0) return false;
                    var item = field.Items?.FirstOrDefault(i =>
                        string.Equals(i.Value, selected, StringComparison.OrdinalIgnoreCase));
                    if (item is null) return false;
                    result = item.Value; // 스키마에 정의된 표준 값으로 정규화
                    if (string.Equals(item.Value, selected, StringComparison.Ordinal))
                    {
                        status = OptionChangeStatus.Accepted;
                        detail = "허용 값을 그대로 적용했습니다.";
                    }
                    else
                    {
                        status = OptionChangeStatus.Normalized;
                        detail = $"허용 값 '{item.Value}'로 정규화했습니다.";
                    }
                    return true;
                }

                case FieldType.Text:
                case FieldType.Font:
                {
                    if (value.ValueKind != JsonValueKind.String) return false;
                    var text = value.GetString() ?? string.Empty;
                    if (field.Key == "FontFamilyName")
                    {
                        var font = text.Trim();
                        if (font.Length > MaxNameLength || !FontNameRegex().IsMatch(font)) return false;
                        result = font;
                        status = font == text ? OptionChangeStatus.Accepted : OptionChangeStatus.Normalized;
                        detail = status == OptionChangeStatus.Accepted
                            ? "제안 글꼴을 그대로 적용했습니다." : "앞뒤 공백을 정리했습니다.";
                        return true;
                    }
                    if (field.Key == "Palette")
                    {
                        var tokens = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Where(t => HexColorRegex().IsMatch(t)).Take(6).Select(t => t.ToUpperInvariant()).ToList();
                        if (tokens.Count == 0) return false;
                        var palette = string.Join(",", tokens);
                        result = palette;
                        if (palette == text.Trim())
                        {
                            status = OptionChangeStatus.Accepted;
                            detail = "제안 팔레트를 그대로 적용했습니다.";
                        }
                        else
                        {
                            status = OptionChangeStatus.Adjusted;
                            detail = "유효한 #RRGGBB 색상만 남겨 팔레트를 정리했습니다.";
                        }
                        return true;
                    }
                    var cleaned = CleanMultilineText(text, MaxTextLength);
                    result = cleaned;
                    if (cleaned == text)
                    {
                        status = OptionChangeStatus.Accepted;
                        detail = "제안 문구를 그대로 적용했습니다.";
                    }
                    else
                    {
                        status = OptionChangeStatus.Normalized;
                        detail = $"줄바꿈을 '|'로 바꾸고 {MaxTextLines}줄 이내로 정리했습니다.";
                    }
                    return true;
                }

                default:
                    return false;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>서로 충돌하는 옵션과 성능에 해로운 값을 실제 렌더 범위로 맞춘다.</summary>
    private static void NormalizeCrossFields(
        SaverOptions options, string template, List<OptionChange> recorded)
    {
        void Record(string key, string label, string before, string after, string reason)
        {
            var field = OptionSchema.For(template).FirstOrDefault(f => f.Key == key);
            recorded.Add(new OptionChange(key, label ?? key, before, after,
                OptionChangeStatus.Adjusted, reason));
            _ = field;
        }

        if (options.SnowMinSize > options.SnowMaxSize)
        {
            var before = options.SnowMaxSize;
            options.SnowMaxSize = options.SnowMinSize;
            Record("SnowMaxSize", "최대 크기", before.ToString(CultureInfo.InvariantCulture),
                options.SnowMaxSize.ToString(CultureInfo.InvariantCulture), "최소 크기 이하로 지정할 수 없습니다.");
        }
        if (!options.ShowClock && !options.ShowDate && !options.AnalogClock)
        {
            options.ShowClock = true;
            Record("ShowClock", "시계 표시", "아니오", "예", "표시할 요소가 하나도 없으면 시계를 켭니다.");
        }
        if (options.AiArtShowText && string.IsNullOrWhiteSpace(options.Text))
        {
            options.Text = "AhBiYout Screen SaverCraft";
            Record("Text", "화면 문구", "-", options.Text, "문구를 표시하려면 값이 필요합니다.");
        }
        if (options.MaxFps > 60)
        {
            var before = options.MaxFps;
            options.MaxFps = 60;
            Record("MaxFps", "최대 FPS", before.ToString(CultureInfo.InvariantCulture), "60",
                "무료 AI 제안은 60 FPS 이하로 제한합니다.");
        }
        if (options.MaxFps < 15)
        {
            var before = options.MaxFps;
            options.MaxFps = 15;
            Record("MaxFps", "최대 FPS", before.ToString(CultureInfo.InvariantCulture), "15",
                "편집기에서 설정할 수 있는 최소 FPS로 올렸습니다.");
        }
        if (template == Templates.Slideshow)
        {
            if (options.Transition == "none" && options.TransitionDuration > 0)
            {
                var before = options.TransitionDuration;
                options.TransitionDuration = 0;
                Record("TransitionDuration", "전환 시간(초)",
                    before.ToString(CultureInfo.InvariantCulture), "0", "전환 효과가 없으면 전환 시간도 0이어야 합니다.");
            }
            else if (options.Transition != "none" && options.TransitionDuration > options.SlideDuration / 2)
            {
                var before = options.TransitionDuration;
                options.TransitionDuration = Math.Max(0, Math.Floor(options.SlideDuration / 2 * 10) / 10);
                Record("TransitionDuration", "전환 시간(초)", before.ToString(CultureInfo.InvariantCulture),
                    options.TransitionDuration.ToString(CultureInfo.InvariantCulture),
                    "전환 시간이 표시 시간의 절반을 넘지 않도록 보정했습니다.");
            }
        }
    }

    /// <summary>
    /// 외부에서 deserialize한 프로젝트도 편집기 슬라이더가 표현할 수 있는 값으로 맞춘다.
    /// 프리셋 대체 경로는 Validate를 거치지 않으므로 생성기와 편집기에서 함께 호출한다.
    /// </summary>
    internal static void NormalizeOptions(SaverOptions options, string template)
    {
        foreach (var field in OptionSchema.For(template))
        {
            if (field.Type is not (FieldType.Integer or FieldType.Number)) continue;
            if (GetNumeric(options, field.Key) is not double value) continue;
            var snapped = ClampAndSnap(value, field);
            SetOption(options, field.Key, field.Type == FieldType.Integer
                ? (int)Math.Round(snapped, MidpointRounding.AwayFromZero)
                : snapped);
        }

        // 문자열 선택형은 프리셋·프로젝트 로드 경로에서 스키마를 거치지 않으므로 여기서 맞춘다.
        foreach (var field in OptionSchema.For(template))
        {
            if (field.Type != FieldType.Select || field.Items is not { Count: > 0 }) continue;
            var property = typeof(SaverOptions).GetProperty(field.Key);
            if (property?.PropertyType != typeof(string)) continue;
            var current = property.GetValue(options) as string;
            if (current is not null &&
                field.Items.Any(item => string.Equals(item.Value, current, StringComparison.OrdinalIgnoreCase)))
                continue;
            SetOption(options, field.Key, field.Items[0].Value);
        }
    }

    private static double? GetNumeric(SaverOptions options, string key)
    {
        try
        {
            var property = typeof(SaverOptions).GetProperty(key);
            if (property is null) return null;
            var value = property.GetValue(options);
            return value is int i ? i : value is double d && double.IsFinite(d) ? d : null;
        }
        catch
        {
            return null;
        }
    }

    internal static void SetOption(SaverOptions options, string key, object? value)
    {
        var property = typeof(SaverOptions).GetProperty(key);
        if (property is null || !property.CanWrite || value is null) return;
        try
        {
            var target = property.PropertyType;
            object converted = target == typeof(int) ? Convert.ToInt32(value)
                : target == typeof(double) ? Convert.ToDouble(value, CultureInfo.InvariantCulture)
                : target == typeof(bool) ? Convert.ToBoolean(value)
                : value;
            property.SetValue(options, converted);
        }
        catch
        {
            // 잘못된 값은 무시하고 기본값을 유지한다.
        }
    }

    private static string? NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var builder = new StringBuilder();
        foreach (var rune in CleanText(name, MaxNameLength))
            builder.Append(PathLikeCharacters().IsMatch(rune.ToString()) ? ' ' : rune);
        var clean = System.Text.RegularExpressions.Regex.Replace(builder.ToString(), @"\s+", " ").Trim();
        return clean.Length == 0 ? null : clean;
    }

    private static string CleanText(string text, int maxLength)
    {
        // 문자열을 UTF-16 char 단위로 자르면 서로게이트 쌍(이모지 등)이 갈라져 깨진 글자가 된다.
        // Rune 단위로 잘라 표시 가능한 문자만 남긴다.
        var builder = new StringBuilder(maxLength);
        var count = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (count >= maxLength) break;
            if (Rune.IsControl(rune)) continue;
            builder.Append(rune.ToString());
            count++;
        }
        return builder.ToString().Trim();
    }

    private static string CleanMultilineText(string text, int maxLength)
    {
        var unified = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        var segments = unified.Split('\n', StringSplitOptions.TrimEntries)
            .Where(s => s.Length > 0)
            .Take(MaxTextLines)
            .Select(s => CleanText(s, MaxTextLineLength));
        var lines = segments.Where(s => s.Length > 0).ToList();
        var joined = string.Join("|", lines);
        return joined.Length <= maxLength ? joined : joined[..maxLength];
    }

    /// <summary>Min/Max뿐 아니라 Step 단위에도 맞춰 편집기 슬라이더가 표현할 수 있는 값으로 보정한다.</summary>
    internal static double ClampAndSnap(double value, OptionField field)
    {
        if (!double.IsFinite(value)) return field.Min;
        var clamped = Math.Clamp(value, field.Min, field.Max);
        if (field.Step <= 0) return clamped;
        var steps = Math.Round((clamped - field.Min) / field.Step, MidpointRounding.AwayFromZero);
        var snapped = Math.Clamp(field.Min + steps * field.Step, field.Min, field.Max);
        return Math.Round(snapped, Decimals(field.Step), MidpointRounding.AwayFromZero);
    }

    private static int Decimals(double step)
    {
        var text = step.ToString("0.########", CultureInfo.InvariantCulture);
        var index = text.IndexOf('.');
        return index < 0 ? 0 : text.Length - index - 1;
    }

    // 편집기 색상 선택기는 #AARRGGBB를 생성하므로 6자리와 8자리 모두 허용한다.
    [GeneratedRegex("^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")]
    private static partial Regex HexColorRegex();

    [GeneratedRegex("^[A-Za-z0-9가-힣_ .\\-]+$")]
    private static partial Regex FontNameRegex();

    [GeneratedRegex("[:\\\\/<>\"]")]
    private static partial Regex PathLikeCharacters();

    internal static string InferTemplate(string prompt) => AiPromptAnalyzer.Analyze(prompt).Template;
}

/// <summary>한국어 요구 사항에서 템플릿·분위기·형용사를 실제로 읽어내는 공용 분석기.</summary>
internal sealed record PromptAnalysis(
    string Template,
    string Evidence,
    string Mood,
    bool MoodFromPrompt,
    IReadOnlyList<string> Adjectives,
    string PresetId);

internal static class AiPromptAnalyzer
{
    public static readonly IReadOnlyDictionary<string, (string Primary, string Secondary, string Background, double Speed)> Moods =
        new Dictionary<string, (string, string, string, double)>(StringComparer.OrdinalIgnoreCase)
        {
            ["자동"] = ("#4FC3F7", "#7C4DFF", "#05070F", 1.0),
            ["차분함"] = ("#90CAF9", "#B0BEC5", "#0A1018", 0.55),
            ["생동감"] = ("#FFEB3B", "#FF4081", "#100418", 1.8),
            ["신비로움"] = ("#00E676", "#7C4DFF", "#030812", 1.1),
            ["따뜻함"] = ("#FFB74D", "#FF7043", "#180D08", 0.8),
            ["차가움"] = ("#E1F5FE", "#29B6F6", "#020A14", 1.2),
            ["미니멀"] = ("#ECEFF1", "#78909C", "#0B0E13", 0.7)
        };

    public static IReadOnlyList<string> MoodNames => Moods.Keys.ToArray();

    // 점수 기반으로 판정하므로 '매트릭스 문자'가 시계/문구로 넘어가지 않는다.
    private static readonly (string Template, int Weight, string[] Words)[] Rules =
    [
        (Templates.ThreeDGalaxy, 4,
            ["3d은하", "3d은하수", "입체은하", "나선은하", "은하수", "galaxy"]),
        (Templates.Planet, 4,
            ["행성", "고리행성", "토성", "목성", "가스행성", "위성", "행성고리", "성운행성", "planet", "saturn", "jupiter", "ringplanet"]),
        (Templates.ThreeDShape, 4,
            ["3d도형", "입체도형", "3차원도형", "토러스", "도넛", "정육면체", "정이십면체",
             "구체", "입체", "3차원", "torus", "knot", "cube", "sphere", "3d"]),
        (Templates.ThreeDParticles, 4,
            ["3d파티클", "3d입자", "입자구름", "입자3d", "3d와류", "vortex"]),
        (Templates.Starfield, 2,
            ["별빛", "별들", "별하늘", "별가루", "별자리", "유성", "혜성", "밤하늘", "우주", "은하", "성운", "space", "star"]),
        (Templates.Snow, 2,
            ["눈내리", "눈송이", "눈꽃", "눈오는", "첫눈", "눈발", "눈보라", "백설", "함박눈", "겨울", "설경",
             "크리스마스", "산타", "트리", "선물", "snow", "winter"]),
        (Templates.Fireworks, 2, ["불꽃", "폭죽", "축하", "firework"]),
        (Templates.Aurora, 2, ["오로라", "극광", "aurora"]),
        (Templates.Bubbles, 2, ["비눗방울", "공기방울", "투명한방울", "버블", "거품", "bubble"]),
        (Templates.Matrix, 3, ["매트릭스", "코드", "matrix"]),
        (Templates.ClockText, 3,
            ["시계", "디지털시계", "시간", "시각", "문구", "글씨", "문자", "로고", "타이틀", "워터마크", "clock", "text"]),
        (Templates.Slideshow, 3, ["사진", "포토", "앨범", "갤러리", "스냅", "photo", "slide"]),
        (Templates.Video, 3, ["영상", "동영상", "영화", "시네마", "필름", "뮤비", "gif", "video"]),
        (Templates.Particles, 2, ["입자", "파티클", "먼지", "나비", "궤도", "와류", "소용돌이", "particle"])
    ];

    private static readonly (string Template, string[] Words)[] ExplicitArt =
    [
        (Templates.AiArt, ["ai아트", "aiart", "인공지능", "genart", "빛의흐름"])
    ];

    private static readonly (string Mood, string[] Words)[] MoodRules =
    [
        ("차분함", ["차분", "잔잔", "고요", "평온", "느긋"]),
        ("생동감", ["생동", "활기", "역동", "화려", "신나"]),
        ("신비로움", ["신비", "몽환", "환상", "마법"]),
        ("따뜻함", ["따뜻", "포근", "아늑", "온기"]),
        ("차가움", ["차가", "서늘", "쌀쌀", "겨울", "눈송이"]),
        ("미니멀", ["미니멀", "단순", "여백", "깔끔"])
    ];

    private static readonly (string Label, string[] Words)[] AdjectiveRules =
    [
        ("천천히", ["천천히", "느리게", "느린", "잔잔한"]),
        ("빠르게", ["빠르게", "빨리", "급하게"]),
        ("촘촘하게", ["촘촘", "가득", "수많은", "많은"]),
        ("은은하게", ["은은", "부드러", "흐릿"]),
        ("선명하게", ["선명", "밝은", "반짝이는"])
    ];

    public static string Normalize(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var rune in value.ToLowerInvariant().EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || rune.Value is '/' or '-' or '_' or '.' or ',' or '·') continue;
            builder.Append(rune.ToString());
        }
        return builder.ToString();
    }

    public static PromptAnalysis Analyze(string prompt, string? mood = null)
    {
        var text = Normalize(prompt);
        string template;
        var evidence = "기본 별빛";

        // '3D 파티클'과 '파티클'처럼 이름이 겹치면 더 구체적인(긴) 이름을 우선한다.
        var explicitInfo = TemplateCatalog.Items
            .Where(t => text.Contains(Normalize(t.Name), StringComparison.Ordinal) ||
                        text.Contains(Normalize(t.Id), StringComparison.Ordinal))
            .OrderByDescending(t => Math.Max(Normalize(t.Name).Length, Normalize(t.Id).Length))
            .FirstOrDefault();
        if (explicitInfo is not null)
        {
            template = explicitInfo.Id;
            evidence = $"템플릿 이름 '{explicitInfo.Name}'";
        }
        else
        {
            var explicitArt = ExplicitArt.FirstOrDefault(rule =>
                rule.Words.Any(word => text.Contains(word, StringComparison.Ordinal)));
            if (explicitArt.Template is not null)
            {
                template = explicitArt.Template;
                evidence = "AI 아트 명시";
            }
            else
            {
                var best = Rules.Select(rule => new
                {
                    rule.Template,
                    Score = rule.Words.Count(word => text.Contains(word, StringComparison.Ordinal)),
                    Words = rule.Words.Where(word => text.Contains(word, StringComparison.Ordinal)).ToArray()
                }).OrderByDescending(r => r.Score).ThenBy(r => Array.IndexOf(Rules.Select(x => x.Template).ToArray(), r.Template)).First();
                template = best.Score > 0 ? best.Template : Templates.Starfield;
                if (best.Score > 0) evidence = string.Join(", ", best.Words.Take(3));
            }
        }

        var (resolvedMood, moodFromPrompt) = ResolveMood(text, mood);
        var adjectives = AdjectiveRules
            .Where(rule => rule.Words.Any(word => text.Contains(word, StringComparison.Ordinal)))
            .Select(rule => rule.Label).ToArray();
        // 같은 분석 결과로 편집기 프리셋도 추천해야 AI와 수동 선택의 기준이 어긋나지 않는다.
        var presetId = TemplatePresetCatalog.ResolveId(template, resolvedMood, adjectives);
        return new PromptAnalysis(template, evidence, resolvedMood, moodFromPrompt, adjectives, presetId);
    }

    private static (string Mood, bool FromPrompt) ResolveMood(string normalizedPrompt, string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested) &&
            !string.Equals(requested, "자동", StringComparison.OrdinalIgnoreCase) &&
            Moods.ContainsKey(requested))
            return (requested, false);
        var found = MoodRules.FirstOrDefault(rule =>
            rule.Words.Any(word => normalizedPrompt.Contains(word, StringComparison.Ordinal)));
        return found.Mood is null ? ("자동", false) : (found.Mood, true);
    }

    /// <summary>실제로 적용된 값을 기준으로 '왜 이 결과가 나왔는지'를 설명한다.</summary>
    public static string Describe(AiGenerateRequest request, ScreenSaverProject project)
    {
        var analysis = Analyze(request.Prompt, request.Mood);
        var options = project.Options;
        var text = request.CustomText is { Length: > 0 } custom
            ? CleanPreview(custom) : CleanPreview(options.Text);
        var extra = analysis.Adjectives.Count == 0
            ? string.Empty : $" 요구 사항의 형용사({string.Join(", ", analysis.Adjectives)})도 반영했습니다.";
        var moodSource = analysis.MoodFromPrompt ? "요구 사항에서 추론" : "선택값";
        var mediaNote = options.Template is Templates.Slideshow or Templates.Video
            ? " 미디어 파일은 AI가 지정할 수 없으므로 편집기에서 추가해야 화면에 표시됩니다."
            : string.Empty;
        var threeDNote = options.Template is Templates.ThreeDShape or Templates.ThreeDGalaxy or Templates.ThreeDParticles
            ? " 절차적 3D 도형만 사용하고 외부 모델 파일은 넣지 않습니다."
            : string.Empty;
        var preset = TemplatePresetCatalog.Get(options.Template, analysis.PresetId)
            ?? TemplatePresetCatalog.Default(options.Template);
        var presetNote = $" 편집기 프리셋 '{preset.Name}'({preset.Hint})을 기준으로 추천했습니다.";
        return $"요구 사항 '{analysis.Evidence}' → '{TemplateCatalog.Get(options.Template).Name}' 템플릿, " +
               $"분위기 '{analysis.Mood}'({moodSource}), 색상 {options.PrimaryColor}/{options.SecondaryColor}, " +
               $"속도 {options.Speed.ToString("0.##", CultureInfo.InvariantCulture)}." +
               (text.Length == 0 ? string.Empty : $" 화면 문구는 '{text}'을 사용했습니다.") +
               extra + presetNote + mediaNote + threeDNote;
    }

    private static string CleanPreview(string text)
    {
        var clean = text.Replace("|", " / ", StringComparison.Ordinal);
        return clean.Length <= 30 ? clean : clean[..30] + "...";
    }
}
