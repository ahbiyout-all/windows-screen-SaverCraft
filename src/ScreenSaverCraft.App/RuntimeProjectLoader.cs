using ScreenSaverCraft.Core;
using System.IO;

namespace ScreenSaverCraft.App;

internal static class RuntimeProjectLoader
{
    public static string ActiveProjectPath => Path.Combine(ProjectStore.AppDataRoot, "active.ssproj");

    public static ScreenSaverProject Load()
    {
        ProjectStore.EnsureLegacyDataMigrated();

        var packed = ScrPacker.ReadEmbeddedPackage();
        if (packed is not null)
        {
            try { return ProjectStore.LoadFromPackage(packed); }
            catch (Exception ex)
            {
                // 기본 프리셋으로 조용히 대체하지 않고 이유를 남겨 문제를 추적할 수 있게 한다.
                App.LogError(new InvalidDataException("임베드된 화면보호기 설정을 읽을 수 없습니다.", ex));
            }
        }

        var activePath = ActiveProjectPath;
        if (!File.Exists(activePath))
        {
            var legacyActive = Path.Combine(ProjectStore.LegacyAppDataRoot, "active.ssproj");
            if (File.Exists(legacyActive)) activePath = legacyActive;
        }
        if (File.Exists(activePath))
        {
            try { return ProjectStore.Load(activePath); }
            catch (Exception ex)
            {
                App.LogError(new InvalidDataException("활성 프로젝트를 읽을 수 없습니다.", ex));
            }
        }

        return ScreenSaverProject.CreateDefault();
    }
}
