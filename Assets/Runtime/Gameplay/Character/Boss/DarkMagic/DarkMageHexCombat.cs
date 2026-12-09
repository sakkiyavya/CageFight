using UnityEngine;
using static UnityEngine.Mathf;
using static DarkMageInk;

internal static class DarkMageHexCombat
{
    internal const float StaffFlashLife = .76f;

    public static void Staff(DarkMageInk g, Vector2 o, Vector2 aim, float age, float range)
    {
        if (age < 0 || age >= StaffFlashLife)
            return;
        var n = perp(aim);
        float v = Clamp01(age / StaffFlashLife), life = 1 - v;
        float reach = range * SmoothStep(.06f, 1, Clamp01(age / .095f)), pulse = Sin(PI * Pow(v, .63f));
        Vector2 tip = o + aim * reach;
        System.Func<float, float, float> rough = (x, offset) =>
        {
            int k = FloorToInt(x);
            return Lerp(rnd(k + offset), rnd(k + 1 + offset), x - k) * 2 - 1;
        };
        System.Func<float, Vector2> spine = u =>
        {
            float env = Pow(Max(0, Sin(PI * u)), .52f);
            float scar = (rough(u * 19 + age * 2, 32) * .31f + rough(u * 52 + age * 4, 71) * .14f + rough(u * 93, 14) * .039f);
            return Vector2.Lerp(o, tip, u) + n * scar * env;
        };
        g.Ribbon(spine, .34f * life, tint(shadow, life), 145);
        g.Ribbon(u => spine(u) + n * (.073f + .068f * rough(u * 30, 82)), .19f * life, tint(plum, life * .91f), 145);
        g.Ribbon(spine, .133f * life, tint(jade, life), 145);
        g.Ribbon(spine, .075f * life, tint(mint, life), 145);
        g.Ribbon(spine, .034f * life, tint(light, life), 145);
        for (int j = 0; j < 15; j++)
        {
            float at = .02f + rnd(j + 333) * .83f, len = .035f + rnd(j + 43) * .13f, side = j % 2 == 0 ? -1 : 1;
            float lift = (.24f + .62f * rnd(j + 75)) * (.7f + .6f * pulse), idx = j;
            System.Func<float, Vector2> fork = u => spine(Min(1, at + len * u)) + n * side * (Sin(PI * u) * lift + rough(u * 6, idx + 411) * .11f * Sin(PI * u));
            g.Ribbon(fork, .094f * life, tint(shadow, life), 27);
            g.Ribbon(fork, .038f * life, tint(j % 4 == 0 ? pearl : mint, life), 27);
        }

        // Jagged brush offshoots split forward, with independent lengths and a delayed release.
        for (int j = 0; j < 36; j++)
        {
            float u = rnd(j + 3), side = j % 2 == 0 ? 1 : -1, seed = rnd(80 + j);
            var a = spine(u);
            var b = a + aim * (.35f + 1.45f * seed) + n * side * (.20f + .88f * rnd(j + 72)) * (.37f + pulse);
            var c = b + aim * (.09f + .58f * seed) - n * side * .12f;
            g.Tri(a, b, c, tint(j % 4 == 0 ? gold : j % 3 == 0 ? mint : deep, life * (.5f + .5f * seed)));
        }

        for (int j = 0; j < 24; j++)
        {
            float along = rnd(j + 211), side = j % 2 == 0 ? 1 : -1, seed = rnd(j + 478);
            var from = spine(along);
            float zig = side * (.16f + .48f * seed) * life;
            var bend = from + aim * (.18f + .62f * seed) + n * zig;
            var fork = bend + aim * (.22f + .48f * seed) - n * zig * .66f;
            var point = fork + aim * (.18f + .47f * seed) + n * zig * .37f;
            g.Stroke(from, bend, .043f * life, tint(shadow, life));
            g.Stroke(bend, fork, .034f * life, tint(jade, life));
            g.Stroke(fork, point, .018f * life, tint(light, life));
        }

        for (int j = 0; j < 4; j++)
        {
            var q = o + aim * (age * 4 + j * .19f);
            g.Arc(q, (.10f + .07f * j) * (.6f + pulse), (.26f + .11f * j) * (.6f + pulse), j + age * 5, 2.95f, .047f * life, tint(j % 2 == 0 ? pearl : mint, life), Atan2(aim.y, aim.x) - .22f);
        }

        for (int j = 0; j < 12; j++)
        {
            var a = dir(j * Tau / 12 + rnd(j) * .23f);
            g.Flake(o + a * (age * .8f), Atan2(a.y, a.x), (.32f + .49f * rnd(j + 35)) * life, .05f * life, tint(j % 3 == 0 ? gold : light, life));
        }
    }

    public static void Telegraph(DarkMageInk g, Vector2 o, Vector2 d, float p)
    {
        float v = Clamp01(p);
        if (v <= 0)
            return;
        for (int j = 0; j < 3; j++)
            g.Arc(o, .12f + .38f * (1 - v) + j * .13f, .18f + .33f * (1 - v) + j * .09f, j + v * 3, 4.3f, .023f, tint(j == 0 ? gold : mint, .65f * v), j * .71f);
        g.Stroke(o - d * (.12f + .68f * v), o + d * (.16f + .28f * v), .037f, tint(light, v));
    }

    public static void Bolt(DarkMageInk g, Vector2 head, Vector2 d, float age, int index)
    {
        Vector2 n = perp(d);
        float length = Min(1.98f, age * 25 + .18f), phase = index * 1.83f;
        for (int i = 0; i < 3; i++)
        {
            int branch = i;
            System.Func<float, Vector2> line = u => head - d * (length * (1 - u)) + n * Sin((1 - u) * 7 - age * 19 + phase + branch * 2.12f) * (.05f + .16f * (1 - u)) * Sin(PI * u);
            g.Ribbon(line, .100f, tint(shadow, .82f), 28);
            g.Ribbon(line, .044f, tint(i == 0 ? plum : i == 1 ? gold : mint, .91f), 28);
            if (i == 2)
                g.Ribbon(line, .019f, light, 28);
        }

        float ang = Atan2(d.y, d.x);
        for (int j = 3; j > 0; j--)
            g.Disk(head, .14f + j * .09f, .08f + j * .045f, tint(mint, .095f));
        g.Flake(head, ang, .43f, .16f, deep);
        g.Flake(head + d * .046f, ang, .31f, .095f, mint, true);
        g.Flake(head + d * .087f, ang, .23f, .046f, light);
        for (int j = 0; j < 8; j++)
        {
            float h = rnd(j + index * 3), side = j % 2 == 0 ? -1 : 1;
            Vector2 from = head - d * (.03f + h * .31f);
            Vector2 fork = from - d * (.16f + h * .23f) + n * side * (.08f + .21f * rnd(j + 91));
            g.Stroke(from, fork, .027f, tint(j % 3 == 0 ? pearl : mint, .94f));
            g.Stroke(fork, fork - d * .19f + n * side * .028f, .016f, tint(light, .9f));
        }

        for (int j = 0; j < 2; j++)
        {
            float side = j == 0 ? -1 : 1, shape = index % 3;
            var root = head - d * .08f;
            g.Ribbon(u => root - d * u * (.42f + .14f * shape) + n * (side * Sin(u * 2.54f) * (.10f + shape * .035f)), .035f, tint(shape == 1 ? pearl : mint, .94f), 12);
            var fin = root - d * (.12f + .06f * shape) + n * side * .06f;
            g.Tri(fin, fin - d * .31f + n * side * (.09f + .03f * shape), fin - d * .14f, side > 0 ? plum : jade);
        }

        for (int j = 0; j < 3; j++)
        {
            var q = head - d * (.32f + j * .39f);
            g.Arc(q, .082f + .02f * j, .15f + .035f * j, phase + age * 15, 4.7f, .025f, tint(j == 1 ? pearl : mint, .9f - j * .19f), ang - .38f);
        }
    }

    public static void Hit(DarkMageInk g, Vector2 pos, float age, int salt, bool heavy, bool beam)
    {
        float end = heavy ? .81f : beam ? .52f : .39f, v = age / end;
        if (v < 0 || v >= 1)
            return;
        float scale = heavy ? 1.25f : beam ? .87f : .53f, life = 1 - v;
        for (int j = 0; j < (heavy ? 22 : 13); j++)
        {
            float ang = (j + .5f * rnd(j + salt)) * Tau / (heavy ? 22 : 13);
            Vector2 d = dir(ang);
            d.y = heavy ? Abs(d.y) * 1.38f : d.y * .81f;
            float reach = scale * (.26f + .96f * rnd(j + salt + 31));
            var q = pos + d * (reach * Pow(v, .60f)) - Vector2.up * (heavy ? .48f : .18f) * v * v;
            g.Flake(q, Atan2(d.y, d.x), reach * .47f * life, .055f * scale * life, tint(j % 4 == 0 ? pearl : j % 3 == 0 ? mint : deep, life), j % 2 == 0);
        }

        if (heavy)
            g.Arc(pos, 1.72f * Pow(v, .62f) + .18f, .6f * Pow(v, .62f) + .05f, .1f, 6.26f, .055f * life, tint(gold, life));
    }

    public static void Clock(DarkMageInk g, Vector2 origin, float age)
    {
        if (age < 0 || age > 4.15f)
            return;
        float wind = Clamp01(age / .95f), fade = 1 - Clamp01((age - 3.69f) / .46f);
        float hold = Clamp01((age - .95f) / 2.75f), fly = age < .95f ? wind : 1;
        float r = Lerp(.20f, 3.1f, SmoothStep(0, 1, wind));
        // A stationary broken escapement: two hands arrest at different angles on the lock frame.
        float clock = Min(age, .95f) * 6.7f + Max(0, age - 3.69f) * 4;
        float opacity = (.60f - .22f * hold) * fade;
        for (int i = 0; i < 12; i++)
        {
            float a = i * Tau / 12;
            var ray = new Vector2(Cos(a), Sin(a) * .44f);
            g.Stroke(origin + ray * r * .82f, origin + ray * r, .028f, tint(pearl, opacity * fly));
            if (i % 3 == 0)
                g.Flake(origin + ray * (r + .12f), Atan2(ray.y, ray.x), .13f, .047f, tint(mint, opacity));
        }

        for (int j = 0; j < 2; j++)
        {
            float a = clock * (j == 0 ? 1 : .31f) + j * 1.8f;
            var dir2 = new Vector2(Cos(a), Sin(a) * .44f);
            g.Stroke(origin - dir2 * .30f, origin + dir2 * r * (j == 0 ? .92f : .62f), .052f, tint(light, opacity));
        }

        for (int j = 0; j < 23; j++)
        {
            float a = rnd(j + 31) * Tau;
            float locked = Min(age, .95f) + Max(0, age - 3.69f);
            float z = Repeat(rnd(j + 2) + locked * .31f, 1);
            var q = origin + new Vector2(Cos(a) * (1.1f + 4.9f * rnd(j + 33)), Sin(a) * .80f + z * 2.90f);
            g.Flake(q, a + locked, .039f + .07f * rnd(j + 19), .018f, tint(pearl, opacity * Sin(PI * z) * fly), true);
        }
    }
}
