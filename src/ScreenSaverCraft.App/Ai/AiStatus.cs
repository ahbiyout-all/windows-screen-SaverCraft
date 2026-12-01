using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ScreenSaverCraft.App.Ai;

/// <summary>무료 모델의 마지막 확인·사용 결과.</summary>
internal enum AiModelState
{
    Unknown,
    Checking,
    Available,
    RateLimited,
    Failed,
    InvalidResponse,
    Inactive
}

internal sealed record AiModelStatus(
    string Id,
    string DisplayName,
    string Model,
    string Endpoint,
    string Role,
    string Automation,
    AiModelState State,
    string Detail,
    DateTimeOffset? CheckedAt,
    long? LatencyMs,
    bool IsActive,
    bool IsLastGenerated,
    bool IsBlocked = false,
    bool IsFavorite = false)
{
    // 확인 시각이 오래됐으면 마지막 측정값을 '현재 상태'처럼 보여주지 않는다.
    public bool IsStale => CheckedAt is { } time && DateTimeOffset.Now - time > TimeSpan.FromMinutes(10);

    public string StateText => (State switch
    {
        AiModelState.Available => "사용 가능",
        AiModelState.RateLimited => "한도 도달",
        AiModelState.Failed => "연결 실패",
        AiModelState.InvalidResponse => "응답 형식 오류",
        AiModelState.Checking => "확인 중",
        AiModelState.Inactive => "사용 안 함",
        _ => "미확인"
    }) + (IsStale ? " (오래됨)" : string.Empty) + (IsBlocked ? " (차단됨)" : string.Empty);

    public string LatencyText => LatencyMs is { } ms ? $"{ms} ms" : "-";

    public string CheckedText => CheckedAt is { } time
        ? time.LocalDateTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
        : "-";

    public string BlockActionText => IsBlocked ? "해제" : "차단";

    public string FavoriteText => IsFavorite ? "★" : "☆";

    public bool CanFavorite => Id != "custom";

    public bool CanToggleBlock => Id != "custom" && (IsActive || IsBlocked);
}

/// <summary>
/// AI 자동 제작과 연결 확인의 결과를 모델별로 기억한다.
/// 프로세스 단위 상태이며 디스크나 네트워크에 아무것도 기록하지 않는다.
/// </summary>
internal static class AiStatusTracker
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, AiStatusRecord> Records = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<AiFailureEvent> Failures = [];
    private const int MaxFailureEvents = 64;
    // 연결 확인은 '현재 모델'이 아니다. 실제로 프로젝트를 만든 모델만 기억한다.
    private static string? _lastGeneratedId;

    private sealed record AiStatusRecord(
        AiModelState State,
        string Detail,
        DateTimeOffset? CheckedAt,
        long? LatencyMs,
        AiFailureKind Kind,
        int? HttpStatus,
        string? Phase);

    public static void Record(string providerId, AiModelState state, string detail,
        long? latencyMs = null, bool markGenerated = true,
        AiFailureKind kind = AiFailureKind.Unknown, int? httpStatus = null, string? phase = null)
    {
        lock (Gate)
        {
            Records[providerId] = new AiStatusRecord(state, detail, DateTimeOffset.Now, latencyMs,
                kind, httpStatus, phase);
            if (markGenerated && state == AiModelState.Available) _lastGeneratedId = providerId;
        }
    }

    /// <summary>자동 전환 이력은 메모리에만 두고 최근 건수만 유지한다.</summary>
    public static void RecordFailure(AiFailureEvent failure)
    {
        lock (Gate)
        {
            Failures.Add(failure);
            if (Failures.Count > MaxFailureEvents) Failures.RemoveRange(0, Failures.Count - MaxFailureEvents);
        }
    }

    public static IReadOnlyList<AiFailureEvent> SnapshotFailures()
    {
        lock (Gate) return Failures.ToArray();
    }

    /// <summary>프리셋으로 대체되었으면 마지막 생성 모델 표시를 지운다.</summary>
    public static void ClearGenerated()
    {
        lock (Gate) { _lastGeneratedId = null; }
    }

    public static void MarkChecking(string providerId) =>
        Record(providerId, AiModelState.Checking, "연결을 확인하고 있습니다...", null, markGenerated: false);

    /// <summary>
    /// 실제 요청에 쓰이는 제공자 목록을 기준으로 상태를 반환한다.
    /// 주입된 제공자(테스트/고급 설정)도 기본 목록과 같은 경로로 표시해야 하므로
    /// 생성기·상태 창은 자신이 들고 있는 목록을 그대로 넘긴다.
    /// </summary>
    public static IReadOnlyList<AiModelStatus> Snapshot(
        IReadOnlyList<AiProvider>? providers = null,
        IReadOnlyList<AiProvider>? visible = null)
    {
        var active = providers ?? AiProviderCatalog.Resolve();
        var byId = new Dictionary<string, AiProvider>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in active) byId[provider.Id] = provider;

        // 사용자 지정 엔드포인트에서는 자동 수집 목록을 섞지 않는다(기본 11개는 안내용으로 유지).
        var custom = AiProviderCatalog.Current?.UsesCustomEndpoint == true;
        var extras = custom ? [] : visible ?? [];
        lock (Gate)
        {
            var result = new List<AiModelStatus>();
            foreach (var provider in AiProvider.KeylessDefaults)
            {
                var isActive = byId.ContainsKey(provider.Id);
                var reason = isActive ? null : AiProviderCatalog.InactiveReason(provider.Id);
                result.Add(Build(byId.TryGetValue(provider.Id, out var chosen) ? chosen : provider,
                    isActive, reason));
            }
            var seen = new HashSet<string>(AiProvider.KeylessDefaults.Select(p => p.Id),
                StringComparer.OrdinalIgnoreCase);
            foreach (var provider in active.Concat(extras))
            {
                if (!seen.Add(provider.Id)) continue;
                var isActive = byId.ContainsKey(provider.Id);
                result.Add(Build(provider, isActive,
                    isActive ? null : AiProviderCatalog.InactiveReason(provider.Id)));
            }
            return result;
        }
    }

    /// <summary>생성 창에서 제외·회피 중인 모델과 그 이유를 보여 준다.</summary>
    public static string DescribeUnavailable(IReadOnlyList<AiProvider>? providers = null)
    {
        var excluded = Snapshot(providers)
            .Where(item => !item.IsActive ||
                           item.State is AiModelState.RateLimited or AiModelState.Failed or AiModelState.InvalidResponse)
            .ToArray();
        if (excluded.Length == 0) return "제외·회피 중인 모델 없음";
        var lines = excluded.Take(8).Select(item => $"· {item.DisplayName}: {item.Detail}");
        var more = excluded.Length > 8 ? $"\n외 {excluded.Length - 8}건" : string.Empty;
        return string.Join("\n", lines) + more;
    }

    /// <summary>
    /// 한도 도달·모델 제거로 최근 실패한 모델은 짧게 생성 요청에서 제외한다.
    /// 상태 창의 수동 확인은 언제든 다시 시도할 수 있다.
    /// </summary>
    public static bool ShouldSkipForGeneration(string providerId, DateTimeOffset? now = null)
    {
        lock (Gate)
        {
            Records.TryGetValue(providerId, out var record);
            return IsCoolingDown(record, now ?? DateTimeOffset.Now);
        }
    }

    /// <summary>자동 점검 결과에서 모델 제거 여부를 판별할 때 쓴다.</summary>
    public static AiFailureKind? GetFailureKind(string providerId)
    {
        lock (Gate) return Records.TryGetValue(providerId, out var record) ? record.Kind : null;
    }

    public static AiModelState GetState(string providerId)
    {
        lock (Gate) return Records.TryGetValue(providerId, out var record) ? record.State : AiModelState.Unknown;
    }

    private static bool IsCoolingDown(AiStatusRecord? record, DateTimeOffset now)
    {
        if (record?.CheckedAt is not { } at) return false;
        var age = now - at;
        if (record.Kind == AiFailureKind.ModelUnavailable) return age < TimeSpan.FromMinutes(10);
        if (record.State == AiModelState.RateLimited) return age < TimeSpan.FromSeconds(60);
        return false;
    }

    private static AiModelStatus Build(AiProvider provider, bool isActive, string? inactiveReason = null)
    {
        var profile = provider.EffectiveProfile;
        if (!isActive)
            return new AiModelStatus(provider.Id, provider.DisplayName, provider.Model, provider.Endpoint,
                profile.Role, profile.Automation,
                AiModelState.Inactive,
                inactiveReason ?? "사용자 지정 엔드포인트가 설정되어 사용되지 않습니다.",
                null, null, false, false, AiProviderCatalog.IsBlocked(provider.Id),
                AiProviderCatalog.IsFavorite(provider.Id));

        Records.TryGetValue(provider.Id, out var record);
        var detail = record?.Detail ?? "아직 확인하지 않았습니다.";
        if (IsCoolingDown(record, DateTimeOffset.Now)) detail += " (잠시 회피 중)";
        return new AiModelStatus(provider.Id, provider.DisplayName, provider.Model, provider.Endpoint,
            profile.Role, profile.Automation,
            record?.State ?? AiModelState.Unknown,
            detail,
            record?.CheckedAt, record?.LatencyMs, true,
            string.Equals(_lastGeneratedId, provider.Id, StringComparison.OrdinalIgnoreCase),
            AiProviderCatalog.IsBlocked(provider.Id),
            AiProviderCatalog.IsFavorite(provider.Id));
    }
}
