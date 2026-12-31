using ScreenSaverCraft.App.Ai;
using ScreenSaverCraft.App.Resources;
using ScreenSaverCraft.App.Themes;
using ScreenSaverCraft.App.Windows;
using ScreenSaverCraft.Core;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ScreenSaverCraft.App;

public partial class App : Application
{
    private const string EditorMutexName = @"Local\AhBiYoutScreenSaverCraft.Editor.Instance";
    private const string EditorActivateEventName = @"Local\AhBiYoutScreenSaverCraft.Editor.Activate";

    private bool _runtime;
    private AiDirectoryMonitor? _aiDirectoryMonitor;
    private static bool _highContrastWatcherAttached;
    private Mutex? _editorMutex;
    private EventWaitHandle? _editorActivateEvent;
    private ManualResetEvent? _editorActivationStop;
    private Thread? _editorActivationThread;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        var args = e.Args;
        var first = args.Length > 0 ? args[0].Trim() : string.Empty;

        // 설치 제거 직전에 호출된다. 이 앱의 .scr이 지정된 경우에만 해제한다.
        if (first.Equals("/u", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                RemoveSystemRegistrationOnUninstall();
                ScreensaverInstaller.RemoveIfOwned(AppContext.BaseDirectory);
            }
            catch (Exception ex)
            {
                // 제거 흐름은 막지 않지만 실패 근거는 error.log에 남긴다.
                LogError(new InvalidOperationException("화면보호기 설정 정리 실패", ex));
            }
            Shutdown();
            return;
        }

        // Windows 화면 보호기 목록 등록·제거는 관리자 권한이 필요해 runas로 다시 실행한 자기 자신이 처리한다.
        if (first.Equals(ScreensaverElevation.RegisterArgument, StringComparison.OrdinalIgnoreCase) ||
            first.Equals(ScreensaverElevation.UnregisterArgument, StringComparison.OrdinalIgnoreCase))
        {
            Shutdown(RunScreensaverRegistration(args));
            return;
        }

        // 구 명칭(Windows Screen SaverCraft) 데이터 폴더의 설정·미디어를 새 폴더로 비파괴 복사한다.
        // 테마·언어·활성 프로젝트를 읽기 전에 실행해야 기존 설정이 그대로 적용된다.
        ProjectStore.EnsureLegacyDataMigrated();

        _runtime = first.Equals("/s", StringComparison.OrdinalIgnoreCase) ||
                   first.Equals("/p", StringComparison.OrdinalIgnoreCase);

        // 저장된 앱 테마를 창이 열리기 전에 적용한다. 실패해도 기본 다크 테마로 시작한다.
        try { AppThemeCatalog.Apply(AppThemeStore.LoadId()); }
        catch (Exception ex)
        {
            LogError(ex);
            try { AppThemeCatalog.Apply(AppThemeCatalog.DarkId); } catch { /* 무시 */ }
        }

        // 실행 중 Windows 고대비 모드가 켜지거나 꺼지면 선택한 테마를 기준으로 리소스를 다시 적용한다.
        AttachHighContrastWatcher();

        // 저장된 UI 언어를 적용한다. 기본은 한국어.
        try { LocalizationManager.CurrentCulture = new CultureInfo(AppLanguageStore.LoadId() ?? "ko-KR"); }
        catch (Exception ex)
        {
            LogError(ex);
            try { LocalizationManager.CurrentCulture = new CultureInfo("ko-KR"); } catch { /* 무시 */ }
        }

        // /s는 부모 창 핸들을 받지 않는다. 두 번째 인자가 숫자여도 전체화면으로 실행해야 한다.
        // 연결된 모니터마다 개별 템플릿/옵션을 적용해 띄운다.
        if (first.Equals("/s", StringComparison.OrdinalIgnoreCase))
        {
            new RuntimeSession(shutdownOnClose: true, allowLock: true).Start();
            return;
        }
        // /p는 부모 창 핸들이 있을 때만 축소 미리보기를 띄운다.
        if (first.Equals("/p", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length >= 2 && long.TryParse(args[1], out var handle) && handle != 0)
            {
                new PreviewWindow(new IntPtr(handle)).Show();
                return;
            }
            // 유효한 핸들이 없으면 편집기다. 런타임 플래그를 내려 오류 메시지가 숨지 않게 한다.
            _runtime = false;
            StartEditor();
            return;
        }

        StartEditor();
    }

    /// <summary>편집기는 한 번에 하나만 실행한다. 두 번째 실행은 기존 창을 앞으로 가져오고 끝난다.</summary>
    private void StartEditor()
    {
        if (!TryEnterEditorSingleInstance())
        {
            Shutdown(0);
            return;
        }
        StartAiDirectoryMonitor();
        var editor = new EditorWindow();
        MainWindow = editor;
        editor.Show();
    }

    private bool TryEnterEditorSingleInstance()
    {
        try
        {
            _editorMutex = new Mutex(initiallyOwned: true, EditorMutexName, out var createdNew);
            if (!createdNew)
            {
                _editorMutex.Dispose();
                _editorMutex = null;
                try
                {
                    using var existing = EventWaitHandle.OpenExisting(EditorActivateEventName);
                    existing.Set();
                }
                catch
                {
                    // 기존 인스턴스가 막 종료 중이면 활성화 신호를 보낼 수 없다. 그냥 종료한다.
                }
                return false;
            }

            _editorActivateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EditorActivateEventName);
            _editorActivationStop = new ManualResetEvent(false);
            var stop = _editorActivationStop;
            var activate = _editorActivateEvent;
            _editorActivationThread = new Thread(() =>
            {
                try
                {
                    while (true)
                    {
                        var index = WaitHandle.WaitAny([activate, stop]);
                        if (index != 0) return;
                        Dispatcher.BeginInvoke(ActivateMainWindow);
                    }
                }
                catch
                {
                    // 종료 중 핸들이 닫히면 감시 스레드도 끝난다.
                }
            })
            {
                IsBackground = true,
                Name = "EditorActivationListener"
            };
            _editorActivationThread.Start();
            return true;
        }
        catch (Exception ex)
        {
            // 단일 인스턴스 보호 장치를 만들지 못해도 편집기 실행 자체는 막지 않는다.
            LogError(ex);
            return true;
        }
    }

    private void ActivateMainWindow()
    {
        if (MainWindow is not Window window) return;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Show();
        window.Activate();
        window.Focus();
    }

    /// <summary>
    /// 제거 프로그램이 실행될 때 이 앱이 System32에 등록한 화면보호기를 모두 정리한다.
    /// 등록본이 있을 때만 관리자 권한을 요청하고, 다른 앱이나 Windows 기본 화면보호기는 건드리지 않는다.
    /// </summary>
    private static void RemoveSystemRegistrationOnUninstall()
    {
        var registered = ScreensaverRegistration.GetRegisteredFiles(ScreensaverRegistration.SystemDirectory);
        if (registered.Count == 0) return;

        var applied = ScreensaverInstaller.GetStatus().ScreenSaverPath;
        var appliedWasOurs = ScreensaverRegistration.IsRegisteredPath(applied);
        ScreensaverElevation.TryUnregister(registered.Select(file => file.FileName).ToList(), out _);
        // 등록본이 실제로 사라졌으면 레지스트리에서도 해제한다.
        if (appliedWasOurs && !ScreensaverRegistration.IsRegisteredPath(applied)) ScreensaverInstaller.Remove();
    }

    /// <summary>관리자 권한으로 다시 실행된 자기 자신이 화면보호기 목록 등록/제거만 수행한다.</summary>
    private static int RunScreensaverRegistration(string[] args)
    {
        try
        {
            if (args[0].Equals(ScreensaverElevation.RegisterArgument, StringComparison.OrdinalIgnoreCase))
            {
                if (args.Length < 3 || string.IsNullOrWhiteSpace(args[1]) || string.IsNullOrWhiteSpace(args[2]))
                    throw new ArgumentException("등록할 화면보호기 경로와 이름이 없습니다.");

                // 등록이 성공한 뒤에만 이전 등록본을 지운다. 목록 창에서 고른 항목은 UI가 전달한다.
                var removeNames = new List<string>();
                for (var index = 3; index < args.Length; index++)
                {
                    if (args[index].Equals(ScreensaverElevation.RemoveArgument, StringComparison.OrdinalIgnoreCase))
                    {
                        for (index++; index < args.Length; index++) removeNames.Add(args[index]);
                        break;
                    }
                }

                ScreensaverRegistration.Register(args[1], ScreensaverRegistration.SystemDirectory, args[2]);
                foreach (var name in removeNames)
                {
                    if (string.Equals(name, args[2], StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        var path = Path.Combine(ScreensaverRegistration.SystemDirectory, name);
                        // 정리 실패는 등록 자체를 실패로 만들지 않는다. 원인만 로그에 남긴다.
                        if (File.Exists(path) &&
                            !ScreensaverRegistration.TryDelete(ScreensaverRegistration.SystemDirectory, name))
                            LogError(new IOException($"이전 화면보호기 등록본을 정리하지 못했습니다: {name}"));
                    }
                    catch (Exception ex)
                    {
                        LogError(new InvalidOperationException($"이전 화면보호기 등록본 정리 실패: {name}", ex));
                    }
                }
            }
            else
            {
                if (args.Length < 2)
                    throw new ArgumentException("제거할 화면보호기 이름이 없습니다.");
                for (var index = 1; index < args.Length; index++)
                {
                    var name = args[index];
                    var path = Path.Combine(ScreensaverRegistration.SystemDirectory, name);
                    // 파일이 남아 있는데 삭제되지 않았다면(다른 앱 파일·잠김) 실패로 알린다.
                    if (File.Exists(path) &&
                        !ScreensaverRegistration.TryDelete(ScreensaverRegistration.SystemDirectory, name))
                        throw new IOException($"화면보호기 파일을 삭제할 수 없습니다: {name}");
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            LogError(new InvalidOperationException("화면보호기 목록 등록/제거 실패", ex));
            return ScreensaverElevation.FailureExitCode;
        }
    }

    private void StartAiDirectoryMonitor()
    {
        try
        {
            var catalog = new AiProviderCatalog();
            // 사용자가 등록한 OpenAI 호환 텍스트 AI가 있으면 무료 모델보다 먼저 시도한다.
            catalog.SetCustomProvider(TextAiSettingsStore.Current.ToProvider());
            AiProviderCatalog.Current = catalog;
            var monitor = new AiDirectoryMonitor(new RotatingAiGenerator(), catalog);
            AiDirectoryMonitor.Current = monitor;
            _aiDirectoryMonitor = monitor;
            monitor.Start();
        }
        catch (Exception ex)
        {
            // 자동 점검 실패가 편집기 시작을 막지 않도록 하고 근거만 로그에 남긴다.
            LogError(ex);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_highContrastWatcherAttached)
        {
            SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
            _highContrastWatcherAttached = false;
        }
        _aiDirectoryMonitor?.Stop();
        AiDirectoryMonitor.Current = null;
        AiProviderCatalog.Current = null;
        try { _editorActivationStop?.Set(); } catch { /* 종료 중 무시 */ }
        _editorActivateEvent?.Dispose();
        _editorActivationStop?.Dispose();
        if (_editorMutex is not null)
        {
            try { _editorMutex.ReleaseMutex(); } catch { /* 소유하지 않은 경우 무시 */ }
            _editorMutex.Dispose();
            _editorMutex = null;
        }
        base.OnExit(e);
    }

    private static void AttachHighContrastWatcher()
    {
        if (_highContrastWatcherAttached) return;
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        _highContrastWatcherAttached = true;
    }

    private static void OnSystemParametersChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!string.Equals(e.PropertyName, nameof(SystemParameters.HighContrast), StringComparison.Ordinal)) return;
        var app = Application.Current;
        if (app is null) return;
        try
        {
            if (app.Dispatcher.CheckAccess()) AppThemeCatalog.Apply(AppThemeCatalog.CurrentId);
            else app.Dispatcher.Invoke(() => AppThemeCatalog.Apply(AppThemeCatalog.CurrentId));
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogError(e.Exception);
        if (!_runtime)
        {
            MessageBox.Show($"오류가 발생했습니다.\n\n{e.Exception.Message}\n\n로그 파일: {LogPath}",
                "AhBiYout Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        e.Handled = true;
        Shutdown();
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        LogError(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "알 수 없는 오류"));
    }

    private static string LogPath => Path.Combine(ProjectStore.AppDataRoot, "error.log");

    internal static void LogError(Exception ex)
    {
        try
        {
            var path = LogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch
        {
            // 로그 기록 실패는 무시하고 종료 흐름을 유지한다.
        }
    }
}
