using ScreenSaverCraft.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ScreenSaverCraft.App.Ai;

/// <summary>자동 수집 모델·제거/차단 기록·건강도·이벤트·설정을 함께 저장한다.</summary>
internal sealed record AiDirectoryData(
    IReadOnlyList<AiProvider> Discovered,
    IReadOnlyList<string> Retired,
    IReadOnlyList<string> Blocked,
    IReadOnlyDictionary<string, AiModelHealth> Health,
    IReadOnlyList<AiDirectoryEvent> Events,
    IReadOnlyList<string> Favorites,
    AiDirectorySettings Settings,
    DateTimeOffset? LastCheck)
{
    public static AiDirectoryData Empty { get; } = new(
        [], [], [], new Dictionary<string, AiModelHealth>(StringComparer.OrdinalIgnoreCase),
        [], [], AiDirectorySettings.Default, null);
}

/// <summary>
/// 자동 점검 결과를 로컬 앱 데이터에 저장한다. 프롬프트·API 키·생성 결과·요청 본문은 기록하지 않는다.
/// </summary>
internal sealed class AiDirectoryStore
{
    private const int MaxStoredEvents = 40;
    private const int MaxStoredHealth = 256;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly string _path;

    public AiDirectoryStore(string? path = null)
    {
        _path = string.IsNullOrWhiteSpace(path) ? DefaultPath : path!;
    }

    public static string DefaultPath => System.IO.Path.Combine(ProjectStore.AppDataRoot, "ai-directory.json");

    public string Path => _path;

    public AiDirectoryData Load()
    {
        try
        {
            if (!File.Exists(_path)) return AiDirectoryData.Empty;
            var json = File.ReadAllText(_path);
            if (json.Length > 512 * 1024) return AiDirectoryData.Empty;
            var root = JsonSerializer.Deserialize<StoredRoot>(json, JsonOptions);
            if (root is null) return AiDirectoryData.Empty;

            var discovered = (root.Discovered ?? [])
                .Select(ConvertProvider)
                .Where(p => p is not null)
                .Select(p => p!)
                .Take(AiProviderCatalog.MaxDiscoveredProviders)
                .ToArray();
            var retired = CleanIds(root.Retired, AiProviderCatalog.MaxRetiredProviders);
            var blocked = CleanIds(root.Blocked, AiProviderCatalog.MaxRetiredProviders);
            var health = new Dictionary<string, AiModelHealth>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in root.Health ?? [])
            {
                var id = CleanId(item?.Id);
                if (id.Length == 0 || health.Count >= MaxStoredHealth) continue;
                health[id] = ConvertHealth(item!);
            }
            var events = (root.Events ?? [])
                .Select(ConvertEvent)
                .Where(e => e is not null)
                .Select(e => e!)
                .TakeLast(MaxStoredEvents)
                .ToArray();
            var favorites = CleanIds(root.Favorites, AiProviderCatalog.MaxFavoriteProviders);
            var minutes = root.CheckIntervalMinutes is > 0 and <= 24 * 7
                ? root.CheckIntervalMinutes.Value
                : AiProviderCatalog.DefaultInterval.TotalMinutes;
            var settings = new AiDirectorySettings(
                TimeSpan.FromMinutes(minutes),
                root.AutoRegister ?? true,
                SanitizeMax(root.MaxAutoProviders));
            return new AiDirectoryData(discovered, retired, blocked, health, events, favorites, settings, root.LastCheck);
        }
        catch
        {
            // 저장 파일이 깨졌으면 기본 시드로 다시 시작한다. 자동 점검 자체는 막지 않는다.
            return AiDirectoryData.Empty;
        }
    }

    public void Save(AiDirectoryData data)
    {
        var root = new StoredRoot
        {
            Version = 3,
            CheckIntervalMinutes = Math.Round(data.Settings.CheckInterval.TotalMinutes, 3),
            AutoRegister = data.Settings.AutoRegister,
            MaxAutoProviders = data.Settings.MaxAutoProviders,
            LastCheck = data.LastCheck,
            Discovered = data.Discovered.Select(StoredProvider.From).ToList(),
            Retired = data.Retired.ToList(),
            Blocked = data.Blocked.ToList(),
            Health = data.Health.Select(pair => StoredHealth.From(pair.Key, pair.Value)).ToList(),
            Events = data.Events.TakeLast(MaxStoredEvents).Select(StoredEvent.From).ToList(),
            Favorites = data.Favorites.ToList()
        };
        var directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(root, JsonOptions));
        File.Move(temporary, _path, true);
    }

    private static int SanitizeMax(int? value) =>
        value is >= 4 and <= AiProviderCatalog.MaxDiscoveredProviders
            ? value.GetValueOrDefault()
            : AiProviderCatalog.MaxDiscoveredProviders;

    private static string[] CleanIds(IEnumerable<string>? values, int max) =>
        (values ?? [])
            .Select(CleanId)
            .Where(id => id.Length > 0 && id != "custom")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToArray();

    private static AiProvider? ConvertProvider(StoredProvider? item)
    {
        if (item is null) return null;
        var id = CleanId(item.Id);
        var endpoint = CleanHttpsUrl(item.Endpoint);
        var model = CleanId(item.Model);
        if (id.Length == 0 || endpoint is null || model.Length == 0) return null;

        var style = Enum.TryParse<AiPromptStyle>(item.Style, true, out var parsed)
            ? parsed
            : AiPromptStyle.Balanced;
        var temperature = item.Temperature is >= 0 and <= 1 ? item.Temperature.Value : 0.2;
        var maxTokens = item.MaxTokens is >= 512 and <= 8192 ? item.MaxTokens.Value : 2048;
        var profile = new AiProviderProfile(
            CleanText(item.Role, 40) is { Length: > 0 } role ? role : "자동 수집",
            CleanText(item.Automation, 40) is { Length: > 0 } automation ? automation : "품질 확인 후 등록",
            style, temperature, maxTokens);
        return new AiProvider(
            id, endpoint, model, CleanText(item.DisplayName, 60) is { Length: > 0 } name ? name : model,
            profile, CleanHttpsUrl(item.FallbackEndpoint));
    }

    private static AiModelHealth ConvertHealth(StoredHealth item)
    {
        var kind = Enum.TryParse<AiFailureKind>(item.LastFailureKind, true, out var parsed)
            ? parsed
            : (AiFailureKind?)null;
        return new AiModelHealth(
            Clamp(item.Successes), Clamp(item.Failures), Clamp(item.ConsecutiveFailures),
            Clamp(item.QualityPasses), Clamp(item.QualityFailures),
            item.AverageLatencyMs is >= 0 and <= 120000 ? item.AverageLatencyMs : null,
            item.Score is >= 0 and <= 100 ? item.Score : AiModelHealth.Empty.Score,
            item.LastSuccessUtc, item.LastFailureUtc, kind);
    }

    private static AiDirectoryEvent? ConvertEvent(StoredEvent? item)
    {
        if (item is null) return null;
        var kind = Enum.TryParse<AiDirectoryEventKind>(item.Kind, true, out var parsed)
            ? parsed
            : AiDirectoryEventKind.Settings;
        var id = CleanId(item.ProviderId);
        if (id.Length == 0) return null;
        return new AiDirectoryEvent(item.At, kind, id,
            CleanText(item.DisplayName, 60), CleanText(item.Detail, 160));
    }

    private static int Clamp(int? value) => value is >= 0 and <= 100000 ? value.Value : 0;

    private static string CleanId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var text = value.Trim();
        if (text.Length > 80) return string.Empty;
        return text.All(ch => char.IsLetterOrDigit(ch) || ch is '.' or '_' or ':' or '/' or '-')
            ? text
            : string.Empty;
    }

    private static string CleanText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var text = value.Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    private static string? CleanHttpsUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 500) return null;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return null;
        return uri.ToString();
    }

    private sealed class StoredRoot
    {
        public int Version { get; set; }
        public double? CheckIntervalMinutes { get; set; }
        public bool? AutoRegister { get; set; }
        public int? MaxAutoProviders { get; set; }
        public DateTimeOffset? LastCheck { get; set; }
        public List<StoredProvider> Discovered { get; set; } = [];
        public List<string> Retired { get; set; } = [];
        public List<string> Blocked { get; set; } = [];
        public List<StoredHealth> Health { get; set; } = [];
        public List<StoredEvent> Events { get; set; } = [];
        public List<string> Favorites { get; set; } = [];
    }

    private sealed class StoredProvider
    {
        public string Id { get; set; } = string.Empty;
        public string Endpoint { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? FallbackEndpoint { get; set; }
        public string? Role { get; set; }
        public string? Automation { get; set; }
        public string? Style { get; set; }
        public double? Temperature { get; set; }
        public int? MaxTokens { get; set; }

        public static StoredProvider From(AiProvider provider) => new()
        {
            Id = provider.Id,
            Endpoint = provider.Endpoint,
            Model = provider.Model,
            DisplayName = provider.DisplayName,
            FallbackEndpoint = provider.FallbackEndpoint,
            Role = provider.EffectiveProfile.Role,
            Automation = provider.EffectiveProfile.Automation,
            Style = provider.EffectiveProfile.Style.ToString(),
            Temperature = provider.EffectiveProfile.Temperature,
            MaxTokens = provider.EffectiveProfile.MaxTokens
        };
    }

    private sealed class StoredHealth
    {
        public string Id { get; set; } = string.Empty;
        public int Successes { get; set; }
        public int Failures { get; set; }
        public int ConsecutiveFailures { get; set; }
        public int QualityPasses { get; set; }
        public int QualityFailures { get; set; }
        public long? AverageLatencyMs { get; set; }
        public int Score { get; set; }
        public DateTimeOffset? LastSuccessUtc { get; set; }
        public DateTimeOffset? LastFailureUtc { get; set; }
        public string? LastFailureKind { get; set; }

        public static StoredHealth From(string id, AiModelHealth health) => new()
        {
            Id = id,
            Successes = health.Successes,
            Failures = health.Failures,
            ConsecutiveFailures = health.ConsecutiveFailures,
            QualityPasses = health.QualityPasses,
            QualityFailures = health.QualityFailures,
            AverageLatencyMs = health.AverageLatencyMs,
            Score = health.Score,
            LastSuccessUtc = health.LastSuccessUtc,
            LastFailureUtc = health.LastFailureUtc,
            LastFailureKind = health.LastFailureKind?.ToString()
        };
    }

    private sealed class StoredEvent
    {
        public DateTimeOffset At { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string ProviderId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;

        public static StoredEvent From(AiDirectoryEvent item) => new()
        {
            At = item.At,
            Kind = item.Kind.ToString(),
            ProviderId = item.ProviderId,
            DisplayName = item.DisplayName,
            Detail = item.Detail
        };
    }
}
