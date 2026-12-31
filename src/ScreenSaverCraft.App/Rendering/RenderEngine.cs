using ScreenSaverCraft.Core;
using SkiaSharp;
using System.Globalization;
using System.IO;

namespace ScreenSaverCraft.App.Rendering;

/// <summary>템플릿별 프레임 렌더러. 외부 상태는 SaverOptions와 시간뿐이다.</summary>
internal sealed class RenderEngine : IDisposable
{
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear);

    // InvariantGlobalization 환경에서도 한국어 요일이 표시되도록 문화권을 한 번만 준비한다.
    private static readonly CultureInfo KoreanCulture = CreateKoreanCulture();

    // 신뢰할 수 없는 프로젝트 파일의 Count가 수억 개로 들어와도 메모리를 고갈시키지 않게 한다.
    private const int MaxParticleCount = 800;

    private static CultureInfo CreateKoreanCulture()
    {
        try { return CultureInfo.GetCultureInfo("ko-KR"); }
        catch { return CultureInfo.InvariantCulture; }
    }

    private string _template = string.Empty;
    private string _mediaSignature = string.Empty;
    private string _stateSignature = string.Empty;
    private int _width;
    private int _height;
    private Random _random = new();

    private readonly List<Star> _stars = [];
    private readonly List<Bubble> _bubbles = [];
    private readonly List<MatrixColumn> _columns = [];
    private readonly List<Particle> _particles = [];
    private readonly List<Snowflake> _snow = [];
    private readonly List<Rocket> _rockets = [];
    private readonly List<Spark> _sparks = [];
    private readonly List<AmbientStar> _ambientStars = [];
    private readonly List<Ripple> _ripples = [];
    private readonly List<Meteor> _meteors = [];
    private readonly List<string> _gifPaths = [];
    private readonly List<SlideItem> _slides = [];
    private readonly List<SKBitmap> _images = [];
    private SKBitmap? _watermarkBitmap;
    private readonly List<Mesh3D> _threeDModels = [];
    private readonly List<Vec3> _threeDPoints = [];
    private readonly List<Vec3> _threeDDustPoints = [];
    private readonly List<SKBitmap> _threeDGlowSprites = [];
    private string _threeDKind = "torus";
    private SKBitmap? _auroraLayer;
    private SKBitmap? _background;
    private SKBitmap? _bubbleSpriteA;
    private SKBitmap? _bubbleSpriteB;
    private SKBitmap? _slideBlurCache;
    private int _slideBlurOwner = -1;
    private int _slideIndex;
    private long _slideStart;
    private long _lastNow;
    private long _clockStartedAt;
    private double _launchTimer;
    private double _finaleTimer;
    private double _meteorTimer;
    private double _snowAccum;
    private double _driftX;
    private double _driftY;
    private double _dt = 1.0 / 60.0;
    private double _frameScale = 1.0;
    private double _scale = 1.0;
    private bool _effectsActive;
    private readonly FrameEffects _effects = new();
    private GifPlayer _gifActive = new();
    private GifPlayer _gifStandby = new();
    private int _gifIndex = -1;
    private int _gifNextIndex = -1;
    private GifPlayer _slideGif = new();
    private GifPlayer _slideNextGif = new();
    private int _slideGifOwner = -1;
    private int _slideNextGifOwner = -1;
    private readonly List<PendingBurst> _pendingBursts = [];
    private readonly List<ProjectedScreen> _projectedPoints = [];
    private readonly Dictionary<string, SKTypeface?> _fonts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<char, SKTypeface?> _fallbackFonts = [];
    private string _matrixGlyphSource = string.Empty;
    private string[] _matrixGlyphs = [];
    private readonly SKPathBuilder _planetBandBuilder = new();
    private static readonly double[] PlanetCloudLayout = BuildPlanetCloudLayout();

    private static double[] BuildPlanetCloudLayout()
    {
        var rng = new Random(0x504C414E); // PLAN
        var layout = new double[6 * 3];
        for (var i = 0; i < 6; i++)
        {
            layout[i * 3] = 0.15 + 0.7 * rng.NextDouble();
            layout[i * 3 + 1] = 0.15 + 0.7 * rng.NextDouble();
            layout[i * 3 + 2] = 0.18 + 0.12 * rng.NextDouble();
        }
        return layout;
    }

    private sealed class Star { public double X, Y, Z; }
    private sealed class Bubble
    {
        public double X, Y, R, Speed, Phase, Life, MaxLife;
        public int Depth = 1;
        public bool UseSecondary;
    }
    private sealed class Ripple { public double X, Y, R, Alpha; }
    private sealed class Meteor { public double X, Y, VX, VY, Life, MaxLife; }
    private sealed class MatrixColumn { public int Index; public double Y, Speed; }
    private sealed class SlideItem { public int ImageIndex = -1; public string? GifPath; public bool IsGif => GifPath is not null; }
    private sealed class Particle
    {
        public double X, Y, OldX, OldY, VX, VY, Life, MaxLife;
        public double Phase, BaseX, BaseY, AmpX, AmpY;
        public SKColor StartColor, EndColor;
    }
    private sealed class Snowflake { public double X, Y, R, Speed, Phase; public int Depth; }
    private sealed class Rocket { public double X, Y, VY, TargetY; public SKColor Color; }
    private sealed class Spark
    {
        public double X, Y, VX, VY, Life, MaxLife;
        public double Width = 1;
        public double Gravity = 1;
        public SKColor Color;
    }
    private sealed class PendingBurst { public double X, Y, Delay; public SKColor Color; }
    private sealed class AmbientStar { public double X, Y, R, Phase; }
    private struct ProjectedScreen { public float X, Y; }

    public void Reset()
    {
        _template = string.Empty;
        _mediaSignature = string.Empty;
        _stateSignature = string.Empty;
    }

    /// <summary>테스트에서 같은 난수 배치를 재현하기 위한 훅. 배포 경로에서는 호출하지 않는다.</summary>
    internal void Seed(int seed) => _random = new Random(seed);

    /// <summary>시간 기반 시뮬레이션이 프레임 수와 무관한지 확인하기 위한 별 좌표 스냅숏.</summary>
    internal double[] StarSnapshot()
    {
        var snapshot = new double[_stars.Count * 3];
        for (var i = 0; i < _stars.Count; i++)
        {
            var star = _stars[i];
            snapshot[i * 3] = star.X;
            snapshot[i * 3 + 1] = star.Y;
            snapshot[i * 3 + 2] = star.Z;
        }
        return snapshot;
    }

    public void Render(SKCanvas canvas, int width, int height, SaverOptions options, long nowMs)
    {
        var signature = string.Join("|", options.MediaFiles ?? []) + "|" + (options.WatermarkImage ?? string.Empty);
        var state = StateSignature(options);
        var effectsNow = options.Bloom > 0.001 || options.Vignette > 0.001 || options.Grain > 0.001;
        var effectsToggled = effectsNow != _effectsActive;
        var (fitWidth, fitHeight) = effectsNow
            ? FrameEffects.FitScene(width, height)
            : (width, height);
        // 느린 장비에서는 후처리 비용을 줄이기 위해 장면 자체를 낮은 해상도로 그린 뒤 한 번만 확대한다.
        var renderScale = effectsNow ? _effects.RenderScale : 1.0;
        var sceneWidth = Math.Max(1, (int)Math.Round(fitWidth * renderScale));
        var sceneHeight = Math.Max(1, (int)Math.Round(fitHeight * renderScale));

        var contentReset = _template != options.Template || _mediaSignature != signature || _stateSignature != state;
        var reset = contentReset || _width != sceneWidth || _height != sceneHeight;
        // 1080p를 기준으로 절대 픽셀 크기만 확대·축소한다. 정규화 좌표는 건드리지 않는다.
        _scale = Math.Clamp(Math.Min(sceneWidth / 1920.0, sceneHeight / 1080.0), 0.25, 3.0);
        if (reset) ResetState(sceneWidth, sceneHeight, options, signature, nowMs);

        // 모든 템플릿이 같은 시간 기반 속도를 쓰도록 프레임 간격을 60fps 기준으로 정규화한다.
        var elapsed = (nowMs - _lastNow) / 1000.0;
        _dt = elapsed <= 0 ? 1.0 / 60.0 : Math.Clamp(elapsed, 0, 0.1);
        _frameScale = Math.Clamp(_dt * 60.0, 0, 3.0);

        var target = canvas;
        if (effectsNow)
        {
            _effects.EnsureScene(sceneWidth, sceneHeight,
                ParseColor(options.BackgroundColor, SKColors.Black),
                contentReset || effectsToggled);
            target = _effects.Canvas!;
        }
        _effectsActive = effectsNow;

        switch (options.Template)
        {
            case Templates.Starfield: DrawStarfield(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.Bubbles: DrawBubbles(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.Matrix: DrawMatrix(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.Particles: DrawParticles(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.Slideshow: DrawSlideshow(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.Video: DrawVideoTemplate(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.ClockText: DrawClockText(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.Aurora: DrawAurora(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.Snow: DrawSnow(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.Fireworks: DrawFireworks(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.AiArt: DrawAiArt(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.ThreeDShape: DrawThreeDShape(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.ThreeDGalaxy: DrawThreeDGalaxy(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.ThreeDParticles: DrawThreeDParticles(target, sceneWidth, sceneHeight, options, nowMs); break;
            case Templates.Planet: DrawPlanet(target, sceneWidth, sceneHeight, options, nowMs); break;
            default: target.Clear(ParseColor(options.BackgroundColor, SKColors.Black)); break;
        }

        DrawWatermark(target, sceneWidth, sceneHeight, options);

        if (effectsNow) _effects.Compose(canvas, width, height, options, nowMs, _dt);
        _lastNow = nowMs;
    }

    /// <summary>현재 옵션으로 지정된 크기의 비트맵에 프레임을 렌더링하여 반환한다. 미리보기 녹화 등에 사용한다.</summary>
    public SKBitmap RenderToBitmap(int width, int height, SaverOptions o, long nowMs)
    {
        var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        Render(canvas, width, height, o, nowMs);
        canvas.Flush();
        return bitmap;
    }

    /// <summary>창이 닫힐 때 캐시된 SkiaSharp 리소스를 즉시 해제한다. 해제 후에도 Reset하면 다시 사용할 수 있다.</summary>
    public void Dispose()
    {
        _planetBandBuilder.Dispose();
        _auroraLayer?.Dispose();
        _auroraLayer = null;
        _background?.Dispose();
        _background = null;
        _slideBlurCache?.Dispose();
        _slideBlurCache = null;
        _slideBlurOwner = -1;
        _bubbleSpriteA?.Dispose();
        _bubbleSpriteB?.Dispose();
        _bubbleSpriteA = _bubbleSpriteB = null;
        foreach (var sprite in _threeDGlowSprites) sprite.Dispose();
        _threeDGlowSprites.Clear();
        foreach (var image in _images) image.Dispose();
        _images.Clear();
        _watermarkBitmap?.Dispose();
        _watermarkBitmap = null;
        _gifActive.Dispose();
        _gifStandby.Dispose();
        _slideGif.Dispose();
        _slideNextGif.Dispose();
        _effects.Dispose();
        foreach (var typeface in _fonts.Values) typeface?.Dispose();
        _fonts.Clear();
        foreach (var typeface in _fallbackFonts.Values) typeface?.Dispose();
        _fallbackFonts.Clear();
        _template = string.Empty;
        _mediaSignature = string.Empty;
        _stateSignature = string.Empty;
    }

    private static string StateSignature(SaverOptions o) => string.Join("|",
        o.Template, o.Count, o.Size, o.SnowMinSize, o.SnowMaxSize, o.ParticleMode,
        o.BubbleLife, o.BubblePop, o.BubbleDepth, o.Shuffle, o.KenBurns, o.Transition,
        o.ClockDesign, o.BackgroundColor, o.Palette, o.Nebula, o.SnowGradient, o.AuroraStars,
        o.ThreeDModel, o.ThreeDMode, o.ThreeDModelCount, o.ThreeDCameraDistance,
        o.ThreeDTilt, o.ThreeDGlow, o.ThreeDOrbit, o.ThreeDArms, o.ThreeDParticleMode,
        o.ThreeDDust, o.PrimaryColor, o.SecondaryColor,
        o.PlanetSize, o.PlanetRings, o.PlanetRingCount, o.PlanetRingTilt, o.PlanetMoons,
        o.PlanetGlow, o.PlanetClouds, o.PlanetBands, o.PlanetRotation,
        o.DigitalBlink, o.DigitalShadow, o.AnalogNumerals, o.AnalogTicks, o.AnalogSecondHand,
        o.FlipCorner, o.FlipSplitLine, o.FlipShadow, o.MinimalLineWeight, o.MinimalDots,
        o.RingThickness, o.RingTicks, o.RingGlow, o.BinaryDotScale, o.BinaryLabels, o.BinaryDigits,
        o.WordUnderline, o.WordSecondsDot, o.NeonGlow, o.NeonFlicker, o.NeonFrame,
        o.ClockMode, o.ClockSpanMinutes, o.ClockExtraZones);

    private void ResetState(int width, int height, SaverOptions o, string signature, long nowMs)
    {
        _template = o.Template;
        _mediaSignature = signature;
        _stateSignature = StateSignature(o);
        _width = width;
        _height = height;
        _lastNow = nowMs;
        _clockStartedAt = nowMs;
        _launchTimer = 0;
        _finaleTimer = 0;
        _meteorTimer = 0;
        _snowAccum = 0;
        _driftX = 0;
        _driftY = 0;

        var count = Math.Clamp(o.Count, 0, MaxParticleCount);
        _stars.Clear();
        for (var i = 0; i < count; i++)
            _stars.Add(new Star { X = Next(-1, 1), Y = Next(-1, 1), Z = Next(0.05, 1) });

        _bubbles.Clear();
        for (var i = 0; i < count; i++)
            _bubbles.Add(NewBubble(o, true));

        _columns.Clear();
        var cell = Math.Max(8, (int)Math.Round(o.Size * 2 * _scale));
        for (var i = 0; i < Math.Max(1, width / cell); i++)
            _columns.Add(new MatrixColumn { Index = i, Y = Next(-20, 4), Speed = Next(0.15, 0.6) });

        _particles.Clear();
        for (var i = 0; i < count; i++)
            _particles.Add(NewParticle(o, true));

        _snow.Clear();
        var minSize = Math.Clamp(o.SnowMinSize, 1, 30);
        var maxSize = Math.Max(minSize, Math.Clamp(o.SnowMaxSize, 2, 40));
        for (var i = 0; i < count; i++)
        {
            var depth = _random.Next(1, 4);
            _snow.Add(new Snowflake
            {
                X = Next(0, 1), Y = Next(-0.1, 1.1),
                R = Next(minSize, maxSize) * (0.6 + depth * 0.2),
                Speed = Next(0.0008, 0.0022) * Math.Max(0.1, o.Speed) * depth / 2.0,
                Phase = Next(0, Math.PI * 2),
                Depth = depth
            });
        }

        _rockets.Clear();
        _sparks.Clear();
        _ambientStars.Clear();
        _ripples.Clear();
        _meteors.Clear();
        _pendingBursts.Clear();
        if (o.Template == Templates.Aurora && o.AuroraStars)
        {
            for (var i = 0; i < Math.Max(60, count * 3); i++)
                _ambientStars.Add(new AmbientStar
                {
                    X = Next(0, 1), Y = Next(0, 1), R = Next(0.6, 2.0), Phase = Next(0, Math.PI * 2)
                });
        }

        // 3D 메시와 점 구름은 여기서 한 번만 만들고, 매 프레임에는 변환만 한다.
        _threeDModels.Clear();
        _threeDPoints.Clear();
        _threeDDustPoints.Clear();
        foreach (var sprite in _threeDGlowSprites) sprite.Dispose();
        _threeDGlowSprites.Clear();
        if (o.Template is Templates.ThreeDShape or Templates.ThreeDGalaxy or Templates.ThreeDParticles)
        {
            var primary = ParseColor(o.PrimaryColor, SKColors.White);
            var secondary = ParseColor(o.SecondaryColor, SKColors.Cyan);
            if (o.Template == Templates.ThreeDShape)
            {
                string[] kinds = ["torus", "knot", "sphere", "cube", "icosa"];
                _threeDKind = string.Equals(o.ThreeDModel, "random", StringComparison.OrdinalIgnoreCase)
                    ? kinds[_random.Next(kinds.Length)] : Geometry3D.NormalizeKind(o.ThreeDModel);
                _threeDModels.Add(Geometry3D.CreateModel(_threeDKind,
                    Math.Clamp(o.ThreeDModelCount, 1, 12)));
            }
            else if (o.Template == Templates.ThreeDGalaxy)
            {
                _threeDPoints.AddRange(Geometry3D.CreateGalaxy(count, o.ThreeDArms, _random));
                var dust = Math.Clamp((int)(count * 0.6 * Math.Clamp(o.ThreeDDust, 0, 1)), 0, 500);
                if (dust > 0)
                {
                    var dustArms = Math.Clamp(o.ThreeDArms + 2, 2, 8);
                    _threeDDustPoints.AddRange(Geometry3D.CreateGalaxy(dust, dustArms, _random));
                }
            }
            else
            {
                var mode = o.ThreeDParticleMode switch
                {
                    "vortex" or "fountain" => o.ThreeDParticleMode,
                    _ => "orbit"
                };
                _threeDPoints.AddRange(Geometry3D.CreateParticles(count, mode, _random));
            }

            if (o.Template == Templates.ThreeDGalaxy)
            {
                var palette = ParsePalette(o.Palette, [primary, secondary]);
                foreach (var color in palette) _threeDGlowSprites.Add(BuildGlowSprite(color));
            }
            else
            {
                _threeDGlowSprites.Add(BuildGlowSprite(primary));
                _threeDGlowSprites.Add(BuildGlowSprite(secondary));
            }
        }

        _background?.Dispose();
        _background = o.Template switch
        {
            Templates.Starfield when o.Nebula => BuildNebula(width, height, o),
            Templates.Snow when o.SnowGradient => BuildSnowGradient(width, height, o),
            Templates.Aurora => BuildAuroraBackground(width, height, o),
            _ => null
        };

        _bubbleSpriteA?.Dispose();
        _bubbleSpriteB?.Dispose();
        _bubbleSpriteA = _bubbleSpriteB = null;
        if (o.Template == Templates.Bubbles)
        {
            _bubbleSpriteA = BuildBubbleSprite(ParseColor(o.PrimaryColor, SKColors.White), o.BubbleHighlight);
            _bubbleSpriteB = BuildBubbleSprite(ParseColor(o.SecondaryColor, SKColors.Cyan), o.BubbleHighlight);
        }

        foreach (var image in _images) image.Dispose();
        _images.Clear();
        _watermarkBitmap?.Dispose();
        _watermarkBitmap = null;
        _gifActive.Dispose();
        _gifStandby.Dispose();
        _slideGif.Dispose();
        _slideNextGif.Dispose();
        _slideBlurCache?.Dispose();
        _slideBlurCache = null;
        _slideBlurOwner = -1;
        _slideGifOwner = -1;
        _slideNextGifOwner = -1;
        _gifPaths.Clear();
        _slides.Clear();
        _gifIndex = -1;
        _gifNextIndex = -1;
        _slideIndex = 0;
        _slideStart = nowMs;

        foreach (var asset in o.MediaFiles)
        {
            var path = ProjectStore.ResolveMedia(asset);
            if (path is null) continue;
            try
            {
                if (Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase))
                {
                    _gifPaths.Add(path);
                    _slides.Add(new SlideItem { GifPath = path });
                }
                else
                {
                    var bitmap = SKBitmap.Decode(path);
                    if (bitmap is not null)
                    {
                        _images.Add(bitmap);
                        _slides.Add(new SlideItem { ImageIndex = _images.Count - 1 });
                    }
                }
            }
            catch
            {
                // 손상된 미디어는 무시하고 나머지로 계속 진행한다.
            }
        }

        if (!string.IsNullOrWhiteSpace(o.WatermarkImage))
        {
            var watermarkPath = ProjectStore.ResolveMedia(o.WatermarkImage);
            if (watermarkPath is not null)
            {
                try { _watermarkBitmap = SKBitmap.Decode(watermarkPath); }
                catch { _watermarkBitmap = null; }
            }
        }

        if (o.Shuffle) ShuffleList(_gifPaths);
        if (o.Template == Templates.Video) LoadVideoGif(0, nowMs);
        if (o.Shuffle) ShuffleList(_slides);
        if (o.Template == Templates.Slideshow) LoadSlideGif(0, nowMs);
        if (o.Template == Templates.Slideshow) LoadSlideNextGif(1, nowMs);
    }

    /// <summary>영상 템플릿에서 현재 GIF를 준비하고 다음 GIF 하나만 미리 읽는다.</summary>
    private void LoadVideoGif(int index, long nowMs)
    {
        if (_gifPaths.Count == 0)
        {
            _gifIndex = -1;
            _gifNextIndex = -1;
            return;
        }
        index = ((index % _gifPaths.Count) + _gifPaths.Count) % _gifPaths.Count;
        _gifIndex = index;
        _gifActive.Load(_gifPaths[index], nowMs);
        _gifStandby.Dispose();
        _gifNextIndex = _gifPaths.Count > 1 ? (index + 1) % _gifPaths.Count : -1;
        if (_gifNextIndex >= 0) _gifStandby.Load(_gifPaths[_gifNextIndex], nowMs);
    }

    private void AdvanceVideoGif(long nowMs)
    {
        if (_gifNextIndex < 0) return;
        (_gifActive, _gifStandby) = (_gifStandby, _gifActive);
        _gifIndex = _gifNextIndex;
        _gifActive.Restart(nowMs);
        _gifStandby.Dispose();
        _gifNextIndex = _gifPaths.Count > 1 ? (_gifIndex + 1) % _gifPaths.Count : -1;
        if (_gifNextIndex >= 0) _gifStandby.Load(_gifPaths[_gifNextIndex], nowMs);
    }

    private void LoadSlideGif(int slideIndex, long nowMs)
    {
        if (slideIndex < 0 || slideIndex >= _slides.Count || !_slides[slideIndex].IsGif)
        {
            if (_slideGifOwner >= 0)
            {
                _slideGif.Dispose();
                _slideGifOwner = -1;
            }
            return;
        }
        if (_slideGifOwner == slideIndex) return;
        _slideGif.Load(_slides[slideIndex].GifPath!, nowMs);
        _slideGifOwner = slideIndex;
    }

    private void LoadSlideNextGif(int slideIndex, long nowMs)
    {
        if (slideIndex < 0 || slideIndex >= _slides.Count || !_slides[slideIndex].IsGif)
        {
            if (_slideNextGifOwner >= 0)
            {
                _slideNextGif.Dispose();
                _slideNextGifOwner = -1;
            }
            return;
        }
        if (_slideNextGifOwner == slideIndex) return;
        _slideNextGif.Load(_slides[slideIndex].GifPath!, nowMs);
        _slideNextGifOwner = slideIndex;
    }

    private void ShuffleList<T>(IList<T> items)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private Bubble NewBubble(SaverOptions o, bool anywhere)
    {
        var radius = Math.Max(2, Next(o.Size, o.Size * 4) * _scale);
        var life = Math.Max(2, o.BubbleLife) * Next(0.7, 1.3) / Math.Max(0.1, o.Speed);
        var depth = _random.Next(1, Math.Clamp(o.BubbleDepth, 1, 3) + 1);
        return new Bubble
        {
            X = Next(0, 1),
            Y = anywhere ? Next(0, 1) : 1.1,
            R = radius,
            Speed = Next(0.00015, 0.0006) * Math.Max(0.1, o.Speed) * (0.7 + depth * 0.3),
            Phase = Next(0, Math.PI * 2),
            Life = anywhere ? Next(0, life) : life,
            MaxLife = life,
            Depth = depth,
            UseSecondary = _random.Next(2) == 0
        };
    }

    private Particle NewParticle(SaverOptions o, bool anywhere)
    {
        var angle = Next(0, Math.PI * 2);
        var speed = Next(0.4, 2.0) * Math.Max(0.1, o.Speed);
        double x, y, vx, vy;
        switch (o.ParticleMode)
        {
            case 1: // 중력
                x = Next(0, _width);
                y = anywhere ? Next(0, _height) : -10;
                vx = Math.Cos(angle) * speed;
                vy = Math.Sin(angle) * speed;
                break;
            case 3: // 궤도
                var orbit = Math.Min(_width, _height) * Next(0.18, 0.38);
                x = _width / 2.0 + Math.Cos(angle) * orbit;
                y = _height / 2.0 + Math.Sin(angle) * orbit;
                vx = -Math.Sin(angle) * speed * 2;
                vy = Math.Cos(angle) * speed * 2;
                break;
            case 4: // 나비
                x = Next(0, _width);
                y = Next(0, _height);
                vx = vy = 0;
                break;
            default: // 방사
                x = _width / 2.0;
                y = _height / 2.0;
                vx = Math.Cos(angle) * speed;
                vy = Math.Sin(angle) * speed;
                break;
        }

        var life = Next(40, 140);
        var primary = ParseColor(o.PrimaryColor, SKColors.White);
        var secondary = ParseColor(o.SecondaryColor, SKColors.Cyan);
        var usePrimary = _random.Next(2) == 0;
        return new Particle
        {
            X = x, Y = y, OldX = x, OldY = y, VX = vx, VY = vy,
            Life = life, MaxLife = life,
            Phase = Next(0, Math.PI * 2), BaseX = x, BaseY = y,
            AmpX = Next(40, 140), AmpY = Next(20, 70),
            StartColor = usePrimary ? primary : secondary,
            EndColor = usePrimary ? secondary : primary
        };
    }

    private void DrawStarfield(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        var drift = Math.Clamp(o.NebulaDrift, 0, 1);
        if (drift > 0)
        {
            _driftX = (_driftX + 0.0007 * drift * _frameScale) % 1.0;
            _driftY = (_driftY + 0.0003 * drift * _frameScale) % 1.0;
        }
        Fade(canvas, w, h, o);
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        var primary = ParseColor(o.PrimaryColor, SKColors.White);
        var secondary = ParseColor(o.SecondaryColor, SKColors.Cyan);
        var speed = Math.Max(0.1, o.Speed);
        var seconds = nowMs / 1000.0;

        foreach (var star in _stars)
        {
            var step = 0.02 * speed * _frameScale;
            var previousZ = Math.Min(1.0, star.Z + step);
            var cx = w / 2.0 + star.X / star.Z * w * 0.45 * o.Spread;
            var cy = h / 2.0 + star.Y / star.Z * h * 0.45 * o.Spread;
            var px = w / 2.0 + star.X / previousZ * w * 0.45 * o.Spread;
            var py = h / 2.0 + star.Y / previousZ * h * 0.45 * o.Spread;

            var twinkle = 1 - o.Twinkle * 0.5 * (1 + Math.Sin(seconds * 3 + star.X * 12));
            paint.Color = WithAlpha(star.Z > 0.7 ? primary : secondary, (byte)Math.Clamp(255 * twinkle, 0, 255));
            paint.StrokeWidth = (float)Math.Clamp((1 - star.Z) * o.Size * _scale, 0.6, 14 * _scale);
            canvas.DrawLine((float)px, (float)py, (float)cx, (float)cy, paint);

            star.Z -= 0.0015 * speed * _frameScale;
            if (star.Z <= 0.02 || cx < -50 || cx > w + 50 || cy < -50 || cy > h + 50)
            {
                star.X = Next(-1, 1);
                star.Y = Next(-1, 1);
                star.Z = 1;
            }
        }

        DrawShootingStars(canvas, w, h, o);
    }

    private void DrawShootingStars(SKCanvas canvas, int w, int h, SaverOptions o)
    {
        if (o.ShootingStars)
        {
            _meteorTimer += _dt;
            if (_meteorTimer > Next(0.7, 2.4))
            {
                _meteorTimer = 0;
                var fromLeft = _random.Next(2) == 0;
                var life = Next(0.8, 1.6);
                _meteors.Add(new Meteor
                {
                    X = (fromLeft ? Next(-0.1, 0.55) : Next(0.45, 1.1)) * w,
                    Y = Next(0.04, 0.38) * h,
                    VX = (fromLeft ? 1 : -1) * Next(620, 1180) * _scale,
                    VY = Next(160, 420) * _scale,
                    Life = life,
                    MaxLife = life
                });
            }
        }

        if (_meteors.Count == 0) return;
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        for (var i = _meteors.Count - 1; i >= 0; i--)
        {
            var meteor = _meteors[i];
            meteor.X += meteor.VX * _dt;
            meteor.Y += meteor.VY * _dt;
            meteor.Life -= _dt;
            if (meteor.Life <= 0 || meteor.Y > h + 60 || meteor.X < -160 || meteor.X > w + 160)
            {
                _meteors.RemoveAt(i);
                continue;
            }
            var ratio = Math.Clamp(meteor.Life / Math.Max(0.01, meteor.MaxLife), 0, 1);
            var tail = 0.16 * Math.Min(1.0, ratio + 0.25);
            paint.Color = WithAlpha(SKColors.White, (byte)Math.Clamp(235 * ratio, 0, 255));
            paint.StrokeWidth = Math.Max(1.2f, 2.8f * (float)ratio * (float)_scale);
            canvas.DrawLine((float)meteor.X, (float)meteor.Y,
                (float)(meteor.X - meteor.VX * tail), (float)(meteor.Y - meteor.VY * tail), paint);
        }
    }

    private void DrawBubbles(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        var speed = Math.Max(0.1, o.Speed);
        using var spritePaint = new SKPaint { IsAntialias = true };

        foreach (var bubble in _bubbles)
        {
            bubble.Y -= bubble.Speed * _frameScale;
            bubble.Phase += 0.02 * speed * _frameScale;
            bubble.Life -= _dt * speed;
            var x = bubble.X * w + Math.Sin(bubble.Phase) * 18 * o.Spread * _scale;
            var y = bubble.Y * h;
            var r = bubble.R;
            var sprite = bubble.UseSecondary ? _bubbleSpriteB : _bubbleSpriteA;
            if (sprite is not null)
            {
                spritePaint.Color = new SKColor(255, 255, 255,
                    (byte)Math.Clamp(120 + bubble.Depth * 45, 0, 255));
                canvas.DrawBitmap(sprite,
                    new SKRect((float)(x - r), (float)(y - r), (float)(x + r), (float)(y + r)),
                    Sampling, spritePaint);
            }

            if (bubble.Life <= 0 || bubble.Y < -0.1)
            {
                if (o.BubblePop && bubble.Y > 0)
                    _ripples.Add(new Ripple { X = x, Y = y, R = r, Alpha = 210 });
                var replacement = NewBubble(o, false);
                bubble.X = replacement.X; bubble.Y = replacement.Y; bubble.R = replacement.R;
                bubble.Speed = replacement.Speed; bubble.Phase = replacement.Phase;
                bubble.Life = replacement.Life; bubble.MaxLife = replacement.MaxLife;
                bubble.Depth = replacement.Depth;
                bubble.UseSecondary = replacement.UseSecondary;
            }
        }

        if (_ripples.Count > 0)
        {
            using var ripplePaint = new SKPaint
            {
                IsAntialias = true, Style = SKPaintStyle.Stroke,
                Color = ParseColor(o.PrimaryColor, SKColors.White)
            };
            for (var i = _ripples.Count - 1; i >= 0; i--)
            {
                var ripple = _ripples[i];
                ripple.R += 90 * _scale * _dt;
                ripple.Alpha -= 260 * _dt;
                if (ripple.Alpha <= 0)
                {
                    _ripples.RemoveAt(i);
                    continue;
                }
                ripplePaint.Color = WithAlpha(ParseColor(o.PrimaryColor, SKColors.White), (byte)ripple.Alpha);
                ripplePaint.StrokeWidth = Math.Max(1, 3f * (float)(ripple.Alpha / 210) * (float)_scale);
                canvas.DrawCircle((float)ripple.X, (float)ripple.Y, (float)ripple.R, ripplePaint);
            }
        }
    }

    private void DrawMatrix(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        var cell = Math.Max(8, (int)Math.Round(o.Size * 2 * _scale));
        var rows = h / cell + 3;
        var chars = string.IsNullOrEmpty(o.MatrixCharacters) ? "01" : o.MatrixCharacters;
        if (!string.Equals(_matrixGlyphSource, chars, StringComparison.Ordinal))
        {
            _matrixGlyphSource = chars;
            _matrixGlyphs = new string[chars.Length];
            for (var i = 0; i < chars.Length; i++) _matrixGlyphs[i] = chars.Substring(i, 1);
        }
        var glyphs = _matrixGlyphs;
        var tail = Math.Max(3, Math.Min(rows, (int)(12 * o.Spread)));
        var textBackground = ParseColor(o.BackgroundColor, SKColors.Black);
        var primary = EnsureTextContrast(ParseColor(o.PrimaryColor, SKColors.White), textBackground);
        var secondary = EnsureTextContrast(ParseColor(o.SecondaryColor, SKColors.Green), textBackground);
        using var paint = new SKPaint { IsAntialias = true };
        using var blur = o.MatrixGlow > 0.01
            ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (2 + 6 * (float)o.MatrixGlow) * (float)_scale) : null;
        using var glowPaint = new SKPaint { IsAntialias = true, Color = primary, MaskFilter = blur };
        using var font = new SKFont
        {
            Size = Math.Max(8, o.Size * 1.5f * (float)_scale),
            Typeface = TypefaceFor(o.FontFamilyName, chars + "가나다")
        };
        var tick = nowMs / 90;
        var glitchTick = nowMs / 120;
        var mutationTick = (long)(nowMs / 1000.0 * (4 + o.MatrixMutation * 30));

        foreach (var column in _columns)
        {
            var head = (int)column.Y;
            var glitch = o.MatrixGlitch > 0 &&
                (glitchTick * 37 + column.Index * 91) % 997 < (long)(o.MatrixGlitch * 60);
            var x = (float)(column.Index * cell +
                (glitch ? Math.Sin(glitchTick * 0.7 + column.Index) * cell * 0.8 : 0));

            for (var k = 0; k < tail; k++)
            {
                var row = head - k;
                if (row < 0 || row > rows) continue;
                var index = (int)(column.Index * 17 + row * 7 + k * 3 + tick +
                    (glitch ? glitchTick : 0) + mutationTick * o.MatrixMutation) % chars.Length;
                var text = glyphs[index];
                if (k == 0 && blur is not null)
                {
                    DrawTextWithFallback(canvas, text, x, row * cell, SKTextAlign.Left, font, glowPaint);
                    paint.Color = primary;
                }
                else
                {
                    paint.Color = WithAlpha(secondary,
                        (byte)Math.Clamp(255 * (1 - k / (double)tail), 0, 255));
                }
                DrawTextWithFallback(canvas, text, x, row * cell, SKTextAlign.Left, font, paint);
            }
            column.Y += column.Speed * Math.Max(0.1, o.Speed) * _frameScale;
            if (column.Y - tail > rows)
            {
                column.Y = Next(-12, -1);
                column.Speed = Next(0.15, 0.6);
            }
        }
    }

    private void DrawParticles(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        using var glowPaint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        var speed = Math.Max(0.1, o.Speed);
        var trailScale = 1 + o.ParticleTrail * 4;
        var glowAmount = Math.Clamp(o.ParticleGlow, 0, 1);
        var wind = Math.Clamp(o.ParticleWind, -2, 2);
        var step = _frameScale;

        foreach (var p in _particles)
        {
            p.OldX = p.X; p.OldY = p.Y;
            if (o.ParticleMode == 4) // 나비: 리사주 곡선 + 아래로 이동
            {
                p.Phase += 0.03 * speed * step;
                p.X = p.BaseX + Math.Sin(p.Phase) * p.AmpX;
                p.Y = p.BaseY + Math.Sin(p.Phase * 2) * p.AmpY;
                p.BaseY += 0.05 * speed * step;
                if (p.BaseY > h + p.AmpY) p.BaseY = -p.AmpY;
            }
            else
            {
                if (o.ParticleMode == 1)
                {
                    p.VY += 0.012 * speed * step;
                }
                else if (o.ParticleMode == 2)
                {
                    var dx = p.X - w / 2.0;
                    var dy = p.Y - h / 2.0;
                    p.VX += -dy * 0.0009 * speed * step;
                    p.VY += dx * 0.0009 * speed * step;
                }
                else if (o.ParticleMode == 3) // 궤도: 접선 + 반경 복원력
                {
                    var dx = p.X - w / 2.0;
                    var dy = p.Y - h / 2.0;
                    var dist = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
                    var force = (Math.Min(w, h) * 0.28 - dist) * 0.0006 * speed * step;
                    p.VX += -dy * 0.0004 * speed * step + dx / dist * force;
                    p.VY += dx * 0.0004 * speed * step + dy / dist * force;
                    var velocity = Math.Sqrt(p.VX * p.VX + p.VY * p.VY);
                    if (velocity > 6)
                    {
                        p.VX = p.VX / velocity * 6;
                        p.VY = p.VY / velocity * 6;
                    }
                }
                else
                {
                    var drag = Math.Pow(0.999, step);
                    p.VX *= drag;
                    p.VY *= drag;
                }

                p.VX += wind * 0.025 * step;
                p.X += p.VX * speed * step;
                p.Y += p.VY * speed * step;
            }
            p.Life -= speed * step;

            var ratio = Math.Clamp(p.Life / Math.Max(1, p.MaxLife), 0, 1);
            var color = Lerp(p.EndColor, p.StartColor, ratio);
            paint.Color = WithAlpha(color, (byte)Math.Clamp(255 * ratio, 0, 255));
            paint.StrokeWidth = (float)Math.Clamp(o.Size * (0.4 + 0.6 * ratio) * _scale, 0.6, 12 * _scale);
            var tailX = p.X - (p.X - p.OldX) * trailScale;
            var tailY = p.Y - (p.Y - p.OldY) * trailScale;
            if (glowAmount > 0.01)
            {
                glowPaint.Color = WithAlpha(color, (byte)Math.Clamp(120 * ratio * glowAmount, 0, 255));
                glowPaint.StrokeWidth = paint.StrokeWidth * (2.4f + 2.2f * (float)glowAmount);
                canvas.DrawLine((float)tailX, (float)tailY, (float)p.X, (float)p.Y, glowPaint);
            }
            canvas.DrawLine((float)tailX, (float)tailY, (float)p.X, (float)p.Y, paint);

            if (p.Life <= 0 || (o.ParticleMode != 4 &&
                (p.X < -40 || p.X > w + 40 || p.Y < -40 || p.Y > h + 40)))
            {
                var replacement = NewParticle(o, false);
                p.X = replacement.X; p.Y = replacement.Y; p.OldX = p.X; p.OldY = p.Y;
                p.VX = replacement.VX; p.VY = replacement.VY;
                p.Life = replacement.Life; p.MaxLife = replacement.MaxLife;
                p.Phase = replacement.Phase; p.BaseX = replacement.BaseX; p.BaseY = replacement.BaseY;
                p.AmpX = replacement.AmpX; p.AmpY = replacement.AmpY;
                p.StartColor = replacement.StartColor; p.EndColor = replacement.EndColor;
            }
        }
    }

    private void DrawSlideshow(SKCanvas canvas, int w, int h, SaverOptions o, long now)
    {
        canvas.Clear(ParseColor(o.BackgroundColor, SKColors.Black));
        if (_slides.Count == 0)
        {
            DrawCenteredMessage(canvas, w, h, "이미지를 추가해 주세요", o);
            return;
        }

        var cycle = Math.Max(500.0, o.SlideDuration * 1000);
        var transition = Math.Clamp(o.TransitionDuration * 1000, 0, cycle * 0.8);
        if (now - _slideStart >= cycle)
        {
            var advanced = false;
            if (_slideIndex + 1 < _slides.Count)
            {
                _slideIndex++;
                advanced = true;
            }
            else if (o.Loop)
            {
                _slideIndex = 0;
                if (o.Shuffle)
                {
                    ShuffleList(_slides);
                    _slideGif.Dispose();
                    _slideGifOwner = -1;
                    _slideNextGif.Dispose();
                    _slideNextGifOwner = -1;
                }
                advanced = true;
            }
            if (advanced)
            {
                _slideStart = now;
                RefreshSlidePlayers(o, now);
            }
            else
            {
                // 마지막 장에서 멈춘 경우 같은 장면을 유지한다.
                _slideStart = now - (long)cycle;
            }
        }

        var elapsed = now - _slideStart;
        var progress = (float)Math.Clamp(elapsed / cycle, 0, 1);
        var current = _slides[_slideIndex];
        var currentBitmap = ResolveSlideBitmap(current, now, false, o);
        if (currentBitmap is not null)
        {
            if (o.BlurBackground) DrawBlurBackground(canvas, currentBitmap, w, h, _slideIndex);
            using var paint = new SKPaint { IsAntialias = true };
            canvas.DrawBitmap(currentBitmap, SlideRect(currentBitmap, w, h, o, progress, _slideIndex), Sampling, paint);
        }

        if (transition <= 0 || elapsed < cycle - transition ||
            string.Equals(o.Transition, "none", StringComparison.OrdinalIgnoreCase)) return;

        var nextIndex = NextSlideIndex(o);
        if (nextIndex < 0) return;
        LoadSlideNextGif(nextIndex, now);
        var nextItem = _slides[nextIndex];
        var nextBitmap = ResolveSlideBitmap(nextItem, now, true, o);
        if (nextBitmap is null) return;

        var t = (float)Math.Clamp((elapsed - (cycle - transition)) / transition, 0, 1);
        var kind = (o.Transition ?? string.Empty).ToLowerInvariant();
        if (kind == "slide")
        {
            var rect = FitRect(nextBitmap.Width, nextBitmap.Height, w, h, o.FitMode);
            var offset = (float)((w - rect.Width) / 2) * (1 - t);
            canvas.DrawBitmap(nextBitmap,
                new SKRect(rect.Left + offset, rect.Top, rect.Right + offset, rect.Bottom), Sampling, null!);
        }
        else if (kind == "blur")
        {
            using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)(14 * (1 - t) * _scale + 0.01));
            using var paint = new SKPaint
            {
                IsAntialias = true, MaskFilter = blur,
                Color = new SKColor(255, 255, 255, (byte)(255 * t))
            };
            canvas.DrawBitmap(nextBitmap, FitRect(nextBitmap.Width, nextBitmap.Height, w, h, o.FitMode), Sampling, paint);
        }
        else
        {
            using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, (byte)(255 * t)) };
            var rect = kind == "fadezoom"
                ? ZoomRect(nextBitmap, w, h, o.FitMode, 1.15f - 0.15f * t)
                : FitRect(nextBitmap.Width, nextBitmap.Height, w, h, o.FitMode);
            canvas.DrawBitmap(nextBitmap, rect, Sampling, paint);
        }
    }

    private int NextSlideIndex(SaverOptions o)
    {
        if (_slides.Count < 2) return -1;
        var next = _slideIndex + 1;
        if (next < _slides.Count) return next;
        return o.Loop ? 0 : -1;
    }

    /// <summary>다음 슬라이드로 넘어갈 때 미리 읽어 둔 GIF 플레이어를 재사용한다.</summary>
    private void RefreshSlidePlayers(SaverOptions o, long now)
    {
        if (_slideNextGifOwner == _slideIndex)
        {
            (_slideGif, _slideNextGif) = (_slideNextGif, _slideGif);
            (_slideGifOwner, _slideNextGifOwner) = (_slideNextGifOwner, _slideGifOwner);
            _slideGif.Restart(now);
            _slideNextGif.Dispose();
            _slideNextGifOwner = -1;
        }
        LoadSlideGif(_slideIndex, now);
        var next = NextSlideIndex(o);
        if (next >= 0) LoadSlideNextGif(next, now);
        else if (_slideNextGifOwner >= 0)
        {
            _slideNextGif.Dispose();
            _slideNextGifOwner = -1;
        }
    }

    private SKBitmap? ResolveSlideBitmap(SlideItem item, long now, bool next, SaverOptions o)
    {
        if (item.IsGif)
        {
            var player = next ? _slideNextGif : _slideGif;
            if (next && _slideNextGifOwner < 0) return null;
            if (!next && _slideGifOwner < 0) return null;
            player.Update(now, true, o.GifFps);
            return player.CurrentBitmap;
        }
        return item.ImageIndex >= 0 && item.ImageIndex < _images.Count ? _images[item.ImageIndex] : null;
    }

    private SKRect SlideRect(SKBitmap image, int w, int h, SaverOptions o, float progress, int index)
    {
        var rect = FitRect(image.Width, image.Height, w, h, o.FitMode);
        if (!o.KenBurns) return rect;
        var style = (o.KenBurnsStyle ?? "in").ToLowerInvariant();
        float scale;
        float panX = 0, panY = 0;
        switch (style)
        {
            case "out":
                scale = 1.12f - 0.12f * progress;
                break;
            case "pan":
                scale = 1.06f;
                var direction = index % 2 == 0 ? 1 : -1;
                panX = (progress - 0.5f) * rect.Width * 0.08f * direction;
                panY = (float)Math.Sin(progress * Math.PI) * rect.Height * 0.03f * direction;
                break;
            default:
                scale = 1 + 0.12f * progress;
                break;
        }
        var cx = rect.MidX + panX;
        var cy = rect.MidY + panY;
        return new SKRect(cx - rect.Width * scale / 2, cy - rect.Height * scale / 2,
            cx + rect.Width * scale / 2, cy + rect.Height * scale / 2);
    }

    private void DrawBlurBackground(SKCanvas canvas, SKBitmap source, int w, int h, int owner)
    {
        if (_slideBlurCache is null || _slideBlurOwner != owner)
        {
            _slideBlurCache?.Dispose();
            _slideBlurCache = null;
            _slideBlurOwner = owner;
            var bw = Math.Max(8, w / 6);
            var bh = Math.Max(8, h / 6);
            _slideBlurCache = new SKBitmap(bw, bh, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var cacheCanvas = new SKCanvas(_slideBlurCache);
            using var blur = SKImageFilter.CreateBlur(2.5f * (float)_scale, 2.5f * (float)_scale);
            using var paint = new SKPaint { IsAntialias = true, ImageFilter = blur };
            cacheCanvas.DrawBitmap(source,
                FitRect(source.Width, source.Height, bw, bh, "cover"), Sampling, paint);
        }
        using var stretch = new SKPaint { IsAntialias = true };
        canvas.DrawBitmap(_slideBlurCache, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear), stretch);
    }

    private static SKRect ZoomRect(SKBitmap image, int w, int h, string fit, float scale)
    {
        var rect = FitRect(image.Width, image.Height, w, h, fit);
        return new SKRect(rect.MidX - rect.Width * scale / 2, rect.MidY - rect.Height * scale / 2,
            rect.MidX + rect.Width * scale / 2, rect.MidY + rect.Height * scale / 2);
    }

    private void DrawVideoTemplate(SKCanvas canvas, int w, int h, SaverOptions o, long now)
    {
        canvas.Clear(ParseColor(o.BackgroundColor, SKColors.Black));
        // 정적 이미지와 GIF를 함께 넣어도 한쪽이 완전히 무시되지 않게 먼저 이미지를 깔고 GIF를 겹친다.
        if (_images.Count > 0)
        {
            if (o.BlurBackground) DrawBlurBackground(canvas, _images[0], w, h, 1000);
            canvas.DrawBitmap(_images[0], FitRect(_images[0].Width, _images[0].Height, w, h, o.FitMode), Sampling, null!);
        }

        SKBitmap? gif = null;
        if (_gifActive.HasFrames)
        {
            var loopSingle = o.Loop && _gifNextIndex < 0;
            var completed = _gifActive.Update(now, loopSingle, o.GifFps);
            if (completed && o.Loop && _gifNextIndex >= 0)
            {
                AdvanceVideoGif(now);
                _gifActive.Update(now, false, o.GifFps);
            }
            gif = _gifActive.CurrentBitmap;
        }
        if (gif is not null)
        {
            if (o.BlurBackground) DrawBlurBackground(canvas, gif, w, h, 2000 + _gifIndex);
            canvas.DrawBitmap(gif, FitRect(gif.Width, gif.Height, w, h, o.FitMode), Sampling, null!);
        }

        // MP4 등은 WPF MediaElement 레이어가 그린다. 미디어가 없을 때만 안내를 표시한다.
        if (_images.Count == 0 && !_gifActive.HasFrames && o.MediaFiles.Count == 0)
            DrawCenteredMessage(canvas, w, h, "영상 또는 GIF 파일을 추가해 주세요", o);
    }

    private void DrawClockText(SKCanvas canvas, int w, int h, SaverOptions o, long now)
    {
        Fade(canvas, w, h, o);
        // 카운트다운·경과 타이머는 이 렌더 세션이 시작된 시각을 기준으로 계산한다.
        var elapsedSeconds = Math.Max(0, now - _clockStartedAt) / 1000.0;
        var spanSeconds = Math.Clamp(o.ClockSpanMinutes, 1, 720) * 60.0;
        var nowTime = o.ClockMode switch
        {
            "countdown" => DateTime.Today.AddSeconds(Math.Max(0, spanSeconds - elapsedSeconds)),
            "timer" => DateTime.Today.AddSeconds(elapsedSeconds % 86400),
            _ => DateTime.Now
        };
        var zones = ClockZones(o.ClockExtraZones, DateTimeOffset.Now);
        var design = ResolveClockDesign(o);
        var timeFormat = o.ShowSeconds
            ? (o.Use24Hour ? "HH:mm:ss" : "hh:mm:ss")
            : (o.Use24Hour ? "HH:mm" : "hh:mm");
        var prefix = o.Use24Hour ? string.Empty : nowTime.Hour < 12 ? "오전 " : "오후 ";
        var clock = o.ShowClock
            ? prefix + nowTime.ToString(timeFormat, CultureInfo.InvariantCulture)
            : string.Empty;
        var date = o.ShowDate ? FormatDate(nowTime, o.DateFormat) : string.Empty;
        var lines = (o.Text ?? string.Empty)
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        using var paint = new SKPaint { IsAntialias = true };
        using var blur = o.TextGlow > 0.01
            ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (1 + 8 * (float)o.TextGlow) * (float)_scale) : null;
        using var glowPaint = new SKPaint { IsAntialias = true, MaskFilter = blur };
        using var outlinePaint = o.TextOutline > 0.01
            ? new SKPaint
            {
                IsAntialias = true, Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1f, (float)o.TextOutline * 4 * (float)_scale),
                Color = WithAlpha(ParseColor(o.BackgroundColor, SKColors.Black), 235)
            }
            : null;
        using var font = new SKFont
        {
            Typeface = TypefaceFor(o.FontFamilyName, string.Concat(lines) + date + "가나다0123456789")
        };
        var textBackground = ParseColor(o.BackgroundColor, SKColors.Black);
        var primary = EnsureTextContrast(ParseColor(o.PrimaryColor, SKColors.White), textBackground);
        var secondary = EnsureTextContrast(ParseColor(o.SecondaryColor, SKColors.Cyan), textBackground);
        var align = ParseTextAlign(o.TextAlignment);
        var (anchorX, anchorY) = ClockAnchor(o.ClockPosition, w, h);
        var lineSpacing = (float)Math.Clamp(o.LineSpacing, 0.6, 2.0);
        var lineSize = Math.Max(12f, o.FontSize * 0.55f * (float)_scale);
        var lineGap = lineSize * 1.35f * lineSpacing;

        void DrawStyled(string text, float x, float y, SKTextAlign textAlign, SKPaint textPaint) =>
            DrawStyledText(canvas, text, x, y, textAlign, font, textPaint, outlinePaint,
                blur is null ? null : glowPaint);

        void DrawFooter(float startY)
        {
            var y = startY;
            if (!string.IsNullOrEmpty(date))
            {
                font.Size = Math.Max(10, o.FontSize * 0.32f * (float)_scale);
                paint.Color = secondary;
                DrawStyled(date, anchorX, y, align, paint);
                y += font.Size * 1.6f * lineSpacing;
            }
            foreach (var zone in zones)
            {
                font.Size = Math.Max(9, o.FontSize * 0.26f * (float)_scale);
                paint.Color = WithAlpha(secondary, 190);
                DrawStyled(zone, anchorX, y, align, paint);
                y += font.Size * 1.5f * lineSpacing;
            }
            font.Size = lineSize;
            foreach (var line in lines)
            {
                paint.Color = WithAlpha(secondary, 220);
                DrawStyled(line, anchorX, y, align, paint);
                y += lineGap;
            }
        }

        if (o.ShowClock)
        {
            switch (design)
            {
                case "analog":
                {
                    var radius = (float)Math.Max(40 * _scale, Math.Min(w, h) * 0.24);
                    DrawAnalogClock(canvas, anchorX, anchorY, radius, nowTime, o, primary, secondary);
                    font.Size = Math.Max(10, o.FontSize * 0.3f * (float)_scale);
                    DrawFooter(anchorY + radius + font.Size * 1.8f);
                    return;
                }
                case "flip":
                    DrawFooter(DrawFlipClock(canvas, anchorX, anchorY, w, h, nowTime, o, font, paint,
                        primary, secondary, outlinePaint, glowPaint));
                    return;
                case "minimal":
                    DrawFooter(DrawMinimalClock(canvas, anchorX, anchorY, w, h, nowTime, o, font, paint,
                        primary, secondary, outlinePaint, glowPaint));
                    return;
                case "rings":
                    DrawFooter(DrawRingClock(canvas, anchorX, anchorY, w, h, nowTime, o, font, paint,
                        primary, secondary, outlinePaint, glowPaint));
                    return;
                case "binary":
                    DrawFooter(DrawBinaryClock(canvas, anchorX, anchorY, w, h, nowTime, o, font, paint,
                        primary, secondary, outlinePaint, glowPaint));
                    return;
                case "word":
                    DrawFooter(DrawWordClock(canvas, anchorX, anchorY, w, h, nowTime, o, font, paint,
                        primary, secondary, outlinePaint, glowPaint));
                    return;
                case "neon":
                    DrawFooter(DrawNeonClock(canvas, anchorX, anchorY, w, h, nowTime, o, font, paint,
                        primary, secondary));
                    return;
            }
        }

        var textTop = anchorY - o.FontSize * 0.9f * (float)_scale - (lines.Length - 1) * lineGap;
        font.Size = lineSize;
        foreach (var line in lines)
        {
            paint.Color = WithAlpha(secondary, 200);
            DrawStyled(line, anchorX, (float)textTop, align, paint);
            textTop += lineGap;
        }
        if (!string.IsNullOrEmpty(clock))
        {
            font.Size = Math.Max(12, o.FontSize * (float)_scale);
            if (o.DigitalShadow)
            {
                paint.Color = WithAlpha(primary, 60);
                DrawTextWithFallback(canvas, clock, anchorX + 3 * (float)_scale, anchorY + 3 * (float)_scale, align, font, paint);
            }
            // 콜론 깜빡임: 초의 뒤 절반 동안 콜론만 흐리게 그려 자리 이동 없이 깜빡인다.
            var dimColon = o.DigitalBlink && (now / 500) % 2 == 1;
            if (!dimColon)
            {
                paint.Color = primary;
                DrawStyled(clock, anchorX, anchorY, align, paint);
            }
            else
            {
                var total = font.MeasureText(clock);
                var cursor = align switch
                {
                    SKTextAlign.Left => anchorX,
                    SKTextAlign.Right => anchorX - total,
                    _ => anchorX - total / 2f
                };
                var parts = clock.Split(':');
                for (var i = 0; i < parts.Length; i++)
                {
                    paint.Color = primary;
                    DrawStyled(parts[i], cursor, anchorY, SKTextAlign.Left, paint);
                    cursor += font.MeasureText(parts[i]);
                    if (i >= parts.Length - 1) continue;
                    paint.Color = WithAlpha(primary, 70);
                    DrawStyled(":", cursor, anchorY, SKTextAlign.Left, paint);
                    cursor += font.MeasureText(":");
                }
            }
        }
        if (!string.IsNullOrEmpty(date))
        {
            font.Size = Math.Max(10, o.FontSize * 0.32f * (float)_scale);
            paint.Color = secondary;
            DrawStyled(date, anchorX, anchorY + o.FontSize * 0.7f * (float)_scale, align, paint);
        }
        var zoneY = anchorY + o.FontSize * 0.7f * (float)_scale;
        foreach (var zone in zones)
        {
            font.Size = Math.Max(9, o.FontSize * 0.26f * (float)_scale);
            zoneY += font.Size * 1.5f * lineSpacing;
            paint.Color = WithAlpha(secondary, 190);
            DrawStyled(zone, anchorX, zoneY, align, paint);
        }
    }

    private static string ResolveClockDesign(SaverOptions o)
    {
        var design = (o.ClockDesign ?? "auto").Trim().ToLowerInvariant();
        if (design == "auto") return o.AnalogClock ? "analog" : "digital";
        return design is "digital" or "analog" or "flip" or "minimal" or "rings" or "binary" or "word" or "neon"
            ? design
            : o.AnalogClock ? "analog" : "digital";
    }

    /// <summary>추가 시간대 표시 문자열(예: UTC+9 14:23)을 만든다. 최대 4개, 중복·범위 밖 값은 무시한다.</summary>
    internal static IReadOnlyList<string> ClockZones(string? value, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        var result = new List<string>();
        var seen = new HashSet<double>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var offset) ||
                offset is < -12 or > 14 || !seen.Add(offset))
                continue;
            var zoneNow = now.ToOffset(TimeSpan.FromHours(offset));
            result.Add($"UTC{FormatUtcOffset(offset)} {zoneNow:HH:mm}");
            if (result.Count >= 4) break;
        }
        return result;
    }

    /// <summary>UTC 오프셋을 UTC+9, UTC-5, UTC+5:30처럼 표시한다.</summary>
    internal static string FormatUtcOffset(double offset)
    {
        if (Math.Abs(offset) < 0.001) return string.Empty;
        var sign = offset > 0 ? "+" : "-";
        var absolute = Math.Abs(offset);
        var hours = (int)absolute;
        var minutes = (int)Math.Round((absolute - hours) * 60);
        if (minutes == 60)
        {
            hours++;
            minutes = 0;
        }
        return minutes == 0 ? $"{sign}{hours}" : $"{sign}{hours}:{minutes:00}";
    }

    private static string FormatClockTime(DateTime now, SaverOptions o) => o.Use24Hour
        ? now.ToString(o.ShowSeconds ? "HH:mm:ss" : "HH:mm", CultureInfo.InvariantCulture)
        : (now.Hour < 12 ? "오전 " : "오후 ") +
          now.ToString(o.ShowSeconds ? "hh:mm:ss" : "hh:mm", CultureInfo.InvariantCulture);

    private float DrawFlipClock(SKCanvas canvas, float cx, float cy, int w, int h, DateTime now,
        SaverOptions o, SKFont font, SKPaint paint, SKColor primary, SKColor secondary,
        SKPaint? outline, SKPaint? glow)
    {
        var text = now.ToString((o.Use24Hour ? "HH" : "hh") + ":mm" + (o.ShowSeconds ? ":ss" : ""),
            CultureInfo.InvariantCulture);
        var cardHeight = Math.Clamp(o.FontSize * 1.65f * (float)_scale,
            52f * (float)_scale, Math.Min(w, h) * 0.26f);
        var cardWidth = cardHeight * 0.72f;
        var gap = cardHeight * 0.08f;
        var total = 0f;
        foreach (var ch in text) total += (ch == ':' ? cardWidth * 0.34f : cardWidth) + gap;
        total -= gap;
        var x = cx - total / 2f;
        var top = cy - cardHeight / 2f;
        var radius = Math.Max(2, cardHeight * (float)Math.Clamp(o.FlipCorner, 0, 0.3));

        using var card = new SKPaint
        {
            IsAntialias = true, Color = WithAlpha(secondary, 38)
        };
        using var border = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1, cardHeight * 0.012f), Color = WithAlpha(primary, 95)
        };
        using var split = new SKPaint
        {
            IsAntialias = true, StrokeWidth = Math.Max(1, cardHeight * 0.012f),
            Color = WithAlpha(primary, 70)
        };
        using var dot = new SKPaint { IsAntialias = true, Color = primary };

        font.Size = cardHeight * 0.62f;
        foreach (var ch in text)
        {
            if (ch == ':')
            {
                var dotRadius = Math.Max(2, cardHeight * 0.045f);
                canvas.DrawCircle(x + cardWidth * 0.17f, cy - cardHeight * 0.17f, dotRadius, dot);
                canvas.DrawCircle(x + cardWidth * 0.17f, cy + cardHeight * 0.17f, dotRadius, dot);
                x += cardWidth * 0.34f + gap;
                continue;
            }

            var rect = new SKRect(x, top, x + cardWidth, top + cardHeight);
            if (o.FlipShadow > 0.01)
            {
                var offset = cardHeight * 0.035f * (float)o.FlipShadow;
                using var shadowPaint = new SKPaint
                {
                    IsAntialias = true,
                    Color = WithAlpha(SKColors.Black, (byte)(80 * o.FlipShadow))
                };
                canvas.DrawRoundRect(new SKRect(rect.Left + offset, rect.Top + offset,
                    rect.Right + offset, rect.Bottom + offset), radius, radius, shadowPaint);
            }
            canvas.DrawRoundRect(rect, radius, radius, card);
            canvas.DrawRoundRect(rect, radius, radius, border);
            if (o.FlipSplitLine) canvas.DrawLine(x, cy, x + cardWidth, cy, split);
            paint.Color = primary;
            DrawStyledText(canvas, ch.ToString(), x + cardWidth / 2f,
                top + cardHeight * 0.5f + font.Size * 0.36f, SKTextAlign.Center, font, paint, outline, glow);
            x += cardWidth + gap;
        }

        if (!o.Use24Hour)
        {
            font.Size = Math.Max(10, cardHeight * 0.18f);
            paint.Color = secondary;
            DrawStyledText(canvas, now.Hour < 12 ? "오전" : "오후", cx, top - cardHeight * 0.2f,
                SKTextAlign.Center, font, paint, outline, glow);
        }
        return top + cardHeight + Math.Max(18, cardHeight * 0.38f);
    }

    private float DrawMinimalClock(SKCanvas canvas, float cx, float cy, int w, int h, DateTime now,
        SaverOptions o, SKFont font, SKPaint paint, SKColor primary, SKColor secondary,
        SKPaint? outline, SKPaint? glow)
    {
        var text = FormatClockTime(now, o);
        font.Size = Math.Clamp(o.FontSize * 1.2f * (float)_scale,
            28f * (float)_scale, Math.Min(w, h) * 0.28f);
        var width = font.MeasureText(text);
        using var line = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1, (float)o.MinimalLineWeight * (float)_scale),
            Color = WithAlpha(secondary, 125)
        };
        canvas.DrawLine(cx - width / 2f, cy - font.Size * 0.72f,
            cx + width / 2f, cy - font.Size * 0.72f, line);
        canvas.DrawLine(cx - width / 2f, cy + font.Size * 0.52f,
            cx + width / 2f, cy + font.Size * 0.52f, line);
        if (o.MinimalDots)
        {
            using var dotPaint = new SKPaint { IsAntialias = true, Color = WithAlpha(secondary, 190) };
            var dotRadius = Math.Max(1.5f, 2.6f * (float)_scale);
            canvas.DrawCircle(cx - width / 2f, cy - font.Size * 0.72f, dotRadius, dotPaint);
            canvas.DrawCircle(cx + width / 2f, cy - font.Size * 0.72f, dotRadius, dotPaint);
            canvas.DrawCircle(cx - width / 2f, cy + font.Size * 0.52f, dotRadius, dotPaint);
            canvas.DrawCircle(cx + width / 2f, cy + font.Size * 0.52f, dotRadius, dotPaint);
        }
        paint.Color = primary;
        DrawStyledText(canvas, text, cx, cy + font.Size * 0.22f,
            SKTextAlign.Center, font, paint, outline, glow);
        return cy + font.Size * 0.78f;
    }

    private float DrawRingClock(SKCanvas canvas, float cx, float cy, int w, int h, DateTime now,
        SaverOptions o, SKFont font, SKPaint paint, SKColor primary, SKColor secondary,
        SKPaint? outline, SKPaint? glow)
    {
        var maxRadius = Math.Min(w * 0.23f, h * 0.27f);
        var seconds = now.Second + (o.AnalogSweep ? now.Millisecond / 1000.0 : 0);
        var fractions = new[]
        {
            (now.Hour % 12 + now.Minute / 60.0) / 12.0,
            (now.Minute + seconds / 60.0) / 60.0,
            seconds / 60.0
        };
        var count = o.ShowSeconds ? 3 : 2;
        using var track = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round, Color = WithAlpha(secondary, 38)
        };
        using var ringBlur = o.RingGlow > 0.01
            ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2 + 8 * (float)o.RingGlow)
            : null;
        using var arc = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round,
            MaskFilter = ringBlur
        };
        for (var i = 0; i < count; i++)
        {
            var radius = maxRadius * (1 - i * 0.22f);
            track.StrokeWidth = Math.Max(2, maxRadius * (float)Math.Clamp(o.RingThickness, 0.02, 0.2));
            arc.StrokeWidth = track.StrokeWidth;
            arc.Color = i == 2 ? secondary : primary;
            var rect = new SKRect(cx - radius, cy - radius, cx + radius, cy + radius);
            canvas.DrawCircle(cx, cy, radius, track);
            if (fractions[i] > 0.001)
                canvas.DrawArc(rect, -90, (float)(fractions[i] * 360), false, arc);
        }
        var ringTickCount = Math.Clamp(o.RingTicks, 0, 60);
        if (ringTickCount > 0)
        {
            using var tickPaint = new SKPaint
            {
                IsAntialias = true, StrokeCap = SKStrokeCap.Round,
                StrokeWidth = Math.Max(1, maxRadius * 0.012f), Color = WithAlpha(secondary, 90)
            };
            for (var i = 0; i < ringTickCount; i++)
            {
                var angle = i * Math.PI * 2 / ringTickCount - Math.PI / 2;
                var inner = maxRadius * 1.08f;
                var outer = maxRadius * 1.14f;
                canvas.DrawLine(cx + (float)Math.Cos(angle) * inner, cy + (float)Math.Sin(angle) * inner,
                    cx + (float)Math.Cos(angle) * outer, cy + (float)Math.Sin(angle) * outer, tickPaint);
            }
        }

        var time = now.ToString(o.Use24Hour ? "HH:mm" : "hh:mm", CultureInfo.InvariantCulture);
        font.Size = Math.Clamp(maxRadius * 0.34f, 14f * (float)_scale, 72f * (float)_scale);
        paint.Color = primary;
        DrawStyledText(canvas, time, cx, cy + font.Size * 0.35f,
            SKTextAlign.Center, font, paint, outline, glow);
        if (!o.Use24Hour)
        {
            font.Size = Math.Max(9, maxRadius * 0.11f);
            paint.Color = secondary;
            DrawStyledText(canvas, now.Hour < 12 ? "오전" : "오후", cx, cy - maxRadius * 0.42f,
                SKTextAlign.Center, font, paint, outline, glow);
        }
        return cy + maxRadius * 1.12f;
    }

    private float DrawBinaryClock(SKCanvas canvas, float cx, float cy, int w, int h, DateTime now,
        SaverOptions o, SKFont font, SKPaint paint, SKColor primary, SKColor secondary,
        SKPaint? outline, SKPaint? glow)
    {
        var values = o.ShowSeconds
            ? new[] { now.Hour, now.Minute, now.Second }
            : new[] { now.Hour, now.Minute };
        var labels = new[] { "H", "M", "S" };
        var dotRadius = Math.Clamp(Math.Min(w, h) * 0.0095f,
            2f * (float)_scale, 7f * (float)_scale) * (float)Math.Clamp(o.BinaryDotScale, 0.5, 2);
        var gapX = dotRadius * 2.9f;
        var gapY = dotRadius * 3.1f;
        var left = cx - gapX * 2.5f;
        var top = cy - (values.Length - 1) * gapY / 2f;

        using var on = new SKPaint { IsAntialias = true, Color = primary };
        using var off = new SKPaint { IsAntialias = true, Color = WithAlpha(secondary, 34) };
        font.Size = Math.Max(9, dotRadius * 1.45f);
        for (var row = 0; row < values.Length; row++)
        {
            var y = top + row * gapY;
            for (var bit = 0; bit < 6; bit++)
            {
                var mask = 1 << (5 - bit);
                var x = left + bit * gapX;
                canvas.DrawCircle(x, y, dotRadius, (values[row] & mask) != 0 ? on : off);
            }
            if (o.BinaryLabels)
            {
                paint.Color = secondary;
                DrawTextWithFallback(canvas, labels[row], left - gapX * 0.75f,
                    y + font.Size * 0.35f, SKTextAlign.Right, font, paint);
            }
            if (o.BinaryDigits)
            {
                paint.Color = WithAlpha(primary, 170);
                DrawTextWithFallback(canvas, values[row].ToString(CultureInfo.InvariantCulture),
                    left + gapX * 6.1f, y + font.Size * 0.35f, SKTextAlign.Left, font, paint);
            }
        }

        font.Size = Math.Clamp(o.FontSize * 0.38f * (float)_scale,
            12f * (float)_scale, Math.Min(w, h) * 0.12f);
        paint.Color = primary;
        DrawStyledText(canvas, FormatClockTime(now, o), cx, top - gapY * 0.65f,
            SKTextAlign.Center, font, paint, outline, glow);
        return top + (values.Length - 1) * gapY + gapY * 1.25f;
    }

    private float DrawWordClock(SKCanvas canvas, float cx, float cy, int w, int h, DateTime now,
        SaverOptions o, SKFont font, SKPaint paint, SKColor primary, SKColor secondary,
        SKPaint? outline, SKPaint? glow)
    {
        var phrase = FormatKoreanClock(now, o);
        font.Size = Math.Clamp(o.FontSize * 0.95f * (float)_scale,
            20f * (float)_scale, Math.Min(w, h) * 0.22f);
        while (font.Size > 16f * (float)_scale && font.MeasureText(phrase) > w * 0.84f)
            font.Size *= 0.92f;
        paint.Color = primary;
        DrawStyledText(canvas, phrase, cx, cy + font.Size * 0.3f,
            SKTextAlign.Center, font, paint, outline, glow);
        var width = font.MeasureText(phrase);
        if (o.WordUnderline)
        {
            using var line = new SKPaint
            {
                IsAntialias = true, StrokeWidth = Math.Max(1, 1.3f * (float)_scale),
                Color = WithAlpha(secondary, 110)
            };
            canvas.DrawLine(cx - width / 2f, cy + font.Size * 0.68f,
                cx + width / 2f, cy + font.Size * 0.68f, line);
        }
        if (o.WordSecondsDot)
        {
            var phase = (now.Second + now.Millisecond / 1000.0) / 60.0;
            var pulse = 0.55 + 0.45 * Math.Sin(phase * Math.PI * 2);
            using var dotPaint = new SKPaint
            {
                IsAntialias = true, Color = WithAlpha(secondary, (byte)(110 + 130 * pulse))
            };
            canvas.DrawCircle(cx + width / 2f + font.Size * 0.28f, cy + font.Size * 0.25f,
                Math.Max(2f, font.Size * 0.08f * (float)pulse), dotPaint);
        }
        return cy + font.Size * 0.95f;
    }

    private float DrawNeonClock(SKCanvas canvas, float cx, float cy, int w, int h, DateTime now,
        SaverOptions o, SKFont font, SKPaint paint, SKColor primary, SKColor secondary)
    {
        var text = FormatClockTime(now, o);
        font.Size = Math.Clamp(o.FontSize * 1.15f * (float)_scale,
            26f * (float)_scale, Math.Min(w, h) * 0.26f);
        var baseline = cy + font.Size * 0.35f;
        // 네온 깜빡임: 초 단위로 천천히 흔들리는 결정적 노이즈를 밝기에 반영한다.
        var flicker = 0.0;
        if (o.NeonFlicker > 0.001)
        {
            var seconds = now.Second + now.Minute * 60 + now.Millisecond / 1000.0;
            var noise = Math.Sin(seconds * 13.7) * Math.Sin(seconds * 7.3 + 1.1) * Math.Sin(seconds * 29.1 + 2.3);
            flicker = Math.Clamp(noise, 0, 1) * o.NeonFlicker;
        }
        var intensity = 1 - flicker * 0.6;
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal,
            Math.Max(2, 8 * (float)o.NeonGlow * (float)_scale));
        using var glow = new SKPaint
        {
            IsAntialias = true, Color = WithAlpha(primary, (byte)(175 * intensity)), MaskFilter = blur
        };
        using var rim = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1, 1.3f * (float)_scale), Color = WithAlpha(secondary, (byte)(210 * intensity))
        };
        using var core = new SKPaint
        {
            IsAntialias = true, Color = WithAlpha(primary, (byte)Math.Clamp(255 * intensity, 70, 255))
        };
        DrawTextWithFallback(canvas, text, cx, baseline, SKTextAlign.Center, font, glow);
        DrawTextWithFallback(canvas, text, cx, baseline, SKTextAlign.Center, font, rim);
        DrawTextWithFallback(canvas, text, cx, baseline, SKTextAlign.Center, font, core);

        if (o.NeonFrame)
        {
            var width = font.MeasureText(text);
            var padX = font.Size * 0.28f;
            var padY = font.Size * 0.22f;
            var box = new SKRect(cx - width / 2f - padX, cy - font.Size * 0.72f + padY,
                cx + width / 2f + padX, cy + font.Size * 0.58f - padY);
            rim.Color = WithAlpha(primary, (byte)(115 * intensity));
            canvas.DrawRoundRect(box, font.Size * 0.2f, font.Size * 0.2f, rim);
        }
        return cy + font.Size * 0.78f;
    }

    private static string FormatKoreanClock(DateTime now, SaverOptions o)
    {
        var hour = o.Use24Hour ? now.Hour : now.Hour % 12 == 0 ? 12 : now.Hour % 12;
        var text = o.Use24Hour && now.Hour == 0 ? "자정"
            : o.Use24Hour && now.Hour == 12 ? "정오"
            : (o.Use24Hour ? string.Empty : now.Hour < 12 ? "오전 " : "오후 ") + KoreanNumber(hour) + " 시";
        if (now.Minute == 0) text += " 정각";
        else text += " " + KoreanNumber(now.Minute) + " 분";
        if (o.ShowSeconds && now.Second != 0) text += " " + KoreanNumber(now.Second) + " 초";
        return text;
    }

    private static string KoreanNumber(int value)
    {
        string[] ones = ["", "한", "두", "세", "네", "다섯", "여섯", "일곱", "여덟", "아홉"];
        string[] tens = ["", "열", "스물", "서른", "마흔", "쉰"];
        if (value <= 0) return "영";
        if (value < 10) return ones[value];
        return tens[value / 10] + ones[value % 10];
    }

    private static (float X, float Y) ClockAnchor(string? position, int w, int h)
    {
        var key = (position ?? "center").ToLowerInvariant();
        var x = key switch
        {
            "topleft" or "left" or "bottomleft" => w * 0.18f,
            "topright" or "right" or "bottomright" => w * 0.82f,
            _ => w / 2f
        };
        var y = key switch
        {
            "topleft" or "top" or "topright" => h * 0.26f,
            "bottomleft" or "bottom" or "bottomright" => h * 0.72f,
            _ => h * 0.5f
        };
        return (x, y);
    }

    private static SKTextAlign ParseTextAlign(string? value) => (value ?? "center").ToLowerInvariant() switch
    {
        "left" => SKTextAlign.Left,
        "right" => SKTextAlign.Right,
        _ => SKTextAlign.Center
    };

    private static string FormatDate(DateTime now, string? format) => (format ?? "ko").ToLowerInvariant() switch
    {
        "iso" => now.ToString("yyyy-MM-dd", KoreanCulture),
        "short" => now.ToString("M/d (ddd)", KoreanCulture),
        "long" => now.ToString("yyyy년 M월 d일 dddd", KoreanCulture),
        _ => now.ToString("yyyy년 M월 d일 dddd", KoreanCulture)
    };

    /// <summary>AI가 제안한 팔레트와 문구를 빛의 흐름으로 보여주는 전용 템플릿.</summary>
    private void DrawAiArt(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        var palette = ParsePalette(o.Palette,
            [ParseColor(o.PrimaryColor, SKColors.Cyan), ParseColor(o.SecondaryColor, SKColors.Magenta)]);
        var glow = Math.Clamp(o.AiArtGlow, 0, 1);
        var flow = Math.Clamp(o.AiArtFlow, 0.2, 3) * Math.Clamp(o.Speed, 0.1, 4);
        var t = nowMs / 1000.0 * flow;
        var style = Math.Clamp(o.AiArtStyle, 0, 4);
        var ribbons = Math.Clamp(o.Count / 12, 4, 16);
        var pulseAmount = Math.Clamp(o.AiArtPulse, 0, 1);
        var pulse = 1 + pulseAmount * 0.22 * Math.Sin(nowMs / 1000.0 * 2.1);
        var paletteShift = (int)Math.Round(nowMs / 1000.0 * Math.Clamp(o.AiArtPaletteCycle, 0, 1) * 1.6);
        SKColor PaletteAt(int index) => palette[((index + paletteShift) % palette.Length + palette.Length) % palette.Length];

        using var ribbonPaint = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round
        };
        for (var r = 0; r < ribbons; r++)
        {
            ribbonPaint.Color = WithAlpha(PaletteAt(r), (byte)Math.Clamp(60 + glow * 150, 0, 255));
            ribbonPaint.StrokeWidth = Math.Max(1.2f,
                (float)(Math.Min(w, h) / (240f + r * 16f) * pulse * _scale));
            var phase = r * 0.73 + t * (0.45 + r * 0.035);
            var previous = AiArtPoint(0, r, ribbons, style, phase, w, h);
            for (var s = 1; s <= 64; s++)
            {
                var current = AiArtPoint((double)s / 64, r, ribbons, style, phase, w, h);
                canvas.DrawLine(previous, current, ribbonPaint);
                previous = current;
            }
        }

        // 상태 목록을 재사용해 AI 아트 전용입자 클래스 없이 흐르는 빛 방울을 그린다.
        var orbs = Math.Min(_stars.Count, 200);
        var drift = 0.03 * flow;
        using var orbPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        for (var i = 0; i < orbs; i++)
        {
            var star = _stars[i];
            var px = Wrap((star.X + 1) * 0.5 * w + Math.Sin(t * (0.3 + star.Z) + star.Y * 6) * w * drift, w);
            var py = Wrap((star.Y + 1) * 0.5 * h + Math.Cos(t * (0.2 + star.Z) + star.X * 5) * h * drift, h);
            var radius = Math.Max(1.2f, Math.Clamp(o.Size, 2, 30) * 0.9f * (float)star.Z * (float)_scale * (float)pulse);
            orbPaint.Color = WithAlpha(PaletteAt(i), (byte)(45 + glow * 120));
            canvas.DrawCircle((float)px, (float)py, radius, orbPaint);
        }

        if (!o.AiArtShowText) return;
        var lines = (o.Text ?? string.Empty)
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) return;

        using var blur = glow > 0.01
            ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (1 + 9 * (float)glow) * (float)_scale) : null;
        using var glowPaint = new SKPaint { IsAntialias = true, MaskFilter = blur };
        using var textPaint = new SKPaint { IsAntialias = true };
        using var backdrop = new SKPaint
        {
            Style = SKPaintStyle.Fill,
            Color = WithAlpha(ParseColor(o.BackgroundColor, SKColors.Black), 170)
        };
        var textBackground = ParseColor(o.BackgroundColor, SKColors.Black);
        using var font = new SKFont { Typeface = TypefaceFor(o.FontFamilyName, string.Concat(lines) + "가나다") };
        var motion = (o.AiArtTextMotion ?? "static").ToLowerInvariant();
        var motionTime = nowMs / 1000.0;
        var textScale = motion == "pulse" ? 1 + 0.06 * Math.Sin(motionTime * 2.4) : 1;
        font.Size = (float)(Math.Clamp(o.FontSize, 16, 120) * _scale * textScale);
        var gap = font.Size * 1.35f;
        var top = h / 2f - (lines.Length - 1) * gap / 2f - font.Size * 0.3f;
        var motionX = motion == "slide" ? (float)(Math.Sin(motionTime * 0.7) * w * 0.035) : 0f;
        var textAlpha = motion == "fade" ? (byte)Math.Clamp(140 + 115 * (0.5 + 0.5 * Math.Sin(motionTime * 1.8)), 0, 255) : (byte)235;
        var widest = 0f;
        foreach (var line in lines) widest = Math.Max(widest, line.Length * font.Size * 0.85f);
        var padX = font.Size * 0.5f;
        var padY = font.Size * 0.3f;
        canvas.DrawRect(new SKRect(
            w / 2f - widest / 2f - padX + motionX, top - font.Size - padY,
            w / 2f + widest / 2f + padX + motionX, top + (lines.Length - 1) * gap + padY), backdrop);
        foreach (var line in lines)
        {
            textPaint.Color = WithAlpha(EnsureTextContrast(PaletteAt(0), textBackground), textAlpha);
            DrawGlowText(canvas, line, w / 2f + motionX, top, SKTextAlign.Center, font, textPaint,
                blur is null ? null : glowPaint);
            top += gap;
        }
    }

    private static SKPoint AiArtPoint(double u, int ribbon, int ribbons, int style,
        double phase, int w, int h)
    {
        if (style == 1)
        {
            var angle = u * Math.PI * 4 + phase;
            var radius = Math.Min(w, h) * (0.05 + 0.42 * u);
            return new SKPoint(
                (float)(w / 2.0 + Math.Cos(angle) * radius),
                (float)(h / 2.0 + Math.Sin(angle) * radius * 0.72));
        }
        if (style == 3) // 성운: 나선형으로 감긴 타원 궤도
        {
            var angle = u * Math.PI * 3 + phase + ribbon * 0.35;
            var radius = Math.Min(w, h) * (0.12 + 0.34 * Math.Abs(Math.Sin(phase * 0.27 + u * 2.3)));
            return new SKPoint(
                (float)(w / 2.0 + Math.Cos(angle) * radius),
                (float)(h / 2.0 + Math.Sin(angle) * radius * 0.55));
        }
        if (style == 4) // 궤도: 여러 겹의 원형 궤도
        {
            var angle = u * Math.PI * 2 + phase * (0.6 + ribbon * 0.05);
            var radius = Math.Min(w, h) * (0.1 + 0.38 * (ribbon + 1) / Math.Max(2, ribbons));
            return new SKPoint(
                (float)(w / 2.0 + Math.Cos(angle) * radius),
                (float)(h / 2.0 + Math.Sin(angle) * radius));
        }
        var x = u * w;
        var y = style == 2
            ? h * (0.18 + 0.64 * ribbon / (double)Math.Max(1, ribbons - 1))
              + h * 0.055 * Math.Sin(u * Math.PI * 6 + phase)
            : h * (0.5 + 0.26 * Math.Sin(u * Math.PI * 2 * (1 + ribbon * 0.12) + phase)
                       + 0.12 * Math.Sin(u * Math.PI * 6 - phase * 0.6));
        return new SKPoint((float)x, (float)y);
    }

    private static double Wrap(double value, double size)
    {
        var result = value % size;
        return result < 0 ? result + size : result;
    }

    private void DrawGlowText(SKCanvas canvas, string text, float x, float y, SKTextAlign align,
        SKFont font, SKPaint paint, SKPaint? glow)
    {
        if (glow is not null)
        {
            glow.Color = paint.Color;
            DrawTextWithFallback(canvas, text, x, y, align, font, glow);
        }
        DrawTextWithFallback(canvas, text, x, y, align, font, paint);
    }

    private void DrawStyledText(SKCanvas canvas, string text, float x, float y, SKTextAlign align,
        SKFont font, SKPaint paint, SKPaint? outline, SKPaint? glow)
    {
        if (outline is not null) DrawTextWithFallback(canvas, text, x, y, align, font, outline);
        DrawGlowText(canvas, text, x, y, align, font, paint, glow);
    }

    /// <summary>
    /// 한 글꼴에 없는 문자가 섞여 있으면 문자별로 시스템 대체 글꼴을 골라 그린다.
    /// Skia는 지정된 typeface만 사용하므로 첫 누락 문자 하나의 대체 글꼴을 전체에 적용하면 나머지가 네모로 남는다.
    /// </summary>
    private void DrawTextWithFallback(SKCanvas canvas, string text, float x, float y, SKTextAlign align,
        SKFont font, SKPaint paint)
    {
        if (string.IsNullOrEmpty(text)) return;
        var primary = font.Typeface;
        if (primary is null || font.ContainsGlyphs(text))
        {
            canvas.DrawText(text, x, y, align, font, paint);
            return;
        }

        var runs = new List<(string Text, SKTypeface? Typeface)>();
        var buffer = new System.Text.StringBuilder();
        using var probe = new SKFont(primary);
        SKTypeface? current = null;
        foreach (var ch in text)
        {
            var wanted = probe.ContainsGlyphs(ch.ToString()) ? primary : FallbackFor(ch) ?? primary;
            if (current != wanted && buffer.Length > 0)
            {
                runs.Add((buffer.ToString(), current));
                buffer.Clear();
            }
            current = wanted;
            buffer.Append(ch);
        }
        if (buffer.Length > 0) runs.Add((buffer.ToString(), current));

        var original = font.Typeface;
        try
        {
            var total = 0f;
            foreach (var run in runs)
            {
                font.Typeface = run.Typeface;
                total += font.MeasureText(run.Text);
            }
            var cursor = align switch
            {
                SKTextAlign.Center => x - total / 2,
                SKTextAlign.Right => x - total,
                _ => x
            };
            foreach (var run in runs)
            {
                font.Typeface = run.Typeface;
                canvas.DrawText(run.Text, cursor, y, SKTextAlign.Left, font, paint);
                cursor += font.MeasureText(run.Text);
            }
        }
        finally
        {
            font.Typeface = original;
        }
    }

    private readonly record struct Projected3(float X, float Y, double ViewZ);

    /// <summary>카메라가 +Z 방향에서 바라보는 간단한 회전 변환.</summary>
    private static Vec3 Rotate3(Vec3 point, double yaw, double pitch, Vec3 center)
    {
        var cy = Math.Cos(yaw);
        var sy = Math.Sin(yaw);
        var cp = Math.Cos(pitch);
        var sp = Math.Sin(pitch);
        var x = point.X * cy + point.Z * sy;
        var z = -point.X * sy + point.Z * cy;
        var y = point.Y * cp - z * sp;
        z = point.Y * sp + z * cp;
        return new Vec3(x + center.X, y + center.Y, z + center.Z);
    }

    private static Projected3 Project3(Vec3 view, double distance, int w, int h)
    {
        var depth = Math.Max(0.4, distance - view.Z);
        var scale = Math.Min(w, h) * 0.72 / depth;
        return new Projected3(
            (float)(w / 2.0 + view.X * scale),
            (float)(h / 2.0 - view.Y * scale), view.Z);
    }

    private static SKColor Shade3(SKColor color, double intensity, double glow)
    {
        var white = Math.Clamp(glow * 0.45, 0, 0.45);
        static byte Channel(byte value, double light, double blend) =>
            (byte)Math.Clamp(value * light * (1 - blend) + 255 * blend, 0, 255);
        return new SKColor(
            Channel(color.Red, intensity, white),
            Channel(color.Green, intensity, white),
            Channel(color.Blue, intensity, white), color.Alpha);
    }

    private static SKBitmap BuildGlowSprite(SKColor color)
    {
        const int size = 48;
        const float center = size / 2f;
        const float radius = size / 2f - 1;
        var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var shader = SKShader.CreateRadialGradient(
            new SKPoint(center, center), radius,
            [WithAlpha(SKColors.White, 225), WithAlpha(color, 190),
             WithAlpha(color, 55), WithAlpha(color, 0)],
            [0f, 0.25f, 0.65f, 1f], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { IsAntialias = true, Shader = shader };
        canvas.DrawCircle(center, center, radius, paint);
        return bitmap;
    }

    private void DrawThreeDShape(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        if (_threeDModels.Count == 0) return;
        var mesh = _threeDModels[0];
        var distance = Math.Clamp(o.ThreeDCameraDistance, 2, 12);
        var speed = Math.Max(0.1, o.Speed);
        var seconds = nowMs / 1000.0 * speed;
        var count = Math.Clamp(o.ThreeDModelCount, 1, 12);
        var mode = o.ThreeDMode switch
        {
            "wireframe" or "points" => o.ThreeDMode,
            _ => "solid"
        };
        var metal = string.Equals(o.ThreeDMaterial, "metal", StringComparison.OrdinalIgnoreCase);
        var outlineWidth = (float)Math.Clamp(o.ThreeDOutline, 0, 1) * 2.4f * (float)_scale;
        var primary = ParseColor(o.PrimaryColor, SKColors.White);
        var secondary = ParseColor(o.SecondaryColor, SKColors.Cyan);
        var light = new Vec3(0.35, 0.6, 0.72).Normalized();
        var faces = new List<(Projected3 A, Projected3 B, Projected3 C, double Z, SKColor Color)>();

        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke };
        using var pointPaint = new SKPaint { IsAntialias = true };
        using var pathBuilder = new SKPathBuilder();

        for (var index = 0; index < count; index++)
        {
            var orbit = index / (double)count * Math.PI * 2 +
                        (o.ThreeDOrbit ? seconds * 0.25 : 0);
            var center = new Vec3(Math.Cos(orbit) * 1.35,
                Math.Sin(orbit * 2) * 0.45, Math.Sin(orbit) * 1.1);
            var yaw = seconds * 0.7 + index * 0.85 + (o.ThreeDOrbit ? orbit : 0);
            var pitch = o.ThreeDTilt + 0.22 * Math.Sin(seconds * 0.5 + index);
            var color = index % 2 == 0 ? primary : secondary;

            if (mode == "points")
            {
                foreach (var vertex in mesh.Vertices)
                {
                    var view = Rotate3(vertex, yaw, pitch, center);
                    if (view.Z >= distance - 0.4) continue;
                    var point = Project3(view, distance, w, h);
                    var radius = Math.Clamp((1.1 + o.Size * 0.1) * distance /
                                            Math.Max(0.4, distance - view.Z) * _scale, 1, 14 * _scale);
                    pointPaint.Color = WithAlpha(SKColors.White, (byte)Math.Clamp(
                        140 + 115 * Math.Clamp((view.Z + 2.5) / 5, 0, 1), 0, 255));
                    canvas.DrawBitmap(_threeDGlowSprites[index % _threeDGlowSprites.Count],
                        new SKRect(point.X - (float)radius, point.Y - (float)radius,
                            point.X + (float)radius, point.Y + (float)radius), Sampling, pointPaint);
                }
                continue;
            }

            if (mode == "wireframe")
            {
                stroke.Color = WithAlpha(color, 210);
                foreach (var edge in mesh.Edges)
                {
                    var a = Rotate3(mesh.Vertices[edge.A], yaw, pitch, center);
                    var b = Rotate3(mesh.Vertices[edge.B], yaw, pitch, center);
                    if (a.Z >= distance - 0.4 || b.Z >= distance - 0.4) continue;
                    var pa = Project3(a, distance, w, h);
                    var pb = Project3(b, distance, w, h);
                    stroke.StrokeWidth = Math.Clamp(1.1f * (float)(distance /
                        Math.Max(0.5, distance - (a.Z + b.Z) / 2)) * (float)_scale,
                        0.7f, 3.5f * (float)_scale);
                    canvas.DrawLine(pa.X, pa.Y, pb.X, pb.Y, stroke);
                }
                continue;
            }

            foreach (var face in mesh.Faces)
            {
                var a = Rotate3(mesh.Vertices[face.A], yaw, pitch, center);
                var b = Rotate3(mesh.Vertices[face.B], yaw, pitch, center);
                var c = Rotate3(mesh.Vertices[face.C], yaw, pitch, center);
                var normal = Vec3.Cross(b - a, c - a).Normalized();
                if (normal.Z <= 0.02) continue; // 후면 제거
                var intensity = 0.3 + 0.7 * Math.Max(0, Vec3.Dot(normal, light));
                // 금속 재질은 어두운 부분을 더 어둡게, 하이라이트를 날카롭게 만든다.
                var shade = metal
                    ? Shade3(color, 0.14 + 0.92 * Math.Pow(intensity, 0.78),
                        o.ThreeDGlow + Math.Pow(intensity, 8) * 0.7)
                    : Shade3(color, intensity, o.ThreeDGlow);
                faces.Add((Project3(a, distance, w, h), Project3(b, distance, w, h),
                    Project3(c, distance, w, h), (a.Z + b.Z + c.Z) / 3, shade));
            }
        }

        // 페인터 알고리즘: 먼 면부터 그려 가까운 면이 자연스럽게 덮는다.
        faces.Sort((left, right) => left.Z.CompareTo(right.Z));
        foreach (var face in faces)
        {
            pathBuilder.Reset();
            pathBuilder.MoveTo(face.A.X, face.A.Y);
            pathBuilder.LineTo(face.B.X, face.B.Y);
            pathBuilder.LineTo(face.C.X, face.C.Y);
            pathBuilder.Close();
            using var path = pathBuilder.Snapshot();
            fill.Color = face.Color;
            canvas.DrawPath(path, fill);
            if (outlineWidth <= 0) continue;
            stroke.Color = WithAlpha(ParseColor(o.BackgroundColor, SKColors.Black), 205);
            stroke.StrokeWidth = outlineWidth;
            canvas.DrawLine(face.A.X, face.A.Y, face.B.X, face.B.Y, stroke);
            canvas.DrawLine(face.B.X, face.B.Y, face.C.X, face.C.Y, stroke);
            canvas.DrawLine(face.C.X, face.C.Y, face.A.X, face.A.Y, stroke);
        }

        if (!o.ThreeDReflection || faces.Count == 0) return;
        var horizon = h * 0.72f;
        canvas.Save();
        canvas.ClipRect(new SKRect(0, horizon, w, h));
        foreach (var face in faces)
        {
            pathBuilder.Reset();
            pathBuilder.MoveTo(face.A.X, 2 * horizon - face.A.Y);
            pathBuilder.LineTo(face.B.X, 2 * horizon - face.B.Y);
            pathBuilder.LineTo(face.C.X, 2 * horizon - face.C.Y);
            pathBuilder.Close();
            using var path = pathBuilder.Snapshot();
            fill.Color = WithAlpha(face.Color, 52);
            canvas.DrawPath(path, fill);
        }
        canvas.Restore();
    }

    private void DrawThreeDCloud(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs, bool galaxy)
    {
        Fade(canvas, w, h, o);
        if (_threeDPoints.Count == 0 || _threeDGlowSprites.Count == 0) return;
        var distance = Math.Clamp(o.ThreeDCameraDistance, 2, 12);
        var seconds = nowMs / 1000.0 * Math.Max(0.1, o.Speed);
        var yaw = seconds * (galaxy ? 0.18 : 0.3) + (o.ThreeDOrbit ? seconds * 0.08 : 0);
        var pitch = o.ThreeDTilt + 0.18 * Math.Sin(seconds * 0.4);
        var mode = galaxy ? "galaxy" : (o.ThreeDParticleMode switch
        {
            "vortex" or "fountain" => o.ThreeDParticleMode,
            _ => "orbit"
        });
        var differential = galaxy ? Math.Clamp(o.ThreeDDifferential, 0, 1) : 0;
        var fog = Math.Clamp(o.ThreeDDepthFog, 0, 1);
        var connect = !galaxy && o.ThreeDConnect;
        if (connect) _projectedPoints.Clear();

        using var paint = new SKPaint { IsAntialias = true };

        Vec3 Animate(Vec3 p)
        {
            if (mode == "vortex")
            {
                var spin = seconds * 0.55 + p.Z * 0.4;
                var cs = Math.Cos(spin);
                var sn = Math.Sin(spin);
                return new Vec3(p.X * cs - p.Y * sn, p.X * sn + p.Y * cs, p.Z);
            }
            if (mode == "fountain")
            {
                var height = (p.Z + seconds * 0.5 + 3) % 3 - 1.5;
                return new Vec3(p.X + 0.22 * Math.Sin(seconds + p.Z * 4), p.Y, height);
            }
            if (mode == "orbit")
                return new Vec3(p.X, p.Y + 0.12 * Math.Sin(seconds + p.Z * 3), p.Z);
            if (differential > 0)
            {
                // 은하 차등 회전: 중심에 가까울수록 빠르게 감긴다.
                var radial = Math.Sqrt(p.X * p.X + p.Y * p.Y);
                var spin = seconds * 0.9 * differential / (0.55 + radial);
                var cs = Math.Cos(spin);
                var sn = Math.Sin(spin);
                return new Vec3(p.X * cs - p.Y * sn, p.X * sn + p.Y * cs, p.Z);
            }
            return p;
        }

        void DrawPoint(Vec3 p, int spriteIndex, double radiusScale, double alphaScale, bool connectable)
        {
            var view = Rotate3(p, yaw, pitch, new Vec3(0, 0, 0));
            if (view.Z >= distance - 0.4) return;
            var point = Project3(view, distance, w, h);
            if (point.X < -30 || point.X > w + 30 || point.Y < -30 || point.Y > h + 30) return;
            var depthScale = distance / Math.Max(0.4, distance - view.Z);
            var radius = Math.Clamp((galaxy ? 1.0 + o.Size * 0.08 : 0.9 + o.Size * 0.1) *
                                    depthScale * (0.8 + o.ThreeDGlow * 0.6) *
                                    radiusScale * _scale, 1, 24 * _scale * radiusScale);
            var near = Math.Clamp((view.Z + 3.2) / 6.4, 0, 1);
            var fogFactor = 1 - fog * (1 - near);
            var alpha = (byte)Math.Clamp((60 + 195 * near) *
                                         (0.7 + o.ThreeDGlow * 0.3) * alphaScale * fogFactor, 0, 255);
            paint.Color = WithAlpha(SKColors.White, alpha);
            canvas.DrawBitmap(_threeDGlowSprites[spriteIndex % _threeDGlowSprites.Count],
                new SKRect(point.X - (float)radius, point.Y - (float)radius,
                    point.X + (float)radius, point.Y + (float)radius), Sampling, paint);
            if (connectable && connect) _projectedPoints.Add(new ProjectedScreen { X = point.X, Y = point.Y });
        }

        for (var i = 0; i < _threeDPoints.Count; i++)
            DrawPoint(Animate(_threeDPoints[i]), i, 1, 1, true);

        // 은하 먼지: 본체보다 작고 어둡게 겹쳐 깊이를 만든다.
        for (var i = 0; i < _threeDDustPoints.Count; i++)
            DrawPoint(Animate(_threeDDustPoints[i]), i + 1, 0.55, 0.42, false);

        if (connect) DrawConnections(canvas, o);
    }

    /// <summary>가까운 입자끼리만 선을 이어 과도한 연결로 프레임이 무너지지 않게 한다.</summary>
    private void DrawConnections(SKCanvas canvas, SaverOptions o)
    {
        if (_projectedPoints.Count < 2) return;
        var threshold = 150.0 * _scale;
        var thresholdSquared = threshold * threshold;
        var cellSize = Math.Max(40.0, threshold);
        var grid = new Dictionary<long, List<int>>();
        for (var i = 0; i < _projectedPoints.Count; i++)
        {
            var point = _projectedPoints[i];
            var key = CellKey((int)Math.Floor(point.X / cellSize), (int)Math.Floor(point.Y / cellSize));
            if (!grid.TryGetValue(key, out var bucket))
                grid[key] = bucket = [];
            bucket.Add(i);
        }

        using var paint = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(0.6f, 0.9f * (float)_scale),
            Color = WithAlpha(ParseColor(o.SecondaryColor, SKColors.Cyan), 55)
        };
        var drawn = 0;
        for (var i = 0; i < _projectedPoints.Count; i++)
        {
            var point = _projectedPoints[i];
            var cx = (int)Math.Floor(point.X / cellSize);
            var cy = (int)Math.Floor(point.Y / cellSize);
            for (var gx = cx - 1; gx <= cx + 1; gx++)
                for (var gy = cy - 1; gy <= cy + 1; gy++)
                {
                    if (!grid.TryGetValue(CellKey(gx, gy), out var bucket)) continue;
                    foreach (var j in bucket)
                    {
                        if (j <= i) continue;
                        var other = _projectedPoints[j];
                        var dx = other.X - point.X;
                        var dy = other.Y - point.Y;
                        if (dx * dx + dy * dy > thresholdSquared) continue;
                        canvas.DrawLine(point.X, point.Y, other.X, other.Y, paint);
                        if (++drawn >= 1200) return;
                    }
                }
        }

        static long CellKey(int x, int y) => ((long)x << 32) ^ (uint)y;
    }

    private void DrawThreeDGalaxy(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs) =>
        DrawThreeDCloud(canvas, w, h, o, nowMs, galaxy: true);

    private void DrawThreeDParticles(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs) =>
        DrawThreeDCloud(canvas, w, h, o, nowMs, galaxy: false);

    private void DrawPlanet(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        canvas.Clear(ParseColor(o.BackgroundColor, SKColors.Black));
        var t = nowMs / 1000.0 * Math.Clamp(o.Speed, 0.1, 4);

        // Nebula clouds
        var cloud = Math.Clamp(o.PlanetClouds, 0, 1);
        if (cloud > 0.001)
        {
            var palette = ParsePalette(o.Palette, [ParseColor(o.SecondaryColor, SKColors.MediumPurple), ParseColor(o.PrimaryColor, SKColors.DodgerBlue), new SKColor(30, 10, 60)]);
            using var cloudPaint = new SKPaint { IsAntialias = true };
            for (var i = 0; i < 6; i++)
            {
                var baseX = w * PlanetCloudLayout[i * 3];
                var baseY = h * PlanetCloudLayout[i * 3 + 1];
                var dx = (float)(baseX + Math.Sin(t * 0.08 + i) * w * 0.05);
                var dy = (float)(baseY + Math.Cos(t * 0.06 + i * 1.3) * h * 0.04);
                var r = (float)(Math.Min(w, h) * PlanetCloudLayout[i * 3 + 2]);
                var c = palette[i % palette.Length];
                using var cloudShader = SKShader.CreateRadialGradient(new SKPoint(dx, dy), r,
                    [WithAlpha(c, (byte)(40 + 80 * cloud)), SKColors.Transparent], SKShaderTileMode.Clamp);
                cloudPaint.Shader = cloudShader;
                canvas.DrawCircle(dx, dy, r, cloudPaint);
                cloudPaint.Shader = null;
            }
        }

        // Stars (use existing starfield points projected simply)
        var starColor = ParseColor(o.PrimaryColor, SKColors.White);
        var sc = Math.Clamp(o.Size, 1, 12);
        using var starPaint = new SKPaint { IsAntialias = true, Color = WithAlpha(starColor, 200) };
        var starCount = Math.Min(_stars.Count, Math.Clamp(o.Count, 40, 500));
        for (var i = 0; i < starCount; i++)
        {
            var s = _stars[i];
            // gentle drift
            var sx = (float)(((s.X * 0.5 + 0.5) * w + t * (5 + s.Z * 10) * o.Speed * 0.2) % w);
            if (sx < 0) sx += w;
            var sy = (float)((s.Y * 0.5 + 0.5) * h);
            var tw = (float)(0.4 + 0.6 * (0.5 + 0.5 * Math.Sin(t * 1.5 + i)));
            starPaint.Color = WithAlpha(starColor, (byte)(80 + 140 * tw));
            canvas.DrawCircle(sx, sy, Math.Max(0.5f, (float)(sc * (0.3 + 0.7 * (1 - s.Z)) * 0.35)), starPaint);
        }

        // Planet geometry
        var cx = w * 0.52f;
        var cy = h * 0.52f;
        var pr = Math.Min(w, h) * Math.Clamp(o.PlanetSize, 12, 45) / 100f;
        var primary = ParseColor(o.PrimaryColor, SKColors.SteelBlue);
        var secondary = ParseColor(o.SecondaryColor, SKColors.Orange);
        var glow = Math.Clamp(o.PlanetGlow, 0, 1);

        // Atmosphere glow
        if (glow > 0.001)
        {
            using var glowPaint = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateRadialGradient(new SKPoint(cx, cy), pr * (1.25f + (float)glow * 0.55f),
                    [WithAlpha(secondary, (byte)(90 * glow)), WithAlpha(secondary, (byte)(30 * glow)), SKColors.Transparent],
                    [0f, 0.55f, 1f], SKShaderTileMode.Clamp)
            };
            canvas.DrawCircle(cx, cy, pr * (1.25f + (float)glow * 0.55f), glowPaint);
        }

        var tilt = (float)Math.Clamp(o.PlanetRingTilt, 0.1, 0.9);
        var ringCount = Math.Clamp(o.PlanetRingCount, 1, 6);

        // Back moons (behind planet)
        var moonCount = Math.Clamp(o.PlanetMoons, 0, 4);
        using var moonPaint = new SKPaint { IsAntialias = true };
        void DrawMoon(int i, bool back)
        {
            var orbitR = pr * (1.9f + i * 0.55f);
            var speed = 0.35 + i * 0.12;
            var phase = i * 1.7;
            var depth = Math.Sin(t * speed + phase); // >0 front
            if (back == depth > 0) return;
            var mx = cx + (float)(Math.Cos(t * speed + phase) * orbitR);
            var my = cy + (float)(Math.Sin(t * speed + phase) * orbitR * tilt);
            var mr = pr * (0.08f + i * 0.015f);
            var moonColor = Lerp(secondary, SKColors.White, 0.5);
            using var moonShader = SKShader.CreateRadialGradient(
                new SKPoint(mx - mr * 0.3f, my - mr * 0.3f), mr * 1.8f,
                [Lerp(moonColor, SKColors.White, 0.4), moonColor, Lerp(moonColor, SKColors.Black, 0.6)],
                [0f, 0.4f, 1f], SKShaderTileMode.Clamp);
            moonPaint.Shader = moonShader;
            canvas.DrawCircle(mx, my, mr, moonPaint);
            moonPaint.Shader = null;
        }
        for (var i = 0; i < moonCount; i++) DrawMoon(i, true);

        // Back rings
        using var ringBuilder = new SKPathBuilder();
        using var ringPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var ringStroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1f };
        void DrawRing(float inner, float outer, byte alpha, bool back)
        {
            var start = back ? 180f : 0f;
            var sweep = 180f;
            var outerRect = new SKRect(cx - outer, cy - outer * tilt, cx + outer, cy + outer * tilt);
            var innerRect = new SKRect(cx - inner, cy - inner * tilt, cx + inner, cy + inner * tilt);
            ringBuilder.Reset();
            ringBuilder.AddArc(outerRect, start, sweep);
            ringBuilder.ArcTo(innerRect, start + sweep, -sweep, false);
            ringBuilder.Close();
            using var ringPath = ringBuilder.Detach();
            using var ringShader = SKShader.CreateLinearGradient(
                new SKPoint(cx - outer, cy), new SKPoint(cx + outer, cy),
                [WithAlpha(secondary, (byte)(alpha * 0.3)), WithAlpha(Lerp(secondary, SKColors.White, 0.4), alpha), WithAlpha(secondary, (byte)(alpha * 0.4))],
                [0f, 0.5f, 1f], SKShaderTileMode.Clamp);
            ringPaint.Shader = ringShader;
            canvas.DrawPath(ringPath, ringPaint);
            ringPaint.Shader = null;
            ringStroke.Color = WithAlpha(secondary, (byte)(alpha * 0.5));
            canvas.DrawOval(new SKRect(cx - outer, cy - outer * tilt, cx + outer, cy + outer * tilt), ringStroke);
        }
        if (o.PlanetRings)
        {
            for (var i = 0; i < ringCount; i++)
            {
                var inner = pr * (1.35f + i * 0.18f);
                var outer = inner + pr * (0.1f + (i % 2 == 0 ? 0.05f : 0.02f));
                var alpha = (byte)(110 - i * 10);
                DrawRing(inner, outer, alpha, true);
            }
        }

        // Planet body
        var light = new SKPoint(cx - pr * 0.35f, cy - pr * 0.35f);
        using var bodyPaint = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateRadialGradient(light, pr * 1.6f,
                [Lerp(primary, SKColors.White, 0.35), primary, Lerp(primary, SKColors.Black, 0.55), Lerp(primary, SKColors.Black, 0.85)],
                [0f, 0.35f, 0.8f, 1f], SKShaderTileMode.Clamp)
        };
        canvas.DrawCircle(cx, cy, pr, bodyPaint);

        // Surface bands
        if (o.PlanetBands)
        {
            canvas.Save();
            using var clipBuilder = new SKPathBuilder();
            clipBuilder.AddCircle(cx, cy, pr);
            using var clip = clipBuilder.Detach();
            canvas.ClipPath(clip, SKClipOperation.Intersect, true);
            var rot = t * Math.Clamp(o.PlanetRotation, 0, 2) * 18;
            using var bandPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke };
            for (var i = -4; i <= 4; i++)
            {
                var yy = cy + i * pr * 0.22f;
                var wobble = (float)(Math.Sin(t * 0.4 + i * 0.7) * pr * 0.05);
                var bandW = (float)(pr * (1.15 - Math.Abs(i) * 0.12));
                bandPaint.StrokeWidth = pr * 0.08f;
                var bandColor = i % 2 == 0 ? Lerp(primary, SKColors.White, 0.18) : Lerp(primary, SKColors.Black, 0.18);
                bandPaint.Color = WithAlpha(bandColor, 70);
                _planetBandBuilder.Reset();
                _planetBandBuilder.MoveTo(cx - bandW, yy + wobble);
                _planetBandBuilder.QuadTo(cx + (float)(Math.Sin(rot * 0.02 + i) * pr * 0.2), yy - pr * 0.06f + wobble, cx + bandW, yy + wobble);
                using var bandPath = _planetBandBuilder.Detach();
                canvas.DrawPath(bandPath, bandPaint);
            }
            using var shade = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(new SKPoint(cx - pr, cy), new SKPoint(cx + pr, cy),
                    [SKColors.Transparent, SKColors.Transparent, WithAlpha(SKColors.Black, 110)],
                    [0f, 0.45f, 1f], SKShaderTileMode.Clamp)
            };
            canvas.DrawCircle(cx, cy, pr, shade);
            canvas.Restore();
        }

        // Front rings
        if (o.PlanetRings)
        {
            for (var i = 0; i < ringCount; i++)
            {
                var inner = pr * (1.35f + i * 0.18f);
                var outer = inner + pr * (0.1f + (i % 2 == 0 ? 0.05f : 0.02f));
                var alpha = (byte)(140 - i * 10);
                DrawRing(inner, outer, alpha, false);
            }
        }

        // Front moons
        for (var i = 0; i < moonCount; i++) DrawMoon(i, false);
    }

    private static float tiltSafe(double tilt) => (float)Math.Clamp(tilt, 0.1, 0.9);
    private void DrawAnalogClock(SKCanvas canvas, float cx, float cy, float radius,
        DateTime now, SaverOptions o, SKColor primary, SKColor secondary)
    {
        using var face = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Fill,
            Color = WithAlpha(ParseColor(o.BackgroundColor, SKColors.Black), 220)
        };
        using var rim = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(2, radius * 0.02f), Color = WithAlpha(primary, 200)
        };
        using var tick = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round, Color = secondary };

        canvas.DrawCircle(cx, cy, radius, face);
        canvas.DrawCircle(cx, cy, radius, rim);
        var tickCount = Math.Clamp(o.AnalogTicks, 0, 60);
        if (tickCount > 0)
        {
            var majorEvery = tickCount >= 60 ? 5 : Math.Max(1, tickCount / 12);
            for (var i = 0; i < tickCount; i++)
            {
                var angle = i * Math.PI * 2 / tickCount - Math.PI / 2;
                var major = i % majorEvery == 0;
                var inner = radius * (major ? 0.84f : 0.91f);
                tick.StrokeWidth = major ? Math.Max(2, radius * 0.02f) : Math.Max(1, radius * 0.008f);
                canvas.DrawLine(
                    cx + (float)Math.Cos(angle) * inner, cy + (float)Math.Sin(angle) * inner,
                    cx + (float)Math.Cos(angle) * radius * 0.96f, cy + (float)Math.Sin(angle) * radius * 0.96f, tick);
            }
        }
        if (o.AnalogNumerals)
        {
            using var numeralFont = new SKFont
            {
                Size = Math.Max(8, radius * 0.15f),
                Typeface = TypefaceFor(o.FontFamilyName, "123456789012")
            };
            using var numeralPaint = new SKPaint { IsAntialias = true, Color = WithAlpha(primary, 210) };
            for (var i = 1; i <= 12; i++)
            {
                var angle = i * Math.PI / 6 - Math.PI / 2;
                var nx = cx + (float)Math.Cos(angle) * radius * 0.7f;
                var ny = cy + (float)Math.Sin(angle) * radius * 0.7f;
                DrawTextWithFallback(canvas, i.ToString(CultureInfo.InvariantCulture), nx,
                    ny + numeralFont.Size * 0.35f, SKTextAlign.Center, numeralFont, numeralPaint);
            }
        }

        void Hand(double value, int units, float length, float width, SKColor color)
        {
            var angle = value / units * Math.PI * 2 - Math.PI / 2;
            using var hand = new SKPaint
            {
                IsAntialias = true, StrokeCap = SKStrokeCap.Round, Color = color, StrokeWidth = width
            };
            canvas.DrawLine(cx, cy, cx + (float)Math.Cos(angle) * length, cy + (float)Math.Sin(angle) * length, hand);
        }

        Hand(now.Hour % 12 + now.Minute / 60.0, 12, radius * 0.5f, Math.Max(3, radius * 0.035f), primary);
        var seconds = now.Second + (o.AnalogSweep ? now.Millisecond / 1000.0 : 0);
        Hand(now.Minute + seconds / 60.0, 60, radius * 0.72f, Math.Max(2, radius * 0.022f), primary);
        if (o.AnalogSecondHand)
            Hand(seconds, 60, radius * 0.84f, Math.Max(1, radius * 0.01f), secondary);
        using var dot = new SKPaint { IsAntialias = true, Color = primary };
        canvas.DrawCircle(cx, cy, Math.Max(2, radius * 0.04f), dot);
    }

    private void DrawAurora(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        DrawAmbientStars(canvas, w, h, nowMs);

        var palette = ParsePalette(o.Palette,
            [ParseColor(o.PrimaryColor, SKColors.Green), ParseColor(o.SecondaryColor, SKColors.Cyan)]);
        var bands = Math.Clamp(o.Count, 2, 16);
        var seconds = nowMs / 1000.0 * Math.Max(0.1, o.Speed);

        // 큰 스트로크에 MaskFilter를 걸면 4K CPU 래스터에서 프레임당 수백 ms가 걸린다.
        // 오로라는 부드러운 영역만 그리므로 1/4 해상도 레이어에 그린 뒤 확대해 비용을 크게 줄인다.
        var hasGlow = o.AuroraGlow > 0.01;
        var layerScale = hasGlow ? 0.25f : 1f;
        var lw = Math.Max(1, (int)Math.Round(w * layerScale));
        var lh = Math.Max(1, (int)Math.Round(h * layerScale));
        using var blur = hasGlow
            ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (4 + 18 * (float)o.AuroraGlow) * layerScale)
            : null;

        SKCanvas target;
        SKCanvas? layerCanvas = null;
        if (!hasGlow)
        {
            target = canvas;
        }
        else
        {
            if (_auroraLayer is null || _auroraLayer.Width != lw || _auroraLayer.Height != lh)
            {
                _auroraLayer?.Dispose();
                _auroraLayer = new SKBitmap(lw, lh, SKColorType.Bgra8888, SKAlphaType.Premul);
            }
            layerCanvas = new SKCanvas(_auroraLayer);
            layerCanvas.Clear(SKColors.Transparent);
            target = layerCanvas;
        }

        var amplitude = Math.Max(8 * layerScale, lh * 0.1 * o.Spread);
        var stroke = Math.Max(12f * layerScale, Math.Min(lw, lh) / (float)(bands + 2) * 1.6f);
        var step = Math.Max(2, (int)Math.Round(24 * layerScale));

        for (var b = 0; b < bands; b++)
        {
            var color = palette[b % palette.Length];
            var phase = b * 0.7;
            var baseY = (float)(lh * (0.22 + 0.56 * b / Math.Max(1, bands - 1)));
            using var shader = SKShader.CreateLinearGradient(
                new SKPoint(0, baseY - stroke), new SKPoint(0, baseY + stroke),
                [WithAlpha(color, 0), WithAlpha(color, 50), WithAlpha(color, 0)],
                SKShaderTileMode.Clamp);
            using var paint = new SKPaint
            {
                IsAntialias = true, Style = SKPaintStyle.Stroke,
                StrokeWidth = stroke, Shader = shader, MaskFilter = blur
            };
            using var builder = new SKPathBuilder();
            for (var x = 0; x <= lw + step; x += step)
            {
                var normalized = x / (double)lw;
                var wave = Math.Sin(normalized * Math.PI * 2 * (1.2 + b * 0.07) + seconds + phase) * amplitude
                    + Math.Sin(normalized * Math.PI * 5 - seconds * 0.7 + phase) * amplitude * 0.35;
                if (x == 0) builder.MoveTo(x, (float)(baseY + wave));
                else builder.LineTo(x, (float)(baseY + wave));
            }
            using var path = builder.Detach();
            target.DrawPath(path, paint);
        }

        if (o.AuroraReflection)
        {
            var horizon = (float)(lh * 0.78);
            using var reflection = new SKPaint
            {
                IsAntialias = true, Style = SKPaintStyle.Stroke,
                StrokeWidth = stroke * 0.75f, MaskFilter = blur
            };
            for (var b = 0; b < bands; b++)
            {
                var color = palette[b % palette.Length];
                var phase = b * 0.7;
                reflection.Color = WithAlpha(color, (byte)Math.Clamp(26 + o.AuroraGlow * 30, 0, 255));
                using var builder = new SKPathBuilder();
                for (var x = 0; x <= lw + step; x += step)
                {
                    var normalized = x / (double)lw;
                    var wave = Math.Sin(normalized * Math.PI * 2 * (1.2 + b * 0.07) + seconds + phase) * amplitude * 0.45
                        + Math.Sin(normalized * Math.PI * 5 - seconds * 0.7 + phase) * amplitude * 0.16;
                    var y = horizon + (float)(wave * 0.6) + (lh - horizon) * 0.08f * (b % 3);
                    if (x == 0) builder.MoveTo(x, y);
                    else builder.LineTo(x, y);
                }
                using var path = builder.Detach();
                target.DrawPath(path, reflection);
            }
        }

        if (layerCanvas is not null)
        {
            canvas.DrawBitmap(_auroraLayer!, new SKRect(0, 0, w, h),
                new SKSamplingOptions(SKFilterMode.Linear), null!);
            layerCanvas.Dispose();
        }
    }

    private void DrawAmbientStars(SKCanvas canvas, int w, int h, long nowMs)
    {
        if (_ambientStars.Count == 0) return;
        using var paint = new SKPaint { IsAntialias = true };
        var seconds = nowMs / 1000.0;
        foreach (var star in _ambientStars)
        {
            var alpha = (byte)Math.Clamp(70 + 120 * (0.5 + 0.5 * Math.Sin(seconds * 2 + star.Phase)), 0, 255);
            paint.Color = WithAlpha(SKColors.White, alpha);
            canvas.DrawCircle((float)(star.X * w), (float)(star.Y * h), (float)star.R, paint);
        }
    }

    private void DrawSnow(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        var primary = ParseColor(o.PrimaryColor, SKColors.White);
        var secondary = ParseColor(o.SecondaryColor, new SKColor(150, 190, 240));
        var speed = Math.Max(0.1, o.Speed);
        var gust = Math.Clamp(o.SnowGust, 0, 1);
        var gustWave = gust > 0 ? Math.Sin(nowMs / 1000.0 * 1.4) * gust * 0.7 : 0;
        var wind = o.SnowWind + gustWave;
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };

        foreach (var flake in _snow)
        {
            flake.Y += flake.Speed * _frameScale;
            flake.Phase += (0.012 + gust * 0.02) * o.SnowSway * _frameScale;
            flake.X += wind * 0.00012 * speed * (0.5 + flake.Depth * 0.25) * _frameScale;
            if (flake.Y > 1.1) { flake.Y = -0.1; flake.X = Next(0, 1); }
            if (flake.X < -0.05) flake.X = 1.05;
            else if (flake.X > 1.05) flake.X = -0.05;

            var x = (float)(flake.X * w + Math.Sin(flake.Phase) * flake.R * 1.5 * o.SnowSway * _scale);
            var y = (float)(flake.Y * h);
            var color = Lerp(primary, secondary, (flake.Depth - 1) / 2.0);
            paint.Color = WithAlpha(color, (byte)Math.Clamp(90 + flake.Depth * 50, 0, 255));
            DrawSnowflake(canvas, x, y, (float)(flake.R * _scale), paint, flake.Phase);
        }

        if (o.SnowAccumulate)
        {
            _snowAccum = Math.Min(1, _snowAccum + _dt * 0.05);
            var height = h * 0.15 * _snowAccum;
            if (height > 1)
            {
                var top = (float)(h - height);
                using var builder = new SKPathBuilder();
                builder.MoveTo(0, h);
                for (var x = 0; x <= w; x += 24)
                {
                    var wave = Math.Sin(x / (double)Math.Max(1, w) * Math.PI * 3 + nowMs / 5200.0) * height * 0.18;
                    builder.LineTo(x, (float)(top + wave));
                }
                builder.LineTo(w, h);
                builder.Close();
                using var path = builder.Detach();
                using var gradient = SKShader.CreateLinearGradient(
                    new SKPoint(0, top), new SKPoint(0, h),
                    [WithAlpha(primary, 190), WithAlpha(Lerp(primary, secondary, 0.5), 90)],
                    SKShaderTileMode.Clamp);
                using var snowPaint = new SKPaint { IsAntialias = true, Shader = gradient };
                canvas.DrawPath(path, snowPaint);
            }
        }
        else if (_snowAccum > 0)
        {
            _snowAccum = Math.Max(0, _snowAccum - _dt * 0.15);
        }
    }

    private static void DrawSnowflake(SKCanvas canvas, float x, float y, float r, SKPaint paint, double phase)
    {
        if (r < 3)
        {
            canvas.DrawCircle(x, y, Math.Max(0.8f, r * 0.5f), paint);
            return;
        }
        paint.StrokeWidth = Math.Max(1, r * 0.16f);
        for (var i = 0; i < 6; i++)
        {
            var angle = i * Math.PI / 3 + phase * 0.12;
            var dx = (float)Math.Cos(angle);
            var dy = (float)Math.Sin(angle);
            canvas.DrawLine(x, y, x + dx * r, y + dy * r, paint);
            var bx = x + dx * r * 0.65f;
            var by = y + dy * r * 0.65f;
            foreach (var side in new[] { 1, -1 })
            {
                var branch = angle + side * Math.PI / 4;
                canvas.DrawLine(bx, by, bx + (float)Math.Cos(branch) * r * 0.25f,
                    by + (float)Math.Sin(branch) * r * 0.25f, paint);
            }
        }
    }

    private void DrawFireworks(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        var dt = _dt;
        // speed가 비정상적으로 크면 interval이 0으로 수렴해 아래 루프가 끝나지 않는다.
        var speed = double.IsFinite(o.Speed) ? Math.Clamp(o.Speed, 0.1, 10) : 1.0;
        var palette = ParsePalette(o.Palette, [SKColors.Gold, SKColors.DeepPink, SKColors.Cyan]);
        var launchInterval = double.IsFinite(o.LaunchInterval) ? o.LaunchInterval : 1.2;
        var interval = Math.Max(0.2, launchInterval) / speed;

        _launchTimer += dt;
        // 프레임당 발사 횟수를 제한해 비정 간격에서도 UI 스레드가 멈추지 않게 한다.
        for (var launched = 0; _launchTimer >= interval && launched < 16; launched++)
        {
            _launchTimer -= interval;
            LaunchRocket(w, h, palette, speed);
        }
        if (_launchTimer > 1.0) _launchTimer = 0;

        if (o.FireworkFinale)
        {
            _finaleTimer += dt;
            var finaleInterval = Math.Max(2.5, 9.0 - speed * 1.5);
            if (_finaleTimer >= finaleInterval)
            {
                _finaleTimer = 0;
                for (var i = 0; i < 7; i++)
                    _pendingBursts.Add(new PendingBurst
                    {
                        X = Next(0.14, 0.86) * w,
                        Y = Next(0.12, 0.42) * h,
                        Delay = i * 0.13,
                        Color = palette[_random.Next(palette.Length)]
                    });
            }
        }

        for (var i = _pendingBursts.Count - 1; i >= 0; i--)
        {
            var burst = _pendingBursts[i];
            burst.Delay -= dt;
            if (burst.Delay > 0) continue;
            ExplodeAt(burst.X, burst.Y, burst.Color, o, palette, speed, true);
            _pendingBursts.RemoveAt(i);
        }
        if (_pendingBursts.Count > 64) _pendingBursts.RemoveRange(0, _pendingBursts.Count - 64);

        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4 * (float)_scale);
        using var glow = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round, MaskFilter = blur };

        for (var i = _rockets.Count - 1; i >= 0; i--)
        {
            var rocket = _rockets[i];
            var oldY = rocket.Y;
            rocket.Y += rocket.VY * dt;
            paint.Color = rocket.Color;
            paint.StrokeWidth = 2.5f * (float)_scale;
            canvas.DrawLine((float)rocket.X, (float)oldY + 6 * (float)_scale,
                (float)rocket.X, (float)rocket.Y, paint);
            if (rocket.Y <= rocket.TargetY)
            {
                ExplodeAt(rocket.X, rocket.Y, rocket.Color, o, palette, speed, true);
                _rockets.RemoveAt(i);
            }
        }

        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            var spark = _sparks[i];
            var oldX = spark.X;
            var oldY = spark.Y;
            spark.VY += o.FireworksGravity * h * 3 * dt * spark.Gravity;
            var drag = Math.Max(0, 1 - 0.8 * dt);
            spark.VX *= drag;
            spark.VY *= drag;
            spark.X += spark.VX * dt;
            spark.Y += spark.VY * dt;
            spark.Life -= dt;
            if (spark.Life <= 0)
            {
                _sparks.RemoveAt(i);
                continue;
            }
            var ratio = spark.Life / spark.MaxLife;
            var alpha = (byte)Math.Clamp(255 * ratio, 0, 255);
            glow.Color = WithAlpha(spark.Color, (byte)(alpha * 0.5));
            glow.StrokeWidth = 5f * (float)spark.Width * (float)_scale;
            canvas.DrawLine((float)oldX, (float)oldY, (float)spark.X, (float)spark.Y, glow);
            paint.Color = WithAlpha(spark.Color, alpha);
            paint.StrokeWidth = Math.Max(1, 2.2f * (float)ratio * (float)spark.Width * (float)_scale);
            canvas.DrawLine((float)oldX, (float)oldY, (float)spark.X, (float)spark.Y, paint);
        }
    }

    private void LaunchRocket(int w, int h, SKColor[] palette, double speed)
    {
        var targetY = h * Next(0.12, 0.45);
        _rockets.Add(new Rocket
        {
            X = Next(w * 0.1, w * 0.9), Y = h + 8,
            VY = -(h - targetY) * Next(0.9, 1.3) * speed,
            TargetY = targetY,
            Color = palette[_random.Next(palette.Length)]
        });
    }

    private void ExplodeAt(double x, double y, SKColor color, SaverOptions o,
        SKColor[] palette, double speed, bool allowSecondary)
    {
        var shape = (o.FireworkShape ?? "peony").ToLowerInvariant();
        var count = Math.Clamp(o.BurstParticles, 10, 500);
        if (shape == "palm") count = Math.Max(10, count / 2);
        var ringSpeed = Next(140, 200) * speed * _scale;
        for (var i = 0; i < count; i++)
        {
            var angle = i / (double)count * Math.PI * 2 + Next(-0.08, 0.08);
            var velocity = shape switch
            {
                "ring" => ringSpeed,
                "willow" => Next(55, 150) * speed * _scale * Next(0.8, 1.2),
                "palm" => Next(120, 260) * speed * _scale,
                _ => Next(70, 230) * speed * _scale * Next(0.6, 1.4)
            };
            var life = shape switch
            {
                "willow" => Next(1.4, 2.6),
                "palm" => Next(1.0, 1.9),
                _ => Next(0.7, 1.8)
            };
            var sparkColor = i % 7 == 0 ? SKColors.White
                : (shape == "ring" ? color : palette[_random.Next(palette.Length)]);
            _sparks.Add(new Spark
            {
                X = x, Y = y,
                VX = Math.Cos(angle) * velocity, VY = Math.Sin(angle) * velocity,
                Life = life, MaxLife = life,
                Width = shape == "palm" ? 1.7 : shape == "willow" ? 1.2 : 1,
                Gravity = shape == "willow" ? 1.9 : shape == "palm" ? 1.3 : 1,
                Color = sparkColor
            });
        }
        if (_sparks.Count > 3000) _sparks.RemoveRange(0, _sparks.Count - 3000);

        // 2차 폭발은 예약만 해 두어 한 프레임에 수천 개가 몰리지 않게 한다.
        if (!allowSecondary || !o.FireworkSecondary) return;
        _pendingBursts.Add(new PendingBurst
        {
            X = x + Next(-_width * 0.035, _width * 0.035),
            Y = y + Next(-_height * 0.02, _height * 0.02),
            Delay = Next(0.16, 0.3),
            Color = palette[(_random.Next(palette.Length) + 1) % palette.Length]
        });
    }

    private static SKBitmap BuildBubbleSprite(SKColor color, double highlight)
    {
        const int size = 128;
        var center = size / 2f;
        var radius = size / 2f - 2;
        var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var gradient = SKShader.CreateRadialGradient(
            new SKPoint(center, center), radius,
            [WithAlpha(color, 0), WithAlpha(color, 22), WithAlpha(color, 120), WithAlpha(color, 30)],
            [0f, 0.6f, 0.92f, 1f], SKShaderTileMode.Clamp);
        using var fill = new SKPaint { IsAntialias = true, Shader = gradient };
        canvas.DrawCircle(center, center, radius, fill);
        using var rim = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3,
            Color = WithAlpha(SKColors.White, (byte)Math.Clamp(255 * highlight, 0, 255))
        };
        canvas.DrawCircle(center, center, radius - 2, rim);
        if (highlight > 0.01)
        {
            using var shine = new SKPaint
            {
                IsAntialias = true,
                Color = WithAlpha(SKColors.White, (byte)Math.Clamp(220 * highlight, 0, 255))
            };
            canvas.DrawOval(new SKRect(center - radius * 0.42f, center - radius * 0.55f,
                center - radius * 0.08f, center - radius * 0.28f), shine);
        }
        return bitmap;
    }

    private SKBitmap BuildNebula(int w, int h, SaverOptions o)
    {
        var bitmap = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(ParseColor(o.BackgroundColor, SKColors.Black));
        var radius = Math.Max(w, h) * 0.55f;
        using var first = SKShader.CreateRadialGradient(
            new SKPoint(w * 0.3f, h * 0.32f), radius,
            [WithAlpha(ParseColor(o.SecondaryColor, SKColors.Cyan), 95),
             WithAlpha(ParseColor(o.SecondaryColor, SKColors.Cyan), 25),
             WithAlpha(ParseColor(o.SecondaryColor, SKColors.Cyan), 0)],
            SKShaderTileMode.Clamp);
        using (var paint = new SKPaint { Shader = first }) canvas.DrawRect(0, 0, w, h, paint);
        using var second = SKShader.CreateRadialGradient(
            new SKPoint(w * 0.75f, h * 0.68f), radius * 0.8f,
            [WithAlpha(ParseColor(o.PrimaryColor, SKColors.White), 60),
             WithAlpha(ParseColor(o.PrimaryColor, SKColors.White), 0)],
            SKShaderTileMode.Clamp);
        using (var paint = new SKPaint { Shader = second }) canvas.DrawRect(0, 0, w, h, paint);
        return bitmap;
    }

    private SKBitmap BuildSnowGradient(int w, int h, SaverOptions o)
    {
        var bitmap = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        var background = ParseColor(o.BackgroundColor, SKColors.Black);
        var tint = Lerp(background, ParseColor(o.SecondaryColor, new SKColor(140, 180, 230)), 0.28);
        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0), new SKPoint(0, h), [background, tint], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, w, h, paint);
        return bitmap;
    }

    private SKBitmap BuildAuroraBackground(int w, int h, SaverOptions o)
    {
        var bitmap = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        var background = ParseColor(o.BackgroundColor, SKColors.Black);
        var tint = Lerp(background, ParseColor(o.PrimaryColor, SKColors.Green), 0.16);
        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0), new SKPoint(0, h), [tint, background], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, w, h, paint);
        return bitmap;
    }

    private static SKColor[] ParsePalette(string? value, SKColor[] fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var colors = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(c => TryParseColor(c, out _))
            .Select(c => ParseColor(c, SKColors.White))
            .ToArray();
        return colors.Length == 0 ? fallback : colors;
    }

    /// <summary>
    /// 글자색이 배경과 너무 비슷하면 대비비를 최소 3:1까지 끌어올린다.
    /// 저장된 옵션은 바꾸지 않고 렌더링할 때만 밝은 쪽 또는 어두운 쪽으로 보정한다.
    /// </summary>
    internal static SKColor EnsureTextContrast(SKColor foreground, SKColor background, double minimumRatio = 3.0)
    {
        if (ContrastRatio(foreground, background) >= minimumRatio) return foreground;
        var target = ContrastRatio(SKColors.White, background) >= ContrastRatio(SKColors.Black, background)
            ? SKColors.White
            : SKColors.Black;
        for (var step = 1; step <= 20; step++)
        {
            var blended = WithAlpha(Lerp(foreground, target, step / 20.0), foreground.Alpha);
            if (ContrastRatio(blended, background) >= minimumRatio) return blended;
        }
        return WithAlpha(target, foreground.Alpha);
    }

    internal static double ContrastRatio(SKColor first, SKColor second)
    {
        var lighter = Math.Max(RelativeLuminance(first), RelativeLuminance(second));
        var darker = Math.Min(RelativeLuminance(first), RelativeLuminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(SKColor color)
    {
        static double Channel(byte value)
        {
            var scaled = value / 255.0;
            return scaled <= 0.03928 ? scaled / 12.92 : Math.Pow((scaled + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.Red) + 0.7152 * Channel(color.Green) + 0.0722 * Channel(color.Blue);
    }

    private static SKColor Lerp(SKColor a, SKColor b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new SKColor(
            (byte)(a.Red + (b.Red - a.Red) * t),
            (byte)(a.Green + (b.Green - a.Green) * t),
            (byte)(a.Blue + (b.Blue - a.Blue) * t),
            (byte)(a.Alpha + (b.Alpha - a.Alpha) * t));
    }

    private void DrawWatermark(SKCanvas canvas, int w, int h, SaverOptions o)
    {
        var position = (o.WatermarkPosition ?? string.Empty).Trim().ToLowerInvariant();
        if (position.Length == 0 || position == "none") return;

        var text = (o.WatermarkText ?? string.Empty)
            .Replace('|', ' ')
            .ReplaceLineEndings(" ")
            .Trim();
        var hasText = !string.IsNullOrWhiteSpace(text);
        var hasImage = _watermarkBitmap is not null;
        if (!hasText && !hasImage) return;

        var opacity = Math.Clamp(o.WatermarkOpacity, 0, 1);
        if (opacity <= 0.01) return;

        var margin = Math.Clamp(o.WatermarkMargin, 0, 120) * (float)_scale;
        var isLeft = position.Contains("left", StringComparison.Ordinal);
        var isRight = position.Contains("right", StringComparison.Ordinal);
        var align = isLeft ? SKTextAlign.Left
            : isRight ? SKTextAlign.Right
            : SKTextAlign.Center;

        var imageWidth = 0f;
        var imageHeight = 0f;
        if (hasImage)
        {
            var desiredWidth = (float)(w * Math.Clamp(o.WatermarkImageScale, 0.05, 0.6));
            var scale = desiredWidth / Math.Max(1, _watermarkBitmap!.Width);
            imageWidth = desiredWidth;
            imageHeight = (float)(_watermarkBitmap.Height * scale);
            var maxHeight = h * 0.5f;
            if (imageHeight > maxHeight)
            {
                var shrink = maxHeight / imageHeight;
                imageWidth *= shrink;
                imageHeight *= shrink;
            }
        }

        using var font = hasText
            ? new SKFont
            {
                Typeface = TypefaceFor(
                    string.IsNullOrWhiteSpace(o.WatermarkFontFamily) ? o.FontFamilyName : o.WatermarkFontFamily,
                    text + "가나다"),
                Size = Math.Clamp(o.WatermarkFontSize, 12, 96) * (float)_scale,
                Embolden = o.WatermarkBold,
                SkewX = o.WatermarkItalic ? -0.25f : 0f
            }
            : null;
        if (hasText)
        {
            while (font!.Size > 8 && font.MeasureText(text) > w * 0.82f)
                font.Size *= 0.92f;
        }

        var gap = hasImage && hasText ? Math.Max(6f, 10f * (float)_scale) : 0f;
        var textHeight = hasText ? font!.Size * 1.25f : 0f;
        var totalHeight = imageHeight + gap + textHeight;
        var currentY = position.StartsWith("top", StringComparison.Ordinal)
            ? margin
            : position.StartsWith("bottom", StringComparison.Ordinal)
                ? h - margin - totalHeight
                : (h - totalHeight) / 2f;

        // 회전이 있으면 워터마크 블록 전체를 중심 기준으로 돌린다.
        var rotation = Math.Clamp(o.WatermarkRotation, -45, 45);
        var rotated = rotation != 0;
        if (rotated)
        {
            var blockWidth = Math.Max(imageWidth, hasText ? font!.MeasureText(text) : 0f);
            var centerX = isLeft ? margin + blockWidth / 2f
                : isRight ? w - margin - blockWidth / 2f
                : w / 2f;
            var centerY = currentY + totalHeight / 2f;
            canvas.Save();
            canvas.Translate(centerX, centerY);
            canvas.RotateDegrees(rotation);
            canvas.Translate(-centerX, -centerY);
        }

        if (hasImage)
        {
            var x = isLeft ? margin : isRight ? w - margin - imageWidth : (w - imageWidth) / 2f;
            using var imagePaint = new SKPaint
            {
                IsAntialias = true,
                Color = WithAlpha(SKColors.White, (byte)Math.Round(opacity * 255))
            };
            canvas.DrawBitmap(_watermarkBitmap!,
                new SKRect(x, currentY, x + imageWidth, currentY + imageHeight), Sampling, imagePaint);
            currentY += imageHeight + gap;
        }

        if (hasText)
        {
            var textX = isLeft ? margin : isRight ? w - margin : w / 2f;
            var baseline = currentY + font!.Size * 0.95f;
            var color = EnsureTextContrast(
                ParseColor(o.WatermarkColor, SKColors.White),
                ParseColor(o.BackgroundColor, SKColors.Black));
            var alpha = (byte)Math.Round(opacity * 255);
            using var shadow = new SKPaint
            {
                IsAntialias = true,
                Color = WithAlpha(SKColors.Black, (byte)Math.Round(opacity * 160))
            };
            using var paint = new SKPaint
            {
                IsAntialias = true,
                Color = WithAlpha(color, alpha)
            };
            var offset = Math.Max(1f, 2f * (float)_scale);
            if (o.WatermarkShadow)
                DrawTextWithFallback(canvas, text, textX + offset, baseline + offset, align, font, shadow);
            DrawTextWithFallback(canvas, text, textX, baseline, align, font, paint);
        }

        if (rotated) canvas.Restore();
    }

    private void DrawCenteredMessage(SKCanvas canvas, int w, int h, string message, SaverOptions o)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Color = EnsureTextContrast(ParseColor(o.PrimaryColor, SKColors.White),
                ParseColor(o.BackgroundColor, SKColors.Black))
        };
        using var font = new SKFont
        {
            Size = Math.Max(14, Math.Min(w, h) / 28f),
            Typeface = TypefaceFor("Malgun Gothic", message + "가나다")
        };
        DrawTextWithFallback(canvas, message, w / 2f, h / 2f, SKTextAlign.Center, font, paint);
    }

    private void Fade(SKCanvas canvas, int w, int h, SaverOptions o)
    {
        var bg = ParseColor(o.BackgroundColor, SKColors.Black);
        var alpha = (byte)Math.Clamp(o.Trail * 255, 1, 255);
        if (_background is not null && _background.Width == w && _background.Height == h)
        {
            using var filter = SKColorFilter.CreateBlendMode(new SKColor(255, 255, 255, alpha), SKBlendMode.Modulate);
            using var paint = new SKPaint { ColorFilter = filter };
            // 성운은 2x2로 이어 붙여 화면 밖 경계 없이 흐르게 한다.
            // 반복 셰이더는 4K CPU 래스터에서 프레임당 수십 밀리초가 걸려 일반 비트맵 블릿으로 대체한다.
            if (_template == Templates.Starfield && (_driftX > 0.0001 || _driftY > 0.0001))
            {
                var offsetX = (float)(_driftX * w);
                var offsetY = (float)(_driftY * h);
                var sampling = new SKSamplingOptions(SKFilterMode.Nearest);
                canvas.DrawBitmap(_background, new SKRect(offsetX - w, offsetY - h, offsetX, offsetY), sampling, paint);
                canvas.DrawBitmap(_background, new SKRect(offsetX, offsetY - h, offsetX + w, offsetY), sampling, paint);
                canvas.DrawBitmap(_background, new SKRect(offsetX - w, offsetY, offsetX, offsetY + h), sampling, paint);
                canvas.DrawBitmap(_background, new SKRect(offsetX, offsetY, offsetX + w, offsetY + h), sampling, paint);
            }
            else
            {
                canvas.DrawBitmap(_background, 0, 0, Sampling, paint);
            }
        }
        else
        {
            using var paint = new SKPaint { Style = SKPaintStyle.Fill, Color = WithAlpha(bg, alpha) };
            canvas.DrawRect(0, 0, w, h, paint);
        }
    }

    /// <summary>선택한 글꼴에 sample의 글자가 없으면 시스템 대체 글꼴을 사용한다.</summary>
    private SKTypeface? TypefaceFor(string family, string sample = "")
    {
        var typeface = ResolveFamily(family);
        if (typeface is null || string.IsNullOrEmpty(sample)) return typeface;

        using var probe = new SKFont(typeface);
        if (probe.ContainsGlyphs(sample)) return typeface;

        foreach (var ch in sample)
        {
            if (probe.ContainsGlyph(ch)) continue;
            var fallback = FallbackFor(ch);
            if (fallback is not null) return fallback;
        }
        return typeface;
    }

    private SKTypeface? ResolveFamily(string family)
    {
        if (string.IsNullOrWhiteSpace(family)) return null;
        if (_fonts.TryGetValue(family, out var cached)) return cached;
        SKTypeface? typeface = null;
        try { typeface = SKTypeface.FromFamilyName(family); } catch { /* ignore */ }
        // 현지화된 글꼴 이름(예: "맑은 고딕")도 처리할 수 있도록 매칭을 시도한다.
        if (typeface is null)
        {
            try { typeface = SKFontManager.Default.MatchFamily(family); } catch { /* ignore */ }
        }
        _fonts[family] = typeface;
        return typeface;
    }

    private SKTypeface? FallbackFor(char ch)
    {
        if (_fallbackFonts.TryGetValue(ch, out var cached)) return cached;
        SKTypeface? typeface = null;
        try
        {
            typeface = SKFontManager.Default.MatchCharacter(ch)
                ?? SKFontManager.Default.MatchFamily("Malgun Gothic");
        }
        catch { /* ignore */ }
        _fallbackFonts[ch] = typeface;
        return typeface;
    }

    private static SKRect FitRect(int imageWidth, int imageHeight, int width, int height, string mode)
    {
        var scale = mode switch
        {
            "cover" => Math.Max(width / (double)imageWidth, height / (double)imageHeight),
            "stretch" => 0,
            _ => Math.Min(width / (double)imageWidth, height / (double)imageHeight)
        };
        var dw = scale == 0 ? width : imageWidth * scale;
        var dh = scale == 0 ? height : imageHeight * scale;
        return new SKRect((float)((width - dw) / 2), (float)((height - dh) / 2),
            (float)((width + dw) / 2), (float)((height + dh) / 2));
    }

    private static SKColor ParseColor(string? hex, SKColor fallback) =>
        TryParseColor(hex, out var color) ? color : fallback;

    private static bool TryParseColor(string? hex, out SKColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        try
        {
            var value = hex.Trim().TrimStart('#');
            if (value.Length == 6) value = "FF" + value;
            if (value.Length != 8) return false;
            color = new SKColor(
                Convert.ToByte(value.Substring(2, 2), 16),
                Convert.ToByte(value.Substring(4, 2), 16),
                Convert.ToByte(value.Substring(6, 2), 16),
                Convert.ToByte(value.Substring(0, 2), 16));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static SKColor WithAlpha(SKColor color, byte alpha) => new(color.Red, color.Green, color.Blue, alpha);

    private double Next(double min, double max) => min + _random.NextDouble() * (max - min);

    private sealed class GifPlayer : IDisposable
    {
        private Stream? _stream; // 애니메이션 GIF는 디코딩 중에도 원본 스트림이 열려 있어야 한다.
        private SKCodec? _codec;
        private SKBitmap? _frame;
        private int[] _durations = [];
        private int _index;
        private long _frameStart;
        private bool _decoded;

        public bool HasFrames => _codec is not null && _codec.FrameCount > 0;
        public int Width => _frame?.Width ?? _codec?.Info.Width ?? 1;
        public int Height => _frame?.Height ?? _codec?.Info.Height ?? 1;

        public SKBitmap? CurrentBitmap
        {
            get
            {
                if (!_decoded) Decode();
                return _frame;
            }
        }

        public void Load(string path, long now)
        {
            Dispose();
            try
            {
                _stream = File.OpenRead(path);
                _codec = SKCodec.Create(_stream);
                if (_codec is null) return;
                _durations = Enumerable.Range(0, Math.Max(1, _codec.FrameCount))
                    .Select(i => i < _codec.FrameInfo.Length && _codec.FrameInfo[i].Duration > 0
                        ? _codec.FrameInfo[i].Duration : 100)
                    .ToArray();
                _frame = new SKBitmap(new SKImageInfo(_codec.Info.Width, _codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
                _index = 0;
                _frameStart = now;
                _decoded = false;
            }
            catch
            {
                Dispose();
            }
        }

        /// <summary>미리 읽어 둔 플레이어를 실제로 보여줄 때 처음 프레임부터 다시 시작한다.</summary>
        public void Restart(long now)
        {
            _index = 0;
            _frameStart = now;
            _decoded = false;
        }

        /// <summary>프레임을 진행하고, 마지막 프레임을 지나 되감겼으면 true를 돌려준다.</summary>
        public bool Update(long now, bool loop, double fps)
        {
            if (_codec is null || _frame is null || _durations.Length == 0) return false;
            var wrapped = false;
            for (var guard = 0; guard < 240 && now - _frameStart >= Duration(fps); guard++)
            {
                _frameStart += Duration(fps);
                _index++;
                if (_index >= _durations.Length)
                {
                    if (loop)
                    {
                        _index = 0;
                        wrapped = true;
                    }
                    else
                    {
                        _index = _durations.Length - 1;
                        break;
                    }
                }
                _decoded = false;
            }
            return wrapped;
        }

        private int Duration(double fps) => fps > 0
            ? Math.Max(20, (int)(1000.0 / Math.Clamp(fps, 1, 60)))
            : Math.Max(20, _durations[Math.Clamp(_index, 0, Math.Max(0, _durations.Length - 1))]);

        private void Decode()
        {
            if (_codec is null || _frame is null) return;
            _decoded = true;
            try
            {
                _codec.GetPixels(_frame.Info, _frame.GetPixels(), new SKCodecOptions(_index));
            }
            catch
            {
                // 프레임 디코딩 실패 시 이전 프레임을 유지한다.
            }
        }

        public void Dispose()
        {
            _codec?.Dispose();
            _codec = null;
            _frame?.Dispose();
            _frame = null;
            _stream?.Dispose();
            _stream = null;
            _durations = [];
            _decoded = false;
        }
    }
}
