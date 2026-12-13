using UnityEngine;

/// <summary>Presentation only. Never changes aim, collision, damage or attack cadence.</summary>
public sealed class CompanionFeedback : MonoBehaviour
{
    public enum Style { Rivet, Broom, Magnet }
    public Style style;
    public Transform body, movingPart, hanging, dock, muzzle;
    public ParticleSystem accents;
    public LineRenderer magneticArc;
    public AudioClip shotSound, dockSound;
    [System.Serializable]
    public class WrenchSounds
    {
        public AudioClip[] charge, release, outbound, turn, inbound, catchSounds;
    }
    public WrenchSounds wrenchSounds = new WrenchSounds();
    [System.Serializable]
    public class RivetSounds
    {
        public AudioClip[] feed, lead, repeat, last, impact;
    }
    public RivetSounds rivetSounds = new RivetSounds();
    [System.Serializable]
    public class BroomSounds
    {
        public AudioClip[] draw, sweep, blade, contact;
    }
    public BroomSounds broomSounds = new BroomSounds();
    int broomTake, broomContactTake;
    int rivetBurstTake, rivetImpactTake;
    int wrenchTake;
    [Range(0, 1)] public float volume = .28f;
    [Range(0, 2)] public float motion = 1;
    WeaponStrokePlayer strokes;
    Vector3 bodyRest, partRest, dockRest;
    Quaternion dockRotation;
    float shotAt = -100, dockAt = -100, lean;
    public int EmissionCount { get; private set; }
    public int AcceptedSounds { get; private set; }
    public float ShotAge => GlobalRuleManager.WeaponTime - shotAt;

    void Awake()
    {
        strokes = new WeaponStrokePlayer(body.parent, GetComponentInParent<SpriteRenderer>());
        bodyRest = body.localPosition;
        partRest = movingPart.localPosition;
        if (dock) { dockRest = dock.localPosition; dockRotation = dock.localRotation; }
    }
    void OnEnable()
    {
        shotAt = dockAt = -100; lean = 0; wrenchTake = -1;
        rivetBurstTake = rivetImpactTake = 0;
        broomTake = -1;
        broomContactTake = 0;
        EmissionCount = AcceptedSounds = 0;
    }
    public void ClearStrokes() => strokes?.Clear();
    void OnDisable()
    {
        strokes?.Clear();
        if (accents) accents.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (magneticArc) magneticArc.enabled = false;
        if (body) { body.localPosition = bodyRest; body.localRotation = Quaternion.identity; }
        if (dock) { dock.localPosition = dockRest; dock.localRotation = dockRotation; }
    }
    public void Pose(float charge, Vector3 followVelocity)
    {
        if (GlobalRuleManager.WeaponDeltaTime <= 0) return;
        strokes.Draw(GlobalRuleManager.WeaponTime);
        float age = ShotAge;
        float kick = age < .4f ? Mathf.Exp(-age * 14) : 0;
        float settle = age < .55f ? Mathf.Sin(age * 24) * Mathf.Exp(-age * 9) : 0;
        float catchAge = GlobalRuleManager.WeaponTime - dockAt;
        float catchKick = catchAge < .45f ? Mathf.Sin(catchAge * 22) * Mathf.Exp(-catchAge * 10) : 0;
        lean = Mathf.Lerp(lean, Mathf.Clamp(-followVelocity.x * 2, -7, 7), 1 - Mathf.Exp(-GlobalRuleManager.WeaponDeltaTime * 8));
        float idle = Mathf.Sin(GlobalRuleManager.WeaponTime * 2.1f) * 1.4f;
        movingPart.localScale = Vector3.one;
        if (style == Style.Rivet)
        {
            body.localRotation = Quaternion.Euler(0, 0, (idle + lean + kick * 9) * motion);
            movingPart.localPosition = partRest + Vector3.right * ((.065f * charge - .14f * kick) * motion);
        }
        else if (style == Style.Broom)
        {
            body.localRotation = Quaternion.Euler(0, 0, (idle + lean - charge * 17 + settle * 29) * motion);
            body.localPosition = bodyRest + new Vector3(-charge * .055f + kick * .06f, -charge * .025f) * motion;
            if (hanging) hanging.localRotation = Quaternion.Euler(0, 0,
                (Mathf.Sin(GlobalRuleManager.WeaponTime * 2.6f - .6f) * 4 - lean * 1.5f + settle * 26) * motion);
        }
        else
        {
            body.localRotation = Quaternion.Euler(0, 0, (idle + lean + kick * 9 - catchKick * 14) * motion);
            body.localPosition = bodyRest + Vector3.left * ((kick * .065f + catchKick * .045f) * motion);
            if (dock)
            {
                dock.localPosition = dockRest + new Vector3(Mathf.Sin(GlobalRuleManager.WeaponTime * 65) * .009f * charge, 0);
                dock.localRotation = dockRotation * Quaternion.Euler(0, 0, Mathf.Sin(GlobalRuleManager.WeaponTime * 48) * charge * 2);
            }
            if (magneticArc)
            {
                float strength = Mathf.Max(charge * .55f, catchAge < .16f ? (1 - catchAge / .16f) * .8f : 0);
                magneticArc.enabled = strength > .02f;
                var reference = GetComponentInParent<SpriteRenderer>();
                if (reference)
                {
                    magneticArc.sortingLayerID = reference.sortingLayerID;
                    magneticArc.sortingOrder = reference.sortingOrder + 14;
                }
                magneticArc.startColor = magneticArc.endColor = new Color(.42f, .86f, .95f, strength);
                for (int i = 0; i < 7; i++)
                    magneticArc.SetPosition(i, new Vector3(i == 0 || i == 6 ? 0 : Mathf.Sin(i * 8 + GlobalRuleManager.WeaponTime * 28) * .035f, -.24f + i * .08f, 0));
            }
        }
    }
    public void Fired() => Fired(true, true);
    internal void Fired(bool firstInBurst, bool lastInBurst)
    {
        shotAt = GlobalRuleManager.WeaponTime;
        if (style == Style.Magnet)
            strokes.Play(WeaponStroke.Magnet, muzzle.position, muzzle.right, .84f, .23f, StrokeMotion.Sweep, .34f);
        else if (style == Style.Broom)
            strokes.Play(WeaponStroke.Gale, muzzle.position, muzzle.right, .96f, .25f, StrokeMotion.Sweep, .42f, -18f);
        else if (style == Style.Rivet)
            strokes.Play(WeaponStroke.RivetSpark, muzzle.position + muzzle.right * .18f, muzzle.right,
                lastInBurst ? .85f : .66f, .15f, StrokeMotion.Sweep, .19f, firstInBurst ? 8f : -8f);
        Emit(muzzle.position, muzzle.right, style == Style.Broom ? 8 : 5, .9f);
        if (style == Style.Magnet && wrenchSounds.release?.Length > 0) PlayWrench(wrenchSounds.release, transform);
        else if (style == Style.Broom && broomSounds.sweep?.Length > 0)
            PlayTake(broomSounds.sweep, broomTake, muzzle);
        else if (style == Style.Rivet && rivetSounds.lead?.Length > 0)
        {
            var takes = lastInBurst ? rivetSounds.last : firstInBurst ? rivetSounds.lead : rivetSounds.repeat;
            PlayTake(takes, rivetBurstTake, muzzle);
            if (lastInBurst) rivetBurstTake = (rivetBurstTake + 1) % rivetSounds.lead.Length;
        }
        else Play(shotSound, volume);
    }
    internal void FeedRivet() => PlayTake(rivetSounds.feed, rivetBurstTake, muzzle);
    internal void DrawBroom()
    {
        broomTake = (broomTake + 1) % Mathf.Max(1, broomSounds.draw?.Length ?? 0);
        PlayTake(broomSounds.draw, broomTake, muzzle);
    }
    internal void LaunchWindBlade(Transform blade) => PlayTake(broomSounds.blade, broomTake, blade);
    internal void BroomContact(Transform target, bool closeFollowup)
    {
        if (broomSounds.contact == null || broomSounds.contact.Length == 0) return;
        PlayTake(broomSounds.contact, broomContactTake, target, gain: closeFollowup ? .71f : 1f);
        broomContactTake = (broomContactTake + 1) % broomSounds.contact.Length;
    }
    internal void RivetImpact(Transform target)
    {
        if (rivetSounds.impact == null || rivetSounds.impact.Length == 0) return;
        PlayTake(rivetSounds.impact, rivetImpactTake, target);
        rivetImpactTake = (rivetImpactTake + 1) % rivetSounds.impact.Length;
    }
    public void Docked()
    {
        if (!isActiveAndEnabled || !muzzle || !muzzle.gameObject.activeInHierarchy) return;
        dockAt = GlobalRuleManager.WeaponTime;
        strokes.Play(WeaponStroke.Magnet, muzzle.position, muzzle.right, .93f, .24f, StrokeMotion.Contract, -.16f);
        strokes.Play(WeaponStroke.MagneticTurn, muzzle.position, muzzle.right, 1.24f, .25f,
            StrokeMotion.Contract, -.18f, 96f, opacity: .88f);
        Emit(muzzle.position, -muzzle.right, 7, 1f);
        if (wrenchSounds.catchSounds?.Length > 0) PlayWrench(wrenchSounds.catchSounds, muzzle);
        else Play(dockSound, volume * .7f);
    }
    internal void WrenchTurn(Vector3 pivot, Vector2 heading) =>
        strokes.Play(WeaponStroke.MagneticTurn, pivot, heading, 1.44f, .28f, travel: -.33f, turn: -125f);

    internal void BeginWrenchCharge()
    {
        wrenchTake = (wrenchTake + 1) % Mathf.Max(1, wrenchSounds.charge?.Length ?? 0);
        PlayWrench(wrenchSounds.charge, muzzle);
    }
    internal void PlayWrench(AudioClip[] takes, Transform origin, float duration = 0f)
        => PlayTake(takes, wrenchTake, origin, duration);

    void PlayTake(AudioClip[] takes, int take, Transform origin, float duration = 0f, float gain = 1f)
    {
        if (takes == null || takes.Length == 0 || !AudioManager.Instance) return;
        var clip = takes[Mathf.Max(0, take) % takes.Length];
        if (!clip) return;
        float pitch = duration > 0f ? Mathf.Clamp(clip.length / duration, .1f, 3f) : 1f;
        if (AudioManager.Instance.PlayEffectClip(clip, 100, origin, volume * gain, pitch)) AcceptedSounds++;
    }
    void Play(AudioClip clip, float gain)
    {
        if (clip && AudioManager.Instance && AudioManager.Instance.PlayEffectClip(clip, 100, transform, gain,
            1 + Mathf.Sin(GlobalRuleManager.WeaponTime * 19) * .035f)) AcceptedSounds++;
    }
    public void Impact(Vector3 position, Vector2 direction)
    {
        if (!isActiveAndEnabled) return;
        // A bright contact core marks the hit before the directional particles spread.
        Emit(position, Vector2.zero, 1, 2.2f);
        switch (style)
        {
            case Style.Rivet:
                strokes.Play(WeaponStroke.Brass, position, -direction, .94f, .21f, travel: .08f);
                Emit(position, -direction, 9, 1.45f);
                break;
            case Style.Broom:
                strokes.Play(WeaponStroke.Gale, position, direction, .97f, .22f, StrokeMotion.Sweep, .22f, 20f);
                strokes.Play(WeaponStroke.Breeze, position, direction, 1.58f, .31f, travel: .45f, turn: 53f,
                    delay: .04f, opacity: .8f);
                Emit(position, direction, 10, 1.55f);
                Emit(position, Vector2.Perpendicular(direction), 4, 1.2f);
                break;
            case Style.Magnet:
                strokes.Play(WeaponStroke.Magnet, position, direction, .95f, .22f, StrokeMotion.Contract, .18f, -24f);
                Emit(position, Vector2.Perpendicular(direction), 5, 1.3f);
                Emit(position, -Vector2.Perpendicular(direction), 5, 1.3f);
                break;
        }
    }
    void Emit(Vector3 point, Vector2 direction, int count, float strength)
    {
        if (!accents) return;
        var source = GetComponentInParent<SpriteRenderer>();
        var renderer = accents.GetComponent<ParticleSystemRenderer>();
        renderer.sortingLayerID = source.sortingLayerID; renderer.sortingOrder = source.sortingOrder + 15;
        for (int i = 0; i < count; i++)
        {
            float angle = (i - (count - 1) * .5f) * (style == Style.Broom ? 13 : 27);
            Vector3 velocity = Quaternion.Euler(0, 0, angle) * (Vector3)direction.normalized;
            var emit = new ParticleSystem.EmitParams { position = point, velocity = velocity * (1.1f + i * .22f) * strength,
                startLifetime = .15f + i * .025f, startSize = (style == Style.Broom ? .1f : .065f) * strength,
                startColor = direction == Vector2.zero ? Color.white : accents.main.startColor.color,
                rotation = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg };
            accents.Emit(emit, 1);
        }
        EmissionCount++;
    }
}
