using UnityEngine;
using static SpellVfxMesh;

// The first five values are serialized on the field spell prefabs.
internal enum SpellImpactStyle { Statue, Cheese, Ice, Energy, Mine, Ore, Crowbar, CrowbarTrail }

/// <summary>World-space contact marks share one scene-owned mesh and can outlive a pooled projectile.</summary>
internal sealed class SpellImpactBatch : MonoBehaviour
{
    const int Capacity = 24;
    const int MaxNewPerFrame = 12;
    const float Lifetime = .3f;
    const float TrailLifetime = .11f;
    static SpellImpactBatch instance;

    struct Mark
    {
        public SpellImpactStyle style;
        public Vector3 position, axis;
        public float start;
        public int target, frame;
    }

    readonly Mark[] marks = new Mark[Capacity];
    struct PaintedContact
    {
        public SpriteRenderer chip;
        public Vector3 origin, direction;
        public float started;
    }
    readonly PaintedContact[] contacts = new PaintedContact[6];
    int nextContact;
    SpellVfxMesh mesh;
    int count, budgetFrame, newThisFrame;
    float nextFrame;

    internal static void Prepare(Material material)
    {
        material = SpellVfxMesh.BatchMaterial(material);
        if (!material) return;
        if (instance)
        {
            instance.mesh.RestoreMaterial(material);
            return;
        }
        instance = new GameObject("Spell contacts").AddComponent<SpellImpactBatch>();
        instance.mesh = new SpellVfxMesh(instance.transform, material, null, 12);
        instance.enabled = false;
    }

    internal static void ReleaseStage()
    {
        if (!instance) return;
        instance.gameObject.SetActive(false);
        Destroy(instance.gameObject);
        instance = null;
    }

    internal static void Show(SpellImpactStyle style, Vector3 position, Vector3 direction, int target = 0)
    {
        if (instance) instance.Add(style, position, direction, target);
    }

    internal static void ShowShaving(Vector3 point, Vector3 direction, Sprite chip, Material ink)
    {
        if (!instance) return;
        ref var contact = ref instance.contacts[instance.nextContact];
        instance.nextContact = (instance.nextContact + 1) % instance.contacts.Length;
        if (!contact.chip)
            contact.chip = instance.ContactLayer("Metal shaving");
        contact.chip.sharedMaterial = ink;
        contact.chip.sprite = chip;
        contact.chip.enabled = true;
        contact.origin = point;
        contact.direction = direction.sqrMagnitude > .001f ? direction.normalized : Vector3.right;
        contact.started = Time.time;
        instance.nextFrame = Time.time;
        instance.enabled = true;
    }

    SpriteRenderer ContactLayer(string label)
    {
        var node = new GameObject(label);
        node.transform.SetParent(transform, false);
        var layer = node.AddComponent<SpriteRenderer>();
        layer.sortingLayerID = SortingLayer.NameToID("OnMap");
        layer.sortingOrder = 13;
        return layer;
    }

    bool DrawContacts(float now)
    {
        bool visible = false;
        foreach (var contact in contacts)
        {
            if (!contact.chip || !contact.chip.enabled) continue;
            float t = Mathf.Clamp01((now - contact.started) / Lifetime);
            if (t >= 1f)
            {
                contact.chip.enabled = false;
                continue;
            }
            visible = true;
            float angle = Mathf.Atan2(contact.direction.y, contact.direction.x) * Mathf.Rad2Deg;
            var ink = new Color(1, 1, 1, 1f - t * t);
            contact.chip.color = ink;
            Vector3 chipPoint = contact.origin + t * (Vector3.up * .8f - contact.direction * .65f);
            contact.chip.transform.SetPositionAndRotation(chipPoint, Quaternion.Euler(0, 0, angle - 210f * t));
            contact.chip.transform.localScale = Vector3.one * (.3f / contact.chip.sprite.bounds.size.x);
        }
        return visible;
    }

    void Add(SpellImpactStyle style, Vector3 position, Vector3 direction, int target)
    {
        int frame = Time.frameCount;
        if (frame != budgetFrame)
        {
            budgetFrame = frame;
            newThisFrame = 0;
        }
        if (count == Capacity || newThisFrame == MaxNewPerFrame) return;
        // Several colliders can report the same unit during one area pulse.
        for (int i = count - 1; target != 0 && i >= 0; i--)
            if (marks[i].frame == frame && marks[i].target == target && marks[i].style == style) return;

        direction.z = 0;
        marks[count++] = new Mark {
            style = style, position = position,
            axis = direction.sqrMagnitude > .001f ? direction.normalized : Vector3.up,
            start = Time.time, frame = frame, target = target
        };
        newThisFrame++;
        enabled = true;
    }

    void LateUpdate()
    {
        float now = Time.time;
        if (Time.deltaTime <= 0 || now < nextFrame) return;
        nextFrame = now + 1f / 30f;
        mesh.Begin();
        for (int i = count - 1; i >= 0; i--)
        {
            Mark mark = marks[i];
            float t = (now - mark.start) / (mark.style == SpellImpactStyle.CrowbarTrail ? TrailLifetime : Lifetime);
            if (t >= 1)
            {
                marks[i] = marks[--count];
                continue;
            }
            Draw(mark, Mathf.Clamp01(t));
        }
        mesh.Submit();
        bool painted = DrawContacts(now);
        enabled = count > 0 || painted;
    }

    void Draw(Mark mark, float t)
    {
        float fade = 1 - t * t;
        float travel = t * (2 - t);
        Vector3 p = mark.position;
        Vector3 axis = mark.axis;
        Vector3 side = new Vector3(-axis.y, axis.x);
        switch (mark.style)
        {
            case SpellImpactStyle.Statue:
                Color blue = new Color(.38f, .78f, 1f, fade);
                Vector3 bend = p + side * (.16f + .08f * travel);
                Vector3 tip = p + axis * (.34f + .36f * travel);
                mesh.Strip(p - axis * .46f, bend, .015f, .085f, blue, Alpha(Color.white, fade));
                mesh.Strip(bend, p + axis * .11f - side * .13f, .085f, .06f, blue, blue);
                mesh.Strip(p + axis * .11f - side * .13f, tip, .06f, 0, blue, blue);
                break;
            case SpellImpactStyle.Cheese:
                Color gold = new Color(1, .78f, .26f, fade);
                for (int i = 0; i < 2; i++)
                {
                    Vector3 top = p + Vector3.up * (.12f + travel * .53f + i * .23f);
                    mesh.Strip(top - new Vector3(.22f, .16f), top, .018f, .055f, gold, gold);
                    mesh.Strip(top, top + new Vector3(.22f, -.16f), .055f, .018f, gold, gold);
                }
                break;
            case SpellImpactStyle.CrowbarTrail:
                mesh.Strip(p - axis * .47f, p, .012f, .085f,
                    new Color(.43f, .65f, .74f, 0), new Color(.86f, .96f, 1, fade * .67f));
                break;
            case SpellImpactStyle.Ice:
                Shards(p, Vector3.up, .25f, travel, new Color(.39f, .88f, 1, fade));
                break;
            case SpellImpactStyle.Mine:
                Color green = new Color(.25f, 1, .58f, fade);
                for (int i = -1; i <= 1; i++)
                {
                    Vector3 root = p + new Vector3(i * .15f, -.26f);
                    Vector3 split = root + new Vector3(.14f, .22f + travel * .13f);
                    mesh.Strip(root, split, .016f, .068f * fade, green, green);
                    mesh.Strip(split, split + new Vector3(-.09f, .24f + travel * .22f),
                        .068f * fade, 0, green, Alpha(Color.white, fade));
                }
                break;
            case SpellImpactStyle.Ore:
                Shards(p, axis, .92f, travel, new Color(1f, .49f, .13f, fade));
                break;
            case SpellImpactStyle.Energy:
                Color violet = new Color(.83f, .48f, 1, fade);
                mesh.Crystal(p + axis * travel * .38f, axis, .85f * fade, .15f, violet);
                mesh.Strip(p - side * (.18f + travel * .42f), p + side * (.18f + travel * .42f),
                    .065f * fade, .014f, Alpha(Color.white, fade), violet);
                break;
            case SpellImpactStyle.Crowbar:
                Color brass = new Color(1, .75f, .27f, fade);
                for (int i = -1; i <= 1; i++)
                {
                    Vector3 d = (axis + side * i * .95f).normalized;
                    Vector3 basePoint = p + d * (.05f + travel * .52f);
                    mesh.Strip(basePoint, basePoint + d * (.37f * fade), .055f * fade, 0,
                        Alpha(Color.white, fade), brass);
                }
                break;
        }
    }

    void Shards(Vector3 p, Vector3 axis, float spread, float travel, Color tint)
    {
        Vector3 side = new Vector3(-axis.y, axis.x);
        for (int i = -1; i <= 1; i++)
        {
            Vector3 d = (axis * (i == 0 ? 1 : .58f) + side * (i * spread)).normalized;
            Vector3 foot = p + d * (.08f + travel * (i == 0 ? .48f : .33f));
            mesh.Crystal(foot, d, (i == 0 ? .46f : .32f) * (1 - .5f * travel), .075f, tint);
        }
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        mesh?.Dispose();
    }
}
