using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace ScreenSaverCraft.App.Themes;

/// <summary>
/// 앱 레이아웃 테마 한 종. 모든 색상은 글자색과 배경색의 대비비 4.5 이상을 목표로 정한다.
/// </summary>
internal sealed record AppTheme(
    string Id,
    string Name,
    string Description,
    string AppBackground,
    string Panel,
    string Card,
    string Surface,
    string Line,
    string Button,
    string ButtonText,
    string DisabledText,
    string Text,
    string SecondaryText,
    string MutedText,
    string Accent,
    string Selected,
    string SelectedText,
    string Highlight,
    string HighlightText,
    string Warning,
    string Success)
{
    /// <summary>리소스 키와 색상 문자열의 대응. XAML은 이 키들을 DynamicResource로 참조한다.</summary>
    public IReadOnlyDictionary<string, string> Brushes => new Dictionary<string, string>
    {
        ["AppBackgroundBrush"] = AppBackground,
        ["PanelBrush"] = Panel,
        ["CardBrush"] = Card,
        ["SurfaceBrush"] = Surface,
        ["LineBrush"] = Line,
        ["ButtonBrush"] = Button,
        ["ButtonTextBrush"] = ButtonText,
        ["DisabledTextBrush"] = DisabledText,
        ["TextBrush"] = Text,
        ["SecondaryTextBrush"] = SecondaryText,
        ["MutedTextBrush"] = MutedText,
        ["AccentBrush"] = Accent,
        ["SelectedBrush"] = Selected,
        ["SelectedTextBrush"] = SelectedText,
        ["HighlightBrush"] = Highlight,
        ["HighlightTextBrush"] = HighlightText,
        ["WarningBrush"] = Warning,
        ["SuccessBrush"] = Success,
        // 작업 중 오버레이용 반투명 배경은 앱 배경색에서 만든다(아래 BuildDictionary에서 알파 적용).
        ["OverlayBrush"] = AppBackground
    };
}

/// <summary>앱 레이아웃에 적용할 수 있는 색상 테마 목록과 적용 처리.</summary>
internal static class AppThemeCatalog
{
    public const string DarkId = "dark";

    public static readonly IReadOnlyList<AppTheme> All =
    [
        new("dark", "다크", "기존의 어두운 남색 테마",
            "#12151E", "#1B1F2A", "#171D28", "#0E1118", "#3D485E", "#2C3444", "#FFFFFF", "#8FA0B8",
            "#FFFFFF", "#CFD8E3", "#8FA0B8", "#4FC3F7", "#2C4A66", "#FFFFFF", "#CCE8FF", "#0E1118",
            "#FFB74D", "#81C784"),
        new("light", "라이트", "흰 배경에 짙은 글자의 밝은 테마",
            "#F3F4F6", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#D1D5DB", "#E5E7EB", "#111827", "#5B6472",
            "#111827", "#374151", "#5B6472", "#0369A1", "#DBEAFE", "#111827", "#BFDBFE", "#111827",
            "#9A3412", "#2E7D32"),
        new("ocean", "오션 딥", "깊은 바다색 배경에 밝은 하늘빛 글자",
            "#0F2A43", "#16324F", "#1B3A5C", "#0C2438", "#3E6391", "#1F4A73", "#FFFFFF", "#A9C6E2",
            "#FFFFFF", "#D6E6F5", "#A9C6E2", "#38BDF8", "#2B5F9E", "#FFFFFF", "#BAE6FD", "#0C2438",
            "#FBBF24", "#7BD88F"),
        new("sepia", "세피아", "따뜻한 종이색 배경에 짙은 갈색 글자",
            "#F5EFE6", "#FFF9F0", "#FFFDF8", "#FFFFFF", "#D8C3A5", "#EFE3D0", "#3F2E1E", "#6F5A48",
            "#2E2118", "#5C4632", "#7A6350", "#92400E", "#F3D9B0", "#2E2118", "#FCD9A8", "#2E2118",
            "#9A3412", "#2E7D32")
    ];

    public static string CurrentId { get; private set; } = DarkId;

    public static AppTheme Find(string? id) =>
        All.FirstOrDefault(theme => string.Equals(theme.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? All[0];

    /// <summary>선택한 테마를 현재 애플리케이션 리소스에 적용한다. 이미 적용된 테마 사전은 교체한다.</summary>
    public static void Apply(string? id)
    {
        var theme = Find(id);
        var dictionary = BuildDictionary(theme);
        var resources = Application.Current.Resources;
        var merged = resources.MergedDictionaries;
        for (var i = merged.Count - 1; i >= 0; i--)
        {
            if (merged[i].Contains("__AppThemeId")) merged.RemoveAt(i);
        }
        merged.Add(dictionary);
        CurrentId = theme.Id;
    }

    public static ResourceDictionary BuildDictionary(AppTheme theme)
    {
        var dictionary = new ResourceDictionary { ["__AppThemeId"] = theme.Id };
        foreach (var (key, hex) in theme.Brushes)
        {
            var color = ToColor(hex);
            // 부유 창(작업 중 오버레이) 배경은 앱 배경을 반투명하게 쓴다.
            if (key == "OverlayBrush") color.A = 217;
            dictionary[key] = FrozenBrush(color);
        }

        // WPF 기본 템플릿이 시스템 강조색을 직접 읽는 곳(목록 선택, 텍스트 선택 등)도
        // 테마 색으로 맞춘다. 그러지 않으면 밝은 시스템 강조 배경 위에 테마 글자색이
        // 겹쳐 선택 행의 글자가 묻힐 수 있다.
        var selected = ToColor(theme.Selected);
        var selectedText = ToColor(theme.SelectedText);
        dictionary[SystemColors.HighlightBrushKey] = FrozenBrush(selected);
        dictionary[SystemColors.HighlightTextBrushKey] = FrozenBrush(selectedText);
        dictionary[SystemColors.InactiveSelectionHighlightBrushKey] = FrozenBrush(selected);
        dictionary[SystemColors.InactiveSelectionHighlightTextBrushKey] = FrozenBrush(selectedText);
        // 비활성 컨트롤의 기본 글자색도 테마의 보조 글자색과 맞춘다.
        dictionary[SystemColors.GrayTextBrushKey] = FrozenBrush(ToColor(theme.MutedText));
        return dictionary;
    }

    private static Color ToColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static SolidColorBrush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>두 색상의 대비비(WCAG 상대 휘도 기준).</summary>
    public static double ContrastRatio(string foreground, string background)
    {
        static double Luminance(string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            double Channel(byte value)
            {
                var c = value / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }

        var a = Luminance(foreground);
        var b = Luminance(background);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }
}
