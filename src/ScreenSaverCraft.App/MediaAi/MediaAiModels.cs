using System.Text.Json.Serialization;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>사용자가 직접 등록하는 미디어 생성 제공자.</summary>
internal enum MediaProviderKind
{
    Pollinations,
    OpenAI,
    Gemini,
    Runway,
    Custom
}

internal enum MediaKind
{
    Image,
    Video
}

/// <summary>사용자 정의 엔드포인트의 인증 방식.</summary>
internal enum MediaAuthMode
{
    Bearer,
    Query,
    Header,
    None
}

/// <summary>사용자 정의 엔드포인트의 응답에서 결과를 읽는 방식.</summary>
internal enum MediaResponseMode
{
    Base64,
    Url,
    Raw
}

/// <summary>키 저장소 추상화. 테스트에서는 메모리 구현을 사용한다.</summary>
internal interface IApiKeyStore
{
    List<ApiKeyEntry> Load(out string? warning);
    void Save(IReadOnlyList<ApiKeyEntry> entries);
}

/// <summary>암호화되어 보관되는 API 키 한 건. 평문 키는 메모리에만 존재한다.</summary>
internal sealed class ApiKeyEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public MediaProviderKind Provider { get; set; } = MediaProviderKind.Pollinations;
    public string Label { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;

    // 사용자 정의 엔드포인트 전용 설정
    public string Endpoint { get; set; } = string.Empty;
    public MediaAuthMode Auth { get; set; } = MediaAuthMode.Bearer;
    public string AuthHeader { get; set; } = "Authorization";
    public MediaResponseMode ResponseMode { get; set; } = MediaResponseMode.Base64;
    public string ResponsePath { get; set; } = "data.0.b64_json";
    public MediaKind CustomKind { get; set; } = MediaKind.Image;
    public bool UsePost { get; set; } = false;

    public DateTimeOffset Created { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastSuccess { get; set; }
    public string? LastError { get; set; }

    [JsonIgnore]
    public string MaskedKey => Mask(Key);

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Label)
        ? ProviderName(Provider)
        : Label;

    public static string ProviderName(MediaProviderKind provider) => provider switch
    {
        MediaProviderKind.Pollinations => "Pollinations",
        MediaProviderKind.OpenAI => "OpenAI",
        MediaProviderKind.Gemini => "Google Gemini",
        MediaProviderKind.Runway => "Runway",
        MediaProviderKind.Custom => "사용자 정의",
        _ => provider.ToString()
    };

    public static string Mask(string? key)
    {
        if (string.IsNullOrEmpty(key)) return "(없음)";
        var tail = key.Length <= 4 ? key : key[^4..];
        return new string('*', Math.Min(8, Math.Max(0, key.Length - 4))) + tail;
    }

    public bool Supports(MediaKind kind) => Provider switch
    {
        MediaProviderKind.OpenAI or MediaProviderKind.Gemini => kind == MediaKind.Image,
        MediaProviderKind.Runway => kind == MediaKind.Video,
        _ => true
    };

    public string DefaultModel(MediaKind kind) => Provider switch
    {
        MediaProviderKind.Pollinations => kind == MediaKind.Image
            ? "black-forest-labs/flux.1-schnell"
            : "google/veo-3.1-fast",
        MediaProviderKind.OpenAI => "gpt-image-2.5-sunburst",
        MediaProviderKind.Gemini => "gemini-nano-banana-2.1",
        MediaProviderKind.Runway => "seedance2_5",
        _ => string.Empty
    };

    public string EffectiveModel(MediaKind kind) =>
        string.IsNullOrWhiteSpace(Model) ? DefaultModel(kind) : Model.Trim();
}

/// <summary>생성 요청. AI가 경로를 지정할 수 없으므로 프롬프트와 옵션만 담는다.</summary>
internal sealed record MediaGenerateRequest(
    MediaKind Kind,
    string Prompt,
    string? ProviderFilter,
    string? ModelOverride,
    int Count,
    int DurationSeconds);

/// <summary>프로젝트에 추가할 수 있도록 내부 자산 이름으로 저장된 결과.</summary>
internal sealed record MediaGeneratedAsset(
    string AssetName,
    string Extension,
    MediaKind Kind,
    string Provider,
    string Model,
    long Bytes,
    string Prompt,
    string ApiKeyId);

internal sealed record MediaAttempt(bool Ok, string Provider, string Message);

internal sealed class MediaGenerationResult
{
    public List<MediaGeneratedAsset> Assets { get; } = [];
    public List<MediaAttempt> Attempts { get; } = [];
    public string Message { get; set; } = string.Empty;
    public bool AnySuccess => Assets.Count > 0;
}

internal sealed class MediaServiceException(string message, Exception? inner = null)
    : Exception(message, inner);
