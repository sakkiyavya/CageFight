using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class EnemyEngineerAI : MonoBehaviour
{
    enum Aim { Enemy, Ally, WoundedAlly, Shield }

    readonly SpellDefinition[] spells = new SpellDefinition[4];
    readonly Aim[] aim = new Aim[4];
    int equippedWeapon;
    readonly SpellChargeState[] spellCharges = new SpellChargeState[4];
    readonly List<GameObjectProperty> troops = new List<GameObjectProperty>();
    readonly List<GameObjectProperty> hostiles = new List<GameObjectProperty>();
    Vector2 destination, home, breachPosition;
    float defendRadius, fightingDistance;
    float playerNearHomeSince = float.PositiveInfinity;
    bool fightsUpFront, recovering;
    GameObjectProperty flanker;
    int flankerVersion;
    int nextSlot;
    public EngineerController Controller { get; private set; }

    public Vector2 Movement
    {
        get
        {
            Vector2 delta = destination - (Vector2)transform.position;
            // 抵达容差和最后一步限速，避免低帧率下在站位两侧反复横跳。
            if (delta.sqrMagnitude <= .25f * .25f) return Vector2.zero;
            return delta / Mathf.Max(delta.magnitude, Controller.moveSpeed * Time.deltaTime);
        }
    }

    internal static IEnumerator Preload(EnemyEngineerConfig loadout, ResourceManager resources)
    {
        yield return resources.PreloadGameObjectWithDependencies(loadout.character.PrefabKey);
        for (int i = 0; i < 4; i++)
        {
            var spell = loadout.GetSpell(i, resources);
            if (!spell) continue;
            yield return resources.PreloadGameObjectWithDependencies(spell.CastPrefabKey);
            if (spell.DeliveryType == SpellDeliveryType.DirectSpawn)
                yield return resources.LoadRegisteredGameObject("Cast spell");
            if (spell.ShowWarningCircle)
                yield return resources.LoadRegisteredSprite(spell.WarningCircleKey);
        }
    }

    internal static EnemyEngineerAI Spawn(TeamCommander commander, EnemyTeamConfig team, StageConfig stage)
    {
        var loadout = team.engineer;
        var resources = ResourceManager.Instance;
        var pool = GameObjectPool.Instance;
        var prefab = resources ? resources.GetGameObject(loadout.character.PrefabKey) : null;
        if (!pool || !prefab || !prefab.TryGetComponent<EngineerController>(out _))
        {
            Debug.LogError($"[敌方工程师] 第 {stage.stageId} 关的 {loadout.character.PrefabKey} 无法出战。", stage);
            return null;
        }
        var instance = pool.Get(prefab);
        if (!instance) return null;
        if (!instance.TryGetComponent<EnemyEngineerAI>(out var ai)) ai = instance.AddComponent<EnemyEngineerAI>();
        ai.Controller = instance.GetComponent<EngineerController>();
        var stats = instance.GetComponent<GameObjectProperty>();
        stats.side = commander.TeamId;
        stats.attackMagicLevel = commander.EngineerSpellLevel;
        stats.defenseMagicLevel = Mathf.Max(1, stage.enemyDefenseMagicLevel + GlobalRuleManager.EnemyLevelBonus);
        ai.Controller.AssignControl(ai, LevelScale.WithBonus(stage.EnemyTotalLevel, GlobalRuleManager.EnemyLevelBonus));
        Vector3 spawn = new Vector3(Mathf.Max(0, team.homeGridPosition.x - 1), team.homeGridPosition.y + .5f, 0f);
        ai.Controller.PlaceAtSpawn(spawn, Quaternion.identity);
        EngineerWeaponEquipment.Apply(ai.Controller, loadout.weaponIndex);
        ai.home = team.homeGridPosition;
        ai.defendRadius = Mathf.Max(1f, team.defendRadius);
        ai.destination = spawn;
        ai.equippedWeapon = EngineerWeaponEquipment.MigrateIndex(loadout.weaponIndex);
        ai.SetWeaponPositioning(ai.equippedWeapon);
        ai.nextSlot = 0;
        for (int i = 0; i < ai.spells.Length; i++)
        {
            var spell = loadout.GetSpell(i, resources);
            // 同一法术只有一份冷却，即便重复配置也只装备一次。
            ai.spells[i] = System.Array.IndexOf(ai.spells, spell, 0, i) < 0 ? spell : null;
            ai.spellCharges[i] = default;
            var executor = spell ? resources.GetGameObject(spell.CastPrefabKey) : null;
            ai.aim[i] = executor && executor.TryGetComponent<HealingCircleSpell>(out _) ? Aim.WoundedAlly :
                executor && executor.TryGetComponent<HugeCheeseMagic>(out _) ? Aim.Ally :
                executor && executor.TryGetComponent<ShieldSpell>(out _) ? Aim.Shield : Aim.Enemy;
        }
        return ai;
    }

    // 使用实际装备的初始武器，也覆盖通用武器素材缺失时的回退。
    void SetWeaponPositioning(int index)
    {
        var settings = UniversalEngineerWeaponSettings.Current;
        float range;
        if (TryGetComponent(out HoverWrenchWeapon wrench) && wrench.enabled)
        {
            range = wrench.range;
            index = 0;
        }
        else if (TryGetComponent(out HoverBroomWeapon broom) && broom.enabled)
        {
            range = broom.range;
            index = 2;
        }
        else if (GetComponentInChildren<HoverRivetWeapon>() is HoverRivetWeapon rivet && rivet.isActiveAndEnabled)
        {
            range = rivet.range;
            index = 1;
        }
        else range = index switch
        {
            EngineerWeaponEquipment.MagicBackpackIndex => 6f,
            EngineerWeaponEquipment.EchoBellIndex => settings.bell.ThrowRange,
            EngineerWeaponEquipment.FireflyIndex => settings.lantern.StartRange,
            EngineerWeaponEquipment.ShardFanIndex => settings.fan.Range,
            EngineerWeaponEquipment.JadeSwordIndex => settings.sword.Range,
            EngineerWeaponEquipment.StormOrbIndex => settings.stormOrb.Range,
            EngineerWeaponEquipment.SlagBlunderbussIndex => settings.slagBlunderbuss.range,
            EngineerWeaponEquipment.PneumaticFistIndex => settings.pneumaticFist.range,
            EngineerWeaponEquipment.CollapseWinchIndex => settings.collapseWinch.range,
            EngineerWeaponEquipment.SteamRotaryCannonIndex => settings.steamRotaryCannon.range,
            _ => settings.WorkshopWeapon(index)?.range ?? 2f
        };
        fightsUpFront = range <= 4f || index == EngineerWeaponEquipment.PneumaticFistIndex;
        fightingDistance = Mathf.Max(.25f, range * (fightsUpFront ? .45f : .65f));
    }

    internal void Think(TeamCommander team, float gold, bool defending)
    {
        var player = EngineerController.Active;
        var playerUnit = player && player.isActiveAndEnabled ? player.GetComponent<GameObjectProperty>() : null;
        troops.Clear();
        hostiles.Clear();
        if (Valid(playerUnit) && !TeamRules.IsSameAlliance(playerUnit.side, team.TeamId))
            hostiles.Add(playerUnit);
        GameObjectProperty front = null, ally = null, wounded = null;
        foreach (var entry in TeamArmyScan.Entries)
        {
            var unit = entry.prop;
            if (!Valid(unit) || unit == playerUnit) continue;
            if (!TeamRules.IsSameAlliance(unit.side, team.TeamId))
                hostiles.Add(unit);
            else if (unit.TryGetComponent<CharacterHealth>(out _))
            {
                troops.Add(unit);
                ChooseNearest(ref ally, unit, transform.position);
                if (unit.currentHp < unit.maxHp) ChooseNearest(ref wounded, unit, transform.position);
                // 敌军从右向左推进，选择最靠前的同队士兵作为兵线锚点。
                if (unit.side == team.TeamId && (!front || unit.transform.position.x < front.transform.position.x ||
                    (unit.transform.position.x == front.transform.position.x && unit.GetInstanceID() < front.GetInstanceID())))
                    front = unit;
            }
        }
        var opponent = PlanMovement(front, playerUnit, defending);
        destination = Controller.ClampToMap(destination);
        if (!opponent || Controller.IsStunned || Time.timeScale <= 0f) return;
        for (int i = 0; i < spells.Length; i++)
        {
            int slot = (nextSlot + i) % spells.Length;
            var spell = spells[slot];
            if (!spell || spellCharges[slot].Count(spell, Time.time) == 0 || gold < EngineerWeaponEquipment.SpellCost(spell.GoldCost, equippedWeapon)) continue;
            float range = spell.CastRangeFor(Controller);
            float rangeSquared = range * range;
            GameObjectProperty target = opponent;
            switch (aim[slot])
            {
                case Aim.Ally: target = ally; break;
                case Aim.WoundedAlly: target = wounded; break;
                case Aim.Shield:
                    if ((opponent.transform.position - transform.position).sqrMagnitude > rangeSquared)
                        continue;
                    target = ally && (ally.transform.position - transform.position).sqrMagnitude <= rangeSquared
                        ? ally : GetComponent<GameObjectProperty>();
                    break;
            }
            if (!target || (target.transform.position - transform.position).sqrMagnitude > rangeSquared)
                continue;
            if (!EngineerSpellCaster.Cast(spell, Controller, target.transform.position)) continue;
            team.TrySpendGold(EngineerWeaponEquipment.SpellCost(spell.GoldCost, equippedWeapon));
            spellCharges[slot].Spend(spell, Time.time);
            nextSlot = (slot + 1) % spells.Length;
            break;
        }
    }

    static bool Valid(GameObjectProperty unit) =>
        unit && unit.isActiveAndEnabled && !unit.isDead && !unit.isUntargetable;

    static void ChooseNearest(ref GameObjectProperty best, GameObjectProperty candidate, Vector2 origin)
    {
        if (!best || ((Vector2)candidate.transform.position - origin).sqrMagnitude <
            ((Vector2)best.transform.position - origin).sqrMagnitude) best = candidate;
    }

    GameObjectProperty PlanMovement(GameObjectProperty front, GameObjectProperty player, bool defending)
    {
        Vector2 here = transform.position;
        Vector2 line = front ? (Vector2)front.transform.position : (Vector2)Controller.SpawnPoint;
        GameObjectProperty nearest = null, contact = null, intruder = null, pursuer = null;
        bool playerAtHome = Valid(player) && Vector2.Distance(home, player.transform.position) <= 3f;
        playerNearHomeSince = playerAtHome ? Mathf.Min(playerNearHomeSince, Time.time) : float.PositiveInfinity;
        foreach (var unit in hostiles)
        {
            ChooseNearest(ref nearest, unit, here);
            ChooseNearest(ref contact, unit, line);
            if ((unit.objectType & GameObjectType.Building) != 0) continue;
            ChooseNearest(ref pursuer, unit, here);
            float homeDistance = Vector2.Distance(home, unit.transform.position);
            bool attackingBase = unit.isAttack && unit.target && unit.target == StageGoalTracker.LastEnemyMainBase &&
                unit.target.TryGetComponent<GameObjectProperty>(out var core) && core.side == Controller.Side;
            if (attackingBase || (defending && homeDistance <= defendRadius) ||
                (homeDistance <= 3f && (unit != player || Time.time - playerNearHomeSince >= 1f)))
                ChooseNearest(ref intruder, unit, home);
        }

        float health = Controller.CurrentHp / (float)Mathf.Max(1, Controller.MaxHp);
        recovering = recovering ? health < .65f : health <= .35f && Controller.WaitingForSelfHeal;
        float dangerDistance = pursuer ? Vector2.Distance(here, pursuer.transform.position) : float.PositiveInfinity;
        // 离开原站位后，只要突破者仍占着那里就不走回去。池化重生视为新单位。
        if (!Valid(flanker) || flanker.SpawnVersion != flankerVersion ||
            Vector2.Distance(flanker.transform.position, breachPosition) >= 3.25f)
            flanker = null;
        if (!fightsUpFront && dangerDistance < 2f && flanker != pursuer && !HasScreen(here, pursuer.transform.position))
        {
            flanker = pursuer;
            flankerVersion = pursuer.SpawnVersion;
            breachPosition = here;
        }

        if (intruder)
        {
            flanker = null;
            Vector2 threat = intruder.transform.position;
            destination = Vector2.MoveTowards(threat, home, fightingDistance);
            return intruder;
        }
        if (recovering || flanker)
        {
            if (!FindCover(here, flanker ? flanker : pursuer, out destination))
                destination = recovering ? (Vector2)Controller.SpawnPoint : here;
            return nearest;
        }

        destination = front ? line + Vector2.right * (fightsUpFront ? 1f : fightingDistance) : line;
        // 兵线实际交火时优先协同其目标；尚未接触的侧翼诱饵不牵引走位。
        if (front && front.isAttack && front.target && front.target.TryGetComponent<GameObjectProperty>(out var engaged) &&
            Valid(engaged) && !TeamRules.IsSameAlliance(engaged.side, Controller.Side) &&
            Vector2.Distance(line, engaged.transform.position) <= fightingDistance + 2f)
            contact = engaged;
        else if (!front || !contact || Vector2.Distance(line, contact.transform.position) > 3f)
            contact = null;
        if (contact && (!fightsUpFront || Vector2.Distance(line, contact.transform.position) <= 4f))
        {
            Vector2 target = contact.transform.position;
            Vector2 behind = (line - target).normalized;
            if (behind.x <= 0f) behind = Vector2.right;
            destination = target + behind * fightingDistance;
            if (!fightsUpFront) destination.x = Mathf.Max(destination.x, line.x + .75f);
        }
        else if (fightsUpFront && dangerDistance < 2f)
        {
            destination = here;
            return pursuer;
        }
        return contact ? contact : nearest;
    }

    bool HasScreen(Vector2 here, Vector2 enemy)
    {
        Vector2 path = enemy - here;
        float lengthSquared = Mathf.Max(.001f, path.sqrMagnitude);
        foreach (var troop in troops)
        {
            Vector2 ally = troop.transform.position;
            float along = Vector2.Dot(ally - here, path) / lengthSquared;
            if (along > 0f && along < 1f && (ally - (here + path * along)).sqrMagnitude <= .8f * .8f)
                return true;
        }
        return false;
    }

    bool FindCover(Vector2 here, GameObjectProperty threat, out Vector2 shelter)
    {
        shelter = here;
        float best = float.PositiveInfinity;
        foreach (var troop in troops)
        {
            Vector2 ally = troop.transform.position;
            if (Vector2.Distance(here, ally) > 8f) continue;
            Vector2 away = threat ? (ally - (Vector2)threat.transform.position).normalized : Vector2.right;
            Vector2 point = ally + away * 1.5f;
            if (threat && (away.sqrMagnitude < .5f ||
                Vector2.Dot(point - here, here - (Vector2)threat.transform.position) < 0f)) continue;
            float distance = (point - here).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            shelter = point;
        }
        return best < float.PositiveInfinity;
    }

    void OnDisable()
    {
        troops.Clear();
        hostiles.Clear();
        recovering = false;
        flanker = null;
        playerNearHomeSince = float.PositiveInfinity;
        destination = transform.position;
    }
}
