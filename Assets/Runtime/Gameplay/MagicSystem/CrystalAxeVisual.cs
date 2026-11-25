using System.Collections.Generic;
using UnityEngine;
using static CrystalAxeSpell;
using static SpellVfxMesh;

public sealed class CrystalAxeVisual : MonoBehaviour
{
    const int Ridges = 9;
    const int ContactBudget = 12;
    static readonly Color Violet = new Color(.62f, .21f, .95f);
    static readonly Color Lilac = new Color(.94f, .66f, 1f);
    static readonly Color GoldDust = new Color(.72f, .48f, .29f);

    // These three channels describe one blade tip and one continuous rotation.
    static readonly AnimationCurve Lane = Curve(
        (0f,.31f), (SweepStart,0f), (SweepEnd,1f), (LiftStart,1f), (LiftEnd,0f),
        (SlamStart,.31f), (ImpactTime,.59f));
    static readonly AnimationCurve Height = Curve(
        (0f,.89f), (SweepStart,.24f), (.54f,.54f), (SweepEnd,.71f), (LiftStart,.36f),
        (1.21f,3.52f), (LiftEnd,4.12f), (SlamStart,4.35f), (1.90f,2.55f),
        (ImpactTime,-.07f), (2.19f,.23f), (2.53f,.08f));
    static readonly AnimationCurve Pitch = Curve(
        (0f,34f), (SweepStart,-23f), (.56f,2f), (SweepEnd,24f), (LiftStart,11f),
        (1.20f,57f), (LiftEnd,88f), (SlamStart,119f), (1.91f,45f),
        (ImpactTime,-39f), (2.19f,-30f), (2.32f,-37f), (2.60f,-40f));

    [SerializeField] Sprite axeSprite, crystalSprite;
    [SerializeField] Material spriteMaterial, effectMaterial;
    [SerializeField] AudioClip sweepSound, liftSound, impactSound;
    SpriteRenderer axe;
    readonly SpriteRenderer[] crystals = new SpriteRenderer[Ridges];
    readonly Vector3[] contactPoints = new Vector3[ContactBudget];
    readonly float[] contactAges = new float[ContactBudget];
    int nextContact;
    SpellVfxMesh ground, streaks;

    void Awake()
    {
        axe = MakeSprite("Crystal axe", axeSprite, 8);
        for (int i = 0; i < crystals.Length; i++)
            crystals[i] = MakeSprite("Crystal ridge", crystalSprite, 4);
        ground = new SpellVfxMesh(transform, effectMaterial, axe, -7);
        streaks = new SpellVfxMesh(transform, effectMaterial, axe, 1);
    }

    SpriteRenderer MakeSprite(string label, Sprite sprite, int order)
    {
        var renderer = new GameObject(label).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(transform, false);
        renderer.sprite = sprite;
        renderer.sharedMaterial = spriteMaterial;
        renderer.sortingLayerID = SortingLayer.NameToID("OnMap");
        renderer.sortingOrder = order;
        renderer.enabled = false;
        return renderer;
    }

    static AnimationCurve Curve(params (float time, float value)[] points)
    {
        var keys = new Keyframe[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            var (time, value) = points[i];
            float slope = 0f;
            if (i > 0 && i + 1 < points.Length)
            {
                float before = (value - points[i - 1].value) / (time - points[i - 1].time);
                float after = (points[i + 1].value - value) / (points[i + 1].time - time);
                if (before * after > 0f) slope = 2f * before * after / (before + after);
            }
            keys[i] = new Keyframe(time, value, slope, slope);
        }
        return new AnimationCurve(keys);
    }

    public void Aim(Vector3 start, Vector3 end, Vector3 target, float depth)
    {
        ground.Begin();
        for (int i = 0; i < 12; i++)
        {
            Vector3 a = Vector3.Lerp(start, end, i / 12f);
            Vector3 b = Vector3.Lerp(start, end, (i + .63f) / 12f);
            Vector3 offset = Vector3.up * depth * .5f;
            ground.Strip(a + offset, b + offset, .026f, .008f, Alpha(Violet, .67f), Alpha(Lilac, .62f));
            ground.Strip(a - offset, b - offset, .026f, .008f, Alpha(Violet, .67f), Alpha(Lilac, .62f));
        }
        ground.Crystal(target + Vector3.up * .26f, Vector3.down, .26f, .12f, Lilac);
        ground.Submit();
    }

    static Vector3 Tip(Vector3 start, Vector3 end, Vector3 impact, float age, float heightFactor)
    {
        float progress = Lane.Evaluate(age);
        Vector3 floor;
        if (age >= SlamStart)
        {
            Vector3 preImpact = Vector3.Lerp(start, end, progress);
            floor = Vector3.Lerp(preImpact, impact, MotionProgress(age, SlamStart, ImpactTime));
        }
        else floor = Vector3.Lerp(start, end, progress);
        return floor + Vector3.up * (Height.Evaluate(age) * heightFactor);
    }

    public void Attack(Vector3 start, Vector3 end, Vector3 impact, float viewWidth, float riseCeiling, bool left, float age,
        Dictionary<GameObjectProperty,int> marks)
    {
        float size = Mathf.Clamp(viewWidth * .56f, 4.7f, 11f);
        float heightFactor = Mathf.Min(Mathf.Clamp(viewWidth / 16f, .75f, 1.16f), riseCeiling / 4.35f);
        float strikeAge = age - ImpactTime;
        Vector3 tip = Tip(start, end, impact, age, heightFactor);
        int facing = left ? -1 : 1;
        Quaternion turn = Quaternion.Euler(0f, 0f, Pitch.Evaluate(age) * facing);
        var bounds = axeSprite.bounds.size;
        float scale = size / bounds.x;
        Vector3 edge = new Vector3(bounds.x * .43f * facing, -bounds.y * .32f) * scale;
        axe.transform.SetPositionAndRotation(tip - turn * edge, turn);
        axe.transform.localScale = Vector3.one * scale;
        axe.flipX = left;
        float fade = 1f - MotionProgress(age, ImpactTime + .33f, Duration - .06f);
        axe.color = Alpha(Color.white, MotionProgress(age, 0f, .18f) * fade);
        axe.enabled = axe.color.a > .01f;

        ground.Begin();
        streaks.Begin();
        DrawTrail(start, end, impact, age, heightFactor);
        if (strikeAge >= 0f) DrawFissures(start, end, impact, strikeAge);
        DrawMarks(marks, age);
        DrawContactBursts(age);
        ground.Submit();
        streaks.Submit();
    }

    void DrawTrail(Vector3 start, Vector3 end, Vector3 impact, float age, float heightFactor)
    {
        float windowStart, windowEnd;
        if (age < LiftStart) { windowStart = SweepStart; windowEnd = SweepEnd; }
        else if (age < SlamStart) { windowStart = LiftStart; windowEnd = LiftEnd; }
        else { windowStart = SlamStart; windowEnd = ImpactTime; }
        const float tailTime = .24f;
        float earliest = Mathf.Max(windowStart, age - tailTime);
        float latest = Mathf.Min(age, windowEnd);
        if (latest <= earliest) return;
        Vector3 prior = Tip(start, end, impact, earliest, heightFactor);
        for (int i = 1; i <= 15; i++)
        {
            float previousTime = Mathf.Lerp(earliest, latest, (i - 1f) / 15f);
            float time = Mathf.Lerp(earliest, latest, i / 15f);
            Vector3 next = Tip(start, end, impact, time, heightFactor);
            float tailLight = 1f - Mathf.InverseLerp(0f, tailTime, age - previousTime);
            float light = 1f - Mathf.InverseLerp(0f, tailTime, age - time);
            streaks.Strip(prior, next, .19f * tailLight, .19f * light,
                Alpha(Violet, tailLight * .64f), Alpha(Violet, light * .64f));
            streaks.Strip(prior + Vector3.up * .10f, next + Vector3.up * .10f, .036f * tailLight, .036f * light,
                Alpha(Lilac, tailLight), Alpha(Lilac, light));
            prior = next;
        }
    }

    void DrawFissures(Vector3 start, Vector3 end, Vector3 impact, float time)
    {
        float flash = 1f - Mathf.InverseLerp(0f, .16f, time);
        float fade = 1f - CrystalAxeSpell.MotionProgress(time, .34f, .76f);
        float reach = Mathf.Clamp01(time / .19f + .07f);
        streaks.Glow(impact, 1.85f, .55f, Alpha(Lilac, flash * .75f));
        streaks.Glow(impact, .58f, .28f, Alpha(Color.white, flash));
        for (int i = 0; i < 9; i++)
        {
            Vector3 ray = Dir(.12f + i * .37f);
            streaks.Strip(impact, impact + ray * (.46f + i % 4 * .34f), .056f * flash, 0f,
                Alpha(Color.white, flash), Alpha(Lilac, 0f));
        }
        for (int i = 0; i < Ridges; i++)
        {
            float signed = (i - 4f) / 4f;
            Vector3 ridge = Vector3.Lerp(impact, signed < 0 ? start : end, Mathf.Abs(signed) * .94f);
            ridge.y += Mathf.Sin(i * 2.31f) * .30f;
            Vector3 front = Vector3.Lerp(impact, ridge, reach);
            ground.Lightning(impact, front, .14f, .042f, i * 4, Alpha(new Color(.26f,.10f,.29f), fade), 5);
            ground.Lightning(impact, front, .14f, .017f, i * 4, Alpha(Lilac, fade * .94f), 5);
            float local = time - Mathf.Abs(signed) * .17f;
            var r = crystals[i];
            r.enabled = local >= 0f && fade > .02f;
            if (!r.enabled) continue;
            float grow = 1f - Mathf.Pow(1f - Mathf.Clamp01(local / .115f), 3f);
            float prominence = 1f - Mathf.Abs(signed);
            float width = (Mathf.Abs(end.x - start.x) / 7f + .46f) * (.68f + .60f * prominence);
            float scale = width / crystalSprite.bounds.size.x;
            float height = scale * grow * (.72f + prominence * .68f + (i % 3) * .13f);
            r.flipX = i % 2 == 0;
            r.transform.position = ridge + Vector3.up * (crystalSprite.bounds.extents.y * height);
            r.transform.localScale = new Vector3(scale, Mathf.Max(.001f, height), 1f);
            r.color = Alpha(Color.white, grow * fade);
            for (int j = 0; j < 2; j++)
            {
                float t = Mathf.Clamp01(local / (.48f + j * .11f));
                Vector3 dust = ridge + new Vector3((signed + j * .16f) * t, Mathf.Sin(t * Mathf.PI) * (.55f + j * .45f));
                streaks.Crystal(dust, Dir(i * 7f + t * 4f), .18f + j * .08f, .05f, Alpha(j == 0 ? GoldDust : Violet, 1f - t));
            }
        }
        for (int i = -2; i <= 2; i++)
        {
            Vector3 front = impact + new Vector3(i * .77f, -.74f - .16f * Mathf.Abs(i)) * reach;
            ground.Lightning(impact, front, .07f, .018f, i, Alpha(Lilac, fade), 5);
        }
    }

    void DrawMarks(Dictionary<GameObjectProperty,int> marks, float age)
    {
        int count = 0;
        foreach (var pair in marks)
        {
            var unit = pair.Key;
            if (!unit || !unit.isActiveAndEnabled || unit.isDead || unit.SpawnVersion != pair.Value) continue;
            if (++count > ContactBudget) break;
            Vector3 chest = unit.transform.position + Vector3.up * .53f;
            float light = .55f + .25f * Mathf.Sin(age * 14f);
            streaks.Strip(chest + new Vector3(-.17f,-.18f), chest + new Vector3(.15f,.20f),
                .033f, .012f, Alpha(Violet, light), Alpha(Lilac, light));
            streaks.Strip(chest + new Vector3(.14f,-.12f), chest + new Vector3(-.14f,.11f),
                .018f, .012f, Alpha(Violet, light), Alpha(Lilac, light));
        }
    }

    public void BurstAt(Vector3 point, float age)
    {
        contactPoints[nextContact] = point;
        contactAges[nextContact] = age;
        nextContact = (nextContact + 1) % ContactBudget;
    }

    void DrawContactBursts(float age)
    {
        for (int i = 0; i < ContactBudget; i++)
        {
            float t = (age - contactAges[i]) / .26f;
            if (contactAges[i] == 0f || t < 0f || t >= 1f) continue;
            Vector3 center = contactPoints[i];
            streaks.Glow(center, .27f, .24f, Alpha(Lilac, .82f * (1f - t)));
            streaks.Strip(center - Vector3.right * .49f, center + Vector3.right * .49f,
                .036f, .012f, Alpha(Color.white, (1f - t) * (1f - t)), Alpha(Lilac, 1f - t));
            for (int j = 0; j < 4; j++)
            {
                Vector3 direction = Dir(1.57f * j + .35f);
                streaks.Crystal(center + direction * t * .42f, direction, .19f, .025f, Alpha(Lilac, 1f - t));
            }
        }
    }

    public void PlaySwing(bool rising) => Play(rising ? liftSound : sweepSound, .65f);
    public void PlayImpact() => Play(impactSound, .88f);
    void Play(AudioClip clip, float gain)
    {
        if (clip && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, 32, transform, gain);
    }

    public void Hide()
    {
        if (axe) axe.enabled = false;
        foreach (var crystal in crystals) if (crystal) crystal.enabled = false;
        ground?.Hide();
        streaks?.Hide();
    }

    public void ResetVisual()
    {
        Hide();
        System.Array.Clear(contactAges, 0, contactAges.Length);
        nextContact = 0;
    }

    void OnDestroy()
    {
        ground?.Dispose();
        streaks?.Dispose();
    }
}
