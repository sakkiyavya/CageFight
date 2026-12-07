using System;
using UnityEngine;
using UnityEngine.Sprites;

/// <summary>融合怪保存至多三个攻击快照，每个快照自行计时、瞄准和发射。</summary>
[DisallowMultipleComponent]
public sealed class CageEnvoyFusion : BehaviourBase
{
    [SerializeField] private SpriteRenderer[] _echoes;
    [SerializeField] private Animator[] _echoAnimators;
    [SerializeField] private CageEnvoyMothArt _mothArt;
    private CageEnvoyVfx _backDust, _frontDust;
    private float _born;
    private readonly float[] _strikeAt = new float[MaxSouls];
    private readonly Vector2[] _strikeFrom = new Vector2[MaxSouls], _strikeTo = new Vector2[MaxSouls];
    private static readonly Color Blue = new Color(.16f,.53f,1f), Red = new Color(1f,.16f,.28f);
    private static readonly Color Frost = new Color(.66f,.91f,1f), Rose = new Color(1f,.66f,.60f);

    internal const int MaxSouls = 3;
    private static readonly int AttackBool = Animator.StringToHash("IsAtt");
    private static readonly int SoulBounds = Shader.PropertyToID("_SoulBounds");
    private static readonly int SoulState = Shader.PropertyToID("_SoulState");
    private readonly Soul[] _souls = new Soul[MaxSouls];
    private readonly float[] _attackUntil = new float[MaxSouls];
    private readonly bool[] _echoAttacking = new bool[MaxSouls];
    private readonly Vector3[] _echoPositions = new Vector3[MaxSouls];
    private MaterialPropertyBlock _propertyBlock;
    private CharacterAI _ai;
    private GameObjectProperty _unit;
    private CharacterHealth _health;
    private int _count;
    private float _flashAt;
    private float _surgeUntil;
    internal int InheritedCount => _count;
    internal int SpawnVersion => _unit.SpawnVersion;

    internal struct Soul
    {
        internal string Kind;
        internal string PrefabKey;
        internal GameObject Prefab;
        internal Sprite Portrait;
        internal RuntimeAnimatorController Controller;
        internal bool HasAttackBool;
        internal bool IsRemote, ContactStrike, WeaponReady;
        internal Vector3 Origin;
        internal Vector2Int Range;
        internal int Attack, MaxHp, Shots, Remaining;
        internal float Repel, Cycle, Gap, Next, FlightReach;
    }

    private void Awake()
    {
        _ai = GetComponent<CharacterAI>();
        _unit = GetComponent<GameObjectProperty>();
        _health = GetComponent<CharacterHealth>();
        _propertyBlock = new MaterialPropertyBlock();
        if (_mothArt)
        {
            int layer = _echoes[0].sortingLayerID;
            _backDust = new CageEnvoyVfx(transform, _mothArt.ParticleInk, layer, -2, "Soul dust behind");
            _frontDust = new CageEnvoyVfx(transform, _mothArt.ParticleInk, layer, 20, "Soul dust and strikes");
        }
        for (int i = 0; i < _echoes.Length; i++) _echoPositions[i] = _echoes[i].transform.parent.localPosition;
    }

    private void OnDisable()
    {
        _backDust?.Clear(); _frontDust?.Clear();
        Array.Clear(_souls, 0, _souls.Length);
        Array.Clear(_attackUntil, 0, _attackUntil.Length);
        Array.Clear(_echoAttacking, 0, _echoAttacking.Length);
        _count = 0;
        for (int i = 0; i < _echoes.Length; i++)
        {
            _echoAnimators[i].runtimeAnimatorController = null;
            _echoes[i].sprite = null;
            _echoes[i].SetPropertyBlock(null);
            _echoes[i].enabled = false;
            _echoes[i].transform.parent.localPosition = _echoPositions[i];
        }
    }

    internal static Soul Sample(GameObjectProperty donor, CharacterAI source)
    {
        var prefab = source.ResolveAttackPrefab();
        if (!prefab && !string.IsNullOrEmpty(donor.atkObj) && ResourceManager.Instance)
            ResourceManager.Instance.LoadExtraResourceAsync<GameObject>(donor.atkObj);
        donor.TryGetComponent(out SpriteRenderer art);
        if (!art || !art.sprite) art = donor.GetComponentInChildren<SpriteRenderer>();
        donor.TryGetComponent(out Animator animator);
        float clipSeconds = 1.55f, gap = .19f;
        int shots = 1;
        bool attackBool = false;
        if (animator && animator.runtimeAnimatorController)
        {
            foreach (var param in animator.parameters)
                if (param.nameHash == AttackBool && param.type == AnimatorControllerParameterType.Bool) attackBool = true;
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                int count = 0;
                float first = 0f, last = 0f;
                foreach (var marker in clip.events)
                {
                    if (marker.functionName != nameof(CharacterAI.ShootProjectile) &&
                        marker.functionName != nameof(TransparentAmbush.StrikeAmbush)) continue;
                    if (count == 0) first = marker.time;
                    last = marker.time;
                    count++;
                }
                if (count == 0) continue;
                clipSeconds = clip.length;
                shots = Mathf.Min(4, count);
                if (count > 1) gap = Mathf.Clamp((last - first) / (count - 1), .08f, .6f);
                break;
            }
        }

        return new Soul
        {
            Kind = donor.gameObject.name.Replace("(Clone)", "").Trim(),
            PrefabKey = donor.atkObj,
            Prefab = prefab,
            Portrait = art ? art.sprite : null,
            Controller = animator ? animator.runtimeAnimatorController : null,
            HasAttackBool = attackBool,
            IsRemote = donor.isRemoteAtk,
            Origin = donor.transform.position + Vector3.up * .85f,
            Range = new Vector2Int(Mathf.Clamp(donor.atkRange.x, 1, 12), Mathf.Clamp(donor.atkRange.y, 1, 5)),
            Attack = Mathf.Clamp(Mathf.RoundToInt(40f + 1.10f * donor.atk), 55, 410),
            MaxHp = Mathf.Min(2600, donor.maxHp),
            Repel = donor.repel,
            Cycle = Mathf.Clamp(clipSeconds / Mathf.Max(.75f, donor.atkRate), .84f, 3.8f),
            Gap = gap,
            Shots = shots
        };
    }

    internal void Assemble(GameObjectProperty owner, Vector3 position, Soul[] samples, int sampleCount)
    {
        _born = Time.time;
        for (int i = 0; i < _strikeAt.Length; i++) _strikeAt[i] = float.NegativeInfinity;
        _unit.side = owner.side;
        _unit.isFacingLeft = owner.isFacingLeft;
        _unit.ApplyFacingToScale();
        if (MapCells.Instance) position = MapCells.Instance.ClampToMap(position, _unit.occupySpace);
        transform.SetPositionAndRotation(position, Quaternion.identity);

        _count = Mathf.Clamp(sampleCount, 0, MaxSouls);
        int maxHp = 7600;
        Vector2Int reach = new Vector2Int(2, 2);
        Array.Copy(samples, _souls, _count);

        for (int i = 0; i < _count; i++)
        {
            ref Soul soul = ref _souls[i];
            maxHp += soul.MaxHp;
            ResolveSoulWeapon(ref soul);
            reach = Vector2Int.Max(reach, soul.Range);
            soul.Next = Time.time + .38f;
            soul.Remaining = soul.Shots;
            if (i >= _echoes.Length || !_echoes[i] || !soul.Portrait) continue;
            var echo = _echoes[i];
            var animation = _echoAnimators[i];
            animation.fireEvents = false;
            animation.runtimeAnimatorController = soul.Controller;
            echo.sprite = soul.Portrait;
            float scale = (i == 0 ? 4.35f : i == 1 ? 3.6f : 3.85f) / Mathf.Max(.1f, soul.Portrait.bounds.size.y);
            echo.transform.parent.localScale = new Vector3(scale, scale, 1f);
            ApplySoulSurface(echo, i, 1f);
            echo.enabled = true;
        }
        _unit.atkRange = reach;
        _health.SetMaxHp(maxHp);
        _health.RestoreFullHp();
        _flashAt = Time.time;
        _surgeUntil = Time.time + 5f;
        BookProgress.MarkEncountered("Cage Envoy Fusion");
    }

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (!prop.target || !prop.target.TryGetComponent(out GameObjectProperty target) ||
            !CageEnvoyEncounter.TryGetHostile(prop.side, target.gameObject, out _, true))
        {
            prop.isAttack = false;
            return false;
        }

        bool left = target.transform.position.x < transform.position.x;
        Vector2 offset = target.transform.position - transform.position;
        bool inRange = false;
        for (int i = 0; i < _count; i++)
        {
            ref Soul soul = ref _souls[i];
            if (!AttackReaches(offset, target.occupySpace, soul)) continue;
            inRange = true;
            if (Time.time < soul.Next) continue;
            if (prop.isFacingLeft != left)
            {
                prop.isFacingLeft = left;
                prop.ApplyFacingToScale();
            }
            ResolveSoulWeapon(ref soul);
            if (soul.Prefab)
                _ai.LaunchAttack(soul.Prefab, target.gameObject, soul.Attack, soul.Repel, i * .17f,
                    ImpactPoint(target), soul.ContactStrike);
            else
                CageEnvoyEncounter.Hit(prop, target, soul.Attack, DamageType.normal);
            _flashAt = Time.time;
            _strikeAt[i] = Time.time;
            _strikeFrom[i] = (Vector2)transform.position + Vector2.up * (1.5f + i * .19f);
            _strikeTo[i] = ImpactPoint(target);
            _attackUntil[i] = Time.time + Mathf.Min(.60f, soul.Cycle * .54f);
            float tempo = Time.time < _surgeUntil ? .74f : 1f;
            if (--soul.Remaining > 0) soul.Next = Time.time + soul.Gap * tempo;
            else
            {
                soul.Remaining = soul.Shots;
                soul.Next = Time.time + soul.Cycle * tempo;
            }
        }

        prop.isAttack = inRange;
        if (inRange)
        {
            prop.path.Clear();
            prop.currentPathSession = null;
        }
        return inRange;
    }

    internal bool CanAttackFrom(Vector2 position, Vector2 target, Vector2Int targetSize)
    {
        Vector2 offset = target - position;
        for (int i = 0; i < _count; i++)
            if (AttackReaches(offset, targetSize, _souls[i])) return true;
        return false;
    }

    private static void ResolveSoulWeapon(ref Soul soul)
    {
        if (soul.WeaponReady) return;
        if (!soul.Prefab && ResourceManager.Instance && !string.IsNullOrEmpty(soul.PrefabKey))
            soul.Prefab = ResourceManager.Instance.GetGameObject(soul.PrefabKey);
        if (!soul.Prefab) return;
        soul.WeaponReady = true;
        if (!soul.Prefab.TryGetComponent(out DamageSource damage)) return;
        if (soul.Prefab.TryGetComponent(out ProjectileDirector director))
            soul.FlightReach = director.speed * damage.sustainTime;
        soul.ContactStrike = !soul.IsRemote && !damage.hasSubProjectile &&
            !soul.Prefab.TryGetComponent(out InterceptableFlight _) &&
            !soul.Prefab.TryGetComponent(out ISummonedUnit _) &&
            (!soul.Prefab.TryGetComponent(out Rigidbody2D body) || body.bodyType != RigidbodyType2D.Dynamic);
    }

    private static Vector2Int EffectiveRange(in Soul soul) => soul.Prefab ? soul.Range :
        Vector2Int.Min(soul.Range, new Vector2Int(3, 2));

    private static Vector3 ImpactPoint(GameObjectProperty target)
    {
        var hitbox = target.GetComponent<Collider2D>();
        return hitbox && hitbox.enabled ? hitbox.bounds.center : target.transform.position + Vector3.up * .45f;
    }

    private bool AttackReaches(Vector2 offset, Vector2Int targetSize, in Soul soul)
    {
        Vector2Int range = EffectiveRange(soul);
        float horizontal = (_unit.occupySpace.x + targetSize.x) * .5f + range.x;
        float vertical = (Mathf.Max(_unit.occupySpace.y, range.y) + targetSize.y) * .5f;
        if (Mathf.Abs(offset.x) > horizontal || Mathf.Abs(offset.y) > vertical) return false;
        if (soul.FlightReach <= 0f) return true;
        float flightReach = soul.FlightReach + .55f;
        return offset.sqrMagnitude <= flightReach * flightReach;
    }

    private void LateUpdate()
    {
        if (_count == 0 || _unit.isDead) { _backDust?.Clear(); _frontDust?.Clear(); return; }
        float strike = 1f - Mathf.Clamp01((Time.time - _flashAt) / .23f);
        if (_backDust != null) DrawSoulDust(Time.time - _born, strike);
        for (int i = 0; i < _count; i++)
        {
            var echo = _echoes[i];
            if (!echo || !echo.sprite) continue;
            bool attacking = Time.time < _attackUntil[i];
            if (_souls[i].Controller && _souls[i].HasAttackBool && attacking != _echoAttacking[i])
            {
                _echoAttacking[i] = attacking;
                _echoAnimators[i].SetBool(AttackBool, attacking);
            }
            float phase = Time.time * 3.7f + i * 1.7f;
            echo.transform.parent.localPosition = _echoPositions[i] +
                new Vector3(Mathf.Sin(phase) * .08f + (attacking ? .19f : 0f), Mathf.Cos(phase) * .05f);
            ApplySoulSurface(echo, i, strike);
        }
    }

    private void ApplySoulSurface(SpriteRenderer echo, int index, float flash)
    {
        echo.GetPropertyBlock(_propertyBlock);
        _propertyBlock.SetVector(SoulBounds, DataUtility.GetOuterUV(echo.sprite));
        _propertyBlock.SetVector(SoulState, new Vector4(index, index == 0 ? .58f : .43f, flash, 0f));
        echo.SetPropertyBlock(_propertyBlock);
    }

    private void OnDestroy() { _backDust?.Dispose(); _frontDust?.Dispose(); }

    private void DrawSoulDust(float age, float strike)
    {
        _backDust.Clear();
        _frontDust.Clear();
        Vector2 foot = transform.position;
        float birth = Mathf.SmoothStep(0, 1, age / .35f);
        float facing = _unit.isFacingLeft ? -1 : 1;
        for (int i = 0; i < 54; i++)
        {
            bool blue = (i & 1) == 0;
            float rate = .41f + .39f * Mathf.Repeat(i * .382f, 1);
            float u = Mathf.Repeat(age * rate + i * .618034f, 1);
            float life = Mathf.Sin(Mathf.PI * u) * birth;
            float spin = blue ? 1f : -1f;
            float a = i * 2.39996f + spin * (u * 4.6f + age);
            float radius = .73f + .46f * life + .23f * Mathf.Repeat(i * .731f, 1);
            Vector2 p = foot + new Vector2(Mathf.Cos(a) * radius, .16f + u * (blue ? 3.78f : 3.35f) + Mathf.Sin(a) * .19f);
            if (!blue) p.x += facing * u * u * strike * .84f;
            Vector2 velocity = new Vector2(-Mathf.Sin(a) * spin * .95f + (!blue ? facing * strike * .9f : 0), 1).normalized;
            float size = (.055f + .10f * Mathf.Repeat(i * .731f,1)) * life;
            var layer = Mathf.Sin(a) < 0 ? _backDust : _frontDust;
            Color tint = blue ? Blue : Red, tip = blue ? Frost : Rose;
            if ((i % 7) == 0) layer.Beam(p, p - velocity * size * 3.8f, size * .72f, tint, life, .1f);
            layer.Scale(p, velocity * size, size * .40f, tint, tip, life);
        }
        for (int i = 0; i < _count; i++)
        {
            float u = (Time.time - _strikeAt[i]) / .34f;
            if (u < 0 || u >= 1) continue;
            Vector2 from = _strikeFrom[i], to = _strikeTo[i];
            Vector2 previous = from;
            for (int j = 0; j <= 10; j++)
            {
                float p = Mathf.Lerp(Mathf.Max(0, u * 1.7f - .72f), Mathf.Min(1, .15f + u * 1.7f), j / 10f);
                Vector2 next = Vector2.Lerp(from,to,p) + Vector2.up * (Mathf.Sin(p*Mathf.PI) * (i == 0 ? 1.18f : .22f + i*.13f));
                if (j > 0)
                    _frontDust.Stroke(previous,next,.15f * (1-u) * Mathf.Sin((j-.5f)*Mathf.PI/10),
                        i == 1 ? Red : Frost, .96f, .76f);
                previous = next;
            }
        }
        _backDust.Draw(); _frontDust.Draw();
    }
}
