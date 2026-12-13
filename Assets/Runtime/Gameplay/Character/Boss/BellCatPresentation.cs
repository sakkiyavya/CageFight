using UnityEngine;
using Act = BellCatEncounter.Action;

/// <summary>三更。动作、落点和预警共用战斗时钟。只移动演出层，不移动碰撞体和占地。</summary>
[DisallowMultipleComponent, RequireComponent(typeof(BellCatEncounter), typeof(SpriteRenderer))]
public sealed class BellCatPresentation : MonoBehaviour
{
    [SerializeField] Sprite[] poses;
    [SerializeField] AudioClip[] sounds;

    // 0～13 为交替行走，14、15 为左右脚收步，16 起为待机与攻击原画。
    const int IdlePose = 16, KneelPose = 92;
    BellCatWalk walk;
    Vector3 lastFootprint;
    float dustAge;
    // 预制体上的高清立绘用于静止展示。短暂收招沿用动作图集，避免连击间只跳回立绘一帧。
    Sprite restingSprite;
    float restDelay;

    readonly struct Key
    {
        public readonly float at;
        public readonly int cel;
        public Key(float time, int frame) { at = time; cel = frame; }
    }

    static readonly Key[][] Tracks =
    {
        null,
        // 横扫：先收爪，再加速穿过打击点，逐渐卸力回架。
        new Key[] {
            new(0,16), new(.095f,17), new(.19f,18), new(.31f,19), new(.46f,20),
            new(.58f,21), new(.65f,22), new(.70f,23), new(.75f,24), new(.805f,25),
            new(.87f,26), new(.95f,27), new(1.04f,28), new(1.15f,29),
            new(1.28f,30), new(1.43f,31), new(1.55f,16)
        },
        // 低扑：四肢支撑、沉肩、探爪。双脚后蹬的位移已经画在角色内部。
        new Key[] {
            new(0,64), new(.09f,65), new(.18f,66), new(.27f,67), new(.36f,68),
            new(.46f,69), new(.54f,70), new(.605f,71), new(.66f,72), new(.705f,73),
            new(.75f,74), new(.855f,75), new(.97f,76), new(1.12f,77),
            new(1.29f,78), new(1.44f,79), new(1.55f,16)
        },
        // 双拳砸地：与图鉴使用同一个动作采样。
        new Key[] {
            new(0,32), new(.115f,33), new(.235f,34), new(.355f,35), new(.50f,36),
            new(.635f,37), new(.79f,38), new(.965f,37), new(1.015f,39),
            new(1.065f,40), new(1.11f,41), new(1.15f,42), new(1.23f,43),
            new(1.43f,44), new(1.66f,43), new(1.79f,42), new(1.91f,45),
            new(2.05f,46), new(2.22f,47), new(2.35f,16)
        },
        // 抚钟、仰头、鸣叫与收手。持续音用相邻的张口原画衔接。
        new Key[] {
            new(0,48), new(.13f,49), new(.26f,50), new(.405f,51), new(.55f,52),
            new(.69f,53), new(.81f,54), new(.92f,55), new(1.02f,56), new(1.10f,57),
            new(1.19f,58), new(1.30f,59), new(1.49f,58), new(1.67f,57), new(1.80f,58),
            new(1.95f,59), new(2.16f,58), new(2.35f,57), new(2.5f,60), new(2.64f,56),
            new(2.75f,55), new(2.86f,54), new(2.96f,61), new(3.07f,62), new(3.2f,63)
        },
        // 三震共用双拳的蓄力和落地帧，第三震接腾空、跪地、起身。共 29 张原画。
        new Key[] {
            new(0,32), new(.12f,33), new(.25f,34), new(.39f,35), new(.56f,36),
            new(.72f,37), new(.91f,38), new(1.23f,37), new(1.32f,39), new(1.39f,40),
            new(1.45f,41), new(1.50f,42), new(1.56f,43), new(1.65f,44), new(1.75f,42),
            new(1.83f,45), new(1.91f,34), new(1.985f,35), new(2.06f,36), new(2.13f,37),
            new(2.20f,38), new(2.27f,39), new(2.32f,40), new(2.36f,41), new(2.40f,42),
            new(2.46f,43), new(2.54f,45), new(2.605f,81), new(2.67f,82), new(2.72f,83),
            new(2.77f,84), new(2.83f,85), new(2.90f,86), new(2.98f,87), new(3.08f,88),
            new(3.17f,89), new(3.24f,90), new(3.30f,91), new(3.39f,92), new(3.56f,91),
            new(3.76f,92), new(7,93), new(7.15f,94), new(7.28f,95), new(7.42f,32)
        }
    };

    readonly BellCatInk ink = new();
    BellCatEncounter combat;
    GameObjectProperty unit;
    CharacterHealth health;
    SpriteRenderer body, pose, barFill, barFrame;
    Camera battleCamera;
    Vector3 lastPosition;
    Act lastAction;
    float direction;
    bool tired, dead;

    void Awake()
    {
        combat = GetComponent<BellCatEncounter>();
        unit = GetComponent<GameObjectProperty>();
        health = GetComponent<CharacterHealth>();
        body = GetComponent<SpriteRenderer>();
        restingSprite = body.sprite;
        if (health.HpBarUp) barFill = health.HpBarUp.GetComponent<SpriteRenderer>();
        if (health.HpBarBottom) barFrame = health.HpBarBottom.GetComponent<SpriteRenderer>();
    }

    void OnEnable()
    {
        lastAction = Act.Idle;
        restDelay = 0;
        body.sprite = restingSprite;
        lastPosition = transform.position;
        walk = default;
        dustAge = 1;
        tired = dead = false;
        health.Died += Die;
    }

    void Start()
    {
        battleCamera = Camera.main;
        pose = new GameObject("三更动作") { layer = gameObject.layer }.AddComponent<SpriteRenderer>();
        pose.transform.SetParent(transform, false);
        pose.sortingLayerID = body.sortingLayerID;
        pose.enabled = false;
        ink.back.Attach(body, "三更 · 钟影");
        ink.front.Attach(body, "三更 · 飞墨");
    }

    void OnDestroy()
    {
        ink.back.Dispose();
        ink.front.Dispose();
    }

    void OnDisable()
    {
        health.Died -= Die;
        Restore();
    }

    void Restore()
    {
        walk = default;
        if (body) body.forceRenderingOff = false;
        HideBar(false);
        if (pose) pose.enabled = false;
        ink.front.Hide();
        ink.back.Hide();
    }

    void Die(GameObject _)
    {
        if (dead) return;
        dead = true;
        Restore();
        body.sprite = poses[KneelPose];
        Sound(7);
    }

    void Sound(int index)
    {
        if (sounds[index] && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(sounds[index], index == 0 ? 125u : 44u, transform, index == 0 ? .63f : .82f);
    }

    // 图鉴只读取原画，不实例化战斗对象，也不触发伤害或音效。
    internal Sprite SlamPose(float time) => poses[SampleKey(Tracks[(int)Act.Slam], time)];

    void LateUpdate()
    {
        if (unit.isDead || dead || !pose) return;
        var state = combat.Current;
        float t = combat.Elapsed;
        direction = combat.Facing;
        ink.Begin();
        if (state != lastAction && state != Act.Idle) Sound((int)state);
        if (!tired && combat.IsExhausted) Sound(6);
        tired = combat.IsExhausted;
        bool acting = state != Act.Idle;
        HideBar(state == Act.Ultimate && t > 2.66f && t < 3.38f);
        body.forceRenderingOff = acting;
        pose.enabled = acting;
        if (!acting)
        {
            ink.Shadow(0);
            Locomotion();
        }
        else
        {
            restDelay = .45f;
            dustAge = 1;
            Atmosphere(state, t);
            var keys = Tracks[(int)state];
            // 只替换横扫前的待机保持帧。收步时角色原点、预警和出手时间不变。
            bool planting = state == Act.Swipe && t < keys[1].at;
            int cel = planting ? walk.Settle((t + Time.deltaTime) / keys[1].at, IdlePose) : SampleKey(keys, t);
            if (!planting) walk = default;
            float height = Sample(cel, t);
            ink.Shadow(height);
            var clapper = Clapper(cel);
            ink.ActFrame(state, t, transform.InverseTransformPoint(combat.ImpactCenter),
                new Vector2(-clapper.x, height + clapper.y));
        }
        Marks();
        ink.back.Submit(body,-1);
        ink.front.Submit(body,4);
        lastAction = state;
        lastPosition = transform.position;
    }

    Vector3 Point(float forward, float height) => transform.position + new Vector3(direction * forward, height);

    void HideBar(bool hide)
    {
        if (barFill) barFill.forceRenderingOff = hide;
        if (barFrame) barFrame.forceRenderingOff = hide;
    }

    // 只在战场背景层上方铺色，不改相机、地图材质或其他单位的状态。
    void Atmosphere(Act state, float t)
    {
        if (state < Act.Slam || !battleCamera || (!body.isVisible && !pose.isVisible)) return;
        float height = battleCamera.orthographicSize * 1.05f;
        Vector3 extent = transform.InverseTransformVector(new Vector3(height * battleCamera.aspect, height));
        ink.Atmosphere(state, t, transform.InverseTransformPoint(battleCamera.transform.position),
            new Vector2(Mathf.Abs(extent.x), Mathf.Abs(extent.y)));
    }

    void Locomotion()
    {
        float scale = Mathf.Abs(transform.lossyScale.x);
        int index = walk.Sample(transform.position - lastPosition, scale, IdlePose,
            unit.isRepel || unit.RootSpell || unit.MinecartCarrier, out bool landing);
        restDelay = Mathf.Max(0, restDelay - Time.deltaTime);
        body.sprite = index == IdlePose && restDelay <= 0 && restingSprite ? restingSprite : poses[index];
        if (landing)
        {
            Sound(0);
            lastFootprint = Point(BellCatWalk.LandingX * scale, 0);
            dustAge = 0;
        }
        if (dustAge < .38f)
        {
            ink.Step(transform.InverseTransformPoint(lastFootprint), dustAge);
            if (!unit.IsDarkTimeStopped) dustAge += Time.deltaTime;
        }
    }

    static int SampleKey(Key[] keys, float t)
    {
        int i = 0;
        while (i + 1 < keys.Length && keys[i + 1].at <= t) ++i;
        return keys[i].cel;
    }

    float Sample(int cel, float t)
    {
        // 横向重心已画在每张原画内，脚底始终跟随本体。第三震只在垂直方向跳起。
        float height = 0f;
        if (combat.Current == Act.Ultimate && t > 2.72f && t < 3.30f)
        {
            float u = (t - 2.72f) / .58f;
            height = 4 * 2.32f * u * (1 - u);
        }
        pose.sprite = poses[cel];
        pose.sortingOrder = body.sortingOrder;
        pose.flipX = body.flipX;
        pose.transform.localPosition = Vector3.up * height;
        pose.color = body.color;
        return height;
    }

    // 按分镜中铜钟下沿的位置挂光，避免蓄力和腾空时灯光脱离钟体。
    static Vector2 Clapper(int cel)
    {
        switch (cel)
        {
            case 81: case 82: return new Vector2(3f, 3.98f);
            case 83: return new Vector2(2.95f, 4.55f);
            case 84: return new Vector2(3.04f, 4.28f);
            case 85: return new Vector2(2.96f, 4f);
            case 86: case 87: case 88: return new Vector2(3f, 3.55f);
            case 89: return new Vector2(3f, 4.25f);
            case 90: return new Vector2(2.72f, 4.45f);
            case 91: case 92: case 93: return new Vector2(2.46f, 3.76f);
            case 94: return new Vector2(2.73f, 4.1f);
        }
        if (cel >= 48 && cel <= 63) return new Vector2(2.78f, 4.47f);
        if (cel >= 41 && cel <= 45) return new Vector2(2.84f, 4.46f);
        return new Vector2(2.83f, 4.31f);
    }

    void Marks()
    {
        var targets = combat.CursedTargets;
        for (int i = 0; i < targets.Count; ++i)
        {
            var target = targets[i];
            if (!target || target.isDead) continue;
            Vector3 at = target.transform.position;
            float top = target.TryGetComponent<SpriteRenderer>(out var r) && r.sprite ? r.bounds.max.y : at.y + 2;
            at.y = top + .65f;
            ink.Mark(transform.InverseTransformPoint(at), Time.time, i);
        }
    }
}
