using System.Collections.Generic;
using UnityEngine;
using static SpellVfxMesh;

// Jaws, throat and travelling seams are subregions of one painted atlas.
public sealed class StoneMawVisual : MonoBehaviour, ISpellCastGlyphArt
{
    [SerializeField] Material atlas;
    [SerializeField] Sprite castGlyph;
    [SerializeField] Material glyphMaterial;
    [SerializeField] AudioClip accent;
    public Sprite CastGlyph => castGlyph;
    public Material InkMaterial => glyphMaterial;

    const float Unit = .0078f;
    const int PathsPerMesh = 12;
    static readonly Rect Lower = new Rect(2, 2, 381, 159);
    static readonly Rect Upper = new Rect(2, 166, 221, 180);
    static readonly Rect Closed = new Rect(4, 356, 180, 150);
    static readonly Rect Throat = new Rect(237, 166, 227, 154);
    static readonly Color Emerald = new Color(.12f, 1f, .48f);
    static readonly Color Hot = new Color(.80f, 1f, .64f);
    readonly List<Vector3> feet = new List<Vector3>(12);
    readonly List<SpellVfxMesh> batches = new List<SpellVfxMesh>(1);
    SpriteRenderer legacy;
    Vector3 ground;
    Vector2 warningRadii;
    float born, bite, nextBite, retreat, nextDraw;
    bool active;

    public void Begin(Vector3 at, SpriteRenderer body, Vector2 radii)
    {
        if (!atlas || !body) return;
        legacy = body;
        legacy.forceRenderingOff = true;
        ground = at;
        warningRadii = radii;
        born = Time.time;
        bite = float.NegativeInfinity;
        nextBite = retreat = float.PositiveInfinity;
        feet.Clear();
        active = true;
        Draw();
    }

    public void Anticipate(float when) => nextBite = when;
    public void AddTarget(Vector3 foot) => feet.Add(foot);
    public void BeginBite() => feet.Clear();
    public void Bite(float following)
    {
        if (!active) return;
        bite = Time.time;
        nextBite = following;
        if (accent && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(accent, 32, transform, .36f);
        Draw();
    }
    public void Retreat() { retreat = Time.time; nextBite = float.PositiveInfinity; }

    void LateUpdate()
    {
        if (active && Time.time >= nextDraw) Draw();
    }

    void Draw()
    {
        float now = Time.time;
        nextDraw = now + 1f / 30f - .0001f;
        float enter = Mathf.SmoothStep(0f, 1f, (now - born) / .32f);
        float exit = Mathf.SmoothStep(0f, 1f, (now - retreat) / .55f);
        float opacity = enter * (1f - exit);
        float age = now - bite;
        float open = Mathf.SmoothStep(0f, 1f, 1f - (nextBite - now) / .36f);
        // Open against the planted lower jaw, snap on the damage-layer event, recoil briefly.
        open += .17f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / .16f));
        float lift = open * .65f;
        float squeeze = Mathf.Clamp01(1f - age / .13f);
        Vector3 baseAt = ground + Vector3.down * (.39f * (1f - enter) + exit * .51f);
        Vector3 seam = baseAt + new Vector3(.015f, .81f);
        bool sending = age >= 0f && age < .26f;
        int pathCount = sending ? feet.Count : 0;
        int groups = Mathf.Max(1, (pathCount + PathsPerMesh - 1) / PathsPerMesh);
        for (int group = 0; group < groups; group++)
        {
            if (group == batches.Count)
                batches.Add(new SpellVfxMesh(transform, atlas, legacy, 4, new Vector2(.977f,.036f), initialCapacity: 384));
            var mesh = batches[group];
            mesh.Begin();
            if (group == 0)
            {
                if (now < retreat)
                    mesh.GroundRim(ground, warningRadii, Alpha(Color.Lerp(Emerald, Hot, open),
                        Mathf.Lerp(.55f, .94f, open)));
                float sealedPose = 1f - Mathf.SmoothStep(0f, 1f, (age - .045f) / .085f);
                float jawAlpha = opacity * (1f - sealedPose);
                if (jawAlpha > .001f)
                {
                    float heat = .31f + .69f * open;
                    Piece(mesh, Throat, baseAt + new Vector3(-.02f, .99f), 227*Unit, 154*Unit*(.63f + open*.37f), 0,
                        new Color(heat, .50f + .50f*open, heat, jawAlpha));
                    Piece(mesh, Lower, baseAt + new Vector3(-.02f, .62f), 381*Unit, 159*Unit, 0, Alpha(Color.white,jawAlpha));
                    Piece(mesh, Upper, baseAt + new Vector3(-.085f, 1.19f + lift - squeeze*.055f),
                        221*Unit, 180*Unit, -4f*open + squeeze*2f, Alpha(Color.white,jawAlpha));
                }
                if (sealedPose > .001f)
                    Piece(mesh, Closed, baseAt + Vector3.up*.99f, 3.01f, 1.98f, 0f, Alpha(Color.white, opacity*sealedPose));
                if (squeeze > 0f) mesh.Glow(seam, .43f, .10f, Alpha(Hot,squeeze*.9f));
            }
            int end = Mathf.Min(pathCount, (group + 1)*PathsPerMesh);
            for (int i=group*PathsPerMesh; i<end; i++) GroundPulse(mesh, seam, feet[i], age);
            mesh.Submit();
        }
        for (int i=groups; i<batches.Count; i++) batches[i].Hide();
    }

    void GroundPulse(SpellVfxMesh mesh, Vector3 seam, Vector3 foot, float age)
    {
        Vector3 delta = foot - ground;
        Vector3 dir = delta.sqrMagnitude > .001f ? delta.normalized : Vector3.right;
        float side = dir.x < 0f ? -1f : 1f;
        Vector3 lip = seam + new Vector3(side*.29f, .015f);
        Vector3 toe = ground + dir * Mathf.Min(.65f, delta.magnitude*.32f);
        Vector3 normal = new Vector3(-dir.y, dir.x) * Mathf.Min(.12f, delta.magnitude*.08f);
        Vector3 kink = Vector3.Lerp(toe,foot,.35f) + normal;
        Vector3 split = Vector3.Lerp(toe,foot,.67f) - normal*.65f;
        // A short luminous packet advances along the teeth, down to soil and out to the struck unit.
        float front = Mathf.Clamp01(.11f + age/.115f);
        float back = Mathf.Clamp01((age-.075f)/.155f);
        Segment(mesh,lip,toe,0,.27f,front,back);
        Segment(mesh,toe,kink,.27f,.55f,front,back);
        Segment(mesh,kink,split,.55f,.76f,front,back);
        Segment(mesh,split,foot,.76f,1f,front,back);
        float spark = Mathf.Clamp01(1f - Mathf.Abs(age-.135f)/.07f);
        if (spark>0f) mesh.Strip(foot,foot+new Vector3(-side*.09f,.32f),.065f*spark,0,Alpha(Hot,spark),Alpha(Emerald,spark));
    }

    static void Segment(SpellVfxMesh mesh, Vector3 from, Vector3 to, float first, float last, float front, float back)
    {
        float a=Mathf.InverseLerp(first,last,back), b=Mathf.InverseLerp(first,last,front);
        if (b<=a) return;
        Vector3 p=Vector3.Lerp(from,to,a), q=Vector3.Lerp(from,to,b);
        mesh.FeatheredStrip(p,q,.075f,.10f,Emerald);
        mesh.Strip(p,q,.013f,.025f,Hot,Color.white);
    }

    static void Piece(SpellVfxMesh mesh, Rect tile, Vector3 p, float width, float height, float angle, Color tint)
    {
        Vector3 axis=Dir(angle*Mathf.Deg2Rad);
        Vector3 x=axis*(width*.5f), y=new Vector3(-axis.y,axis.x)*(height*.5f);
        mesh.TexturedQuad(p-x-y,p-x+y,p+x+y,p+x-y,(tile.xMin+.5f)/512f,(tile.xMax-.5f)/512f,
            1f-(tile.yMax-.5f)/512f,1f-(tile.yMin+.5f)/512f,tint);
    }

    void OnDisable() { active=false; feet.Clear(); foreach(var mesh in batches) mesh.Hide(); }
    void OnDestroy() { foreach(var mesh in batches) mesh.Dispose(); }
}
