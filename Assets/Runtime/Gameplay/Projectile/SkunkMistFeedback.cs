using UnityEngine;

// Each shooter reuses a small set of wisps across all its green-fog shots.
public sealed class SkunkMistFeedback : MonoBehaviour
{
    const int Capacity = 24;
    readonly SpriteRenderer[] wisps = new SpriteRenderer[Capacity];
    readonly Vector2[] velocities = new Vector2[Capacity];
    readonly float[] ages = new float[Capacity], lives = new float[Capacity], sizes = new float[Capacity];
    readonly Color[] tints = new Color[Capacity];
    int cursor;
    float nextBloom;

    public void Puff(SpriteRenderer fog, Vector3 point, Vector2 drift, float size, float life, Color tint)
    {
        if (!isActiveAndEnabled || !fog || !fog.sprite) return;
        int i = cursor++ % Capacity;
        var w = wisps[i];
        if (!w)
        {
            w = new GameObject("Mist wisp").AddComponent<SpriteRenderer>();
            wisps[i] = w;
        }
        w.sprite = fog.sprite;
        w.sharedMaterial = fog.sharedMaterial;
        w.sortingLayerID = fog.sortingLayerID;
        w.sortingOrder = fog.sortingOrder - 1;
        w.transform.SetPositionAndRotation(point, Quaternion.Euler(0, 0, i * 47f));
        sizes[i] = size * .8f / Mathf.Max(.01f, fog.sprite.bounds.size.x);
        velocities[i] = drift;
        ages[i] = 0;
        lives[i] = life;
        tints[i] = tint;
        w.transform.localScale = Vector3.one * sizes[i];
        w.color = tint;
        w.enabled = true;
    }

    public void Bloom(SpriteRenderer fog, Vector3 point)
    {
        if (Time.time < nextBloom) return;
        nextBloom = Time.time + .14f;
        for (int i = 0; i < 5; i++)
        {
            float angle = (i * 72 + 18) * Mathf.Deg2Rad;
            var drift = new Vector2(Mathf.Cos(angle) * .9f, Mathf.Sin(angle) * .5f + .3f);
            Puff(fog, point, drift, .25f, .43f, new Color(.74f, .88f, .54f, .56f));
        }
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        for (int i = 0; i < Capacity; i++)
        {
            var w = wisps[i];
            if (!w || !w.enabled) continue;
            ages[i] += dt;
            float t = Mathf.Clamp01(ages[i] / lives[i]);
            w.transform.position += (Vector3)velocities[i] * dt;
            w.transform.localScale = Vector3.one * (sizes[i] * (1 + t * .85f));
            Color c = tints[i];
            c.a *= 1 - t;
            w.color = c;
            w.enabled = t < 1;
        }
    }

    void OnDisable()
    {
        nextBloom = 0;
        foreach (var w in wisps) if (w) w.enabled = false;
    }

    void OnDestroy()
    {
        foreach (var w in wisps) if (w) Destroy(w.gameObject);
    }
}
