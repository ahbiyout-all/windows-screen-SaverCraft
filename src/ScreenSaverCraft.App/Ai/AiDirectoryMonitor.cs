using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ScreenSaverCraft.App.Ai;

/// <summary>
/// 일정 간격으로 무료 모델을 점검하고, 모델 목록에서 무료 후보를 넓게 수집해 품질 확인 후 등록하며,
/// 서비스 종료 모델을 제외하고 사용자가 차단한 모델은 다시 추가하지 않는다.
/// </summary>
internal sealed class AiDirectoryMonitor
{
    private const int MaxReviveChecks = 4;
    private static readonly TimeSpan ReviveInterval = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(8);

    private static readonly object StaticGate = new();
    private static AiDirectoryMonitor? _current;

    public static AiDirectoryMonitor? Current
    {
        get { lock (StaticGate) return _current; }
        set { lock (StaticGate) _current = value; }
    }

    private readonly RotatingAiGenerator _generator;
    private readonly AiProviderCatalog _catalog;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeSpan? _requestedInterval;
    private readonly SemaphoreSlim _cycleGate = new(1, 1);
    private AiCycleBudget _budget = AiCycleBudget.Full;
    private CancellationTokenSource? _stop;
    private CancellationTokenSource? _settingsWake;
    private Task? _runner;

    public AiDirectoryMonitor(
        RotatingAiGenerator generator,
        AiProviderCatalog catalog,
        AiDirectoryStore? store = null,
        TimeSpan? interval = null,
        Func<DateTimeOffset>? clock = null)
    {
        _generator = generator;
        _catalog = catalog;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _requestedInterval = interval is { } value && value > TimeSpan.Zero ? value : null;
        Store = store ?? catalog.Store;
        _catalog.SettingsChanged += Catalog_SettingsChanged;
    }

    public event EventHandler? Updated;

    public TimeSpan Interval => _requestedInterval ?? _catalog.Interval;

    /// <summary>실패가 이어지면 후보 탐색을 줄이고 다음 점검 간격을 늘린 예산.</summary>
    public AiCycleBudget Budget => _budget;

    /// <summary>예산에 따라 늘어난 실제 점검 간격. 상태 창에서도 이 값을 보여준다.</summary>
    public TimeSpan EffectiveInterval
    {
        get
        {
            var multiplier = Budget.ScalePercent switch { 25 => 2.0, 50 => 1.5, _ => 1.0 };
            var minutes = Math.Clamp(Math.Ceiling(Interval.TotalMinutes * multiplier), 1, 24 * 7);
            return TimeSpan.FromMinutes(minutes);
        }
    }

    public AiDirectoryStore Store { get; }

    public AiProviderCatalog Catalog => _catalog;

    public AiDirectorySettings Settings => _catalog.Settings;

    public IReadOnlyList<AiDirectoryEvent> Events => _catalog.Events;

    public AiModelHealth Health(string id) => _catalog.GetHealth(id);

    public DateTimeOffset? LastCheck => _catalog.LastCheck;

    public int DiscoveredCount => _catalog.DiscoveredCount;

    public int RetiredCount => _catalog.RetiredCount;

    public int BlockedCount => _catalog.BlockedCount;

    public bool IsRunning => _runner is { IsCompleted: false };

    public void Start()
    {
        if (IsRunning) return;
        _stop = new CancellationTokenSource();
        _runner = RunAsync(_stop.Token);
    }

    public void Stop()
    {
        _stop?.Cancel();
        _settingsWake?.Cancel();
    }

    private void Catalog_SettingsChanged(object? sender, EventArgs e) => _settingsWake?.Cancel();

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var first = true;
            while (!cancellationToken.IsCancellationRequested)
            {
                if (first)
                {
                    await Task.Delay(InitialDelay(), cancellationToken).ConfigureAwait(false);
                    first = false;
                }

                using var wake = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                _settingsWake = wake;
                try
                {
                    while (!cancellationToken.IsCancellationRequested)
                    {
                        try { await RunCycleAsync(cancellationToken).ConfigureAwait(false); }
                        catch (OperationCanceledException) { break; }
                        catch { /* 한 번의 점검 실패가 앱이나 다음 주기를 막지 않는다. */ }

                        // 주기 시작에 만든 타이머를 계속 쓰면 예산이 줄어도 간격이 그대로다.
                        // 매 대기마다 현재 EffectiveInterval로 타이머를 다시 만들어 즉시 반영한다.
                        using var timer = new PeriodicTimer(EffectiveInterval);
                        var settingsChanged = await WaitForNextTickAsync(
                            timer, wake.Token, cancellationToken).ConfigureAwait(false);
                        if (settingsChanged) break;
                    }
                }
                finally
                {
                    if (ReferenceEquals(_settingsWake, wake)) _settingsWake = null;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 앱 종료 또는 창 정리.
        }
    }

    private static async Task<bool> WaitForNextTickAsync(
        PeriodicTimer timer, CancellationToken wakeToken, CancellationToken cancellationToken)
    {
        try
        {
            await timer.WaitForNextTickAsync(wakeToken).ConfigureAwait(false);
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return true;
        }
    }

    private TimeSpan InitialDelay()
    {
        var interval = EffectiveInterval;
        if (_catalog.LastCheck is not { } last) return TimeSpan.FromSeconds(30);
        var remaining = interval - (_clock() - last);
        if (remaining < TimeSpan.FromSeconds(5)) return TimeSpan.FromSeconds(5);
        return remaining > interval ? interval : remaining;
    }

    /// <summary>한 주기: 현재 목록 확인 → 종료 제외 → 복원 확인 → 무료 모델 발견·품질 검증 → 저장.</summary>
    public async Task RunCycleAsync(CancellationToken cancellationToken = default)
    {
        await _cycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = _clock();
            var custom = _catalog.UsesCustomEndpoint;
            var active = _catalog.Active;
            // 연속 실패 비율로 이번 주기 예산을 정한다. 실패가 늘면 후보 탐색과 다음 간격을 함께 줄인다.
            var failing = active.Count(p => _catalog.GetHealth(p.Id).ConsecutiveFailures >= 1);
            _budget = AiCycleBudget.ForScale(FailureScale(failing, active.Count));
            var outcomes = new List<AiDirectoryOutcome>();
            if (active.Count > 0)
            {
                await Parallel.ForEachAsync(active,
                    new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = cancellationToken },
                    async (provider, token) =>
                    {
                        var outcome = await _generator.CheckAsync(provider, token).ConfigureAwait(false);
                        lock (outcomes) outcomes.Add(outcome);
                    }).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();

            var events = new List<AiDirectoryEvent>();
            var retired = outcomes
                .Where(o => !o.Success && o.FailureKind == AiFailureKind.ModelUnavailable && o.ProviderId != "custom")
                .Select(o => o.ProviderId)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            foreach (var outcome in outcomes.Where(o => retired.Contains(o.ProviderId, StringComparer.OrdinalIgnoreCase)))
                events.Add(new AiDirectoryEvent(now, AiDirectoryEventKind.Retired, outcome.ProviderId,
                    outcome.DisplayName, outcome.Detail));

            IReadOnlyList<AiProvider> revived = custom
                ? []
                : await ReviveAsync(now, retired, outcomes, cancellationToken).ConfigureAwait(false);
            foreach (var item in revived)
                events.Add(new AiDirectoryEvent(now, AiDirectoryEventKind.Revived, item.Id, item.DisplayName,
                    "다시 연결과 생성 품질을 확인해 목록에 복원했습니다."));

            IReadOnlyList<AiProvider> verified = [];
            if (!custom && _catalog.AutoRegister)
            {
                var discovery = await DiscoverAsync(active, now, cancellationToken).ConfigureAwait(false);
                verified = discovery.Providers;
                outcomes.AddRange(discovery.Outcomes);
                events.AddRange(discovery.Events);
            }

            _catalog.ApplyCycle(now, outcomes, retired, revived.Select(p => p.Id), verified, events);
            Updated?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _cycleGate.Release();
        }
    }

    /// <summary>서비스 종료로 제외된 모델도 일정 시간이 지나면 다시 확인해 살아나면 복원한다.</summary>
    private async Task<IReadOnlyList<AiProvider>> ReviveAsync(
        DateTimeOffset now,
        IReadOnlyList<string> justRetired,
        List<AiDirectoryOutcome> outcomes,
        CancellationToken cancellationToken)
    {
        var revived = new List<AiProvider>();
        foreach (var provider in _catalog.RetiredProviders.Take(MaxReviveChecks))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (justRetired.Contains(provider.Id, StringComparer.OrdinalIgnoreCase) ||
                _catalog.IsBlockedId(provider.Id)) continue;
            var health = _catalog.GetHealth(provider.Id);
            var since = health.LastFailureUtc ?? _catalog.LastCheck;
            if (since is { } at && now - at < ReviveInterval) continue;

            var check = await _generator.CheckAsync(provider, cancellationToken).ConfigureAwait(false);
            outcomes.Add(check);
            if (!check.Success) continue;
            var probe = await _generator.ProbeQualityAsync(provider, cancellationToken).ConfigureAwait(false);
            outcomes.Add(new AiDirectoryOutcome(provider.Id, provider.DisplayName, probe.Success,
                probe.LatencyMs, probe.Success ? null : probe.FailureKind ?? AiFailureKind.HttpError,
                probe.Success, probe.Detail));
            if (probe.Success) revived.Add(provider);
        }
        return revived;
    }

    private sealed record DiscoveryResult(
        IReadOnlyList<AiProvider> Providers,
        IReadOnlyList<AiDirectoryOutcome> Outcomes,
        IReadOnlyList<AiDirectoryEvent> Events);

    private async Task<DiscoveryResult> DiscoverAsync(
        IReadOnlyList<AiProvider> active, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var outcomes = new List<AiDirectoryOutcome>();
        var events = new List<AiDirectoryEvent>();
        var known = new HashSet<string>(_catalog.All.Select(p => NormalizeKey(p.Endpoint, p.Model)),
            StringComparer.OrdinalIgnoreCase);
        var blocked = new HashSet<string>(_catalog.All
            .Where(p => _catalog.IsBlockedId(p.Id))
            .Select(p => NormalizeKey(p.Endpoint, p.Model)), StringComparer.OrdinalIgnoreCase);
        var candidates = new List<AiProvider>();

        var groups = active.Where(p => IsHttps(p.Endpoint))
            .GroupBy(p => p.Endpoint, StringComparer.OrdinalIgnoreCase)
            .Select((group, index) => (Group: group, Index: index,
                Score: group.Max(p => _catalog.GetHealth(p.Id).Score)))
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Index)
            .Take(Budget.Endpoints);

        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ids = new List<AiModelListEntry>();
            var maxPaths = Budget.ScalePercent switch { 25 => 2, 50 => 4, _ => 6 };
            foreach (var url in ModelListUrls(group.Group.Key).Take(maxPaths))
            {
                var pageUrl = url;
                var visited = new HashSet<string>(StringComparer.Ordinal);
                for (var page = 0; page < Budget.Pages; page++)
                {
                    if (!visited.Add(pageUrl)) break;
                    var pageResult = await FetchPageAsync(pageUrl, page, cancellationToken).ConfigureAwait(false);
                    ids.AddRange(pageResult.Models);
                    if (!pageResult.HasMore || pageResult.NextUrl is null) break;
                    pageUrl = pageResult.NextUrl;
                }
                if (ids.Count >= Budget.Candidates) break;
            }

            var discoveredModels = ids
                .Where(item => item.IsFree || IsFreeModelId(item.Id))
                .Select(item => item.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var model in discoveredModels)
            {
                var key = NormalizeKey(group.Group.Key, model);
                if (known.Contains(key) || blocked.Contains(key)) continue;
                var provider = CreateCandidate(group.Group.Key, group.Group.FirstOrDefault()?.FallbackEndpoint, model);
                if (_catalog.IsRetiredId(provider.Id) || _catalog.IsBlockedId(provider.Id)) continue;
                known.Add(key);
                candidates.Add(provider);
                if (candidates.Count >= Budget.Candidates) break;
            }
            if (candidates.Count >= Budget.Candidates) break;
        }

        var verified = new List<AiProvider>();
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var check = await _generator.CheckAsync(candidate, cancellationToken).ConfigureAwait(false);
            outcomes.Add(check);
            if (!check.Success)
            {
                events.Add(new AiDirectoryEvent(now, AiDirectoryEventKind.Rejected, candidate.Id,
                    candidate.DisplayName, check.Detail));
                if (check.FailureKind == AiFailureKind.ModelUnavailable)
                    events.Add(new AiDirectoryEvent(now, AiDirectoryEventKind.Retired, candidate.Id,
                        candidate.DisplayName, "모델 목록에서 제거된 후보여서 등록하지 않았습니다."));
                continue;
            }

            var probe = await _generator.ProbeQualityAsync(candidate, cancellationToken).ConfigureAwait(false);
            outcomes.Add(new AiDirectoryOutcome(candidate.Id, candidate.DisplayName, probe.Success,
                probe.LatencyMs, probe.Success ? null : probe.FailureKind ?? AiFailureKind.HttpError,
                probe.Success, probe.Detail));
            if (probe.Success)
            {
                verified.Add(candidate);
                events.Add(new AiDirectoryEvent(now, AiDirectoryEventKind.Registered, candidate.Id,
                    candidate.DisplayName, probe.Detail));
            }
            else
            {
                events.Add(new AiDirectoryEvent(now, AiDirectoryEventKind.Rejected, candidate.Id,
                    candidate.DisplayName, probe.Detail));
            }
            if (verified.Count >= Budget.Verified) break;
        }
        return new DiscoveryResult(verified, outcomes, events);
    }

    private sealed record AiModelListEntry(string Id, bool IsFree = false);

    private sealed record PageResult(
        IReadOnlyList<AiModelListEntry> Models, bool HasMore, string? NextUrl)
    {
        public static PageResult Empty { get; } = new([], false, null);
    }

    private async Task<PageResult> FetchPageAsync(
        string url, int page, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        using var response = await _generator.Client.GetAsync(url, timeout.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return PageResult.Empty;
        if (response.Content.Headers.ContentLength is > 1024 * 1024) return PageResult.Empty;
        var body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        if (body.Length > 1024 * 1024) return PageResult.Empty;
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var array = root.ValueKind == JsonValueKind.Array
            ? root
            : root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                ? data
                : default;
        if (array.ValueKind != JsonValueKind.Array) return PageResult.Empty;

        var models = new List<AiModelListEntry>();
        foreach (var item in array.EnumerateArray())
        {
            var id = item.ValueKind == JsonValueKind.String
                ? item.GetString()
                : item.ValueKind == JsonValueKind.Object &&
                  item.TryGetProperty("id", out var property) &&
                  property.ValueKind == JsonValueKind.String
                    ? property.GetString()
                    : null;
            if (CleanModelId(id) is { Length: > 0 } clean && clean.Length <= 80)
            {
                var isFree = item.ValueKind == JsonValueKind.Object &&
                             (ReadBool(item, "isFree") || ReadBool(item, "is_free"));
                models.Add(new AiModelListEntry(clean, isFree));
            }
        }

        var hasMore = ReadBool(root, "has_more") || ReadBool(root, "hasMore") ||
                      (ReadNumber(root, "total") is { } total && models.Count > 0 && page * 100 + models.Count < total);
        var nextUrl = ReadText(root, "next") ?? ReadText(root, "next_url") ?? ReadText(root, "nextUrl");
        if (nextUrl is not null && !IsSafeNextUrl(nextUrl, url)) nextUrl = null;
        var cursor = ReadText(root, "next_cursor") ?? ReadText(root, "nextCursor");
        if (nextUrl is null && cursor is not null)
            nextUrl = SetQuery(url, "cursor", cursor.Length <= 80 ? cursor : string.Empty);
        var limit = ReadNumber(root, "limit") ?? 100;
        if (nextUrl is null && hasMore)
            nextUrl = SetQuery(SetQuery(url, "limit", limit.ToString()), "offset",
                ((page + 1) * limit).ToString());
        if (nextUrl is not null && !IsHttps(nextUrl)) nextUrl = null;
        return new PageResult(models, hasMore && models.Count > 0, nextUrl);
    }

    private static bool ReadBool(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) &&
        (value.ValueKind is JsonValueKind.True or JsonValueKind.False) && value.GetBoolean();

    private static string? ReadText(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text && text.Length <= 500
            ? text
            : null;

    private static int? ReadNumber(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) &&
        number is > 0 and <= 10000
            ? number
            : null;

    private static string SetQuery(string url, string key, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return url;
        var split = url.IndexOf('?');
        var prefix = split < 0 ? url : url[..split];
        var pairs = (split < 0 ? string.Empty : url[(split + 1)..])
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !part.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
            .ToList();
        pairs.Add(key + "=" + Uri.EscapeDataString(value));
        return prefix + "?" + string.Join("&", pairs);
    }

    private static bool IsSafeNextUrl(string next, string original)
    {
        if (!Uri.TryCreate(next, UriKind.Absolute, out var uri) || !IsHttps(next) || next.Length > 500) return false;
        if (!Uri.TryCreate(original, UriKind.Absolute, out var source)) return false;
        return string.Equals(uri.Host, source.Host, StringComparison.OrdinalIgnoreCase) &&
               uri.Port == source.Port;
    }

    /// <summary>OpenAI 호환 채팅 엔드포인트에서 여러 후보 모델 목록 주소를 만든다.</summary>
    internal static IReadOnlyList<string> ModelListUrls(string endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || !IsHttps(endpoint)) return [];
        var root = $"{uri.Scheme}://{uri.Authority}";
        var path = uri.AbsolutePath.TrimEnd('/');
        var result = new List<string>();
        if (path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            result.Add(root + path[..^"/chat/completions".Length] + "/models");
        else if (path.EndsWith("/openai", StringComparison.OrdinalIgnoreCase))
            result.Add(root + path[..^"/openai".Length] + "/models");
        result.Add(root + "/api/v1/models");
        result.Add(root + "/v1/models");
        result.Add(root + "/api/models");
        result.Add(root + "/models");
        return result.Where(url => !url.EndsWith("//models", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal).Take(6).ToArray();
    }

    /// <summary>연속 실패 모델 비율에 따른 요청 예산 배율(100/50/25%).</summary>
    internal static int FailureScale(int failing, int total)
    {
        if (total <= 0 || failing <= 0) return 100;
        var ratio = (double)failing / total;
        return ratio >= 0.75 ? 25 : ratio >= 0.4 ? 50 : 100;
    }

    internal static bool IsFreeModelId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        var value = id.ToLowerInvariant();
        return value.Contains(":free", StringComparison.Ordinal) ||
               value.Contains("/free", StringComparison.Ordinal) ||
               value.Contains("free-", StringComparison.Ordinal) ||
               value.EndsWith("-free", StringComparison.Ordinal) ||
               value == "free";
    }

    /// <summary>같은 게이트웨이의 별칭·대소문자 차이를 하나의 모델로 본다.</summary>
    internal static string NormalizeKey(string endpoint, string model)
    {
        var host = Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            ? uri.Host.ToLowerInvariant()
            : "unknown";
        var text = CleanModelId(model)?.ToLowerInvariant().Replace("_", "-") ?? string.Empty;
        var slash = text.LastIndexOf('/');
        if (slash >= 0) text = text[(slash + 1)..];
        return host + "|" + text;
    }

    private static string? CleanModelId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (text.Length > 80) return null;
        return text.All(ch => char.IsLetterOrDigit(ch) || ch is '.' or '_' or ':' or '/' or '-')
            ? text
            : null;
    }

    private static AiProvider CreateCandidate(string endpoint, string? fallbackEndpoint, string model)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(endpoint + "\n" + model));
        var suffix = Convert.ToHexString(digest.AsSpan(0, 6)).ToLowerInvariant();
        var display = model.Contains('/') ? model[(model.LastIndexOf('/') + 1)..] : model;
        return new AiProvider(
            "discovered-" + suffix,
            endpoint,
            model,
            "자동 발견 · " + display,
            new AiProviderProfile("자동 수집", "품질 확인 후 등록", AiPromptStyle.Balanced, 0.2, 2048),
            IsHttps(fallbackEndpoint) ? fallbackEndpoint : null);
    }

    private static bool IsHttps(string? endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
        string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
}
