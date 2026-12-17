using System;
using System.Collections.Generic;
using System.Linq;

namespace ScreenSaverCraft.App.Ai;

/// <summary>
/// 기본 무료 모델을 시드로 두고, 자동 점검에서 발견한 모델·서비스 종료·사용자 차단·건강도를 반영하는 카탈로그.
/// 고급 사용자가 엔드포인트를 지정하면 자동 목록 대신 지정된 모델 하나만 사용한다.
/// </summary>
internal sealed class AiProviderCatalog
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(10);
    public const int MaxDiscoveredProviders = 32;
    public const int MaxRetiredProviders = 128;
    public const int MaxFavoriteProviders = 64;
    private const int MaxEvents = 40;
    private const int MaxHealth = 256;

    private static readonly object StaticGate = new();
    private static AiProviderCatalog? _current;

    /// <summary>앱이 시작할 때 한 번 설정한다. 테스트에서는 인스턴스를 직접 만든다.</summary>
    public static AiProviderCatalog? Current
    {
        get { lock (StaticGate) return _current; }
        set { lock (StaticGate) _current = value; }
    }

    /// <summary>생성기와 상태 창이 실제로 사용할 목록.</summary>
    public static IReadOnlyList<AiProvider> Resolve() => Current?.Active ?? AiProvider.Resolve();

    public static bool IsRetired(string id) => Current?.IsRetiredId(id) == true;

    public static bool IsBlocked(string id) => Current?.IsBlockedId(id) == true;

    /// <summary>상태 목록에서 즐겨찾기 모델을 표시할 때 쓴다.</summary>
    public static bool IsFavorite(string id) => Current?.IsFavoriteId(id) == true;

    /// <summary>상태 목록에서 비활성 모델의 사유를 표시할 때 쓴다.</summary>
    public static string? InactiveReason(string id)
    {
        if (IsRetired(id)) return "자동 점검에서 서비스 종료를 확인해 목록에서 제외했습니다.";
        if (IsBlocked(id)) return "사용자가 차단해 목록에서 제외했습니다.";
        return null;
    }

    private readonly object _gate = new();
    private readonly IReadOnlyList<AiProvider> _seeds;
    private readonly List<AiProvider> _discovered = [];
    private readonly HashSet<string> _retired = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _blocked = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _favorites = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AiModelHealth> _health = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AiDirectoryEvent> _events = [];
    private AiDirectorySettings _settings = AiDirectorySettings.Default;
    private AiProvider? _customProvider;
    private DateTimeOffset? _lastCheck;

    public AiProviderCatalog(IEnumerable<AiProvider>? seeds = null, AiDirectoryStore? store = null)
    {
        _seeds = (seeds ?? AiProvider.KeylessDefaults).ToArray();
        Store = store ?? new AiDirectoryStore();
        var data = Store.Load();
        _discovered.AddRange(data.Discovered.Where(IsValidDiscovered));
        foreach (var id in data.Retired)
            if (!string.IsNullOrWhiteSpace(id)) _retired.Add(id.Trim());
        foreach (var id in data.Blocked)
            if (!string.IsNullOrWhiteSpace(id)) _blocked.Add(id.Trim());
        foreach (var id in data.Favorites)
            if (!string.IsNullOrWhiteSpace(id) && id != "custom") _favorites.Add(id.Trim());
        foreach (var pair in data.Health)
            if (!string.IsNullOrWhiteSpace(pair.Key)) _health[pair.Key.Trim()] = pair.Value;
        _events.AddRange(data.Events);
        _settings = Sanitize(data.Settings);
        _lastCheck = data.LastCheck;
        ApplyBlockAndLimit();
    }

    public AiDirectoryStore Store { get; }

    public event EventHandler? Changed;

    /// <summary>주기 변경·차단 상태 변경만 별도로 알린다. 점검 완료 때마다 타이머를 재 만들지 않기 위해 쓴다.</summary>
    public event EventHandler? SettingsChanged;

    public TimeSpan Interval { get { lock (_gate) return _settings.CheckInterval; } }

    public bool AutoRegister { get { lock (_gate) return _settings.AutoRegister; } }

    public int MaxAutoProviders { get { lock (_gate) return _settings.MaxAutoProviders; } }

    public AiDirectorySettings Settings { get { lock (_gate) return _settings; } }

    public DateTimeOffset? LastCheck { get { lock (_gate) return _lastCheck; } }

    public int DiscoveredCount { get { lock (_gate) return _discovered.Count(p => !_blocked.Contains(p.Id)); } }

    public int RetiredCount { get { lock (_gate) return _retired.Count; } }

    public int BlockedCount { get { lock (_gate) return _blocked.Count; } }

    public IReadOnlyList<AiProvider> Seeds => _seeds;

    /// <summary>사용자가 등록한 텍스트 AI를 목록 맨 앞에 추가한다. null이면 제거한다.</summary>
    public void SetCustomProvider(AiProvider? provider)
    {
        lock (_gate) _customProvider = provider;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public AiProvider? CustomProvider
    {
        get { lock (_gate) return _customProvider; }
    }

    private IEnumerable<AiProvider> WithCustom(IEnumerable<AiProvider> providers) =>
        _customProvider is null ? providers : providers.Prepend(_customProvider);

    public bool UsesCustomEndpoint
    {
        get
        {
            var endpoint = Environment.GetEnvironmentVariable("WSSC_AI_ENDPOINT");
            var model = Environment.GetEnvironmentVariable("WSSC_AI_MODEL");
            return !string.IsNullOrWhiteSpace(endpoint) && !string.IsNullOrWhiteSpace(model);
        }
    }

    /// <summary>실제 요청에 쓰이는 목록. 종료·차단 모델은 제외하고 자동 발견 모델은 뒤에 붙인다.</summary>
    public IReadOnlyList<AiProvider> Active
    {
        get
        {
            if (UsesCustomEndpoint) return AiProvider.Resolve();
            lock (_gate)
                return WithCustom(_seeds.Where(IsUsable)
                    .Concat(_discovered.Where(IsUsable)))
                    .ToArray();
        }
    }

    /// <summary>상태 창 표시용. 종료·차단 모델도 이유를 보여주기 위해 남긴다.</summary>
    public IReadOnlyList<AiProvider> All
    {
        get
        {
            if (UsesCustomEndpoint) return AiProvider.Resolve();
            lock (_gate) return WithCustom(_seeds.Concat(_discovered)).ToArray();
        }
    }

    public IReadOnlyList<AiProvider> RetiredProviders
    {
        get
        {
            if (UsesCustomEndpoint) return [];
            lock (_gate) return _seeds.Concat(_discovered).Where(p => _retired.Contains(p.Id)).ToArray();
        }
    }

    public IReadOnlyList<string> RetiredIds { get { lock (_gate) return _retired.ToArray(); } }

    public IReadOnlyList<string> BlockedIds { get { lock (_gate) return _blocked.ToArray(); } }

    public IReadOnlyList<string> FavoriteIds { get { lock (_gate) return _favorites.ToArray(); } }

    public IReadOnlyList<AiDirectoryEvent> Events { get { lock (_gate) return _events.ToArray(); } }

    public bool IsRetiredId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_gate) return _retired.Contains(id.Trim());
    }

    public bool IsBlockedId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_gate) return _blocked.Contains(id.Trim());
    }

    public bool IsFavoriteId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_gate) return _favorites.Contains(id.Trim());
    }

    /// <summary>자주 쓰는 모델을 상태 창 맨 위에 고정한다. 차단 모델도 기록은 유지한다.</summary>
    public void ToggleFavorite(string id, string? displayName = null, bool? set = null)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var clean = id.Trim();
        if (clean == "custom") return;
        lock (_gate)
        {
            var shouldAdd = set ?? !_favorites.Contains(clean);
            if (shouldAdd)
            {
                if (_favorites.Count >= MaxFavoriteProviders && !_favorites.Contains(clean)) return;
                if (!_favorites.Add(clean)) return;
            }
            else if (!_favorites.Remove(clean)) return;
            Persist();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public AiModelHealth GetHealth(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return AiModelHealth.Empty;
        lock (_gate) return _health.TryGetValue(id.Trim(), out var health) ? health : AiModelHealth.Empty;
    }

    /// <summary>한 번의 자동 점검 결과를 반영하고 즉시 저장한다.</summary>
    public void SetCheckResult(DateTimeOffset checkTimeUtc,
        IEnumerable<string> retiredIds, IEnumerable<AiProvider> discovered) =>
        ApplyCycle(checkTimeUtc, [], retiredIds, [], discovered, []);

    /// <summary>점검 결과·건강도·등록/제거 이벤트를 한 번에 반영한다.</summary>
    public void ApplyCycle(
        DateTimeOffset checkTimeUtc,
        IEnumerable<AiDirectoryOutcome> outcomes,
        IEnumerable<string> retiredIds,
        IEnumerable<string> revivedIds,
        IEnumerable<AiProvider> discovered,
        IEnumerable<AiDirectoryEvent> events)
    {
        lock (_gate)
        {
            foreach (var outcome in outcomes)
                if (!string.IsNullOrWhiteSpace(outcome.ProviderId))
                    _health[outcome.ProviderId] = NextHealth(
                        _health.TryGetValue(outcome.ProviderId, out var old) ? old : AiModelHealth.Empty,
                        outcome, checkTimeUtc);

            foreach (var id in retiredIds)
                if (!string.IsNullOrWhiteSpace(id) && id != "custom" && !_blocked.Contains(id.Trim()))
                    _retired.Add(id.Trim());
            foreach (var id in revivedIds)
                if (!string.IsNullOrWhiteSpace(id)) _retired.Remove(id.Trim());

            if (_settings.AutoRegister && !UsesCustomEndpoint)
            {
                foreach (var provider in discovered.Where(IsValidDiscovered))
                {
                    if (_retired.Contains(provider.Id) || _blocked.Contains(provider.Id)) continue;
                    if (_discovered.Any(p => string.Equals(p.Id, provider.Id, StringComparison.OrdinalIgnoreCase) ||
                                             IsSameModel(p, provider))) continue;
                    if (_discovered.Count >= _settings.MaxAutoProviders) break;
                    _discovered.Add(provider);
                }
            }

            AppendEvents(events);
            while (_retired.Count > MaxRetiredProviders) _retired.Remove(_retired.First());
            while (_health.Count > MaxHealth)
                _health.Remove(_health.Keys.First());
            _lastCheck = checkTimeUtc.ToUniversalTime();
            Persist();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>설정을 바꾸고 자동 등록 상한을 즉시 반영한다.</summary>
    public void UpdateSettings(TimeSpan interval, bool autoRegister, int maxAutoProviders)
    {
        lock (_gate)
        {
            var minutes = interval.TotalMinutes;
            if (minutes is < 1 or > 24 * 7) minutes = DefaultInterval.TotalMinutes;
            _settings = new AiDirectorySettings(
                TimeSpan.FromMinutes(minutes), autoRegister,
                Math.Clamp(maxAutoProviders, 4, MaxDiscoveredProviders));
            _events.Add(new AiDirectoryEvent(_clock(), AiDirectoryEventKind.Settings, "settings", "자동 점검 설정",
                $"주기 {Math.Round(minutes)}분 · 자동 등록 {(autoRegister ? "사용" : "중지")} · 상한 {_settings.MaxAutoProviders}개"));
            ApplyBlockAndLimit();
            Persist();
        }
        Changed?.Invoke(this, EventArgs.Empty);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>사용자가 특정 모델을 차단한다. 자동 수집과 복원 모두 이 모델을 건너뛴다.</summary>
    public void Block(string id, string? displayName = null)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var clean = id.Trim();
        lock (_gate)
        {
            if (!_blocked.Add(clean)) return;
            _events.Add(new AiDirectoryEvent(_clock(), AiDirectoryEventKind.Blocked, clean,
                displayName ?? clean, "사용자가 자동 수집·생성에서 제외했습니다."));
            ApplyBlockAndLimit();
            Persist();
        }
        Changed?.Invoke(this, EventArgs.Empty);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>차단을 해제한다. 서비스 종료로 제외된 모델은 그대로 제외 상태를 유지한다.</summary>
    public void Unblock(string id, string? displayName = null)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var clean = id.Trim();
        lock (_gate)
        {
            if (!_blocked.Remove(clean)) return;
            _events.Add(new AiDirectoryEvent(_clock(), AiDirectoryEventKind.Unblocked, clean,
                displayName ?? clean, "사용자가 차단을 해제했습니다."));
            Persist();
        }
        Changed?.Invoke(this, EventArgs.Empty);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static DateTimeOffset _clock() => DateTimeOffset.Now;

    private bool IsUsable(AiProvider provider) =>
        !_retired.Contains(provider.Id) && !_blocked.Contains(provider.Id);

    /// <summary>차단 모델은 기록으로 남기고, 상한을 넘은 자동 등록 모델만 건강도순으로 정리한다.</summary>
    private void ApplyBlockAndLimit()
    {
        var usable = _discovered.Where(p => !_blocked.Contains(p.Id)).ToArray();
        if (usable.Length <= _settings.MaxAutoProviders) return;
        var keep = usable
            .OrderByDescending(p => GetHealthUnsafe(p.Id).Score)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Take(_settings.MaxAutoProviders)
            .Select(p => p.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _discovered.RemoveAll(p => !_blocked.Contains(p.Id) && !keep.Contains(p.Id));
    }

    private AiModelHealth GetHealthUnsafe(string id) =>
        _health.TryGetValue(id, out var health) ? health : AiModelHealth.Empty;

    private void AppendEvents(IEnumerable<AiDirectoryEvent> events)
    {
        foreach (var item in events)
        {
            if (string.IsNullOrWhiteSpace(item.ProviderId) || item.ProviderId == "settings") continue;
            _events.Add(item);
        }
        while (_events.Count > MaxEvents) _events.RemoveAt(0);
    }

    private static AiModelHealth NextHealth(AiModelHealth health, AiDirectoryOutcome outcome, DateTimeOffset now)
    {
        var successes = health.Successes + (outcome.Success ? 1 : 0);
        var failures = health.Failures + (outcome.Success ? 0 : 1);
        var streak = outcome.Success ? 0 : health.ConsecutiveFailures + 1;
        var qualityPasses = health.QualityPasses + (outcome.QualityOk == true ? 1 : 0);
        var qualityFailures = health.QualityFailures + (outcome.QualityOk == false ? 1 : 0);
        var latency = health.AverageLatencyMs is { } old
            ? (long)Math.Round((old * 9.0 + outcome.LatencyMs) / 10.0)
            : outcome.LatencyMs;
        var successRate = successes + failures == 0 ? 1.0 : (double)successes / (successes + failures);
        var qualityRate = qualityPasses + qualityFailures == 0
            ? 1.0
            : (double)qualityPasses / (qualityPasses + qualityFailures);
        var latencyPenalty = latency > 6000 ? 12 : latency > 3000 ? 5 : 0;
        var score = (int)Math.Round(Math.Clamp(
            100 * (0.55 * successRate + 0.45 * qualityRate) -
            Math.Min(50, streak * 10) - latencyPenalty, 0, 100));
        return new AiModelHealth(
            successes, failures, streak, qualityPasses, qualityFailures, latency, score,
            outcome.Success ? now.UtcDateTime : health.LastSuccessUtc,
            outcome.Success ? health.LastFailureUtc : now.UtcDateTime,
            outcome.Success ? null : outcome.FailureKind ?? health.LastFailureKind);
    }

    private void Persist() => Store.Save(new AiDirectoryData(
        _discovered.ToArray(), _retired.ToArray(), _blocked.ToArray(),
        new Dictionary<string, AiModelHealth>(_health, StringComparer.OrdinalIgnoreCase),
        _events.ToArray(), _favorites.ToArray(), _settings, _lastCheck));

    private static AiDirectorySettings Sanitize(AiDirectorySettings settings)
    {
        var minutes = settings.CheckInterval.TotalMinutes;
        if (minutes is < 1 or > 24 * 7) minutes = DefaultInterval.TotalMinutes;
        return new AiDirectorySettings(TimeSpan.FromMinutes(minutes), settings.AutoRegister,
            Math.Clamp(settings.MaxAutoProviders, 4, MaxDiscoveredProviders));
    }

    private static bool IsValidDiscovered(AiProvider provider)
    {
        if (provider is null || string.IsNullOrWhiteSpace(provider.Id) ||
            !provider.Id.StartsWith("discovered-", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(provider.Model))
            return false;
        return Uri.TryCreate(provider.Endpoint, UriKind.Absolute, out var uri) &&
               string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>같은 게이트웨이에서 이름만 다른 별칭 모델을 중복으로 등록하지 않는다.</summary>
    private static bool IsSameModel(AiProvider left, AiProvider right) =>
        string.Equals(AiDirectoryMonitor.NormalizeKey(left.Endpoint, left.Model),
            AiDirectoryMonitor.NormalizeKey(right.Endpoint, right.Model), StringComparison.OrdinalIgnoreCase);
}
