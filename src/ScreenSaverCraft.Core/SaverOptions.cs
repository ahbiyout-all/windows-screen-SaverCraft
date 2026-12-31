namespace ScreenSaverCraft.Core;

/// <summary>템플릿 종류.</summary>
public static class Templates
{
    public const string Starfield = "starfield";
    public const string Bubbles = "bubbles";
    public const string Matrix = "matrix";
    public const string Particles = "particles";
    public const string Slideshow = "slideshow";
    public const string Video = "video";
    public const string ClockText = "clocktext";
    public const string Aurora = "aurora";
    public const string Snow = "snow";
    public const string Fireworks = "fireworks";
    public const string AiArt = "aiart";
    public const string ThreeDShape = "threedshape";
    public const string ThreeDGalaxy = "threedgalaxy";
    public const string ThreeDParticles = "threedparticles";
    public const string Planet = "planet";

    public static readonly string[] All =
    [
        Starfield, Bubbles, Matrix, Particles, Slideshow, Video, ClockText,
        Aurora, Snow, Fireworks, AiArt,
        ThreeDShape, ThreeDGalaxy, ThreeDParticles, Planet
    ];
}

/// <summary>모든 템플릿이 공유하는 설정. JSON 직렬화에 적합한 단순 형식만 사용한다.</summary>
public sealed class SaverOptions
{
    public string Template { get; set; } = Templates.Starfield;
    public string BackgroundColor { get; set; } = "#05070F";

    // 공통 애니메이션 옵션
    public int Count { get; set; } = 160;
    public double Speed { get; set; } = 1.0;
    public int Size { get; set; } = 3;
    public string PrimaryColor { get; set; } = "#FFFFFF";
    public string SecondaryColor { get; set; } = "#4FC3F7";
    public double Trail { get; set; } = 0.28;
    public double Spread { get; set; } = 1.0;
    public int MaxFps { get; set; } = 60;

    // 공통 후처리 (0이면 기존과 동일하게 오프스크린을 만들지 않는다)
    public double Bloom { get; set; } = 0;
    public double Vignette { get; set; } = 0;
    public double Grain { get; set; } = 0;

    // 워터마크 (모든 템플릿 공통 오버레이, 비어 있으면 표시하지 않음)
    public string WatermarkText { get; set; } = "";
    public string WatermarkImage { get; set; } = ""; // 내부 자산 파일 이름만 저장
    public string WatermarkPosition { get; set; } = "bottomright"; // none, topleft, top, topright, left, center, right, bottomleft, bottom, bottomright
    public string WatermarkColor { get; set; } = "#FFFFFF";
    public double WatermarkOpacity { get; set; } = 0.65;
    public int WatermarkFontSize { get; set; } = 28;
    public double WatermarkImageScale { get; set; } = 0.25;
    public string WatermarkFontFamily { get; set; } = ""; // 비어 있으면 화면 글꼴 사용
    public bool WatermarkBold { get; set; } = false;
    public bool WatermarkItalic { get; set; } = false;
    public int WatermarkRotation { get; set; } = 0; // -45..45도
    public int WatermarkMargin { get; set; } = 24;
    public bool WatermarkShadow { get; set; } = true;

    // Matrix
    public string MatrixCharacters { get; set; } = "0101101012103456789ABCDEFGHIJKLMNOPQRSTUVWXYZ가나다라마바사아자차카타파하";
    public double MatrixGlow { get; set; } = 0.6;
    public double MatrixGlitch { get; set; } = 0.08;
    public double MatrixMutation { get; set; } = 0;

    // Bubbles
    public bool BubblePop { get; set; } = true;
    public double BubbleLife { get; set; } = 6.0;
    public double BubbleHighlight { get; set; } = 0.7;
    public int BubbleDepth { get; set; } = 1; // 1~3 깊이 층

    // Particles
    public int ParticleMode { get; set; } = 0; // 0: 방사, 1: 중력, 2: 와류, 3: 궤도, 4: 나비
    public double ParticleTrail { get; set; } = 0.6;
    public double ParticleWind { get; set; } = 0;
    public double ParticleGlow { get; set; } = 0;

    // 시계 / 텍스트
    public string Text { get; set; } = "AhBiYout Screen SaverCraft";
    public string ClockDesign { get; set; } = "auto"; // auto, digital, analog, flip, minimal, rings, binary, word, neon
    public string FontFamilyName { get; set; } = "Malgun Gothic";
    public int FontSize { get; set; } = 64;
    public bool ShowClock { get; set; } = true;
    public bool ShowDate { get; set; } = true;
    public bool Use24Hour { get; set; } = true;
    public string ClockPosition { get; set; } = "center";
    public bool ShowSeconds { get; set; } = true;
    public string TextAlignment { get; set; } = "center"; // left, center, right
    public double LineSpacing { get; set; } = 1.0;
    public string DateFormat { get; set; } = "ko"; // ko, long, iso, short
    public bool AnalogSweep { get; set; } = false;
    public double TextOutline { get; set; } = 0;
    public string ClockMode { get; set; } = "time"; // time, countdown, timer
    public int ClockSpanMinutes { get; set; } = 25; // 카운트다운 길이(분)
    public string ClockExtraZones { get; set; } = string.Empty; // UTC 오프셋 목록, 예: "9,-5,5.5"

    // 시계 디자인별 세부 옵션
    public bool DigitalBlink { get; set; } = true;
    public bool DigitalShadow { get; set; } = true;
    public bool AnalogNumerals { get; set; } = true;
    public int AnalogTicks { get; set; } = 60;
    public bool AnalogSecondHand { get; set; } = true;
    public double FlipCorner { get; set; } = 0.12; // 카드 높이 대비 모서리 둥글기
    public bool FlipSplitLine { get; set; } = true;
    public double FlipShadow { get; set; } = 0.5;
    public double MinimalLineWeight { get; set; } = 1.4;
    public bool MinimalDots { get; set; } = false;
    public double RingThickness { get; set; } = 0.075; // 반지름 대비 링 두께
    public int RingTicks { get; set; } = 24;
    public double RingGlow { get; set; } = 0.5;
    public double BinaryDotScale { get; set; } = 1.0;
    public bool BinaryLabels { get; set; } = true;
    public bool BinaryDigits { get; set; } = true;
    public bool WordUnderline { get; set; } = true;
    public bool WordSecondsDot { get; set; } = true;
    public double NeonGlow { get; set; } = 1.0;
    public double NeonFlicker { get; set; } = 0.25;
    public bool NeonFrame { get; set; } = true;

    // 이미지 / 영상
    public string Transition { get; set; } = "fade";
    public double SlideDuration { get; set; } = 5.0;
    public double TransitionDuration { get; set; } = 1.0;
    public string FitMode { get; set; } = "contain";
    public bool Loop { get; set; } = true;
    public bool Mute { get; set; } = true;
    public double PlaybackRate { get; set; } = 1.0;
    public bool Shuffle { get; set; } = false;
    public bool KenBurns { get; set; } = true;
    public string KenBurnsStyle { get; set; } = "in"; // in, out, pan
    public bool BlurBackground { get; set; } = false;
    public double GifFps { get; set; } = 0; // 0: 원본 프레임레이트 사용
    public List<string> MediaFiles { get; set; } = [];

    // 슬라이드·영상 배경 음악 (내부 자산 파일 이름만 저장, 비어 있으면 재생하지 않음)
    public string BackgroundMusic { get; set; } = "";
    public double BackgroundMusicVolume { get; set; } = 0.5; // 0~1
    public bool BackgroundMusicLoop { get; set; } = true;

    // 별빛 고도화
    public bool Nebula { get; set; } = true;
    public double Twinkle { get; set; } = 0.6;
    public double NebulaDrift { get; set; } = 0;
    public bool ShootingStars { get; set; } = false;

    // 오로라
    public string Palette { get; set; } = "#00E676,#4FC3F7,#7C4DFF,#EC407A";
    public double AuroraGlow { get; set; } = 0.7;
    public bool AuroraStars { get; set; } = true;
    public bool AuroraReflection { get; set; } = false;

    // 눈내림
    public double SnowWind { get; set; } = 0.3;
    public int SnowMinSize { get; set; } = 2;
    public int SnowMaxSize { get; set; } = 8;
    public double SnowSway { get; set; } = 0.5;
    public bool SnowGradient { get; set; } = true;
    public double SnowGust { get; set; } = 0;
    public bool SnowAccumulate { get; set; } = false;

    // 불꽃놀이
    public double LaunchInterval { get; set; } = 1.2;
    public int BurstParticles { get; set; } = 90;
    public double FireworksGravity { get; set; } = 0.05;
    public string FireworkShape { get; set; } = "peony"; // peony, ring, willow, palm
    public bool FireworkSecondary { get; set; } = false;
    public bool FireworkFinale { get; set; } = false;

    // 시계 / 문구 고도화
    public bool AnalogClock { get; set; } = false;
    public double TextGlow { get; set; } = 0.5;

    // AI 아트 (AI 자동 제작 전용 템플릿)
    public int AiArtStyle { get; set; } = 0; // 0: 흐르는 리본, 1: 소용돌이, 2: 파동, 3: 성운, 4: 궤도
    public double AiArtGlow { get; set; } = 0.7;
    public double AiArtFlow { get; set; } = 1.0;
    public bool AiArtShowText { get; set; } = true;
    public double AiArtPulse { get; set; } = 0;
    public string AiArtTextMotion { get; set; } = "static"; // static, fade, slide, pulse
    public double AiArtPaletteCycle { get; set; } = 0;

    // 절차적 3D 템플릿 (외부 모델 파일 없이 코드로 메시를 만든다)
    public string ThreeDModel { get; set; } = "torus"; // torus, knot, sphere, cube, icosa, random
    public string ThreeDMode { get; set; } = "solid"; // solid, wireframe, points
    public int ThreeDModelCount { get; set; } = 3;
    public double ThreeDCameraDistance { get; set; } = 6.0;
    public double ThreeDTilt { get; set; } = 0.25;
    public double ThreeDGlow { get; set; } = 0.6;
    public bool ThreeDOrbit { get; set; } = true;
    public int ThreeDArms { get; set; } = 4;
    public string ThreeDParticleMode { get; set; } = "orbit"; // orbit, vortex, fountain
    public string ThreeDMaterial { get; set; } = "matte"; // matte, metal
    public double ThreeDOutline { get; set; } = 0;
    public bool ThreeDReflection { get; set; } = false;
    public double ThreeDDifferential { get; set; } = 0;
    public double ThreeDDust { get; set; } = 0;
    public bool ThreeDConnect { get; set; } = false;
    public double ThreeDDepthFog { get; set; } = 0;

    // 행성 (고리 행성과 성운)
    public int PlanetSize { get; set; } = 28; // 화면 짧은 변 대비 행성 지름(%)
    public bool PlanetRings { get; set; } = true;
    public int PlanetRingCount { get; set; } = 3;
    public double PlanetRingTilt { get; set; } = 0.32; // 0에 가까울수록 얇은 고리
    public int PlanetMoons { get; set; } = 2;
    public double PlanetGlow { get; set; } = 0.65;
    public double PlanetClouds { get; set; } = 0.6; // 성운 밀도(0~1)
    public bool PlanetBands { get; set; } = true;
    public double PlanetRotation { get; set; } = 0.35;

    // 런타임
    public bool LockOnExit { get; set; } = false;

    // 편집기 랜덤 주사위에서 제외한 옵션 키(쉼표 구분). 렌더링에는 영향을 주지 않는다.
    public string RandomExcludedKeys { get; set; } = "";

    public SaverOptions Clone()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this);
        return System.Text.Json.JsonSerializer.Deserialize<SaverOptions>(json)!;
    }

    /// <summary>현재 옵션을 JSON 문자열로 직렬화한다. 사용자 템플릿 내보내기에 사용한다.</summary>
    public string ToJson()
    {
        return System.Text.Json.JsonSerializer.Serialize(this, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true
        });
    }

    /// <summary>JSON 문자열에서 옵션을 역직렬화한다. 사용자 템플릿 가져오기에 사용한다.</summary>
    public static SaverOptions FromJson(string json)
    {
        return System.Text.Json.JsonSerializer.Deserialize<SaverOptions>(json)
            ?? new SaverOptions();
    }
}
