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
    private readonly DispatcherTimer? _rotationTimer;
    private PlaylistRotation? _rotation;
    // 생성자에서 미디어를 푸는 동안 유예 시간이 흐르지 않도록 창이 보인 뒤에 시작 시각을 잡는다.
    // null이면 아직 창이 렌더링되지 않았다는 뜻이며 이때 들어온 입력은 무시한다.
    private DateTime? _started;
    private bool _closing;
    private bool _lostFocusBeforeRender;

    /// <param name="shutdownOnClose">/s 단독 실행일 때만 true. 편집기의 테스트 창은 false여야 닫아도 편집기가 유지된다.</param>
    /// <param name="allowLock">종료 시 잠금을 실제로 수행할지 여부. 편집기 테스트 창은 false.</param>
    public RuntimeWindow(SaverOptions? options = null, bool shutdownOnClose = true, bool allowLock = true,
        ScreenSaverProject? playlistSource = null)
    {
        InitializeComponent();
        _allowLock = allowLock;
        var project = playlistSource ?? (options is null ? RuntimeProjectLoader.Load() : null);
        _options = options ?? project!.Options;
        _lockOnExit = allowLock && _options.LockOnExit;
        View.Options = _options;
        if (project is { } playlist && playlist.PlaylistTemplates.Count > 1)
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

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Cursor = Cursors.None;

        // 실행 중 모니터 추가/제거나 배율 변경이 있어도 가상 화면 전체를 계속 덮는다.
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
            // 입력 유예(900ms)는 오클릭 방지용이고 포커스 상실은 명시적인 종료 의도다.
            // 렌더 전에 포커스를 잃으면 표시된 뒤 즉시 종료해 Topmost 잔존을 막는다.
            if (_started is null)
            {
                _lostFocusBeforeRender = true;
                Topmost = false;
                return;
            }
            Exit();
        };
        // 외부(UIA/WM_CLOSE)로 닫힐 때도 _closing을 세워 Deactivated가 다시 Close하지 않게 한다.
        Closing += (_, _) => _closing = true;
        if (shutdownOnClose) Closed += (_, _) => Application.Current.Shutdown();
    }

    private void UpdateVirtualScreenBounds()
    {
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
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
        _closing = true;
        if (_lockOnExit)
        {
            try { LockWorkStation(); } catch { /* 잠금 실패 시 그냥 종료 */ }
        }
        try { Close(); } catch { /* 이미 닫히는 중이면 무시 */ }
    }

    /// <summary>재생목록의 다음 템플릿으로 전환한다. 저장된 템플릿 옵션이 없으면 기본값을 쓴다.</summary>
    private void RotateTemplate(ScreenSaverProject project)
    {
        if (_closing || _rotation is null) return;
        var template = _rotation.Next();
        if (template is null) return;
        var next = project.GetTemplateOptions(template);
        next.LockOnExit = _options.LockOnExit;
        next.MaxFps = _options.MaxFps;
        _options = next;
        View.Options = next;
    }

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();
}
