using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ScreenSaverCraft.App.Windows;

/// <summary>Windows 화면보호기 설정 창(/p) 안에 표시되는 축소 미리보기.</summary>
public partial class PreviewWindow : Window
{
    private readonly IntPtr _parentHandle;
    private readonly DispatcherTimer _parentWatch = new(DispatcherPriority.Normal)
    {
        Interval = TimeSpan.FromMilliseconds(700)
    };
    private bool _shutdownStarted;
    private IntPtr _childHandle;
    private int _lastWidth;
    private int _lastHeight;

    public PreviewWindow(IntPtr parentHandle)
    {
        InitializeComponent();
        _parentHandle = parentHandle;
        View.Options = RuntimeProjectLoader.Load().Options;
        _parentWatch.Tick += (_, _) =>
        {
            if (!Win32.IsWindow(_parentHandle))
            {
                _parentWatch.Stop();
                BeginShutdown();
                return;
            }
            // 부모가 리사이즈되면 자식도 같은 크기로 따라간다. 존재 여부만 보면 미리보기가 잘려 보인다.
            if (_childHandle == IntPtr.Zero ||
                !Win32.TryGetClientSize(_parentHandle, out var width, out var height)) return;
            if (width == _lastWidth && height == _lastHeight) return;
            _lastWidth = width;
            _lastHeight = height;
            Win32.ResizeChild(_childHandle, width, height);
        };
        Loaded += (_, _) =>
        {
            // 부모가 이미 사라졌으면 자식 창으로 남기지 않고 즉시 종료한다.
            _childHandle = new WindowInteropHelper(this).Handle;
            if (!Win32.EmbedInto(_childHandle, _parentHandle))
            {
                // Loaded 도중 닫으면 WPF가 불안정해질 수 있으므로 다음 디스패치로 미룬다.
                Dispatcher.BeginInvoke(new Action(BeginShutdown));
                return;
            }
            if (Win32.TryGetClientSize(_parentHandle, out var width, out var height))
            {
                _lastWidth = width;
                _lastHeight = height;
            }
            // 부모 설정 창이 닫히면 WM_DESTROY로 자식이 파괴되며 WPF Closed가 오지 않을 수 있다.
            // 부모 핸들을 주기적으로 확인해 숨은 프로세스가 남지 않게 한다.
            _parentWatch.Start();
        };
        Closed += (_, _) => BeginShutdown();
    }

    private void BeginShutdown()
    {
        if (_shutdownStarted) return;
        _shutdownStarted = true;
        _parentWatch.Stop();
        if (IsLoaded) Close();
        Application.Current.Shutdown();
    }
}
