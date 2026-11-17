using UnityEngine;

/// <summary>Scavenger stone presentation, triggered by the existing attack event. No combat mutations.</summary>
public sealed class ScavengerFeedback : MonoBehaviour
{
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
    void Awake() { prop = GetComponent<GameObjectProperty>(); sprite = GetComponent<SpriteRenderer>(); }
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
        Play(releaseSound, volume, 1 + Mathf.Sin(Time.time * 17) * .04f);
    }
    void LateUpdate()
    {
        if (Time.deltaTime <= 0 || !releaseArc || !shootPoint) return;
        float t = (Time.time - released) / .12f;
        releaseArc.enabled = t >= 0 && t < 1;
        if (!releaseArc.enabled) return;
        releaseArc.sortingLayerID = sprite.sortingLayerID; releaseArc.sortingOrder = sprite.sortingOrder + 3;
        releaseArc.startColor = releaseArc.endColor = new Color(.75f, .69f, .55f, (1 - t) * .4f);
        float facing = prop.isFacingLeft ? -1 : 1;
        for (int i = 0; i < 9; i++)
        {
            float a = Mathf.Lerp(-1.15f, 1.15f, i / 8f);
            releaseArc.SetPosition(i, shootPoint.position + new Vector3((Mathf.Cos(a) * .18f + t * .22f) * facing, Mathf.Sin(a) * .22f, 0));
        }
    }
    public void Impact(Vector3 position, Vector2 heading)
    {
        if (!isActiveAndEnabled || !chips) return;
        Impacts++;
        var renderer = chips.GetComponent<ParticleSystemRenderer>();
        renderer.sortingLayerID = sprite.sortingLayerID; renderer.sortingOrder = sprite.sortingOrder + 6;
        for (int i = 0; i < 7; i++)
        {
            Vector3 direction = Quaternion.Euler(0, 0, -85 + i * 28) * (Vector3)(-heading.normalized);
            chips.Emit(new ParticleSystem.EmitParams { position = position, velocity = direction * (1.15f + i * .2f),
                startSize = .07f + i * .007f, startLifetime = .20f + i * .025f,
                rotation = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg }, 1);
        }
        if (Time.time >= nextImpactSound) { nextImpactSound = Time.time + .09f; Play(impactSound, volume * .65f, 1); }
    }
    void Play(AudioClip clip, float gain, float pitch)
    {
        if (clip && AudioManager.Instance && AudioManager.Instance.PlayEffectClip(clip, 100, transform, gain, pitch)) Sounds++;
    }
}


