using UnityEngine;
using static SpellVfxMesh;

public sealed class MeteorFallVisual : MonoBehaviour, IGroundImpactVisual
{
    public float AftermathDuration => 1.8f;

    [SerializeField] Sprite projectileSprite, waveSprite, craterSprite;
    [SerializeField] Material spriteMaterial, debrisMaterial;
    [SerializeField] AudioClip impactSound;
    SpriteRenderer meteor, wave, crater;
    SpellVfxMesh shadow, debris;

    void Awake()
    {
        crater = Layer("Fractured ground", craterSprite, -1);
        wave = Layer("Flame wave", waveSprite, 5);
        meteor = Layer("Meteor and wake", projectileSprite, 6);
        shadow = new SpellVfxMesh(transform, debrisMaterial, crater, -1);
        debris = new SpellVfxMesh(transform, debrisMaterial, meteor, 1);
    }

    SpriteRenderer Layer(string label, Sprite sprite, int order)
    {
        var layer = new GameObject(label).AddComponent<SpriteRenderer>();
        layer.transform.SetParent(transform, false);
        layer.sprite = sprite;
        layer.sharedMaterial = spriteMaterial;
        layer.sortingLayerName = "OnMap";
        layer.sortingOrder = order;
        layer.enabled = false;
        return layer;
    }

    public void Flight(float progress, int direction, float radius)
    {
        float warning = Mathf.Clamp01(progress / .6f);
        shadow.Begin();
        shadow.Glow(transform.position, radius * Mathf.Lerp(.16f, .88f, warning),
            radius * Mathf.Lerp(.055f, .29f, warning), new Color(.10f, .055f, .04f, .76f * warning));
        shadow.Submit();

        float descent = Mathf.InverseLerp(.60f, 1f, progress);
        Vector3 nose = transform.position + new Vector3(-1f, .59f) * (radius * 2f * (1f - descent * descent));
        PlaceMeteor(nose, radius, Mathf.Clamp01(descent * 8f));
    }

    void PlaceMeteor(Vector3 nose, float radius, float opacity)
    {
        float scale = radius * 2.35f / meteor.sprite.bounds.size.x;
        // The painted contact point is at 91% across and 94% down the original frame.
        Vector3 anchor = Vector3.Scale(meteor.sprite.bounds.size, new Vector3(.41f, -.44f, 0f));
        meteor.transform.position = nose - anchor * scale;
        meteor.transform.localScale = Vector3.one * scale;
        meteor.color = Alpha(Color.white, opacity);
        meteor.enabled = opacity > .001f;
    }

    public void PlayImpact()
    {
        shadow.Hide();
        if (impactSound && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(impactSound, 40, transform, .98f, .88f);
        Camera camera = Camera.main;
        if (camera && camera.TryGetComponent<EngineerCameraFollow>(out var follow) && follow.isActiveAndEnabled)
            follow.KickOnImpact();
    }

    public void Land(float age, int direction, float radius)
    {
        Vector3 ground = transform.position;
        float sink = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.16f, .42f, age));
        PlaceMeteor(ground + new Vector3(.22f, -.17f) * sink, radius, 1f - sink);

        float spread = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / .26f), 3f);
        float flameAlpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.24f, .67f, age));
        GroundLayer(wave, radius * Mathf.Lerp(.34f, 2.38f, spread), .94f, Alpha(Color.white, flameAlpha));

        float cool = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.24f, 1.25f, age));
        Color charcoal = Color.Lerp(Color.white, new Color(.22f, .16f, .13f), cool);
        charcoal.a = 1f - Mathf.InverseLerp(1.18f, AftermathDuration, age);
        GroundLayer(crater, radius * Mathf.Lerp(1.06f, 1.80f, spread), 1.42f, charcoal);

        debris.Begin();
        float t = Mathf.Clamp01(age / .46f);
        if (t < 1f)
        {
            float flash = 1f - Mathf.Clamp01(age / .16f);
            debris.Glow(ground, radius * .28f, radius * .13f, new Color(1f, .79f, .32f, flash));
            for (int i = 0; i < 15; i++)
            {
                float side = (i & 1) == 0 ? 1f : -1f;
                float x = side * (.20f + .15f * (i % 5)) * radius * (.10f + t);
                float y = 4f * t * (1f - t) * radius * (.12f + .09f * (i % 4));
                Vector3 p = ground + new Vector3(x, y);
                debris.Crystal(p, Dir(i * 2.4f + side * t * 4f), .13f + .07f * (i % 3), .064f,
                    new Color(.36f, .20f, .12f, 1f - t * t));
            }
        }
        debris.Submit();
    }

    static void GroundLayer(SpriteRenderer layer, float width, float heightScale, Color tint)
    {
        float scale = width / layer.sprite.bounds.size.x;
        layer.transform.localScale = new Vector3(scale, scale * heightScale, 1f);
        layer.color = tint;
        layer.enabled = tint.a > .001f;
    }

    public void Hide()
    {
        meteor.enabled = wave.enabled = crater.enabled = false;
        shadow.Hide();
        debris.Hide();
    }

    void OnDestroy()
    {
        shadow?.Dispose();
        debris?.Dispose();
    }
}
