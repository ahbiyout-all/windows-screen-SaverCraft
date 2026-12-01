using System;

namespace ScreenSaverCraft.App.Ai;

/// <summary>자동 점검에서 발생한 운영 이벤트 종류.</summary>
internal enum AiDirectoryEventKind
{
    Registered,
    Rejected,
    Retired,
    Revived,
    Blocked,
    Unblocked,
    Settings
}

/// <summary>상태 창에 보여줄 자동 수집 이력.</summary>
internal sealed record AiDirectoryEvent(
    DateTimeOffset At,
    AiDirectoryEventKind Kind,
    string ProviderId,
    string DisplayName,
    string Detail)
{
    public string Text =>
        $"{At.LocalDateTime:HH:mm:ss} {KindText} {DisplayName} — {Detail}";

    private string KindText => Kind switch
    {
        AiDirectoryEventKind.Registered => "등록",
        AiDirectoryEventKind.Rejected => "미등록",
        AiDirectoryEventKind.Retired => "제외",
        AiDirectoryEventKind.Revived => "복원",
        AiDirectoryEventKind.Blocked => "차단",
        AiDirectoryEventKind.Unblocked => "해제",
        _ => "설정"
    };
}

/// <summary>모델별 누적 건강도. 일시 오류와 실제 중단을 구분하는 데 쓴다.</summary>
internal sealed record AiModelHealth(
    int Successes,
    int Failures,
    int ConsecutiveFailures,
    int QualityPasses,
    int QualityFailures,
    long? AverageLatencyMs,
    int Score,
    DateTimeOffset? LastSuccessUtc,
    DateTimeOffset? LastFailureUtc,
    AiFailureKind? LastFailureKind)
{
    public static AiModelHealth Empty { get; } = new(0, 0, 0, 0, 0, null, 100, null, null, null);
}

/// <summary>한 모델에 대한 점검 결과.</summary>
internal sealed record AiDirectoryOutcome(
    string ProviderId,
    string DisplayName,
    bool Success,
    long LatencyMs,
    AiFailureKind? FailureKind,
    bool? QualityOk,
    string Detail);

/// <summary>품질 탐사 결과. 최소 요청과 달리 실제 JSON 생성까지 확인한다.</summary>
internal readonly record struct AiQualityProbe(
    bool Success,
    long LatencyMs,
    string Detail,
    AiFailureKind? FailureKind = null);

/// <summary>연속 실패에 따라 줄인 한 주기 요청 예산.</summary>
internal readonly record struct AiCycleBudget(
    int Endpoints, int Candidates, int Verified, int Pages, int ScalePercent)
{
    public static AiCycleBudget Full => new(4, 16, 8, 3, 100);

    public static AiCycleBudget ForScale(int scalePercent) => scalePercent switch
    {
        25 => new(1, 4, 2, 1, 25),
        50 => new(2, 8, 4, 2, 50),
        _ => Full
    };
}

/// <summary>자동 점검 운영 설정.</summary>
internal sealed record AiDirectorySettings(
    TimeSpan CheckInterval,
    bool AutoRegister,
    int MaxAutoProviders)
{
    public static AiDirectorySettings Default { get; } =
        new(TimeSpan.FromMinutes(10), true, AiProviderCatalog.MaxDiscoveredProviders);
}
