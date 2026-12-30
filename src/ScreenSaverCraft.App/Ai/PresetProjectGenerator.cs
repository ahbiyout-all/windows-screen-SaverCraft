using ScreenSaverCraft.App.Options;
using ScreenSaverCraft.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ScreenSaverCraft.App.Ai;

/// <summary>네트워크를 사용할 수 없을 때 키워드와 분위기로 만드는 결정적 대체 생성기.</summary>
internal static class PresetProjectGenerator
{
    // 팔레트와 분위기 키는 분석기 하나에서 관리한다. UI 목록도 여기를 통해 같은 값을 읽는다.
    private static readonly IReadOnlyDictionary<string, (string Primary, string Secondary, string Background, double Speed)> Moods =
        AiPromptAnalyzer.Moods;

    public static IReadOnlyList<string> MoodNames => AiPromptAnalyzer.MoodNames;

    /// <summary>규칙 기반 생성에 실제로 사용된 추론 근거를 그대로 설명한다.</summary>
    public static string Describe(AiGenerateRequest request)
    {
        var project = Create(request);
        return "규칙 기반 생성: " + AiPromptAnalyzer.Describe(request, project);
    }

    public static ScreenSaverProject Create(AiGenerateRequest request)
    {
        var analysis = AiPromptAnalyzer.Analyze(request.Prompt, request.Mood);
        var template = analysis.Template;
        var project = ScreenSaverProject.CreateDefault(template);

        var options = project.Options;
        // 추천 프리셋을 먼저 깔고 아래에서 분위기별 색상·속도·형용사를 덮어쓴다.
        // 이렇게 하면 편집기에서 같은 프리셋을 고른 결과와 AI 대체 결과의 기준이 같다.
        var preset = TemplatePresetCatalog.Get(template, analysis.PresetId) ?? TemplatePresetCatalog.Default(template);
        TemplatePresetCatalog.Apply(options, preset, template);
        project.Name = $"규칙 프리셋 - {TemplateCatalog.Get(template).Name} · {preset.Name}";

        var palette = Moods.TryGetValue(analysis.Mood, out var mood) ? mood : Moods["자동"];
        options.PrimaryColor = palette.Primary;
        options.SecondaryColor = palette.Secondary;
        options.BackgroundColor = palette.Background;
        options.Speed = palette.Speed;
        options.Text = request.CustomText is { Length: > 0 } custom
            ? CleanText(custom)
            : "AhBiYout Screen SaverCraft";

        switch (template)
        {
            case Templates.Snow:
                options.Count = 220;
                options.SnowWind = 0.45;
                break;
            case Templates.Fireworks:
                options.BurstParticles = 110;
                options.LaunchInterval = 0.9;
                options.Palette = $"{palette.Primary},{palette.Secondary},#FFFFFF";
                break;
            case Templates.Aurora:
                options.Count = 8;
                options.Palette = $"{palette.Primary},{palette.Secondary},#EC407A";
                break;
            case Templates.ClockText:
                options.TextGlow = 0.6;
                options.FontFamilyName = "Malgun Gothic";
                options.FontSize = 62;
                break;
            case Templates.Matrix:
                options.MatrixGlow = 0.7;
                break;
            case Templates.Bubbles:
                options.Count = 90;
                break;
            case Templates.Particles:
                options.Count = 220;
                break;
            case Templates.Slideshow:
            case Templates.Video:
                options.Loop = true;
                break;
            case Templates.AiArt:
                options.Count = 96;
                options.Size = 7;
                options.Palette = $"{palette.Primary},{palette.Secondary},#FFFFFF";
                options.AiArtGlow = 0.8;
                options.AiArtFlow = palette.Speed;
                options.AiArtShowText = true;
                break;
            case Templates.ThreeDShape:
                options.ThreeDModel = "torus";
                options.ThreeDMode = "solid";
                options.ThreeDModelCount = 3;
                options.ThreeDCameraDistance = 6;
                options.ThreeDTilt = 0.25;
                options.ThreeDGlow = 0.6;
                options.ThreeDOrbit = true;
                options.Trail = 0.12;
                break;
            case Templates.ThreeDGalaxy:
                options.Count = 420;
                options.ThreeDArms = 4;
                options.ThreeDCameraDistance = 6;
                options.ThreeDTilt = 0.35;
                options.ThreeDGlow = 0.65;
                options.ThreeDOrbit = true;
                options.Palette = $"{palette.Primary},{palette.Secondary},#FFFFFF";
                options.Trail = 0.14;
                break;
            case Templates.ThreeDParticles:
                options.Count = 320;
                options.ThreeDParticleMode = "orbit";
                options.ThreeDCameraDistance = 6;
                options.ThreeDTilt = 0.2;
                options.ThreeDGlow = 0.65;
                options.ThreeDOrbit = true;
                options.Size = 9;
                options.Trail = 0.12;
                break;
            case Templates.Planet:
                options.Count = 160;
                options.Size = 3;
                options.PlanetSize = 30;
                options.PlanetRings = true;
                options.PlanetRingCount = 3;
                options.PlanetRingTilt = 0.32;
                options.PlanetMoons = 2;
                options.PlanetGlow = 0.7;
                options.PlanetClouds = 0.6;
                options.PlanetBands = true;
                options.PlanetRotation = 0.35;
                options.Palette = $"{palette.Primary},{palette.Secondary},#3D1A78,#0B1C3A";
                options.Trail = 0.28;
                break;
        }

        ApplyAdjectives(options, analysis.Adjectives, template);
        // 이 값들은 Validate를 거치지 않고 바로 적용되므로 스키마 Step에 맞춘다.
        AiProjectValidator.NormalizeOptions(options, template);
        project.CaptureCurrentTemplateOptions();
        return project;
    }

    private static void ApplyAdjectives(SaverOptions options, IReadOnlyList<string> adjectives, string template)
    {
        foreach (var adjective in adjectives)
        {
            switch (adjective)
            {
                case "천천히":
                    options.Speed *= 0.7;
                    options.Count = (int)Math.Round(options.Count * 0.8);
                    break;
                case "빠르게":
                    options.Speed *= 1.5;
                    options.Count = (int)Math.Round(options.Count * 1.2);
                    break;
                case "촘촘하게":
                    options.Count = (int)Math.Round(options.Count * 1.5);
                    break;
                case "은은하게":
                    if (template is Templates.Starfield or Templates.ClockText or Templates.AiArt)
                        options.Trail = Math.Min(1, options.Trail + 0.1);
                    break;
                case "선명하게":
                    if (template is Templates.Starfield or Templates.ClockText or Templates.AiArt)
                        options.Trail = Math.Max(0, options.Trail - 0.1);
                    break;
            }
        }
    }

    private static string CleanText(string text)
    {
        // char 단위 Take는 이모지 서로게이트를 분리하므로 Rune 단위로 자른다.
        var builder = new StringBuilder();
        var count = 0;
        var lines = 0;
        foreach (var rune in text.Replace("\r\n", "\n", StringComparison.Ordinal)
                     .Replace('\r', '\n').EnumerateRunes())
        {
            if (count >= 200 || lines >= 4) break;
            if (rune.Value == '\n')
            {
                if (lines == 0) continue;
                builder.Append('|');
                lines++;
                continue;
            }
            if (Rune.IsControl(rune)) continue;
            builder.Append(rune.ToString());
            count++;
        }
        var clean = builder.ToString().Trim();
        return clean.Length == 0 ? "AhBiYout Screen SaverCraft" : clean;
    }
}
