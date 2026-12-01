using ScreenSaverCraft.Core;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace ScreenSaverCraft.App.Ai;

/// <summary>사용자가 AI 생성기에 전달하는 요청.</summary>
internal sealed class AiGenerateRequest
{
    public string Prompt { get; init; } = string.Empty;
    public string Mood { get; init; } = "자동";
    public string? CustomText { get; init; }
    public bool UseAi { get; init; } = true;
}

internal enum GenerationSource { Ai, Preset }

/// <summary>옵션값이 제안 그대로인지 검증 중 바뀌었는지 보여 주는 변경 기록.</summary>
internal enum OptionChangeStatus { Accepted, Adjusted, Normalized, Rejected, Blocked, UserOverridden }

internal sealed record OptionChange(
    string Key,
    string Label,
    string Raw,
    string Final,
    OptionChangeStatus Status,
    string Detail)
{
    public string StatusText => Status switch
    {
        OptionChangeStatus.Accepted => "제안 반영",
        OptionChangeStatus.Adjusted => "범위 보정",
        OptionChangeStatus.Normalized => "형식 정규화",
        OptionChangeStatus.Rejected => "적용 안 함",
        OptionChangeStatus.Blocked => "차단됨",
        OptionChangeStatus.UserOverridden => "사용자 입력 우선",
        _ => "확인"
    };
}

/// <summary>자동 전환 시 어느 모델이 왜 실패했는지 남기는 공개용 이벤트. 응답 본문은 담지 않는다.</summary>
internal enum AiFailureKind
{
    Unknown,
    RateLimit,
    HttpError,
    Timeout,
    Network,
    InvalidJson,
    EmptyResponse,
    ContentFiltered,
    ModelMismatch,
    ModelUnavailable,
    ResponseTooLarge,
    Cancelled
}

internal sealed record AiFailureEvent(
    DateTimeOffset At,
    string Provider,
    string Phase,
    AiFailureKind Kind,
    int? HttpStatus,
    double? RetryAfterSeconds,
    long? LatencyMs,
    string Detail);

/// <summary>결과와 함께 표시할 생성 정보. 기존 4개 인자 호출은 그대로 유지한다.</summary>
internal sealed record AiGenerationResult(
    ScreenSaverProject Project,
    bool UsedFallback,
    string Message,
    string? Description,
    GenerationSource Source = GenerationSource.Ai,
    string? Provider = null,
    IReadOnlyList<AiFailureEvent>? Failures = null,
    IReadOnlyList<OptionChange>? Changes = null,
    string? Explanation = null);

internal sealed class AiChatRequest
{
    [JsonPropertyName("model")]
    public string Model { get; init; } = string.Empty;

    [JsonPropertyName("messages")]
    public IReadOnlyList<AiChatMessage> Messages { get; init; } = [];

    [JsonPropertyName("temperature")]
    public double Temperature { get; init; } = 0.4;

    // 상태 확인용 최소 요청에서 토큰 사용을 줄이기 위해 선택적으로 지정한다.
    [JsonPropertyName("max_tokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxTokens { get; init; }

    [JsonPropertyName("stream")]
    public bool Stream { get; init; } = false;
}

internal sealed class AiChatMessage
{
    [JsonPropertyName("role")]
    public string Role { get; init; } = "user";

    // 일부 무료 게이트웨이는 content를 문자열 대신 [{type:'text', text:'...'}] 배열로 반환한다.
    [JsonPropertyName("content")]
    [JsonConverter(typeof(AiTextContentConverter))]
    public string Content { get; init; } = string.Empty;
}

/// <summary>chat.content의 문자열/텍스트 파트 배열을 모두 받아들이는 변환기.</summary>
internal sealed class AiTextContentConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return reader.GetString() ?? string.Empty;
            case JsonTokenType.StartArray:
                using (var document = JsonDocument.ParseValue(ref reader))
                {
                    var parts = new List<string>();
                    foreach (var item in document.RootElement.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                            parts.Add(item.GetString() ?? string.Empty);
                        else if (item.ValueKind == JsonValueKind.Object &&
                                 item.TryGetProperty("text", out var text) &&
                                 text.ValueKind == JsonValueKind.String)
                            parts.Add(text.GetString() ?? string.Empty);
                    }
                    return string.Join(string.Empty, parts);
                }
            default:
                return string.Empty;
        }
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value ?? string.Empty);
}

internal sealed class AiChatResponse
{
    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("choices")]
    public List<AiChatChoice>? Choices { get; set; }

    // Responses API 계열 게이트웨이가 choices 대신 output_text를 주는 경우도 읽는다.
    [JsonPropertyName("output_text")]
    public string? OutputText { get; set; }

    [JsonPropertyName("error")]
    public JsonElement Error { get; set; }
}

internal sealed class AiChatChoice
{
    [JsonPropertyName("message")]
    public AiChatMessage? Message { get; set; }

    // 텍스트 완료 API를 흉내 내는 엔드포인트를 위한 대체 경로.
    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("finish_reason")]
    public string? FinishReason { get; set; }
}

/// <summary>생성과 연결 확인이 함께 쓰는 응답 봉투. 서버 모델과 종료 사유를 보존한다.</summary>
internal sealed record AiChatEnvelope(
    string Content,
    string? ServerModel,
    string? FinishReason,
    string? ErrorCode,
    bool UsedFallbackEndpoint = false);

/// <summary>AI가 반환해야 하는 프로젝트 형태. 옵션 값은 원시 JSON으로 받아 안전하게 변환한다.</summary>
internal sealed class AiGeneratedProject
{
    public string? Name { get; set; }
    public string? Template { get; set; }
    public string? Description { get; set; }
    public Dictionary<string, JsonElement>? Options { get; set; }
}

internal sealed class AiServiceException(
    string message,
    bool isRateLimit = false,
    bool isResponseError = false,
    Exception? inner = null,
    AiFailureKind kind = AiFailureKind.Unknown,
    HttpStatusCode? statusCode = null,
    TimeSpan? retryAfter = null,
    string? serverModel = null)
    : Exception(message, inner)
{
    /// <summary>402/429처럼 다음 모델로 넘어가야 하는 한도 오류인지 여부.</summary>
    public bool IsRateLimit { get; } = isRateLimit;

    /// <summary>연결은 됐지만 응답 내용이 쓸 수 없는 경우인지 여부.</summary>
    public bool IsResponseError { get; } = isResponseError;

    public AiFailureKind Kind { get; } = kind;

    public HttpStatusCode? StatusCode { get; } = statusCode;

    public TimeSpan? RetryAfter { get; } = retryAfter;

    public string? ServerModel { get; } = serverModel;
}

/// <summary>한국어 요구 사항으로 프로젝트 초안을 만드는 생성기.</summary>
internal interface IAiProjectGenerator
{
    /// <summary>실제 요청에 사용되는 모델 목록. UI 안내도 이 값을 사용한다.</summary>
    IReadOnlyList<AiProvider> Providers { get; }

    Task<AiGenerationResult> GenerateAsync(AiGenerateRequest request, CancellationToken cancellationToken);
}
