using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>애니메이션 GIF를 만들 때 사용할 프레임 출처.</summary>
internal enum GifFrameSource
{
    AiImages,
    Video,
    UserPhotos,
    // 기존 미디어 생성 창의 콤보 인덱스(0~2)를 그대로 유지하기 위해 마지막에 추가한다.
    SingleImageMotion
}

/// <summary>한 프레임의 RGBA 픽셀과 표시 시간.</summary>
internal sealed record GifFrame(int Width, int Height, byte[] Rgba, double DelaySeconds)
{
    public int PixelCount => Width * Height;
}

/// <summary>GIF 합성 요청. 경로는 사용자가 고른 사진에만 허용하고 AI가 지정할 수 없다.</summary>
internal sealed record GifGenerateRequest(
    GifFrameSource Source,
    string Prompt,
    string ProviderFilter,
    string ModelOverride,
    int FrameCount,
    double FrameDelaySeconds,
    int MaxWidth,
    int MaxHeight,
    int VideoDurationSeconds,
    IReadOnlyList<string>? PhotoPaths = null);

/// <summary>영상 파일에서 프레임을 뽑는 추상화. WPF 의존성은 구현 클래스에 둔다.</summary>
internal interface IVideoFrameExtractor
{
    Task<IReadOnlyList<GifFrame>> ExtractAsync(
        string videoPath, int frameCount, double frameDelaySeconds, int maxWidth, int maxHeight,
        IProgress<string>? progress, CancellationToken cancellationToken);
}

internal interface IGifGenerationService
{
    Task<MediaGenerationResult> ComposeAsync(
        GifGenerateRequest request, IProgress<string>? progress, CancellationToken cancellationToken);
}

internal static class GifLimits
{
    public const int MinFrames = 2;
    public const int MaxFrames = 12;
    public const double MinDelay = 0.05;
    public const double MaxDelay = 2.0;
    public const int MinDimension = 160;
    public const int MaxDimension = 1280;
}
