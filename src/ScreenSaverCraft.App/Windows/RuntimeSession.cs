using ScreenSaverCraft.Core;
using System.Runtime.InteropServices;
using System.Windows;

namespace ScreenSaverCraft.App.Windows;

/// <summary>
/// 연결된 모니터마다 개별 템플릿·옵션으로 전체화면 창을 띄우고,
/// 어느 모니터에서 입력이 들어와도 세션 전체를 한 번에 종료한다.
/// </summary>
public sealed class RuntimeSession
{
    private readonly ScreenSaverProject _project;
    private readonly SaverOptions _options;
    private readonly bool _allowLock;
    private readonly bool _shutdownOnClose;
    private readonly Dictionary<string, RuntimeWindow> _windows = new(StringComparer.OrdinalIgnoreCase);
    private bool _closing;

    /// <param name="fallbackOptions">프로젝트 없이 실행할 때 쓰는 공통 옵션.</param>
    public RuntimeSession(ScreenSaverProject? project = null, bool shutdownOnClose = true,
        bool allowLock = true, SaverOptions? fallbackOptions = null)
    {
        _project = project ?? RuntimeProjectLoader.Load();
        _options = fallbackOptions ?? _project.Options.Clone();
        _allowLock = allowLock;
        _shutdownOnClose = shutdownOnClose;
    }

    public IReadOnlyCollection<RuntimeWindow> Windows => _windows.Values;

    public void Start()
    {
        foreach (var monitor in DisplayMonitors.Current())
            AddOrUpdate(monitor);
    }

    /// <summary>모니터 추가·제거·배율 변경 시 창 목록과 위치를 현재 표시 장치에 맞춘다.</summary>
    public void OnDisplayChanged()
    {
        if (_closing) return;
        var monitors = DisplayMonitors.Current();
        var present = new HashSet<string>(monitors.Select(m => m.Key), StringComparer.OrdinalIgnoreCase);
        foreach (var key in _windows.Keys.Where(k => !present.Contains(k)).ToArray())
        {
            if (_windows.Remove(key, out var removed)) removed.CloseSilently();
        }
        foreach (var monitor in monitors)
            AddOrUpdate(monitor);
    }

    private void AddOrUpdate(DisplayMonitor monitor)
    {
        if (_closing) return;
        if (_windows.TryGetValue(monitor.Key, out var existing))
        {
            existing.SetBounds(monitor.Left, monitor.Top, monitor.Width, monitor.Height);
            return;
        }

        var options = _project.GetMonitorOptions(monitor.Key);
        // 잠금과 최대 FPS는 모니터별 시각 옵션이 아닌 프로젝트 전역 설정을 따른다.
        options.LockOnExit = _options.LockOnExit;
        options.MaxFps = _options.MaxFps;
        var window = new RuntimeWindow(options, shutdownOnClose: false, allowLock: false,
            playlistSource: _project, monitorKey: monitor.Key, session: this);
        window.SetBounds(monitor.Left, monitor.Top, monitor.Width, monitor.Height);
        _windows[monitor.Key] = window;
        window.Closed += (_, _) =>
        {
            if (!_closing) _windows.Remove(monitor.Key);
        };
        window.Show();
    }

    /// <summary>모니터별로 개별 설정이 지정됐는지 여부(재생목록 순환과의 충돌 방지에 쓴다).</summary>
    public bool HasMonitorOverride(string? monitorKey) => _project.HasMonitorOptions(monitorKey);

    public bool HasOtherActiveWindow(RuntimeWindow sender) =>
        !_closing && _windows.Values.Any(w => !ReferenceEquals(w, sender) && w.IsActive);

    /// <summary>어느 창에서든 종료가 요청되면 워크스테이션 잠금과 종료를 정확히 한 번 수행한다.</summary>
    public void Exit()
    {
        if (_closing) return;
        _closing = true;
        if (_allowLock && _options.LockOnExit)
        {
            try { LockWorkStation(); } catch { /* 잠금 실패 시 그냥 종료 */ }
        }
        foreach (var window in _windows.Values.ToArray()) window.CloseSilently();
        if (_shutdownOnClose) Application.Current.Shutdown();
    }

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();
}
