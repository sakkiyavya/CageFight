using UnityEngine;

/// <summary>
/// Creates engineer spell instances through the shared object pool and initializes
/// the spell executor placed on the prefab root.
/// </summary>
public static class EngineerSpellCaster
{
    internal static Vector3 ArcPoint(Vector3 origin, Vector3 target, float height, float t) =>
        Vector3.Lerp(origin, target, t) + Vector3.up * (4f * height * t * (1f - t));

    /// <summary>
    /// 直接伤害型法术使用玩家总等级的属性倍率，
    /// 总等级 = 兵营/黑暗兵营/哨塔三级中的最低值。无全局信息时原值返回。
    /// </summary>
    public static int ScaleDirectSpellDamage(int baseDamage) => ScaleDirectSpellDamage(1, baseDamage);

    public static int ScaleDirectSpellDamage(int side, int baseDamage)
    {
        if (TeamRules.IsEnemySide(side))
        {
            int level = TeamCommander.GetForSide(side)?.EngineerSpellLevel ?? 1;
            return LevelScale.ScaleStat(baseDamage, LevelScale.Pow(level));
        }
        UserGlobalInfo info = UserGlobalInfo.Instance;
        return info != null
            ? info.ScaleDamageByTotalLevel(baseDamage)
            : Mathf.Max(1, baseDamage);
    }

    /// <summary>
    /// Casts a spell toward the engineer's current facing direction.
    /// </summary>
    public static bool Cast(SpellDefinition definition, EngineerController caster)
    {
        if (!definition || !caster) return false;
        Vector3 start = definition.AimFromGround ? caster.transform.position : caster.SpellPosition;
        Vector3 target = start +
            (Vector3)caster.FacingDirection * definition.CastRangeFor(caster);
        return Cast(definition, caster, target);
    }

    /// <summary>
    /// Casts a spell at the supplied world-space target.
    /// </summary>
    public static bool Cast(SpellDefinition definition, EngineerController caster, Vector3 target) =>
        Cast(definition, caster, target, null);

    internal static bool Cast(
        SpellDefinition definition,
        EngineerController caster,
        Vector3 target,
        HeldEngineerSpell held)
    {
        if (!definition || !caster || !caster.isActiveAndEnabled || caster.IsStunned ||
            string.IsNullOrWhiteSpace(definition.CastPrefabKey)) return false;
        var resources = ResourceManager.Instance;
        if (!resources || !GameObjectPool.Instance) return false;
        var prefab = resources.GetGameObject(definition.CastPrefabKey);
        if (!prefab) return false;
        if (!caster.TryGetComponent<SpellWarningCasting>(out var warnings))
            warnings = caster.gameObject.AddComponent<SpellWarningCasting>();
        return warnings.TryCast(caster, definition, prefab, target, held);
    }

    // Only synchronous executor initialization can consume a previously resolved world-space landing.
    static EngineerController lockedCaster;
    internal static bool UsesLockedAim(EngineerController caster) => caster && lockedCaster == caster;

    internal static GameObject PlayCastAnimation(GameObject animationPrefab, GameObject spellPrefab,
        EngineerController caster, SpellDefinition definition, Vector3 target, Quaternion rotation)
    {
        GameObject animation = GameObjectPool.Instance.Get(animationPrefab);
        if (!animation) return null;
        animation.transform.SetPositionAndRotation(target, rotation);
        SpriteRenderer castRenderer = animation.GetComponent<SpriteRenderer>();
        SpriteRenderer casterRenderer = caster.GetComponentInChildren<SpriteRenderer>();
        if (castRenderer && casterRenderer)
        {
            castRenderer.sortingLayerID = casterRenderer.sortingLayerID;
            castRenderer.sortingOrder = casterRenderer.sortingOrder + 1;
        }
        Animator animator = animation.GetComponent<Animator>();
        if (animator)
        {
            animator.Rebind();
            animator.Play(0, 0, 0f);
        }

        if (castRenderer && spellPrefab.TryGetComponent<ISpellCastWindup>(out var windup))
            windup.PlayWindup(castRenderer, definition.DirectCastTime);
        else if (castRenderer && spellPrefab.TryGetComponent<ISpellCastGlyphArt>(out var artwork))
        {
            if (!animation.TryGetComponent<SpellCastGlyph>(out var glyph))
                glyph = animation.AddComponent<SpellCastGlyph>();
            glyph.Begin(artwork, castRenderer, definition.DirectCastTime);
        }
        return animation;
    }

    internal static GameObject SpawnLocked(GameObject prefab, EngineerController caster,
        SpellDefinition definition, Vector3 target, Vector3 position, Quaternion rotation,
        GameObjectProperty unit, int spawnVersion, SpellRangeGeometry area)
    {
        var pool = GameObjectPool.Instance;
        if (!pool || !prefab) return null;
        var instance = pool.Get(prefab);
        if (!instance) return null;
        GlobalRuleManager.TrackSpellForMedal(instance, caster);
        instance.transform.SetPositionAndRotation(position, rotation);
        var previous = lockedCaster;
        lockedCaster = caster;
        try
        {
            if (instance.TryGetComponent<ILockedAreaSpell>(out var field))
            {
                field.Initialize(caster, area);
                return instance;
            }
            if (instance.TryGetComponent<ISpellUnitTarget>(out var selected))
            {
                if (selected.BeginOnUnit(caster, unit, spawnVersion)) return instance;
            }
            else if (instance.TryGetComponent<IEngineerDirectSpellInstance>(out var direct))
            {
                direct.Initialize(caster, definition, target);
                return instance;
            }
            else if (instance.TryGetComponent<IEngineerTargetedSpellInstance>(out var targeted))
            {
                if (targeted.TryInitialize(caster, definition, target)) return instance;
            }
            else if (instance.TryGetComponent<IEngineerAimedSpellInstance>(out var aimed))
            {
                aimed.Initialize(caster, definition, target);
                return instance;
            }
            else if (instance.TryGetComponent<IEngineerSpellInstance>(out var spell))
            {
                spell.Initialize(caster, definition);
                return instance;
            }
            else Debug.LogError("[EngineerSpellCaster] 法术预制体根节点缺少施法执行器。", prefab);
            pool.Release(instance);
            return null;
        }
        finally
        {
            lockedCaster = previous;
        }
    }
}

/// <summary>
/// Implement on a spell prefab root when the spell does not need a target point.
/// </summary>
public interface IEngineerSpellInstance
{
    void Initialize(EngineerController caster, SpellDefinition definition);
}

/// <summary>
/// Implement on a spell prefab root when the spell needs a target point.
/// </summary>
public interface IEngineerAimedSpellInstance
{
    void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target);
}

/// <summary>For spells that require a valid unit at the aimed point before committing the cast.</summary>
public interface IEngineerTargetedSpellInstance
{
    bool TryInitialize(EngineerController caster, SpellDefinition definition, Vector3 target);
}

/// <summary>Implement on a direct-spawn spell prefab root.</summary>
public interface IEngineerDirectSpellInstance
{
    void Initialize(EngineerController caster, SpellDefinition definition, Vector3 target);
}

// A field receives the exact drag footprint recorded at release, including its orientation.
public interface ILockedAreaSpell : IEngineerDirectSpellInstance
{
    void Initialize(EngineerController caster, SpellRangeGeometry area);
}
