using UnityEngine;

/// <summary>One non-stacking curse for a victim. A native hit supplies attribution; only Died confirms the kill.</summary>
[DisallowMultipleComponent]
public sealed class RuneSummonerCurse : BuffBase
{
    private CharacterHealth health;
    private GameObjectProperty victim;
    private GameObject srstiPrefab;
    private GameObject pendingPrefab;
    private GameObject coffinPrefab;
    private GameObject pendingCoffinPrefab;
    private float pendingDuration;
    private int side;
    private bool marked;
    private float expiresAt;
    private float duration = 10f;
    private int damageFrame = -1;
    private int lethalFrame = -1;
    private bool lethalByMarkAlliance;
    private SpriteRenderer visual;
    private static Sprite rune;
    private SpriteRenderer body;
    private int victimLife;

    internal static RuneSummonerCurse FindMark(GameObjectProperty target)
    {
        if (!target || target.currentDebuff == null) return null;
        foreach (var debuff in target.currentDebuff)
            if (debuff is RuneSummonerCurse mark && mark.marked && mark.victimLife == target.SpawnVersion) return mark;
        return null;
    }

    public override float buffSustainTime => duration;
    public override bool isDeBuff => true;

    internal bool HasActiveMark =>
        marked && isActiveAndEnabled && victim && !victim.isDead &&
        health && health.isActiveAndEnabled && victim.SpawnVersion == victimLife && health.HP > 0 && !health.IsReforming && Time.time < expiresAt &&
        !TeamRules.IsSameAlliance(side, victim.side);

    internal bool IsMarkedFor(int alliance) => HasActiveMark && TeamRules.IsSameAlliance(side, alliance);

    private void Awake()
    {
        visual = GetComponent<SpriteRenderer>();
        if (!rune) rune = CreateRune();
        if (visual)
        {
            visual.sprite = rune;
            visual.enabled = false;
        }
    }

    internal bool TryApply(CharacterHealth receiver, Damage hit, GameObject prefab, GameObject effect, float seconds)
    {
        if (!receiver || !receiver.TryGetComponent(out GameObjectProperty property)) return false;
        if (!marked)
        {
            health = receiver;
            victim = property;
            victimLife = property.SpawnVersion;
            body = receiver.GetComponentInChildren<SpriteRenderer>();
        }
        pendingPrefab = prefab;
        pendingCoffinPrefab = effect;
        pendingDuration = Mathf.Max(.1f, seconds);
        try { return receiver.ApplyBuff(this, hit); }
        finally { pendingPrefab = null; pendingCoffinPrefab = null; }
    }

    protected override bool ApplyBuffInternal(GameObjectProperty prop) => false;

    public override bool ApplyBuff(GameObjectProperty prop, Damage damage)
    {
        if (prop != victim || !health || !pendingPrefab || prop.isDead || health.HP <= 0 ||
            TeamRules.IsSameAlliance(damage.side, prop.side) || prop.TryGetComponent<BuildingBase>(out _))
            return false;

        // Do not detach/re-attach for refreshes; this buff remains independently cleanseable.
        if (!marked)
        {
            prop.OnHitted += OnHitted;
            health.RegisterDeathReviver(ObserveLethalDamage);
            health.Died += OnDied;
        }
        marked = true;
        side = damage.side;
        srstiPrefab = pendingPrefab;
        coffinPrefab = pendingCoffinPrefab;
        duration = pendingDuration;
        expiresAt = Time.time + duration;
        UpdateVisual();

        return true;
    }

    public override bool CancelBuff(GameObjectProperty prop)
    {
        if (prop != victim || !marked) return false;
        ReleaseMark();
        return true;
    }

    private void OnHitted(Damage damage)
    {
        // DamageInfo is reported before deduction, including misses. Reset stale candidates from revivals.
        lethalFrame = -1;
        lethalByMarkAlliance = false;
        damageFrame = !damage.missed && damage.finalDamage > 0 && damage.finalDamage >= health.HP
            ? Time.frameCount : -1;
    }

    private bool ObserveLethalDamage(Damage damage)
    {
        // This observer never revives or changes damage. Died won't fire for a native revival.
        lethalFrame = damageFrame == Time.frameCount ? Time.frameCount : -1;
        lethalByMarkAlliance = damage.source && victim && damage.source != victim.gameObject &&
            TeamRules.IsSameAlliance(damage.side, side);
        return false;
    }

    private void OnDied(GameObject _)
    {
        bool spawn = marked && lethalFrame == Time.frameCount && lethalByMarkAlliance &&
            Time.time < expiresAt && victim && !TeamRules.IsSameAlliance(side, victim.side);
        GameObject prefab = srstiPrefab;
        GameObject effect = coffinPrefab;
        int ownerSide = side;
        Vector3 location = victim.transform.position;
        ReleaseMark();

        if (!spawn || !prefab || !GameObjectPool.Instance) return;
        if (effect)
        {
            var entrance = GameObjectPool.Instance.Get(effect);
            if (entrance && entrance.TryGetComponent(out SrstiCoffinEntrance motion))
            {
                motion.Begin(prefab, ownerSide, location);
                return;
            }
            if (entrance) GameObjectPool.Instance.Release(entrance);
        }
        SrstiCoffinEntrance.SpawnTroop(prefab, ownerSide, location);
    }

    private void LateUpdate()
    {
        // Follow the current actor life; a pooled mark never follows a reused unit.
        if (!marked) return;
        if (!victim || !victim.isActiveAndEnabled || victim.SpawnVersion != victimLife || victim.isDead || !health || health.IsReforming ||
            Time.time >= expiresAt || TeamRules.IsSameAlliance(side, victim.side))
        {
            ReleaseMark();
            return;
        }
        if (lethalFrame != Time.frameCount) lethalByMarkAlliance = false;
        UpdateVisual();
    }

    private void OnDisable() => ClearMark();

    private void ReleaseMark()
    {
        ClearMark();
        if (gameObject.activeSelf && GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
    }

    private void ClearMark()
    {
        if (marked)
        {
            marked = false;
            if (victim) victim.OnHitted -= OnHitted;
            if (health)
            {
                health.UnregisterDeathReviver(ObserveLethalDamage);
                health.Died -= OnDied;
                health.RemoveBuff(this);
            }
        }
        if (visual) visual.enabled = false;
        srstiPrefab = null;
        coffinPrefab = null;
        damageFrame = lethalFrame = -1;
        lethalByMarkAlliance = false;
        health = null;
        victim = null;
        body = null;
    }

    private void UpdateVisual()
    {
        if (!visual || !victim) return;
        if (body)
        {
            visual.sortingLayerID = body.sortingLayerID;
            visual.sortingOrder = Mathf.Min(body.sortingOrder + 20, short.MaxValue);
            transform.position = new Vector3(body.bounds.center.x, body.bounds.max.y + .43f, victim.transform.position.z);
        }
        else transform.position = victim.transform.position + Vector3.up * 1.25f;
        transform.localScale = new Vector3(.76f, .76f, 1f);
        visual.enabled = true;
    }

    private static Sprite CreateRune()
    {
        const int size = 96;
        var pixels = new Color32[size * size];
        float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            return (p - a - ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)).magnitude;
        }
        var top = new Vector2(0f, .67f);
        var left = new Vector2(-.48f, 0f);
        var bottom = new Vector2(0f, -.67f);
        var right = new Vector2(.48f, 0f);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var p = new Vector2((x + .5f) * 2f / size - 1f, (y + .5f) * 2f / size - 1f);
            float radius = p.magnitude;
            float ring = Mathf.Abs(radius - .82f);
            float shape = Mathf.Min(Mathf.Min(Segment(p, top, left), Segment(p, left, bottom)),
                Mathf.Min(Segment(p, bottom, right), Segment(p, right, top)));
            float fork = Mathf.Min(Segment(p, new Vector2(0f, -.42f), new Vector2(0f, .39f)),
                Mathf.Min(Segment(p, new Vector2(-.2f, .19f), Vector2.zero),
                    Segment(p, new Vector2(.2f, .19f), Vector2.zero)));
            float sigil = Mathf.Min(shape, fork);
            float dot = Mathf.Min((p - new Vector2(-.65f, 0f)).magnitude, (p - new Vector2(.65f, 0f)).magnitude);
            float stroke = Mathf.Min(Mathf.Min(ring, sigil), Mathf.Max(0f, dot - .025f));
            float shine = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.016f, .049f, stroke));
            // Dark halo separates the bright glyph from light artwork.
            float glow = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.035f, .135f, stroke));
            Color color = Color.Lerp(new Color(.31f, .04f, .60f), new Color(.97f, .73f, 1f), shine);
            color.a = Mathf.Max(shine, glow * .68f);
            pixels[y * size + x] = color;
        }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "Srsti Curse Rune Texture";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
    }
}
