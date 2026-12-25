using UnityEngine;
using static SpellVfxMesh;

/// <summary>Short world-space impacts outlive the projectile without borrowing more pool objects.</summary>
internal sealed class CatMagicImpact : MonoBehaviour
{
    private const float Duration = .26f;
    private struct Hit
    {
        public Vector3 Point, Direction;
        public Color Tint;
        public CatAttackArt.Mark Mark;
        public float Radius, Started;
    }

    private static CatMagicImpact instance;
    private readonly Hit[] hits = new Hit[12];
    private SpellVfxMesh mesh;
    private int count;

    internal static void Emit(Material material, Vector3 point, Color tint, float radius, Vector3 direction = default,
        CatAttackArt.Mark mark = CatAttackArt.Mark.Break)
    {
        var ink = CatAttackArt.Ink;
        if (ink) material = ink;
        if (!material) return;
        if (!instance)
        {
            instance = new GameObject("Cat magic impacts").AddComponent<CatMagicImpact>();
            instance.mesh = CatAttackArt.Create(instance.transform, material, null, 9);
        }
        else instance.mesh.RestoreMaterial(material);
        instance.Add(new Hit { Point = point, Direction = direction, Tint = tint, Mark = mark, Radius = radius, Started = Time.time });
    }

    private void Add(Hit hit)
    {
        if (count == hits.Length)
        {
            int oldest = 0;
            for (int i = 1; i < count; i++)
                if (hits[i].Started < hits[oldest].Started) oldest = i;
            hits[oldest] = hit;
        }
        else hits[count++] = hit;
        enabled = true;
    }

    private void LateUpdate()
    {
        mesh.Begin();
        for (int i = count - 1; i >= 0; i--)
        {
            Hit hit = hits[i];
            float life = hit.Mark == CatAttackArt.Mark.Break ? Duration : .43f;
            float age = (Time.time - hit.Started) / life;
            if (age >= 1f)
            {
                hits[i] = hits[--count];
                continue;
            }
            if (hit.Mark == CatAttackArt.Mark.Break) Draw(hit, age);
            else DrawSpellHit(hit, age);
        }
        mesh.Submit();
        enabled = count > 0;
    }

    private void Draw(Hit hit, float age)
    {
        float flash = (1f - age) * (1f - age);
        Color bright = CatProjectileVisual.Highlight(hit.Tint);
        mesh.Glow(hit.Point, hit.Radius, hit.Radius * .82f, Alpha(hit.Tint, .78f * flash));
        float punch = hit.Radius * (1.3f + .95f * Mathf.Sin(Mathf.Min(age * 3.3f, 1f) * Mathf.PI * .5f));
        Vector3 axis = hit.Direction.sqrMagnitude > .001f ? hit.Direction : Dir(hit.Point.x);
        CatAttackArt.Stamp(mesh, CatAttackArt.Mark.Break, hit.Point, axis, punch, punch * .83f,
            Alpha(Color.Lerp(hit.Tint, Color.white, .65f), 1f - Mathf.SmoothStep(0f, 1f, age)));
        for (int i = 0; i < 6; i++)
        {
            Vector3 direction = (Dir(i * 2.39996f + hit.Point.x) + hit.Direction * .28f).normalized;
            Vector3 tip = hit.Point + direction * hit.Radius * (.28f + age + i % 3 * .16f);
            mesh.Strip(tip - direction * hit.Radius * (.28f + .23f * flash), tip,
                0f, .031f * flash, Alpha(hit.Tint, 0f), Alpha(bright, 1f - age));
        }
    }

    private void DrawSpellHit(Hit hit, float age)
    {
        float open = Mathf.Sin(Mathf.Min(age * 3.6f, 1f) * Mathf.PI * .5f);
        float fade = 1f - CatProjectileVisual.Progress(.28f, 1f, age);
        float radius = hit.Radius;
        Vector3 axis = hit.Direction.sqrMagnitude > .01f ? hit.Direction : Vector3.right;
        if (hit.Mark == CatAttackArt.Mark.Detonation)
        {
            float size = radius * (.42f + 1.44f * open + .36f * age);
            CatAttackArt.Stamp(mesh, hit.Mark, hit.Point, axis, size, size * .96f, Alpha(Color.white, fade));
            mesh.Ring(hit.Point, radius * (.23f + age * 1.2f), .060f * fade, .77f,
                Alpha(hit.Tint, fade * .77f), .33f, 4.64f, 18);
        }
        else if (hit.Mark == CatAttackArt.Mark.Decree || hit.Mark == CatAttackArt.Mark.Chain)
        {
            bool decree = hit.Mark == CatAttackArt.Mark.Decree;
            float size = radius * (decree ? .95f : 1.12f);
            Vector3 at = hit.Point + Vector3.up * (decree ? (1f - open) * .75f : -.20f);
            Color ink = Alpha(Color.white, fade);
            CatAttackArt.Emblem(mesh, hit.Mark, at, size, ink);
            mesh.Ring(hit.Point, size * (.26f + (decree ? age : 1f - age) * .43f),
                .06f * fade, decree ? .55f : .42f, Alpha(hit.Tint, fade));
        }
        else
        {
            float diameter = radius * (.54f + 1.8f * open + age * .56f);
            CatAttackArt.Stamp(mesh, CatAttackArt.Mark.Ripple, hit.Point, Dir(age * 1.9f),
                diameter, diameter, Alpha(Color.white, fade));
        }
    }

    internal static void ReleaseStage()
    {
        if (!instance) return;
        instance.gameObject.SetActive(false);
        Destroy(instance.gameObject);
        instance = null;
    }

    private void OnDestroy()
    {
        mesh?.Dispose();
        if (instance == this) instance = null;
    }
}

