using UnityEngine;

internal sealed class WorkshopWeaponEffects
{
    enum Brush { Ring, Fire, Wind, Glint, Dust }
    static readonly Color Gold = new Color(1f, .82f, .44f);
    static readonly Color Teal = new Color(.48f, 1f, .88f);
    static readonly Material[] brushes = new Material[5];
    static Sprite quad;
    static Material meshMaterial;
    static readonly int PhaseId = Shader.PropertyToID("_Phase");
    readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
    readonly Transform parent;
    readonly SpriteRenderer reference, body, firstRing, secondRing, flame, wind, rail, glint, throat, secondRail, scuff;
    readonly SpriteRenderer[] dust = new SpriteRenderer[6];
    readonly SpriteRenderer[] embers = new SpriteRenderer[5], tails = new SpriteRenderer[5];
    readonly Vector3[] entry = new Vector3[5];
    readonly float[] captureTime = new float[5];
    readonly UniversalWeaponAccents accents;
    readonly WorkshopWeaponMesh mesh;
    int captures;
    bool isFan;
    Vector3 landing, scrapePosition, hitPosition;
    float landed, scraped, scrapeSide, hitTime, hitAngle;

    public WorkshopWeaponEffects(Transform parent, SpriteRenderer reference)
    {
        this.parent = parent;
        this.reference = reference;
        if (!quad)
        {
            var white = Texture2D.whiteTexture;
            quad = Sprite.Create(white, new Rect(0, 0, white.width, white.height), Vector2.one * .5f, white.width, 0, SpriteMeshType.FullRect);
            var shader = Resources.Load<Shader>("WorkshopEffects");
            var atlas = UniversalEngineerWeaponSettings.Current.workshopEffects;
            for (int i = 0; i < brushes.Length; i++)
            {
                brushes[i] = new Material(shader) { name = "Workshop " + (Brush)i };
                brushes[i].SetTexture("_BrushAtlas", atlas);
                brushes[i].SetFloat("_Kind", i);
            }
            meshMaterial = new Material(Shader.Find("Sprites/Default"));
        }
        body = Make("Workshop Weapon");
        firstRing = Make("Wave Ring", Brush.Ring);
        secondRing = Make("Second Wave Ring", Brush.Ring);
        flame = Make("Flame Plume", Brush.Fire);
        wind = Make("Wind Wall", Brush.Wind);
        rail = Make("Rail Glint", Brush.Glint);
        secondRail = Make("Second Rail", Brush.Glint);
        glint = Make("Contact Glint", Brush.Glint);
        throat = Make("Furnace Throat", Brush.Glint);
        scuff = Make("Blade Skid", Brush.Dust);
        for (int i = 0; i < dust.Length; i++) dust[i] = Make("Impact Dust", Brush.Dust);
        for (int i = 0; i < embers.Length; i++)
        {
            embers[i] = Make("Swallowed Ember", Brush.Glint);
            tails[i] = Make("Ember Tail", Brush.Glint);
        }
        mesh = new WorkshopWeaponMesh(parent, reference, meshMaterial);
        accents = new UniversalWeaponAccents(parent, reference);
        Clear();
    }

    SpriteRenderer Make(string name, Brush? brush = null)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        var renderer = obj.AddComponent<SpriteRenderer>();
        if (brush.HasValue)
        {
            renderer.sprite = quad;
            renderer.sharedMaterial = brushes[(int)brush.Value];
        }
        else if (reference) renderer.sharedMaterial = reference.sharedMaterial;
        renderer.enabled = false;
        return renderer;
    }

    public void Clear()
    {
        Hide();
        body.enabled = false;
        mesh.Clear();
        accents.Clear();
        landed = scraped = hitTime = float.NegativeInfinity;
        captures = 0;
        for (int i = 0; i < captureTime.Length; i++) captureTime[i] = float.NegativeInfinity;
        foreach (var puff in dust) puff.enabled = false;
    }

    void Hide()
    {
        firstRing.enabled = secondRing.enabled = flame.enabled = wind.enabled = false;
        rail.enabled = secondRail.enabled = glint.enabled = throat.enabled = scuff.enabled = false;
        foreach (var spark in embers) spark.enabled = false;
        foreach (var tail in tails) tail.enabled = false;
    }

    public void BeginFrame(float now)
    {
        Hide();
        accents.Draw(now);
        DrawDust(now - landed);
        float skid = (now - scraped) / .27f;
        if (skid < 1f)
        {
            float width = Mathf.Lerp(.30f, 1.15f, Mathf.Sqrt(skid));
            scuff.flipX = scrapeSide < 0f;
            Paint(scuff, scrapePosition + new Vector3(scrapeSide * width * .33f, width * .13f),
                width, width * .32f, 0f, (1f - skid) * .85f, 6);
        }
        float flash = Mathf.Clamp01(1f - (now - hitTime) / .10f);
        if (flash > 0f)
        {
            Paint(glint, hitPosition, .64f * flash, .12f * flash, hitAngle, flash, 17);
            Paint(secondRail, hitPosition, .36f * flash, .08f * flash, hitAngle + 83f, flash, 17);
        }
    }

    public void Dispose() => mesh.Dispose();

    public void SetBody(Texture2D art, bool folding)
    {
        body.sprite = UniversalEngineerWeaponSettings.SpriteFor(art, false);
        isFan = folding;
        mesh.SetFan(folding ? art : null);
    }

    public void Body(Vector3 position, float angle, float size, float open)
    {
        if (isFan)
        {
            body.transform.position = position;
            mesh.Fan(position, angle, size, open);
        }
        else Paint(body, position, size, size, angle, 1, 10);
        mesh.DrawTrail(GlobalRuleManager.WeaponTime);
    }

    public WeaponStrokePlayer Strokes => accents.strokes;
    public Transform WeaponBody => body.transform;
    public Transform WindWall => wind.transform;
    public Transform BladeSkid => scuff.transform;

    public void StartTrail() => mesh.ResetTrail();

    public void Trail(Vector3 edge, float width, bool returning, float now) =>
        mesh.Sample(edge, width, returning, now);

    public void Sparks(Vector3 position, Vector2 direction, bool windColored)
    {
        accents.Burst(position, direction, windColored ? Teal : Gold, windColored ? 5 : 7);
        if (windColored) return;
        hitPosition = position;
        hitTime = GlobalRuleManager.WeaponTime;
        hitAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + 20f;
    }

    public void Scrape(Vector3 position, float side)
    {
        scrapePosition = position;
        scraped = GlobalRuleManager.WeaponTime;
        scrapeSide = side;
    }

    public void Rail(Vector3 center, Vector2 heading, float t)
    {
        float angle = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg;
        Vector3 offset = Vector2.Perpendicular(heading) * .065f;
        Vector3 mid = center + (Vector3)heading * .48f;
        Paint(rail, mid + offset, 1.75f * t, .035f, angle, t * .84f, 5);
        Paint(secondRail, mid - offset, 1.48f * t, .03f, angle, t * .76f, 5);
    }

    public void Vent(Vector3 point, Vector2 direction) => accents.Steam(point, direction);

    public void Pressure(Vector3 hub, float t, bool ratchet)
    {
        float radius = ratchet ? .21f : .095f;
        float angle = t * Mathf.PI * (ratchet ? 2.6f : 1.5f);
        Vector3 orbit = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        Paint(glint, hub + orbit, .13f * t, .075f, angle * Mathf.Rad2Deg, t, 12);
        Paint(throat, hub - orbit, .085f * t, .06f, angle * Mathf.Rad2Deg, t * .85f, 12);
    }

    public void Telegraph(Vector3 point, float t)
    {
        float width = Mathf.Lerp(1.02f, .60f, t);
        Paint(firstRing, point, width, width * .48f, 0, t * .76f, 4);
    }

    public void HammerDrop(Vector3 head, Vector3 ground, float t)
    {
        Telegraph(ground, 1);
        Paint(rail, head + Vector3.up * (t * .64f), t * 1.30f, .13f, 90, t * .8f, 7);
    }

    public void Landing(Vector3 point)
    {
        landed = GlobalRuleManager.WeaponTime;
        landing = point;
        accents.strokes.Play(WeaponStroke.Earth, point + Vector3.up * .31f, Vector2.right, 2.35f, .42f, aspect: .77f);
        accents.Burst(point, Vector2.up, Gold, 12);
    }

    void DrawDust(float age)
    {
        if (age > .53f)
        {
            if (dust[0].enabled || dust[dust.Length - 1].enabled)
                foreach (var puff in dust) puff.enabled = false;
            return;
        }
        for (int i = 0; i < dust.Length; i++)
        {
            int pair = i / 2;
            float t = Mathf.Clamp01((age - .016f * pair) / (.38f + .045f * pair));
            float speed = .52f + .27f * pair;
            float x = (i % 2 == 0 ? -1f : 1f) * (.09f + speed * (1f - (1f - t) * (1f - t)));
            float y = .04f + Mathf.Sin(t * Mathf.PI) * (.18f + .08f * (3 - pair));
            var pos = landing + new Vector3(x, y);
            float size = (.65f + .14f * (2 - pair)) * (.35f + .8f * t);
            dust[i].flipX = i % 2 == 0;
            Paint(dust[i], pos, size, size * .52f, (i % 2 == 0 ? -1f : 1f) * (6f + t * 7f), (1f - t) * Mathf.Clamp01(t * 12f), 8);
        }
    }

    public void Waves(Vector3 center, float outer, float inner, float age, float radius, float delay, float speed, float aspect)
    {
        Wave(firstRing, center, outer, age, radius, speed, aspect, 1f);
        if (inner > 0f) Wave(secondRing, center, inner, age - delay, radius, speed, aspect, .83f);
        float flash = 1f - Mathf.Clamp01(age / .11f);
        Paint(glint, center + Vector3.up * .06f, .92f * flash, .20f, 0, flash, 16);
    }

    void Wave(SpriteRenderer ring, Vector3 center, float radius, float age, float limit, float speed, float aspect, float strength)
    {
        float alpha = Mathf.Clamp01((limit / speed + .14f - age) / .24f);
        float diameter = 2f * radius * 1.08f;
        Paint(ring, center, diameter, diameter * aspect, 0, alpha * strength, 7);
    }

    public void Absorb(Vector3 impact)
    {
        int slot = captures++ % embers.Length;
        entry[slot] = impact;
        accents.strokes.Play(WeaponStroke.Ember, impact, Vector2.right, .9f, .26f, StrokeMotion.Contract, turn: -65f);
        captureTime[slot] = GlobalRuleManager.WeaponTime;
    }

    static Vector3 Inward(Vector3 from, Vector3 to, float t, int slot)
    {
        Vector2 delta = to - from;
        Vector3 across = Vector2.Perpendicular(delta.normalized);
        float bend = Mathf.Sin(Mathf.PI * t) * Mathf.Min(.31f, delta.magnitude * .52f);
        return Vector3.Lerp(from, to, t * t) + across * (slot % 2 == 0 ? bend : -bend);
    }

    public void DrawAbsorption(Vector3 mouth, float now, int absorbed)
    {
        for (int i = 0; i < entry.Length; i++)
        {
            float t = (now - captureTime[i]) / .27f;
            if (t >= 1) continue;
            Vector3 tip = Inward(entry[i], mouth, t, i);
            Vector3 tail = Inward(entry[i], mouth, Mathf.Max(0, t - .27f), i);
            Vector2 delta = tip - tail;
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            Paint(tails[i], (tip + tail) * .5f, delta.magnitude, .08f, angle, .9f, 14);
            Paint(embers[i], tip, .19f * (1f - .55f * t), .11f, angle, 1, 15);
        }
        float glow = .16f + .035f * absorbed + .028f * Mathf.Sin(now * 24f);
        Paint(throat, mouth, glow * 1.5f, glow, 0, .95f, 13);
    }

    public void Fire(Vector3 mouth, float side, float length, float t, float scale)
    {
        float alpha = 1f - Mathf.SmoothStep(0, 1, (t - .55f) / .45f);
        flame.flipX = side < 0;
        float height = 1.42f * scale * Mathf.Clamp01(length / scale);
        Paint(flame, mouth + new Vector3(side * length * .5f, .16f * height), length, height, 0, alpha, 13, t);
        Paint(throat, mouth, .32f, .15f, 0, alpha, 14);
    }

    public void Wind(Vector3 center, float side, float t, float fullHeight, float width)
    {
        float unfurl = Mathf.SmoothStep(0, 1, t / .22f);
        float alpha = 1f - Mathf.SmoothStep(0, 1, (t - .77f) / .23f);
        float height = fullHeight * (.19f + .81f * unfurl);
        wind.flipX = side < 0;
        Paint(wind, center, width, height, 0, alpha * Mathf.Lerp(.36f, .68f, unfurl), 12, t);
    }

    void Paint(SpriteRenderer renderer, Vector3 position, float width, float height, float angle, float opacity, int order, float progress = 0)
    {
        renderer.enabled = renderer.sprite && opacity > .001f && width > .001f && height > .001f;
        if (!renderer.enabled) return;
        renderer.color = new Color(1, 1, 1, Mathf.Clamp01(opacity));
        renderer.sortingLayerID = reference ? reference.sortingLayerID : 0;
        renderer.sortingOrder = (reference ? reference.sortingOrder : 0) + order;
        renderer.transform.SetPositionAndRotation(position, Quaternion.Euler(0, 0, angle));
        renderer.transform.localScale = new Vector3(width, height, 1);
        if (renderer == flame || renderer == wind)
        {
            properties.SetFloat(PhaseId, progress);
            renderer.SetPropertyBlock(properties);
        }
    }
}
