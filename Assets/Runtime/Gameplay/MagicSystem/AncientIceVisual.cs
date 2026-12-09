using UnityEngine;

// The original painting is split at its sockets so the stone remains planted as each blade grows.
public sealed class AncientIceVisual : MonoBehaviour, ISpellCastWindup
{
    [SerializeField] Material atlas;
    [SerializeField] AudioClip accent;
    public void PlayWindup(SpriteRenderer host, float seconds)
    {
        if (!host.TryGetComponent<IceSeatWindup>(out var windup))
            windup = host.gameObject.AddComponent<IceSeatWindup>();
        windup.Begin(host, atlas, seconds);
    }

    const float Pixel = .0084f;
    static readonly Vector2 WhiteUV = new Vector2(334.5f / 512f, 1f - 124.5f / 512f);
    static readonly Rect Shadow = new Rect(205, 461, 146, 38);
    static readonly Rect Frost = new Rect(3, 3, 248, 248);
    internal static readonly Rect Seat = new Rect(261, 2, 190, 99);
    static readonly Rect Lip = new Rect(4, 377, 190, 99);
    static readonly Rect Left = new Rect(263, 106, 85, 141);
    static readonly Rect Right = new Rect(352, 107, 154, 143);
    static readonly Rect Middle = new Rect(260, 253, 141, 172);
    SpellVfxMesh floor, sculpture;
    Vector3 ground;
    Vector2 coreRadii, fieldRadii;
    float born, exit, exitDuration, nextDraw;
    bool landed;

    public void Begin(Vector3 position, Vector2 innerRange, Vector2 outerRange, SpriteRenderer reference)
    {
        if (!reference || !atlas) return;
        reference.forceRenderingOff = true;
        if (floor == null)
        {
            floor = new SpellVfxMesh(transform, atlas, reference, -10, WhiteUV, initialCapacity: 240);
            sculpture = new SpellVfxMesh(transform, atlas, reference, 0, initialCapacity: 30);
        }
        ground = position;
        coreRadii = innerRange;
        fieldRadii = outerRange;
        born = Time.time;
        exit = nextDraw = float.PositiveInfinity;
        exitDuration = 1f;
        landed = false;
        Draw();
    }

    public void Retreat(float seconds)
    {
        exit = nextDraw = Time.time;
        exitDuration = seconds;
    }

    void LateUpdate()
    {
        if (floor != null && Time.time >= nextDraw) Draw();
    }

    void Draw()
    {
        float age = Time.time - born;
        float melt = Mathf.SmoothStep(0f, 1f, (Time.time - exit) / exitDuration);
        float fall = Mathf.Clamp01(age / .24f);
        float settle = Mathf.Clamp01((age - .24f) / .14f);
        float height = .78f * (1f - fall) + .065f * Mathf.Sin(settle * Mathf.PI);
        if (!landed && fall >= 1f)
        {
            landed = true;
            if (accent && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(accent, 32, transform, .45f);
        }

        float spread = Mathf.SmoothStep(0f, 1f, (age - .22f) / .66f);
        floor.Begin();
        // Two layers of the same painted, flowing mist, projected onto the actual combat footprint.
        Fog(fieldRadii * spread, .68f * spread * (1f - melt));
        Fog(coreRadii * spread, .98f * spread * (1f - melt));
        float contact = Mathf.Lerp(.33f, 1f, fall);
        Tile(floor, Shadow, ground + Vector3.down * .18f, 2.65f, .55f, contact * (1f - melt));
        floor.GroundRim(ground, fieldRadii,
            SpellVfxMesh.Alpha(new Color(.50f, .83f, .97f), .22f * (1f - melt)));
        floor.GroundRim(ground, coreRadii,
            SpellVfxMesh.Alpha(new Color(.50f, .83f, .97f), .55f * (1f - melt)));
        floor.Submit();

        Vector3 root = ground + Vector3.up * (height - .17f * melt);
        sculpture.Begin();
        Tile(sculpture, Seat, root, 293f * Pixel, 153f * Pixel, 1f - melt);
        Blade(Left, root, 99f, 134f, 223f, 273f, age - .26f, melt);
        Blade(Right, root, 262f, 252f, 233f, 273f, age - .46f, melt);
        Blade(Middle, root, 198f, 226f, 275f, 275f, age - .64f, melt);
        Tile(sculpture, Lip, root, 293f * Pixel, 153f * Pixel, 1f - melt);
        sculpture.Submit();
        // A settled field is two static meshes until the exit cue.
        nextDraw = age >= 1.08f && float.IsPositiveInfinity(exit)
            ? float.PositiveInfinity : Time.time + 1f / 30f - .0001f;
    }

    void Fog(Vector2 radii, float opacity) =>
        Tile(floor, Frost, ground - Vector3.up * radii.y, 2f * radii.x, 2f * radii.y, opacity);

    void Blade(Rect tile, Vector3 root, float centerX, float width, float height, float footY, float age, float melt)
    {
        float growth = Mathf.SmoothStep(0f, 1f, age / .42f) * (1f - .5f * melt);
        if (growth <= 0f) return;
        float offset = (centerX - 148.5f) * Pixel;
        Vector3 foot = root + new Vector3(offset * Mathf.Lerp(.46f, 1f, growth), (391f - footY) * Pixel);
        Tile(sculpture, tile, foot, width * Pixel * Mathf.Lerp(.48f, 1f, growth), height * Pixel * growth, 1f - melt);
    }

    // Atlas coordinates use top-left pixels. Geometry is anchored at its bottom edge.
    internal static void Tile(SpellVfxMesh mesh, Rect tile, Vector3 foot, float width, float height, float alpha)
    {
        if (alpha <= 0f || height <= 0f) return;
        Vector3 left = foot - Vector3.right * (.5f * width);
        Vector3 right = foot + Vector3.right * (.5f * width);
        Vector3 rise = Vector3.up * height;
        mesh.TexturedQuad(left, left + rise, right + rise, right, (tile.xMin + .5f) / 512f,
            (tile.xMax - .5f) / 512f, 1f - (tile.yMax - .5f) / 512f, 1f - (tile.yMin + .5f) / 512f,
            SpellVfxMesh.Alpha(Color.white, alpha));
    }

    void OnDisable()
    {
        nextDraw = float.PositiveInfinity;
        floor?.Hide();
        sculpture?.Hide();
    }

    void OnDestroy()
    {
        floor?.Dispose();
        sculpture?.Dispose();
    }
}

// Attached to the pooled cast animation, so its ordinary rotating glyphs can stay dormant.
internal sealed class IceSeatWindup : MonoBehaviour
{
    SpellVfxMesh seat;
    SpriteRenderer host;
    float start, length, nextDraw;
    bool playing;

    internal void Begin(SpriteRenderer reference, Material atlas, float seconds)
    {
        if (!atlas) return;
        host = reference;
        host.forceRenderingOff = true;
        if (seat == null) seat = new SpellVfxMesh(transform, atlas, host, 0, initialCapacity: 6);
        seat.SetSorting(host.sortingLayerID, host.sortingOrder);
        start = nextDraw = Time.time;
        length = Mathf.Max(.01f, seconds);
        playing = true;
        LateUpdate();
    }

    void LateUpdate()
    {
        if (!playing || Time.time < nextDraw) return;
        nextDraw = Time.time + 1f / 30f - .0001f;
        float t = Mathf.Clamp01((Time.time - start) / length);
        Vector3 foot = transform.position + Vector3.up * (.78f + 1.37f * (1f - t * t));
        seat.Begin();
        AncientIceVisual.Tile(seat, AncientIceVisual.Seat, foot, 2.4612f, 1.2852f, Mathf.Clamp01(t * 4f));
        seat.Submit();
    }

    void OnDisable()
    {
        if (playing && host) host.forceRenderingOff = false;
        playing = false;
        seat?.Hide();
    }

    void OnDestroy() => seat?.Dispose();
}
