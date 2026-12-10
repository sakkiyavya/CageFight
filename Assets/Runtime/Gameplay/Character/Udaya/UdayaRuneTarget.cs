using System.Collections.Generic;
using UnityEngine;

/// <summary>Designates one eligible enemy through the native attack grid.</summary>
[DisallowMultipleComponent]
public sealed class UdayaRuneTarget : BehaviourBase
{
    private readonly List<GameObjectProperty> engineers = new List<GameObjectProperty>();
    private UdayaRuneLink link;
    private float nextScan;
    private Move retreatMove;
    private bool retreating;
    private int retreatDirection, retreatSteps;
    private float retryRetreatAt;
    private const int MaximumRetreatSteps = 2;

    private void OnEnable()
    {
        retreating = false;
        InvalidateSelection();
    }
    private void OnDisable() { if (link) link.ClearDesignation(); }
    internal void InvalidateSelection() => nextScan = 0f;
    public override void Init(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        link = GetComponent<UdayaRuneLink>();
        retreatMove = self.GetComponentInChildren<Move>(true);
    }

    public override bool AIBehaviour(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (!link) return false;
        if (prop.isAttack) return false; // Let the original animation finish before retreating.
        link.PrepareNextCast();
        if (link.AtCapacity)
        {
            Retreat(self, prop, health);
            return true;
        }
        if (retreating)
        {
            retreating = false;
            prop.path?.Clear();
            prop.currentPathSession = null;
            InvalidateSelection();
        }
        if (!link.MayWindUp)
        {
            link.ClearDesignation();
            prop.target = null;
            return true;
        }

        // A new native attack receives a fresh designation, never an inherited target.
        bool blocked = prop.RecheckTargetFromObstruction;
        prop.RecheckTargetFromObstruction = false;
        link.ClearDesignation();
        prop.target = null;
        if (!blocked && Time.time < nextScan) return false;
        nextScan = Time.time + .35f + ((self.GetInstanceID() & 7) * .025f);

        var best = FindTarget(prop);
        if (best) link.TryDesignate(best);
        return false;
    }

    private void Retreat(GameObject self, GameObjectProperty prop, CharacterHealth health)
    {
        if (!retreating)
        {
            retreating = true;
            retreatDirection = link.RetreatDirection();
            retreatSteps = 0;
            retryRetreatAt = 0f;
            link.ClearDesignation();
            prop.target = null;
            prop.path?.Clear();
            prop.currentPathSession = null;
        }

        var map = MapCells.Instance;
        if (!map || !retreatMove || prop.path == null || prop.RootSpell || prop.isRepel) return;
        if (prop.path.Count == 0)
        {
            if (retreatSteps >= MaximumRetreatSteps || Time.time < retryRetreatAt) return;
            retryRetreatAt = Time.time + .20f;
            var next = Vector2Int.FloorToInt(self.transform.position) + new Vector2Int(retreatDirection, 0);
            if (map.GetMovementPenalty(next, prop, null) != 0) return;
            prop.path.Add(next);
            retreatSteps++;
        }
        retreatMove.AIBehaviour(self, prop, health);
    }

    internal GameObjectProperty FindTarget(GameObjectProperty prop, GameObjectProperty excluded = null)
    {
        RectInt from = CharacterBase.OccupiedCells(prop);
        GameObjectProperty best = null;
        int distance = int.MaxValue;
        if (MapCells.Instance)
            foreach (var candidate in MapCells.Instance.RegisteredUnits)
                Consider(candidate, prop, from, excluded, ref best, ref distance);
        engineers.Clear();
        TeamCommander.CollectHostileEngineers(prop.side, engineers);
        foreach (var candidate in engineers) Consider(candidate, prop, from, excluded, ref best, ref distance);
        engineers.Clear();
        return best;
    }

    private void Consider(GameObjectProperty candidate, GameObjectProperty self, RectInt from, GameObjectProperty excluded,
        ref GameObjectProperty best, ref int distance)
    {
        if (!candidate || candidate == excluded || TeamRules.IsSameAlliance(self.side, candidate.side) ||
            (self.unreachableTarget == candidate.gameObject && Time.time < self.unreachableUntil)) return;
        RectInt rect = CharacterBase.OccupiedCells(candidate);
        if (!UdayaRuneLink.InAttackRange(self, from, rect) || !link.TryGetEligibleReceiver(candidate, out _)) return;
        int d = Mathf.Max(0, Mathf.Max(rect.xMin - from.xMin, from.xMin - rect.xMax + 1)) +
                Mathf.Max(0, Mathf.Max(rect.yMin - from.yMin, from.yMin - rect.yMax + 1));
        if (d > distance || (d == distance && best && candidate.GetInstanceID() >= best.GetInstanceID())) return;
        best = candidate;
        distance = d;
    }
}
