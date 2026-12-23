using System;
using System.Globalization;
using System.IO;
using System.Resources;
using System.Windows.Markup;
using System.Windows;
using ScreenSaverCraft.Core;

namespace ScreenSaverCraft.App.Resources
{
    /// <summary>
    /// XAML에서 다국어 리소스를 바인딩하는 마크업 확장입니다.
    /// 사용 예: {loc:Resources AppTitle}
    /// </summary>
    [MarkupExtensionReturnType(typeof(string))]
    public class LocExtension : MarkupExtension
    {
        private static readonly ResourceManager _resourceManager = new ResourceManager(
            "ScreenSaverCraft.App.Properties.Resources",
            typeof(LocExtension).Assembly);

        public string Key { get; set; } = string.Empty;

        public LocExtension() { }

        public LocExtension(string key)
        {
            Key = key;
        }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            if (Key == null) return string.Empty;

            try
            {
                var value = _resourceManager.GetString(Key);
                return value ?? Key;
            }
            catch
            {
                return Key;
            }
        }
    }

    /// <summary>
    /// 현재 UI 문화권을 관리하고 언어 전환을 지원합니다.
    /// </summary>
    public static class LocalizationManager
    {
        private static readonly ResourceManager _resourceManager = new ResourceManager(
            "ScreenSaverCraft.App.Properties.Resources",
            typeof(LocalizationManager).Assembly);

        public static event EventHandler? CultureChanged;

        public static CultureInfo CurrentCulture
        {
            get => CultureInfo.CurrentUICulture;
            set
            {
                CultureInfo.CurrentUICulture = value;
                CultureInfo.CurrentCulture = value;
                CultureChanged?.Invoke(value, EventArgs.Empty);
            }
        }

        public static string GetString(string key)
        {
            try
            {
                return _resourceManager.GetString(key) ?? key;
            }
            catch
            {
                return key;
            }
        }

        public static bool IsKorean => CultureInfo.CurrentUICulture.Name.StartsWith("ko", StringComparison.OrdinalIgnoreCase);
        public static bool IsEnglish => CultureInfo.CurrentUICulture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase);

        public static void SetKorean() => CurrentCulture = new CultureInfo("ko-KR");
        public static void SetEnglish() => CurrentCulture = new CultureInfo("en-US");
    }

    /// <summary>
    /// 앱 언어 설정을 영구 저장소에 읽고 쓴다.
    /// </summary>
    internal static class AppLanguageStore
    {
        private const string FileName = "app-lang.txt";

        public static string? LoadId()
        {
            try
            {
                var path = Path.Combine(ProjectStore.AppDataRoot, FileName);
                if (!File.Exists(path)) return null;
                var id = File.ReadAllText(path).Trim();
                return string.IsNullOrWhiteSpace(id) ? null : id;
            }
            catch { return null; }
        }

        public static void SaveId(string? cultureName)
        {
            try
            {
                var path = Path.Combine(ProjectStore.AppDataRoot, FileName);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, cultureName ?? "ko-KR");
            }
            catch { /* 저장 실패는 무시한다. */ }
        }
    }
}
