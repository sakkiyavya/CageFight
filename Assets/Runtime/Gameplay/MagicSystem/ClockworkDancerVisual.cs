using System.Collections.Generic;
using UnityEngine;
using static SpellVfxMesh;

public sealed class ClockworkDancerVisual : MonoBehaviour, ISpellCastWindup
{
    [SerializeField] Material atlas;
    [SerializeField] AudioClip accent;

    const float Pixel = .00815f;
    const int ArcsPerMesh = 12;
    internal static readonly Vector2 WhiteUV = new Vector2(.97f, .03f);
    static readonly Color Blue = new Color(.32f, .76f, 1f);
    static readonly Color Spark = new Color(.85f, .99f, 1f);
    static readonly Rect Seat = new Rect(2, 2, 257, 132);
    static readonly Rect Torso = new Rect(2, 139, 184, 179);
    static readonly Rect Skirt = new Rect(264, 3, 186, 106);
    static readonly Rect Arm = new Rect(264, 113, 92, 88);
    static readonly Rect Thigh = new Rect(362, 113, 49, 41);
    static readonly Rect Shin = new Rect(363, 160, 64, 38);
    static readonly Rect Shoe = new Rect(431, 161, 57, 29);
    static readonly Rect Fork = new Rect(194, 140, 45, 88);
    static readonly Rect Shadow = new Rect(3, 326, 150, 32);
    readonly List<Vector3> contacts = new List<Vector3>(12);
    readonly List<SpellVfxMesh> meshes = new List<SpellVfxMesh>(1);
    SpellVfxMesh floor;
    SpriteRenderer reference;
    Vector3 ground;
    float nextBeat, beat, interval, radius, nextDraw, start, exit, fadeSeconds;
    bool playing, overture, floorDirty;

    public void PlayWindup(SpriteRenderer host, float seconds)
    {
        if (!host.TryGetComponent<ClockworkDancerVisual>(out var preview))
            preview = host.gameObject.AddComponent<ClockworkDancerVisual>();
        preview.atlas = atlas;
        preview.Prepare(host, true, 0f, seconds, float.PositiveInfinity);
    }

    public void Begin(SpriteRenderer body, float range, float cadence, float upcoming)
        => Prepare(body, false, range, cadence, upcoming);

    void Prepare(SpriteRenderer body, bool preview, float range, float cadence, float upcoming)
    {
        if (!body || !atlas) return;
        reference = body;
        reference.forceRenderingOff = true;
        ground = transform.position;
        overture = preview;
        playing = true;
        radius = range;
        interval = Mathf.Max(.01f, cadence);
        nextBeat = upcoming;
        start = Time.time;
        beat = float.NegativeInfinity;
        exit = float.PositiveInfinity;
        fadeSeconds = 1f;
        contacts.Clear();
        if (floor == null)
            floor = new SpellVfxMesh(transform, atlas, reference, -10, WhiteUV, 350);
        // The same cast host can be used by different engineers.
        floor.SetSorting(reference.sortingLayerID, reference.sortingOrder - 10);
        foreach (var mesh in meshes) mesh.SetSorting(reference.sortingLayerID, reference.sortingOrder + 4);
        floorDirty = true;
        Draw();
    }

    public void ClearContacts() => contacts.Clear();
    public void AddContact(Vector3 center) => contacts.Add(center);

    public void Stamp(float upcoming)
    {
        beat = Time.time;
        nextBeat = upcoming;
        if (accent && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(accent, 32, transform, .84f);
        if (playing) Draw();
    }

    public void Retire(float seconds)
    {
        nextBeat = float.PositiveInfinity;
        exit = nextDraw = Time.time;
        fadeSeconds = seconds;
    }

    void LateUpdate()
    {
        if (playing && Time.time >= nextDraw) Draw();
    }

    void Draw()
    {
        float now = Time.time;
        nextDraw = now + 1f / 30f - .0001f;
        float phase = Mathf.Clamp01(1f - (nextBeat - now) / interval);
        float drop = Mathf.Clamp01((phase - .80f) / .20f);
        float lift = Mathf.SmoothStep(0f, 1f, (phase - .27f) / .47f) * (1f - drop * drop);
        float after = now - beat;
        float impact = Mathf.Clamp01(1f - after / .19f);
        float bend = Mathf.Sin(Mathf.PI * Mathf.Clamp01((phase - .07f) / .45f)) + .85f * impact;
        float charge = Mathf.SmoothStep(0f, 1f, (phase - .29f) / .47f);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, (now - exit) / fadeSeconds);
        if (overture) fade *= Mathf.SmoothStep(0f, 1f, (now - start) / (interval * .65f));

        bool animateFloor = after < .34f || !float.IsPositiveInfinity(exit) ||
            (overture && now - start < interval * .65f);
        if (animateFloor || floorDirty)
        {
            DrawFloor(after, fade);
            floorDirty = animateFloor;
        }

        int arcs = after < .18f ? contacts.Count : 0;
        int groups = Mathf.Max(1, (arcs + ArcsPerMesh - 1) / ArcsPerMesh);
        Vector3 tip = default;
        for (int g = 0; g < groups; g++)
        {
            if (g == meshes.Count)
                meshes.Add(new SpellVfxMesh(transform, atlas, reference, 4, WhiteUV, 760));
            var mesh = meshes[g];
            mesh.Begin();
            if (g == 0) tip = Dancer(mesh, bend, lift, charge, impact, fade);
            int end = Mathf.Min(arcs, (g + 1) * ArcsPerMesh);
            for (int i = g * ArcsPerMesh; i < end; i++) Discharge(mesh, tip, contacts[i], after, i, fade);
            mesh.Submit();
        }
        for (int i = groups; i < meshes.Count; i++) meshes[i].Hide();
        if (float.IsPositiveInfinity(nextBeat) && float.IsPositiveInfinity(exit) &&
            after >= .34f && (!overture || now - start >= interval * .65f))
            nextDraw = float.PositiveInfinity;
    }

    void DrawFloor(float after, float fade)
    {
        floor.Begin();
        Paint(floor, Shadow, new Vector2(75,16), ground + new Vector3(-.10f,.035f), 0f, 1.58f, 1f, Alpha(Color.white,fade));
        if (!float.IsPositiveInfinity(nextBeat))
            floor.GroundRim(ground, SpellWarningFootprint.GroundRadii(radius),
                Alpha(new Color(.80f, .86f, .72f), .69f * fade));
        if (after < .34f)
        {
            float t = after / .34f;
            floor.Ring(ground, radius * Mathf.Lerp(.22f, 1f, 1f - (1f - t)*(1f - t)),
                .043f, .43f, Alpha(new Color(.80f,.86f,.72f), (1f-t)*.48f*fade), steps: 28);
        }
        floor.Submit();
    }

    Vector3 Dancer(SpellVfxMesh m, float bend, float lift, float charge, float impact, float fade)
    {
        Color tint = Alpha(Color.white, fade);
        Paint(m, Seat, new Vector2(114,129), ground, 0, 1, 1, tint);
        Vector3 hip = ground + new Vector3((2f - 11f*lift)*Pixel, (183f - 13f*bend + 4f*lift)*Pixel);
        Vector3 planted = ground + new Vector3(-18f, 115f) * Pixel;
        Vector3 stamping = ground + new Vector3(24f + 26f*lift, 115f + 48f*lift) * Pixel;
        Leg(m, hip + Vector3.left * 10f*Pixel, planted, -1, -3f, Alpha(new Color(.84f,.81f,.76f),fade));
        Leg(m, hip + Vector3.right * 8f*Pixel, stamping, 1, 18f*lift - 4f*impact, tint);
        float pelvis = 6f*lift - 2f*bend;
        Paint(m, Skirt, new Vector2(116,61), hip, pelvis, 1, 1, tint);
        Vector3 waist = hip + Rotate(new Vector2(2,44)*Pixel, pelvis);
        float shoulder = -16f*lift + 6f*bend;
        Vector3 joint = waist + Rotate(new Vector2(54,65)*Pixel, shoulder);
        Paint(m, Arm, new Vector2(17,65), joint, shoulder + 35f*lift - 13f*bend, 1, 1, tint);
        Vector3 mount = waist + Rotate(new Vector2(-32,151)*Pixel, shoulder);
        float forkAngle = shoulder * .66f;
        Paint(m, Fork, new Vector2(21,80), mount, forkAngle, 1.26f, .88f, tint);
        Vector3 left = mount + Rotate(new Vector2(-7,64)*Pixel, forkAngle);
        Vector3 right = mount + Rotate(new Vector2(6.3f,64)*Pixel, forkAngle);
        float current = Mathf.Max(charge, impact*.85f);
        if (current > .01f)
        {
            Vector3 length = Rotate(Vector2.up * (.08f + .18f * current), forkAngle);
            m.Glow((left+right)*.5f, .18f, .20f, Alpha(Blue,.43f*current*fade));
            m.Strip(left-length,left,.016f,.024f,Alpha(Blue,current*fade),Alpha(Spark,current*fade));
            m.Strip(right-length,right,.016f,.024f,Alpha(Blue,current*fade),Alpha(Spark,current*fade));
        }
        if (charge > .83f)
            m.Lightning(left,right,.021f,.012f,Mathf.Floor(Time.time*19f),Alpha(Spark,(charge-.83f)*4f*fade),3);
        Paint(m, Torso, new Vector2(120,162), waist, shoulder, 1f-.075f*lift, 1f, tint);
        return right;
    }

    // Two links meet at the knee. Foot positions are independent of the turning shoulders.
    static void Leg(SpellVfxMesh m, Vector3 hip, Vector3 ankle, float side, float toe, Color tint)
    {
        Vector2 axis = (Vector2)(ankle - hip);
        float distance = Mathf.Max(.001f, axis.magnitude);
        axis /= distance;
        float length = 42f * Pixel;
        float depth = Mathf.Sqrt(Mathf.Max(0f, length*length - distance*distance*.25f));
        Vector3 knee = (hip+ankle)*.5f + (Vector3)new Vector2(-axis.y,axis.x)*depth*side;
        Link(m, Thigh, new Vector2(32,7), new Vector2(-19,-23), hip,knee, .91f,tint);
        Link(m, Shin, new Vector2(14,22), new Vector2(42,-4), knee,ankle,.83f,tint);
        Paint(m,Shoe,new Vector2(8,12),ankle,toe,.68f,.79f,tint);
    }

    static void Link(SpellVfxMesh mesh, Rect tile, Vector2 pivot, Vector2 paintedAxis, Vector3 from, Vector3 to, float thickness, Color tint)
    {
        Vector2 axis = (Vector2)(to - from);
        float rotation = Vector2.SignedAngle(paintedAxis, axis);
        float scale = axis.magnitude / (Pixel * paintedAxis.magnitude);
        // Scale along the limb's painted axis, preserving its diameter.
        Vector2 unit = paintedAxis.normalized;
        Vector2 dx = Vector2.right * thickness + unit * (unit.x * (scale-thickness));
        Vector2 dy = Vector2.up * thickness + unit * (unit.y * (scale-thickness));
        Quad(mesh,tile,pivot,from,Rotate(dx*Pixel,rotation),Rotate(dy*Pixel,rotation),tint);
    }

    static void Paint(SpellVfxMesh mesh, Rect tile, Vector2 pivot, Vector3 anchor, float angle, float sx, float sy, Color tint)
    {
        Vector3 x = Rotate(Vector2.right * Pixel,angle);
        Quad(mesh,tile,pivot,anchor,x*sx,new Vector3(-x.y,x.x)*sy,tint);
    }

    static Vector3 Rotate(Vector2 p, float degrees)
    {
        float a = degrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(a), s = Mathf.Sin(a);
        return new Vector3(c*p.x-s*p.y, s*p.x+c*p.y);
    }

    static void Quad(SpellVfxMesh m, Rect r, Vector2 pivot, Vector3 anchor, Vector3 dx, Vector3 dy, Color tint)
    {
        Vector3 tl = anchor - dx*pivot.x + dy*pivot.y;
        Vector3 tr = tl + dx*r.width;
        Vector3 down = -dy*r.height;
        m.TexturedQuad(tl+down,tl,tr,tr+down,(r.xMin+.5f)/512f,(r.xMax-.5f)/512f,
            1f-(r.yMax-.5f)/512f,1f-(r.yMin+.5f)/512f,tint);
    }

    static void Discharge(SpellVfxMesh mesh, Vector3 tip, Vector3 target, float age, int index, float fade)
    {
        float opacity = (1f - age/.18f) * fade;
        float side = target.x < tip.x ? -1f : 1f;
        Vector3 crown = tip + new Vector3(side*.29f,.135f);
        // Lead out past the shoulder before descending to the target.
        Vector3 elbow = Vector3.Lerp(tip,target,.32f) + new Vector3(side*.62f,.15f);
        float seed = index * 7 + Mathf.Floor(age * 22f);
        Color edge = Alpha(new Color(.24f,.63f,1f),.74f*opacity), core = Alpha(Spark,opacity);
        mesh.Strip(tip,crown,.034f,.029f,core,core);
        mesh.Lightning(crown,elbow,.09f,.043f,seed,edge,3);
        mesh.Lightning(crown,elbow,.09f,.015f,seed,core,3);
        mesh.Lightning(elbow,target,.177f,.044f,seed+2,edge,6);
        mesh.Lightning(elbow,target,.177f,.016f,seed+2,core,6);
    }

    void OnDisable()
    {
        if (overture && reference) reference.forceRenderingOff = false;
        playing = false;
        contacts.Clear();
        floor?.Hide();
        foreach (var mesh in meshes) mesh.Hide();
    }

    void OnDestroy()
    {
        floor?.Dispose();
        foreach (var mesh in meshes) mesh.Dispose();
    }
}
