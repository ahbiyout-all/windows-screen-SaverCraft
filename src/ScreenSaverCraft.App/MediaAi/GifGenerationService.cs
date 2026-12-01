using ScreenSaverCraft.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>
/// AI 이미지·생성 영상·사용자 사진을 한 편의 애니메이션 GIF로 합쳐 내부 자산으로 저장한다.
/// GIF 자산은 영상/GIF 템플릿에서 재생되므로 결과 종류는 Video로 표시한다.
/// </summary>
internal sealed class GifGenerationService(IMediaGenerationService media, IVideoFrameExtractor? extractor = null)
    : IGifGenerationService
{
    private readonly IMediaGenerationService _media = media;
    private readonly IVideoFrameExtractor? _extractor = extractor;

    public async Task<MediaGenerationResult> ComposeAsync(
        GifGenerateRequest request, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var result = new MediaGenerationResult();
        if (request.FrameCount < GifLimits.MinFrames || request.FrameCount > GifLimits.MaxFrames)
        {
            result.Message = $"GIF 프레임은 {GifLimits.MinFrames}~{GifLimits.MaxFrames}개여야 합니다.";
            return result;
        }
        if (request.FrameDelaySeconds < GifLimits.MinDelay || request.FrameDelaySeconds > GifLimits.MaxDelay)
        {
            result.Message = $"프레임 간격은 {GifLimits.MinDelay}~{GifLimits.MaxDelay}초여야 합니다.";
            return result;
        }
        var maxWidth = Math.Clamp(request.MaxWidth, GifLimits.MinDimension, GifLimits.MaxDimension);
        var maxHeight = Math.Clamp(request.MaxHeight, GifLimits.MinDimension, GifLimits.MaxDimension);

        var imported = new List<string>();
        try
        {
            IReadOnlyList<GifFrame> frames;
            string keyId = string.Empty;
            switch (request.Source)
            {
                case GifFrameSource.UserPhotos:
                    progress?.Report("선택한 사진으로 GIF 프레임을 준비합니다...");
                    frames = GifFrameLoader.FromFiles(
                        request.PhotoPaths ?? [], request.FrameDelaySeconds, maxWidth, maxHeight);
                    break;

                case GifFrameSource.SingleImageMotion:
                    progress?.Report("키 없는 AI 이미지를 생성합니다...");
                    var still = await _media.GenerateAsync(
                        new MediaGenerateRequest(MediaKind.Image, request.Prompt, request.ProviderFilter,
                            request.ModelOverride, 1, 5),
                        progress, cancellationToken).ConfigureAwait(false);
                    result.Attempts.AddRange(still.Attempts);
                    var stillAsset = still.Assets.FirstOrDefault();
                    var stillPath = stillAsset is null ? null : ProjectStore.ResolveMedia(stillAsset.AssetName);
                    if (stillPath is null)
                    {
                        result.Message = still.Message;
                        return result;
                    }
                    imported.Add(stillPath);
                    keyId = stillAsset!.ApiKeyId;
                    progress?.Report("이미지에서 애니메이션 프레임을 만듭니다...");
                    frames = GifFrameLoader.MotionFrames(
                        File.ReadAllBytes(stillPath), request.FrameCount,
                        request.FrameDelaySeconds, maxWidth, maxHeight);
                    break;

                case GifFrameSource.AiImages:
                    var imageBytes = new List<byte[]>();
                    while (imageBytes.Count < request.FrameCount)
                    {
                        var batch = Math.Min(4, request.FrameCount - imageBytes.Count);
                        progress?.Report($"AI 이미지 {imageBytes.Count + 1}~{imageBytes.Count + batch}프레임 생성 중...");
                        var inner = await _media.GenerateAsync(
                            new MediaGenerateRequest(MediaKind.Image, request.Prompt, request.ProviderFilter,
                                request.ModelOverride, batch, 5),
                            progress, cancellationToken).ConfigureAwait(false);
                        result.Attempts.AddRange(inner.Attempts);
                        if (!inner.AnySuccess)
                        {
                            result.Message = inner.Message;
                            return result;
                        }
                        foreach (var asset in inner.Assets)
                        {
                            var path = ProjectStore.ResolveMedia(asset.AssetName);
                            if (path is null) continue;
                            imported.Add(path);
                            imageBytes.Add(File.ReadAllBytes(path));
                            if (keyId.Length == 0) keyId = asset.ApiKeyId;
                        }
                        if (imageBytes.Count == 0)
                        {
                            result.Message = "생성된 이미지를 읽을 수 없어 GIF를 만들지 못했습니다.";
                            return result;
                        }
                    }
                    frames = imageBytes.Take(request.FrameCount)
                        .Select(bytes => GifFrameLoader.FromBytes(bytes, request.FrameDelaySeconds, maxWidth, maxHeight))
                        .ToList();
                    break;

                case GifFrameSource.Video:
                    if (_extractor is null)
                    {
                        result.Message = "영상 프레임 추출기를 사용할 수 없습니다.";
                        return result;
                    }
                    progress?.Report("영상을 생성합니다...");
                    var video = await _media.GenerateAsync(
                        new MediaGenerateRequest(MediaKind.Video, request.Prompt, request.ProviderFilter,
                            request.ModelOverride, 1,
                            request.VideoDurationSeconds > 0 ? request.VideoDurationSeconds : 5),
                        progress, cancellationToken).ConfigureAwait(false);
                    result.Attempts.AddRange(video.Attempts);
                    var videoAsset = video.Assets.FirstOrDefault();
                    var videoPath = videoAsset is null ? null : ProjectStore.ResolveMedia(videoAsset.AssetName);
                    if (videoPath is null)
                    {
                        result.Message = video.Message;
                        return result;
                    }
                    imported.Add(videoPath);
                    keyId = videoAsset!.ApiKeyId;
                    progress?.Report("영상에서 GIF 프레임을 추출합니다...");
                    frames = await _extractor.ExtractAsync(videoPath, request.FrameCount,
                        request.FrameDelaySeconds, maxWidth, maxHeight, progress, cancellationToken)
                        .ConfigureAwait(false);
                    break;

                default:
                    result.Message = "지원하지 않는 GIF 프레임 출처입니다.";
                    return result;
            }

            if (frames.Count < GifLimits.MinFrames || frames.Count > GifLimits.MaxFrames)
            {
                result.Message = $"GIF 프레임은 {GifLimits.MinFrames}~{GifLimits.MaxFrames}개여야 합니다.";
                return result;
            }

            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report($"{frames.Count}프레임을 GIF로 인코딩합니다...");
            var bytes = GifEncoder.Encode(frames);
            var extension = MediaByteValidator.ValidateAndGetExtension(bytes, MediaKind.Video);
            var assetName = await ImportGifAsync(bytes, extension, cancellationToken).ConfigureAwait(false);

            var sourceName = request.Source switch
            {
                GifFrameSource.AiImages => "AI 이미지",
                GifFrameSource.SingleImageMotion => "키 없는 AI 이미지",
                GifFrameSource.Video => "생성 영상",
                _ => "사용자 사진"
            };
            result.Assets.Add(new MediaGeneratedAsset(assetName, extension, MediaKind.Video,
                "GIF 조합", $"{sourceName}·{frames.Count}프레임", bytes.Length, request.Prompt, keyId));
            result.Attempts.Add(new MediaAttempt(true, "GIF 조합", $"{frames.Count}프레임 인코딩 완료"));
            result.Message = $"애니메이션 GIF {frames.Count}프레임을 프로젝트에 추가할 준비가 되었습니다.";
            return result;
        }
        finally
        {
            // 중간 이미지·영상은 GIF 한 파일로 합쳤으므로 내부 자산에서 정리한다.
            foreach (var path in imported)
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch { /* 정리 실패는 생성 결과에 영향을 주지 않는다. */ }
            }
        }
    }

    private static async Task<string> ImportGifAsync(byte[] bytes, string extension, CancellationToken token)
    {
        var temp = Path.Combine(Path.GetTempPath(), $"wssc-gif-{Guid.NewGuid():N}{extension}");
        try
        {
            await File.WriteAllBytesAsync(temp, bytes, token).ConfigureAwait(false);
            return ProjectStore.ImportMedia(temp);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch { /* 임시 파일 정리 실패는 무시한다. */ }
        }
    }
}
