using UnityEngine;
using UnityEngine.Serialization;

public enum SpellReleaseMode
{
    Custom,
    FromEngineer
}

public enum SpellDeliveryType
{
    Projectile,
    DirectSpawn
}

[CreateAssetMenu(fileName = "NewSpell", menuName = "Player Loadout/Spell")]
public sealed class SpellDefinition : ScriptableObject
{
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [ResourceKey(typeof(Sprite))]
    [SerializeField] private string iconKey;
    [SerializeField, Min(0f)] private float cooldown = 5f;
    [SerializeField, Min(1)] private int maxCharges = 1;
    [Header("说明")]
    [SerializeField, TextArea(3, 10)]
    [Tooltip("商店法术页右侧花纹框里的详细文本。留空时只显示冷却/消耗等数值行；可视化编辑工具后续写入这里。")]
    private string description;
    [Header("消耗")]
    [SerializeField, Min(0), Tooltip("每次施放消耗的金币；0 = 免费。按钮右下角角标实时显示该值")]
    private int goldCost;
    [ResourceKey(typeof(GameObject))]
    [SerializeField] private string castPrefabKey;
    [Header("投递")]
    [SerializeField] private SpellDeliveryType deliveryType;
    [SerializeField, Min(.01f)] private float directCastTime = .68f;
    [SerializeField] private SpellReleaseMode releaseMode;
    [SerializeField] private Vector3 spawnOffset;
    [SerializeField] private bool faceEngineerDirection = true;
    [Header("拖拽瞄准")]
    [SerializeField] private bool dragAim;
    [SerializeField] private bool aimFromGround;
    [SerializeField, Min(.1f)] private float maxDistance = 8f;
    [SerializeField, Min(0f)] private float arcHeight = 2f;
    [SerializeField, Min(.05f)] private float flightTime = .6f;
    [Header("警示圈")]
    [SerializeField] private bool showWarningCircle;
    [ResourceKey(typeof(Sprite))]
    [SerializeField] private string warningCircleKey;
    [SerializeField, Min(.01f)] private float warningCircleScale = 1f;

#if UNITY_EDITOR
    [FormerlySerializedAs("icon")]
    [SerializeField] private Sprite editorIcon;
    [FormerlySerializedAs("castPrefab")]
    [SerializeField] private GameObject editorCastPrefab;
    [SerializeField] private Sprite editorWarningCircle;
#endif

    public string Id => id;
    public string DisplayName => displayName;
    public string IconKey => iconKey;
    public string Description => description;
    public float Cooldown => cooldown;
    public float BattleCooldown => cooldown * GlobalRuleManager.SpellCooldownMultiplier;
    public int MaxCharges => Mathf.Max(1, maxCharges);
    public int GoldCost => Mathf.Max(0, goldCost);
    public string CastPrefabKey => castPrefabKey;
    public SpellDeliveryType DeliveryType => deliveryType;
    public float DirectCastTime => directCastTime;
    public SpellReleaseMode ReleaseMode => releaseMode;
    public Vector3 SpawnOffset => spawnOffset;
    public bool FaceEngineerDirection => faceEngineerDirection;
    public bool DragAim => dragAim;
    public bool AimFromGround => aimFromGround;
    public Vector3 AimOrigin(EngineerController engineer) =>
        aimFromGround ? engineer.transform.position : engineer.SpellPosition;
    public float MaxDistance => maxDistance;
    public float CastRangeFor(EngineerController caster) => maxDistance * caster.castRangeMultiplier;
    public float ArcHeight => arcHeight;
    public float FlightTime => flightTime;
    public bool ShowWarningCircle => showWarningCircle;
    public string WarningCircleKey => warningCircleKey;
    public float WarningCircleScale => warningCircleScale;

#if UNITY_EDITOR
    public Sprite EditorIcon => editorIcon;
    public GameObject EditorCastPrefab => editorCastPrefab;
    public Sprite EditorWarningCircle => editorWarningCircle;

    /// <summary>供注册表构建器把旧 Inspector 引用迁移为资源键。</summary>
    public void MigrateEditorReferences() => OnValidate();

    private void OnValidate()
    {
        id = id?.Trim();
        displayName = displayName?.Trim();
        if (string.IsNullOrWhiteSpace(iconKey) && editorIcon) iconKey = editorIcon.name;
        if (string.IsNullOrWhiteSpace(castPrefabKey) && editorCastPrefab)
            castPrefabKey = editorCastPrefab.name;
        if (string.IsNullOrWhiteSpace(warningCircleKey) && editorWarningCircle)
            warningCircleKey = editorWarningCircle.name;
    }
#endif
}

/// <summary>Battle-local, sequential recharge shared by both spell casters.</summary>
internal struct SpellChargeState
{
    SpellDefinition equipped;
    int charges;
    float rechargeAt;

    void Refresh(SpellDefinition spell, float now)
    {
        if (equipped != spell)
        {
            equipped = spell;
            charges = spell.MaxCharges;
            rechargeAt = 0f;
        }

        float cooldown = spell.BattleCooldown;
        if (cooldown <= 0f)
        {
            charges = spell.MaxCharges;
            rechargeAt = 0f;
            return;
        }
        while (charges < spell.MaxCharges && rechargeAt <= now)
        {
            charges++;
            rechargeAt = charges == spell.MaxCharges ? 0f : rechargeAt + cooldown;
        }
    }

    internal int Count(SpellDefinition spell, float now)
    {
        Refresh(spell, now);
        return charges;
    }

    internal float RemainingCooldown(SpellDefinition spell, float now)
    {
        Refresh(spell, now);
        return charges > 0 ? 0f : Mathf.Max(0f, rechargeAt - now);
    }

    internal void Spend(SpellDefinition spell, float now)
    {
        Refresh(spell, now);
        float cooldown = spell.BattleCooldown;
        if (charges <= 0 || cooldown <= 0f) return;
        if (charges == spell.MaxCharges) rechargeAt = now + cooldown;
        charges--;
    }
}
