using UnityEngine;

// One reusable sprite mask per affected unit. The shell mesh is allocated only at the first freeze.
public sealed class IceCoatingVisual : MonoBehaviour
{
    static readonly int MainTexture = Shader.PropertyToID("_MainTex");
    static readonly int Foot = Shader.PropertyToID("_Foot");
    static readonly int Cover = Shader.PropertyToID("_Cover");
    static readonly Rect Left = new Rect(2, 257, 86, 108);
    static readonly Rect Right = new Rect(94, 257, 96, 108);
    SpriteRenderer body, coating;
    BoxCollider2D hitBox;
    GameObjectProperty owner;
    Material shellMaterial;
    MaterialPropertyBlock properties;
    SpellVfxMesh shell;
    float amount, desired, transition, nextDraw;
    bool sealedIce, opening;

    public void Prepare(Material frost, Material atlas)
    {
        if (coating) return;
        owner = GetComponent<GameObjectProperty>();
        body = GetComponent<SpriteRenderer>();
        if (!body) body = GetComponentInChildren<SpriteRenderer>();
        if (!body) return;
        hitBox = GetComponent<BoxCollider2D>();
        var node = new GameObject("Climbing rime");
        node.transform.SetParent(body.transform, false);
        coating = node.AddComponent<SpriteRenderer>();
        coating.sharedMaterial = frost;
        coating.enabled = false;
        properties = new MaterialPropertyBlock();
        shellMaterial = atlas;
    }

    public void SetState(int iceLayers, bool frozen)
    {
        if (!coating) return;
        desired = Mathf.Min(iceLayers, 10) * .1f;
        bool close = frozen && iceLayers > 0;
        if (close != sealedIce)
        {
            sealedIce = close;
            opening = !close;
            transition = Time.time;
        }
        enabled = true;
        nextDraw = 0f;
    }

    void LateUpdate()
    {
        if (!coating || !owner || owner.isDead) { enabled = false; return; }
        if (!body.enabled || body.forceRenderingOff || !body.sprite)
        {
            coating.enabled = false;
            shell?.Hide();
            nextDraw = 0f;
            return;
        }

        bool change = amount != desired;
        amount = Mathf.MoveTowards(amount, desired, Time.deltaTime * (desired > amount ? 1.5f : .78f));
        bool resync = coating.sprite != body.sprite || coating.flipY != body.flipY || coating.flipX != body.flipX ||
            coating.sortingOrder != body.sortingOrder + 1 || coating.sortingLayerID != body.sortingLayerID;
        if (resync || Time.time >= nextDraw)
        {
            Bounds bounds = hitBox && hitBox.enabled ? hitBox.bounds : body.bounds;
            Vector3 foot = new Vector3(bounds.center.x, bounds.min.y, body.transform.position.z);
            float height = Mathf.Max(.01f, bounds.size.y);
            Vector3 local = body.transform.InverseTransformPoint(foot);
            float localHeight = body.transform.InverseTransformVector(Vector3.up * height).magnitude;
            properties.SetVector(Foot, new Vector4(local.x, local.y, 1f / Mathf.Max(.001f, localHeight), 0));
            properties.SetFloat(Cover, amount);
            coating.sprite = body.sprite;
            coating.flipX = body.flipX;
            coating.flipY = body.flipY;
            coating.sortingLayerID = body.sortingLayerID;
            coating.sortingOrder = body.sortingOrder + 1;
            properties.SetTexture(MainTexture, body.sprite.texture);
            coating.SetPropertyBlock(properties);
            coating.enabled = amount > .001f;
            DrawShell(foot, height, bounds.size.x);
            bool animating = change || opening || (sealedIce && Time.time - transition < .19f);
            nextDraw = animating ? Time.time + 1f / 30f - .0001f : float.PositiveInfinity;
        }
        if (desired == 0f && amount == 0f && !opening) enabled = false;
    }

    void DrawShell(Vector3 foot, float height, float width)
    {
        float age = Time.time - transition;
        if (opening && age >= .34f) opening = false;
        if (!sealedIce && !opening) { shell?.Hide(); return; }
        if (shell == null) shell = new SpellVfxMesh(transform, shellMaterial, body, 2, initialCapacity: 12);
        shell.SetSorting(body.sortingLayerID, body.sortingOrder + 2);
        float split = opening ? Mathf.SmoothStep(0f, 1f, age / .34f) : 1f - Mathf.SmoothStep(0f, 1f, age / .16f);
        float h = height * .56f;
        float w = Mathf.Clamp(width * 1.2f, height * .49f, height * .88f);
        float alpha = opening ? 1f - split * split : 1f - .50f * split;
        float gap = w * split * (opening ? .38f : .23f);
        float lift = opening ? (.13f * Mathf.Sin(split * Mathf.PI) - .09f * split) * h : 0f;
        foot += Vector3.up * (lift - .015f * height);
        h *= opening ? 1f - .32f * split : 1f - .3f * split;
        shell.Begin();
        AncientIceVisual.Tile(shell, Left, foot + Vector3.left * (w * 35f / 156f + gap), w * 86f / 156f, h, alpha);
        AncientIceVisual.Tile(shell, Right, foot + Vector3.right * (w * 30f / 156f + gap), w * 96f / 156f, h, alpha);
        shell.Submit();
    }

    void OnDisable()
    {
        amount = desired = 0f;
        sealedIce = opening = false;
        if (coating) coating.enabled = false;
        shell?.Hide();
    }

    void OnDestroy() => shell?.Dispose();
}
