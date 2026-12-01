using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>
/// WPF 미디어 파이프라인으로 영상 파일에서 GIF 프레임을 뽑는다.
/// MediaPlayer는 디스패처 스레드에서 열어야 하므로 호출 스레드를 디스패처로 넘긴다.
/// </summary>
internal sealed class WpfVideoFrameExtractor : IVideoFrameExtractor
{
    public async Task<IReadOnlyList<GifFrame>> ExtractAsync(
        string videoPath, int frameCount, double frameDelaySeconds, int maxWidth, int maxHeight,
        IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
            throw new MediaServiceException("영상 파일을 찾을 수 없습니다.");

        var dispatcher = Dispatcher.CurrentDispatcher;
        if (!dispatcher.CheckAccess())
            return await dispatcher.Invoke(() => ExtractAsync(
                videoPath, frameCount, frameDelaySeconds, maxWidth, maxHeight, progress, cancellationToken))
                .ConfigureAwait(false);

        return await ExtractCoreAsync(videoPath, frameCount, frameDelaySeconds, maxWidth, maxHeight,
            progress, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<GifFrame>> ExtractCoreAsync(
        string videoPath, int frameCount, double frameDelaySeconds, int maxWidth, int maxHeight,
        IProgress<string>? progress, CancellationToken token)
    {
        var player = new MediaPlayer { ScrubbingEnabled = true, IsMuted = true };
        var opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var failed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            player.MediaOpened += (_, _) => opened.TrySetResult(true);
            player.MediaFailed += (_, e) => failed.TrySetResult(
                e.ErrorException?.Message ?? "알 수 없는 미디어 오류");
            using var cancel = token.Register(() =>
            {
                opened.TrySetCanceled(token);
                failed.TrySetCanceled(token);
            });

            player.Open(new Uri(videoPath, UriKind.Absolute));
            var winner = await Task.WhenAny(opened.Task, failed.Task, Task.Delay(20000, token))
                .ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (winner == failed.Task)
                throw new MediaServiceException("영상을 열 수 없습니다: " + await failed.Task.ConfigureAwait(true));
            if (winner != opened.Task)
                throw new MediaServiceException("영상 열기 시간이 초과되었습니다.");

            var videoWidth = player.NaturalVideoWidth;
            var videoHeight = player.NaturalVideoHeight;
            if (videoWidth < 1 || videoHeight < 1)
                throw new MediaServiceException("영상에서 재생 가능한 화면을 찾을 수 없습니다.");

            var duration = player.NaturalDuration.HasTimeSpan && player.NaturalDuration.TimeSpan.TotalSeconds > 0
                ? player.NaturalDuration.TimeSpan.TotalSeconds
                : Math.Max(1.0, frameCount * frameDelaySeconds);
            var scale = Math.Min(1.0, Math.Min((double)maxWidth / videoWidth, (double)maxHeight / videoHeight));
            var width = Math.Max(1, (int)Math.Round(videoWidth * scale));
            var height = Math.Max(1, (int)Math.Round(videoHeight * scale));

            var frames = new List<GifFrame>();
            for (var index = 0; index < frameCount; index++)
            {
                token.ThrowIfCancellationRequested();
                var seconds = duration * (index + 0.5) / frameCount;
                player.Position = TimeSpan.FromSeconds(Math.Max(0, seconds - 0.01));
                // 탐색 후 한 프레임이 실제로 렌더될 때까지 디스패처에 짧게 제어권을 넘긴다.
                await Task.Delay(120, token).ConfigureAwait(true);

                var visual = new DrawingVisual();
                using (var context = visual.RenderOpen())
                    context.DrawDrawing(new VideoDrawing
                    {
                        Rect = new Rect(0, 0, width, height),
                        Player = player
                    });
                var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Bgra32);
                target.Render(visual);
                var bgra = new byte[width * height * 4];
                target.CopyPixels(bgra, width * 4, 0);
                var rgba = new byte[bgra.Length];
                for (var i = 0; i < bgra.Length; i += 4)
                {
                    rgba[i] = bgra[i + 2];
                    rgba[i + 1] = bgra[i + 1];
                    rgba[i + 2] = bgra[i];
                    rgba[i + 3] = bgra[i + 3];
                }
                frames.Add(new GifFrame(width, height, rgba, frameDelaySeconds));
                progress?.Report($"영상 프레임 {index + 1}/{frameCount} 추출");
            }
            return frames;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (MediaServiceException) { throw; }
        catch (Exception ex)
        {
            throw new MediaServiceException("영상에서 GIF 프레임을 뽑지 못했습니다: " + ex.Message, ex);
        }
        finally
        {
            player.Close();
        }
    }
}
