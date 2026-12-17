using ScreenSaverCraft.Core;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ScreenSaverCraft.App.Ai;

/// <summary>
/// 사용자 요구 사항을 읽어 keyless 무료 모델 중 어느 제공자를 먼저 쓸지 자동 배정한다.
/// 결과는 실제 응답 전에 다시 검증되며, 한 곳이 실패하면 이 순서대로 다음 모델을 시도한다.
/// </summary>
internal static class AiProviderRouter
{
    private static readonly string[] FastWords =
        ["빠르게", "빠른", "빨리", "급하게", "짧게", "간단", "단순", "미니멀", "fast", "quick", "simple", "short"];
    private static readonly string[] CompactWords =
        ["빠르게", "간단", "단순", "미니멀", "깔끔", "작게", "적게", "짧게", "compact", "minimal"];
    private static readonly string[] StrictWords =
        ["정확", "형식", "json", "스키마", "범위", "step", "옵션", "색상", "속도", "개수", "맞춤", "검증", "오류", "invalid"];
    private static readonly string[] CreativeWords =
        ["화려", "창의", "디자인", "아트", "예술", "생동", "몽환", "신비", "빛", "컬러", "색감", "creative", "vivid", "fancy"];
    private static readonly string[] ReasoningWords =
        ["복잡", "정교", "추론", "다양", "배치", "맞춰", "분위기", "reasoning", "complex", "detailed"];
    private static readonly string[] MultilingualWords =
        ["다국어", "영어", "한글", "한국어", "한영", "번역", "multilingual", "english", "korean"];

    public static AiRequirementProfile Analyze(AiGenerateRequest request)
    {
        var raw = (request.Prompt ?? string.Empty) + " " + (request.Mood ?? string.Empty);
        var normalized = AiPromptAnalyzer.Normalize(raw);
        var analysis = AiPromptAnalyzer.Analyze(request.Prompt ?? string.Empty, request.Mood);
        var needs = new List<string> { "한국어", "정확한 JSON·옵션" };

        var fast = ContainsAny(normalized, FastWords);
        var compact = ContainsAny(normalized, CompactWords);
        var strictAccuracy = true; // 모든 응답은 schema·range·select 검증을 거친다.
        var creative = ContainsAny(normalized, CreativeWords) || analysis.Adjectives.Count > 0;
        var reasoning = ContainsAny(normalized, ReasoningWords) ||
            analysis.Template is Templates.ThreeDShape or Templates.ThreeDGalaxy or Templates.ThreeDParticles or Templates.Fireworks;
        var multilingual = ContainsAny(normalized, MultilingualWords);

        if (fast) needs.Add("빠른 응답");
        if (compact) needs.Add("단순·작은 응답");
        if (creative) needs.Add("창의적 디자인");
        if (reasoning) needs.Add("복잡한 요구 분석");
        if (multilingual) needs.Add("다국어");
        if (ContainsAny(normalized, StrictWords)) needs.Add("명시적 범위·선택형 요구");

        return new AiRequirementProfile(
            analysis.Template,
            analysis.PresetId,
            analysis.Mood,
            analysis.Evidence,
            Korean: true,
            Fast: fast,
            Compact: compact,
            StrictAccuracy: strictAccuracy || ContainsAny(normalized, StrictWords),
            Creative: creative,
            Reasoning: reasoning,
            Multilingual: multilingual,
            Needs: needs.Distinct().ToArray());
    }

    public static IReadOnlyList<AiProvider> OrderForRequest(
        IReadOnlyList<AiProvider> providers,
        AiGenerateRequest request,
        Func<string, AiModelHealth>? health = null,
        Func<string, AiModelStatus>? status = null)
    {
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(request);
        if (providers.Count <= 1) return providers.ToArray();
        // 사용자 지정 단일 엔드포인트는 자동 배정 대상이 아니라 강제 선택이다.
        if (providers.Any(p => p.Id == "custom") && providers.Count == 1) return providers.ToArray();

        var requirements = Analyze(request);
        return Rank(providers, requirements, health, status).Select(item => item.Provider).ToArray();
    }

    public static IReadOnlyList<AiProviderAssignment> Rank(
        IReadOnlyList<AiProvider> providers,
        AiGenerateRequest request,
        Func<string, AiModelHealth>? health = null,
        Func<string, AiModelStatus>? status = null)
    {
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(request);
        return Rank(providers, Analyze(request), health, status);
    }

    private static IReadOnlyList<AiProviderAssignment> Rank(
        IReadOnlyList<AiProvider> providers,
        AiRequirementProfile requirements,
        Func<string, AiModelHealth>? health,
        Func<string, AiModelStatus>? status)
    {
        var results = new List<(AiProviderAssignment Assignment, int Index)>();
        for (var index = 0; index < providers.Count; index++)
        {
            var provider = providers[index];
            var (score, reasons) = Score(provider, requirements,
                health?.Invoke(provider.Id), status?.Invoke(provider.Id));
            results.Add((new AiProviderAssignment(provider, score, reasons, requirements), index));
        }
        return results
            .OrderByDescending(item => item.Assignment.Score)
            .ThenBy(item => item.Index)
            .Select(item => item.Assignment)
            .ToArray();
    }

    private static (int Score, IReadOnlyList<string> Reasons) Score(
        AiProvider provider,
        AiRequirementProfile req,
        AiModelHealth? health,
        AiModelStatus? status)
    {
        var id = provider.Id ?? string.Empty;
        var profile = provider.EffectiveProfile;
        var score = 10;
        var reasons = new List<string>();

        void Add(int points, string reason)
        {
            score += points;
            reasons.Add(reason);
        }

        if (id == "custom")
        {
            Add(10_000, "사용자 지정 모델 강제 선택");
            return (score, reasons);
        }

        if (req.Korean)
        {
            if (id == "kilo-ling") Add(28, "빠른 한국어");
            else if (id == "kilo-baidu") Add(12, "다국어·한국어 표현");
            else if (id == "kilo-auto") Add(8, "한국어 균형 생성");
            else if (id == "kilo-openrouter") Add(6, "한국어 모델 자동 선택");
        }

        switch (profile.Style)
        {
            case AiPromptStyle.StrictJson when req.StrictAccuracy:
                Add(22, "JSON 엄격 형식");
                break;
            case AiPromptStyle.Concise when req.Fast:
                Add(14, "간결 응답");
                break;
            case AiPromptStyle.Compact when req.Compact:
                Add(24, "평면·작은 응답");
                break;
            case AiPromptStyle.Balanced when req.Creative:
                Add(8, "균형 잡힌 생성");
                break;
        }

        if (req.StrictAccuracy)
        {
            if (id == "kilo-flint") Add(26, "결정적 JSON 형식");
            if (id == "kilo-super") Add(24, "구조화 생성");
            if (id == "kilo-beam") Add(22, "자가 점검 후 JSON");
            if (id == "kilo-auto") Add(10, "균형 폴백");
            if (id == "kilo-openrouter") Add(12, "무료 모델 자동 선택");
            if (id == "kilo-glyph") Add(8, "핵심 옵션 유지");
            if (id == "kilo-ling") Add(4, "짧은 한국어 JSON");
        }

        if (req.Fast)
        {
            if (id == "kilo-lfm") Add(28, "소형·경량");
            if (id == "kilo-particle") Add(24, "짧은 옵션");
            if (id == "kilo-ling") Add(20, "빠른 한국어");
            if (id == "pollinations") Add(18, "빠른 생성");
            if (id == "kilo-auto") Add(12, "자동 라우팅");
            if (id == "kilo-beam" || id == "kilo-super") Add(-8, "무거운 추론 우선 제외");
        }

        if (req.Compact)
        {
            if (id == "kilo-lfm") Add(24, "단순 평면 JSON");
            if (id == "kilo-particle") Add(18, "짧은 응답");
            if (id == "kilo-ling") Add(12, "간결 응답");
            if (id == "pollinations") Add(8, "간결 JSON 우선");
            if (id == "kilo-beam" || id == "kilo-super") Add(-10, "긴 생성 우선 제외");
        }

        if (req.Creative)
        {
            if (id == "kilo-glyph") Add(30, "다양한 표현");
            if (id == "kilo-auto") Add(14, "창의 라우팅");
            if (id == "kilo-openrouter") Add(14, "무료 모델 다양성");
            if (id == "kilo-baidu") Add(8, "다국어 표현");
            if (id == "kilo-beam") Add(4, "자가 점검");
        }

        if (req.Reasoning)
        {
            if (id == "kilo-beam") Add(24, "추론형 자가 점검");
            if (id == "kilo-super") Add(24, "구조화 추론");
            if (id == "kilo-openrouter") Add(18, "모델 자동 선택");
            if (id == "kilo-auto") Add(14, "균형 추론");
            if (id == "kilo-flint") Add(12, "안정적 형식");
            if (id == "kilo-ling") Add(-6, "경량 모델 우선 제외");
            if (id == "kilo-lfm") Add(-10, "소형 모델 우선 제외");
        }

        if (req.Multilingual)
        {
            if (id == "kilo-baidu") Add(50, "다국어 생성");
            if (id == "kilo-ling") Add(14, "한국어·다국어 표현");
            if (id == "kilo-auto") Add(12, "다국어 라우팅");
            if (id == "kilo-openrouter") Add(12, "다국어 모델 선택");
        }

        // 사용자가 직접 등록한 엔드포인트는 내장 무료 모델보다 우선한다.
        if (id is "custom" or TextAiSettings.ProviderId) Add(40, "사용자 지정 텍스트 AI");

        switch (req.Template)
        {
            case Templates.ClockText:
                if (id == "kilo-ling") Add(10, "시계·문구 한국어");
                if (id == "kilo-flint") Add(8, "선택형·문구 형식");
                break;
            case Templates.ThreeDShape:
            case Templates.ThreeDGalaxy:
            case Templates.ThreeDParticles:
            case Templates.Planet:
                if (id == "kilo-super") Add(12, "3D 옵션 구조화");
                if (id == "kilo-beam") Add(12, "3D 범위 자가 점검");
                if (id == "kilo-flint") Add(10, "3D 키 형식");
                break;
            case Templates.Fireworks:
            case Templates.Aurora:
            case Templates.AiArt:
                if (id == "kilo-glyph") Add(12, "색·표현 다양성");
                if (id == "kilo-baidu") Add(6, "분위기 표현");
                break;
            case Templates.Matrix:
                if (id == "kilo-flint") Add(10, "매트릭스 형식");
                if (id == "kilo-beam") Add(8, "문자 세트 점검");
                break;
        }

        if (health is not null)
        {
            var evidence = health.Successes + health.Failures + health.QualityPasses + health.QualityFailures;
            if (evidence > 0)
            {
                var healthPoints = (int)Math.Round(health.Score * 0.35);
                score += healthPoints;
                if (healthPoints > 0) reasons.Add($"건강도 {health.Score}점");
                if (health.QualityPasses > health.QualityFailures) Add(5, "JSON 품질 통과 이력");
                if (health.QualityFailures > health.QualityPasses) score -= 8;
                if (health.ConsecutiveFailures > 0) score -= Math.Min(30, health.ConsecutiveFailures * 8);
                if (health.AverageLatencyMs is { } latency)
                {
                    if (latency <= 3_000) Add(5, "빠른 응답 이력");
                    else if (latency > 8_000) score -= 5;
                }
            }
        }

        if (status is not null)
        {
            if (status.State == AiModelState.Available && !status.IsStale) Add(12, "현재 연결 가능");
            else if (status.State is AiModelState.RateLimited or AiModelState.Failed or AiModelState.InvalidResponse)
                score -= 18;
            if (status.IsFavorite) Add(3, "즐겨찾기");
        }

        if (reasons.Count == 0) reasons.Add("등록 순서·기본 균형");
        return (score, reasons.Take(5).ToArray());
    }

    private static bool ContainsAny(string normalized, IEnumerable<string> words) =>
        words.Any(word => normalized.Contains(AiPromptAnalyzer.Normalize(word), StringComparison.Ordinal));
}

/// <summary>로컬에서 분석한 요구 사항. provider 선택과 prompt hint에 함께 쓴다.</summary>
internal sealed record AiRequirementProfile(
    string Template,
    string PresetId,
    string Mood,
    string Evidence,
    bool Korean,
    bool Fast,
    bool Compact,
    bool StrictAccuracy,
    bool Creative,
    bool Reasoning,
    bool Multilingual,
    IReadOnlyList<string> Needs);

/// <summary>자동 배정 결과. Score는 제공자 간 상대 비교용이며 정확도 확률이 아니다.</summary>
internal sealed record AiProviderAssignment(
    AiProvider Provider,
    int Score,
    IReadOnlyList<string> Reasons,
    AiRequirementProfile Requirements);
