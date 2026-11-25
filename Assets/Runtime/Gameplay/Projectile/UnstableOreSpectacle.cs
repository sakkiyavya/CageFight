using UnityEngine;
using static SpellVfxMesh;

/// <summary>Crystal meteor visuals synchronized with flight, landing and the damage frame.</summary>
public sealed class UnstableOreSpectacle : MonoBehaviour
{
    [SerializeField] Material material;
    static readonly Color Ember = new Color(1f, .27f, .08f);
    static readonly Color Amber = new Color(1f, .65f, .16f);
    static readonly Color Core = new Color(1f, .93f, .72f);

    SpellVfxMesh fx;
    Vector3 origin, landing;
    float height, radius, flight, touchdownAt, burstAt, nextFrame;
    bool active, landed, exploded;

    public void Begin(Vector3 from, Vector3 to, float arcHeight, float area, SpriteRenderer body)
    {
        if (!material || !body) return;
        SpellImpactBatch.Prepare(material);
        if (fx == null) fx = new SpellVfxMesh(transform, material, body);
        origin = from;
        landing = to;
        height = arcHeight;
        radius = area;
        flight = nextFrame = 0;
        active = true;
        landed = exploded = false;
    }

    public void Flight(float progress) => flight = progress;
    public void Touchdown() { landed = true; touchdownAt = Time.time; nextFrame = 0; }
    public void Detonate() { exploded = true; burstAt = Time.time; nextFrame = 0; }

    void LateUpdate()
    {
        if (!active || Time.deltaTime <= 0 || Time.time < nextFrame) return;
        nextFrame = Time.time + 1f / 30f;
        fx.Begin();
        if (exploded && Time.time - burstAt >= .77f) { fx.Hide(); active = false; return; }
        if (exploded) Burst(Time.time - burstAt);
        else if (landed) Charge(Time.time - touchdownAt);
        else Meteor();
        fx.Submit();
    }

    Vector3 Path(float t) => Vector3.Lerp(origin, landing, t) + Vector3.up * (4 * height * t * (1 - t));

    void Meteor()
    {
        Vector3 head = Path(flight);
        fx.Glow(head, .63f, .62f, Alpha(Ember, .85f));
        Vector3 span = landing - origin;
        Vector3 cross = new Vector3(-span.y, span.x).normalized;
        if (cross.sqrMagnitude < .01f) cross = Vector3.right;
        float start = Mathf.Max(0, flight - .40f);
        for (int strand = 0; strand < 2; strand++)
        {
            Color tint = strand == 0 ? Ember : Amber;
            Vector3 previous = head;
            const int steps = 12;
            for (int i = 1; i <= steps; i++)
            {
                float u = i / (float)steps;
                float t = Mathf.Lerp(flight, start, u);
                float twist = Mathf.Sin(t * 32) * Mathf.Sin(u * Mathf.PI) * (strand == 0 ? .25f : -.25f);
                Vector3 point = Path(t) + cross * twist;
                float alpha = 1 - u;
                fx.Strip(previous, point, .14f * (alpha + 1f / steps), .14f * alpha,
                    Alpha(tint, alpha * .82f), Alpha(tint, alpha * .66f));
                fx.Strip(previous, point, .027f, .016f * alpha,
                    Alpha(Core, alpha * .9f), Alpha(Core, alpha * .58f));
                if (i % 4 == 0)
                    fx.Crystal(point + cross * (strand == 0 ? .15f : -.15f), Dir(t * 20),
                        .21f * alpha + .05f, .047f, Alpha(tint, alpha));
                previous = point;
            }
        }
        fx.Ring(landing, radius * (.34f + flight * .41f), .1f, .48f,
            Alpha(Ember, .38f + flight * .32f));
    }

    void Charge(float age)
    {
        float t = Mathf.Clamp01(age / .78f);
        float pull = 1 - t * t;
        float spin = age * (2.6f + 2.4f * t);
        fx.Glow(landing, .74f + t * .62f, .4f + t * .36f, Alpha(Ember, .57f + .30f * t));
        for (int i = 0; i < 4; i++)
        {
            float a = spin + i * 1.5708f;
            float size = radius * (.30f + pull * .63f);
            fx.Ring(landing, size, .12f, .48f, Alpha(i % 2 == 0 ? Ember : Amber, .8f), a, 1.15f, 10);
            Vector3 d = Dir(a);
            Vector3 rim = landing + new Vector3(d.x, d.y * .48f) * size;
            fx.Crystal(rim, (landing + Vector3.up * .45f - rim).normalized, .42f, .095f, Alpha(Core, .85f));
            fx.Lightning(rim, landing + Vector3.up * (.27f + t * .71f), .10f, .031f,
                Mathf.Floor(age * 20) + i * 5, Alpha(Amber, .28f + t * .60f));
        }
    }

    void Burst(float age)
    {
        float t = Mathf.Clamp01(age / .77f);
        if (t >= 1) return;
        float fade = (1 - t) * (1 - t);
        float reach = 1 - Mathf.Pow(1 - t, 3);
        fx.Glow(landing, .95f + 1.62f * reach, .7f + .55f * reach, Alpha(Ember, fade));
        fx.Ring(landing, radius * (.15f + 1.06f * reach), .22f * (1 - .5f * t), .48f, Alpha(Ember, fade));
        if (age > .075f)
        {
            float echo = Mathf.Clamp01((age - .075f) / .62f);
            fx.Ring(landing, radius * (.18f + .9f * (1 - Mathf.Pow(1 - echo, 2))), .10f, .48f,
                Alpha(Amber, (1 - echo) * .68f), steps: 24);
        }

        float flare = Mathf.Clamp01(1 - age / .35f);
        float height = 2.3f + reach * 2.3f;
        Vector3 tip = landing + Vector3.up * height;
        fx.Strip(landing, tip, .52f * flare, 0, Alpha(Ember, flare), Alpha(Amber, 0));
        fx.Crystal(landing, Vector3.up, height, .25f * flare, Alpha(Core, flare));
        for (int i = 0; i < 16; i++)
        {
            float a = i * 2.39996f;
            Vector3 d = Dir(a);
            Vector3 foot = landing + new Vector3(d.x, d.y * .56f) * (age * (2.7f + .61f * (i % 5)));
            foot += Vector3.up * (age * (2.3f + .21f * (i % 4)) - age * age * 3.5f);
            fx.Crystal(foot, Dir(a + age * 3), .32f + .12f * (i % 4), .09f,
                Alpha(i % 3 == 0 ? Amber : Ember, Mathf.Sqrt(fade)));
        }
    }

    void OnDisable() { active = false; fx?.Hide(); }
    void OnDestroy() => fx?.Dispose();
}
