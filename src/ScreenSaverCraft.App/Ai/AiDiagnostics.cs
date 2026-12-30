using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace ScreenSaverCraft.App.Ai;

/// <summary>
/// 지원용 진단 정보를 만든다. 프롬프트·API 키·생성 결과·요청 본문·사용자 지정 엔드포인트 주소는
/// 포함하지 않고, 모델 ID· 건강도·설정·이벤트 종류만 기록한다.
/// </summary>
internal static class AiDiagnostics
{
    public static string Build(AiDirectoryMonitor monitor)
    {
        var catalog = monitor.Catalog;
        var settings = monitor.Settings;
        var text = new StringBuilder();
        text.AppendLine("AhBiYout Screen SaverCraft — 무료 AI 진단 정보");
        text.AppendLine("생성 시각: " + DateTimeOffset.Now.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss"));
        text.AppendLine("앱 버전: " + typeof(AiDiagnostics).Assembly.GetName().Version);
        text.AppendLine("실행 환경: " + Environment.OSVersion + " / " + RuntimeInformation.FrameworkDescription);
        text.AppendLine("사용자 지정 엔드포인트: " + (catalog.UsesCustomEndpoint ? "지정됨(주소는 기록하지 않음)" : "아님"));
        text.AppendLine($"점검 주기: {settings.CheckInterval.TotalMinutes}분, 실제 간격: {monitor.EffectiveInterval.TotalMinutes}분");
        text.AppendLine($"자동 등록: {(settings.AutoRegister ? "사용" : "중지")}, 상한: {settings.MaxAutoProviders}개, " +
                        $"요청 예산: {monitor.Budget.ScalePercent}%");
        text.AppendLine($"마지막 점검: {monitor.LastCheck?.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss") ?? "없음"}");
        text.AppendLine($"발견: {monitor.DiscoveredCount}개, 종료 제외: {monitor.RetiredCount}개, " +
                        $"차단: {monitor.BlockedCount}개");

        text.AppendLine();
        text.AppendLine("[모델별 건강도]");
        foreach (var provider in catalog.All)
        {
            var health = monitor.Health(provider.Id);
            var state = catalog.IsBlockedId(provider.Id) ? "차단됨"
                : catalog.IsRetiredId(provider.Id) ? "종료 제외"
                : "사용 중";
            text.AppendLine($"- {Safe(provider.Id, 80)} / 모델 {Safe(provider.Model, 80)} / {state} / " +
                            $"점수 {health.Score} / 성공 {health.Successes} / 실패 {health.Failures} / " +
                            $"품질 통과 {health.QualityPasses} / 품질 실패 {health.QualityFailures} / " +
                            $"평균 응답 {(health.AverageLatencyMs?.ToString() ?? "-")}ms / " +
                            $"연속 실패 {health.ConsecutiveFailures}");
        }

        text.AppendLine();
        text.AppendLine("[최근 자동 수집 이벤트]");
        var events = monitor.Events.TakeLast(12).ToArray();
        if (events.Length == 0) text.AppendLine("- 없음");
        foreach (var item in events)
            text.AppendLine($"- {item.At.LocalDateTime:yyyy-MM-dd HH:mm:ss} {item.Kind} {Safe(item.ProviderId, 80)}");

        text.AppendLine();
        text.AppendLine("[최근 전환 실패]");
        var failures = AiStatusTracker.SnapshotFailures().TakeLast(8).ToArray();
        if (failures.Length == 0) text.AppendLine("- 없음");
        foreach (var failure in failures)
            text.AppendLine($"- {failure.At.LocalDateTime:yyyy-MM-dd HH:mm:ss} {Safe(failure.Provider, 80)} / " +
                            $"{failure.Phase} / {failure.Kind} / HTTP {failure.HttpStatus?.ToString() ?? "-"}");

        text.AppendLine();
        text.AppendLine("기록하지 않는 항목: 프롬프트, API 키, 생성 결과, 요청 본문, 사용자 지정 엔드포인트 주소, 이벤트 상세 문구");
        return text.ToString();
    }

    /// <summary>외부에서 온 문자열은 진단 파일에 넣기 전에 안전한 문자만 남긴다.</summary>
    private static string Safe(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return "-";
        var text = new string(value.Trim().Take(maxLength)
            .Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '_' or ':' or '/' or '-' or ' ' ? ch : '?')
            .ToArray());
        return text.Length == 0 ? "-" : text;
    }
}
