using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using ScreenSaverCraft.Core;

namespace ScreenSaverCraft.App.MediaAi;

internal interface IMediaGenerationService
{
    Task<MediaGenerationResult> GenerateAsync(
        MediaGenerateRequest request, IProgress<string>? progress, CancellationToken cancellationToken);

    Task<MediaAttempt> CheckAsync(ApiKeyEntry entry, CancellationToken cancellationToken);
}

/// <summary>
/// 사용자가 등록한 키로 이미지/영상을 생성하고, 결과 바이트를 앱이 만든 내부 자산으로 저장한다.
/// 서버가 준 경로는 절대 사용하지 않으며, 키는 오류 메시지에서 마스킹한다.
/// </summary>
internal sealed class MediaGenerationService(
    HttpClient? httpClient = null,
    IApiKeyStore? store = null,
    TimeSpan? pollInterval = null) : IMediaGenerationService
{
    private static readonly TimeSpan SubmitTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan JobTimeout = TimeSpan.FromMinutes(15);

    private readonly HttpClient _client = httpClient ?? new HttpClient();
    private readonly IApiKeyStore _store = store ?? new ApiKeyStore();
    private readonly TimeSpan _pollInterval = pollInterval ?? TimeSpan.FromSeconds(5);

    private sealed record GeneratedBytes(byte[] Bytes, string Model);

    public async Task<MediaGenerationResult> GenerateAsync(
        MediaGenerateRequest request, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var result = new MediaGenerationResult();
        var all = _store.Load(out var warning);
        if (!string.IsNullOrWhiteSpace(warning)) progress?.Report(warning);

        var entries = all
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Key) && entry.Supports(request.Kind))
            .ToList();

        if (!string.IsNullOrWhiteSpace(request.ProviderFilter) &&
            !request.ProviderFilter.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            entries = entries.Where(entry =>
                entry.Id.Equals(request.ProviderFilter, StringComparison.OrdinalIgnoreCase) ||
                entry.DisplayName.Equals(request.ProviderFilter, StringComparison.OrdinalIgnoreCase) ||
                entry.Provider.ToString().Equals(request.ProviderFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (entries.Count == 0)
        {
            result.Message = request.Kind == MediaKind.Image
                ? "사용 가능한 이미지 생성 키가 없습니다. 'API 키 관리'에서 키를 등록해 주세요."
                : "사용 가능한 영상 생성 키가 없습니다. Pollinations 또는 Runway 키를 등록해 주세요.";
            return result;
        }

        var count = request.Kind == MediaKind.Video ? 1 : Math.Clamp(request.Count, 1, 4);
        for (var index = 0; index < count; index++)
        {
            MediaGeneratedAsset? made = null;
            // 마지막에 성공한 키를 먼저 시도한다.
            foreach (var entry in entries.OrderByDescending(item => item.LastSuccess))
            {
                progress?.Report($"{entry.DisplayName}로 {MediaName(request.Kind)} {index + 1}/{count} 생성 중...");
                try
                {
                    var model = string.IsNullOrWhiteSpace(request.ModelOverride)
                        ? entry.EffectiveModel(request.Kind)
                        : request.ModelOverride.Trim();
                    var generated = await GenerateOneAsync(entry, request.Kind, request.Prompt, model,
                        request.DurationSeconds, cancellationToken);
                    var extension = MediaByteValidator.ValidateAndGetExtension(generated.Bytes, request.Kind);
                    made = await ImportAsync(generated, extension, entry, request, cancellationToken);

                    entry.LastSuccess = DateTimeOffset.UtcNow;
                    entry.LastError = null;
                    result.Attempts.Add(new MediaAttempt(true, entry.DisplayName, "생성 완료"));
                    _store.Save(all);
                    break;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    var message = Sanitize(ex.Message, entry.Key);
                    entry.LastError = message;
                    result.Attempts.Add(new MediaAttempt(false, entry.DisplayName, message));
                    progress?.Report($"{entry.DisplayName} 실패: {message}");
                    _store.Save(all);
                }
            }

            if (made is not null)
            {
                result.Assets.Add(made);
                continue;
            }

            result.Message = $"{MediaName(request.Kind)} {index + 1}개 생성에 사용할 수 있는 키가 없습니다.";
            break;
        }

        result.Message = result.AnySuccess
            ? $"{MediaName(request.Kind)} {result.Assets.Count}개를 프로젝트에 추가할 준비가 되었습니다."
            : result.Message;
        return result;
    }

    public async Task<MediaAttempt> CheckAsync(ApiKeyEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            if (entry.Provider == MediaProviderKind.Custom || string.IsNullOrWhiteSpace(entry.Key))
                return new MediaAttempt(true, entry.DisplayName, "사용자 정의 키는 생성 시점에 확인됩니다.");

            string url;
            var bearer = true;
            switch (entry.Provider)
            {
                case MediaProviderKind.Pollinations:
                    url = "https://gen.pollinations.ai/account/balance";
                    break;
                case MediaProviderKind.OpenAI:
                    url = "https://api.openai.com/v1/models";
                    break;
                case MediaProviderKind.Gemini:
                    url = "https://generativelanguage.googleapis.com/v1beta/models?key=" +
                          Uri.EscapeDataString(entry.Key);
                    bearer = false;
                    break;
                case MediaProviderKind.Runway:
                    url = "https://api.dev.runwayml.com/v1/avatars?limit=1";
                    break;
                default:
                    return new MediaAttempt(false, entry.DisplayName, "지원하지 않는 제공자입니다.");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (bearer) AddBearer(request, entry.Key);
            if (entry.Provider == MediaProviderKind.Runway) AddRunwayVersion(request);
            using var response = await SendAsync(request, TimeSpan.FromSeconds(25), cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new MediaServiceException($"HTTP {(int)response.StatusCode}: " +
                    await ErrorTextAsync(response, cancellationToken));

            var all = _store.Load(out _);
            var current = all.FirstOrDefault(item => item.Id == entry.Id);
            if (current is not null)
            {
                current.LastSuccess = DateTimeOffset.UtcNow;
                current.LastError = null;
                _store.Save(all);
            }
            return new MediaAttempt(true, entry.DisplayName, "사용 가능");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var message = Sanitize(ex.Message, entry.Key);
            var all = _store.Load(out _);
            var current = all.FirstOrDefault(item => item.Id == entry.Id);
            if (current is not null)
            {
                current.LastError = message;
                _store.Save(all);
            }
            return new MediaAttempt(false, entry.DisplayName, message);
        }
    }

    private async Task<GeneratedBytes> GenerateOneAsync(
        ApiKeyEntry entry, MediaKind kind, string prompt, string model, int duration, CancellationToken cancellationToken)
    {
        return entry.Provider switch
        {
            MediaProviderKind.Pollinations => await PollinationsAsync(entry, kind, prompt, model, duration, cancellationToken),
            MediaProviderKind.OpenAI => await OpenAIAsync(entry, prompt, model, cancellationToken),
            MediaProviderKind.Gemini => await GeminiAsync(entry, prompt, model, cancellationToken),
            MediaProviderKind.Runway => await RunwayAsync(entry, prompt, model, duration, cancellationToken),
            MediaProviderKind.Custom => await CustomAsync(entry, kind, prompt, model, cancellationToken),
            _ => throw new MediaServiceException("지원하지 않는 제공자입니다.")
        };
    }

    private async Task<GeneratedBytes> PollinationsAsync(
        ApiKeyEntry entry, MediaKind kind, string prompt, string model, int duration, CancellationToken cancellationToken)
    {
        var route = kind == MediaKind.Image ? "image" : "video";
        var url = $"https://gen.pollinations.ai/{route}/{Uri.EscapeDataString(prompt)}" +
                  $"?model={Uri.EscapeDataString(model)}";
        if (kind == MediaKind.Video) url += $"&duration={Math.Clamp(duration, 2, 10)}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        AddBearer(request, entry.Key);
        if (kind == MediaKind.Video) request.Headers.TryAddWithoutValidation("Prefer", "respond-async");
        using var response = await SendAsync(request, SubmitTimeout, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new MediaServiceException($"Pollinations HTTP {(int)response.StatusCode}: " +
                await ErrorTextAsync(response, cancellationToken));

        var contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
        if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (response.StatusCode == HttpStatusCode.Accepted || JsonPathLite.ReadString(root, "id") is not null)
                return new GeneratedBytes(
                    await PollinationsJobAsync(entry, kind, root, cancellationToken), model);
            var mediaUrl = JsonPathLite.ReadString(root, "data.0.url") ?? JsonPathLite.ReadString(root, "url")
                ?? throw new MediaServiceException("Pollinations 응답에서 미디어 URL을 찾지 못했습니다.");
            return new GeneratedBytes(
                await DownloadAsync(mediaUrl, entry, attachAuth: false, kind, cancellationToken), model);
        }

        return new GeneratedBytes(
            await ReadBoundedAsync(response, kind == MediaKind.Image ? MediaByteValidator.MaxImageBytes : MediaByteValidator.MaxVideoBytes,
                cancellationToken), model);
    }

    private async Task<byte[]> PollinationsJobAsync(
        ApiKeyEntry entry, MediaKind kind, JsonElement submitted, CancellationToken cancellationToken)
    {
        var id = JsonPathLite.ReadString(submitted, "id")
            ?? throw new MediaServiceException("Pollinations 작업 ID를 찾지 못했습니다.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(JobTimeout);
        while (true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                "https://gen.pollinations.ai/v1/jobs/" + Uri.EscapeDataString(id));
            AddBearer(request, entry.Key);
            using var response = await SendAsync(request, TimeSpan.FromSeconds(30), linked.Token);
            if (!response.IsSuccessStatusCode)
                throw new MediaServiceException($"작업 확인 HTTP {(int)response.StatusCode}: " +
                    await ErrorTextAsync(response, linked.Token));

            var body = await response.Content.ReadAsStringAsync(linked.Token);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var status = JsonPathLite.ReadString(root, "status") ?? string.Empty;
            if (status.Equals("succeeded", StringComparison.OrdinalIgnoreCase))
            {
                var resultUrl = JsonPathLite.ReadString(root, "result_url")
                    ?? $"https://gen.pollinations.ai/v1/jobs/{Uri.EscapeDataString(id)}/result";
                return await DownloadAsync(resultUrl, entry, attachAuth: true, kind, linked.Token);
            }
            if (status.Equals("failed", StringComparison.OrdinalIgnoreCase))
                throw new MediaServiceException("Pollinations 생성이 실패했습니다: " +
                    Truncate(JsonPathLite.ReadString(root, "error") ?? "오류 정보 없음", 200));

            await Task.Delay(_pollInterval, linked.Token);
        }
    }

    private async Task<GeneratedBytes> OpenAIAsync(
        ApiKeyEntry entry, string prompt, string model, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new
        {
            model,
            prompt,
            n = 1,
            size = "1024x1024"
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/images/generations")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        AddBearer(request, entry.Key);
        using var response = await SendAsync(request, SubmitTimeout, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new MediaServiceException($"OpenAI HTTP {(int)response.StatusCode}: " +
                await ErrorTextAsync(response, cancellationToken));

        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var base64 = JsonPathLite.ReadString(root, "data.0.b64_json");
        if (!string.IsNullOrWhiteSpace(base64)) return new GeneratedBytes(DecodeBase64(base64), model);
        var url = JsonPathLite.ReadString(root, "data.0.url")
            ?? throw new MediaServiceException("OpenAI 응답에서 이미지를 찾지 못했습니다.");
        return new GeneratedBytes(await DownloadAsync(url, entry, attachAuth: false, MediaKind.Image, cancellationToken), model);
    }

    private async Task<GeneratedBytes> GeminiAsync(
        ApiKeyEntry entry, string prompt, string model, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new
        {
            model,
            input = new object[] { new { type = "text", text = prompt } }
        });
        using var request = new HttpRequestMessage(HttpMethod.Post,
            "https://generativelanguage.googleapis.com/v1beta/interactions")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("x-goog-api-key", entry.Key);
        request.Headers.TryAddWithoutValidation("Api-Revision", "2026-05-20");
        using var response = await SendAsync(request, SubmitTimeout, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new MediaServiceException($"Gemini HTTP {(int)response.StatusCode}: " +
                await ErrorTextAsync(response, cancellationToken));

        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var base64 = JsonPathLite.ReadString(root, "output_image.data")
            ?? FindInlineData(root)
            ?? throw new MediaServiceException("Gemini 응답에서 이미지를 찾지 못했습니다.");
        return new GeneratedBytes(DecodeBase64(base64), model);
    }

    private static string? FindInlineData(JsonElement root)
    {
        for (var candidate = 0; candidate < 4; candidate++)
        for (var part = 0; part < 8; part++)
        {
            var value = JsonPathLite.ReadString(root,
                $"candidates.{candidate}.content.parts.{part}.inlineData.data");
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return null;
    }

    private async Task<GeneratedBytes> RunwayAsync(
        ApiKeyEntry entry, string prompt, string model, int duration, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new
        {
            model,
            promptText = prompt,
            ratio = "1280:720",
            duration = Math.Clamp(duration, 4, 10)
        });
        using var submit = new HttpRequestMessage(HttpMethod.Post,
            "https://api.dev.runwayml.com/v1/text_to_video")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        AddBearer(submit, entry.Key);
        AddRunwayVersion(submit);
        using var submittedResponse = await SendAsync(submit, SubmitTimeout, cancellationToken);
        if (!submittedResponse.IsSuccessStatusCode)
            throw new MediaServiceException($"Runway HTTP {(int)submittedResponse.StatusCode}: " +
                await ErrorTextAsync(submittedResponse, cancellationToken));

        var submittedText = await submittedResponse.Content.ReadAsStringAsync(cancellationToken);
        using var submittedDocument = JsonDocument.Parse(submittedText);
        var id = JsonPathLite.ReadString(submittedDocument.RootElement, "id")
            ?? throw new MediaServiceException("Runway 작업 ID를 찾지 못했습니다.");

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(JobTimeout);
        while (true)
        {
            using var poll = new HttpRequestMessage(HttpMethod.Get,
                "https://api.dev.runwayml.com/v1/tasks/" + Uri.EscapeDataString(id));
            AddBearer(poll, entry.Key);
            AddRunwayVersion(poll);
            using var response = await SendAsync(poll, TimeSpan.FromSeconds(30), linked.Token);
            if (!response.IsSuccessStatusCode)
                throw new MediaServiceException($"Runway 작업 확인 HTTP {(int)response.StatusCode}: " +
                    await ErrorTextAsync(response, linked.Token));

            var pollText = await response.Content.ReadAsStringAsync(linked.Token);
            using var document = JsonDocument.Parse(pollText);
            var root = document.RootElement;
            var status = JsonPathLite.ReadString(root, "status") ?? string.Empty;
            if (status.Equals("SUCCEEDED", StringComparison.OrdinalIgnoreCase))
            {
                var url = JsonPathLite.ReadString(root, "output.0")
                    ?? throw new MediaServiceException("Runway 응답에서 영상 URL을 찾지 못했습니다.");
                return new GeneratedBytes(
                    await DownloadAsync(url, entry, attachAuth: false, MediaKind.Video, linked.Token), model);
            }
            if (status.Equals("FAILED", StringComparison.OrdinalIgnoreCase) ||
                status.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase))
                throw new MediaServiceException("Runway 생성이 실패했습니다: " +
                    Truncate(JsonPathLite.ReadString(root, "failure") ?? "오류 정보 없음", 200));

            await Task.Delay(_pollInterval, linked.Token);
        }
    }

    private async Task<GeneratedBytes> CustomAsync(
        ApiKeyEntry entry, MediaKind kind, string prompt, string model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(entry.Endpoint) || !entry.Endpoint.Contains("{prompt}", StringComparison.Ordinal))
            throw new MediaServiceException("사용자 정의 엔드포인트에는 {prompt} 자리표시자가 필요합니다.");

        var url = entry.Endpoint
            .Replace("{prompt}", Uri.EscapeDataString(prompt))
            .Replace("{model}", Uri.EscapeDataString(model));
        using var request = new HttpRequestMessage(entry.UsePost ? HttpMethod.Post : HttpMethod.Get, url);
        ApplyCustomAuth(request, entry);
        if (entry.UsePost)
        {
            var body = JsonSerializer.Serialize(new { prompt, model });
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await SendAsync(request, SubmitTimeout, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new MediaServiceException($"사용자 정의 HTTP {(int)response.StatusCode}: " +
                await ErrorTextAsync(response, cancellationToken));

        if (entry.ResponseMode == MediaResponseMode.Raw)
            return new GeneratedBytes(
                await ReadBoundedAsync(response,
                    kind == MediaKind.Image ? MediaByteValidator.MaxImageBytes : MediaByteValidator.MaxVideoBytes,
                    cancellationToken), model);

        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(text);
        var value = JsonPathLite.ReadString(document.RootElement, entry.ResponsePath)
            ?? throw new MediaServiceException($"응답 경로 '{entry.ResponsePath}'에서 값을 찾지 못했습니다.");
        if (entry.ResponseMode == MediaResponseMode.Url)
            return new GeneratedBytes(await DownloadAsync(value, entry, attachAuth: true, kind, cancellationToken), model);
        return new GeneratedBytes(DecodeBase64(value), model);
    }

    private async Task<MediaGeneratedAsset> ImportAsync(
        GeneratedBytes generated, string extension, ApiKeyEntry entry,
        MediaGenerateRequest request, CancellationToken cancellationToken)
    {
        var temp = Path.Combine(Path.GetTempPath(), $"wssc-media-{Guid.NewGuid():N}{extension}");
        try
        {
            await File.WriteAllBytesAsync(temp, generated.Bytes, cancellationToken);
            var asset = ProjectStore.ImportMedia(temp);
            return new MediaGeneratedAsset(asset, extension, request.Kind,
                ApiKeyEntry.ProviderName(entry.Provider), generated.Model, generated.Bytes.Length,
                request.Prompt, entry.Id);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private async Task<byte[]> DownloadAsync(
        string url, ApiKeyEntry entry, bool attachAuth, MediaKind kind, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            throw new MediaServiceException("안전하지 않은 미디어 URL입니다.");

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (attachAuth && entry.Provider == MediaProviderKind.Custom) ApplyCustomAuth(request, entry);
        if (attachAuth && entry.Provider == MediaProviderKind.Pollinations) AddBearer(request, entry.Key);
        if (entry.Provider == MediaProviderKind.Runway) AddRunwayVersion(request);
        using var response = await SendAsync(request, DownloadTimeout, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new MediaServiceException($"미디어 다운로드 HTTP {(int)response.StatusCode}: " +
                await ErrorTextAsync(response, cancellationToken));

        return await ReadBoundedAsync(response,
            kind == MediaKind.Image ? MediaByteValidator.MaxImageBytes : MediaByteValidator.MaxVideoBytes,
            cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);
        return await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token);
    }

    private static async Task<byte[]> ReadBoundedAsync(
        HttpResponseMessage response, long limit, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is > 0 and var length && length > limit)
            throw new MediaServiceException($"응답 크기가 상한 {limit / (1024 * 1024)}MB를 넘었습니다.");
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (bytes.Length > limit)
            throw new MediaServiceException($"응답 크기가 상한 {limit / (1024 * 1024)}MB를 넘었습니다.");
        return bytes;
    }

    private static async Task<string> ErrorTextAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(body);
            var message = JsonPathLite.ReadString(document.RootElement, "error.message")
                ?? JsonPathLite.ReadString(document.RootElement, "error")
                ?? JsonPathLite.ReadString(document.RootElement, "message")
                ?? body;
            return Truncate(message, 200);
        }
        catch
        {
            return "(응답 본문을 읽지 못했습니다.)";
        }
    }

    private static byte[] DecodeBase64(string value)
    {
        var comma = value.IndexOf(',');
        var payload = comma >= 0 && value.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            ? value[(comma + 1)..]
            : value;
        try
        {
            return Convert.FromBase64String(payload.Trim());
        }
        catch (FormatException)
        {
            throw new MediaServiceException("이미지/영상 데이터를 해석할 수 없습니다.");
        }
    }

    private static void AddBearer(HttpRequestMessage request, string key) =>
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);

    private static void AddRunwayVersion(HttpRequestMessage request) =>
        request.Headers.TryAddWithoutValidation("X-Runway-Version", "2024-11-06");

    private static void ApplyCustomAuth(HttpRequestMessage request, ApiKeyEntry entry)
    {
        if (string.IsNullOrEmpty(entry.Key)) return;
        switch (entry.Auth)
        {
            case MediaAuthMode.Bearer:
                AddBearer(request, entry.Key);
                break;
            case MediaAuthMode.Header:
                var header = string.IsNullOrWhiteSpace(entry.AuthHeader) ? "X-API-Key" : entry.AuthHeader.Trim();
                request.Headers.TryAddWithoutValidation(header, entry.Key);
                break;
            case MediaAuthMode.Query:
                var uri = request.RequestUri!;
                var separator = string.IsNullOrEmpty(uri.Query) ? "?" : "&";
                request.RequestUri = new Uri(uri + separator + "key=" + Uri.EscapeDataString(entry.Key));
                break;
        }
    }

    private static string Sanitize(string message, string key) =>
        string.IsNullOrEmpty(key) ? Truncate(message, 300) : Truncate(message.Replace(key, "***", StringComparison.Ordinal), 300);

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "...";

    private static string MediaName(MediaKind kind) => kind == MediaKind.Image ? "이미지" : "영상";
}
