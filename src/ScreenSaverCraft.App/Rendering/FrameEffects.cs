using ScreenSaverCraft.Core;
using SkiaSharp;

namespace ScreenSaverCraft.App.Rendering;

/// <summary>
/// 블룸·비네트·그레인을 한 번에 적용하는 후처리 계층.
/// 모든 값이 0이면 호출되지 않으며, 4K를 넘는 화면은 오프스크린을 4K로 제한한다.
/// 비네트와 그레인은 크기별로 미리 구워 두고 매 프레임 비트맵 한 장만 합성한다.
/// </summary>
internal sealed class FrameEffects : IDisposable
{
    private const int MaxSceneWidth = 3840;
    private const int MaxSceneHeight = 2160;
    private const int OverlayScale = 2;
    private const int GrainFrames = 4;
    private const int GrainChangeIntervalMs = 70;

    private SKBitmap? _scene;
    private SKCanvas? _sceneCanvas;
    private SKBitmap? _display;
    private SKCanvas? _displayCanvas;
    private SKBitmap? _bloom;
    private SKCanvas? _bloomCanvas;
    private SKBitmap? _blur;
    private SKCanvas? _blurCanvas;
    private SKBitmap? _vignette;
    private readonly SKBitmap?[] _grainFrames = new SKBitmap?[GrainFrames];
    private double _vignetteAmount = -1;
    private double _grainAmount = -1;
    private int _overlayWidth;
    private int _overlayHeight;
    private int _slowFrames;
    private int _quality; // 0: 전체, 1: 그레인 생략, 2: 블룸도 생략
    private int _resolutionLevel; // 0: 원본, 1: 75%, 2: 60%

    public int SceneWidth => _scene?.Width ?? 0;
    public int SceneHeight => _scene?.Height ?? 0;
    public SKCanvas? Canvas => _sceneCanvas;

    /// <summary>느린 장비에서 후처리 비용을 줄이기 위해 장면을 그릴 배율.</summary>
    public double RenderScale => _resolutionLevel switch
    {
        0 => 1.0,
        1 => 0.75,
        _ => 0.6
    };

    /// <summary>화면 크기를 4K 이하로 제한한 실제 오프스크린 크기를 돌려준다.</summary>
    public static (int Width, int Height) FitScene(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        var area = (long)width * height;
        const long limit = (long)MaxSceneWidth * MaxSceneHeight;
        if (area <= limit) return (width, height);
        var scale = Math.Sqrt(limit / (double)area);
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>오프스크린을 준비한다. <paramref name="reset"/>이면 이전 잔상을 지운다.</summary>
    public void EnsureScene(int width, int height, SKColor background, bool reset)
    {
        var explicitReset = reset;
        if (_scene is null || _scene.Width != width || _scene.Height != height)
        {
            DisposeScene();
            // 대상 화면(WriteableBitmap)과 같은 BGRA를 써서 합성 시 채널 변환 비용을 없앤다.
            _scene = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            _sceneCanvas = new SKCanvas(_scene);
            reset = true;
        }
        if (!reset) return;
        _sceneCanvas!.Clear(background);
        // 해상도 자동 조정으로 크기가 바뀐 경우에는 품질 단계를 유지한다.
        if (explicitReset)
        {
            _quality = 0;
            _slowFrames = 0;
            _resolutionLevel = 0;
        }
    }

    /// <summary>렌더링이 끝난 장면을 대상 캔버스에 후처리와 함께 합성한다.</summary>
    public void Compose(SKCanvas target, int width, int height, SaverOptions options, long nowMs, double dt)
    {
        if (_scene is null || _sceneCanvas is null) return;

        // 프레임 예산을 오래 넘기면 내부 해상도와 품질만 낮춘다. 사용자 옵션 값은 그대로 둔다.
        if (dt > 0.05)
        {
            _slowFrames++;
            // 눈에 띄게 느리면 효과를 끄기 전에 먼저 렌더 해상도를 낮춘다.
            if (_slowFrames >= 12 && _resolutionLevel < 2)
            {
                _resolutionLevel++;
                _slowFrames = 0;
            }
        }
        else if (_slowFrames > 0) _slowFrames--;
        if (_slowFrames > 45 && _quality < 2)
        {
            _quality++;
            _slowFrames = 0;
        }

        var bloom = Math.Clamp(options.Bloom, 0, 1);
        var vignette = Math.Clamp(options.Vignette, 0, 1);
        var grain = Math.Clamp(options.Grain, 0, 1);
        var useBloom = bloom > 0.001 && _quality < 2;
        var useGrain = grain > 0.001 && _quality < 1;
        var useVignette = vignette > 0.001;

        if (!useBloom && !useGrain && !useVignette)
        {
            DrawToTarget(target, _scene, width, height);
            return;
        }

        EnsureDisplay();
        using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
            _displayCanvas!.DrawBitmap(_scene, new SKRect(0, 0, _scene.Width, _scene.Height),
                new SKSamplingOptions(SKFilterMode.Nearest), paint);

        if (useBloom) DrawBloom(bloom);
        if (useVignette)
        {
            EnsureVignette(vignette);
            DrawOverlay(_displayCanvas!, _vignette, _display!.Width, _display.Height, SKFilterMode.Linear);
        }
        if (useGrain)
        {
            EnsureGrain(grain);
            var frame = (int)((Math.Max(0, nowMs) / GrainChangeIntervalMs) % GrainFrames);
            // 그레인은 노이즈라 선형 보간하면 뭉개지므로 픽셀 경계를 유지한다.
            DrawOverlay(_displayCanvas!, _grainFrames[frame], _display!.Width, _display.Height, SKFilterMode.Nearest);
        }

        DrawToTarget(target, _display!, width, height);
    }

    private void DrawToTarget(SKCanvas target, SKBitmap bitmap, int width, int height)
    {
        using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
        // 같은 크기면 샘플링 비용이 없고, 저해상도 확대에서는 선형 보간이 4K에서 수십 밀리초가 걸린다.
        // 화면보호기는 정지 화면이 아니므로 픽셀 경계를 유지하는 편이 훨씬 빠르다.
        target.DrawBitmap(bitmap, new SKRect(0, 0, width, height),
            new SKSamplingOptions(SKFilterMode.Nearest), paint);
    }

    private void EnsureDisplay()
    {
        if (_display is not null && _scene is not null &&
            _display.Width == _scene.Width && _display.Height == _scene.Height) return;
        _displayCanvas?.Dispose();
        _displayCanvas = null;
        _display?.Dispose();
        _display = new SKBitmap(_scene!.Width, _scene.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        _displayCanvas = new SKCanvas(_display);
    }

    private void DrawBloom(double amount)
    {
        if (_display is null || _displayCanvas is null) return;
        // 4K 이상에서는 블룸을 1/8 해상도에서 계산해도 흐림 결과가 충분히 부드럽고 비용이 크게 줄어든다.
        var divisor = _display.Width >= 3200 || _display.Height >= 1800 ? 8 : 4;
        var bw = Math.Max(1, _display.Width / divisor);
        var bh = Math.Max(1, _display.Height / divisor);
        if (_bloom is null || _bloom.Width != bw || _bloom.Height != bh)
        {
            _bloomCanvas?.Dispose();
            _bloom?.Dispose();
            _bloom = new SKBitmap(bw, bh, SKColorType.Bgra8888, SKAlphaType.Premul);
            _bloomCanvas = new SKCanvas(_bloom);
            _blurCanvas?.Dispose();
            _blur?.Dispose();
            _blur = new SKBitmap(bw, bh, SKColorType.Bgra8888, SKAlphaType.Premul);
            _blurCanvas = new SKCanvas(_blur);
        }
        _bloomCanvas!.Clear(SKColors.Black);
        // 블룸은 어차피 흐려지므로 축소·확대에 선형 보간이 필요 없다.
        _bloomCanvas.DrawBitmap(_display, new SKRect(0, 0, bw, bh),
            new SKSamplingOptions(SKFilterMode.Nearest), null);

        _blurCanvas!.Clear(SKColors.Transparent);
        var sigma = 0.8f + 2.2f * (float)amount;
        using (var filter = SKImageFilter.CreateBlur(sigma, sigma))
        using (var blurPaint = new SKPaint { ImageFilter = filter })
            _blurCanvas.DrawBitmap(_bloom, 0, 0,
                new SKSamplingOptions(SKFilterMode.Nearest), blurPaint);

        using var paint = new SKPaint
        {
            BlendMode = SKBlendMode.Plus,
            Color = new SKColor(255, 255, 255, (byte)Math.Clamp(90 + 165 * amount, 0, 255))
        };
        _displayCanvas.DrawBitmap(_blur, new SKRect(0, 0, _display.Width, _display.Height),
            new SKSamplingOptions(SKFilterMode.Nearest), paint);
    }

    private int EffectiveOverlayScale() =>
        _scene is not null && (_scene.Width >= 3200 || _scene.Height >= 1800) ? 4 : OverlayScale;

    private void EnsureVignette(double amount)
    {
        var scale = EffectiveOverlayScale();
        var overlayWidth = Math.Max(1, _scene!.Width / scale);
        var overlayHeight = Math.Max(1, _scene.Height / scale);
        if (_vignette is not null && Math.Abs(_vignetteAmount - amount) < 0.001 &&
            _overlayWidth == overlayWidth && _overlayHeight == overlayHeight) return;
        _vignetteAmount = amount;
        _overlayWidth = overlayWidth;
        _overlayHeight = overlayHeight;
        _vignette?.Dispose();
        var width = overlayWidth;
        var height = overlayHeight;
        _vignette = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(_vignette);
        canvas.Clear(SKColors.Transparent);
        var center = new SKPoint(width / 2f, height / 2f);
        var radius = (float)Math.Sqrt((double)width * width + (double)height * height) / 2f;
        using var shader = SKShader.CreateRadialGradient(
            center, radius,
            [new SKColor(0, 0, 0, 0), new SKColor(0, 0, 0, 0),
             new SKColor(0, 0, 0, (byte)Math.Clamp(220 * amount, 0, 255))],
            [0f, 0.55f, 1f], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, width, height, paint);
    }

    private void EnsureGrain(double amount)
    {
        // 슬라이더를 조금 움직일 때마다 4장을 다시 굽지 않도록 0.05 단위로 양자화한다.
        var quantized = Math.Round(Math.Clamp(amount, 0, 1) * 20) / 20;
        var scale = EffectiveOverlayScale();
        var overlayWidth = Math.Max(1, _scene!.Width / scale);
        var overlayHeight = Math.Max(1, _scene.Height / scale);
        if (Math.Abs(_grainAmount - quantized) < 0.001 && _grainFrames[0] is not null &&
            _overlayWidth == overlayWidth && _overlayHeight == overlayHeight) return;
        _grainAmount = quantized;
        _overlayWidth = overlayWidth;
        _overlayHeight = overlayHeight;
        foreach (var old in _grainFrames) old?.Dispose();
        var width = overlayWidth;
        var height = overlayHeight;
        var alpha = (byte)Math.Clamp(70 * quantized, 0, 255);
        var random = new Random(1701);
        var pixels = new SKColor[width * height];
        for (var frame = 0; frame < GrainFrames; frame++)
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                var value = (byte)random.Next(0, 256);
                pixels[i] = new SKColor(value, value, value, alpha);
            }
            var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            bitmap.Pixels = pixels;
            _grainFrames[frame] = bitmap;
        }
    }

    private static void DrawOverlay(SKCanvas target, SKBitmap? overlay, int width, int height,
        SKFilterMode filter)
    {
        if (overlay is null) return;
        using var paint = new SKPaint();
        target.DrawBitmap(overlay, new SKRect(0, 0, width, height),
            new SKSamplingOptions(filter), paint);
    }

    private void DisposeScene()
    {
        _sceneCanvas?.Dispose();
        _sceneCanvas = null;
        _scene?.Dispose();
        _scene = null;
        _displayCanvas?.Dispose();
        _displayCanvas = null;
        _display?.Dispose();
        _display = null;
    }

    public void Dispose()
    {
        DisposeScene();
        _bloomCanvas?.Dispose();
        _bloomCanvas = null;
        _bloom?.Dispose();
        _bloom = null;
        _blurCanvas?.Dispose();
        _blurCanvas = null;
        _blur?.Dispose();
        _blur = null;
        _vignette?.Dispose();
        _vignette = null;
        _vignetteAmount = -1;
        foreach (var frame in _grainFrames) frame?.Dispose();
        Array.Clear(_grainFrames);
        _grainAmount = -1;
        _overlayWidth = 0;
        _overlayHeight = 0;
    }
}
