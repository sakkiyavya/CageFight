using UnityEngine;

/// <summary>Presentation hooks for the troop's existing attack clip and damage confirmation.</summary>
[RequireComponent(typeof(GameObjectProperty))]
public sealed class TroopMeleeFeedback : MonoBehaviour
{
    public enum Style { Pick, Staff, Shield, Fist, Club }

    [SerializeField] private Style style;
    [SerializeField] private Material material;
    private GameObjectProperty properties;

    private void Awake() => properties = GetComponent<GameObjectProperty>();

    public void PlayMeleeSwing()
    {
        if (!properties.isDead && !properties.MinecartCarrier)
            MeleeFeedbackBatch.Show(material, style, MeleeFeedbackBatch.Cue.Swing, transform.position, Facing);
    }

    public void PlayMeleeGround()
    {
        if (properties.isDead || properties.MinecartCarrier) return;
        Vector3 direction = Facing;
        float reach = style == Style.Fist ? .94f : style == Style.Shield ? 1.21f : .68f;
        MeleeFeedbackBatch.Show(material, style, MeleeFeedbackBatch.Cue.Ground,
            transform.position + direction * reach + Vector3.up * .06f, direction);
    }

    internal void PlayHit(Vector3 position, Vector3 direction) =>
        MeleeFeedbackBatch.Show(material, style, MeleeFeedbackBatch.Cue.Hit, position, direction);

    private Vector3 Facing => properties.isFacingLeft ? Vector3.left : Vector3.right;
}
