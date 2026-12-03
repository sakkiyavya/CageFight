using UnityEngine;
using static UnityEngine.Mathf;
using static DarkMageInk;

internal static class DarkMageConjuring
{
    static float ease(float v) => SmoothStep(0, 1, Clamp01(v));
    public static void Draw(DarkMageInk floor, DarkMageInk air, Vector2 foot, Vector2 hand, Vector2 gate, float t, float birthAge)
    {
        float p = Clamp01(t / 10), alive = 1 - ease(birthAge / .65f), grow = ease(t / 7);
        if (alive > .001f)
        {
            Sigil(floor, foot, t, p, grow, alive);
            Energy(air, foot, hand, t, p, alive * (1 - ease((t - 9.78f) / .48f)));
        }

        if (t > 7.85f && birthAge < 1.3f)
            Portal(floor, air, gate, t - 7.85f, birthAge);
    }

    static void Sigil(DarkMageInk g, Vector2 c, float t, float p, float grow, float alpha)
    {
        float R = .75f + 2.59f * grow;
        g.Disk(c, R, .37f * R, tint(shadow, .39f * alpha * ease(t)));
        for (int k = 0; k < 3; k++)
        {
            float a = t * (k % 2 == 0 ? .29f : -.41f) + k * 1.33f, r = R * (1 - .12f * k);
            float born = ease((t - k * .65f) / 2.35f);
            for (int h = 0; h < 4; h++)
            {
                float s = a + h * PI * .5f, range = (PI * .5f - .055f) * born;
                g.Arc(c, r, r * .37f, s, range, .047f, tint(shadow, alpha));
                g.Arc(c, r, r * .37f, s, range, .018f, tint(k == 1 ? gold : mint, alpha * (.70f + .28f * p)));
            }
        }

        for (int j = 0; j < 24; j++)
        {
            float a = j * Tau / 24 + t * .136f;
            float activation = ease((t - .60f - j * .13f) / .48f);
            if (activation <= 0)
                continue;
            Vector2 ray = new Vector2(Cos(a), Sin(a) * .37f), tan = new Vector2(-Sin(a), Cos(a) * .37f);
            var start = c + ray * (R * .83f);
            g.Rune(start, tan, ray, j, alpha * activation, R * .34f);
            if (j % 3 != 0)
                continue;
            float length = R * .72f * activation;
            var node = c + ray * (R * .70f);
            var point = c + ray * (R * .70f - length);
            g.Stroke(node, node - ray * length * .32f + tan * .15f, .023f, tint(jade, alpha));
            g.Stroke(node - ray * length * .32f + tan * .15f, point, .017f, tint(mint, alpha * .83f));
            g.Flake(c + ray * (R + .09f), Atan2(ray.y, ray.x), .13f, .043f, tint(gold, alpha), true);
        }

        // Secondary fine line grows outward from each junction like a pen touching paper.
        for (int j = 0; j < 8; j++)
        {
            float born = ease((t - 3.1f - j * .20f) / 1.7f);
            if (born <= 0)
                continue;
            float a = j * Tau / 8 - t * .12f;
            g.Ribbon(u =>
            {
                float v = u * born, angle = a + .55f * Sin(v * PI);
                float r = R * (.24f + .46f * v);
                return c + new Vector2(Cos(angle) * r, Sin(angle) * r * .37f);
            }, .018f, tint(gold, alpha * .77f));
        }
    }

    static void Energy(DarkMageInk g, Vector2 foot, Vector2 c, float t, float p, float alpha)
    {
        if (alpha < .001f)
            return;
        float r = (.10f + .24f * ease(t / 4.8f)) * (1 + .075f * Sin(t * 3.8f) + .16f * ease((p - .75f) / .25f));
        for (int j = 0; j < 7; j++)
        {
            float born = ease((t - j * .42f) / 1.25f);
            if (born <= 0)
                continue;
            float a = j * Tau / 7;
            float span = (1.05f + p * 1.10f) * born;
            Vector2 start = foot + new Vector2(Cos(a + .2f * t) * span, Sin(a + .2f * t) * span * .35f + .12f);
            System.Func<float, Vector2> curve = u =>
            {
                float v = 1 - u, twist = a + u * 3.90f + t * .77f;
                return Vector2.Lerp(start, c, ease(u)) + new Vector2(Cos(twist) * .40f, Sin(twist) * .36f + .1f) * Sin(u * PI) * span;
            };
            float bead = Repeat(t * (.35f + j * .016f) + rnd(j), 1);
            g.Ribbon(u => curve(u), .028f, tint(j % 2 == 0 ? jade : plum, .60f * alpha * born), 31);
            g.Ribbon(u => curve(Clamp01(bead - (1 - u) * .23f)), .022f, tint(j % 3 == 0 ? pearl : mint, .83f * alpha * born), 12);
            g.Flake(curve(bead), a + t * 2, .036f, .018f, tint(light, alpha * born));
        }

        for (int j = 4; j > 0; j--)
            g.Disk(c, r * (1 + j * .22f), r * (1 + j * .20f), tint(jade, alpha * .045f));
        // The hand-painted volume occupies the centre, the ink mesh only describes its orbit.
        for (int j = 0; j < 5; j++)
        {
            float a = t * (j % 2 == 0 ? 2.1f : -1.6f) + j * 1.50f;
            g.Arc(c, r * (1.06f + .16f * j), r * (.44f + .105f * j), a, 3.8f, .024f + (j == 0 ? .02f : 0), tint(j == 0 ? pearl : j == 3 ? gold : mint, alpha * (1 - .09f * j)), j * .97f + .26f * Sin(t * .64f));
        }

        for (int j = 0; j < 26; j++)
        {
            float phase = Repeat(t * (.25f + rnd(j) * .25f) + rnd(j + 71), 1), a = rnd(j + 20) * Tau + 2.4f * phase;
            float dist = (.22f + 1.35f * (1 - phase)) * ease((t - .1f) / 2);
            Vector2 q = c + new Vector2(Cos(a) * dist, Sin(a) * dist * .63f + phase * .14f);
            g.Flake(q, a + 1.4f, .025f + .055f * rnd(j + 51), .015f, tint(j % 4 == 0 ? gold : mint, alpha * Sin(phase * PI) * .85f));
        }
    }

    internal static void Portal(DarkMageInk floor, DarkMageInk g, Vector2 c, float age, float birth)
    {
        float open = ease(age / 1.85f), close = 1 - ease((birth - .14f) / 1.10f);
        float k = open * close;
        if (k < .003)
            return;
        float h = 3.10f * open, w = (.09f + 1.18f * open) * close;
        c += Vector2.down * .26f;
        floor.Disk(c, w * 1.38f, w * .34f, tint(shadow, .83f * k));
        for (int side = -1; side <= 1; side += 2)
        {
            int sign = side;
            System.Func<float, Vector2> lip = u =>
            {
                float bulge = Pow(Max(0, Sin(PI * u)), .75f);
                return c + new Vector2(sign * w * bulge * (.64f + .24f * Sin(6 * u + age) + .10f * Sin(17 * u - age * 2)) + .17f * Sin(4 * u) * open, h * u);
            };
            g.Ribbon(lip, .060f, tint(plum, k * .82f), 42);
            g.Ribbon(u => lip(u) + Vector2.right * sign * .045f, .023f, tint(mint, k * .75f), 42);
            for (int j = 0; j < 7; j++)
            {
                float z = (j + .45f) / 7;
                var a = lip(z);
                float stretch = (.28f + .30f * rnd(j)) * open;
                g.Ribbon(u => a + new Vector2(sign * stretch * (u + .33f * Sin(u * 4)), (.43f + .36f * rnd(j + 20)) * u - .23f * Sin(u * PI)), .045f, tint(j % 2 == 0 ? deep : jade, k), 14);
            }
        }

        for (int j = 0; j < 32; j++)
        {
            float cycle = Repeat(age * .63f + rnd(j + 40), 1), side = j % 2 == 0 ? 1 : -1;
            var q = c + new Vector2(side * (w * .65f + cycle * (.3f + rnd(j) * .8f)), cycle * (2 + 1.6f * rnd(j + 82)));
            g.Flake(q, 1.52f + side * .36f, .035f + .10f * rnd(j + 21), .027f, tint(j % 4 == 0 ? pearl : mint, k * Sin(cycle * PI)));
        }

        if (birth >= 0 && birth < 1)
        {
            float v = ease(birth / .94f);
            floor.Arc(c, .3f + 2.45f * v, .1f + .7f * v, .1f, 6.25f, .08f * (1 - v), tint(mint, 1 - v));
        }
    }
}
