using UnityEngine;
using static SpellVfxMesh;

/// <summary>Short-lived troop effects use their own mesh and admission limits.</summary>
internal sealed class MeleeFeedbackBatch : MonoBehaviour
{
    internal enum Cue { Ground, Swing, Hit }

    private const float UpdateInterval = 1f / 30f;
    private static MeleeFeedbackBatch instance;
    private static Camera view;
    private static int viewFrame = -1;

    private struct Mark
    {
        public TroopMeleeFeedback.Style style;
        public Cue cue;
        public Vector3 position, facing;
        public float started, lifetime;
    }

    private readonly Mark[] lightMarks = new Mark[16];
    private readonly Mark[] heavy = new Mark[8];
    private int lightCount, heavyCount;
    private int lightAdded, heavyAdded, budgetFrame = -1;
    private SpellVfxMesh mesh;
    private float nextUpdate;

    internal static void Show(Material material, TroopMeleeFeedback.Style style, Cue cue, Vector3 position, Vector3 facing)
    {
        if (!IsNearView(position)) return;
        material = SpellVfxMesh.BatchMaterial(material);
        if (!material) return;
        if (!instance)
        {
            instance = new GameObject("Melee attack effects").AddComponent<MeleeFeedbackBatch>();
            instance.mesh = new SpellVfxMesh(instance.transform, material, null, 11);
        }
        else instance.mesh.RestoreMaterial(material);

        instance.Add(style, cue, position, facing.x < 0f ? Vector3.left : Vector3.right);
    }

    internal static void ReleaseStage()
    {
        view = null;
        viewFrame = -1;
        if (!instance) return;
        instance.gameObject.SetActive(false);
        Destroy(instance.gameObject);
        instance = null;
    }

    private static bool IsNearView(Vector3 position)
    {
        if (viewFrame != Time.frameCount)
        {
            viewFrame = Time.frameCount;
            view = Camera.main;
        }
        if (!view) return true;
        Vector3 visible = view.WorldToViewportPoint(position);
        return visible.z > 0f && visible.x >= -.10f && visible.x <= 1.10f &&
            visible.y >= -.15f && visible.y <= 1.15f;
    }

    private void Add(TroopMeleeFeedback.Style style, Cue cue, Vector3 position, Vector3 facing)
    {
        int frame = Time.frameCount;
        if (frame != budgetFrame)
        {
            budgetFrame = frame;
            lightAdded = heavyAdded = 0;
        }

        bool detailed = style == TroopMeleeFeedback.Style.Shield || style == TroopMeleeFeedback.Style.Fist ||
            style == TroopMeleeFeedback.Style.Club;
        var mark = new Mark
        {
            style = style, cue = cue, position = position, facing = facing,
            started = Time.time, lifetime = cue == Cue.Swing ? (detailed ? .22f : .15f) : (detailed ? .29f : .17f)
        };
        bool accepted = detailed
            ? Store(heavy, ref heavyCount, ref heavyAdded, mark, 5)
            : Store(lightMarks, ref lightCount, ref lightAdded, mark, 8);
        if (!accepted) return;

        if (!enabled)
        {
            nextUpdate = mark.started;
            enabled = true;
        }
    }

    private static bool Store(Mark[] buffer, ref int count, ref int added, Mark mark, int frameLimit)
    {
        int limit = mark.cue == Cue.Hit ? frameLimit : frameLimit - 2;
        if (added >= limit) return false;
        if (count < buffer.Length)
        {
            buffer[count++] = mark;
        }
        else
        {
            // When full, prefer a genuine contact over decorative dust or a swing.
            int replace = -1;
            for (int i = 0; i < count; i++)
            {
                if (buffer[i].started + buffer[i].lifetime <= mark.started)
                {
                    replace = i;
                    break;
                }
                if (buffer[i].cue >= mark.cue) continue;
                if (replace < 0 || buffer[i].cue < buffer[replace].cue ||
                    (buffer[i].cue == buffer[replace].cue && buffer[i].started < buffer[replace].started))
                    replace = i;
            }
            if (replace < 0) return false;
            buffer[replace] = mark;
        }
        added++;
        return true;
    }

    private void LateUpdate()
    {
        float now = Time.time;
        if (Time.deltaTime <= 0f || now < nextUpdate) return;
        nextUpdate = now + UpdateInterval;
        mesh.Begin();
        DrawBuffer(heavy, ref heavyCount, now, true);
        DrawBuffer(lightMarks, ref lightCount, now, false);
        mesh.Submit();
        enabled = lightCount + heavyCount > 0;
    }

    private void DrawBuffer(Mark[] buffer, ref int count, float now, bool detailed)
    {
        for (int i = count - 1; i >= 0; i--)
        {
            var mark = buffer[i];
            float age = (now - mark.started) / mark.lifetime;
            if (age >= 1f)
            {
                buffer[i] = buffer[--count];
                continue;
            }

            if (mark.cue == Cue.Swing) DrawSwing(mark, age, detailed);
            else if (mark.cue == Cue.Hit) DrawHit(mark, age, detailed);
            else DrawGround(mark, age, detailed);
        }
    }

    private static Color Tint(TroopMeleeFeedback.Style style) => style switch
    {
        TroopMeleeFeedback.Style.Shield => new Color(.48f, .69f, .76f),
        TroopMeleeFeedback.Style.Fist => new Color(.91f, .51f, .25f),
        TroopMeleeFeedback.Style.Club => new Color(.98f, .60f, .27f),
        TroopMeleeFeedback.Style.Staff => new Color(.89f, .71f, .44f),
        _ => new Color(.76f, .42f, .20f)
    };

    private static readonly Color Edge = new Color(1f, .89f, .67f);
    private static readonly Color Earth = new Color(.72f, .48f, .28f);

    private void DrawSwing(Mark mark, float age, bool detailed)
    {
        Vector2 start, control, end;
        switch (mark.style)
        {
            case TroopMeleeFeedback.Style.Club:
                start = new Vector2(-.31f, 1.73f);
                control = new Vector2(1.84f, 1.72f);
                end = new Vector2(1.22f, .10f);
                break;
            case TroopMeleeFeedback.Style.Staff:
                start = new Vector2(.21f, 1.71f);
                control = new Vector2(1.51f, 1.51f);
                end = new Vector2(1.19f, .28f);
                break;
            case TroopMeleeFeedback.Style.Shield:
                start = new Vector2(.05f, 1.20f);
                control = new Vector2(1.81f, .89f);
                end = new Vector2(1.57f, .62f);
                break;
            case TroopMeleeFeedback.Style.Fist:
                start = new Vector2(.46f, 1.58f);
                control = new Vector2(1.72f, 1.67f);
                end = new Vector2(2.18f, 1.38f);
                break;
            default:
                start = new Vector2(.20f, 1.49f);
                control = new Vector2(1.21f, 1.36f);
                end = new Vector2(.68f, .06f);
                break;
        }

        float head = Mathf.Clamp01(.2f + age * 2.45f);
        float tail = Mathf.Max(0f, head - .71f + .60f * age);
        float fade = 1f - age;
        Color tint = Tint(mark.style);
        Vector3 previous = ArcPoint(mark, start, control, end, tail);
        int steps = detailed ? 6 : 4;
        float width = detailed ? .15f : .075f;
        for (int i = 1; i <= steps; i++)
        {
            float u = (i - 1f) / steps;
            float v = (float)i / steps;
            Vector3 next = ArcPoint(mark, start, control, end, Mathf.Lerp(tail, head, v));
            mesh.Strip(previous, next, width * u, width * v, Alpha(tint, fade * u * .68f), Alpha(tint, fade * v));
            if (detailed)
                mesh.Strip(previous, next, .047f * u, .047f * v, Alpha(Edge, fade * u), Alpha(Edge, fade * v));
            previous = next;
        }
    }

    private static Vector3 ArcPoint(Mark mark, Vector2 start, Vector2 bend, Vector2 end, float t)
    {
        Vector2 p = Vector2.Lerp(Vector2.Lerp(start, bend, t), Vector2.Lerp(bend, end, t), t);
        return mark.position + mark.facing * p.x + Vector3.up * p.y;
    }

    private void DrawHit(Mark mark, float age, bool detailed)
    {
        float fade = 1f - age;
        var tint = Tint(mark.style);
        if (detailed)
        {
            float flash = Mathf.Max(0f, 1f - age * 3f);
            mesh.Glow(mark.position, .46f, .35f, Alpha(tint, flash));
        }

        int count = detailed ? 5 : 2;
        for (int i = 0; i < count; i++)
        {
            float angle = Mathf.Lerp(-.84f, .96f, (float)i / (count - 1));
            Vector3 ray = -mark.facing * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle);
            float distance = detailed ? .85f : .34f;
            Vector3 spark = mark.position + ray * (.09f + age * distance);
            float length = detailed ? .36f + .07f * (i % 2) : .21f;
            mesh.Strip(spark, spark + ray * (length * fade), (detailed ? .052f : .033f) * fade, 0f,
                Alpha(Edge, fade), Alpha(tint, fade * .58f));
        }
    }

    private void DrawGround(Mark mark, float age, bool detailed)
    {
        float fade = 1f - age;
        if (detailed)
            mesh.Glow(mark.position + Vector3.up * (.07f + age * .16f), .32f + age * .64f,
                .14f + age * .22f, Alpha(Earth, .66f * fade * fade));
        int count = detailed ? 4 : 1;
        for (int i = 0; i < count; i++)
        {
            float offset = (i - (count - 1) * .5f) * .23f;
            Vector3 flight = mark.facing * offset * 2.4f + Vector3.up * (.44f + .15f * (i % 2));
            Vector3 chip = mark.position + mark.facing * offset +
                flight * (age * (2f - age)) - Vector3.up * (.36f * age * age);
            mesh.Crystal(chip, Dir(.62f + i * 1.7f + age * 3.8f),
                (.11f + .045f * (i % 2)) * fade, .051f * fade, Alpha(Earth, fade));
        }
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        mesh?.Dispose();
    }
}
