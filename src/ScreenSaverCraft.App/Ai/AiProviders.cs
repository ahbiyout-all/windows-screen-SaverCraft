using System;
using System.Collections.Generic;
using System.Linq;

namespace ScreenSaverCraft.App.Ai;

/// <summary>외부에서 키 없는 무료 AI 후보를 찾기 위한 검증된 목록·안내 사이트.</summary>
public sealed record KeylessDirectorySource(
    string Name,
    string PageUrl,
    string? MachineReadableUrl,
    string AccessMethod)
{
    public string Summary
    {
        get
        {
            var feed = string.IsNullOrWhiteSpace(MachineReadableUrl) ? string.Empty : "\nFeed: " + MachineReadableUrl;
            return Name + "\n" + PageUrl + feed + "\n접근: " + AccessMethod;
        }
    }
}

/// <summary>모델 특성에 맞춘 프롬프트·요청 방식을 구분한다.</summary>
internal enum AiPromptStyle
{
    /// <summary>형식 오류에 민감한 모델. JSON 외 텍스트를 강하게 금지한다.</summary>
    StrictJson,
    /// <summary>짧은 응답에 강한 모델. 핵심 옵션 개수를 낮춘다.</summary>
    Concise,
    /// <summary>기본 균형 프로파일.</summary>
    Balanced,
    /// <summary>소형 모델. 중첩·긴 지시를 줄이고 단순한 평면 JSON을 요구한다.</summary>
    Compact
}

/// <summary>
/// 키 없이 호출되는 모델마다 다른 자동작업 방식을 적용하기 위한 설정.
/// 역할은 UI 안내용이며, 실제 차이는 온도·토큰 상한·프롬프트 지시로 반영된다.
/// </summary>
internal sealed record AiProviderProfile(
    string Role,
    string Automation,
    AiPromptStyle Style,
    double Temperature,
    int MaxTokens);

/// <summary>
/// API 키·가입 없이 호출 가능한 OpenAI 호환 무료 모델.
/// <see cref="FallbackEndpoint"/>은 같은 모델을 제공하는 공식 대체 게이트웨이이며,
/// 주 엔드포인트가 일시적으로 연결되지 않을 때만 한 번 다시 시도한다.
/// </summary>
internal sealed record AiProvider(
    string Id,
    string Endpoint,
    string Model,
    string DisplayName,
    AiProviderProfile? Profile = null,
    string? FallbackEndpoint = null,
    bool AcceptAnyServerModel = false,
    IReadOnlyList<string>? ServerModelAliases = null,
    string? ApiKey = null,
    string? AuthHeader = null,
    string? AuthScheme = null)
{
    private const string PollinationsEndpoint = "https://text.pollinations.ai/openai";
    private const string KiloEndpoint = "https://api.kilo.ai/api/gateway/chat/completions";
    private const string KiloAltEndpoint = "https://ai-gateway.kilo.ai/api/v1/chat/completions";

    /// <summary>
    /// 키 없는 무료 AI 목록·접근 방법을 찾을 수 있는 사이트.
    /// 외부 목록은 후보 검색용이며, 실제 등록 전에는 keyless·OpenAI 호환·연결·JSON 품질을 다시 검증한다.
    /// </summary>
    public static readonly IReadOnlyList<KeylessDirectorySource> KeylessDirectorySources =
    [
        new("Free LLM API Hub",
            "https://freellmapihub.com/",
            "https://freellmapihub.com/api/v1/providers.json",
            "machine-readable providers.json · anonymous_access · Kilo/OVHcloud/AI Horde · openai_base_url + models_free 확인"),
        new("FreeLLMAPI · API key 없이 LLM",
            "https://freellmapi.co/free-llm-api-no-signup",
            null,
            "OVHcloud(무가입·무키) · Kilo(:free + kilo-auto/free) · AI Horde(익명 큐·저속·이 앱 자동 등록 제외) · 모델 목록·한도·개인정보 확인"),
        new("AIBlogly · Free AI API Without an API Key",
            "https://www.aiblogly.com/how-to-use-free-ai-api-without-api-key",
            null,
            "Kilo AI Gateway + OVHcloud · no-key · OpenAI 호환 base URL + model · 현재 model list·무료 제공 상태 재확인")
    ];

    /// <summary>키·가입 없이 호출되는 모델. 실제 요청 모델 ID와 표시 이름을 일치시킨 목록.</summary>
    public static readonly IReadOnlyList<AiProvider> KeylessDefaults =
    [
        new("pollinations", PollinationsEndpoint, "openai-fast", "Pollinations openai-fast",
            new AiProviderProfile("빠른 생성", "간결 JSON 우선", AiPromptStyle.Concise, 0.2, 2048),
            ServerModelAliases: ["gpt-oss-20b"]),
        new("kilo-auto", KiloEndpoint, "kilo-auto/free", "Kilo Auto Free",
            new AiProviderProfile("자동 라우팅", "균형 생성", AiPromptStyle.Balanced, 0.2, 2048),
            KiloAltEndpoint, AcceptAnyServerModel: true),
        new("kilo-ling", KiloEndpoint, "inclusionai/ling-3.2-flash:free", "Kilo Ling 3.2 Flash",
            new AiProviderProfile("빠른 한국어", "짧은 한국어 설명", AiPromptStyle.Concise, 0.2, 2048),
            KiloAltEndpoint),
        new("kilo-baidu", KiloEndpoint, "baidu/ernie-5.5-flash-preview:free", "Kilo Baidu Ernie Flash",
            new AiProviderProfile("다국어 생성", "한국어 이름·설명 명시", AiPromptStyle.Balanced, 0.2, 2048),
            KiloAltEndpoint),
        new("kilo-beam", KiloEndpoint, "reflection/beam-free", "Kilo Reflection Beam",
            new AiProviderProfile("추론형", "자가 점검 후 JSON", AiPromptStyle.StrictJson, 0.1, 2048),
            KiloAltEndpoint),
        new("kilo-lfm", KiloEndpoint, "liquid/lfm-3-1.7b:free", "Kilo Liquid LFM 1.7B",
            new AiProviderProfile("소형 경량", "단순 평면 JSON", AiPromptStyle.Compact, 0.2, 1536),
            KiloAltEndpoint),
        // Kilo 카탈로그에서 현재 무료로 제공되는 모델. 실제 최소 요청과 JSON 생성 응답을 확인했다.
        new("kilo-super", KiloEndpoint, "nvidia/nemotron-3.5-super-vl:free", "Kilo Nemotron Super",
            new AiProviderProfile("구조화 생성", "JSON 형식 우선", AiPromptStyle.StrictJson, 0.1, 2048),
            KiloAltEndpoint),
        new("kilo-openrouter", KiloEndpoint, "openrouter/free", "Kilo OpenRouter Free",
            new AiProviderProfile("무료풀 라우팅", "가용 모델 자동 선택", AiPromptStyle.Balanced, 0.2, 2048),
            KiloAltEndpoint, AcceptAnyServerModel: true),
        new("kilo-particle", KiloEndpoint, "particle-ai/particle-1:free", "Kilo Particle 1",
            new AiProviderProfile("균형 생성", "짧은 옵션 유지", AiPromptStyle.Concise, 0.2, 1536),
            KiloAltEndpoint),
        new("kilo-flint", KiloEndpoint, "recursive/flint-v1.0:free", "Kilo Recursive Flint",
            new AiProviderProfile("결정적 형식", "JSON 키 순서 고정", AiPromptStyle.StrictJson, 0.1, 2048),
            KiloAltEndpoint),
        new("kilo-glyph", KiloEndpoint, "stealth/glyph-cluster", "Kilo Glyph Cluster",
            new AiProviderProfile("다양한 표현", "핵심 옵션만 지정", AiPromptStyle.Concise, 0.2, 1536),
            KiloAltEndpoint)
    ];

    /// <summary>주입되거나 사용자 지정된 제공자도 같은 프로파일 규칙을 따른다.</summary>
    public AiProviderProfile EffectiveProfile => Profile ?? ProfileFor(Id);

    // 인덱스 대신 ID로 찾아 목록 순서가 바뀌어도 프로파일이 어긋나지 않게 한다.
    private static AiProviderProfile ProfileFor(string id) =>
        KeylessDefaults.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))?.Profile
        ?? new AiProviderProfile("사용자 지정", "표준 요청", AiPromptStyle.Balanced, 0.2, 2048);

    /// <summary>고급 사용자가 지정한 단일 엔드포인트가 있으면 그것만 사용한다.</summary>
    public static IReadOnlyList<AiProvider> Resolve()
    {
        var endpoint = Environment.GetEnvironmentVariable("WSSC_AI_ENDPOINT");
        if (string.IsNullOrWhiteSpace(endpoint)) return KeylessDefaults;

        var model = Environment.GetEnvironmentVariable("WSSC_AI_MODEL");
        // 모델을 알 수 없으면 임의의 이름을 추측해 요청하지 않는다. 두 값이 함께 있어야 재정의로 본다.
        if (string.IsNullOrWhiteSpace(model)) return KeylessDefaults;
        return [new AiProvider("custom", endpoint, model, "사용자 지정")];
    }
}
