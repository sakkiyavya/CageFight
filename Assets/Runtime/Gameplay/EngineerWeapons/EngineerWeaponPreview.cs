using UnityEngine;

/// <summary>首页与商店共用的武器外观，不引用战斗预制体、音频或特效图集。</summary>
public sealed class EngineerWeaponPreview : ScriptableObject
{
    [Tooltip("按 EngineerWeaponEquipment 中的存档编号排列，保留空位 12 和 13")]
    [SerializeField] Texture2D[] bodies;
    public Texture2D cannonBarrel, rivetBarrel, broomChimes, wrench, stormShell;
    [SerializeField] Texture2D openFan, closedFist;
    Texture2D workbench;

#if UNITY_EDITOR
    public const string EditorAssetPath = "Assets/RemoteResource/EngineerWeaponArt/EngineerWeaponPreview.asset";
#endif

    internal static EngineerWeaponPreview Current
    {
        get
        {
            var preview = RemoteStartup.Instance?.WeaponPreview;
#if UNITY_EDITOR
            // 直接在编辑器打开菜单场景时不会经过启动场景。
            if (!preview) preview = UnityEditor.AssetDatabase.LoadAssetAtPath<EngineerWeaponPreview>(EditorAssetPath);
#endif
            return preview;
        }
    }

    internal bool IsComplete()
    {
        if (!cannonBarrel || !rivetBarrel || !broomChimes || !wrench || !stormShell || !openFan || !closedFist)
            return false;
        foreach (int index in EngineerWeaponEquipment.SelectableIndices)
            if (!BodyTexture(index)) return false;
        return true;
    }

    internal Texture2D BodyTexture(int index) =>
        bodies != null && (uint)index < bodies.Length ? bodies[index] : null;

    public Texture2D PreviewTexture(int index)
    {
        if (index == EngineerWeaponEquipment.ShardFanIndex) return openFan;
        if (index == EngineerWeaponEquipment.PneumaticFistIndex) return closedFist;
        if (index != EngineerWeaponEquipment.SteamRotaryCannonIndex) return BodyTexture(index);
        if (!workbench)
            workbench = Resources.Load<Texture2D>("FairyGUI/EngineerWeapons/SteamRotaryCannonWorkbench");
        return workbench ? workbench : BodyTexture(index);
    }
}
