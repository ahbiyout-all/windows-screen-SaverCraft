using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>GIF 프레임을 만들 이미지 바이트·파일을 Skia로 디코딩해 RGBA로 정규화한다.</summary>
internal static class GifFrameLoader
{
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif" };

    public static GifFrame FromBytes(byte[] bytes, double delaySeconds, int maxWidth, int maxHeight) =>
        Decode(bytes, delaySeconds, maxWidth, maxHeight);

    /// <summary>
    /// 한 장의 이미지에서 부드러운 확대·이동 프레임을 만들어 애니메이션 GIF의 재료로 쓴다.
    /// 추가 네트워크 요청이 없어 키 없는 이미지 한 장으로도 움직이는 파일을 만들 수 있다.
    /// </summary>
    public static IReadOnlyList<GifFrame> MotionFrames(
        byte[] bytes, int frameCount, double delaySeconds, int maxWidth, int maxHeight)
    {
        if (frameCount < GifLimits.MinFrames || frameCount > GifLimits.MaxFrames)
            throw new MediaServiceException($"GIF 프레임은 {GifLimits.MinFrames}~{GifLimits.MaxFrames}개여야 합니다.");
        using var source = SKBitmap.Decode(bytes);
        if (source is null || source.Width < 1 || source.Height < 1)
            throw new MediaServiceException("이미지 프레임을 해석할 수 없습니다.");

        var fit = Math.Min(1.0, Math.Min((double)maxWidth / source.Width, (double)maxHeight / source.Height));
        var width = Math.Max(1, (int)Math.Round(source.Width * fit));
        var height = Math.Max(1, (int)Math.Round(source.Height * fit));
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var image = SKImage.FromBitmap(source);

        var frames = new List<GifFrame>(frameCount);
        for (var index = 0; index < frameCount; index++)
        {
            var t = frameCount == 1 ? 0.0 : (double)index / (frameCount - 1);
            var zoom = 1.0 + 0.08 * Math.Sin(t * Math.PI);
            var pan = 0.5 + 0.32 * Math.Cos(t * 2 * Math.PI);
            var sourceWidth = source.Width / zoom;
            var sourceHeight = source.Height / zoom;
            var sourceX = Math.Clamp((source.Width - sourceWidth) * pan, 0, source.Width - sourceWidth);
            var sourceY = Math.Clamp((source.Height - sourceHeight) * (1.0 - pan), 0, source.Height - sourceHeight);

            using var surface = SKSurface.Create(info);
            if (surface is null) throw new MediaServiceException("GIF 프레임 표면을 만들 수 없습니다.");
            surface.Canvas.Clear();
            surface.Canvas.DrawImage(image,
                new SKRect((float)sourceX, (float)sourceY,
                    (float)(sourceX + sourceWidth), (float)(sourceY + sourceHeight)),
                new SKRect(0f, 0f, width, height),
                new SKSamplingOptions(SKFilterMode.Linear));
            using var snapshot = surface.Snapshot();
            using var frame = SKBitmap.FromImage(snapshot);
            if (frame is null) throw new MediaServiceException("GIF 프레임을 해석할 수 없습니다.");
            var rgba = new byte[frame.RowBytes * frame.Height];
            Marshal.Copy(frame.GetPixels(), rgba, 0, rgba.Length);
            frames.Add(new GifFrame(frame.Width, frame.Height, rgba, delaySeconds));
        }
        return frames;
    }

    public static IReadOnlyList<GifFrame> FromFiles(
        IReadOnlyList<string> paths, double delaySeconds, int maxWidth, int maxHeight)
    {
        if (paths is null || paths.Count < GifLimits.MinFrames || paths.Count > GifLimits.MaxFrames)
            throw new MediaServiceException($"사진은 {GifLimits.MinFrames}~{GifLimits.MaxFrames}장을 선택해 주세요.");
        var frames = new List<GifFrame>();
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new MediaServiceException("선택한 사진 파일을 찾을 수 없습니다.");
            if (!AllowedExtensions.Contains(Path.GetExtension(path)))
                throw new MediaServiceException("GIF 프레임은 PNG/JPEG/BMP/WebP/GIF 사진만 사용할 수 있습니다.");
            using var stream = File.OpenRead(path);
            frames.Add(Decode(stream, delaySeconds, maxWidth, maxHeight));
        }
        return frames;
    }

    private static GifFrame Decode(byte[] bytes, double delaySeconds, int maxWidth, int maxHeight)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return Decode(stream, delaySeconds, maxWidth, maxHeight);
    }

    private static GifFrame Decode(Stream stream, double delaySeconds, int maxWidth, int maxHeight)
    {
        using var bitmap = SKBitmap.Decode(stream);
        if (bitmap is null || bitmap.Width < 1 || bitmap.Height < 1)
            throw new MediaServiceException("이미지 프레임을 해석할 수 없습니다.");

        var scale = Math.Min(1.0,
            Math.Min((double)maxWidth / bitmap.Width, (double)maxHeight / bitmap.Height));
        var width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
        var height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var resized = bitmap.Resize(info, new SKSamplingOptions(SKFilterMode.Linear));
        if (resized is null)
            throw new MediaServiceException("이미지 프레임 크기를 조정할 수 없습니다.");

        var rgba = new byte[info.RowBytes * height];
        Marshal.Copy(resized.GetPixels(), rgba, 0, rgba.Length);
        return new GifFrame(width, height, rgba, delaySeconds);
    }
}
