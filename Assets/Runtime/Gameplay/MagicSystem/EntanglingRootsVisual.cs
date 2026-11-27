using System.Collections.Generic;
using UnityEngine;

internal sealed class EntanglingRootsVisual
{
    const int Steps = 9;
    readonly Transform root;
    readonly Sprite snare;
    readonly Material material;
    readonly SpriteRenderer mound;
    readonly List<Branch> branches = new List<Branch>();

    sealed class Branch
    {
        public SpriteRenderer Coil;
        public LineRenderer Outline, Wood;
        public bool FullyGrown;
    }

    public EntanglingRootsVisual(Transform root, Sprite snare, Sprite soil, Material material)
    {
        this.root = root;
        this.snare = snare;
        this.material = material;
        mound = SpriteLayer("Broken earth", soil, -1);
    }

    SpriteRenderer SpriteLayer(string name, Sprite sprite, int order)
    {
        var r = new GameObject(name).AddComponent<SpriteRenderer>();
        r.transform.SetParent(root, false);
        r.sprite = sprite;
        r.sortingLayerName = "OnMap";
        r.sortingOrder = order;
        return r;
    }

    LineRenderer Tendril(string name, float width, Color color, int order)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.transform.SetParent(root, false);
        line.sharedMaterial = material;
        line.useWorldSpace = false;
        line.sortingLayerName = "OnMap";
        line.sortingOrder = order;
        line.startColor = line.endColor = color;
        line.startWidth = width;
        line.endWidth = width * .45f;
        line.numCornerVertices = 2;
        line.positionCount = Steps;
        return line;
    }

    public void DrawMound(float age)
    {
        mound.enabled = true;
        float rise = Mathf.SmoothStep(.08f, 1, age / .16f);
        float scale = 1.45f / mound.sprite.bounds.size.x;
        mound.transform.localScale = new Vector3(scale, scale * 1.55f * rise, 1);
    }

    public void DrawSnare(int index, Vector3 feet, float width, float age, bool visible)
    {
        if (index == branches.Count)
            branches.Add(new Branch {
                Coil = SpriteLayer("Ankle vines", snare, 3),
                Outline = Tendril("Root contour", .105f, new Color(.13f, .09f, .045f), -3),
                Wood = Tendril("Root bark", .068f, new Color(.43f, .37f, .15f), -2)
            });
        var b = branches[index];
        b.Coil.enabled = b.Outline.enabled = b.Wood.enabled = visible;
        if (!visible) return;

        // Draw the ground runner first, then raise its loop in front of the boots.
        float extend = Mathf.SmoothStep(0, 1, age / .19f);
        if (!b.FullyGrown)
        {
            float side = feet.x >= 0 ? 1f : -1f;
            Vector3 end = feet + new Vector3(-side * width * .32f, -.045f);
            for (int i = 0; i < Steps; i++)
            {
                float t = extend * i / (Steps - 1f);
                Vector3 p = end * t;
                p.y += Mathf.Sin(t * Mathf.PI) * (.12f * Mathf.Sin(t * 7f + index) - .055f);
                b.Outline.SetPosition(i, p);
                b.Wood.SetPosition(i, p);
            }
            b.FullyGrown = extend >= 1;
        }
        float grow = Mathf.SmoothStep(0, 1, (age - .09f) / .24f);
        float pulse = age >= 1 ? Mathf.Max(0f, 1f - Mathf.Repeat(age, 1f) * 5f) : 0f;
        float scale = width / snare.bounds.size.x;
        float sx = scale * grow * (1f - .065f * pulse);
        float sy = scale * grow * (1f + .10f * pulse);
        b.Coil.transform.localScale = new Vector3(sx, sy, 1);
        b.Coil.transform.localPosition = feet + Vector3.up * (snare.bounds.extents.y * sy - .13f);
    }

    public void Hide()
    {
        mound.enabled = false;
        foreach (var b in branches)
        {
            b.Coil.enabled = b.Outline.enabled = b.Wood.enabled = false;
            b.FullyGrown = false;
        }
    }
}
