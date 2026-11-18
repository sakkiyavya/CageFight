using UnityEngine;

/// <summary>Card and dice presentation, triggered by the existing attack event. No combat mutations.</summary>
public sealed class TabletopAttackFeedback : MonoBehaviour
{
    public enum Style { Card, Dice, IronShot, Barrel }
    public Style style;
    public Transform shootPoint;
    public ParticleSystem chips;
    public LineRenderer releaseArc;
    public AudioClip releaseSound, impactSound;
    public float volume = .25f;
    GameObjectProperty prop;
    SpriteRenderer sprite;
    float released = -100, nextImpactSound;
    public int Releases { get; private set; }
    public int Impacts { get; private set; }
    public int Sounds { get; private set; }
    void Awake()
    {
        prop = GetComponent<GameObjectProperty>(); sprite = GetComponent<SpriteRenderer>();
        if (chips)
        {
            var main = chips.main;
            main.startColor = style == Style.Card ? new Color(.82f, .78f, .64f) : new Color(.89f, .75f, .50f);
            main.gravityModifier = style == Style.Card ? .08f : .45f;
            chips.GetComponent<ParticleSystemRenderer>().lengthScale = style == Style.Card ? 4 : 1.5f;
        }
    }
    void OnEnable() { prop.OnAtt += Released; released = -100; Releases = Impacts = Sounds = 0; nextImpactSound = 0; }
    void OnDisable()
    {
        prop.OnAtt -= Released;
        if (chips) chips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (releaseArc) releaseArc.enabled = false;
    }
    void Released()
    {
        released = Time.time; Releases++;
        if (style == Style.IronShot || style == Style.Barrel) Impact(shootPoint.position, prop.isFacingLeft ? Vector2.right : Vector2.left, true);
        Play(releaseSound, volume, 1 + Mathf.Sin(Time.time * 17) * .04f);
    }
    bool IsCannon => style == Style.IronShot || style == Style.Barrel;
    void LateUpdate()
    {
        if (Time.deltaTime <= 0 || !releaseArc || !shootPoint) return;
        float t = (Time.time - released) / .12f;
        releaseArc.enabled = t >= 0 && t < 1;
        if (!releaseArc.enabled) return;
        releaseArc.sortingLayerID = sprite.sortingLayerID; releaseArc.sortingOrder = sprite.sortingOrder + 3;
        float opacity = IsCannon ? (1 - t) * (1 - t) : 1 - t;
        releaseArc.startColor = releaseArc.endColor = new Color(.82f, .77f, .61f, opacity * .38f);
        float facing = prop.isFacingLeft ? -1 : 1;
        for (int i = 0; i < 9; i++)
        {
            float a = Mathf.Lerp(-1.15f, 1.15f, i / 8f);
            releaseArc.SetPosition(i, shootPoint.position + new Vector3((Mathf.Cos(a) * .18f + t * .22f) * facing, Mathf.Sin(a) * .22f, 0));
        }
    }
    public void Impact(Vector3 position, Vector2 heading, bool muzzle = false)
    {
        if (!isActiveAndEnabled || !chips) return;
        if (!muzzle) Impacts++;
        var renderer = chips.GetComponent<ParticleSystemRenderer>();
        renderer.sortingLayerID = sprite.sortingLayerID; renderer.sortingOrder = sprite.sortingOrder + 6;
        int count = muzzle ? 3 : style == Style.IronShot ? 8 : style == Style.Card ? 3 : 6;
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = Quaternion.Euler(0, 0, style == Style.Card ? -20 + i * 20 : -80 + i * 32) * (Vector3)(-heading.normalized);
            if (IsCannon)
            {
                // Dust leaves the muzzle forward. Chips scatter back from the contact surface.
                float halfAngle = muzzle ? 24f : 60f;
                float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (count - 1f));
                Vector2 axis = muzzle ? heading : -heading;
                direction = Quaternion.Euler(0, 0, angle) * (Vector3)axis.normalized;
            }
            chips.Emit(new ParticleSystem.EmitParams { position = position, velocity = direction * (1.15f + i * .2f),
                startSize = style == Style.Card ? .04f : .065f + i * .006f, startLifetime = style == Style.Card ? .16f + i * .02f : .23f + i * .02f,
                rotation = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg }, 1);
        }
        if (!muzzle && Time.time >= nextImpactSound) { nextImpactSound = Time.time + .09f; Play(impactSound, volume * .65f, 1); }
    }
    void Play(AudioClip clip, float gain, float pitch)
    {
        if (clip && AudioManager.Instance && AudioManager.Instance.PlayEffectClip(clip, 100, transform, gain, pitch)) Sounds++;
    }
}




