using UnityEngine;
using static SpellVfxMesh;

public sealed class BrickSlamVisual : MonoBehaviour, IGroundImpactVisual
{
    public float AftermathDuration => SettleTime;
    internal const float SettleTime = .54f;
    const float BrickWidth = 1.15f;
    const float PaintedWidth = .76f;
    static readonly Vector2 ContactOffset = new Vector2(.32f, -.35f);
    static readonly Color Dust = new Color(.88f, .72f, .47f);
    static readonly Color Dirt = new Color(.32f, .21f, .13f);

    // Shared jagged seams tile the intact brick at the instant of impact.
    static readonly Vector2[] CutPoints = {
        new Vector2(0, 0), new Vector2(.31f, 0), new Vector2(.66f, 0), new Vector2(1, 0),
        new Vector2(0, .47f), new Vector2(.38f, .57f), new Vector2(.59f, .42f), new Vector2(1, .53f),
        new Vector2(0, 1), new Vector2(.28f, 1), new Vector2(.73f, 1), new Vector2(1, 1)
    };
    readonly Vector3[] cutPositions = new Vector3[CutPoints.Length];
    readonly Vector2[] cutUV = new Vector2[CutPoints.Length];

    [SerializeField] Sprite brickSprite, dustSprite;
    [SerializeField] Material spriteMaterial, effectMaterial;
    [SerializeField] AudioClip impactSound;

    SpriteRenderer brick, leftDust, rightDust;
    Vector3 throwOrigin;
    float arcHeight;
    SpellVfxMesh marks, debris, fragments;

    void Awake()
    {
        brick = MakeSprite("Red brick", brickSprite, 6);
        leftDust = MakeSprite("Left dust", dustSprite, 7);
        rightDust = MakeSprite("Right dust", dustSprite, 7);
        marks = new SpellVfxMesh(transform, effectMaterial, brick, -7);
        debris = new SpellVfxMesh(transform, effectMaterial, brick, 2);
        fragments = new SpellVfxMesh(transform, spriteMaterial, brick, 3, initialCapacity: 36, indexBudget: 36);
        var properties = new MaterialPropertyBlock();
        properties.SetTexture("_MainTex", brickSprite.texture);
        fragments.SetProperties(properties);
        Vector4 uv = UnityEngine.Sprites.DataUtility.GetOuterUV(brickSprite);
        for (int i = 0; i < CutPoints.Length; i++)
            cutUV[i] = new Vector2(Mathf.Lerp(uv.x, uv.z, CutPoints[i].x), Mathf.Lerp(uv.y, uv.w, CutPoints[i].y));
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

    internal void SetThrow(Vector3 origin, float height)
    {
        throwOrigin = origin;
        arcHeight = height;
    }

    public void Flight(float t, int direction, float radius)
    {
        Vector3 ground = transform.position;
        Vector3 point = EngineerSpellCaster.ArcPoint(throwOrigin, ground, arcHeight, t);
        float angle = Mathf.Lerp(148f, -31f, Mathf.SmoothStep(0f, 1f, t));
        PlaceBrick(point, angle, direction, t);

        marks.Begin();
        marks.Glow(ground, radius * .68f, radius * .28f, Alpha(Dirt, .23f + .28f * t));
        marks.Submit();

        debris.Begin();
        Vector3 trailing = (throwOrigin - ground - Vector3.up * (4f * arcHeight * (1f - 2f * t))).normalized;
        for (int i = 0; i < 3; i++)
        {
            Vector3 head = brick.transform.position + trailing * (.34f + i * .06f) + Vector3.up * ((i - 1) * .1f);
            debris.Strip(head, head + trailing * (.20f + i * .08f), .022f, 0f,
                Alpha(Dirt, .68f * t), Color.clear);
        }
        debris.Submit();
    }

    public void Land(float age, int direction, float radius)
    {
        Vector3 ground = transform.position;
        if (brick.enabled || age == 0f)
            CaptureImpactPose(ground, direction);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.31f, SettleTime, age));
        DrawFragments(age, direction, fade);

        float spread = Mathf.Clamp01(age / .44f);
        float travel = 1f - (1f - spread) * (1f - spread);
        float dustAlpha = (1f - Mathf.InverseLerp(.08f, .37f, age)) * .60f;
        PlaceDust(leftDust, ground, -1, radius, travel, dustAlpha);
        PlaceDust(rightDust, ground, 1, radius, travel, dustAlpha);

        marks.Begin();
        for (int i = 0; i < 5; i++)
        {
            Vector3 end = ground + new Vector3((i - 2) * radius * .34f, -.13f - (i % 3) * .12f);
            marks.Lightning(ground, end, .10f, .026f, i, Alpha(Dirt, .85f * fade), 4);
        }
        marks.Submit();

        debris.Begin();
        float air = Mathf.Clamp01(.08f + age / .45f);
        for (int i = 0; i < 6; i++)
        {
            int outward = i % 2 == 0 ? 1 : -1;
            float reach = radius * (.36f + .14f * (i % 5));
            Vector3 chip = ground + new Vector3(outward * reach * air,
                4f * air * (1f - air) * (.16f + (i % 4) * .08f));
            debris.Crystal(chip, Dir(i * 2.4f + air * 5.5f), .05f + i % 3 * .02f, .034f,
                Alpha(Dirt, 1f - air * air));
        }
        debris.Submit();
    }

    void CaptureImpactPose(Vector3 ground, int direction)
    {
        PlaceBrick(ground, -31f, direction, 1f);
        Bounds bounds = brickSprite.bounds;
        for (int i = 0; i < CutPoints.Length; i++)
        {
            Vector2 p = CutPoints[i];
            cutPositions[i] = brick.transform.TransformPoint(new Vector3(
                direction * Mathf.Lerp(bounds.min.x, bounds.max.x, p.x),
                Mathf.Lerp(bounds.min.y, bounds.max.y, p.y)));
        }
        brick.enabled = false;
    }

    void DrawFragments(float age, int direction, float fade)
    {
        float t = Mathf.Clamp01(age / .38f);
        float travel = t * (2f - t);
        fragments.Begin();
        for (int row = 0; row < 2; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                int a = row * 4 + col, b = a + 4, c = b + 1, d = a + 1;
                Vector3 pivot = (cutPositions[a] + cutPositions[b] + cutPositions[c] + cutPositions[d]) * .25f;
                float outward = direction * ((col - 1) * .57f + (row == 0 ? -.10f : .18f));
                float hop = 4f * t * (1f - t) * (.24f + row * .21f + col * .04f);
                Vector3 center = pivot + new Vector3(outward * travel, hop - (pivot.y - transform.position.y) * t * t);
                Quaternion spin = Quaternion.Euler(0f, 0f, (outward * -120f + direction * 20f) * travel);
                fragments.TexturedQuad(center + spin * (cutPositions[a] - pivot), center + spin * (cutPositions[b] - pivot),
                    center + spin * (cutPositions[c] - pivot), center + spin * (cutPositions[d] - pivot),
                    cutUV[a], cutUV[b], cutUV[c], cutUV[d], Alpha(Color.white, fade));
            }
        }
        fragments.Submit();
    }

    void PlaceBrick(Vector3 point, float angle, int direction, float contactWeight)
    {
        Bounds bounds = brick.sprite.bounds;
        float scale = BrickWidth / (bounds.size.x * PaintedWidth);
        Quaternion rotation = Quaternion.Euler(0f, 0f, angle * direction);
        Vector3 contact = new Vector3(bounds.size.x * ContactOffset.x * direction, bounds.size.y * ContactOffset.y);
        brick.transform.SetPositionAndRotation(point - rotation * (contact * scale * contactWeight), rotation);
        brick.transform.localScale = Vector3.one * scale;
        brick.flipX = direction < 0;
        brick.color = Color.white;
        brick.enabled = true;
    }

    static void PlaceDust(SpriteRenderer layer, Vector3 ground, int direction, float radius, float travel, float alpha)
    {
        float scale = radius * Mathf.Lerp(.40f, 1.22f, travel) / layer.sprite.bounds.size.x;
        layer.transform.position = ground + new Vector3(direction * radius * (.13f + .46f * travel), .12f + .08f * travel);
        layer.transform.localScale = new Vector3(scale, scale * .57f, 1f);
        layer.flipX = direction < 0;
        layer.color = Alpha(Dust, alpha);
        layer.enabled = alpha > .01f;
    }

    public void PlayImpact()
    {
        if (impactSound && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(impactSound, 32, transform, .65f);
    }

    public void Hide()
    {
        brick.enabled = leftDust.enabled = rightDust.enabled = false;
        marks.Hide();
        debris.Hide();
        fragments.Hide();
    }

    void OnDestroy()
    {
        marks?.Dispose();
        debris?.Dispose();
        fragments?.Dispose();
    }
}
