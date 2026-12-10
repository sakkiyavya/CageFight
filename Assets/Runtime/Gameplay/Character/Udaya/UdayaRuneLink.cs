using System.Collections.Generic;
using UnityEngine;

/// <summary>Udaya's native attack event adds one of three independent eight-second rune tethers. Only resolved damage feeds its orb.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(GameObjectProperty), typeof(CharacterHealth))]
public sealed class UdayaRuneLink : MonoBehaviour
{
    private const float LinkSeconds = 8f;
    private const float TickSeconds = .6f;
    private const int LinkLimit = 3;
    private const int Samples = 21;
    // Claims begin at target designation and remain through the active link, even if a mark is cleansed.
    private static readonly Dictionary<CharacterHealth, UdayaRuneLink> Claims = new Dictionary<CharacterHealth, UdayaRuneLink>();

    [SerializeField] private GameObject uthanaPrefab;
    [SerializeField] private RuneSummonerProjectile uthanaCurseSource;
    [SerializeField] private GameObject stoneCoffinPrefab;
    [SerializeField] private GameObject hitOutlinePrefab;
    [SerializeField] private Transform orbAnchor;
    [SerializeField] private SpriteRenderer orb;
    [SerializeField] private LineRenderer filament;
    [SerializeField] private LineRenderer halo;
    [SerializeField] private SpriteRenderer[] travellingRunes;
    [SerializeField, Min(1)] private int baseTickFallback = 30;
    private GameObjectProperty owner;
    private UdayaRuneTarget selector;
    private CharacterHealth designatedReceiver;
    private GameObjectProperty designatedTarget;
    private bool castCommitted;
    private readonly Tether[] links = new Tether[LinkLimit];
    private readonly Vector3[] threadPoints = new Vector3[Samples], haloPoints = new Vector3[Samples];
    private Vector3 orbOrigin, sinkFrom, landing;
    private float recoverUntil, sinkUntil;
    private long storedDamage;
    private int side, threshold, troopLevel;
    private UdayaStoneCoffin.Levels levels;

    private sealed class Tether
    {
        internal LineRenderer Filament, Halo;
        internal SpriteRenderer[] Glyphs;
        internal CharacterHealth Victim;
        internal GameObjectProperty Property;
        internal Collider2D Bounds;
        internal int Spawn;
        internal Vector3 Tip, FadeFrom;
        internal float Formed, Expires, NextTick, FadeUntil;
    }

    private void Awake()
    {
        owner = GetComponent<GameObjectProperty>();
        selector = GetComponent<UdayaRuneTarget>();
        if (hitOutlinePrefab && GameObjectPool.Instance)
            GameObjectPool.Instance.WarmIdle(hitOutlinePrefab, 8);
        if (uthanaCurseSource) uthanaCurseSource.WarmCursePool();

        // The authored visuals are the first slot; copy their renderers once per pooled caster.
        for (int i = 0; i < LinkLimit; i++)
        {
            var link = links[i] = new Tether
            {
                Filament = i == 0 ? filament : CopyVisual(filament),
                Halo = i == 0 ? halo : CopyVisual(halo),
                Glyphs = i == 0 || travellingRunes == null ? travellingRunes : new SpriteRenderer[travellingRunes.Length]
            };
            if (i > 0 && link.Glyphs != null)
                for (int g = 0; g < link.Glyphs.Length; g++) link.Glyphs[g] = CopyVisual(travellingRunes[g]);
            SetRibbonWidth(link.Filament, .19f);
            SetRibbonWidth(link.Halo, .31f);
        }
        ResetRunes();
    }

    private static T CopyVisual<T>(T source) where T : Renderer =>
        source ? Instantiate(source, source.transform.parent, false) : null;

    private void OnDisable()
    {
        foreach (var link in links) if (link != null) ClearLink(link, false);
        ClearDesignation();
        if (orb) orb.enabled = false;
        if (!gameObject.activeInHierarchy || (owner && owner.isDead))
        {
            storedDamage = 0;
            sinkUntil = recoverUntil = 0f;
            castCommitted = false;
        }
    }

    private void ResetRunes()
    {
        foreach (var link in links) if (link != null) ClearLink(link, false);
        ClearDesignation();
        storedDamage = 0;
        sinkUntil = recoverUntil = 0f;
        castCommitted = false;
        if (orb) orb.enabled = false;
        enabled = false;
    }

    internal int ActiveLinkCount
    {
        get
        {
            int count = 0;
            foreach (var link in links) if (link != null && link.Victim) count++;
            return count;
        }
    }

    internal bool AtCapacity => ActiveLinkCount >= LinkLimit;
    internal bool MayWindUp => !AtCapacity && Time.time >= recoverUntil;
    internal void PrepareNextCast() => castCommitted = false;

    private bool HasLink(CharacterHealth receiver)
    {
        foreach (var link in links) if (link != null && link.Victim == receiver) return true;
        return false;
    }

    internal int RetreatDirection()
    {
        float nearest = float.MaxValue, offset = 0f;
        foreach (var link in links)
        {
            if (link == null || !link.Victim) continue;
            Vector2 gap = link.Victim.transform.position - transform.position;
            if (gap.sqrMagnitude >= nearest) continue;
            nearest = gap.sqrMagnitude;
            offset = gap.x;
        }
        return Mathf.Abs(offset) > .01f ? (offset > 0f ? -1 : 1) : (owner.isFacingLeft ? 1 : -1);
    }

    internal static bool InAttackRange(GameObjectProperty source, RectInt own, RectInt enemy)
    {
        bool faceLeft = enemy.xMin == own.xMin ? source.isFacingLeft : enemy.xMin < own.xMin;
        return CharacterBase.AttackCells(own.min, source.occupySpace, source.atkRange, faceLeft).Overlaps(enemy);
    }

    public void EndRuneCast()
    {
        if (!owner) return;
        ClearDesignation();
        owner.isAttack = false;
        owner.target = null;
        if (selector) selector.InvalidateSelection();
        recoverUntil = Time.time + .16f;
    }

    internal bool TryGetEligibleReceiver(GameObjectProperty other, out CharacterHealth receiver)
    {
        receiver = null;
        if (!owner || !other || !other.isActiveAndEnabled || other.isDead || other.isUntargetable ||
            TeamRules.IsSameAlliance(owner.side, other.side) ||
            (other.objectType & GameObjectType.Building) != 0 ||
            !other.TryGetComponent(out CharacterHealth health))
            return false;
        receiver = health.EffectReceiver ? health.EffectReceiver : health;

        if (!receiver.isActiveAndEnabled || receiver.IsDead() || receiver.IsReforming || receiver.HP <= 0 ||
            HasLink(receiver) ||
            (receiver.TryGetComponent(out GameObjectProperty receiverProperty) && RuneSummonerCurse.FindMark(receiverProperty) is RuneSummonerCurse curse && curse.HasActiveMark))
            return false;

        return !Claims.TryGetValue(receiver, out var claim) || !claim ||
            claim == this || !claim.HoldsClaim(receiver);
    }

    private bool HoldsClaim(CharacterHealth receiver) =>
        owner && owner.isActiveAndEnabled && !owner.isDead &&
        (HasLink(receiver) || (designatedReceiver == receiver && designatedTarget &&
         designatedTarget.isActiveAndEnabled && owner.target == designatedTarget.gameObject));

    internal void ClearDesignation()
    {
        if (!ReferenceEquals(designatedReceiver, null) && Claims.TryGetValue(designatedReceiver, out var claim) && claim == this)
            Claims.Remove(designatedReceiver);
        designatedReceiver = null;
        designatedTarget = null;
    }

    internal bool TryDesignate(GameObjectProperty other)
    {
        if (!TryGetEligibleReceiver(other, out var receiver) ||
            !InAttackRange(owner, CharacterBase.OccupiedCells(owner), CharacterBase.OccupiedCells(other)))
            return false;
        ClearDesignation();
        designatedReceiver = receiver;
        designatedTarget = other;
        owner.target = other.gameObject;
        Claims[receiver] = this;
        return true;
    }

    private bool TryMarkDesignated()
    {
        var mark = Damage.DefaultDamage;
        mark.side = owner.side;
        mark.source = gameObject;
        mark.target = designatedReceiver.gameObject;
        return uthanaCurseSource.TryApplyCurse(designatedReceiver, mark);
    }

    // Called from the same Animator slot that other troops use to launch their attacks.
    public void CastRuneLink()
    {
        if (!owner || owner.isDead || !owner.isAttack || castCommitted || !MayWindUp || !uthanaPrefab || !uthanaCurseSource || !stoneCoffinPrefab ||
            !uthanaPrefab.TryGetComponent(out GameObjectProperty summonStats))
            return;

        var other = designatedTarget;
        // The cast event is authoritative: validate again and find a fresh, in-range candidate if needed.
        bool valid = other && TryDesignate(other);
        if (!valid || !TryMarkDesignated())
        {
            var rejected = valid ? other : null;
            ClearDesignation();
            other = selector ? selector.FindTarget(owner, rejected) : null;
            if (!other || !TryDesignate(other) || !TryMarkDesignated())
            {
                ClearDesignation();
                EndRuneCast();
                return;
            }
        }

        float offset = other.transform.position.x - transform.position.x;
        if (Mathf.Abs(offset) >= .01f && owner.isFacingLeft != (offset < 0f))
        {
            owner.isFacingLeft = offset < 0f;
            owner.ApplyFacingToScale();
        }
        var active = FindFreeLink();
        if (active == null) { EndRuneCast(); return; }
        active.Victim = designatedReceiver;
        designatedReceiver = null;
        designatedTarget = null;
        active.Property = active.Victim.GetComponent<GameObjectProperty>();
        active.Bounds = active.Victim.GetComponent<Collider2D>();
        active.Spawn = active.Property ? active.Property.SpawnVersion : 0;
        side = owner.side;
        troopLevel = Mathf.Max(1, owner.barracksLevel);
        levels = new UdayaStoneCoffin.Levels(owner);
        threshold = LevelScale.ScaleStat(summonStats.BaseMaxHp, LevelScale.Pow(troopLevel));
        active.FadeUntil = 0f;
        active.Formed = Time.time;
        active.Expires = active.Formed + LinkSeconds;
        active.NextTick = active.Formed + TickSeconds;
        active.Tip = active.Victim.transform.position;
        castCommitted = true;
        enabled = true;
        UdayaHitOutline.BeginLinked(active.Victim, hitOutlinePrefab);
        owner.OnAtt?.Invoke();
        UpdateArt();
    }

    private Tether FindFreeLink()
    {
        Tether fading = null;
        foreach (var link in links)
        {
            if (!ReferenceEquals(link.Victim, null)) continue;
            if (Time.time >= link.FadeUntil) return link;
            if (fading == null || fading.FadeUntil > link.FadeUntil) fading = link;
        }
        return fading;
    }

    private void LateUpdate()
    {
        if (!owner || owner.isDead || owner.side != side)
        {
            ResetRunes();
            return;
        }

        float now = Time.time;
        foreach (var link in links)
        {
            while (link.Victim && link.NextTick <= link.Expires && now >= link.NextTick)
            {
                if (!VictimIsLive(link)) break;
                DamageTick(link);
                link.NextTick += TickSeconds;
            }
            if (!ReferenceEquals(link.Victim, null) && (now >= link.Expires || !VictimIsLive(link)))
                ClearLink(link);
        }
        UpdateArt();
        if (sinkUntil <= 0f && threshold > 0 && storedDamage >= threshold)
        {
            storedDamage -= threshold;
            BeginSink();
        }
        if (sinkUntil > 0f)
        {
            float t = Mathf.Clamp01(1f - (sinkUntil - now) / .36f);
            if (now >= sinkUntil)
            {
                StartCoffin();
                sinkUntil = 0f;
            }
            else if (orb)
            {
                orb.enabled = true;
                orb.transform.position = Vector3.Lerp(sinkFrom, landing, t * t);
                orb.transform.localScale = Vector3.one * Mathf.Lerp(1f, .12f, t);
                orb.color = new Color(.96f, .68f, 1f, 1f - t * .88f);
            }
        }
        if (sinkUntil > 0f || storedDamage > 0) return;
        foreach (var link in links) if (link.Victim || now < link.FadeUntil) return;
        enabled = false;
    }

    private bool VictimIsLive(Tether link) => link.Victim && link.Victim.isActiveAndEnabled && !link.Victim.IsDead() &&
        !link.Victim.IsReforming && link.Property && link.Property.SpawnVersion == link.Spawn &&
        !link.Property.isUntargetable && !TeamRules.IsSameAlliance(side, link.Property.side);

    private void DamageTick(Tether link)
    {
        var victim = link.Victim;
        int before = victim.HP;
        int power = owner.magicAtk > 0 ? owner.magicAtk :
            LevelScale.ScaleStat(baseTickFallback, LevelScale.Pow(troopLevel));
        var hit = Damage.DefaultDamage;
        hit.side = side;
        hit.type = DamageType.magic;
        hit.source = gameObject;
        hit.target = victim.gameObject;
        hit.initialDamage = power;
        hit.collideDir = victim.transform.position.x < transform.position.x ? -1 : 1;
        hit.hasCustomHitVisual = true;
        var applied = victim.TakeDamage(hit);
        if (!applied.missed && applied.finalDamage > 0)
        {
            int dealt = System.Math.Min(applied.finalDamage, Mathf.Max(0, before - victim.HP));
            storedDamage += dealt;
            if (dealt > 0 && VictimIsLive(link)) UdayaHitOutline.Pulse(victim, hitOutlinePrefab);
        }
    }

    private void ClearLink(Tether link, bool fade = true)
    {
        var victim = link.Victim;
        if (!ReferenceEquals(victim, null))
        {
            if (Claims.TryGetValue(victim, out var claim) && claim == this) Claims.Remove(victim);
            UdayaHitOutline.EndLinked(victim);
            if (selector) selector.InvalidateSelection();
            if (fade)
            {
                link.FadeFrom = orbOrigin;
                link.FadeUntil = Time.time + FadeSeconds;
            }
        }
        link.Victim = null;
        link.Property = null;
        link.Bounds = null;
        link.Expires = 0f;
        if (!fade)
        {
            link.FadeUntil = 0f;
            HideLink(link);
        }
    }

    private void BeginSink()
    {
        sinkFrom = orbOrigin;
        landing = new Vector3(orbOrigin.x, transform.position.y, transform.position.z);
        var stats = uthanaPrefab.GetComponent<GameObjectProperty>();
        if (MapCells.Instance) landing = MapCells.Instance.ClampToMap(landing, stats.occupySpace);
        // The orb drops its stored energy without cancelling the current attack.
        sinkUntil = Time.time + .36f;
    }

    private void StartCoffin()
    {
        if (!GameObjectPool.Instance) return;
        var actor = GameObjectPool.Instance.Get(stoneCoffinPrefab);
        if (actor && actor.TryGetComponent(out UdayaStoneCoffin coffin))
            coffin.Begin(uthanaPrefab, side, levels, landing);
        else
        {
            if (actor) GameObjectPool.Instance.Release(actor);
            UdayaStoneCoffin.Summon(uthanaPrefab, side, levels, landing);
        }
    }

    private const float DrawSeconds = .27f;
    private const float FadeSeconds = .32f;

    private void UpdateArt()
    {
        float now = Time.time;
        orbOrigin = (orbAnchor ? orbAnchor.position : transform.position + new Vector3(owner.isFacingLeft ? -.7f : .7f, 1.05f)) +
            Vector3.up * (.10f * Mathf.Sin(now * 4.8f));
        float firstAge = float.MaxValue, highestFade = 0f;
        foreach (var link in links)
        {
            float age = now - link.Formed;
            if (link.Victim)
            {
                firstAge = Mathf.Min(firstAge, age);
                link.Tip = link.Bounds && link.Bounds.enabled ? link.Bounds.bounds.center :
                    link.Victim.transform.position + Vector3.up * .42f;
                link.Tip.z = orbOrigin.z;
                float grow = Mathf.Lerp(.04f, 1f, Ease01(age / DrawSeconds));
                DrawLink(link, orbOrigin, link.Tip, now, age, grow, Ease01(age / .18f), true);
            }
            else
            {
                float fade = Ease01((link.FadeUntil - now) / FadeSeconds);
                highestFade = Mathf.Max(highestFade, fade);
                if (fade > .001f)
                    DrawLink(link, link.FadeFrom, link.Tip, now, age, Mathf.Lerp(.68f, 1f, fade), fade, false);
                else HideLink(link);
            }
        }
        if (!orb) return;
        bool linked = firstAge < float.MaxValue;
        float progress = threshold > 0 ? Mathf.Clamp01(storedDamage / (float)threshold) : 0f;
        float coil = linked ? 1f - Ease01(firstAge / .31f) : 0f;
        orb.enabled = linked || storedDamage > 0 || highestFade > 0f;
        float size = (.81f + .25f * progress + .028f * Mathf.Sin(now * 6.5f)) * (1f - .49f * coil);
        orb.transform.SetPositionAndRotation(orbOrigin, Quaternion.Euler(
            14f * Mathf.Sin(now * 4f) - 33f * coil, 21f * Mathf.Sin(now * 2.1f) + 44f * coil,
            now * 26f + 98f * coil));
        orb.transform.localScale = new Vector3(size * (1f + .29f * coil), size * (1f - .24f * coil), size);
        var ink = Color.Lerp(new Color(.80f,.69f,1f), new Color(1f,.88f,1f), progress);
        ink.a = linked ? Ease01(firstAge / .15f) : storedDamage > 0 ? .90f : highestFade;
        orb.color = ink;
    }

    private static float Ease01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private void DrawLink(Tether link, Vector3 from, Vector3 to, float now, float age, float span, float op, bool locked)
    {
        Vector2 delta = to - from;
        Vector3 normal = new Vector2(-delta.y, delta.x).normalized;
        float twist = Mathf.Min(.42f, .08f + delta.magnitude * .055f);
        float startLife = Ease01(age / .26f);
        float endLife = Ease01((age - .13f) / .20f);
        for (int i = 0; i < Samples; i++)
        {
            float u = i / (Samples - 1f) * span;
            threadPoints[i] = Ribbon(from, to, normal, u, now, twist, 0f);
            haloPoints[i] = Ribbon(from, to, normal, u, now, twist, 2.25f);
        }
        Brush(link.Filament, threadPoints, new Color(.98f,.70f,1f,.94f * op));
        Brush(link.Halo, haloPoints, new Color(.56f,.25f,.94f,.61f * op));

        if (link.Glyphs == null || link.Glyphs.Length == 0) return;
        int count = link.Glyphs.Length - 1;
        for (int i = 0; i < count; i++)
        {
            var glyph = link.Glyphs[i];
            if (!glyph) continue;
            float u = Mathf.Repeat(.16f + i / (float)count - age * .68f, 1f) * span;
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            glyph.enabled = op > .02f;
            glyph.transform.SetPositionAndRotation(Ribbon(from, to, normal, u, now, twist, 0f),
                Quaternion.Euler(0, 0, angle + 90f + 12f * Mathf.Sin(now * 6f + i)));
            float size = .29f + .05f * Mathf.Sin(now * 7f + i);
            glyph.transform.localScale = new Vector3(size * .82f, size, size);
            glyph.color = new Color(1f,.78f,1f,op * startLife * Mathf.Sin(u * Mathf.PI) * .94f);
        }
        var seal = link.Glyphs[count];
        if (!seal) return;
        float pulse = (1f - Ease01((age - .19f) / .58f)) * endLife;
        seal.enabled = (locked || op > .12f) && endLife > .02f;
        seal.transform.SetPositionAndRotation(to, Quaternion.Euler(8f, 24f * Mathf.Sin(now * 4f),
            now * -32f - 85f * pulse));
        float sealSize = .58f + .35f * pulse;
        seal.transform.localScale = new Vector3(sealSize, sealSize * (.82f - .27f * pulse), sealSize);
        seal.color = new Color(1f,.76f,1f,op * endLife * (.63f + .26f * pulse));
    }

    private static void SetRibbonWidth(LineRenderer line, float width)
    {
        if (!line) return;
        line.widthMultiplier = 1f; line.startWidth = line.endWidth = width;
    }

    private static void Brush(LineRenderer line, Vector3[] points, Color ink)
    {
        if (!line) return;
        if (line.positionCount != Samples) line.positionCount = Samples;
        line.enabled = ink.a > .008f;

        line.startColor = line.endColor = ink;
        line.SetPositions(points);
    }

    private static Vector3 Ribbon(Vector3 a, Vector3 b, Vector3 normal, float u, float time, float width, float phase) =>
        Vector3.LerpUnclamped(a,b,u) + normal * (Mathf.Sin(u * Mathf.PI) * width *
        (.72f * Mathf.Sin(u * 12.6f + time * 5.4f + phase) + .28f * Mathf.Sin(u * 24f - time * 4.1f - phase)));

    private static void HideLink(Tether link)
    {
        if (link.Filament) link.Filament.enabled = false;
        if (link.Halo) link.Halo.enabled = false;
        if (link.Glyphs != null)
            foreach (var glyph in link.Glyphs) if (glyph) glyph.enabled = false;
    }
}
