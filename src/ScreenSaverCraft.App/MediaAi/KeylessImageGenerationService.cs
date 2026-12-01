using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using ScreenSaverCraft.Core;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>
/// 키·가입 없이 실제 이미지 바이트를 만드는 서비스.
/// 요청 주소는 앱이 고정하며 AI 응답에는 주소·경로·파일명을 지정할 방법이 없다.
/// 결과 바이트는 시그니처 검증 후 앱이 만든 임시 파일을 거쳐 GUID 내부 자산으로 저장한다.
/// </summary>
internal sealed class KeylessImageGenerationService : IMediaGenerationService
{
    public const string DefaultImageEndpoint = "https://image.pollinations.ai/prompt/";
    public const string ProviderName = "Pollinations (키 없음)";
    public const int ImageWidth = 768;
    public const int ImageHeight = 432;
    private const int MaxPromptChars = 500;

    // 창을 열 때마다 새 HttpClient를 만들면 연결·핸들이 해제되지 않아 누적된다.
    // 무료 이미지 생성은 수십 초가 걸릴 수 있어 기본 100초보다 넉넉히 잡는다.
    private static readonly HttpClient SharedClient = new() { Timeout = TimeSpan.FromSeconds(120) };

    private readonly HttpClient _client;
    private readonly string _endpoint;

    /// <summary>
    /// 실사용 검증처럼 로컬 스텁을 쓸 때만 주소를 바꿀 수 있다.
    /// 값은 환경 변수 또는 테스트 주입으로 오며 AI 생성 결과에서는 오지 않는다.
    /// </summary>
    public KeylessImageGenerationService(HttpClient? httpClient = null, string? endpoint = null)
    {
        _client = httpClient ?? SharedClient;
        var candidate = string.IsNullOrWhiteSpace(endpoint)
            ? Environment.GetEnvironmentVariable("WSSC_AI_IMAGE_ENDPOINT")
            : endpoint;
        _endpoint = NormalizeEndpoint(candidate);
    }

    private static string NormalizeEndpoint(string? candidate)
    {
        var value = string.IsNullOrWhiteSpace(candidate) ? DefaultImageEndpoint : candidate.Trim();
        if (value.Length == 0 || value[^1] != '/' ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            !string.IsNullOrWhiteSpace(uri.UserInfo))
            throw new MediaServiceException("안전하지 않은 이미지 생성 주소입니다.");
        return value;
    }

    public async Task<MediaGenerationResult> GenerateAsync(
        MediaGenerateRequest request, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var result = new MediaGenerationResult();
        if (request.Kind != MediaKind.Image)
        {
            result.Message = "키 없이 만들 수 있는 것은 이미지입니다. 움직이는 파일은 애니메이션 GIF로 생성해 주세요.";
            return result;
        }
        var prompt = request.Prompt?.Trim();
        if (string.IsNullOrWhiteSpace(prompt))
        {
            result.Message = "이미지 생성 프롬프트가 없습니다.";
            return result;
        }

        var count = Math.Clamp(request.Count, 1, 4);
        for (var index = 0; index < count; index++)
        {
            var seed = Random.Shared.Next(1, 1_000_000);
            var url = BuildUrl(prompt, seed);
            progress?.Report($"키 없는 이미지 {index + 1}/{count} 생성 중...");
            try
            {
                using var response = await _client.GetAsync(
                    url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    var detail = response.StatusCode is HttpStatusCode.PaymentRequired or HttpStatusCode.TooManyRequests
                        ? "무료 이미지 요청 한도에 도달했습니다. 잠시 후 다시 시도해 주세요."
                        : $"이미지 생성 HTTP {(int)response.StatusCode}";
                    result.Attempts.Add(new MediaAttempt(false, ProviderName, detail));
                    result.Message = detail;
                    break;
                }
                if (response.Content.Headers.ContentLength is > 0 and var declared &&
                    declared > MediaByteValidator.MaxImageBytes)
                    throw new MediaServiceException(
                        $"응답 크기가 상한 {MediaByteValidator.MaxImageBytes / (1024 * 1024)}MB를 넘었습니다.");

                var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                var extension = MediaByteValidator.ValidateAndGetExtension(bytes, MediaKind.Image);
                result.Assets.Add(await ImportAsync(bytes, extension, prompt, cancellationToken).ConfigureAwait(false));
                result.Attempts.Add(new MediaAttempt(true, ProviderName, "생성 완료"));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                var message = ex is MediaServiceException ? ex.Message : "이미지 생성에 실패했습니다.";
                result.Attempts.Add(new MediaAttempt(false, ProviderName, message));
                result.Message = message;
                break;
            }
        }

        if (result.AnySuccess)
            result.Message = $"키 없는 이미지 {result.Assets.Count}개를 프로젝트에 추가할 준비가 되었습니다.";
        return result;
    }

    public Task<MediaAttempt> CheckAsync(ApiKeyEntry entry, CancellationToken cancellationToken) =>
        Task.FromResult(new MediaAttempt(true, ProviderName, "키 없이 사용 가능"));

    private string BuildUrl(string prompt, int seed)
    {
        var text = prompt.Length > MaxPromptChars ? prompt[..MaxPromptChars] : prompt;
        return $"{_endpoint}{Uri.EscapeDataString(text)}" +
               $"?width={ImageWidth.ToString(CultureInfo.InvariantCulture)}" +
               $"&height={ImageHeight.ToString(CultureInfo.InvariantCulture)}" +
               $"&seed={seed.ToString(CultureInfo.InvariantCulture)}&safe=true";
    }

    private static async Task<MediaGeneratedAsset> ImportAsync(
        byte[] bytes, string extension, string prompt, CancellationToken cancellationToken)
    {
        var temp = Path.Combine(Path.GetTempPath(), $"wssc-media-{Guid.NewGuid():N}{extension}");
        try
        {
            await File.WriteAllBytesAsync(temp, bytes, cancellationToken).ConfigureAwait(false);
            var asset = ProjectStore.ImportMedia(temp);
            return new MediaGeneratedAsset(asset, extension, MediaKind.Image, ProviderName, "classic",
                bytes.Length, prompt, string.Empty);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch { /* 임시 파일 정리 실패는 결과에 영향을 주지 않는다. */ }
        }
    }
}
