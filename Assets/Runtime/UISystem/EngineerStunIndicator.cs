using FairyGUI;
using UnityEngine;

/// <summary>Overhead stars driven by the bound engineer's stun timer.</summary>
internal sealed class EngineerStunIndicator : GComponent
{
    private const int StarCount = 3;
    private const float OrbitPeriod = 1.16f;
    private const float IntroTime = .22f;
    private const float FadeTime = .28f;
    private const float OrbitWidth = 138f;
    private const float OrbitHeight = 29f;
    private const float FullTurn = Mathf.PI * 2f;

    private readonly GGraph[] trails = new GGraph[StarCount];
    private readonly GImage[] stars = new GImage[StarCount];
    private readonly GGraph glint;
    private float startedAt;
    private float endedAt;
    private bool wasStunned;

    internal EngineerStunIndicator(NTexture starTexture)
    {
        name = "EngineerStunIndicator";
        touchable = false;
        for (int i = 0; i < StarCount; i++)
        {
            var trail = new GGraph { touchable = false };
            trail.DrawPolygon(40, 8, new[]
            {
                new Vector2(0, 4), new Vector2(28, 1), new Vector2(40, 4), new Vector2(28, 7)
            }, new Color32(249, 177, 71, 255));
            trail.SetPivot(.5f, .5f, true);
            trails[i] = trail;
            AddChild(trail);
        }
        for (int i = 0; i < StarCount; i++)
        {
            var star = new GImage { texture = starTexture, touchable = false };
            star.SetSize(64, 64);
            star.SetPivot(.5f, .5f, true);
            stars[i] = star;
            AddChild(star);
        }
        glint = new GGraph { touchable = false };
        glint.DrawPolygon(30, 30, new[]
        {
            new Vector2(15, 0), new Vector2(18, 12), new Vector2(30, 15), new Vector2(18, 18),
            new Vector2(15, 30), new Vector2(12, 18), new Vector2(0, 15), new Vector2(12, 12)
        }, new Color32(255, 231, 167, 255));
        glint.SetPivot(.5f, .5f, true);
        glint.SetXY(134, -29);
        AddChild(glint);
        Reset();
    }

    internal void Reset()
    {
        wasStunned = false;
        endedAt = float.NegativeInfinity;
        visible = false;
    }

    /// <returns>Fraction of the gap to reserve between the helmet and the health bar.</returns>
    internal float Refresh(bool stunned, float now)
    {
        if (stunned != wasStunned)
        {
            wasStunned = stunned;
            if (stunned) startedAt = now;
            else endedAt = now;
        }

        float fade = stunned ? 1f : 1f - Mathf.Clamp01((now - endedAt) / FadeTime);
        visible = fade > 0f;
        if (!visible) return 0f;

        float elapsed = now - startedAt;
        float activeTime = (stunned ? now : endedAt) - startedAt;
        float intro = Mathf.SmoothStep(0f, 1f, activeTime / IntroTime);
        float amount = intro * fade;
        float spread = 1f + .16f * Mathf.Exp(-8f * elapsed) * Mathf.Sin(elapsed * 17f);
        float angle = elapsed * FullTurn / OrbitPeriod - .52f;
        float lift = Mathf.Sin(elapsed * 4f) * 4f;
        for (int i = 0; i < StarCount; i++)
        {
            float phase = angle + i * FullTurn / StarCount;
            float depth = (Mathf.Sin(phase) + 1f) * .5f;
            Vector2 head = Orbit(phase) * spread;
            Vector2 tail = Orbit(phase - .38f) * spread;
            Vector2 movement = head - tail;
            Vector2 center = (head + tail) * .5f;
            var trail = trails[i];
            trail.SetXY(center.x, center.y + lift);
            trail.SetScale(movement.magnitude / 40f, .75f + depth * .35f);
            trail.rotation = Mathf.Atan2(movement.y, movement.x) * Mathf.Rad2Deg;
            trail.alpha = amount * (.18f + depth * .44f);

            var star = stars[i];
            float size = (.61f + depth * .46f - i * .04f) * spread;
            star.SetXY(head.x, head.y + lift);
            star.SetScale(size, size);
            star.rotation = 20f * Mathf.Sin(phase + .43f);
            star.alpha = amount * (.57f + .43f * depth);
        }

        float flashTime = Mathf.Repeat(elapsed, OrbitPeriod);
        glint.visible = flashTime > .24f && flashTime < .45f;
        if (glint.visible)
        {
            float flash = Mathf.Sin((flashTime - .24f) * Mathf.PI / .21f);
            glint.alpha = flash * amount * .84f;
            glint.SetScale(.48f + flash * .52f, .48f + flash * .52f);
        }
        return amount;
    }

    private static Vector2 Orbit(float angle) =>
        new Vector2(OrbitWidth * Mathf.Cos(angle), OrbitHeight * Mathf.Sin(angle));
}
