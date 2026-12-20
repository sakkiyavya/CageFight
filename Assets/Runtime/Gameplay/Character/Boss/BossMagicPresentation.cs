using UnityEngine;

/// <summary>
/// 两个首领的战斗表现。只消费所属行为的命中计数和帧姿态；所有图层随预制体入池，
/// 不创建临时单位，不改变角色渲染器、命中时刻、伤害和占格。
/// </summary>
[DisallowMultipleComponent, RequireComponent(typeof(GameObjectProperty), typeof(SpriteRenderer))]
public sealed class BossMagicPresentation : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _seal, _echo, _aura, _hand, _flame;
    [SerializeField] private SpriteRenderer _legacyRite, _heal, _mist;
    [SerializeField] private LineRenderer _thread;
    [SerializeField] private Sprite[] _handPoses;
    [SerializeField] private Vector2[] _handCenters;

    private const int Knots = 17;
    private const float ChimeLength = .91f;
    private GameObjectProperty _unit;
    private ShadowCaptainBehaviour _captain;
    private ShadowGuardBehaviour _guard;
    private BellTigerBehaviour _tiger;
    private SpriteRenderer _body;
    private BossMagicPresentation _caster;
    private ShadowCaptainBehaviour _observed;
    private readonly Vector3[] _curve = new Vector3[Knots];
    private Sprite _lastPose;
    private Vector2 _handOffset, _firstPoint, _secondPoint, _blast;
    private int _lastWave, _lastBasic, _lastCannon, _revived;
    private float _firstTime, _secondTime, _summonTime, _burstTime, _healTime, _shotTime, _salt;
    private bool _summoning, _healing, _shown, _ready;

    /// <summary>实测牵引是否仍然连接到当前召唤者。</summary>
    public bool Tethered => _thread && _thread.enabled;
    /// <summary>肖像和战斗勾线使用同一姿态。按当前实际播放的手绘帧取锚点，受击挤压和镜像跟随模型。</summary>
    public Vector3 Palm
    {
        get
        {
            Sprite frame = _body.sprite;
            if (!_captain || !_ready) return transform.position;
            if (frame != _lastPose)
            {
                _lastPose = frame;
                _handOffset = _handCenters[0];
                for (int i = 0; i < _handPoses.Length; i++)
                {
                    if (_handPoses[i] != frame) continue;
                    _handOffset = _handCenters[i];
                    break;
                }
            }
            return transform.TransformPoint(_handOffset);
        }
    }

    private void Awake()
    {
        _unit = GetComponent<GameObjectProperty>();
        _body = GetComponent<SpriteRenderer>();
        TryGetComponent(out _tiger);
        TryGetComponent(out _guard);
        TryGetComponent(out _captain);
        _ready = _seal && _echo && _hand && (_tiger || (_guard && _aura && _mist && _heal && _thread) ||
            (_captain && _aura && _flame && _legacyRite && _handPoses.Length == 78 && _handCenters.Length == 78));
        if (!_ready)
        {
            Debug.LogError("首领法术表现缺少图层、动作或掌心锚点，检查 BossMagicPresentation。", this);
            return;
        }
        _salt = (GetInstanceID() & 255) * .037f;
        if (_thread)
        {
            // 线穿过坐骑前方，众线汇合处减淡，不让六条叠加成一整片亮斑。
            _thread.sortingOrder = _body.sortingOrder + 1;
            _thread.widthMultiplier = .84f;
            _thread.startColor = new Color(1f, 1f, 1f, .48f);
            _thread.endColor = new Color(1f, 1f, 1f, .87f);
        }
        if (_aura) _aura.transform.localRotation = Quaternion.Euler(0f, 0f, _salt * 66f);
        // 旧仪式仍由 DarkMageEffects 负责声音，图像改用可扭动的符纹。
        if (_legacyRite) _legacyRite.forceRenderingOff = true;
    }

    private void OnEnable() => ResetPaint();
    private void OnDisable() => ResetPaint();

    /// <summary>停止全部余辉和拖影并清除跨池引用，首次出场和再次入池共用。</summary>
    private void ResetPaint()
    {
        _lastWave = _lastBasic = _lastCannon = _revived = 0;
        _firstTime = _secondTime = _summonTime = _burstTime = _healTime = _shotTime = float.NegativeInfinity;
        _summoning = _healing = _shown = false;
        _caster = null;
        _observed = null;
        _lastPose = null;
        Hide(_seal);
        Hide(_echo);
        Hide(_hand);
        Hide(_aura);
        Hide(_flame);
        Hide(_thread);
    }

    private void LateUpdate()
    {
        if (!_ready) return;
        if (_unit.isDead)
        {
            if (_shown) ResetPaint();
            return;
        }
        _shown = true;
        float now = Time.time;
        if (_tiger) Chime(now);
        else if (_captain) Captain(now);
        else Guard(now);
    }

    /// <summary>每响按新的中心散开，前一响仍可在地面留有衰减的波尾。贴身短闪移至钟口。</summary>
    private void Chime(float now)
    {
        int hits = _tiger.WaveCount;
        if (hits != _lastWave)
        {
            _lastWave = hits;
            if ((hits & 1) == 1)
            {
                _firstTime = now;
                _firstPoint = transform.position;
            }
            else
            {
                _secondTime = now;
                _secondPoint = transform.position;
            }
        }
        Wave(_seal, _firstPoint, now - _firstTime);
        Wave(_echo, _secondPoint, now - _secondTime);
        float flash = (now - Mathf.Max(_firstTime, _secondTime)) / .31f;
        if (flash >= 1f) Hide(_hand);
        else
        {
            Vector3 mouth = transform.TransformPoint(-1.17f, 1.94f, 0f);
            Layer(_hand, mouth, 1.7f + flash, 1.4f + flash, 1f - flash);
        }
    }

    private static void Wave(SpriteRenderer layer, Vector2 point, float age)
    {
        if (age >= ChimeLength) { Hide(layer); return; }
        float p = Mathf.Clamp01(age / .66f);
        float radius = .12f + .88f * (1f - (1f - p) * (1f - p)) + .055f * age;
        float opacity = .91f * (1f - Mathf.SmoothStep(0f, 1f, age / ChimeLength));
        Layer(layer, point, 17.4f * radius, 11.5f * radius, opacity);
    }

    private void Captain(float now)
    {
        bool bound = _captain.IsBound;
        string action = _captain.CurrentAction;
        bool chanting = action == "Summon";
        if (!_summoning && chanting) _summonTime = now;
        _summoning = chanting;
        if (_captain.BasicCount != _lastBasic)
        {
            _lastBasic = _captain.BasicCount;
            if ((_lastBasic & 1) == 0)
            {
                _burstTime = now;
                _blast = _captain.StrikePoint;
            }
        }
        if (_lastCannon != _captain.CannonCount)
        {
            _lastCannon = _captain.CannonCount;
            _shotTime = now;
        }
        if (_revived != _captain.RevivalCount)
        {
            _revived = _captain.RevivalCount;
            _healTime = now;
        }
        float t = (now - _summonTime) / 1.28f;
        bool healing = action == "Heal";
        bool firing = action == "Cannon";
        if (t < 1f)
        {
            float radii = Mathf.SmoothStep(.6f, 1f, t * 1.95f);
            Layer(_seal, transform.position, radii * 7.1f, radii * 3.8f, Mathf.Min(1f, (1f - t) * 3f));
        }
        else if (healing) Layer(_seal, transform.position, 5.2f, 2.65f, .62f);
        else Hide(_seal);
        float burst = (now - _burstTime) / .7f;
        if (burst < 1f)
        {
            float spread = .55f + .58f * Mathf.Clamp01(burst * 3.3f);
            float height = 3.15f + 1.4f * Mathf.Sin(3.14f * burst);
            Layer(_flame, _blast + Vector2.up * (height * .36f + burst * .38f), 4.75f * spread,
                height, 1f - Mathf.SmoothStep(0f, 1f, burst));
            Layer(_echo, _blast, 5.1f * spread, 3.2f * spread, 1f - burst * burst);
        }
        else
        {
            Hide(_flame);
            if (action == "Pulse") Layer(_echo, _captain.StrikePoint, 5.1f, 3.2f, .51f);
            else Hide(_echo);
        }
        float energy = Mathf.Max(0f, Mathf.Max(1f - (now - _shotTime) / .36f, 1f - (now - _healTime) / .47f));
        if (bound || chanting || firing || healing || energy > 0f)
        {
            float size = (firing ? 1.28f : healing || chanting ? 1.01f : .69f) + .85f * energy;
            Layer(_hand, Palm, size, size, .77f + energy * .23f);
        }
        else Hide(_hand);
        if (bound) Layer(_aura, transform.TransformPoint(0, 1.82f, 0), 7.12f, 6.15f, .82f);
        else Hide(_aura);
    }

    /// <summary>只要对象重新入池，黑线就必须重新获得当前召唤者，旧队长的坐标不会泄漏到下一波。</summary>
    private void Guard(float now)
    {
        if (_guard.Captain != _observed)
        {
            _caster = null;
            _observed = _guard.Captain;
            if (_observed) _observed.TryGetComponent(out _caster);
            _summonTime = now;
        }
        if (_revived != _guard.RevivalCount)
        {
            _revived = _guard.RevivalCount;
            _summonTime = now;
        }
        if (_heal.enabled && !_healing) _healTime = now;
        _healing = _heal.enabled;
        float age = (now - _summonTime) / .96f;
        float healing = (now - _healTime) / .87f;
        bool linked = _guard.IsBound && _caster && _caster.isActiveAndEnabled && !_caster._unit.isDead;
        Vector3 foot = transform.position;
        if (age < 1f)
        {
            float r = Mathf.Lerp(.7f, 1.14f, Mathf.Sqrt(age));
            Layer(_seal, foot, 3.09f * r, 1.74f * r, Mathf.Min(1f, 2.3f * (1f - age)));
        }
        else Hide(_seal);
        if (healing < 1f)
        {
            Layer(_echo, foot + Vector3.up * (healing * 1.8f), 2.2f - healing * .62f, .84f,
                .79f * (1f - healing * healing));
        }
        else if (age < .79f)
            Layer(_echo, foot + Vector3.up * (age * 2.13f), 2.39f + age * .53f, 1.22f, .82f * (1f - age));
        else Hide(_echo);
        if (linked || age < 1f || healing < 1f)
        {
            float ageGlow = age < 1f ? 1f - age : 0f;
            Layer(_aura, foot + Vector3.up * .78f, 2.91f + .71f * ageGlow, 2.62f + ageGlow,
                linked ? .72f : Mathf.Max(ageGlow, .69f * Mathf.Max(0f, 1f - healing)));
        }
        else Hide(_aura);
        if (!linked)
        {
            Hide(_thread);
            Hide(_hand);
            return;
        }
        Vector3 chest = transform.TransformPoint(-.12f, .44f, 0f);
        Layer(_hand, chest, .38f, .38f, .71f);
        Bind(_caster.Palm, chest, now);
    }

    /// <summary>世界坐标三次弯曲，在两端收束。每根牵引拥有独立相位和上拱高度，发光节沿线传递。</summary>
    private void Bind(Vector3 palm, Vector3 chest, float now)
    {
        Vector3 delta = chest - palm;
        float distance = delta.magnitude;
        if (distance < .14f) { Hide(_thread); return; }
        Vector3 normal = new Vector3(-delta.y, delta.x, 0f) / distance;
        float height = Mathf.Min(distance * .15f, .96f) * (.78f + .55f * Mathf.Sin(_salt));
        float phase = 4.1f * now + _salt;
        // 掌在胸侧时先沿腰线下垂再外扬。举手施法和砸地时恢复原本的上拱弧度。
        float y = _caster._handOffset.y;
        float low = Mathf.Clamp01((3.75f - y) * 2.5f) * Mathf.Clamp01(y - 1.5f);
        for (int i = 0; i < Knots; i++)
        {
            float u = i / (float)(Knots - 1);
            float arc = 4f * u * (1f - u);
            float curl = .12f * Mathf.Sin(u * 12f - phase) + .049f * Mathf.Sin(phase * 1.37f + u * 19f);
            float travel = u * distance;
            float bend = low * (1f - Mathf.SmoothStep(0f, 1f, (travel - 1.25f) / 2.9f));
            float lift = arc * height * (1f - bend) - bend * .36f * Mathf.Min(1f, travel) * (1f - u);
            _curve[i] = palm + delta * u + Vector3.up * lift + normal * (arc * curl * (1f - .54f * bend));
        }
        _thread.SetPositions(_curve);
        if (!_thread.enabled) _thread.enabled = true;
    }

    private static void Layer(SpriteRenderer sprite, Vector3 center, float width, float height, float alpha)
    {
        if (alpha <= .005f) { Hide(sprite); return; }
        var node = sprite.transform;
        var parent = node.parent.lossyScale;
        Vector2 size = sprite.sprite.bounds.size;
        Vector3 scale = new Vector3(width / (parent.x * size.x), height / (parent.y * size.y), 1f);
        Vector3 local = node.parent.InverseTransformPoint(center);
        if (node.localPosition != local) node.localPosition = local;
        if (node.localScale != scale) node.localScale = scale;
        if (Mathf.Abs(sprite.color.a - alpha) > .002f) sprite.color = new Color(1f, 1f, 1f, alpha);
        if (!sprite.enabled) sprite.enabled = true;
    }

    private static void Hide(Renderer layer)
    {
        if (layer && layer.enabled) layer.enabled = false;
    }
}