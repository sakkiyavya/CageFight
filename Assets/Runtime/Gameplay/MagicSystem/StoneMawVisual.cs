using UnityEngine;
using static SpellVfxMesh;

// Painted jaws with travelling ground seams drawn on the existing spell mesh.
public sealed class StoneMawVisual : MonoBehaviour, ISpellCastGlyphArt
{
    [SerializeField] Material atlas;
    [SerializeField] Sprite castGlyph;
    [SerializeField] Material glyphMaterial;
    [SerializeField] AudioClip accent;
    public Sprite CastGlyph => castGlyph;
    public Material InkMaterial => glyphMaterial;

    const float Unit = .0078f;
    static readonly Rect Lower = new Rect(2, 2, 381, 159);
    static readonly Rect Upper = new Rect(2, 166, 221, 180);
    static readonly Rect Closed = new Rect(4, 356, 180, 150);
    static readonly Rect Throat = new Rect(237, 166, 227, 154);
    static readonly Color Emerald = new Color(.12f, 1f, .48f);
    static readonly Color Hot = new Color(.80f, 1f, .64f);
    struct Fissure { internal Vector3 tip, axis; internal float length; }
    struct Blast { internal Vector3 at; internal float time; internal bool live; }
    readonly Fissure[] fissures = new Fissure[4];
    readonly Blast[] blasts = new Blast[8];
    SpellVfxMesh mesh;
    int blastIndex;
    SpriteRenderer legacy;
    Vector3 ground;
    float born, bite, nextBite, retreat, nextDraw;
    bool active;

    public void Begin(Vector3 at, SpriteRenderer body)
    {
        if (!atlas || !body) return;
        legacy = body;
        legacy.forceRenderingOff = true;
        ground = at;
        born = Time.time;
        bite = float.NegativeInfinity;
        nextBite = retreat = float.PositiveInfinity;
        ClearTracks();
        active = true;
        Draw();
    }

    public void Anticipate(float when) => nextBite = when;
    internal void SetFissure(int index, Vector3 tip, Vector2 axis, float length) =>
        fissures[index] = new Fissure { tip = tip, axis = axis, length = length };

    internal void ShowBlast(Vector3 at)
    {
        blasts[blastIndex] = new Blast { at = at, time = Time.time, live = true };
        blastIndex = (blastIndex + 1) % blasts.Length;
        nextDraw = Time.time;
    }

    void ClearTracks()
    {
        System.Array.Clear(fissures, 0, fissures.Length);
        System.Array.Clear(blasts, 0, blasts.Length);
        blastIndex = 0;
    }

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
        // Open against the planted lower jaw, snap on the wave event, recoil briefly.
        open += .17f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / .16f));
        float lift = open * .65f;
        float squeeze = Mathf.Clamp01(1f - age / .13f);
        Vector3 baseAt = ground + Vector3.down * (.39f * (1f - enter) + exit * .51f);
        Vector3 seam = baseAt + new Vector3(.015f, .81f);
        if (mesh == null)
            mesh = new SpellVfxMesh(transform, atlas, legacy, 4, new Vector2(.977f,.036f), initialCapacity: 384);
        mesh.Begin();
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
        foreach (var fissure in fissures)
            if (fissure.length > .001f) DrawFissure(fissure);
        foreach (var blast in blasts)
        {
            float elapsed = now - blast.time;
            if (blast.live && elapsed < .22f) DrawBlast(blast.at, elapsed / .22f);
        }
        mesh.Submit();
    }

    void DrawFissure(Fissure path)
    {
        Vector3 axis = path.axis;
        Vector3 normal = new Vector3(-axis.y, axis.x);
        float length = Mathf.Min(path.length, .95f);
        Vector3 back = path.tip - axis * length;
        Vector3 a = back + axis * (.32f * length) + normal * (.13f * length);
        Vector3 b = back + axis * (.63f * length) - normal * (.13f * length);
        Segment(back, a, .42f);
        Segment(a, b, .70f);
        Segment(b, path.tip, 1f);
        Segment(a, a - axis * (.20f * length) + normal * (.21f * length), .45f);
        Segment(b, b + axis * (.14f * length) - normal * (.24f * length), .60f);
        mesh.Glow(path.tip, .25f, .17f, Alpha(Emerald, .84f));
    }

    void DrawBlast(Vector3 at, float elapsed)
    {
        float fade = 1f - elapsed;
        float spread = Mathf.Lerp(.20f, .80f, elapsed);
        mesh.Ring(at, spread, .072f, .86f, Alpha(Emerald, .88f * fade), steps: 16);
        mesh.Glow(at, spread, spread * .65f, Alpha(Hot, fade * fade));
        for (int i = 0; i < 6; i++)
        {
            Vector3 axis = Dir((i + .3f) * Mathf.PI / 3f);
            Vector3 root = at + axis * spread * .34f;
            Vector3 tip = at + axis * spread;
            mesh.Strip(root, tip, .045f * fade, 0f, Alpha(Hot, fade), Alpha(Emerald, fade));
        }
    }

    void Segment(Vector3 p, Vector3 q, float opacity)
    {
        mesh.FeatheredStrip(p, q, .14f, .17f, Alpha(Emerald, opacity));
        mesh.Strip(p, q, .019f, .029f, Alpha(Hot, opacity), Alpha(Color.white, opacity));
    }

    static void Piece(SpellVfxMesh mesh, Rect tile, Vector3 p, float width, float height, float angle, Color tint)
    {
        Vector3 axis=Dir(angle*Mathf.Deg2Rad);
        Vector3 x=axis*(width*.5f), y=new Vector3(-axis.y,axis.x)*(height*.5f);
        mesh.TexturedQuad(p-x-y,p-x+y,p+x+y,p+x-y,(tile.xMin+.5f)/512f,(tile.xMax-.5f)/512f,
            1f-(tile.yMax-.5f)/512f,1f-(tile.yMin+.5f)/512f,tint);
    }

    void OnDisable()
    {
        active = false;
        ClearTracks();
        if (legacy) legacy.forceRenderingOff = false;
        mesh?.Hide();
    }

    void OnDestroy() => mesh?.Dispose();
}
