using UnityEngine;
using static SpellVfxMesh;

/// <summary>Fuses, smoke and blast debris for the brothers' ore projectile.</summary>
public sealed class BOOMBroAttackVisual : MonoBehaviour
{
    [SerializeField] Material material;
    static readonly Color Amber = new Color(1f, .48f, .15f);
    static readonly Color Hot = new Color(1f, .87f, .52f);
    static readonly Color Smoke = new Color(.24f, .18f, .22f);

    SpellVfxMesh fx;
    Vector3 origin, destination, blast;
    float start, impact, detonation, radius, nextFrame, height, progress;
    bool active, landed, fired;

    public void Launch(SpriteRenderer sprite, Vector3 from, Vector3 to, float arcHeight, float range)
    {
        if (!material || !sprite) return;
        if (fx == null) fx = new SpellVfxMesh(transform, material, sprite);
        origin = from;
        destination = to;
        height = arcHeight;
        progress = 0f;
        radius = range;
        start = Time.time;
        nextFrame = 0;
        active = true;
        landed = fired = false;
    }

    public void SetFlightProgress(float value) => progress = value;

    public void Impact(Vector3 position)
    {
        blast = position;
        impact = Time.time;
        landed = true;
        nextFrame = 0;
    }

    public void Detonate()
    {
        detonation = Time.time;
        fired = true;
        nextFrame = 0;
    }

    void LateUpdate()
    {
        if (!active || Time.deltaTime <= 0 || Time.time < nextFrame) return;
        nextFrame = Time.time + 1f / 30f;
        fx.Begin();
        if (fired) DrawBlast(Time.time - detonation);
        else if (landed) DrawFuse(blast, Time.time - impact);
        else DrawFlight(Time.time - start);
        fx.Submit();
    }

    void DrawFlight(float age)
    {
        Vector3 head = transform.position;
        float tail = Mathf.Min(progress, 1.2f / Mathf.Max(.01f, Vector2.Distance(origin, destination)));
        Vector3 direction = (destination - origin).normalized;
        for (int i = 6; i >= 1; i--)
        {
            float t = i / 7f;
            float sample = progress - tail * t;
            Vector3 point = Vector3.Lerp(origin, destination, sample) +
                            Vector3.up * (4f * height * sample * (1f - sample) + .20f * t);
            fx.Glow(point, .13f + .15f * t, .09f + .19f * t, Alpha(Smoke, (1 - t) * .56f));
            if (i % 2 == 0)
                fx.Strip(point, point - direction * .18f, .028f, 0,
                    Alpha(Hot, (1 - t) * .84f), Alpha(Amber, 0));
        }
        DrawFuse(head + Vector3.up * .20f, age);
    }

    void DrawFuse(Vector3 point, float age)
    {
        float tick = .38f + .62f * Mathf.Pow(.5f + .5f * Mathf.Sin(age * 34), 2);
        fx.Glow(point, .34f, .29f, Alpha(Amber, tick * .77f));
        for (int i = 0; i < 3; i++)
        {
            Vector3 tip = point + Dir(i * 2.0944f + age * 5) * (.12f + tick * .21f);
            fx.Strip(point, tip, .032f, 0, Alpha(Hot, tick), Alpha(Amber, 0));
        }
    }

    void DrawBlast(float age)
    {
        float t = Mathf.Clamp01(age / .74f);
        if (t >= 1) return;
        float fade = 1 - t;
        float spread = 1 - fade * fade * fade;
        float flash = Mathf.Clamp01(1 - age / .23f);
        fx.Glow(blast, .55f + 1.2f * spread, .46f + spread, Alpha(Amber, .87f * flash));
        fx.Glow(blast + Vector3.up * .23f, .45f, .48f, Alpha(Hot, flash));
        fx.Ring(blast, radius * (.18f + .92f * spread), .12f, .49f, Alpha(Amber, fade * fade));
        for (int i = 0; i < 12; i++)
        {
            Vector3 ray = Dir(i * 2.39996f);
            Vector3 velocity = new Vector3(ray.x * (2.3f + .48f * (i % 4)), ray.y * 1.1f + 2.5f);
            Vector3 point = blast + velocity * age + Vector3.down * (age * age * 3.1f);
            fx.Strip(point, point - velocity.normalized * (.18f + .28f * fade), .047f * fade, 0,
                Alpha(Hot, fade), Alpha(Amber, 0));
            if (i % 2 == 0)
            {
                Vector3 smoke = blast + ray * (.28f + 1.05f * spread) + Vector3.up * (age * 1.1f);
                fx.Glow(smoke, .27f + .42f * t, .20f + .52f * t, Alpha(Smoke, fade * .59f));
            }
        }
    }

    void OnDisable() { active = false; fx?.Hide(); }
    void OnDestroy() => fx?.Dispose();
}
