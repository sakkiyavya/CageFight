using UnityEngine;
using static WhaleFallSpell;
using static SpellVfxMesh;

public sealed class WhaleFallVisual : MonoBehaviour
{
    [SerializeField] Sprite bodySprite, finSprite, tailSprite;
    [SerializeField] Sprite whaleShadow, flukeShadow, flukeImprint, dustSprite;
    [SerializeField] Material spriteMaterial, effectMaterial;
    [SerializeField] AudioClip call, breach, impact;
    SpriteRenderer body, fin, tail, shadow, imprint, breachDust, leftDust, rightDust;
    SpellVfxMesh fx;
    static readonly Color Silt = new Color(.71f, .50f, .31f);
    static readonly Color Star = new Color(.57f, .85f, 1f);

    void Awake()
    {
        shadow = Make("Ground shadow", whaleShadow, -2);
        imprint = Make("Fluke impression", flukeImprint, -1);
        body = Make("Breaching whale", bodySprite, 3);
        fin = Make("Dorsal fin", finSprite, 3);
        tail = Make("Tail flukes", tailSprite, 4);
        breachDust = Make("Breach dust", dustSprite, 4);
        leftDust = Make("Left impact dust", dustSprite, 6);
        rightDust = Make("Right impact dust", dustSprite, 6);
        fx = new SpellVfxMesh(transform, effectMaterial, tail, 1);
    }

    SpriteRenderer Make(string label, Sprite sprite, int order)
    {
        var r = new GameObject(label).AddComponent<SpriteRenderer>();
        r.transform.SetParent(transform, false);
        r.sprite = sprite;
        r.sharedMaterial = spriteMaterial;
        r.sortingLayerID = SortingLayer.NameToID("OnMap");
        r.sortingOrder = order;
        r.enabled = false;
        return r;
    }

    // Ground the trimmed, centre-pivot artwork at its lower edge.
    static void Pose(SpriteRenderer r, Vector3 foot, float width, float stretch, bool left, Color tint, float angle = 0f)
    {
        r.enabled = r.sprite && tint.a > .01f && width > .01f;
        if (!r.enabled) return;
        var bounds = r.sprite.bounds;
        float scale = width / bounds.size.x;
        Quaternion rotation = Quaternion.Euler(0, 0, angle);
        r.transform.SetPositionAndRotation(foot + rotation * (Vector3.up * (bounds.extents.y * scale * stretch)), rotation);
        r.transform.localScale = new Vector3(scale, scale * stretch, 1);
        r.flipX = left;
        r.color = tint;
    }

    public void Aim(Vector3 start, Vector3 end, Vector2 dir, float age, float finAge, float viewWidth)
    {
        bool left = dir.x < 0;
        float swim = Ease(age, 0f, .38f);
        float surface = Ease(finAge, 0f, .24f);
        float width = Mathf.Clamp(viewWidth * .56f, 4.4f, 12f);
        Vector3 position = Vector3.Lerp(start, end, Mathf.Lerp(.22f, .92f, surface) * swim);
        Vector3 shadowCenter = Vector3.Lerp(start, end, .47f * swim) + (Vector3)dir * width * .17f * swim;
        shadowCenter = Vector3.Lerp(shadowCenter, position - (Vector3)dir * width * .12f, surface);
        float yaw = Mathf.Atan2(left ? -dir.y : dir.y, Mathf.Abs(dir.x)) * Mathf.Rad2Deg;
        shadow.sprite = whaleShadow;
        Pose(shadow, shadowCenter - Vector3.up * .82f, width, .88f, left,
            new Color(.79f, .72f, .67f, .80f * swim), yaw);
        Pose(fin, position, width * .242f, Mathf.Max(.01f, surface * 1.14f), left, Alpha(Color.white, surface));
        fx.Begin();
        for (int i = 0; i < 9; i++)
        {
            float life = Mathf.Repeat(finAge * 2.7f + i * .19f, 1f);
            Vector3 p = position - (Vector3)dir * (.12f + life * (1.4f + i * .095f));
            p.y += Mathf.Sin(life * Mathf.PI) * (.15f + .09f * (i % 3));
            Color spark = i % 3 == 0 ? new Color(1f, .67f, .27f) : Silt;
            fx.Strip(p, p - (Vector3)dir * .23f, .025f, 0, Alpha(spark, surface * (1-life)), Color.clear);
        }
        fx.Lightning(position, position - (Vector3)dir * (2.2f * surface), .05f, .028f, 2f,
            new Color(.28f, .17f, .11f, surface * .73f), 8);
        fx.Submit();
    }

    public void Attack(Vector3 start, Vector3 end, Vector2 dir, float age, float tailWidth, float viewWidth, float viewHeight, float viewTop)
    {
        fin.enabled = false;
        bool left = dir.x < 0;
        float rise = Ease(age, 0f, RiseTime);
        float leave = Ease(age, .73f, 1.13f);
        float span = Mathf.Min(viewWidth * .66f, viewHeight * 1.48f);
        Vector3 vent = Vector3.Lerp(start, end, .41f);
        Vector3 breachBase = Vector3.Lerp(vent, Vector3.Lerp(start, end, .57f), rise)
            + (Vector3)dir * (leave * span * .39f);
        breachBase.y += viewHeight * (.047f * rise + .23f * leave);
        float headroom = Mathf.Clamp(viewTop - vent.y - viewHeight * .13f, viewHeight * .28f, viewHeight * .77f);
        float bodyHeight = Mathf.Min(1f, headroom / (span * bodySprite.bounds.size.y / bodySprite.bounds.size.x));
        Pose(body, breachBase, span * Mathf.Lerp(.92f, 1f, rise), bodyHeight * Mathf.Lerp(.42f, 1f, rise),
            left, Alpha(Color.white, Ease(age, 0, .13f) * (1f - leave)), (left ? -1 : 1) * Mathf.Lerp(-11f, 7f, rise));
        float pack = Ease(age, 0f, .29f) * (1f - Ease(age, .52f, 1.10f));
        Pose(breachDust, vent - Vector3.up * .03f, span * Mathf.Lerp(.25f, .67f, rise), .85f, left, Alpha(Color.white, pack));

        float enter = Ease(age, TailEntry, TailEntry + .29f);
        float drop = Mathf.InverseLerp(TailDrop, TailImpact, age);
        float after = Mathf.Max(0f, age - TailImpact);
        float fade = 1f - Ease(after, .18f, .57f);
        float height = viewHeight * (.32f + .15f * (1f - enter)) * (1f - drop * drop * drop);
        height += .13f * Mathf.Sin(Ease(after, 0f, .29f) * Mathf.PI);
        float wind = Mathf.Sin(enter * Mathf.PI) * 5f;
        Pose(tail, end + Vector3.up * height, tailWidth, Mathf.Lerp(.82f, .74f, drop),
            left, Alpha(Color.white, enter * fade), left ? -wind : wind);
        shadow.sprite = flukeShadow;
        Pose(shadow, end - Vector3.up * (.06f * tailWidth), tailWidth * Mathf.Lerp(.92f, 1f, drop), .90f,
            left, Alpha(Color.white, enter * .73f * (1f - Ease(after, 0f, .22f))));
        float linger = Ease(after, 0f, .18f) * (1f - Ease(after, .84f, EndTime - TailImpact));
        Pose(imprint, end - Vector3.up * (.064f * tailWidth), tailWidth * .96f, .89f, left,
            new Color(.86f, .77f, .67f, linger));

        fx.Begin();
        if (age < .89f) Dirt(vent, Mathf.Clamp01(age / .89f), span * .31f);
        if (age >= TailImpact)
        {
            float t = Mathf.Clamp01(after / (EndTime - TailImpact));
            float spread = Ease(after, 0f, .59f);
            float dustAlpha = .92f * (1f - Ease(after, .25f, .83f));
            float dustWidth = tailWidth * Mathf.Lerp(.31f, .58f, spread);
            Vector3 offset = Vector3.right * tailWidth * Mathf.Lerp(.23f, .46f, spread);
            Pose(leftDust, end - offset, dustWidth, Mathf.Lerp(.84f, .53f, spread), true, Alpha(Color.white, dustAlpha), -14f);
            Pose(rightDust, end + offset, dustWidth, Mathf.Lerp(.84f, .53f, spread), false, Alpha(Color.white, dustAlpha), 14f);
            Dirt(end, t, tailWidth * .57f);
            for (int i = 0; i < 7; i++)
            {
                float lane = (i - 3) / 3f;
                Vector3 ground = end + new Vector3(lane * tailWidth * .49f, Mathf.Sin(i * 8f) * .37f);
                fx.Lightning(end, ground, .14f, .023f, i, new Color(.19f,.12f,.09f, (1f - t) * .88f), 6);
                Vector3 glint = ground + Vector3.up * (.27f + t * (.90f + (i % 3) * .43f));
                float light = Mathf.Sin(Mathf.PI * t) * (.80f + .20f * Mathf.Sin(i + t * 12f));
                StarAt(glint, .16f, light);
            }
            float flash = 1f - Ease(after, .02f, .19f);
            fx.Glow(end, tailWidth * .16f, .38f, Alpha(Star, flash));
            StarAt(end + Vector3.up * .09f, .53f, flash);
        }
        fx.Submit();
    }

    void StarAt(Vector3 point, float span, float light)
    {
        fx.Glow(point, span * 1.6f, span, Alpha(Star, light * .58f));
        for (int i = 0; i < 4; i++)
        {
            Vector3 ray = Dir(i * Mathf.PI * .5f) * span;
            fx.Strip(point, point + ray, span * .12f, 0f, Alpha(Color.white, light), Alpha(Star, 0));
        }
    }

    static float Ease(float t, float from, float to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

    void Dirt(Vector3 ground, float t, float reach)
    {
        for (int i = 0; i < 14; i++)
        {
            int side = i % 2 == 0 ? 1 : -1;
            float distance = (.48f + (i % 5) * .18f) * reach;
            Vector3 p = ground + new Vector3(side * distance * (.3f + t), Mathf.Sin(t * Mathf.PI) * (.28f + (i % 4) * .23f));
            fx.Glow(p, .23f + .22f * t, .12f + .12f * t, Alpha(Silt, (1 - t) * .63f));
            fx.Crystal(p, Dir(i * 7 + t * 5), .14f * (1 - t), .046f * (1 - t), Alpha(Silt, 1 - t));
        }
    }

    public void Call() => Play(call, .55f);
    public void Breach() => Play(breach, .69f);
    public void Impact() => Play(impact, .87f);
    void Play(AudioClip clip, float gain)
    {
        if (clip && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, 32, transform, gain);
    }

    public void Hide()
    {
        if (shadow)
        {
            shadow.enabled = body.enabled = fin.enabled = tail.enabled = false;
            imprint.enabled = breachDust.enabled = leftDust.enabled = rightDust.enabled = false;
        }
        fx?.Hide();
    }
    void OnDestroy() => fx?.Dispose();
}
