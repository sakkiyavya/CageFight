using UnityEngine;

// One reusable sprite mask per affected unit. The shell mesh is allocated only at the first freeze.
public sealed class IceCoatingVisual : MonoBehaviour
{
    static readonly int MainTexture = Shader.PropertyToID("_MainTex");
    static readonly int Foot = Shader.PropertyToID("_Foot");
    static readonly int Cover = Shader.PropertyToID("_Cover");
    static readonly int ExcludeFootShadow = Shader.PropertyToID("_ExcludeFootShadow");
    [SerializeField, Tooltip("Keep the black ground shadow painted into this unit's sprites free of frost.")]
    bool excludePaintedFootShadow;
    SpriteRenderer body, coating;
    BoxCollider2D hitBox;
    GameObjectProperty owner;
    MaterialPropertyBlock properties;
    SpellVfxMesh shell;
    float amount, desired, transition, nextDraw;
    bool sealedIce, opening;

    public void Prepare(Material frost)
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
        properties.SetFloat(ExcludeFootShadow, excludePaintedFootShadow ? 1f : 0f);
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

    static readonly int Ice=Shader.PropertyToID("_Ice");
    MaterialPropertyBlock shellParams;
    void DrawShell(Vector3 foot, float height, float width)
    {
        float age = Time.time - transition;
        if (opening && age >= .34f) opening = false;
        if (!sealedIce && !opening) { shell?.Hide(); return; }
        if (shell == null) {
            shell = new SpellVfxMesh(transform, StatusArt.Ice, body, 2, initialCapacity: 6);
            shellParams=new MaterialPropertyBlock();
        }
        shell.SetSorting(body.sortingLayerID, body.sortingOrder + 2);
        float split = opening ? Mathf.SmoothStep(0f, 1f, age / .34f) : 1f - Mathf.SmoothStep(0f, 1f, age / .16f);
        float h = height * .56f;
        float w = Mathf.Clamp(width * 1.2f, height * .49f, height * .88f);
        float alpha = opening ? 1f - split * split : 1f - .50f * split;
        shell.Begin();
        Vector3 left=foot-Vector3.right*w*.78f-Vector3.up*h*.05f;
        Vector3 right=left+Vector3.right*w*1.56f;
        Vector3 up=Vector3.up*h*1.36f;
        shell.TexturedQuad(left,left+up,right+up,right,0,1,0,1,Color.white);
        shellParams.SetVector(Ice,new Vector4(split,opening?1:0,alpha,age));
        shell.SetProperties(shellParams);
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
