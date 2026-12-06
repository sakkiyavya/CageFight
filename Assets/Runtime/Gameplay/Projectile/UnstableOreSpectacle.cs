using UnityEngine;
using static SpellVfxMesh;

// One pooled mesh draws the painted stone, its moving iron plates and the blast cels.
public sealed class UnstableOreSpectacle : MonoBehaviour
{
    [SerializeField] Material material;

    const float SnapTime = .59f;
    const float RestWidth = 1.03f;
    const float BurstLife = .75f;
    const float AtlasSize = 512f;
    static readonly Rect Stone = new Rect(2, 2, 180, 188);
    static readonly Rect Fissures = new Rect(186, 2, 180, 188);
    static readonly Rect LeftPlate = new Rect(370, 2, 96, 77);
    static readonly Rect RightPlate = new Rect(370, 86, 102, 56);
    static readonly Rect Splinter = new Rect(416, 145, 48, 52);
    static readonly int[] FlameTop = { 124, 92, 77 };
    // Bounds inside each 122 x 81 smoke cel. Keep the same ground anchor through the drift.
    static readonly Rect[] SmokeBounds = {
        new Rect(16, 38, 106, 43), new Rect(0, 7, 119, 74),
        new Rect(18, 0, 94, 80), new Rect(47, 0, 65, 51)
    };
    static readonly float[] SmokeStarts = { .12f, .215f, .36f, .55f };
    static readonly Color Spark = new Color(1f, .46f, .11f);

    SpellVfxMesh mesh;
    Vector3 landing, previousPosition, trailTip;
    float radius, touchdownAt, burstAt, nextDraw;
    bool active, landed, exploded;

    public void Begin(Vector3 target, float area, SpriteRenderer legacyBody)
    {
        if (!material || !legacyBody) return;
        if (mesh == null)
            mesh = new SpellVfxMesh(transform, material, legacyBody, 6, new Vector2(500f / AtlasSize, 1f - 10f / AtlasSize), initialCapacity: 160);
        // The legacy Animator still delivers hit and pool-release events.
        legacyBody.forceRenderingOff = true;
        landing = target;
        previousPosition = trailTip = transform.position;
        radius = area;
        landed = exploded = false;
        active = true;
        nextDraw = 0;
        Draw();
    }

    public void Touchdown()
    {
        landed = true;
        touchdownAt = Time.time;
        nextDraw = 0;
    }

    public void Detonate()
    {
        exploded = true;
        burstAt = Time.time;
        nextDraw = 0;
    }

    void LateUpdate()
    {
        if (!active || Time.deltaTime <= 0 || Time.time < nextDraw) return;
        nextDraw = Time.time + 1f / 30f - .0001f;
        Draw();
    }

    void Draw()
    {
        float age = Time.time - burstAt;
        if (exploded && age >= BurstLife) { active = false; mesh.Hide(); return; }
        mesh.Begin();
        if (!exploded)
        {
            float charge = landed ? Mathf.Clamp01((Time.time - touchdownAt) / SnapTime) : 0f;
            mesh.GroundRim(landing, SpellWarningFootprint.GroundRadii(radius),
                Alpha(Spark, Mathf.Lerp(.64f, .98f, charge)));
        }
        if (exploded)
        {
            Blast(age);
            LooseIron(Time.time - touchdownAt - SnapTime, Mathf.Clamp01((BurstLife - age) / .19f));
        }
        else if (landed) Charge(Time.time - touchdownAt);
        else Flight();
        mesh.Submit();
    }

    void Flight()
    {
        Vector3 head = transform.position;
        Vector3 tail = Vector3.ClampMagnitude(trailTip - head, .85f);
        mesh.FeatheredStrip(head + tail, head, 0f, .15f, new Color(.97f, .38f, .07f, .83f));
        trailTip = previousPosition;
        previousPosition = head;
        DrawStone(head, .79f, .79f, transform.eulerAngles.z, 0f, 0f);
    }

    void Charge(float age)
    {
        float pressure = Mathf.SmoothStep(0f, 1f, age / .77f);
        float impact = Mathf.Clamp01(1f - age / .16f);
        float shake = .026f * pressure * Mathf.Sin(age * 63f);
        float w = RestWidth * (1f + impact * .20f + pressure * .19f);
        float h = RestWidth * (1f - impact * .26f + pressure * .23f);
        Vector3 center = landing + new Vector3(shake, h * .515f);
        DrawStone(center, w, h, shake * 105f, pressure, age);
        if (age >= SnapTime) LooseIron(age - SnapTime, 1f);
    }

    void DrawStone(Vector3 center, float w, float h, float angle, float heat, float age)
    {
        Quaternion rotation = Quaternion.Euler(0f, 0f, angle);
        Vector3 right = rotation * Vector3.right;
        Vector3 up = rotation * Vector3.up;
        Quad(Stone, center, right * w, up * (h * 392f / 375f), Color.white);
        if (heat > 0f)
            Quad(Fissures, center, right * w, up * (h * 392f / 375f),
                new Color(1f, .56f + .44f * heat, .24f + .65f * heat, heat));
        if (landed && age >= SnapTime) return;
        float strain = Mathf.SmoothStep(0f, 1f, (age - .26f) / (SnapTime - .26f));
        Plate(true, center, right, up, w, h, strain);
        Plate(false, center, right, up, w, h, strain);
    }

    void Plate(bool left, Vector3 center, Vector3 right, Vector3 up, float w, float h, float strain)
    {
        // The offsets are the centers of the cropped plates in the 375 x 392 source illustration.
        float side = left ? -1f : 1f;
        Vector3 p = center + right * (w * (left ? -87.5f : 81f) / 375f + side * strain * .075f)
            + up * (h * (left ? 0f : -46f) / 375f);
        Quaternion bend = Quaternion.Euler(0f, 0f, -side * strain * 9f);
        Quad(left ? LeftPlate : RightPlate, p, bend * right * (w * (left ? 200f : 213f) / 375f),
            bend * up * (h * (left ? 160f : 116f) / 375f), Color.white);
    }

    void LooseIron(float age, float alpha)
    {
        // The two heavy halves break loose before ignition and tumble through the blast.
        for (int i = 0; i < 2; i++)
        {
            bool left = i == 0;
            float side = left ? -1f : 1f;
            float y = (left ? .64f : .49f) + (left ? 3.2f : 4.45f) * age - 6.8f * age * age;
            float x = side * (.34f + (left ? 2.35f : 2.95f) * age);
            Vector3 p = landing + new Vector3(x, Mathf.Max(.08f, y));
            float spin = side * (age * (left ? 360f : 475f) - 9f);
            Paint(left ? LeftPlate : RightPlate, p, left ? .65f : .68f, left ? .51f : .37f, spin, alpha);
        }
    }

    void Blast(float age)
    {
        float alpha = Mathf.Clamp01((BurstLife - age) / .24f);
        if (age >= SmokeStarts[0]) DrawSmoke(age);
        if (age < .22f)
        {
            float reach = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / .23f), 3f);
            int cel = age < .045f ? 0 : age < .095f ? 1 : 2;
            float width = radius * (.75f + 1.28f * reach);
            int top = FlameTop[cel] - 1;
            Rect cell = new Rect(cel * 128, 200 + top, 128, 155 - top);
            float height = width * cell.height / 128f;
            Vector3 foot = landing + Vector3.up * (-.20f + width / 128f);
            Paint(cell, foot + Vector3.up * (height * .5f), width, height, 0f,
                1f - Mathf.SmoothStep(0f, 1f, (age - .14f) / .08f));
        }

        for (int i = 0; i < 7; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            float speed = 1.4f + (i * 7 % 5) * .84f;
            float lift = 2.2f + (i * 3 % 7) * .76f;
            float x = side * (.12f + speed * age);
            float y = .32f + lift * age - 8.2f * age * age;
            if (y < .03f) continue;
            Vector3 p = landing + new Vector3(x, y);
            float scale = .15f + (i % 3) * .07f;
            Vector3 velocity = new Vector3(side * speed, lift - 16.4f * age);
            float ember = Mathf.Clamp01(1f - age / .32f);
            mesh.FeatheredStrip(p - velocity * .065f, p, 0f, scale * .26f, Alpha(Spark, ember));
            Paint(Splinter, p, scale, scale * 1.1f, i * 71f + side * age * 280f, alpha);
        }
    }

    void DrawSmoke(float age)
    {
        int cel = 0;
        while (cel + 1 < SmokeStarts.Length && age >= SmokeStarts[cel + 1]) cel++;
        float blend = Mathf.Clamp01((age - SmokeStarts[cel]) / .045f);
        if (cel > 0 && blend < 1f) PaintSmokeCel(cel - 1, 1f - blend);
        float fade = Mathf.Clamp01((BurstLife - age) / .13f);
        PaintSmokeCel(cel, blend * fade);
    }

    void PaintSmokeCel(int cel, float alpha)
    {
        Rect bounds = SmokeBounds[cel];
        float unit = radius * 1.53f / 122f;
        Vector3 center = landing + new Vector3(bounds.center.x - 61f, 77f - bounds.center.y) * unit;
        Rect tile = new Rect(3 + cel * 128 + bounds.x, 360 + bounds.y, bounds.width, bounds.height);
        Quad(tile, center, Vector3.right * (unit * bounds.width), Vector3.up * (unit * bounds.height),
            Alpha(Color.white, alpha));
    }

    void Paint(Rect tile, Vector3 p, float width, float height, float degrees, float alpha)
    {
        Vector3 right = Dir(degrees * Mathf.Deg2Rad);
        Vector3 up = new Vector3(-right.y, right.x);
        Quad(tile, p, right * width, up * height, Alpha(Color.white, alpha));
    }

    void Quad(Rect tile, Vector3 p, Vector3 width, Vector3 height, Color tint)
    {
        Vector3 x = width * .5f, y = height * .5f;
        mesh.TexturedQuad(p - x - y, p - x + y, p + x + y, p + x - y,
            (tile.xMin + .5f) / AtlasSize, (tile.xMax - .5f) / AtlasSize,
            1f - (tile.yMax - .5f) / AtlasSize, 1f - (tile.yMin + .5f) / AtlasSize, tint);
    }

    void OnDisable() { active = false; mesh?.Hide(); }
    void OnDestroy() => mesh?.Dispose();
}
