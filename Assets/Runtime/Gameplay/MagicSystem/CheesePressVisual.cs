using System.Collections.Generic;
using UnityEngine;

// All parts of the press and all flying crumbs share one small atlas.
public sealed class CheesePressVisual : MonoBehaviour, ISpellCastWindup
{
    [SerializeField] Material atlas;
    [SerializeField] AudioClip accent;
    const int AlliesPerMesh = 32;
    internal const float EjectTime = .115f;
    internal const float EndTime = .98f;
    static readonly Rect Loaf = new Rect(3, 3, 332, 223);
    static readonly Rect Base = new Rect(4, 233, 206, 52);
    static readonly Rect Sleeve = new Rect(220, 231, 77, 98);
    static readonly Rect Rod = new Rect(305, 231, 35, 54);
    static readonly Rect Cap = new Rect(350, 231, 81, 36);
    static readonly Rect Arm = new Rect(4, 300, 73, 71);
    static readonly Rect[] Crumbs = {
        new Rect(94,300,52,58), new Rect(156,300,37,39), new Rect(315,310,29,31)
    };
    readonly List<SpellVfxMesh> batches = new List<SpellVfxMesh>(1);
    SpriteRenderer host;
    Vector3 seat;
    float start, windupSeconds, nextPreview;
    bool preview;

    public void PlayWindup(SpriteRenderer body, float seconds)
    {
        if (!body.TryGetComponent<CheesePressVisual>(out var rig))
            rig = body.gameObject.AddComponent<CheesePressVisual>();
        rig.atlas = atlas;
        rig.Begin(body, seconds);
    }

    internal void Begin(SpriteRenderer body, float windup = 0f)
    {
        host = body;
        host.forceRenderingOff = true;
        seat = transform.position;
        preview = windup > 0f;
        windupSeconds = windup;
        start = nextPreview = Time.time;
        foreach (var mesh in batches) mesh.SetSorting(host.sortingLayerID, host.sortingOrder + 3);
        Render(0f, null);
    }

    internal Vector3 Nozzle => seat + new Vector3(.08f, 2.0f);

    internal void Eject()
    {
        if (accent && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(accent, 32, transform, .63f);
    }

    void LateUpdate()
    {
        if (!preview || Time.time < nextPreview) return;
        Render(Time.time - start, null);
        nextPreview = Time.time + 1f / 30f - .0001f;
    }

    internal void Render(float age, List<HugeCheeseMagic.Delivery> flights)
    {
        int count = flights?.Count ?? 0;
        int groups = Mathf.Max(1, (count + AlliesPerMesh - 1) / AlliesPerMesh);
        for (int group = 0; group < groups; group++)
        {
            if (group == batches.Count)
                batches.Add(new SpellVfxMesh(transform, atlas, host, 3, initialCapacity: group == 0 ? 144 : 192));
            var mesh = batches[group];
            mesh.Begin();
            if (group == 0) DrawPress(mesh, age);
            int end = Mathf.Min(count, (group + 1) * AlliesPerMesh);
            for (int i = group * AlliesPerMesh; i < end; i++)
            {
                var flight = flights[i];
                if (!flight.Alive) continue;
                float t = (age - EjectTime) / flight.duration;
                if (t >= 0f && t < 1f) DrawCrumbs(mesh, flight.Center, t, i);
            }
            mesh.Submit();
        }
        for (int i = groups; i < batches.Count; i++) batches[i].Hide();
    }

    void DrawPress(SpellVfxMesh mesh, float age)
    {
        float squeeze, stroke, alpha;
        if (preview)
        {
            float t = Mathf.Clamp01(age / windupSeconds);
            squeeze = Mathf.SmoothStep(0, 1, (t - .12f) / .81f);
            stroke = 0f;
            alpha = Mathf.SmoothStep(0, 1, t / .15f);
        }
        else
        {
            float snap = Mathf.SmoothStep(0, 1, age / EjectTime);
            float reset = Mathf.SmoothStep(0, 1, (age - .30f) / .37f);
            stroke = snap * (1f - reset);
            squeeze = (1f - snap);
            alpha = 1f - Mathf.SmoothStep(0, 1, (age - .65f) / (EndTime - .65f));
        }
        Color ink = new Color(1, 1, 1, alpha);
        float capY = .69f - .15f * squeeze + .72f * stroke;
        Vector3 cap = seat + Vector3.up * capY;
        // Two pinned struts follow the ram; both feet and the outer casting stay planted.
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 hinge = seat + new Vector3(side * .53f,.20f);
            Vector3 pin = seat + new Vector3(side * .13f, .38f + (capY-.52f)*.70f);
            Vector3 diagonal = pin-hinge;
            float rotation = Mathf.Atan2(diagonal.y,diagonal.x)*Mathf.Rad2Deg - (side == -1 ? 44f : 136f);
            float span = diagonal.magnitude * .84f;
            Tile(mesh,Arm,(hinge+pin)*.5f, side == -1 ? span : -span, span, rotation, ink);
        }
        Tile(mesh,Rod,seat+Vector3.up*((.28f+capY)*.5f),.20f,capY-.28f,0,ink);
        Tile(mesh,Sleeve,seat+Vector3.up*.32f,.43f,.50f,0,ink);
        Tile(mesh,Base,seat+Vector3.up*.125f,1.48f,.32f,0,ink);
        Tile(mesh,Cap,cap,.90f,.23f,0,ink);

        float toss = preview ? 0f : .22f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((age-EjectTime)/.25f));
        Vector3 bottom = cap + Vector3.up * (.045f+toss);
        float height = 1.40f - .66f*squeeze + .10f*stroke;
        // Connected horizontal slices share their boundary vertices in world space.
        const int slices = 6;
        for (int j = 0; j < slices; j++)
        {
            float a = (float)j/slices, b = (float)(j+1)/slices;
            float wa = Width(a,squeeze), wb = Width(b,squeeze);
            Vector3 low = bottom + Vector3.up*(height*a), high = bottom + Vector3.up*(height*b);
            float v = 1f - (Loaf.yMax-.5f)/512f;
            float dv = (Loaf.height-1f)/512f;
            mesh.TexturedQuad(low-Vector3.right*wa,high-Vector3.right*wb,high+Vector3.right*wb,low+Vector3.right*wa,
                (Loaf.xMin+.5f)/512f,(Loaf.xMax-.5f)/512f,v+dv*a,v+dv*b,ink);
        }
    }

    static float Width(float h,float squeeze)
        => 1.00f + (.08f + .26f * Mathf.Sin(Mathf.PI*h)) * squeeze;

    void DrawCrumbs(SpellVfxMesh mesh, Vector3 end, float t, int recipient)
    {
        Vector3 delta = end - Nozzle;
        float side = delta.x < 0f ? -1f : 1f;
        for (int j=0; j<3; j++)
        {
            float delay = j*.075f;
            if (t < delay) continue;
            float u = (t-delay)/(1f-delay);
            float arch = 4f*u*(1f-u);
            Vector3 p = Vector3.LerpUnclamped(Nozzle,end,u);
            p.y += arch*(.49f + .26f*j + .055f*(recipient%3));
            p.x += side * arch * (.21f - .19f*j);
            float h = (.30f-.047f*j)*Mathf.Lerp(1f,.62f,Mathf.SmoothStep(0,1,(u-.82f)/.18f));
            Tile(mesh,Crumbs[j],p,h*.84f,h,side*(21f*j-165f*u),Color.white);
        }
    }

    static void Tile(SpellVfxMesh mesh, Rect r, Vector3 center, float width, float height, float degrees, Color color)
    {
        float angle=degrees*Mathf.Deg2Rad;
        Vector3 axis=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle));
        Vector3 x=axis*(width*.5f), y=new Vector3(-axis.y,axis.x)*(height*.5f);
        mesh.TexturedQuad(center-x-y,center-x+y,center+x+y,center+x-y,
            (r.xMin+.5f)/512f,(r.xMax-.5f)/512f,1f-(r.yMax-.5f)/512f,1f-(r.yMin+.5f)/512f,color);
    }

    void OnDisable()
    {
        if (preview && host) host.forceRenderingOff = false;
        preview = false;
        foreach (var mesh in batches) mesh.Hide();
    }
    void OnDestroy() { foreach (var mesh in batches) mesh.Dispose(); }
}
