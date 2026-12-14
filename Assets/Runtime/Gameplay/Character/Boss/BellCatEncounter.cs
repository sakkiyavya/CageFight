using System.Collections.Generic;
using UnityEngine;

/// <summary>三更的攻击行为。与首领索敌、寻路共用 CharacterAI，演出按同一动作时钟采样。</summary>
[DisallowMultipleComponent, RequireComponent(typeof(CharacterBase), typeof(CharacterHealth), typeof(BossBlackboard))]
public sealed class BellCatEncounter : BehaviourBase
{
    public enum Action { Idle, Swipe, Pounce, Slam, Echo, Ultimate }

    public Action Current { get; private set; }
    public float Elapsed { get; private set; }
    public bool IsExhausted => Current == Action.Ultimate && Elapsed >= 4f && Elapsed < 7f;
    public float Facing => (Current == Action.Idle ? _unit.isFacingLeft : _aimLeft) ? -1f : 1f;
    public Vector2 ImpactCenter { get; private set; }
    public IReadOnlyList<GameObjectProperty> CursedTargets => _cursed;

    private readonly List<GameObjectProperty> _cursed = new List<GameObjectProperty>(16);
    private readonly HashSet<GameObject> _candidates = new HashSet<GameObject>();
    private readonly HashSet<GameObject> _hit = new HashSet<GameObject>();
    private readonly List<GameObjectProperty> _engineers = new List<GameObjectProperty>(4);
    private CharacterBase _body;
    private GameObjectProperty _unit;
    private CharacterHealth _health;
    private float _nextAttack, _nextSlam, _nextEcho, _nextScan;
    private bool _pounce, _ultimateUsed, _spawnLeft, _aimLeft;
    private Vector2 _castOrigin;
    private const float TurnThreshold = .5f;
    private const float AttackRecovery = 1.2f;

    private void Awake()
    {
        _body = GetComponent<CharacterBase>();
        _unit = GetComponent<GameObjectProperty>();
        _spawnLeft = _unit.isFacingLeft;
        _health = GetComponent<CharacterHealth>();
    }

    private void OnEnable()
    {
        Current = Action.Idle;
        Elapsed = 0f;
        _nextAttack = 0f;
        _nextSlam = _nextEcho = float.PositiveInfinity;
        _pounce = _ultimateUsed = false;
        // 从池中取出前先恢复预制体朝向。对撞场在取出后按本轮所属队伍覆盖它。
        _aimLeft = _spawnLeft;
        ApplyAim();
        _unit.OnMove += AimAfterStep;
        _health.Died += OnDied;
        _health.RegisterDamageModifier(ExhaustedDamage);
    }

    private void OnDisable()
    {
        _unit.OnMove -= AimAfterStep;
        _health.Died -= OnDied;
        _health.UnregisterDamageModifier(ExhaustedDamage);
        ResetEncounter();
    }

    private int ExhaustedDamage(Damage hit) =>
        IsExhausted ? LevelScale.RoundStat(hit.finalDamage * 1.3f) : hit.finalDamage;

    private void OnDied(GameObject _) => ResetEncounter();

    private void ResetEncounter()
    {
        Current = Action.Idle;
        Elapsed = 0f;
        if (_unit) _unit.isAttack = false;
        _hit.Clear();
        for (int i = _cursed.Count - 1; i >= 0; i--)
        {
            var victim = _cursed[i];
            if (victim && victim.TryGetComponent<BellCatEchoDebuff>(out var mark))
                mark.CancelBuff(victim);
        }
        _cursed.Clear();
    }

    internal void ForgetCurse(GameObjectProperty unit) => _cursed.Remove(unit);

    // Move 遇到侧向绕行或格心微调也会按该步的 X 分量翻身。三更始终看向追击目标，
    // 目标在脚下穿过半格的过程中保持上一次朝向。
    private void AimAfterStep()
    {
        if (Current == Action.Idle && _unit.target)
            Aim(_unit.target.transform.position.x - transform.position.x);
    }

    private void Aim(float dx)
    {
        if (Mathf.Abs(dx) > TurnThreshold) _aimLeft = dx < 0f;
        ApplyAim();
    }

    private void ApplyAim()
    {
        if (_unit.isFacingLeft == _aimLeft && (transform.localScale.x < 0f) == _aimLeft) return;
        _unit.isFacingLeft = _aimLeft;
        _unit.ApplyFacingToScale();
    }

    private void StopTravel()
    {
        _unit.path?.Clear();
        _unit.currentPathSession = null;
    }

    // 当前追击对象能与寻路者重叠。只补足前方攻击格与脚下之间的接触区，
    // 避免敌兵挤入占地后，首领为把他重新放回前方格而反复后退。
    private bool Touching(Vector2 origin, RectInt feet, GameObjectProperty target) =>
        (target.transform.position.x - origin.x) * Facing >= -TurnThreshold &&
        feet.Overlaps(CharacterBase.OccupiedCells(target));

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (!isActiveAndEnabled || prop.isDead) return false;
        if (Time.deltaTime <= 0f || prop.IsDarkTimeStopped) return true;
        if (Current != Action.Idle)
        {
            ApplyAim();
            Advance(Time.deltaTime);
            return true;
        }

        _aimLeft = prop.isFacingLeft;
        // CharacterAI 已先执行本帧击退，不能再沿受击前的路径走回去。
        if (prop.isRepel) StopTravel();
        var target = prop.target ? prop.target.GetComponent<GameObjectProperty>() : null;
        if (!Hostile(target))
        {
            if (prop.target) StopTravel();
            prop.target = null;
            target = null;
        }
        Vector2 delta = target ? target.transform.position - transform.position : Vector3.zero;
        if (target) Aim(delta.x);
        _body.UpdateAtkRange();
        if (!_ultimateUsed && prop.maxHp > 0 && (long)prop.currentHp * 2 < prop.maxHp)
        {
            _ultimateUsed = true;
            return Begin(Action.Ultimate);
        }
        if (!target) return prop.isRepel;

        float now = Time.time;
        bool melee = BossAttackBehaviour.InAttackCells(prop, target) ||
            Touching(transform.position, CharacterBase.OccupiedCells(prop), target);
        if (!melee && (Mathf.Abs(delta.x) > 10f || Mathf.Abs(delta.y) > 4f)) return prop.isRepel;

        // 开场贴身后再计时，让两次横扫先于震地与钟鸣。
        if (float.IsPositiveInfinity(_nextSlam))
        {
            if (!melee) return prop.isRepel;
            _nextSlam = now + 3.6f;
            _nextEcho = now + 6f;
        }
        // 普攻、震地和钟鸣共用收招间隔。可以追击，贴身后停下等待，半血大招仍优先触发。
        if (now < _nextAttack)
        {
            if (!melee) return prop.isRepel;
            StopTravel();
            return true;
        }
        if (now >= _nextSlam)
        {
            _nextSlam = now + 13f;
            return Begin(Action.Slam);
        }
        if (now >= _nextEcho && target.BattleTroop)
        {
            _nextEcho = now + 15f;
            return Begin(Action.Echo);
        }
        if (!melee) return prop.isRepel;
        _pounce = !_pounce;
        return Begin(_pounce ? Action.Swipe : Action.Pounce);
    }

    private bool Begin(Action action)
    {
        StopTravel();
        _unit.isAttack = action != Action.Ultimate;
        _castOrigin = transform.position;
        ImpactCenter = _castOrigin + Vector2.right * (3f * Facing);
        Current = action;
        Elapsed = 0f;
        return true;
    }

    private void Advance(float deltaTime)
    {
        float previous = Elapsed;
        Elapsed += deltaTime;
        switch (Current)
        {
            case Action.Swipe:
            case Action.Pounce:
                if (previous < .75f && Elapsed >= .75f) Swipe();
                if (Elapsed >= 1.6f) Finish();
                break;
            case Action.Slam:
                Wave(previous, 1.15f, .59f, 8f, 1.2f);
                if (Elapsed >= 2.4f) Finish();
                break;
            case Action.Echo:
                Wave(previous, 1.1f, .9f, 12f, 0f);
                _unit.isAttack = Elapsed < 2f;
                if (Elapsed >= 3.3f) Finish();
                break;
            case Action.Ultimate:
                // 行为在蓄力和力竭时仍独占 AI，只有出手阶段置位，避开普通攻击的三秒安全钳。
                _unit.isAttack = Elapsed >= 1.3f && Elapsed < 3.95f;
                Wave(previous, 1.5f, .235f, 3f, .8f);
                Wave(previous, 2.4f, .39f, 5f, 1.2f);
                Wave(previous, 3.3f, .52f, 8f, 1.8f);
                if (Elapsed >= 7.5f) Finish();
                break;
        }
    }

    private void Finish()
    {
        Current = Action.Idle;
        Elapsed = 0f;
        _nextAttack = Time.time + AttackRecovery;
        _unit.isAttack = false;
        _hit.Clear();
    }

    private bool Hostile(GameObjectProperty target) =>
        target && target.isActiveAndEnabled && !target.isDead && !target.isUntargetable &&
        !TeamRules.IsSameAlliance(_unit.side, target.side);

    private void Collect(Vector2Int min, Vector2Int max)
    {
        _candidates.Clear();
        if (MapCells.Instance) MapCells.Instance.CollectOccupiersInBounds(min, max, _candidates);
        // 工程师走独立的移动系统，未必登记为地图占用者。
        _engineers.Clear();
        TeamCommander.CollectHostileEngineers(_unit.side, _engineers);
        foreach (var engineer in _engineers)
            if (engineer) _candidates.Add(engineer.gameObject);
        if (_unit.target) _candidates.Add(_unit.target);
    }

    private void Swipe()
    {
        _unit.OnAtt?.Invoke();
        // 同时出爪时，小幅击退越过取整边界不应让后结算的一方挥空。
        // 用起手点定范围，明显移位则跟随本体。目标始终以命中时的占格为准。
        Vector2 origin = _castOrigin;
        if ((origin - (Vector2)transform.position).sqrMagnitude > .5f * .5f)
            origin = transform.position;
        var cells = _body.AttackCellsAt(origin, _unit.occupySpace, _unit.atkRange, _aimLeft);
        var feet = CharacterBase.OccupiedCells(_unit.occupySpace, origin);
        Collect(Vector2Int.Min(cells.min, feet.min), Vector2Int.Max(cells.max, feet.max) - Vector2Int.one);
        foreach (var go in _candidates)
        {
            if (_unit.isDead || !isActiveAndEnabled) break;
            if (go && go.TryGetComponent<GameObjectProperty>(out var target) &&
                Hostile(target) && (cells.Overlaps(CharacterBase.OccupiedCells(target)) || Touching(origin, feet, target)))
                Strike(target, 1f, false);
        }
        _candidates.Clear();
    }

    // 分段扫描移动中的波前，同一波只命中一次。低帧率越过触发点时仍补做末端结算。
    private void Wave(float previous, float start, float travel, float radius, float scale)
    {
        if (Current == Action.Idle || Elapsed < start || previous >= start + travel) return;
        if (previous < start)
        {
            _hit.Clear();
            _unit.OnAtt?.Invoke();
        }
        else if (Elapsed < _nextScan && Elapsed < start + travel) return;
        _nextScan = Elapsed + .04f;

        bool echo = Current == Action.Echo;
        Vector2 origin = echo ? _castOrigin : ImpactCenter;
        float extent = radius * Mathf.Clamp01((Elapsed - start) / travel);
        Vector2 bounds = new Vector2(extent, echo ? 4f : extent * .5f);
        Collect(Vector2Int.FloorToInt(origin - bounds), Vector2Int.CeilToInt(origin + bounds));
        foreach (var go in _candidates)
        {
            if (_unit.isDead || !isActiveAndEnabled) break;
            if (!go || _hit.Contains(go) || !go.TryGetComponent<GameObjectProperty>(out var target) ||
                !Hostile(target)) continue;
            Vector2 offset = (Vector2)target.transform.position - origin;
            if (echo)
            {
                if (offset.x * Facing < 0f || Mathf.Abs(offset.x) > extent || Mathf.Abs(offset.y) > 4f)
                    continue;
                _hit.Add(go);
                Curse(target);
            }
            else
            {
                // 大型建筑中心可在冲击外，最近占地仍可被命中。
                if (DamageComputor.HasBuildingTrait(target))
                {
                    offset.x = Mathf.Max(0f, Mathf.Abs(offset.x) - target.occupySpace.x * .5f);
                    offset.y = Mathf.Max(0f, Mathf.Abs(offset.y) - target.occupySpace.y * .5f);
                }
                offset.y *= 2f;
                if (offset.sqrMagnitude > extent * extent) continue;
                _hit.Add(go);
                Strike(target, scale, true);
            }
        }
        _candidates.Clear();
        _engineers.Clear();
    }

    private void Curse(GameObjectProperty target)
    {
        if (!target.TryGetComponent<CharacterHealth>(out var receiver)) return;
        if (receiver.EffectReceiver) target = receiver.EffectReceiver.GetComponent<GameObjectProperty>();
        if (!Hostile(target) || !target.BattleTroop || DamageComputor.HasBuildingTrait(target) ||
            target.TryGetComponent<BossBlackboard>(out _)) return;
        if (!target.TryGetComponent<BellCatEchoDebuff>(out var mark))
            mark = target.gameObject.AddComponent<BellCatEchoDebuff>();
        var hit = Damage.DefaultDamage;
        hit.initialDamage = 0;
        hit.source = gameObject;
        hit.target = target.gameObject;
        hit.side = _unit.side;
        if (mark.ApplyFrom(this, hit) && !_cursed.Contains(target)) _cursed.Add(target);
    }

    private void Strike(GameObjectProperty target, float scale, bool wave)
    {
        if (!target.TryGetComponent<ICollide>(out var receiver))
            receiver = target.GetComponentInChildren<BuildingHealth>();
        if (receiver == null) return;
        var hit = Damage.DefaultDamage;
        hit.source = gameObject;
        hit.target = target.gameObject;
        hit.side = _unit.side;
        hit.initialDamage = LevelScale.RoundStat(_unit.atk * scale);
        hit.engineeringDamage = LevelScale.RoundStat(_unit.EngineeringDamage * scale);
        hit.collideDir = (int)Facing;
        hit.repel = _unit.repel;
        if (wave && target.blockHits == 0 && !target.MinecartCarrier && target.antiRepel < 2f &&
            target.troopTag != TroopTag.Tank && target.DuelTroop && !DamageComputor.HasBuildingTrait(target))
        {
            hit.repel *= 1.25f;
            hit.useRepelPathOnDeath = true;
            hit.groundLaunch = new GroundLaunch
            {
                duration = .4f + .12f * scale,
                height = 2.8f * scale,
                tilt = -18f * hit.collideDir
            };
        }
        receiver.OnCollide(hit);
    }
}
