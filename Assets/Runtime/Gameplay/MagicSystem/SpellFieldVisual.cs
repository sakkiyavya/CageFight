using UnityEngine;
using static SpellVfxMesh;

/// <summary>The spell controllers send presentation cues at their existing gameplay events.</summary>
public sealed class SpellFieldVisual : MonoBehaviour
{
    enum Style { Statue, Cheese, Ice, Energy, Mine }
    [SerializeField] Style style;
    [SerializeField] Material material;

    SpellVfxMesh fx;
    Vector3 center;
    float radius, start, pulseAt, exitAt, nextFrame;
    bool active;

    public void Begin(Vector3 position, float range)
    {
        if (!material) return;
        if (fx == null)
        {
            var body = GetComponent<SpriteRenderer>();
            if (!body) body = GetComponentInChildren<SpriteRenderer>(true);
            fx = new SpellVfxMesh(transform, material, body);
        }
        center = position;
        radius = range;
        start = Time.time;
        pulseAt = exitAt = float.NegativeInfinity;
        nextFrame = 0;
        active = true;
    }

    public void Pulse() { pulseAt = Time.time; nextFrame = 0; }
    public void Fade() { exitAt = Time.time; }

    void LateUpdate()
    {
        if (!active || Time.deltaTime <= 0 || Time.time < nextFrame) return;
        nextFrame = Time.time + 1f / 30f;
        float age = Time.time - start;
        float beat = Time.time - pulseAt;
        float fade = Mathf.Clamp01(1 - (Time.time - exitAt) / .35f);
        if (fade <= 0) { fx.Hide(); active = false; return; }

        fx.Begin();
        switch (style)
        {
            case Style.Statue: Statue(age, beat, fade); break;
            case Style.Cheese: Cheese(beat, fade); break;
            case Style.Ice: Ice(age, beat, fade); break;
            case Style.Energy: Energy(age, beat, fade); break;
            case Style.Mine: Mine(age, beat, fade); break;
        }
        fx.Submit();
    }

    Vector3 Ground(float angle, float distance)
    {
        Vector3 d = Dir(angle);
        d.y *= .48f;
        return center + d * distance;
    }

    void Statue(float age, float beat, float fade)
    {
        Color electric = new Color(.36f, .72f, 1f);
        float surge = Mathf.Clamp01(1 - beat / .24f);
        Vector3 crown = center + Vector3.up * 1.5f;
        fx.Glow(crown, .65f + surge * .35f, .6f, Alpha(electric, (.33f + surge * .43f) * fade));
        for (int i = 0; i < 3; i++)
        {
            float angle = i * 2.0944f + age * 1.2f;
            fx.Ring(center, radius * (.77f + .12f * surge), .11f, .48f,
                Alpha(electric, (.46f + .42f * surge) * fade), angle, 1.34f, 10);
            if (surge < .02f) continue;
            Vector3 endpoint = Ground(angle + .58f, radius);
            float seed = Mathf.Floor(age * 19) + i * 7;
            fx.Lightning(crown, endpoint, .21f, .085f, seed, Alpha(electric, surge * .66f * fade));
            fx.Lightning(crown, endpoint, .21f, .026f, seed, Alpha(Color.white, surge * fade));
            fx.Glow(endpoint, .52f, .24f, Alpha(electric, surge * .75f * fade));
        }
    }

    void Cheese(float beat, float fade)
    {
        float t = Mathf.Clamp01(beat / .78f);
        float alpha = (1 - t) * fade;
        if (alpha <= .01f) return;
        Color gold = new Color(1f, .68f, .22f);
        float wave = 1 - Mathf.Pow(1 - t, 3);
        fx.Glow(center, radius * .93f, radius * .45f, Alpha(gold, .52f * alpha));
        fx.Ring(center, radius * (.24f + .79f * wave), .16f, .48f, Alpha(gold, alpha));
        for (int i = 0; i < 12; i++)
        {
            float angle = i * 2.39996f + t;
            Vector3 foot = Ground(angle, radius * (.36f + .18f * (i % 4)));
            Vector3 rise = Vector3.up * (t * (1.15f + .13f * (i % 5)));
            fx.Strip(foot + rise * .3f, foot + rise + Vector3.up * .6f, .088f, 0,
                Alpha(gold, alpha * .25f), Alpha(gold, alpha));
            fx.Crystal(foot + rise, Vector3.up, .22f + .12f * (i % 3), .10f, Alpha(gold, alpha));
        }
    }

    void Ice(float age, float beat, float fade)
    {
        Color ice = new Color(.26f, .81f, 1f);
        float growth = 1 - Mathf.Pow(1 - Mathf.Clamp01(age * 5), 3);
        float crest = Mathf.Clamp01(1 - beat / .27f);
        fx.Glow(center, radius, radius * .53f, Alpha(ice, (.35f + crest * .27f) * fade));
        for (int i = 0; i < 12; i++)
        {
            float a = i * 2.39996f;
            Vector3 tip = Ground(a, radius * (.62f + (i % 3) * .15f));
            Vector3 axis = (Vector3.up + Dir(a) * .42f).normalized;
            fx.Crystal(tip, axis, growth * (.39f + .16f * (i % 4) + crest * .26f),
                .13f, Alpha(ice, (.69f + crest * .26f) * fade));
            Vector3 branch = Vector3.Lerp(center, tip, .62f);
            fx.Lightning(center, branch, .07f, .018f, i * 12, Alpha(ice, (.22f + crest * .28f) * fade));
        }
        if (crest > .02f)
            fx.Ring(center, radius * (.39f + .65f * (1 - crest)), .13f, .48f, Alpha(ice, crest * .75f * fade));
    }

    void Energy(float age, float beat, float fade)
    {
        Color violet = new Color(.66f, .30f, 1f);
        Vector3 focus = center + Vector3.up * .55f;
        if (float.IsNegativeInfinity(pulseAt))
        {
            float pull = Mathf.Lerp(.96f, .32f, Mathf.Clamp01(age * 1.1f));
            fx.Glow(focus, .78f, .8f, Alpha(violet, .64f * fade));
            for (int i = 0; i < 4; i++)
            {
                float a = age * 3 + i * 1.5708f;
                fx.Ring(focus, radius * pull, .12f, .64f, Alpha(violet, .74f * fade), a, 1.13f, 10);
                Vector3 from = focus + Dir(a) * radius * pull;
                fx.Strip(from, focus + Dir(a + .7f) * .24f, .11f, .01f,
                    Alpha(violet, .07f), Alpha(Color.white, .83f * fade));
            }
            return;
        }

        float t = Mathf.Clamp01(beat / .63f);
        float burst = (1 - t) * fade;
        if (burst < .02f) return;
        float reach = 1 - Mathf.Pow(1 - t, 3);
        fx.Glow(focus, .85f + reach * 1.3f, .85f, Alpha(violet, burst));
        fx.Ring(center, radius * (.19f + reach * .96f), .22f, .56f, Alpha(violet, burst));
        for (int i = 0; i < 14; i++)
        {
            Vector3 d = Dir(i * 2.39996f);
            Vector3 point = focus + d * (radius * reach);
            fx.Crystal(point, d, .35f + (i % 4) * .17f, .09f, Alpha(violet, burst));
        }
    }

    void Mine(float age, float beat, float fade)
    {
        Color green = new Color(.31f, 1f, .67f);
        float pulse = Mathf.Clamp01(1 - beat / .38f);
        float growth = Mathf.Clamp01(age * 4);
        fx.Glow(center, radius * .75f, radius * .4f, Alpha(green, (.26f + pulse * .38f) * fade));
        for (int i = 0; i < 9; i++)
        {
            float angle = i * 2.39996f;
            Vector3 end = Ground(angle, radius * (.51f + .13f * (i % 4)) * growth);
            Vector3 fork = Vector3.Lerp(center, end, .57f);
            fx.Lightning(center, end, .21f, .023f + pulse * .038f, i * 5,
                Alpha(green, (.28f + pulse * .60f) * fade));
            fx.Strip(fork, Ground(angle + .23f, radius * .78f * growth), .028f, 0,
                Alpha(green, (.32f + pulse * .52f) * fade), Alpha(green, 0));
            Vector3 axis = (Vector3.up + Dir(angle) * .58f).normalized;
            fx.Crystal(end, axis, growth * (.29f + .19f * (i % 3) + pulse * .33f), .12f,
                Alpha(green, (.57f + pulse * .35f) * fade));
        }
    }

    void OnDisable() { active = false; fx?.Hide(); }
    void OnDestroy() => fx?.Dispose();
}
