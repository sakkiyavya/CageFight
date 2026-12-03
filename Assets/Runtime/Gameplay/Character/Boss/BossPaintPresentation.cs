using System.Collections.Generic;
using UnityEngine;

/// <summary>World-space cels from the approved boss take. Combat owns all timings and contacts.</summary>
[DisallowMultipleComponent]
public sealed class BossPaintPresentation : MonoBehaviour
{
    [SerializeField]
    bool mechanical;
    [SerializeField]
    Sprite beam, beamTail, interceptBeam, repairBeam, charge, flight;
    [SerializeField]
    Sprite[] hit, heavy, swingA, swingB, secondary, death;
    [SerializeField]
    Sprite mouth;
    [SerializeField]
    AudioClip chargeSound, strikeSound, heavySound, shotSound, breakSound;
    SpriteRenderer body, windup;
    SpriteRenderer posed;
    MaterialPropertyBlock tint;
    GameObjectProperty owner;
    Animator animator;
    readonly List<Pulse> pulses = new List<Pulse>();
    string attack;
    float fireTime;
    float clipLength;
    int stateHash;
    bool released;
    float deathStart;

    sealed class Pulse
    {
        public SpriteRenderer art;
        public Sprite[] frames;
        public float began, duration, scale;
        public Vector3 position;
        public bool left;
    }

    void Awake()
    {
        body = GetComponent<SpriteRenderer>();
        owner = GetComponent<GameObjectProperty>();
        animator = GetComponent<Animator>();
        windup = Make("蓄力原画");
        posed = Make("出招姿态");
        tint = new MaterialPropertyBlock();
    }
    SpriteRenderer Make(string label)
    {
        var renderer = new GameObject(label).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(transform, false);
        renderer.sortingLayerID = body.sortingLayerID;
        renderer.enabled = false;
        return renderer;
    }
    void OnEnable()
    {
        deathStart = float.PositiveInfinity;
        owner.OnHitted += Hurt;
    }
    void OnDisable()
    {
        owner.OnHitted -= Hurt;
        attack = null;
        RestorePose();
        windup.enabled = false;
        foreach (var p in pulses)
            p.art.enabled = false;
    }
    void Hurt(Damage damage)
    {
        if (damage.finalDamage > 1 && !damage.missed)
            Paint(hit, body.bounds.center, .30f, .68f);
    }
    internal Sprite Beam(bool guarding, bool repair, bool tail)
    {
        if (repair)
            return repairBeam;
        if (guarding)
            return interceptBeam;
        return tail ? beamTail : beam;
    }
    internal Sprite Charge => charge;
    internal int SortingOrder => body.sortingOrder;
    internal void DroneContact(Vector3 at, bool defending)
    {
        Sound(defending ? breakSound : shotSound, .52f);
        Paint(defending ? swingB : hit, at, defending ? .32f : .42f, .76f);
    }
    internal void Begin(string slot, int hash, float length)
    {
        attack = slot;
        stateHash = hash;
        clipLength = length;
        released = false;
        Sound(chargeSound, .52f);
        if (mechanical)
            fireTime = slot == "A" ? 2.12f : slot == "B" ? 2.5333f : 1.1f;
        else
            fireTime = slot == "A" ? .41667f : slot == "B" ? .08333f : 1f;
    }
    internal void Finish()
    {
        attack = null;
        windup.enabled = false;
        RestorePose();
    }
    internal void Fired(string slot, DamageSource projectile)
    {
        Sound(slot == "B" && mechanical ? heavySound
              : slot == "C"             ? shotSound
                                        : strikeSound,
              slot == "C" && mechanical ? .32f : .86f);
        released = true;
        windup.enabled = false;
        if (!mechanical && slot != "C")
            Paint(slot == "A" ? swingA : swingB, Local(0, .35f), slot == "A" ? .49f : .35f, 1f);
        if (mechanical && slot == "B")
            Paint(heavy, Local(5.25f, 0), 1.18f, 1f);
        if (mechanical && slot == "A")
        {
            Paint(hit, Local(4.15f, 1.45f), .35f, 1.15f);
            if (owner.currentHp <= owner.maxHp * .4f)
                Paint(secondary, Local(4.15f, 1.45f), .65f, 1f);
        }
        if (projectile)
        {
            if (!projectile.TryGetComponent(out BossPaintProjectile paint))
                paint = projectile.gameObject.AddComponent<BossPaintProjectile>();
            paint.Bind(this, slot == "C" ? flight : null, slot, mechanical, owner.isFacingLeft);
        }
    }
    internal void Contact(string slot, Vector3 at, bool left, GameObject victim)
    {
        bool crystal = !mechanical && slot == "C";
        bool slam = mechanical && slot == "B";
        // The seven forward slabs in the painted cel travel 302 pixels in 0.32 seconds.
        float delay = slam ? Mathf.Clamp01(Mathf.Abs(at.x - Local(5.25f, 0).x) * 56f / 302f) * .32f : 0f;
        if (crystal)
            Sound(breakSound, .88f);
        Paint(crystal ? heavy : hit, at, crystal ? .92f : .34f, slam ? 1.3f : .88f, left, delay);
        if (crystal)
            Paint(secondary, new Vector3(at.x, transform.position.y, at.z), 2.25f, 1f, left);
        BossPaintRecoil.Strike(victim, left, slam ? 1.12f : slot == "B" ? .82f : slot == "C" ? .48f : .38f,
                               body.sortingOrder, delay, slam ? .60f : .44f, slam ? 1f : .20f);
    }
    Vector3 Local(float x, float y) => transform.TransformPoint(new Vector3(x, y));
    void Paint(Sprite[] frames, Vector3 at, float duration, float size, bool? left = null, float delay = 0f)
    {
        if (!isActiveAndEnabled || frames == null || frames.Length == 0)
            return;
        Pulse p = null;
        foreach (var item in pulses)
            if (!item.art.enabled)
            {
                p = item;
                break;
            }
        if (p == null)
        {
            p = new Pulse { art = Make("手绘冲击") };
            pulses.Add(p);
        }
        p.position = at;
        p.began = Time.time + delay;
        p.duration = duration;
        p.scale = size;
        p.left = left ?? owner.isFacingLeft;
        p.frames = frames;
        p.art.enabled = true;
        Draw(p, -delay / duration);
    }
    void Draw(Pulse p, float t)
    {
        if (t < 0)
        {
            p.art.sprite = null;
            return;
        }
        p.art.sprite = p.frames[Mathf.Min(p.frames.Length - 1, (int)(t * p.frames.Length))];
        p.art.sortingOrder = body.sortingOrder + 6;
        p.art.transform.position = p.position;
        p.art.transform.rotation = Quaternion.identity;
        p.art.transform.localScale = new Vector3((owner.isFacingLeft != p.left ? -1 : 1) * p.scale, p.scale, 1);
        p.art.color = new Color(1, 1, 1, Mathf.Clamp01((1 - t) * 5));
    }
    void LateUpdate()
    {
        if (Time.time >= deathStart && owner.isDead)
            DeathFrame((Time.time - deathStart) / DeathTime);
        foreach (var p in pulses)
        {
            if (!p.art.enabled)
                continue;
            float t = (Time.time - p.began) / p.duration;
            if (t >= 1)
                p.art.enabled = false;
            else
                Draw(p, t);
        }
        windup.enabled = false;
        if (attack == null || owner.isDead || !animator.isInitialized)
        {
            RestorePose();
            return;
        }
        var state = animator.GetCurrentAnimatorStateInfo(0);
        if (state.shortNameHash != stateHash)
        {
            RestorePose();
            return;
        }
        float remaining = fireTime - state.normalizedTime * clipLength;
        UpdatePose(remaining);
        if (released)
            return;
        float window = mechanical ? .75f : .4f;
        if (remaining < 0 || remaining > window)
            return;
        float strength = 1 - remaining / window;
        windup.sprite = attack == "C" ? mouth : charge;
        if (!windup.sprite)
            return;
        windup.enabled = true;
        windup.sortingOrder = body.sortingOrder + 3;
        Vector2 point = mechanical ? (attack == "B"   ? new Vector2(5.5f, 6.5f)
                                      : attack == "A" ? new Vector2(-3.1f, 4.7f)
                                                      : new Vector2(3.8f, 4.2f))
                                   : (attack == "C" ? new Vector2(1.2f, 1.7f) : new Vector2(1.7f, .9f));
        windup.transform.localPosition = point;
        windup.transform.localScale = Vector3.one * ((.25f + .9f * strength) / windup.sprite.bounds.size.y);
        windup.color = new Color(1, 1, 1, strength);
    }
    void RestorePose()
    {
        if (!posed || !posed.enabled)
            return;
        posed.enabled = false;
        body.forceRenderingOff = false;
    }
    void UpdatePose(float remaining)
    {
        float anticipation = Mathf.Sin(Mathf.PI * Mathf.Clamp01(remaining / (mechanical ? .76f : .40f)));
        float thrust = Mathf.Sin(Mathf.PI * Mathf.Clamp01((.10f - remaining) / .38f));
        float settle = Mathf.Sin(Mathf.PI * Mathf.Clamp01(-remaining / .45f));
        if ((anticipation + thrust + settle) < .002f || !body.enabled)
        {
            RestorePose();
            return;
        }
        if (!posed.enabled && body.forceRenderingOff)
            return;
        posed.enabled = true;
        body.forceRenderingOff = true;
        posed.sprite = body.sprite;
        posed.sharedMaterial = body.sharedMaterial;
        posed.color = body.color;
        posed.flipX = body.flipX;
        posed.flipY = body.flipY;
        posed.sortingOrder = body.sortingOrder;
        body.GetPropertyBlock(tint);
        posed.SetPropertyBlock(tint);
        float reach = attack == "C" ? -.29f : attack == "B" && mechanical ? .12f : .75f;
        posed.transform.localPosition =
            new Vector3(-.22f * anticipation + reach * thrust,
                        -.08f * anticipation - (mechanical && attack == "B" ? .19f : .05f) * settle, 0);
        posed.transform.localRotation = Quaternion.Euler(0, 0, 2 * anticipation - 3 * thrust);
    }
    internal float DeathTime => mechanical ? 2.28f : 2.38f;
    void Sound(AudioClip clip, float volume)
    {
        if (clip && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(clip, 96, transform, volume);
    }
    internal void BeginDeath()
    {
        deathStart = Time.time;
        Finish();
        Sound(breakSound, .8f);
    }
    internal void DeathFrame(float t)
    {
        if (death.Length > 0)
            body.sprite = death[Mathf.Min(death.Length - 1, (int)(Mathf.Clamp01(t) * death.Length))];
    }
}
