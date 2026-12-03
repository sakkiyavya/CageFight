using UnityEngine;

internal sealed partial class StatusMotion
{
    internal const float AshBreakDuration = .46f;
    internal const int AshIndicesPerTrail = 300;
    static readonly Color AshGlass = C(0x113b48), AshRim = C(0x42e8c4), AshCoal = C(0x202536);
    static readonly Color AshBrass = C(0xd59b63), AshSpark = C(0xffca70);

    internal void DrawAsh(Bounds bounds, float height, float now, TransientAshState state,
        float[] brokenPhases, int brokenCount, float breakEnd)
    {
        pen.Place(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z), height, 1f);
        float radius = Mathf.Max(.47f, bounds.extents.x / height + .20f);
        for (int i = 0; i < state.LayerCount; i++)
        {
            float phase = state.OrbitPhase(i);
            float angle = now * 2.2f + phase;
            Vector2 center = EmberOrbit(angle, phase, radius);
            float formed = Mathf.SmoothStep(.18f, 1f, Sat(state.Age(i, now) / .28f));
            float remaining = Sat(state.Remaining(i, now) / .48f);
            float size = formed * Mathf.Lerp(.22f, 1f, remaining) * (.74f + .11f * Sin(angle));
            // The ember pulls together from the wearer's chest, burns, then lifts away as cinders.
            center = Vector2.Lerp(V(0, .56f), center, formed) + V(0, (1f - remaining) * .20f);
            Vector2 right = D(.25f * Sin(angle + phase));
            Vector2 up = V(-right.y, right.x);
            float flow = Loop(now * .94f + phase);
            DrawHourglass(center, right * size, up * size, flow);
            for (int j = 0; j < 4; j++)
            {
                float drift = Loop(flow + j * .25f);
                Vector2 dust = EmberOrbit(angle - drift * .63f, phase, radius);
                dust += V(.032f * Sin(phase + j * 2f + drift * 3f), drift * (.11f + .16f * (1f - remaining)));
                dust = Vector2.Lerp(center, dust, formed);
                float grain = (.014f + .012f * (1f - drift)) * (1f - drift);
                pen.Chip(dust, right * grain, up * grain * 1.5f, j == 0 ? AshSpark : AshRim);
            }
        }

        float burst = 1f - (breakEnd - now) / AshBreakDuration;
        if (brokenCount == 0 || burst < 0f || burst >= 1f) return;
        float breakTime = breakEnd - AshBreakDuration;
        for (int i = 0; i < brokenCount; i++)
        {
            float phase = brokenPhases[i];
            Vector2 origin = EmberOrbit(breakTime * 2.2f + phase, phase, radius);
            for (int j = 0; j < 6; j++)
            {
                float scatter = R(j + i * 7f);
                Vector2 dir = D((j + .63f * scatter) * Mathf.PI / 3f + phase);
                Vector2 pos = origin + dir * (.045f + burst * (.15f + .19f * scatter)) + V(0, .13f * burst);
                Vector2 axis = D(phase + j + burst * 4f) * ((.028f + .021f * scatter) * (1f - burst));
                pen.Chip(pos, V(-axis.y, axis.x) * .49f, axis, j % 3 == 0 ? AshSpark : AshRim);
            }
        }
    }

    static Vector2 EmberOrbit(float angle, float phase, float radius) =>
        V(radius * Mathf.Cos(angle), .53f + .31f * Sin(angle) + .12f * Sin(angle * 2f - phase));

    void DrawHourglass(Vector2 center, Vector2 right, Vector2 up, float flow)
    {
        Vector2 lip = right * .105f, neck = right * .018f, high = center + up * .14f, low = center - up * .14f;
        pen.Light(center, .22f, turq, .53f);
        pen.Plate(high - lip, high + lip, center + neck, center - neck, AshGlass);
        pen.Plate(center - neck, center + neck, low + lip, low - lip, AshGlass);
        // Cold embers run upwards. As the lower chamber empties the upper one fills.
        float fill = flow < .87f ? flow / .87f : (1f - flow) / .13f;
        Vector2 lowerSurface = low + up * (.026f + .074f * (1f - fill));
        Vector2 lowerWidth = right * (.085f - .047f * (1f - fill));
        pen.Plate(low - lip * .83f, low + lip * .83f, lowerSurface + lowerWidth, lowerSurface - lowerWidth, AshRim);
        Vector2 sandTop = center + up * (.024f + .096f * fill);
        Vector2 sandWidth = right * (.016f + .057f * fill);
        pen.Plate(center - neck * .4f, center + neck * .4f, sandTop + sandWidth, sandTop - sandWidth, ice);
        pen.Chip(center + up * Mathf.Lerp(-.09f,.09f,flow), right * .014f, up * .024f, AshSpark);

        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 cap = center + up * (.15f * side);
            pen.Plate(cap - lip * 1.18f, cap + lip * 1.18f, cap + lip + up * (.029f * side),
                cap - lip + up * (.029f * side), AshCoal);
            pen.Plate(cap - lip * 1.13f, cap + lip * 1.13f, cap + lip + up * (.014f * side),
                cap - lip + up * (.014f * side), AshBrass);
            Vector2 corner = high + lip * side;
            pen.Stroke(corner, corner - up * .08f, center + neck * side, center, .011f, AshRim, steps: 6);
            corner = low + lip * side;
            pen.Stroke(center, center + neck * side, corner + up * .07f, corner, .009f, ice, steps: 6);
        }
    }
}
