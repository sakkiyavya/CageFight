using UnityEngine;

/// <summary>Scene-owned gameplay services used by the published battle HUD.</summary>
public sealed class FairyGuiBattleControls : MonoBehaviour
{
    [SerializeField] internal GameplaySpellBar Spells;
    [SerializeField] internal BuildingButton[] Buildings;
    [SerializeField] internal BuildingUpgradeButton Upgrade;
    [SerializeField] internal BuildingRemoveButton Remove;
    [SerializeField] internal GlobalRuleIndicator Rules;
    [SerializeField] internal JoyStick Joystick;
    [SerializeField] internal StageGoalTracker Goal;
}