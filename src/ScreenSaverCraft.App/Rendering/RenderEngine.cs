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
    private readonly Random _random = new();

    private readonly List<Star> _stars = [];
    private readonly List<Bubble> _bubbles = [];
    private readonly List<MatrixColumn> _columns = [];
    private readonly List<Particle> _particles = [];
    private readonly List<Snowflake> _snow = [];
    private readonly List<Rocket> _rockets = [];
    private readonly List<Spark> _sparks = [];
    private readonly List<AmbientStar> _ambientStars = [];
    private readonly List<Ripple> _ripples = [];
    private readonly List<string> _gifPaths = [];
    private readonly List<int> _playlist = [];
    private readonly List<SKBitmap> _images = [];
    private readonly List<Mesh3D> _threeDModels = [];
    private readonly List<Vec3> _threeDPoints = [];
    private readonly List<SKBitmap> _threeDGlowSprites = [];
    private string _threeDKind = "torus";
    private SKBitmap? _background;
    private SKBitmap? _bubbleSpriteA;
    private SKBitmap? _bubbleSpriteB;
    private int _slideIndex;
    private long _slideStart;
    private long _lastNow;
    private double _launchTimer;
    private readonly GifPlayer _gif = new();
    private readonly Dictionary<string, SKTypeface?> _fonts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<char, SKTypeface?> _fallbackFonts = [];

    private sealed class Star { public double X, Y, Z; }
    private sealed class Bubble
    {
        public double X, Y, R, Speed, Phase, Life, MaxLife;
        public bool UseSecondary;
    }
    private sealed class Ripple { public double X, Y, R, Alpha; }
    private sealed class MatrixColumn { public int Index; public double Y, Speed; }
    private sealed class Particle
    {
        public double X, Y, OldX, OldY, VX, VY, Life, MaxLife;
        public double Phase, BaseX, BaseY, AmpX, AmpY;
        public SKColor StartColor, EndColor;
    }
    private sealed class Snowflake { public double X, Y, R, Speed, Phase; public int Depth; }
    private sealed class Rocket { public double X, Y, VY, TargetY; public SKColor Color; }
    private sealed class Spark { public double X, Y, VX, VY, Life, MaxLife; public SKColor Color; }
    private sealed class AmbientStar { public double X, Y, R, Phase; }

    public void Reset()
    {
        _template = string.Empty;
        _mediaSignature = string.Empty;
        _stateSignature = string.Empty;
    }

    public void Render(SKCanvas canvas, int width, int height, SaverOptions options, long nowMs)
    {
        var signature = string.Join("|", options.MediaFiles ?? []);
        var state = StateSignature(options);
        if (_template != options.Template || _mediaSignature != signature || _stateSignature != state ||
            _width != width || _height != height)
        {
            ResetState(width, height, options, signature);
        }

        switch (options.Template)
        {
            case Templates.Starfield: DrawStarfield(canvas, width, height, options, nowMs); break;
            case Templates.Bubbles: DrawBubbles(canvas, width, height, options, nowMs); break;
            case Templates.Matrix: DrawMatrix(canvas, width, height, options, nowMs); break;
            case Templates.Particles: DrawParticles(canvas, width, height, options, nowMs); break;
            case Templates.Slideshow: DrawSlideshow(canvas, width, height, options, nowMs); break;
            case Templates.Video: DrawVideoTemplate(canvas, width, height, options, nowMs); break;
            case Templates.ClockText: DrawClockText(canvas, width, height, options, nowMs); break;
            case Templates.Aurora: DrawAurora(canvas, width, height, options, nowMs); break;
            case Templates.Snow: DrawSnow(canvas, width, height, options, nowMs); break;
            case Templates.Fireworks: DrawFireworks(canvas, width, height, options, nowMs); break;
            case Templates.AiArt: DrawAiArt(canvas, width, height, options, nowMs); break;
            case Templates.ThreeDShape: DrawThreeDShape(canvas, width, height, options, nowMs); break;
            case Templates.ThreeDGalaxy: DrawThreeDGalaxy(canvas, width, height, options, nowMs); break;
            case Templates.ThreeDParticles: DrawThreeDParticles(canvas, width, height, options, nowMs); break;
            default: canvas.Clear(ParseColor(options.BackgroundColor, SKColors.Black)); break;
        }
        _lastNow = nowMs;
    }

    /// <summary>창이 닫힐 때 캐시된 SkiaSharp 리소스를 즉시 해제한다. 해제 후에도 Reset하면 다시 사용할 수 있다.</summary>
    public void Dispose()
    {
        _background?.Dispose();
        _background = null;
        _bubbleSpriteA?.Dispose();
        _bubbleSpriteB?.Dispose();
        _bubbleSpriteA = _bubbleSpriteB = null;
        foreach (var sprite in _threeDGlowSprites) sprite.Dispose();
        _threeDGlowSprites.Clear();
        foreach (var image in _images) image.Dispose();
        _images.Clear();
        _gif.Dispose();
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
        o.BubbleLife, o.BubblePop, o.Shuffle, o.KenBurns, o.Transition,
        o.BackgroundColor, o.Palette, o.Nebula, o.SnowGradient, o.AuroraStars,
        o.ThreeDModel, o.ThreeDMode, o.ThreeDModelCount, o.ThreeDCameraDistance,
        o.ThreeDTilt, o.ThreeDGlow, o.ThreeDOrbit, o.ThreeDArms, o.ThreeDParticleMode,
        o.PrimaryColor, o.SecondaryColor);

    private void ResetState(int width, int height, SaverOptions o, string signature)
    {
        _template = o.Template;
        _mediaSignature = signature;
        _stateSignature = StateSignature(o);
        _width = width;
        _height = height;
        _lastNow = Environment.TickCount64;
        _launchTimer = 0;

        var count = Math.Clamp(o.Count, 0, MaxParticleCount);
        _stars.Clear();
        for (var i = 0; i < count; i++)
            _stars.Add(new Star { X = Next(-1, 1), Y = Next(-1, 1), Z = Next(0.05, 1) });

        _bubbles.Clear();
        for (var i = 0; i < count; i++)
            _bubbles.Add(NewBubble(o, true));

        _columns.Clear();
        var cell = Math.Max(8, o.Size * 2);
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
        _gif.Dispose();
        _gifPaths.Clear();
        _playlist.Clear();
        _slideIndex = 0;
        _slideStart = Environment.TickCount64;

        foreach (var asset in o.MediaFiles)
        {
            var path = ProjectStore.ResolveMedia(asset);
            if (path is null) continue;
            try
            {
                if (Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase))
                    _gifPaths.Add(path);
                else
                {
                    var bitmap = SKBitmap.Decode(path);
                    if (bitmap is not null) _images.Add(bitmap);
                }
            }
            catch
            {
                // 손상된 미디어는 무시하고 나머지로 계속 진행한다.
            }
        }

        if (o.Shuffle) ShuffleList(_gifPaths);
        if (_gifPaths.Count > 0) _gif.Load(_gifPaths[0]);
        for (var i = 0; i < _images.Count; i++) _playlist.Add(i);
        if (o.Shuffle) ShuffleList(_playlist);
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
        var radius = Math.Max(2, Next(o.Size, o.Size * 4));
        var life = Math.Max(2, o.BubbleLife) * Next(0.7, 1.3) / Math.Max(0.1, o.Speed);
        return new Bubble
        {
            X = Next(0, 1),
            Y = anywhere ? Next(0, 1) : 1.1,
            R = radius,
            Speed = Next(0.00015, 0.0006) * Math.Max(0.1, o.Speed),
            Phase = Next(0, Math.PI * 2),
            Life = anywhere ? Next(0, life) : life,
            MaxLife = life,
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
        Fade(canvas, w, h, o);
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        var primary = ParseColor(o.PrimaryColor, SKColors.White);
        var secondary = ParseColor(o.SecondaryColor, SKColors.Cyan);
        var speed = Math.Max(0.1, o.Speed);
        var seconds = nowMs / 1000.0;

        foreach (var star in _stars)
        {
            var step = 0.02 * speed;
            var previousZ = Math.Min(1.0, star.Z + step);
            var cx = w / 2.0 + star.X / star.Z * w * 0.45 * o.Spread;
            var cy = h / 2.0 + star.Y / star.Z * h * 0.45 * o.Spread;
            var px = w / 2.0 + star.X / previousZ * w * 0.45 * o.Spread;
            var py = h / 2.0 + star.Y / previousZ * h * 0.45 * o.Spread;

            var twinkle = 1 - o.Twinkle * 0.5 * (1 + Math.Sin(seconds * 3 + star.X * 12));
            paint.Color = WithAlpha(star.Z > 0.7 ? primary : secondary, (byte)Math.Clamp(255 * twinkle, 0, 255));
            paint.StrokeWidth = (float)Math.Clamp((1 - star.Z) * o.Size, 0.6, 14);
            canvas.DrawLine((float)px, (float)py, (float)cx, (float)cy, paint);

            star.Z -= 0.0015 * speed;
            if (star.Z <= 0.02 || cx < -50 || cx > w + 50 || cy < -50 || cy > h + 50)
            {
                star.X = Next(-1, 1);
                star.Y = Next(-1, 1);
                star.Z = 1;
            }
        }
    }

    private void DrawBubbles(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        var dt = Math.Clamp((nowMs - _lastNow) / 1000.0, 0, 0.1);
        var speed = Math.Max(0.1, o.Speed);

        foreach (var bubble in _bubbles)
        {
            bubble.Y -= bubble.Speed;
            bubble.Phase += 0.02 * speed;
            bubble.Life -= dt * speed;
            var x = bubble.X * w + Math.Sin(bubble.Phase) * 18 * o.Spread;
            var y = bubble.Y * h;
            var r = bubble.R;
            var sprite = bubble.UseSecondary ? _bubbleSpriteB : _bubbleSpriteA;
            if (sprite is not null)
            {
                canvas.DrawBitmap(sprite,
                    new SKRect((float)(x - r), (float)(y - r), (float)(x + r), (float)(y + r)), Sampling, null!);
            }

            if (bubble.Life <= 0 || bubble.Y < -0.1)
            {
                if (o.BubblePop && bubble.Y > 0)
                    _ripples.Add(new Ripple { X = x, Y = y, R = r, Alpha = 210 });
                var replacement = NewBubble(o, false);
                bubble.X = replacement.X; bubble.Y = replacement.Y; bubble.R = replacement.R;
                bubble.Speed = replacement.Speed; bubble.Phase = replacement.Phase;
                bubble.Life = replacement.Life; bubble.MaxLife = replacement.MaxLife;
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
                ripple.R += 90 * dt;
                ripple.Alpha -= 260 * dt;
                if (ripple.Alpha <= 0)
                {
                    _ripples.RemoveAt(i);
                    continue;
                }
                ripplePaint.Color = WithAlpha(ParseColor(o.PrimaryColor, SKColors.White), (byte)ripple.Alpha);
                ripplePaint.StrokeWidth = Math.Max(1, 3f * (float)(ripple.Alpha / 210));
                canvas.DrawCircle((float)ripple.X, (float)ripple.Y, (float)ripple.R, ripplePaint);
            }
        }
    }

    private void DrawMatrix(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        var cell = Math.Max(8, o.Size * 2);
        var rows = h / cell + 3;
        var chars = string.IsNullOrEmpty(o.MatrixCharacters) ? "01" : o.MatrixCharacters;
        var tail = Math.Max(3, Math.Min(rows, (int)(12 * o.Spread)));
        var primary = ParseColor(o.PrimaryColor, SKColors.White);
        var secondary = ParseColor(o.SecondaryColor, SKColors.Green);
        using var paint = new SKPaint { IsAntialias = true };
        using var blur = o.MatrixGlow > 0.01
            ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2 + 6 * (float)o.MatrixGlow) : null;
        using var glowPaint = new SKPaint { IsAntialias = true, Color = primary, MaskFilter = blur };
        using var font = new SKFont
        {
            Size = Math.Max(8, o.Size * 1.5f),
            Typeface = TypefaceFor(o.FontFamilyName, chars + "가나다")
        };
        var tick = nowMs / 90;
        var glitchTick = nowMs / 120;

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
                    (glitch ? glitchTick : 0)) % chars.Length;
                var text = chars[index].ToString();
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
            column.Y += column.Speed * Math.Max(0.1, o.Speed);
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
        var speed = Math.Max(0.1, o.Speed);
        var trailScale = 1 + o.ParticleTrail * 4;

        foreach (var p in _particles)
        {
            p.OldX = p.X; p.OldY = p.Y;
            if (o.ParticleMode == 4) // 나비: 리사주 곡선 + 아래로 이동
            {
                p.Phase += 0.03 * speed;
                p.X = p.BaseX + Math.Sin(p.Phase) * p.AmpX;
                p.Y = p.BaseY + Math.Sin(p.Phase * 2) * p.AmpY;
                p.BaseY += 0.05 * speed;
                if (p.BaseY > h + p.AmpY) p.BaseY = -p.AmpY;
            }
            else
            {
                if (o.ParticleMode == 1)
                {
                    p.VY += 0.012 * speed;
                }
                else if (o.ParticleMode == 2)
                {
                    var dx = p.X - w / 2.0;
                    var dy = p.Y - h / 2.0;
                    p.VX += -dy * 0.0009 * speed;
                    p.VY += dx * 0.0009 * speed;
                }
                else if (o.ParticleMode == 3) // 궤도: 접선 + 반경 복원력
                {
                    var dx = p.X - w / 2.0;
                    var dy = p.Y - h / 2.0;
                    var dist = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
                    var force = (Math.Min(w, h) * 0.28 - dist) * 0.0006 * speed;
                    p.VX += -dy * 0.0004 * speed + dx / dist * force;
                    p.VY += dx * 0.0004 * speed + dy / dist * force;
                    var velocity = Math.Sqrt(p.VX * p.VX + p.VY * p.VY);
                    if (velocity > 6)
                    {
                        p.VX = p.VX / velocity * 6;
                        p.VY = p.VY / velocity * 6;
                    }
                }
                else
                {
                    p.VX *= 0.999;
                    p.VY *= 0.999;
                }
                p.X += p.VX * speed;
                p.Y += p.VY * speed;
            }
            p.Life -= speed;

            var ratio = Math.Clamp(p.Life / Math.Max(1, p.MaxLife), 0, 1);
            paint.Color = WithAlpha(Lerp(p.EndColor, p.StartColor, ratio), (byte)Math.Clamp(255 * ratio, 0, 255));
            paint.StrokeWidth = (float)Math.Clamp(o.Size * (0.4 + 0.6 * ratio), 0.6, 12);
            var tailX = p.X - (p.X - p.OldX) * trailScale;
            var tailY = p.Y - (p.Y - p.OldY) * trailScale;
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
        if (_playlist.Count == 0)
        {
            DrawCenteredMessage(canvas, w, h, "이미지를 추가해 주세요", o);
            return;
        }

        var cycle = Math.Max(500, o.SlideDuration * 1000);
        var transition = Math.Clamp(o.TransitionDuration * 1000, 0, cycle * 0.8);
        if (now - _slideStart >= cycle)
        {
            _slideIndex = o.Loop ? (_slideIndex + 1) % _playlist.Count : Math.Min(_slideIndex + 1, _playlist.Count - 1);
            _slideStart = now;
        }
        var elapsed = now - _slideStart;
        var current = _images[_playlist[_slideIndex]];
        var currentRect = o.KenBurns
            ? KenBurnsRect(current, w, h, o.FitMode, (float)Math.Clamp(elapsed / cycle, 0, 1), _slideIndex)
            : FitRect(current.Width, current.Height, w, h, o.FitMode);
        canvas.DrawBitmap(current, currentRect, Sampling, null!);

        if (transition <= 0 || elapsed < cycle - transition ||
            _slideIndex + 1 >= _playlist.Count ||
            string.Equals(o.Transition, "none", StringComparison.OrdinalIgnoreCase)) return;

        var t = (float)Math.Clamp((elapsed - (cycle - transition)) / transition, 0, 1);
        var next = _images[_playlist[_slideIndex + 1]];
        var kind = (o.Transition ?? string.Empty).ToLowerInvariant();
        if (kind == "slide")
        {
            var rect = FitRect(next.Width, next.Height, w, h, o.FitMode);
            var offset = (float)((w - rect.Width) / 2) * (1 - t);
            canvas.DrawBitmap(next,
                new SKRect(rect.Left + offset, rect.Top, rect.Right + offset, rect.Bottom), Sampling, null!);
        }
        else if (kind == "blur")
        {
            using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 14 * (1 - t));
            using var paint = new SKPaint
            {
                IsAntialias = true, MaskFilter = blur,
                Color = new SKColor(255, 255, 255, (byte)(255 * t))
            };
            canvas.DrawBitmap(next, FitRect(next.Width, next.Height, w, h, o.FitMode), Sampling, paint);
        }
        else
        {
            using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, (byte)(255 * t)) };
            var rect = kind == "fadezoom"
                ? ZoomRect(next, w, h, o.FitMode, 1.15f - 0.15f * t)
                : FitRect(next.Width, next.Height, w, h, o.FitMode);
            canvas.DrawBitmap(next, rect, Sampling, paint);
        }
    }

    private static SKRect ZoomRect(SKBitmap image, int w, int h, string fit, float scale)
    {
        var rect = FitRect(image.Width, image.Height, w, h, fit);
        return new SKRect(rect.MidX - rect.Width * scale / 2, rect.MidY - rect.Height * scale / 2,
            rect.MidX + rect.Width * scale / 2, rect.MidY + rect.Height * scale / 2);
    }

    private static SKRect KenBurnsRect(SKBitmap image, int w, int h, string fit, float progress, int index)
    {
        var rect = FitRect(image.Width, image.Height, w, h, fit);
        var scale = 1 + 0.12f * progress;
        var direction = index % 2 == 0 ? 1 : -1;
        var cx = rect.MidX + (float)(Math.Sin(progress * Math.PI) * rect.Width * 0.05 * direction);
        var cy = rect.MidY + (float)(Math.Cos(progress * Math.PI) * rect.Height * 0.04 * direction);
        return new SKRect(cx - rect.Width * scale / 2, cy - rect.Height * scale / 2,
            cx + rect.Width * scale / 2, cy + rect.Height * scale / 2);
    }

    private void DrawVideoTemplate(SKCanvas canvas, int w, int h, SaverOptions o, long now)
    {
        canvas.Clear(ParseColor(o.BackgroundColor, SKColors.Black));
        // 정적 이미지와 GIF를 함께 넣어도 한쪽이 완전히 무시되지 않게 먼저 이미지를 깔고 GIF를 겹친다.
        if (_images.Count > 0)
            canvas.DrawBitmap(_images[0], FitRect(_images[0].Width, _images[0].Height, w, h, o.FitMode), Sampling, null!);
        if (_gif.HasFrames)
            _gif.Draw(canvas, FitRect(_gif.Width, _gif.Height, w, h, o.FitMode), now, o.Loop, o.GifFps);
        // MP4 등은 WPF MediaElement 레이어가 그린다. 미디어가 없을 때만 안내를 표시한다.
        if (_images.Count == 0 && !_gif.HasFrames && o.MediaFiles.Count == 0)
            DrawCenteredMessage(canvas, w, h, "영상 또는 GIF 파일을 추가해 주세요", o);
    }

    private void DrawClockText(SKCanvas canvas, int w, int h, SaverOptions o, long now)
    {
        Fade(canvas, w, h, o);
        var nowTime = DateTime.Now;
        var clock = o.ShowClock
            ? o.Use24Hour
                ? nowTime.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
                : (nowTime.Hour < 12 ? "오전 " : "오후 ") +
                  nowTime.ToString("hh:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
            : string.Empty;
        var date = o.ShowDate ? nowTime.ToString("yyyy년 M월 d일 dddd", KoreanCulture) : string.Empty;
        var lines = (o.Text ?? string.Empty)
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        using var paint = new SKPaint { IsAntialias = true };
        using var blur = o.TextGlow > 0.01
            ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1 + 8 * (float)o.TextGlow) : null;
        using var glowPaint = new SKPaint { IsAntialias = true, MaskFilter = blur };
        using var font = new SKFont
        {
            Typeface = TypefaceFor(o.FontFamilyName, string.Concat(lines) + date + "가나다")
        };
        var primary = ParseColor(o.PrimaryColor, SKColors.White);
        var secondary = ParseColor(o.SecondaryColor, SKColors.Cyan);

        var baseY = o.ClockPosition switch
        {
            "top" => h * 0.3,
            "bottom" => h * 0.66,
            _ => h * 0.5
        };
        var lineSize = Math.Max(12, o.FontSize * 0.55f);
        var lineGap = lineSize * 1.35f;

        if (o.AnalogClock)
        {
            var radius = (float)Math.Max(40, Math.Min(w, h) * 0.24);
            DrawAnalogClock(canvas, w / 2f, (float)baseY, radius, nowTime, o, primary, secondary);

            font.Size = Math.Max(10, o.FontSize * 0.3f);
            var y = baseY + radius + font.Size * 1.8f;
            if (!string.IsNullOrEmpty(date))
            {
                paint.Color = secondary;
                DrawGlowText(canvas, date, w / 2f, (float)y, SKTextAlign.Center, font, paint, blur is null ? null : glowPaint);
                y += font.Size * 1.6f;
            }
            font.Size = lineSize;
            foreach (var line in lines)
            {
                paint.Color = WithAlpha(secondary, 220);
                DrawGlowText(canvas, line, w / 2f, (float)y, SKTextAlign.Center, font, paint, blur is null ? null : glowPaint);
                y += lineGap;
            }
            return;
        }

        var textTop = baseY - o.FontSize * 0.9f - (lines.Length - 1) * lineGap;
        font.Size = lineSize;
        foreach (var line in lines)
        {
            paint.Color = WithAlpha(secondary, 200);
            DrawGlowText(canvas, line, w / 2f, (float)textTop, SKTextAlign.Center, font, paint, blur is null ? null : glowPaint);
            textTop += lineGap;
        }
        if (!string.IsNullOrEmpty(clock))
        {
            font.Size = Math.Max(12, o.FontSize);
            paint.Color = WithAlpha(primary, 60);
            DrawTextWithFallback(canvas, clock, w / 2f + 3, (float)baseY + 3, SKTextAlign.Center, font, paint);
            paint.Color = primary;
            DrawGlowText(canvas, clock, w / 2f, (float)baseY, SKTextAlign.Center, font, paint, blur is null ? null : glowPaint);
        }
        if (!string.IsNullOrEmpty(date))
        {
            font.Size = Math.Max(10, o.FontSize * 0.32f);
            paint.Color = secondary;
            DrawGlowText(canvas, date, w / 2f, (float)baseY + o.FontSize * 0.7f, SKTextAlign.Center, font, paint, blur is null ? null : glowPaint);
        }
    }

    /// <summary>AI가 제안한 팔레트와 문구를 빛의 흐름으로 보여주는 전용 템플릿.</summary>
    private void DrawAiArt(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs)
    {
        Fade(canvas, w, h, o);
        var palette = ParsePalette(o.Palette,
            [ParseColor(o.PrimaryColor, SKColors.Cyan), ParseColor(o.SecondaryColor, SKColors.Magenta)]);
        var glow = Math.Clamp(o.AiArtGlow, 0, 1);
        var flow = Math.Clamp(o.AiArtFlow, 0.2, 3) * Math.Clamp(o.Speed, 0.1, 4);
        var t = nowMs / 1000.0 * flow;
        var style = Math.Clamp(o.AiArtStyle, 0, 2);
        var ribbons = Math.Clamp(o.Count / 12, 4, 16);

        using var ribbonPaint = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round
        };
        for (var r = 0; r < ribbons; r++)
        {
            ribbonPaint.Color = WithAlpha(palette[r % palette.Length], (byte)(60 + glow * 150));
            ribbonPaint.StrokeWidth = Math.Max(1.2f, Math.Min(w, h) / (240f + r * 16f));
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
            var radius = Math.Max(1.2f, Math.Clamp(o.Size, 2, 30) * 0.9f * (float)star.Z);
            orbPaint.Color = WithAlpha(palette[i % palette.Length], (byte)(45 + glow * 120));
            canvas.DrawCircle((float)px, (float)py, radius, orbPaint);
        }

        if (!o.AiArtShowText) return;
        var lines = (o.Text ?? string.Empty)
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) return;

        using var blur = glow > 0.01
            ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1 + 9 * (float)glow) : null;
        using var glowPaint = new SKPaint { IsAntialias = true, MaskFilter = blur };
        using var textPaint = new SKPaint { IsAntialias = true };
        using var backdrop = new SKPaint
        {
            Style = SKPaintStyle.Fill,
            Color = WithAlpha(ParseColor(o.BackgroundColor, SKColors.Black), 170)
        };
        using var font = new SKFont { Typeface = TypefaceFor(o.FontFamilyName, string.Concat(lines) + "가나다") };
        font.Size = Math.Clamp(o.FontSize, 16, 120);
        var gap = font.Size * 1.35f;
        var top = h / 2f - (lines.Length - 1) * gap / 2f - font.Size * 0.3f;
        var widest = 0f;
        foreach (var line in lines) widest = Math.Max(widest, line.Length * font.Size * 0.85f);
        var padX = font.Size * 0.5f;
        var padY = font.Size * 0.3f;
        canvas.DrawRect(new SKRect(
            w / 2f - widest / 2f - padX, top - font.Size - padY,
            w / 2f + widest / 2f + padX, top + (lines.Length - 1) * gap + padY), backdrop);
        foreach (var line in lines)
        {
            textPaint.Color = WithAlpha(palette[0], 235);
            DrawGlowText(canvas, line, w / 2f, top, SKTextAlign.Center, font, textPaint,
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
                                            Math.Max(0.4, distance - view.Z), 1, 14);
                    pointPaint.Color = WithAlpha(SKColors.White, (byte)Math.Clamp(
                        140 + 115 * Math.Clamp((view.Z + 2.5) / 5, 0, 1), 0, 255));
                    canvas.DrawBitmap(_threeDGlowSprites[index % _threeDGlowSprites.Count],
                        new SKRect(point.X - (float)radius, point.Y - (float)radius,
                            point.X + (float)radius, point.Y + (float)radius), Sampling, pointPaint);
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
                faces.Add((Project3(a, distance, w, h), Project3(b, distance, w, h),
                    Project3(c, distance, w, h), (a.Z + b.Z + c.Z) / 3,
                    Shade3(color, intensity, o.ThreeDGlow)));
            }
        }

        // 페인터 알고리즘: 먼 면부터 그려 가까운 면이 자연스럽게 덮는다.
        faces.Sort((left, right) => left.Z.CompareTo(right.Z));
        foreach (var face in faces)
        {
            if (mode == "wireframe")
            {
                stroke.Color = face.Color;
                stroke.StrokeWidth = Math.Clamp(1.1f * (float)(distance /
                    Math.Max(0.5, distance - face.Z)), 0.7f, 3.5f);
                canvas.DrawLine(face.A.X, face.A.Y, face.B.X, face.B.Y, stroke);
                canvas.DrawLine(face.B.X, face.B.Y, face.C.X, face.C.Y, stroke);
                canvas.DrawLine(face.C.X, face.C.Y, face.A.X, face.A.Y, stroke);
            }
            else
            {
                pathBuilder.Reset();
                pathBuilder.MoveTo(face.A.X, face.A.Y);
                pathBuilder.LineTo(face.B.X, face.B.Y);
                pathBuilder.LineTo(face.C.X, face.C.Y);
                pathBuilder.Close();
                using var path = pathBuilder.Snapshot();
                fill.Color = face.Color;
                canvas.DrawPath(path, fill);
            }
        }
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

        using var paint = new SKPaint { IsAntialias = true };
        for (var i = 0; i < _threeDPoints.Count; i++)
        {
            var p = _threeDPoints[i];
            if (mode == "vortex")
            {
                var spin = seconds * 0.55 + p.Z * 0.4;
                var cs = Math.Cos(spin);
                var sn = Math.Sin(spin);
                p = new Vec3(p.X * cs - p.Y * sn, p.X * sn + p.Y * cs, p.Z);
            }
            else if (mode == "fountain")
            {
                var height = (p.Z + seconds * 0.5 + 3) % 3 - 1.5;
                p = new Vec3(p.X + 0.22 * Math.Sin(seconds + p.Z * 4), p.Y, height);
            }
            else if (mode == "orbit")
            {
                p = new Vec3(p.X, p.Y + 0.12 * Math.Sin(seconds + p.Z * 3), p.Z);
            }

            var view = Rotate3(p, yaw, pitch, new Vec3(0, 0, 0));
            if (view.Z >= distance - 0.4) continue;
            var point = Project3(view, distance, w, h);
            if (point.X < -30 || point.X > w + 30 || point.Y < -30 || point.Y > h + 30) continue;
            var depthScale = distance / Math.Max(0.4, distance - view.Z);
            var radius = Math.Clamp((galaxy ? 1.0 + o.Size * 0.08 : 0.9 + o.Size * 0.1) *
                                    depthScale * (0.8 + o.ThreeDGlow * 0.6), 1, 24);
            var alpha = (byte)Math.Clamp((60 + 195 * Math.Clamp((view.Z + 3.2) / 6.4, 0, 1)) *
                                         (0.7 + o.ThreeDGlow * 0.3), 0, 255);
            paint.Color = WithAlpha(SKColors.White, alpha);
            canvas.DrawBitmap(_threeDGlowSprites[i % _threeDGlowSprites.Count],
                new SKRect(point.X - (float)radius, point.Y - (float)radius,
                    point.X + (float)radius, point.Y + (float)radius), Sampling, paint);
        }
    }

    private void DrawThreeDGalaxy(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs) =>
        DrawThreeDCloud(canvas, w, h, o, nowMs, galaxy: true);

    private void DrawThreeDParticles(SKCanvas canvas, int w, int h, SaverOptions o, long nowMs) =>
        DrawThreeDCloud(canvas, w, h, o, nowMs, galaxy: false);

    private static void DrawAnalogClock(SKCanvas canvas, float cx, float cy, float radius,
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
        for (var i = 0; i < 60; i++)
        {
            var angle = i * Math.PI / 30 - Math.PI / 2;
            var major = i % 5 == 0;
            var inner = radius * (major ? 0.84f : 0.91f);
            tick.StrokeWidth = major ? Math.Max(2, radius * 0.02f) : Math.Max(1, radius * 0.008f);
            canvas.DrawLine(
                cx + (float)Math.Cos(angle) * inner, cy + (float)Math.Sin(angle) * inner,
                cx + (float)Math.Cos(angle) * radius * 0.96f, cy + (float)Math.Sin(angle) * radius * 0.96f, tick);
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
        Hand(now.Minute + now.Second / 60.0, 60, radius * 0.72f, Math.Max(2, radius * 0.022f), primary);
        Hand(now.Second, 60, radius * 0.84f, Math.Max(1, radius * 0.01f), secondary);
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
        var amplitude = Math.Max(8, h * 0.1 * o.Spread);
        var stroke = Math.Max(12f, Math.Min(w, h) / (float)(bands + 2) * 1.6f);
        using var blur = o.AuroraGlow > 0.01
            ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4 + 18 * (float)o.AuroraGlow) : null;

        for (var b = 0; b < bands; b++)
        {
            var color = palette[b % palette.Length];
            var phase = b * 0.7;
            var baseY = (float)(h * (0.22 + 0.56 * b / Math.Max(1, bands - 1)));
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
            for (var x = 0; x <= w + 24; x += 24)
            {
                var normalized = x / (double)w;
                var wave = Math.Sin(normalized * Math.PI * 2 * (1.2 + b * 0.07) + seconds + phase) * amplitude
                    + Math.Sin(normalized * Math.PI * 5 - seconds * 0.7 + phase) * amplitude * 0.35;
                if (x == 0) builder.MoveTo(x, (float)(baseY + wave));
                else builder.LineTo(x, (float)(baseY + wave));
            }
            using var path = builder.Detach();
            canvas.DrawPath(path, paint);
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
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };

        foreach (var flake in _snow)
        {
            flake.Y += flake.Speed;
            flake.Phase += 0.012 * o.SnowSway;
            flake.X += o.SnowWind * 0.00012 * speed * (0.5 + flake.Depth * 0.25);
            if (flake.Y > 1.1) { flake.Y = -0.1; flake.X = Next(0, 1); }
            if (flake.X < -0.05) flake.X = 1.05;
            else if (flake.X > 1.05) flake.X = -0.05;

            var x = (float)(flake.X * w + Math.Sin(flake.Phase) * flake.R * 1.5 * o.SnowSway);
            var y = (float)(flake.Y * h);
            var color = Lerp(primary, secondary, (flake.Depth - 1) / 2.0);
            paint.Color = WithAlpha(color, (byte)Math.Clamp(90 + flake.Depth * 50, 0, 255));
            DrawSnowflake(canvas, x, y, (float)flake.R, paint, flake.Phase);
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
        var dt = Math.Clamp((nowMs - _lastNow) / 1000.0, 0, 0.1);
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

        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4);
        using var glow = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round, MaskFilter = blur };

        for (var i = _rockets.Count - 1; i >= 0; i--)
        {
            var rocket = _rockets[i];
            var oldY = rocket.Y;
            rocket.Y += rocket.VY * dt;
            paint.Color = rocket.Color;
            paint.StrokeWidth = 2.5f;
            canvas.DrawLine((float)rocket.X, (float)oldY + 6, (float)rocket.X, (float)rocket.Y, paint);
            if (rocket.Y <= rocket.TargetY)
            {
                Explode(rocket, o, palette, speed);
                _rockets.RemoveAt(i);
            }
        }

        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            var spark = _sparks[i];
            var oldX = spark.X;
            var oldY = spark.Y;
            spark.VY += o.FireworksGravity * h * 3 * dt;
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
            glow.StrokeWidth = 5f;
            canvas.DrawLine((float)oldX, (float)oldY, (float)spark.X, (float)spark.Y, glow);
            paint.Color = WithAlpha(spark.Color, alpha);
            paint.StrokeWidth = Math.Max(1, 2.2f * (float)ratio);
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

    private void Explode(Rocket rocket, SaverOptions o, SKColor[] palette, double speed)
    {
        var count = Math.Clamp(o.BurstParticles, 10, 500);
        for (var i = 0; i < count; i++)
        {
            var angle = i / (double)count * Math.PI * 2 + Next(-0.1, 0.1);
            var velocity = Next(70, 230) * speed * Next(0.6, 1.4);
            var life = Next(0.7, 1.8);
            _sparks.Add(new Spark
            {
                X = rocket.X, Y = rocket.Y,
                VX = Math.Cos(angle) * velocity, VY = Math.Sin(angle) * velocity,
                Life = life, MaxLife = life,
                Color = i % 3 == 0 ? SKColors.White : palette[_random.Next(palette.Length)]
            });
        }
        if (_sparks.Count > 3000) _sparks.RemoveRange(0, _sparks.Count - 3000);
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

    private static SKColor Lerp(SKColor a, SKColor b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new SKColor(
            (byte)(a.Red + (b.Red - a.Red) * t),
            (byte)(a.Green + (b.Green - a.Green) * t),
            (byte)(a.Blue + (b.Blue - a.Blue) * t),
            (byte)(a.Alpha + (b.Alpha - a.Alpha) * t));
    }

    private void DrawCenteredMessage(SKCanvas canvas, int w, int h, string message, SaverOptions o)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Color = ParseColor(o.PrimaryColor, SKColors.White)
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
            canvas.DrawBitmap(_background, 0, 0, Sampling, paint);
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

        public bool HasFrames => _codec is not null && _codec.FrameCount > 0;
        public int Width => _frame?.Width ?? _codec?.Info.Width ?? 1;
        public int Height => _frame?.Height ?? _codec?.Info.Height ?? 1;

        public void Load(string path)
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
                _frameStart = Environment.TickCount64;
            }
            catch
            {
                Dispose();
            }
        }

        public void Draw(SKCanvas canvas, SKRect destination, long now, bool loop, double fps)
        {
            if (_codec is null || _frame is null || _durations.Length == 0) return;
            var duration = fps > 0
                ? Math.Max(20, (int)(1000.0 / Math.Clamp(fps, 1, 60)))
                : Math.Max(20, _durations[Math.Clamp(_index, 0, _durations.Length - 1)]);
            if (now - _frameStart >= duration)
            {
                _frameStart = now;
                _index++;
                if (_index >= _durations.Length) _index = loop ? 0 : _durations.Length - 1;
            }
            try
            {
                var result = _codec.GetPixels(_frame.Info, _frame.GetPixels(), new SKCodecOptions(_index));
                if (result == SKCodecResult.Success) canvas.DrawBitmap(_frame, destination, Sampling, null!);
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
        }
    }
}
