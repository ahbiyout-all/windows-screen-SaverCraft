namespace ScreenSaverCraft.App.Controls;

/// <summary>
/// 다중 모니터 세션에서 배경 음악이 모니터 수만큼 겹쳐 재생되지 않도록
/// 한 번만 재생할 창(소유자)을 고른다. 주 모니터를 우선하고, 주 모니터에
/// 배경 음악이 없으면 목록 순서대로 배경 음악이 있는 첫 창을 고른다.
/// </summary>
public static class BackgroundMusicOwnerPolicy
{
    public static int SelectOwner(IReadOnlyList<(bool IsPrimary, bool HasBackgroundMusic)> candidates)
    {
        for (var i = 0; i < candidates.Count; i++)
            if (candidates[i].IsPrimary && candidates[i].HasBackgroundMusic)
                return i;
        for (var i = 0; i < candidates.Count; i++)
            if (candidates[i].HasBackgroundMusic)
                return i;
        return -1;
    }
}
