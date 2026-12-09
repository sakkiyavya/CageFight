// Editor-only preview of the existing book and stage catalog. Never grants ownership.
public static class LocalContentPreview
{
#if UNITY_EDITOR
    private const string MenuPath = "工具/本地测试/图鉴与关卡全开（不存档）";
    private static bool enabledForPlay;
    private static string SwitchPath => System.IO.Path.GetFullPath(
        System.IO.Path.Combine(UnityEngine.Application.dataPath, "../UserSettings/CageFightPreviewUnlock.enabled"));

    public static bool Active => UnityEngine.Application.isPlaying && enabledForPlay;

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void OnEnterPlay()
    {
        enabledForPlay = System.IO.File.Exists(SwitchPath);
        if (enabledForPlay)
            UnityEngine.Debug.Log("[LocalContentPreview] 图鉴与关卡全开；本次运行不写玩家存档、不发通关奖励。");
    }

    [UnityEditor.MenuItem(MenuPath, false, 100)]
    private static void Toggle()
    {
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) return;
        var path = SwitchPath;
        if (System.IO.File.Exists(path))
            System.IO.File.Delete(path);
        else
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.WriteAllText(path, "");
        }
        UnityEditor.Menu.SetChecked(MenuPath, System.IO.File.Exists(path));
    }

    [UnityEditor.MenuItem(MenuPath, true)]
    private static bool ValidateToggle()
    {
        UnityEditor.Menu.SetChecked(MenuPath, System.IO.File.Exists(SwitchPath));
        return !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode;
    }
#else
    public static bool Active => false;
#endif
}
