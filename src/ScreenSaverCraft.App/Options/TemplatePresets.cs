using ScreenSaverCraft.App.Ai;
using ScreenSaverCraft.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ScreenSaverCraft.App.Options;

/// <summary>편집기와 AI 추천이 함께 사용하는 템플릿별 프리셋.</summary>
/// <remarks>
/// 값은 모두 <see cref="OptionSchema"/>에 실제로 있는 키만 담는다. 미디어 경로와 잠금 설정은
/// 프리셋에서 절대 다루지 않으며, 템플릿 선택도 프리셋이 바꾸지 않는다.
/// </remarks>
internal sealed record TemplatePreset(
    string Id,
    string Template,
    string Name,
    string Hint,
    IReadOnlyList<(string Key, object Value)> Values);

internal static class TemplatePresetCatalog
{
    public const string Base = "base";
    public const string Calm = "calm";
    public const string Vivid = "vivid";

    private static readonly string[] PresetIds = [Base, Calm, Vivid];

    private static readonly HashSet<string> ForbiddenKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Template", "MediaFiles", "LockOnExit", "Text"
    };

    /// <summary>
    /// 프리셋이 건드리지 않는 사용자·전역 설정. 프리셋은 화면에 보이는 시각 옵션만 다룬다.
    /// </summary>
    internal static readonly HashSet<string> NonPresetKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Template", "MediaFiles", "LockOnExit", "MaxFps", "Text", "FontFamilyName",
        "BackgroundMusic", "BackgroundMusicVolume", "BackgroundMusicLoop",
        "WatermarkText", "WatermarkImage", "WatermarkPosition", "WatermarkColor",
        "WatermarkOpacity", "WatermarkFontSize", "WatermarkImageScale", "WatermarkFontFamily",
        "WatermarkBold", "WatermarkItalic", "WatermarkRotation", "WatermarkMargin", "WatermarkShadow"
    };

    /// <summary>1.15.0·1.16.0에서 추가된 키. legacy 프로젝트는 이 키들이 없으므로 비교에서 제외한다.</summary>
    internal static readonly HashSet<string> NewKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Bloom", "Vignette", "Grain", "NebulaDrift", "ShootingStars", "BubbleDepth",
        "MatrixMutation", "ParticleWind", "ParticleGlow", "AuroraReflection",
        "SnowGust", "SnowAccumulate", "FireworkShape", "FireworkSecondary", "FireworkFinale",
        "BlurBackground", "KenBurnsStyle", "ShowSeconds", "TextAlignment", "LineSpacing",
        "DateFormat", "AnalogSweep", "TextOutline", "ClockDesign", "AiArtPulse", "AiArtTextMotion",
        "AiArtPaletteCycle", "ThreeDMaterial", "ThreeDOutline", "ThreeDReflection",
        "ThreeDDifferential", "ThreeDDust", "ThreeDConnect", "ThreeDDepthFog"
    };

    private static TemplatePreset P(
        string template, string id, string name, string hint, params (string Key, object Value)[] values) =>
        new(id, template, name, hint, values);

    public static readonly IReadOnlyList<TemplatePreset> All =
    [
        P(Templates.Starfield, Base, "기본", "깊은 밤하늘의 균형 잡힌 별빛",
            ("Count", 160), ("Speed", 1.0), ("Size", 3), ("Trail", 0.28), ("Twinkle", 0.6), ("Nebula", true),
            ("NebulaDrift", 0.0), ("ShootingStars", false), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Starfield, Calm, "잔잔한", "느리게 흐르는 은은한 별빛",
            ("Count", 100), ("Speed", 0.5), ("Size", 2), ("Trail", 0.5), ("Twinkle", 0.3), ("Nebula", true),
            ("NebulaDrift", 0.2), ("ShootingStars", false), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Starfield, Vivid, "화려한", "많고 선명한 별이 빠르게 날아감",
            ("Count", 300), ("Speed", 1.8), ("Size", 4), ("Trail", 0.12), ("Twinkle", 0.9), ("Nebula", true),
            ("NebulaDrift", 0.8), ("ShootingStars", true), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.Bubbles, Base, "기본", "적당히 떠오르는 투명한 방울",
            ("Count", 120), ("Speed", 1.0), ("BubbleLife", 6.0), ("BubblePop", true), ("BubbleHighlight", 0.7),
            ("BubbleDepth", 1), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Bubbles, Calm, "잔잔한", "천천히 오래 유지되는 방울",
            ("Count", 70), ("Speed", 0.5), ("BubbleLife", 10.0), ("BubblePop", false), ("BubbleHighlight", 0.4),
            ("BubbleDepth", 2), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Bubbles, Vivid, "화려한", "많은 방울이 빠르게 터짐",
            ("Count", 220), ("Speed", 1.8), ("BubbleLife", 4.0), ("BubblePop", true), ("BubbleHighlight", 0.9),
            ("BubbleDepth", 3), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.Matrix, Base, "기본", "균형 잡힌 문자 폭포",
            ("Count", 120), ("Speed", 1.0), ("MatrixGlow", 0.6), ("MatrixGlitch", 0.08), ("Trail", 0.28),
            ("MatrixMutation", 0.0), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Matrix, Calm, "잔잔한", "글로우를 낮춘 고요한 코드 흐름",
            ("Count", 80), ("Speed", 0.5), ("MatrixGlow", 0.3), ("MatrixGlitch", 0.02), ("Trail", 0.5),
            ("MatrixMutation", 0.15), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Matrix, Vivid, "화려한", "글리치가 잦은 강한 코드 폭포",
            ("Count", 240), ("Speed", 1.8), ("MatrixGlow", 0.9), ("MatrixGlitch", 0.2), ("Trail", 0.1),
            ("MatrixMutation", 0.6), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.Particles, Base, "기본", "방사형 입자 흐름",
            ("Count", 160), ("Speed", 1.0), ("ParticleMode", "0"), ("ParticleTrail", 0.6),
            ("ParticleWind", 0.0), ("ParticleGlow", 0.0), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Particles, Calm, "잔잔한", "느리게 도는 궤도 입자",
            ("Count", 100), ("Speed", 0.5), ("ParticleMode", "3"), ("ParticleTrail", 0.8),
            ("ParticleWind", 0.2), ("ParticleGlow", 0.2), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Particles, Vivid, "화려한", "빠르게 소용돌이치는 입자",
            ("Count", 320), ("Speed", 1.8), ("ParticleMode", "2"), ("ParticleTrail", 0.2),
            ("ParticleWind", 0.8), ("ParticleGlow", 0.7), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.Slideshow, Base, "기본", "5초 간격의 페이드 전환",
            ("Transition", "fade"), ("SlideDuration", 5.0), ("TransitionDuration", 1.0),
            ("KenBurns", true), ("FitMode", "cover"), ("Loop", true),
            ("BackgroundMusic", ""), ("BackgroundMusicVolume", 0.5), ("BackgroundMusicLoop", true),
            ("KenBurnsStyle", "in"), ("BlurBackground", false), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Slideshow, Calm, "잔잔한", "오래 머무는 부드러운 페이드",
            ("Transition", "fade"), ("SlideDuration", 9.0), ("TransitionDuration", 1.5),
            ("KenBurns", false), ("FitMode", "contain"), ("Loop", true),
            ("BackgroundMusic", ""), ("BackgroundMusicVolume", 0.4), ("BackgroundMusicLoop", true),
            ("KenBurnsStyle", "out"), ("BlurBackground", false), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Slideshow, Vivid, "화려한", "짧고 역동적인 페이드+줌",
            ("Transition", "fadezoom"), ("SlideDuration", 3.5), ("TransitionDuration", 0.8),
            ("KenBurns", true), ("FitMode", "cover"), ("Loop", true),
            ("BackgroundMusic", ""), ("BackgroundMusicVolume", 0.65), ("BackgroundMusicLoop", true),
            ("KenBurnsStyle", "pan"), ("BlurBackground", true), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.Video, Base, "기본", "음소거 상태로 화면에 맞춰 반복",
            ("Mute", true), ("PlaybackRate", 1.0), ("FitMode", "cover"), ("GifFps", 0.0), ("Loop", true),
            ("BackgroundMusic", ""), ("BackgroundMusicVolume", 0.5), ("BackgroundMusicLoop", true),
            ("BlurBackground", false), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Video, Calm, "잔잔한", "천천히 재생하며 비율 유지",
            ("Mute", true), ("PlaybackRate", 0.75), ("FitMode", "contain"), ("GifFps", 0.0), ("Loop", true),
            ("BackgroundMusic", ""), ("BackgroundMusicVolume", 0.4), ("BackgroundMusicLoop", true),
            ("BlurBackground", true), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Video, Vivid, "화려한", "빠르게 재생하며 화면 채움",
            ("Mute", false), ("PlaybackRate", 1.5), ("FitMode", "cover"), ("GifFps", 0.0), ("Loop", true),
            ("BackgroundMusic", ""), ("BackgroundMusicVolume", 0.65), ("BackgroundMusicLoop", true),
            ("BlurBackground", true), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.ClockText, Base, "기본", "가운데 디지털 시계와 날짜",
            ("ClockDesign", "auto"), ("AnalogClock", false), ("ShowClock", true), ("ShowDate", true), ("Use24Hour", true),
            ("ClockPosition", "center"), ("TextGlow", 0.5), ("FontSize", 64), ("Trail", 0.28),
            ("ShowSeconds", true), ("TextAlignment", "center"), ("LineSpacing", 1.0), ("DateFormat", "ko"),
            ("AnalogSweep", false), ("TextOutline", 0.0),
            ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.ClockText, Calm, "잔잔한", "아래쪽 아날로그 시계와 낮은 글로우",
            ("ClockDesign", "auto"), ("AnalogClock", true), ("ShowClock", true), ("ShowDate", false), ("ClockPosition", "bottom"),
            ("TextGlow", 0.25), ("FontSize", 48), ("Trail", 0.5),
            ("ShowSeconds", false), ("TextAlignment", "center"), ("LineSpacing", 1.1), ("DateFormat", "long"),
            ("AnalogSweep", true), ("TextOutline", 0.0),
            ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.ClockText, Vivid, "화려한", "위쪽 대형 시계와 강한 글로우",
            ("ClockDesign", "auto"), ("AnalogClock", false), ("ShowClock", true), ("ShowDate", true), ("ClockPosition", "top"),
            ("TextGlow", 0.9), ("FontSize", 88), ("Trail", 0.1),
            ("ShowSeconds", true), ("TextAlignment", "center"), ("LineSpacing", 1.0), ("DateFormat", "iso"),
            ("AnalogSweep", false), ("TextOutline", 0.4),
            ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.Aurora, Base, "기본", "여러 리본이 균형 있게 흔들림",
            ("Count", 8), ("Speed", 1.0), ("Spread", 1.0), ("AuroraGlow", 0.7), ("AuroraStars", true), ("Trail", 0.28),
            ("AuroraReflection", false), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Aurora, Calm, "잔잔한", "넓지 않은 리본이 느리게 흐름",
            ("Count", 4), ("Speed", 0.5), ("Spread", 0.6), ("AuroraGlow", 0.4), ("AuroraStars", true), ("Trail", 0.6),
            ("AuroraReflection", true), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Aurora, Vivid, "화려한", "많은 리본이 크게 흔들림",
            ("Count", 14), ("Speed", 1.8), ("Spread", 2.0), ("AuroraGlow", 1.0), ("AuroraStars", false), ("Trail", 0.1),
            ("AuroraReflection", true), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.Snow, Base, "기본", "적당한 바람의 눈내림",
            ("Count", 220), ("Speed", 1.0), ("SnowWind", 0.3), ("SnowSway", 0.5), ("SnowGradient", true), ("Trail", 0.28),
            ("SnowGust", 0.0), ("SnowAccumulate", false), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Snow, Calm, "잔잔한", "거의 바람 없는 부드러운 눈",
            ("Count", 120), ("Speed", 0.5), ("SnowWind", 0.1), ("SnowSway", 0.2), ("SnowGradient", true), ("Trail", 0.6),
            ("SnowGust", 0.15), ("SnowAccumulate", true), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Snow, Vivid, "화려한", "많은 눈이 강한 바람에 날림",
            ("Count", 420), ("Speed", 1.8), ("SnowWind", 1.0), ("SnowSway", 1.2), ("SnowGradient", false), ("Trail", 0.1),
            ("SnowGust", 1.2), ("SnowAccumulate", true), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.Fireworks, Base, "기본", "1.2초 간격의 균형 잡힌 폭발",
            ("LaunchInterval", 1.2), ("BurstParticles", 90), ("FireworksGravity", 0.05), ("Speed", 1.0), ("Trail", 0.28),
            ("FireworkShape", "peony"), ("FireworkSecondary", false), ("FireworkFinale", false),
            ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Fireworks, Calm, "잔잔한", "드물게 피는 큰 원형 폭발",
            ("LaunchInterval", 2.5), ("BurstParticles", 50), ("FireworksGravity", 0.08), ("Speed", 0.5), ("Trail", 0.6),
            ("FireworkShape", "ring"), ("FireworkSecondary", false), ("FireworkFinale", false),
            ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Fireworks, Vivid, "화려한", "빠르게 연발하는 촘촘한 폭발",
            ("LaunchInterval", 0.5), ("BurstParticles", 180), ("FireworksGravity", 0.03), ("Speed", 1.8), ("Trail", 0.1),
            ("FireworkShape", "willow"), ("FireworkSecondary", true), ("FireworkFinale", true),
            ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.AiArt, Base, "기본", "흐르는 리본이 균형 있게 움직임",
            ("AiArtStyle", "0"), ("AiArtFlow", 1.0), ("AiArtGlow", 0.7), ("Count", 96), ("Size", 7), ("Trail", 0.28),
            ("AiArtPulse", 0.0), ("AiArtTextMotion", "static"), ("AiArtPaletteCycle", 0.0),
            ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.AiArt, Calm, "잔잔한", "완만한 파동과 낮은 글로우",
            ("AiArtStyle", "2"), ("AiArtFlow", 0.4), ("AiArtGlow", 0.4), ("Count", 60), ("Size", 5), ("Trail", 0.6),
            ("AiArtPulse", 0.2), ("AiArtTextMotion", "fade"), ("AiArtPaletteCycle", 0.1),
            ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.AiArt, Vivid, "화려한", "강한 소용돌이와 밝은 빛",
            ("AiArtStyle", "1"), ("AiArtFlow", 2.2), ("AiArtGlow", 1.0), ("Count", 160), ("Size", 9), ("Trail", 0.1),
            ("AiArtPulse", 0.8), ("AiArtTextMotion", "slide"), ("AiArtPaletteCycle", 0.6),
            ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.ThreeDShape, Base, "기본", "회전하는 토러스 세 개",
            ("ThreeDModel", "torus"), ("ThreeDMode", "solid"), ("ThreeDModelCount", 3), ("Speed", 1.0),
            ("ThreeDCameraDistance", 6.0), ("ThreeDTilt", 0.25), ("ThreeDGlow", 0.6), ("ThreeDOrbit", true), ("Trail", 0.12),
            ("ThreeDMaterial", "matte"), ("ThreeDOutline", 0.0), ("ThreeDReflection", false),
            ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.ThreeDShape, Calm, "잔잔한", "고정된 와이어프레임 구 하나",
            ("ThreeDModel", "sphere"), ("ThreeDMode", "wireframe"), ("ThreeDModelCount", 1), ("Speed", 0.5),
            ("ThreeDCameraDistance", 8.0), ("ThreeDGlow", 0.3), ("ThreeDOrbit", false), ("Trail", 0.4),
            ("ThreeDMaterial", "matte"), ("ThreeDOutline", 0.0), ("ThreeDReflection", false),
            ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.ThreeDShape, Vivid, "화려한", "많은 매듭이 점으로 빠르게 공전",
            ("ThreeDModel", "knot"), ("ThreeDMode", "points"), ("ThreeDModelCount", 7), ("Speed", 1.8),
            ("ThreeDCameraDistance", 4.6), ("ThreeDGlow", 1.0), ("ThreeDOrbit", true), ("Trail", 0.06),
            ("ThreeDMaterial", "metal"), ("ThreeDOutline", 0.4), ("ThreeDReflection", true),
            ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.ThreeDGalaxy, Base, "기본", "네 개의 나선팔이 있는 은하",
            ("Count", 420), ("Speed", 1.0), ("ThreeDArms", 4), ("ThreeDCameraDistance", 6.0),
            ("ThreeDTilt", 0.35), ("ThreeDGlow", 0.65), ("ThreeDOrbit", true), ("Trail", 0.14),
            ("ThreeDDifferential", 0.0), ("ThreeDDust", 0.0), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.ThreeDGalaxy, Calm, "잔잔한", "두 개의 나선팔이 느리게 회전",
            ("Count", 240), ("Speed", 0.5), ("ThreeDArms", 2), ("ThreeDCameraDistance", 8.0),
            ("ThreeDTilt", 0.1), ("ThreeDGlow", 0.35), ("ThreeDOrbit", false), ("Trail", 0.4),
            ("ThreeDDifferential", 0.3), ("ThreeDDust", 0.2), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.ThreeDGalaxy, Vivid, "화려한", "많은 별과 나선팔이 빠르게 회전",
            ("Count", 700), ("Speed", 1.8), ("ThreeDArms", 7), ("ThreeDCameraDistance", 4.6),
            ("ThreeDTilt", 0.6), ("ThreeDGlow", 1.0), ("ThreeDOrbit", true), ("Trail", 0.08),
            ("ThreeDDifferential", 0.8), ("ThreeDDust", 0.6), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.ThreeDParticles, Base, "기본", "궤도를 도는 입자 구름",
            ("Count", 320), ("Speed", 1.0), ("ThreeDParticleMode", "orbit"), ("Size", 9),
            ("ThreeDCameraDistance", 6.0), ("ThreeDTilt", 0.2), ("ThreeDGlow", 0.65), ("Trail", 0.12),
            ("ThreeDConnect", false), ("ThreeDDepthFog", 0.0), ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.ThreeDParticles, Calm, "잔잔한", "천천히 솟는 작은 분수",
            ("Count", 180), ("Speed", 0.5), ("ThreeDParticleMode", "fountain"), ("Size", 6),
            ("ThreeDCameraDistance", 8.0), ("ThreeDGlow", 0.3), ("Trail", 0.4),
            ("ThreeDConnect", false), ("ThreeDDepthFog", 0.2), ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.ThreeDParticles, Vivid, "화려한", "빠르게 회전하는 큰 와류",
            ("Count", 600), ("Speed", 1.8), ("ThreeDParticleMode", "vortex"), ("Size", 13),
            ("ThreeDCameraDistance", 4.6), ("ThreeDGlow", 1.0), ("Trail", 0.08),
            ("ThreeDConnect", true), ("ThreeDDepthFog", 0.5), ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03)),

        P(Templates.Planet, Base, "기본", "고리 행성과 은은한 성운이 떠 있는 심우주",
            ("Count", 160), ("Speed", 1.0), ("Size", 3), ("PlanetSize", 28), ("PlanetRings", true),
            ("PlanetRingCount", 3), ("PlanetRingTilt", 0.32), ("PlanetMoons", 2), ("PlanetGlow", 0.65),
            ("PlanetClouds", 0.6), ("PlanetBands", true), ("PlanetRotation", 0.35), ("Trail", 0.28),
            ("Bloom", 0.0), ("Vignette", 0.0), ("Grain", 0.0)),
        P(Templates.Planet, Calm, "잔잔한", "가는 고리와 옅은 성운이 천천히 흐르는 행성",
            ("Count", 90), ("Speed", 0.5), ("Size", 2), ("PlanetSize", 26), ("PlanetRings", true),
            ("PlanetRingCount", 2), ("PlanetRingTilt", 0.22), ("PlanetMoons", 1), ("PlanetGlow", 0.4),
            ("PlanetClouds", 0.8), ("PlanetBands", true), ("PlanetRotation", 0.2), ("Trail", 0.5),
            ("Bloom", 0.1), ("Vignette", 0.15), ("Grain", 0.04)),
        P(Templates.Planet, Vivid, "화려한", "두꺼운 고리와 많은 위성이 선명하게 빛남",
            ("Count", 340), ("Speed", 1.8), ("Size", 5), ("PlanetSize", 36), ("PlanetRings", true),
            ("PlanetRingCount", 5), ("PlanetRingTilt", 0.55), ("PlanetMoons", 4), ("PlanetGlow", 1.0),
            ("PlanetClouds", 0.3), ("PlanetBands", true), ("PlanetRotation", 0.9), ("Trail", 0.08),
            ("Bloom", 0.45), ("Vignette", 0.2), ("Grain", 0.03))
    ];

    public static IReadOnlyList<TemplatePreset> For(string template) =>
        All.Where(p => p.Template == template).ToArray();

    public static TemplatePreset? Get(string template, string? id) =>
        For(template).FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static TemplatePreset Default(string template) =>
        Get(template, Base) ?? All[0];

    /// <summary>현재 옵션이 어떤 프리셋과 같은지 찾는다. 없으면 기본 프리셋으로 본다.</summary>
    public static string MatchId(SaverOptions options, string template)
    {
        static bool Matches(TemplatePreset preset, SaverOptions options, bool ignoreNewKeys)
        {
            foreach (var (key, value) in preset.Values)
            {
                if (ignoreNewKeys && NewKeys.Contains(key)) continue;
                var current = typeof(SaverOptions).GetProperty(key)?.GetValue(options);
                if (!string.Equals(
                        Convert.ToString(current, CultureInfo.InvariantCulture),
                        Convert.ToString(value, CultureInfo.InvariantCulture),
                        StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        foreach (var preset in For(template))
            if (Matches(preset, options, ignoreNewKeys: false)) return preset.Id;

        // 1.15.0 이전 프로젝트는 새 키가 없으므로 기존 키만으로 한 번 더 찾는다.
        foreach (var preset in For(template))
            if (Matches(preset, options, ignoreNewKeys: true)) return preset.Id;

        return Base;
    }

    /// <summary>생성된 프로젝트 이름에 표시된 프리셋 이름을 되찾는다.</summary>
    public static string? IdFromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return All.FirstOrDefault(p => name.Contains(p.Name, StringComparison.Ordinal))?.Id;
    }

    /// <summary>요구 사항의 형용사와 분위기에서 가장 가까운 프리셋을 고른다.</summary>
    public static string ResolveId(string template, string mood, IReadOnlyList<string> adjectives)
    {
        if (adjectives.Any(a => a is "천천히" or "은은하게")) return Calm;
        if (adjectives.Any(a => a is "빠르게" or "촘촘하게" or "선명하게")) return Vivid;
        return mood switch
        {
            "차분함" or "미니멀" => Calm,
            "생동감" or "따뜻함" => Vivid,
            _ => Base
        };
    }

    public static TemplatePreset Resolve(string template, string mood, IReadOnlyList<string> adjectives) =>
        Get(template, ResolveId(template, mood, adjectives)) ?? Default(template);

    /// <summary>
    /// 프리셋의 핵심 값 외에 해당 템플릿에서 쓸 수 있는 나머지 시각 옵션을 채운다.
    /// 기본은 중립값, 잔잔한은 딥 오션, 화려한은 선셋 네온 색감을 쓴다.
    /// </summary>
    internal static IReadOnlyList<(string Key, object Value)> ExtendedValues(TemplatePreset preset)
    {
        var core = preset.Values.Select(value => value.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<(string Key, object Value)>();
        foreach (var field in OptionSchema.For(preset.Template))
        {
            if (core.Contains(field.Key) || NonPresetKeys.Contains(field.Key)) continue;
            if (TryExtendedValue(field, preset.Id, out var value))
                result.Add((field.Key, value));
        }
        return result;
    }

    private static bool TryExtendedValue(OptionField field, string presetId, out object value)
    {
        var calm = presetId.Equals(Calm, StringComparison.OrdinalIgnoreCase);
        var vivid = presetId.Equals(Vivid, StringComparison.OrdinalIgnoreCase);
        var theme = calm ? ColorThemeCatalog.Find("ocean")
            : vivid ? ColorThemeCatalog.Find("sunset")
            : null;

        switch (field.Key)
        {
            case "BackgroundColor":
                value = theme?.Background ?? "#05070F";
                return true;
            case "PrimaryColor":
                value = theme?.Primary ?? "#FFFFFF";
                return true;
            case "SecondaryColor":
                value = theme?.Secondary ?? "#4FC3F7";
                return true;
            case "Palette":
                value = theme?.Palette ?? "#00E676,#4FC3F7,#7C4DFF,#EC407A";
                return true;
            case "Spread":
                value = vivid ? 2.0 : calm ? 0.6 : 1.0;
                return true;
            case "Size":
                value = vivid ? 5 : calm ? 2 : 3;
                return true;
            case "Trail":
                value = vivid ? 0.12 : calm ? 0.5 : 0.28;
                return true;
            case "MatrixCharacters":
                value = vivid
                    ? "01アイウエオカキクケコサシスセソタチツテト"
                    : calm ? "01"
                    : "0101101012103456789ABCDEFGHIJKLMNOPQRSTUVWXYZ가나다라마바사아자차카타파하";
                return true;
            case "Shuffle":
                value = vivid;
                return true;
            case "SnowMinSize":
                value = vivid ? 3 : calm ? 1 : 2;
                return true;
            case "SnowMaxSize":
                value = vivid ? 14 : calm ? 5 : 8;
                return true;
            case "AiArtShowText":
                value = true;
                return true;
            case "FontSize":
                value = vivid ? 88 : calm ? 48 : 64;
                return true;
            case "Speed":
                value = vivid ? 1.8 : calm ? 0.5 : 1.0;
                return true;
            case "Use24Hour":
                value = true;
                return true;
            case "ThreeDTilt":
                value = vivid ? 0.6 : calm ? 0.1 : 0.25;
                return true;
            case "DigitalBlink":
                value = !calm;
                return true;
            case "DigitalShadow":
                value = vivid;
                return true;
            case "AnalogNumerals":
                value = !calm;
                return true;
            case "AnalogTicks":
                value = vivid ? 60 : calm ? 12 : 60;
                return true;
            case "AnalogSecondHand":
                value = !calm;
                return true;
            case "FlipCorner":
                value = vivid ? 0.2 : calm ? 0.06 : 0.12;
                return true;
            case "FlipSplitLine":
                value = !calm;
                return true;
            case "FlipShadow":
                value = vivid ? 0.8 : calm ? 0.2 : 0.5;
                return true;
            case "MinimalLineWeight":
                value = vivid ? 2.4 : calm ? 0.8 : 1.4;
                return true;
            case "MinimalDots":
                value = vivid;
                return true;
            case "RingThickness":
                value = vivid ? 0.12 : calm ? 0.05 : 0.075;
                return true;
            case "RingTicks":
                value = vivid ? 60 : calm ? 12 : 24;
                return true;
            case "RingGlow":
                value = vivid ? 0.8 : calm ? 0.2 : 0.5;
                return true;
            case "BinaryDotScale":
                value = vivid ? 1.4 : calm ? 0.8 : 1.0;
                return true;
            case "BinaryLabels":
                value = true;
                return true;
            case "BinaryDigits":
                value = !calm;
                return true;
            case "WordUnderline":
                value = !calm;
                return true;
            case "WordSecondsDot":
                value = vivid;
                return true;
            case "NeonGlow":
                value = vivid ? 1.6 : calm ? 0.6 : 1.0;
                return true;
            case "NeonFlicker":
                value = vivid ? 0.7 : calm ? 0.1 : 0.25;
                return true;
            case "NeonFrame":
                value = !calm;
                return true;
            case "ClockMode":
                value = "time";
                return true;
            case "ClockSpanMinutes":
                value = vivid ? 5 : calm ? 60 : 25;
                return true;
            case "ClockExtraZones":
                value = vivid ? "9,-5,5.5" : calm ? "0" : "9";
                return true;
            default:
                value = null!;
                return false;
        }
    }

    /// <summary>프리셋 값을 옵션에 적용한 뒤 스키마 범위와 step으로 정규화한다.</summary>
    public static void Apply(SaverOptions options, TemplatePreset preset, string template)
    {
        if (options.Template != template) options.Template = template;
        var allowed = OptionSchema.For(template).Select(f => f.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var applied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in preset.Values)
        {
            if (ForbiddenKeys.Contains(key) || !allowed.Contains(key)) continue;
            AiProjectValidator.SetOption(options, key, value);
            applied.Add(key);
        }
        // 핵심 값이 아닌 템플릿별 시각 옵션도 함께 적용해 프리셋이 화면 전체를 구성한다.
        foreach (var (key, value) in ExtendedValues(preset))
        {
            if (NonPresetKeys.Contains(key) || !allowed.Contains(key) || applied.Contains(key)) continue;
            AiProjectValidator.SetOption(options, key, value);
        }
        AiProjectValidator.NormalizeOptions(options, template);
    }
}
