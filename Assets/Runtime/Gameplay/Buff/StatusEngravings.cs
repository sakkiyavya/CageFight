using System.Collections.Generic;
using UnityEngine;

// Sprite-space conditions (ice, shock, growth and the ticking wound) use the same
// small set of assets whichever unit or spell applied them.
internal static class StatusArt
{
    static Material frost, rim, growth, ink, ice;
    internal static Material Frost => frost ? frost : frost = Resources.Load<Material>("CombatStatus/Rime Coating");
    internal static Material Rim => rim ? rim : rim = Resources.Load<Material>("CombatStatus/Statue Shock Rim");
    internal static Material Growth => growth ? growth : growth = Resources.Load<Material>("CombatStatus/Giant Growth");
    internal static Material Ink => ink ? ink : ink = Resources.Load<Material>("CombatStatus/InkStroke");
    internal static Material Ice => ice ? ice : ice = Resources.Load<Material>("CombatStatus/RimeInk");
}

// Keep one reusable mesh per unit. An active condition owns its cue until the
// last source leaves; a hit can re-accent the cue without spawning anything.
internal sealed class StatusEngravings : MonoBehaviour
{
    internal enum Mark { Anger, Rage, Precision, Concentration, Armor, Courage, Ash, Heal,
        Nightmare, Force, BorrowedLife, Resin, Decay, Blind, Fear, Wound, Guard, Crystal, Trauma, Growth, None }
    struct Source { internal BuffBase buff; internal Mark mark; }
    struct Cue { internal int sources; internal float hit, release, impact; internal bool hasImpact; }
    readonly List<Source> sources = new List<Source>(4);
    readonly Cue[] cues = new Cue[(int)Mark.None];
    readonly int[] visible = new int[3];
    readonly float[] scores = new float[3];
    SpriteRenderer body;
    BoxCollider2D hitBox;
    GameObjectProperty owner;
    SpellVfxMesh mesh;
    float nextDraw;
    bool wounded;
    StatusMotion motion;
    BlindState blind;
    TransientAshState ash;
    ArmorState armor;
    readonly float[] brokenAshPhases = new float[8];
    int brokenAshCount;
    float ashBreakEnd;

    internal void ShatterAsh(TransientAshState state)
    {
        brokenAshCount = Mathf.Min(brokenAshPhases.Length, state.LayerCount);
        for (int i = 0; i < brokenAshCount; i++)
            brokenAshPhases[i] = state.OrbitPhase(i);
        ashBreakEnd = Time.time + StatusMotion.AshBreakDuration;
        cues[(int)Mark.Ash].release = ashBreakEnd;
        nextDraw = 0f;
    }
    Vector3 lastPosition;
    float lag;
    void OnEnable()
    {
        lastPosition=transform.position;
        if(owner){owner.OnHitted+=TookHit;owner.OnAtt+=Struck;}
    }
    void TookHit(Damage damage)
    {
        if (damage.missed) return;
        SetImpact(Mark.Armor);
        SetImpact(Mark.Wound);
    }

    void SetImpact(Mark mark)
    {
        ref Cue cue = ref cues[(int)mark];
        cue.impact = Time.time;
        cue.hasImpact = true;
    }
    void Struck(){if(cues[(int)Mark.Force].sources>0)Hit(Mark.Force);}
    internal void Pulse(Mark mark) { SetImpact(mark); Hit(mark); }
    internal void Drain(float seconds)
    {
        cues[(int)Mark.BorrowedLife].release=Time.time+seconds;
        Hit(Mark.BorrowedLife);
    }

    static Mark Identify(BuffBase b)
    {
        if (b is TraumaDebuff) return Mark.Trauma;
        if (b is GiantBuff) return Mark.Growth;
        if (b is AngerBuff) return Mark.Anger;
        if (b is RageBuff) return Mark.Rage;
        if (b is PreciseBuff) return Mark.Precision;
        if (b is ConcentratedBuff) return Mark.Concentration;
        if (b is ArmorBuff) return Mark.Armor;
        if (b is CourageBuff) return Mark.Courage;
        if (b is TransientAshBuff) return Mark.Ash;
        if (b is AttackHealBuff) return Mark.Heal;
        if (b is PhantomNightmareBuff) return Mark.Nightmare;
        if (b is FalsePowerBuff) return Mark.Force;
        if (b is FalseLifeBuff) return Mark.BorrowedLife;
        if (b is StickyDebuff) return Mark.Resin;
        if (b is DecadentDebuff) return Mark.Decay;
        if (b is BlindDebuff) return Mark.Blind;
        if (b is FearDebuff) return Mark.Fear;
        if (b is ResoluteBuff) return Mark.Guard;
        if (b is CrystallizationDebuff) return Mark.Crystal;
        return Mark.None;
    }

    static StatusEngravings On(GameObjectProperty p)
    {
        if (!p.TryGetComponent<StatusEngravings>(out var marks)) marks = p.gameObject.AddComponent<StatusEngravings>();
        return marks;
    }

    internal static void Applied(GameObjectProperty p, BuffBase source)
    {
        Mark mark = Identify(source);
        if (mark == Mark.None) return;
        var fx = On(p);
        if (mark == Mark.Blind && !fx.blind) fx.blind = p.GetComponent<BlindState>();
        if (mark == Mark.Ash && !fx.ash) fx.ash = p.GetComponent<TransientAshState>();
        if (mark == Mark.Armor && !fx.armor) fx.armor = p.GetComponent<ArmorState>();
        for (int i = 0; i < fx.sources.Count; i++)
            if (fx.sources[i].buff == source) { fx.Hit(mark); return; }
        fx.sources.Add(new Source { buff = source, mark = mark });
        if (fx.cues[(int)mark].sources++ == 0) fx.cues[(int)mark].hasImpact = false;
        fx.Hit(mark);
    }

    internal void Removed(BuffBase source)
    {
        for (int i = 0; i < sources.Count; i++)
        {
            if (sources[i].buff != source) continue;
            int key = (int)sources[i].mark;
            sources.RemoveAt(i);
            if (--cues[key].sources == 0)
                cues[key].release = key == (int)Mark.Ash ? ashBreakEnd : Time.time + .18f;
            nextDraw = 0;
            break;
        }
    }

    internal static void HeavyWound(GameObjectProperty p, bool active)
    {
        if (!active && !p.TryGetComponent<StatusEngravings>(out _)) return;
        var fx = On(p);
        if (active == fx.wounded) return;
        fx.wounded = active;
        fx.cues[(int)Mark.Wound].sources = active ? 1 : 0;
        if (active) fx.Hit(Mark.Wound);
        else fx.cues[(int)Mark.Wound].release = Time.time + .18f;
    }

    internal void Hit(Mark mark)
    {
        cues[(int)mark].hit = Time.time;
        enabled = true;
        nextDraw = 0;
    }

    void Awake()
    {
        owner = GetComponent<GameObjectProperty>();
        hitBox = GetComponent<BoxCollider2D>();
        if (!TryGetComponent(out body)) body = GetComponentInChildren<SpriteRenderer>();
    }

    void LateUpdate()
    {
        float now = Time.time;
        if (now < nextDraw) return;
        nextDraw = now + 1f/30f - .0002f;
        if (!body || !body.sprite || !body.enabled || body.forceRenderingOff || owner.isDead || !body.isVisible)
        {
            mesh?.Hide();
            if (sources.Count == 0 && !wounded && cues[(int)Mark.BorrowedLife].release <= now) enabled = false;
            return;
        }

        for (int i = 0; i < visible.Length; i++) { visible[i] = -1; scores[i] = -10f; }
        for (int i = 0; i < cues.Length; i++)
        {
            Cue cue = cues[i];
            if (cue.sources == 0 && cue.release <= now) continue;
            Mark mark = (Mark)i;
            float age = now-cue.hit;
            float score = Mathf.Max(0f, 1f-age/.6f)*4f + (mark == Mark.Blind || mark == Mark.Fear ? 2f : 0f);
            // Persistent stack indicators remain readable while other statuses pulse.
            if (mark == Mark.Blind || mark == Mark.Ash)
            {
                if (mark == Mark.Blind && cue.sources == 0) continue;
                score += 10f;
            }
            if (cue.sources > 0 && (mark == Mark.Armor || mark == Mark.Guard)) score += 8f;
            if (cue.sources == 0) score -= .5f;
            for (int slot = 0; slot < visible.Length; slot++)
            {
                if (score <= scores[slot]) continue;
                for (int j = visible.Length-1; j > slot; j--) { visible[j] = visible[j-1]; scores[j] = scores[j-1]; }
                visible[slot] = i; scores[slot] = score; break;
            }
        }
        if (visible[0] < 0)
        {
            mesh?.Hide();
            if (sources.Count == 0 && !wounded && cues[(int)Mark.BorrowedLife].release <= now) enabled = false;
            return;
        }

        if (mesh == null) mesh = new SpellVfxMesh(transform, StatusArt.Ink, body, 4, initialCapacity: 192, indexBudget: 6000);
        mesh.SetSorting(body.sortingLayerID, body.sortingOrder+4);
        Bounds b = hitBox && hitBox.enabled ? hitBox.bounds : body.bounds;
        float h = Mathf.Clamp(b.size.y, .3f, 8f);
        int armorLayers = armor ? armor.LayerCount : 0;
        int guardLayers = owner.blockHits;
        mesh.Begin((ash ? ash.LayerCount * StatusMotion.AshIndicesPerTrail : 0) +
            armorLayers * StatusMotion.ArmorIndicesPerTrail + Mathf.Max(0, guardLayers - 1) * StatusMotion.GuardIndicesPerSpike);
        if (motion == null) motion = new StatusMotion(mesh);
        float dx=(transform.position.x-lastPosition.x)/Mathf.Max(.1f,h);
        lastPosition=transform.position;
        lag=Mathf.Clamp(lag*.80f+dx*5f,-.36f,.36f);
        for (int slot = 0; slot < visible.Length && visible[slot] >= 0; slot++)
        {
            Mark mark = (Mark)visible[slot];
            Cue cue = cues[(int)mark];
            float opacity = cue.sources > 0 ? 1f : Mathf.Clamp01((cue.release - now) / .18f);
            float contactAge = cue.hasImpact ? now - cue.impact : float.PositiveInfinity;
            if (mark == Mark.Blind && blind)
            {
                motion.DrawBlind(b, h, blind.LayerCount);
                continue;
            }
            if (mark == Mark.Ash && ash)
            {
                motion.DrawAsh(b, h, now, ash, brokenAshPhases, brokenAshCount, ashBreakEnd);
                continue;
            }
            if (mark == Mark.Armor)
            {
                motion.DrawArmor(b, h, now, armorLayers, contactAge);
                continue;
            }
            motion.Draw(mark, now - cue.hit, now, opacity, b, h, owner.isFacingLeft ? -1f : 1f, lag, contactAge, guardLayers);
        }
        mesh.Submit();
    }

    void OnDisable()
    {
        mesh?.Hide();
        if(owner){owner.OnHitted-=TookHit;owner.OnAtt-=Struck;}
        lag = 0;
        ashBreakEnd = 0f;
        brokenAshCount = 0;
        sources.Clear();
        System.Array.Clear(cues,0,cues.Length);
        nextDraw = 0f;
        wounded = false;
    }

    void OnDestroy() => mesh?.Dispose();
}
