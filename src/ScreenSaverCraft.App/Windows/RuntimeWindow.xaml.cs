using ScreenSaverCraft.Core;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Threading;

namespace ScreenSaverCraft.App.Windows;

/// <summary>OS가 /s로 호출하는 전체화면 화면보호기 창.</summary>
public partial class RuntimeWindow : Window
{
    private SaverOptions _options;
    private readonly bool _allowLock;
    private readonly bool _lockOnExit;
    private readonly string? _monitorKey;
    private readonly RuntimeSession? _session;
    private readonly DispatcherTimer? _rotationTimer;
    private PlaylistRotation? _rotation;
    // 생성자에서 미디어를 푸는 동안 유예 시간이 흐르지 않도록 창이 보인 뒤에 시작 시각을 잡는다.
    // null이면 아직 창이 렌더링되지 않았다는 뜻이며 이때 들어온 입력은 무시한다.
    private DateTime? _started;
    private bool _closing;
    private bool _lostFocusBeforeRender;

    /// <param name="shutdownOnClose">/s 단독 실행일 때만 true. 편집기의 테스트 창은 false여야 닫아도 편집기가 유지된다.</param>
    /// <param name="allowLock">종료 시 잠금을 실제로 수행할지 여부. 편집기 테스트 창은 false.</param>
    /// <param name="monitorKey">개별 설정을 적용할 모니터의 표시 장치 이름. null이면 공통 설정을 쓴다.</param>
    /// <param name="session">다중 모니터 실행 세션. 지정하면 종료와 표시 변경을 세션이 조율한다.</param>
    public RuntimeWindow(SaverOptions? options = null, bool shutdownOnClose = true, bool allowLock = true,
        ScreenSaverProject? playlistSource = null, string? monitorKey = null, RuntimeSession? session = null)
    {
        InitializeComponent();
        _allowLock = allowLock;
        _monitorKey = monitorKey;
        _session = session;
        var project = playlistSource ?? (options is null ? RuntimeProjectLoader.Load() : null);
        _options = options ?? project!.Options;
        _lockOnExit = allowLock && _options.LockOnExit;
        // 다중 모니터 세션에서는 세션이 고른 한 창에서만 배경 음악을 재생한다.
        if (session is not null) View.BackgroundMusicEnabled = false;
        View.Options = _options;
        // 모니터에 개별 템플릿이 지정돼 있으면 재생목록 순환 없이 그 템플릿을 유지한다.
        if (project is { } playlist && playlist.PlaylistTemplates.Count > 1 &&
            (monitorKey is null || !playlist.HasMonitorOptions(monitorKey)))
        {
            _rotation = new PlaylistRotation(playlist.PlaylistTemplates, playlist.PlaylistShuffle);
            _rotationTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(Math.Clamp(playlist.PlaylistSeconds, 5, 3600))
            };
            _rotationTimer.Tick += (_, _) => RotateTemplate(playlist);
            Loaded += (_, _) => _rotationTimer.Start();
            Closed += (_, _) => _rotationTimer.Stop();
        }

        if (session is null)
            SetBounds(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        Cursor = Cursors.None;

        // 실행 중 모니터 추가/제거나 배율 변경이 있어도 화면 전체를 계속 덮는다.
        SourceInitialized += (_, _) =>
        {
            var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            source?.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (msg is 0x007E or 0x02E0) UpdateVirtualScreenBounds();
                return IntPtr.Zero;
            });
        };

        PreviewMouseMove += OnInput;
        MouseDown += OnInput;
        KeyDown += OnInput;
        // 터치도 마우스/키와 같은 유예 시간과 중복 제거 경로를 탄다.
        TouchDown += OnInput;
        // Alt+Tab 등으로 포커스를 잃으면 화면보호기가 다른 창 위에 그대로 남지 않게 종료한다.
        Deactivated += (_, _) =>
        {
            if (_closing) return;
            // 같은 세션의 다른 모니터 창이 방금 활성화된 경우는 종료 의도가 아니다.
            if (_session is not null && _session.HasOtherActiveWindow(this)) return;
            // 입력 유예(900ms)는 오클릭 방지용이고 포커스 상실은 명시적인 종료 의도다.
            // 렌더 전에 포커스를 잃으면 표시된 뒤 즉시 종료해 Topmost 잔존을 막는다.
            if (_started is null)
            {
                _lostFocusBeforeRender = true;
                Topmost = false;
                return;
            }
            if (_session is not null)
            {
                // 형제 창 활성화가 Deactivated보다 늦게 반영될 수 있으므로 한 틱 뒤에 다시 확인한다.
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!_closing && !_session.HasOtherActiveWindow(this)) _session.Exit();
                }));
                return;
            }
            Exit();
        };
        // 외부(UIA/WM_CLOSE)로 닫힐 때도 _closing을 세워 Deactivated가 다시 Close하지 않게 한다.
        Closing += (_, _) => _closing = true;
        if (shutdownOnClose) Closed += (_, _) => Application.Current.Shutdown();
    }

    /// <summary>세션의 배경 음악 소유자 선정에 쓰는 현재 옵션의 배경 음악 유무.</summary>
    public bool HasBackgroundMusic => View.HasBackgroundMusic;

    /// <summary>이 창에서 배경 음악을 재생할지 세션이 지정한다.</summary>
    public void SetBackgroundMusicEnabled(bool enabled) => View.BackgroundMusicEnabled = enabled;

    /// <summary>이 창이 덮을 화면 영역을 지정한다.</summary>
    public void SetBounds(double left, double top, double width, double height)
    {
        if (width <= 0 || height <= 0) return;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
    }

    /// <summary>세션이 관리하지 않는 단독 창은 닫힐 때 다시 열지 않고, 세션 창은 배치를 갱신한다.</summary>
    private void UpdateVirtualScreenBounds()
    {
        if (_session is not null)
        {
            _session.OnDisplayChanged();
            return;
        }
        SetBounds(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        _started = DateTime.Now;
        Activate();
        Focus();
        if (_lostFocusBeforeRender) Dispatcher.BeginInvoke(new Action(Exit));
    }

    private void OnInput(object? sender, InputEventArgs e)
    {
        if (_closing || _started is null || DateTime.Now - _started.Value < TimeSpan.FromMilliseconds(900)) return;
        if (e is MouseEventArgs mouse && e.RoutedEvent == PreviewMouseMoveEvent && mouse.GetPosition(this) == _lastPosition) return;
        if (e is MouseEventArgs current) _lastPosition = current.GetPosition(this);
        Exit();
    }

    private Point _lastPosition = new(-1, -1);

    private void Exit()
    {
        // Closing/Deactivated가 겹쳐 중복 Close되면 "창을 닫는 중" 예외가 나고 앱 전체가 종료될 수 있다.
        if (_closing) return;
        if (_session is not null)
        {
            _session.Exit();
            return;
        }
        _closing = true;
        if (_lockOnExit)
        {
            try { LockWorkStation(); } catch { /* 잠금 실패 시 그냥 종료 */ }
        }
        try { Close(); } catch { /* 이미 닫히는 중이면 무시 */ }
    }

    /// <summary>다른 창의 종료 요청으로 닫힐 때 잠금을 중복 수행하지 않고 닫는다.</summary>
    public void CloseSilently()
    {
        if (_closing) return;
        _closing = true;
        try { Close(); } catch { /* 이미 닫히는 중이면 무시 */ }
    }

    /// <summary>재생목록의 다음 템플릿으로 전환한다. 저장된 템플릿 옵션이 없으면 기본값을 쓴다.</summary>
    private void RotateTemplate(ScreenSaverProject project)
    {
        if (_closing || _rotation is null) return;
        if (_monitorKey is not null && project.HasMonitorOptions(_monitorKey)) return;
        var template = _rotation.Next();
        if (template is null) return;
        var next = project.GetTemplateOptions(template);
        next.LockOnExit = _options.LockOnExit;
        next.MaxFps = _options.MaxFps;
        _options = next;
        View.Options = next;
        _session?.RefreshBackgroundMusicOwnership();
    }

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();
}
