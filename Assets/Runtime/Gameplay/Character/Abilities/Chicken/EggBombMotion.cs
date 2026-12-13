using UnityEngine;

/// <summary>腿部逐帧循环与相同节拍的蛋身拉伸和贴地阴影。</summary>
[RequireComponent(typeof(GameObjectProperty), typeof(EggBombBehaviour))]
public sealed class EggBombMotion : MonoBehaviour
{
    [SerializeField] SpriteRenderer shell;
    [SerializeField] SpriteRenderer legs;
    [SerializeField] SpriteRenderer shadow;
    [SerializeField] Sprite[] runFrames;
    [SerializeField, Min(.1f)] float strideLength = 1.96f;

    static readonly Color FuseRed = new Color(1f, .17f, .12f);
    GameObjectProperty prop;
    EggBombBehaviour fuse;
    Vector3 shellBase;
    Vector3 shadowScale;
    Color shadowTint;
    Vector3 lastPosition;
    float phase;
    float runWeight;

    void Awake()
    {
        prop = GetComponent<GameObjectProperty>();
        fuse = GetComponent<EggBombBehaviour>();
        shellBase = shell.transform.localPosition;
        shadowScale = shadow.transform.localScale;
        shadowTint = shadow.color;
    }

    void OnEnable()
    {
        lastPosition = transform.position;
        phase = 0f;
        runWeight = 0f;
        legs.sprite = runFrames[0];
        shell.color = Color.white;
        shell.transform.SetLocalPositionAndRotation(shellBase, Quaternion.identity);
        shell.transform.localScale = Vector3.one;
        shadow.color = shadowTint;
        shadow.transform.localScale = shadowScale;
    }

    void LateUpdate()
    {
        Vector3 current = transform.position;
        float travel = Vector2.Distance(lastPosition, current);
        lastPosition = current;
        if (prop.isDead || (prop.IsDarkTimeStopped && !fuse.IsArmed)) return;

        bool running = !prop.IsDarkTimeStopped && !prop.isRepel && travel > .001f && travel < .5f;
        runWeight = Mathf.MoveTowards(runWeight, running ? 1f : 0f, Time.deltaTime * 9f);
        if (running) phase = Mathf.Repeat(phase + travel / strideLength, 1f);
        int frame = Mathf.Min(runFrames.Length - 1, (int)(phase * runFrames.Length));
        legs.sprite = running || runWeight > 0f ? runFrames[frame] : runFrames[0];

        float step = Mathf.Repeat(2f * frame / runFrames.Length, 1f);
        // 配合腿部图集的分腿腾空与落脚帧，两次落脚都同步压低蛋身。
        float takeoff = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.30f, .875f, step));
        float descent = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.875f, 1f, step));
        float rise = takeoff * descent * runWeight;
        float landing = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .25f, step))) * runWeight;
        float sway = Mathf.Sin(frame * (2f * Mathf.PI / runFrames.Length)) * runWeight;
        float fuseProgress = fuse.FuseProgress;
        float tremble = 0f;
        float recoil = 0f;
        if (fuse.IsArmed)
        {
            // 引信末段先压低再弹起，震颤随起爆动作收住，不改变腿部追击节奏。
            float brace = Mathf.SmoothStep(0f, 1f, (fuseProgress - .86f) / .085f);
            float release = Mathf.SmoothStep(0f, 1f, (fuseProgress - .945f) / .055f);
            recoil = -.11f * brace + .19f * release;
            float envelope = Mathf.SmoothStep(0f, 1f, fuseProgress * 12f) * (1f - .8f * release);
            tremble = Mathf.Sin(fuse.FuseElapsed * (26f + 13f * fuseProgress)) * (.015f + .078f * fuseProgress) * envelope;
        }
        float stretch = .13f * rise - .12f * landing + .055f * fuseProgress + recoil;
        shell.transform.localPosition = shellBase + new Vector3(sway * .02f + tremble, .159f * rise - .035f * landing + .48f * recoil, 0f);
        shell.transform.localRotation = Quaternion.Euler(0f, 0f, sway * -7f + tremble * 95f);
        shell.transform.localScale = new Vector3(1f - stretch * .68f, 1f + stretch, 1f);
        shell.color = Color.Lerp(Color.white, FuseRed, fuseProgress);
        shadow.transform.localScale = shadowScale * (1f - .24f * rise + .08f * landing);
        var tint = shadowTint;
        tint.a = Mathf.Clamp01(tint.a * (1f - .35f * rise + .14f * landing));
        shadow.color = tint;
    }
}
