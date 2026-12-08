using ScreenSaverCraft.App.Ai;
using ScreenSaverCraft.App.Themes;
using ScreenSaverCraft.App.Windows;
using ScreenSaverCraft.Core;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace ScreenSaverCraft.App;

public partial class App : Application
{
    private bool _runtime;
    private AiDirectoryMonitor? _aiDirectoryMonitor;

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
            try { ScreensaverInstaller.RemoveIfOwned(AppContext.BaseDirectory); }
            catch (Exception ex)
            {
                // 제거 흐름은 막지 않지만 실패 근거는 error.log에 남긴다.
                LogError(new InvalidOperationException("화면보호기 설정 정리 실패", ex));
            }
            Shutdown();
            return;
        }

        _runtime = first.Equals("/s", StringComparison.OrdinalIgnoreCase) ||
                   first.Equals("/p", StringComparison.OrdinalIgnoreCase);

        // 저장된 앱 테마를 창이 열리기 전에 적용한다. 실패해도 기본 다크 테마로 시작한다.
        try { AppThemeCatalog.Apply(AppThemeStore.LoadId()); }
        catch (Exception ex)
        {
            LogError(ex);
            try { AppThemeCatalog.Apply(AppThemeCatalog.DarkId); } catch { /* 무시 */ }
        }

        // /s는 부모 창 핸들을 받지 않는다. 두 번째 인자가 숫자여도 전체화면으로 실행해야 한다.
        if (first.Equals("/s", StringComparison.OrdinalIgnoreCase))
        {
            new RuntimeWindow().Show();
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
            StartAiDirectoryMonitor();
            new EditorWindow().Show();
            return;
        }

        StartAiDirectoryMonitor();
        new EditorWindow().Show();
    }

    private void StartAiDirectoryMonitor()
    {
        try
        {
            var catalog = new AiProviderCatalog();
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
        _aiDirectoryMonitor?.Stop();
        AiDirectoryMonitor.Current = null;
        AiProviderCatalog.Current = null;
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogError(e.Exception);
        if (!_runtime)
        {
            MessageBox.Show($"오류가 발생했습니다.\n\n{e.Exception.Message}\n\n로그 파일: {LogPath}",
                "Windows Screen SaverCraft", MessageBoxButton.OK, MessageBoxImage.Error);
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
