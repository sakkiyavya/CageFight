using UnityEngine;
using static SpellVfxMesh;

public sealed class BrickSlamVisual : MonoBehaviour, IGroundImpactVisual
{
    public float AftermathDuration => SettleTime;
    internal const float SettleTime = .77f;
    const float BrickWidth = 4.2f;
    const float PaintedWidth = .76f;
    static readonly Vector2 ContactOffset = new Vector2(.32f, -.35f);
    static readonly Color Dust = new Color(.88f, .72f, .47f);
    static readonly Color Dirt = new Color(.32f, .21f, .13f);

    [SerializeField] Sprite brickSprite, dustSprite;
    [SerializeField] Material spriteMaterial, effectMaterial;
    [SerializeField] AudioClip impactSound;

    SpriteRenderer brick, leftDust, rightDust;
    SpellVfxMesh marks, debris;

    void Awake()
    {
        brick = MakeSprite("Red brick", brickSprite, 6);
        leftDust = MakeSprite("Left dust", dustSprite, 7);
        rightDust = MakeSprite("Right dust", dustSprite, 7);
        marks = new SpellVfxMesh(transform, effectMaterial, brick, -7);
        debris = new SpellVfxMesh(transform, effectMaterial, brick, 2);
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

    public void Flight(float t, int direction, float radius)
    {
        Vector3 ground = transform.position;
        float fall = t * t;
        Vector3 corner = ground + new Vector3(-direction * 3.3f * (1f - t), 3.7f * (1f - fall));
        float angle = Mathf.Lerp(148f, -31f, Mathf.SmoothStep(0f, 1f, t));
        PlaceBrick(corner, angle, direction, Mathf.Clamp01(t * 10f));

        marks.Begin();
        marks.Glow(ground, radius * .68f, radius * .28f, Alpha(Dirt, .23f + .28f * t));
        marks.Submit();

        debris.Begin();
        Vector3 trailing = new Vector3(-direction, .73f).normalized;
        for (int i = 0; i < 3; i++)
        {
            Vector3 head = brick.transform.position + trailing * (.9f + i * .2f) + Vector3.up * (i * .25f);
            debris.Strip(head, head + trailing * (.45f + i * .27f), .036f, 0f,
                Alpha(Dirt, .68f * t), Color.clear);
        }
        debris.Submit();
    }

    public void Land(float age, int direction, float radius)
    {
        Vector3 ground = transform.position;
        float settle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.07f, .29f, age));
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.36f, SettleTime, age));
        PlaceBrick(ground, Mathf.Lerp(-31f, -17f, settle), direction, fade);

        float spread = Mathf.Clamp01(age / .44f);
        float travel = 1f - (1f - spread) * (1f - spread);
        float dustAlpha = (1f - Mathf.InverseLerp(.08f, .49f, age)) * .9f;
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
        for (int i = 0; i < 9; i++)
        {
            int outward = i % 2 == 0 ? 1 : -1;
            float reach = radius * (.36f + .14f * (i % 5));
            Vector3 chip = ground + new Vector3(outward * reach * air,
                4f * air * (1f - air) * (.28f + (i % 4) * .17f));
            debris.Crystal(chip, Dir(i * 2.4f + air * 5.5f), .13f + i % 3 * .04f, .06f,
                Alpha(Dirt, 1f - air * air));
        }
        debris.Submit();
    }

    void PlaceBrick(Vector3 corner, float angle, int direction, float alpha)
    {
        Bounds bounds = brick.sprite.bounds;
        float scale = BrickWidth / (bounds.size.x * PaintedWidth);
        Quaternion rotation = Quaternion.Euler(0f, 0f, angle * direction);
        Vector3 contact = new Vector3(bounds.size.x * ContactOffset.x * direction, bounds.size.y * ContactOffset.y);
        brick.transform.SetPositionAndRotation(corner - rotation * (contact * scale), rotation);
        brick.transform.localScale = Vector3.one * scale;
        brick.flipX = direction < 0;
        brick.color = Alpha(Color.white, alpha);
        brick.enabled = alpha > .01f;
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
            AudioManager.Instance.PlayEffectClip(impactSound, 32, transform, .86f);
    }

    public void Hide()
    {
        brick.enabled = leftDust.enabled = rightDust.enabled = false;
        marks.Hide();
        debris.Hide();
    }

    void OnDestroy()
    {
        marks?.Dispose();
        debris?.Dispose();
    }
}
