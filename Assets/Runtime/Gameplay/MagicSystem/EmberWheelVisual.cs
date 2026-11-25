using UnityEngine;
using static SpellVfxMesh;

public sealed class EmberWheelVisual : MonoBehaviour
{
    const int ContactCount = 6;
    static readonly Color Amber = new Color(1f, .68f, .20f);
    static readonly Color Orange = new Color(1f, .24f, .06f);
    static readonly Color WhiteHot = new Color(1f, .95f, .72f);
    static readonly Color Iron = new Color(.41f, .18f, .11f);
    [SerializeField] Sprite wheelSprite;
    [SerializeField] Material effectMaterial;
    [SerializeField] AudioClip rollSound, clangSound, shatterSound;

    readonly Vector3[] contact = new Vector3[ContactCount];
    readonly float[] contactTime = new float[ContactCount];
    SpriteRenderer wheel;
    SpellVfxMesh effects;
    Vector2 direction;
    Vector3 firstPoint;
    float firstTime, firstAngle, facing, radius, lastDistance, rollAngle;
    int contactIndex;
    bool firstContact;

    void Awake()
    {
        wheel = new GameObject("Molten iron wheel").AddComponent<SpriteRenderer>();
        wheel.transform.SetParent(transform, false);
        wheel.sprite = wheelSprite;
        wheel.sortingLayerID = SortingLayer.NameToID("OnMap");
        wheel.sortingOrder = 7;
        wheel.enabled = false;
        effects = new SpellVfxMesh(transform, effectMaterial, wheel, 6);
    }

    public void Begin(Vector2 axis, float casterFacing)
    {
        direction = axis;
        facing = Mathf.Abs(axis.x) > .08f ? Mathf.Sign(axis.x) : Mathf.Sign(casterFacing);
        lastDistance = rollAngle = 0f;
        Play(rollSound, .61f);
    }

    public void Roll(Vector3 foot, float distance, float age, bool held)
    {
        float previousRadius = EmberWheelSpell.Radius * EmberWheelSpell.WheelScale(lastDistance);
        radius = EmberWheelSpell.Radius * EmberWheelSpell.WheelScale(distance);
        float heat = Mathf.Clamp01(distance / 2.2f);
        rollAngle -= facing * (distance - lastDistance) * Mathf.Rad2Deg / ((radius + previousRadius) * .5f);
        lastDistance = distance;
        Vector3 center = foot + Vector3.up * radius;
        wheel.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, 0f, rollAngle));
        if (wheelSprite)
            wheel.transform.localScale = Vector3.one * (radius * 2f / Mathf.Max(wheelSprite.bounds.size.x, wheelSprite.bounds.size.y));
        wheel.color = Color.Lerp(new Color(.61f,.32f,.27f,.94f), Color.white, heat);
        wheel.enabled = true;

        effects.Begin();
        effects.Glow(foot, radius * .92f, .18f, Alpha(Orange, .56f * heat));
        effects.Glow(foot, radius * .52f, .10f, Alpha(Amber, .59f * heat));
        DrawWake(foot, distance, age, heat);
        if (firstContact && age - firstTime < .2f)
            DrawHit(firstPoint, held ? 0f : Mathf.Clamp01((age-firstTime)/.2f), 1f);
        for (int i = 0; i < ContactCount; i++)
        {
            float t = (age - contactTime[i]) / .18f;
            if (contactTime[i] > 0f && t >= 0f && t < 1f) DrawHit(contact[i], t, .38f);
        }
        effects.Submit();
    }

    void DrawWake(Vector3 foot, float distance, float age, float heat)
    {
        Vector3 backward = -(Vector3)direction;
        // Two long bands scrape back from the same point that touches the earth.
        float trail = Mathf.Min(distance + .1f, 4.25f);
        for (int i = 0; i < 2; i++)
        {
            Vector3 last = foot;
            for (int j = 1; j <= 9; j++)
            {
                float t = j / 9f;
                Vector3 next = foot + backward * (trail * t * (1f - .18f * i));
                next.y += t * (.14f + i * .57f) + Mathf.Sin(age * 26f - t * 7f) * .075f * t;
                float alpha = heat * (1f - t * t);
                effects.Strip(last, next, .085f * (1f - t + .11f), .059f * (1f - t),
                    Alpha(Orange, alpha), Alpha(Amber, alpha * .82f));
                effects.Strip(last, next, .032f * (1f - t + .11f), .024f * (1f - t),
                    Alpha(WhiteHot, alpha), Alpha(Amber, alpha * .90f));
                last = next;
            }
        }
        for (int i = 0; i < 16; i++)
        {
            float t = Mathf.Repeat(age * (1.65f + i % 5 * .13f) + i * .21f, 1f);
            Vector3 particle = foot + backward * t * trail + Vector3.up * (t * (.20f + i % 5 * .23f));
            Color hue = i % 3 == 0 ? WhiteHot : Amber;
            float fade = (1f - t) * heat;
            effects.Strip(particle, particle + backward * (.13f + .38f * t), .024f * fade, 0f, Alpha(hue, fade), Color.clear);
        }
    }

    public void Clang(Vector3 point, float age)
    {
        firstContact = true;
        firstPoint = point;
        firstTime = age;
        Play(clangSound, .88f);
    }

    public void Spark(Vector3 point, float age)
    {
        contact[contactIndex] = point;
        contactTime[contactIndex] = age;
        contactIndex = (contactIndex + 1) % ContactCount;
    }

    void DrawHit(Vector3 point, float t, float strength)
    {
        float alpha = (1f - t) * (1f - t) * strength;
        effects.Glow(point, .64f * strength, .40f * strength, Alpha(Amber, alpha));
        effects.Glow(point, .26f * strength, .22f * strength, Alpha(Color.white, alpha));
        for (int i = 0; i < 8; i++)
        {
            Vector3 ray = Dir(i * .785f + .26f);
            Vector3 start = point + ray * t * .49f;
            effects.Strip(start, start + ray * ((.44f + i % 3 * .27f) * strength), .059f * alpha, 0f,
                Alpha(Color.white, alpha), Alpha(Amber, alpha * .40f));
        }
    }

    public void Break()
    {
        firstAngle = wheel.transform.eulerAngles.z * Mathf.Deg2Rad;
        Play(shatterSound, .73f);
    }

    public void Shatter(Vector3 foot, float age)
    {
        wheel.enabled = false;
        float t = Mathf.Clamp01(age / EmberWheelSpell.DebrisTime);
        float flash = 1f - Mathf.Clamp01(age / .18f);
        effects.Begin();
        effects.Glow(foot, 1.4f + .7f * t, .17f, Alpha(Orange, (1f-t) * .61f));
        effects.Glow(foot + Vector3.up * .59f, .72f, .43f, Alpha(Amber, flash * .77f));
        for (int i = 0; i < 13; i++)
        {
            Vector3 rim = Dir(firstAngle + i * 2.39f);
            float coast = 1f - (1f - t) * (1f - t);
            Vector3 p = foot + (Vector3)direction * (coast * (.73f + i % 5 * .25f)) +
                rim * (radius * .92f + t * .7f);
            float height = radius * (1f + rim.y * .92f) * (1f - t * t);
            p.y = foot.y + Mathf.Max(.07f, height + (.48f + .38f * (i % 4)) * Mathf.Sin(t * Mathf.PI));
            float fade = 1f - Mathf.InverseLerp(.57f, 1f, t);
            effects.Crystal(p, Dir(i * 1.37f + t * 5f), .39f + i % 3 * .09f, .11f, Alpha(Iron, fade));
            effects.Strip(p, p + Dir(i * 1.37f + t * 5f) * .22f, .025f * fade, 0f,
                Alpha(Orange, fade), Alpha(Amber, fade * .52f));
        }
        effects.Submit();
    }

    void Play(AudioClip clip, float gain)
    {
        if (clip && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(clip, 32, transform, gain);
    }

    public void Hide()
    {
        if (wheel) wheel.enabled = false;
        effects?.Hide();
        firstContact = false;
        contactIndex = 0;
        System.Array.Clear(contactTime, 0, ContactCount);
    }

    void OnDestroy() => effects?.Dispose();
}
