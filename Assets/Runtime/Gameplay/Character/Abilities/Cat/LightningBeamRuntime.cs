using System;
using UnityEngine;
using static SpellVfxMesh;

internal sealed class LightningBeamRuntime : MonoBehaviour
{
    private const float ArcEnd = .55f;
    private static readonly Color Azure = new Color(.21f, .59f, 1f);
    private static readonly Color Cyan = new Color(.36f, .86f, 1f);
    private static readonly Color Ice = new Color(.89f, .98f, 1f);

    [SerializeField] private Material lightningMaterial;

    private SpellVfxMesh mesh;
    private GameObjectProperty target;
    private int targetVersion;
    private Vector3 origin, contact, contactOffset, sparkOrigin;
    private float started, lifetime, seed;
    private int casts;
    private bool showMuzzle;
    private Action<LightningBeamRuntime> onDisabled;

    private void Awake()
    {
        // Previously published bundles can still supply a sprite renderer.
        var legacyRenderer = GetComponent<SpriteRenderer>();
        Material material = lightningMaterial ? lightningMaterial :
            legacyRenderer ? legacyRenderer.sharedMaterial : null;
        if (!material) material = CatAttackArt.Ink;
        if (legacyRenderer && material) legacyRenderer.enabled = false;
        if (material) mesh = CatAttackArt.Create(transform, material, legacyRenderer, 4);
    }

    public bool Show(Vector3 start, GameObjectProperty hit, int hitVersion, Vector3 hitPoint,
        Vector3 hitOffset, float duration, bool muzzle, Action<LightningBeamRuntime> releaseCallback)
    {
        if (mesh == null || (hitPoint - start).sqrMagnitude < .0025f) return false;

        origin = start;
        contact = sparkOrigin = hitPoint;
        contactOffset = hitOffset;
        target = hit;
        targetVersion = hitVersion;
        started = Time.time;
        lifetime = Mathf.Max(.01f, duration);
        seed = Mathf.Repeat(GetInstanceID() * .021f + ++casts * 2.39996f, Mathf.PI * 2f);
        showMuzzle = muzzle;
        onDisabled = releaseCallback;
        Draw(0f);
        return true;
    }

    private void LateUpdate()
    {
        if (onDisabled == null) return;

        float progress = (Time.time - started) / lifetime;
        if (progress >= 1f)
        {
            if (GameObjectPool.Instance) GameObjectPool.Instance.Release(gameObject);
            else gameObject.SetActive(false);
            return;
        }

        if (progress < ArcEnd && target && target.isActiveAndEnabled &&
            !target.isDead && target.SpawnVersion == targetVersion)
        {
            contact = target.transform.position + contactOffset;
        }

        Draw(progress);
    }

    private void OnDisable()
    {
        mesh?.Hide();
        target = null;
        var callback = onDisabled;
        onDisabled = null;
        callback?.Invoke(this);
    }

    private void OnDestroy() => mesh?.Dispose();

    private void Draw(float progress)
    {
        mesh.Begin();
        float arc = Fade(.16f, ArcEnd, progress);
        if (arc > 0f)
            DrawArc(progress, arc);

        DrawImpact(progress);
        if (showMuzzle)
            DrawMuzzle(progress);
        mesh.Submit();
    }

    private void DrawArc(float progress, float strength)
    {
        Vector3 delta = contact - origin;
        float distance = delta.magnitude;
        if (distance < .05f) return;
        float strike = Mathf.Floor(progress * 16f);
        float snap = Mathf.Sin(seed + strike * 2.36f);
        float band = Mathf.Min(distance * .28f, 1.28f) * (showMuzzle ? 1f : .76f);
        band *= (.52f + .48f * strength) * (snap < 0f ? -1f : 1f);
        Vector3 join = origin + delta * .19f;
        float spark = strength * (showMuzzle ? 1f : .7f);
        mesh.FeatheredStrip(origin, join, .07f * spark, .014f, Alpha(Cyan, spark));
        // The narrow end of the illustration starts at the palm, the forks open on contact.
        CatAttackArt.Ribbon(mesh, CatAttackArt.Mark.Lightning, origin, contact,
            band, Mathf.Min(.19f, distance * .06f), seed + strike * 1.9f,
            Alpha(Color.white, strength));
    }


    private void DrawMuzzle(float progress)
    {
        float flash = Fade(.025f, .28f, progress);
        mesh.Glow(origin, .32f, .27f, Alpha(Azure, flash * .74f));
        DrawFlare(origin, .20f, .032f, seed, flash);
    }

    private void DrawImpact(float progress)
    {
        float flash = Fade(.045f, .33f, progress);
        mesh.Glow(contact, .44f, .39f, Alpha(Azure, flash * .82f));
        mesh.Glow(contact, .16f, .20f, Alpha(Ice, flash));
        float bloom = Mathf.Lerp(.72f, 1.18f, Mathf.Sqrt(Mathf.Clamp01(progress * 7f)));
        CatAttackArt.Stamp(mesh, CatAttackArt.Mark.Break, contact, Dir(seed + .65f),
            bloom, bloom * .87f, Alpha(new Color(.88f, .97f, 1f), flash));

        // Residual charge crawls around each target after the main channel collapses.
        float residual = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.14f, .93f, progress));
        if (residual > .015f)
        {
            float beat = Mathf.Floor(progress * 11f);
            Vector3 axis = Dir(seed + beat * .87f);
            Vector3 side = new Vector3(-axis.y, axis.x);
            CatAttackArt.Ribbon(mesh, CatAttackArt.Mark.Lightning,
                contact - axis * .31f + side * .12f, contact + axis * .37f + side * .09f,
                .29f, .075f, beat + seed, Alpha(Color.white, residual * .90f));
        }

        float ripple = Fade(.06f, .43f, progress) * Mathf.InverseLerp(0f, .095f, progress);
        float radius = Mathf.Lerp(.19f, .58f, Mathf.Sqrt(progress));
        mesh.Ring(contact, radius, .027f, .81f, Alpha(Cyan, ripple * .73f), seed, 1.55f, 8);
        mesh.Ring(contact, radius, .023f, .81f, Alpha(Azure, ripple * .8f), seed + 2.65f, 1.25f, 7);

        float sparkFade = Fade(.24f, 1f, progress);
        for (int i = 0; i < 7; i++)
        {
            Vector3 direction = Dir(seed + i * 2.39996f);
            float travel = (.54f + (i % 3) * .23f) * Mathf.Sqrt(progress);
            Vector3 spark = sparkOrigin + direction * (.095f + travel) + Vector3.down * (.21f * progress * progress);
            float length = (.14f + (i % 2) * .065f) * Mathf.Lerp(.43f, 1f, sparkFade);
            mesh.Strip(spark - direction * length, spark, 0f, .019f * sparkFade,
                Alpha(Azure, 0f), Alpha(i % 3 == 0 ? Ice : Cyan, sparkFade));
        }
    }

    private void DrawFlare(Vector3 center, float length, float width, float angle, float strength)
    {
        for (int i = 0; i < 4; i++)
        {
            Vector3 ray = Dir(angle + i * Mathf.PI * .5f);
            mesh.Strip(center, center + ray * (length * (i % 2 == 0 ? 1f : .58f)),
                width * strength, 0f, Alpha(Ice, strength), Alpha(Azure, strength * .55f));
        }
    }

    private static float Fade(float start, float end, float progress) =>
        1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, progress));
}
