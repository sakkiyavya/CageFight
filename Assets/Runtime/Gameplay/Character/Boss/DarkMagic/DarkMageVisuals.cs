using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using static UnityEngine.Mathf;

[DisallowMultipleComponent, DefaultExecutionOrder(1000)]
public sealed partial class DarkMageVisuals : MonoBehaviour
{
    [SerializeField]
    private Shader poseShader, arrivalShader, pigmentShader, soulShader, scriptureShader, screenShader;
    [SerializeField]
    private Texture2D paint, flow, sigil;
    [SerializeField]
    private TextAsset motion;
    [SerializeField]
    private Sprite sample, beastIdle;
    [Serializable]
    private sealed class Track
    {
        public string state;
        public float duration;
        public bool loop;
        public float[] times;
        public int[] frames;
    }

    [Serializable]
    private sealed class MotionTable
    {
        public Track[] tracks;
        public int[] pairs;
    }

    private readonly Dictionary<int, Track> tracks = new Dictionary<int, Track>();
    private readonly Dictionary<int, int> flowMap = new Dictionary<int, int>();
    private readonly List<DarkMageBoltTrail> bolts = new List<DarkMageBoltTrail>();
    private readonly List<(Vector2 point, float time, int seed, bool heavy, bool beam)> hits = new List<(Vector2, float, int, bool, bool)>();
    internal static readonly List<DarkMageVisuals> Active = new List<DarkMageVisuals>();
    private static readonly int Summon = Animator.StringToHash("Summon");
    private static readonly int StaffBlast = Animator.StringToHash("StaffBlast");
    private GameObject world, sphere, door, scripture;
    private Material body, glass, pigment, sphereInk, doorInk, scriptureInk, spiritInk, beastMat, previousBeastMaterial;
    private Mesh quad, poseMesh;
    private MeshRenderer bodyRenderer;
    private SpriteRenderer original, spirit, beastArt;
    private SpriteRenderer[] wardBars;
    private DarkMageInk ground, air;
    private Animator anim;
    private GameObjectProperty owner;
    private Vector2 size, pivot, center, gate, hand, beamRoot, beamAim;
    private float ritual, birth, clock, flash, ritualDuration;
    private int shot;
    private readonly List<(Vector2 root, Vector2 aim, float started, float length)> blackFlashes =
        new List<(Vector2, Vector2, float, float)>(9);
    private bool ward, stopped;
    private Transform muzzle;
    private DarkBarrierBeast companionPrefab;
    private void Awake()
    {
        encounter = GetComponent<DarkMageEncounter>();
        anim = GetComponent<Animator>();
        owner = GetComponent<GameObjectProperty>();
        original = GetComponent<SpriteRenderer>();
        var table = JsonUtility.FromJson<MotionTable>(motion.text);
        foreach (var track in table.tracks)
            tracks.Add(Animator.StringToHash(track.state), track);
        for (int i = 0; i < table.pairs.Length; i++)
            flowMap.Add(table.pairs[i], i);
        world = new GameObject("Dark mage world effects");
        if (world.scene != gameObject.scene)
            SceneManager.MoveGameObjectToScene(world, gameObject.scene);
        world.layer = gameObject.layer;
        quad = Quad(Vector2.one, Vector2.one * .5f);
        size = sample.rect.size / sample.pixelsPerUnit;
        pivot = sample.pivot / sample.pixelsPerUnit;
        poseMesh = Quad(size, pivot);
        body = new Material(poseShader)
        {
            mainTexture = paint
        };
        body.SetTexture("_Flow", flow);
        body.SetFloat("_Rows", CeilToInt(table.pairs.Length / 8f));
        bodyRenderer = Surface("Mage pose", transform, body, poseMesh, original.sortingOrder);
        pigment = new Material(pigmentShader);
        ground = new DarkMageInk("Sigil strokes", -2800, original.sortingLayerID, world.transform, pigment);
        air = new DarkMageInk("Spell strokes", 2800, original.sortingLayerID, world.transform, pigment);
        sphereInk = new Material(soulShader);
        doorInk = new Material(soulShader);
        scriptureInk = new Material(scriptureShader)
        {
            mainTexture = sigil
        };
        sphere = Surface("Energy between palms", world.transform, sphereInk, quad, 2799).gameObject;
        door = Surface("Summoning rift", world.transform, doorInk, quad, -100).gameObject;
        scripture = Surface("Growing sigil", world.transform, scriptureInk, quad, -2799).gameObject;
        spirit = new GameObject("Beast silhouette").AddComponent<SpriteRenderer>();
        spirit.transform.SetParent(world.transform, false);
        spirit.gameObject.layer = gameObject.layer;
        spirit.sprite = beastIdle;
        spirit.sortingLayerID = original.sortingLayerID;
        spirit.sortingOrder = -25;
        spiritInk = new Material(arrivalShader);
        spirit.sharedMaterial = spiritInk;
        beastMat = new Material(arrivalShader);
        glass = new Material(screenShader);
    }

    private static Mesh Quad(Vector2 dimensions, Vector2 origin)
    {
        var mesh = new Mesh
        {
            name = "Dark mage paint surface"
        };
        mesh.vertices = new[]
        {
            (Vector3)(-origin),
            (Vector3)(Vector2.right * dimensions.x - origin),
            (Vector3)(dimensions - origin),
            (Vector3)(Vector2.up * dimensions.y - origin)
        };
        mesh.uv = new[]
        {
            Vector2.zero,
            Vector2.right,
            Vector2.one,
            Vector2.up
        };
        mesh.triangles = new[]
        {
            0,
            2,
            1,
            0,
            3,
            2
        };
        mesh.RecalculateBounds();
        return mesh;
    }

    private MeshRenderer Surface(string label, Transform parent, Material material, Mesh mesh, int order)
    {
        var obj = new GameObject(label);
        obj.layer = gameObject.layer;
        obj.transform.SetParent(parent, false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingLayerID = original.sortingLayerID;
        renderer.sortingOrder = order;
        return renderer;
    }

    private void OnEnable()
    {
        stopped = false;
        shot = 0;
        blackFlashes.Clear();
        ritual = birth = clock = flash = float.NegativeInfinity;
        ward = false;
        world.SetActive(true);
        sphere.SetActive(false);
        door.SetActive(false);
        scripture.SetActive(false);
        spirit.enabled = bodyRenderer.enabled = false;
        ground.Begin();
        air.Begin();
        ground.End();
        air.End();
        Active.Add(this);
    }

    private void OnDisable()
    {
        StopEffects();
        Active.Remove(this);
    }

    internal void StopEffects()
    {
        ClosePassage();
        stopped = true;
        blackFlashes.Clear();
        ReleaseBeast();
        for (int i = bolts.Count - 1; i >= 0; i--)
            if (bolts[i])
                bolts[i].Detach();
        bolts.Clear();
        hits.Clear();
        if (world)
            world.SetActive(false);
        if (bodyRenderer)
            bodyRenderer.enabled = false;
        if (original)
            original.forceRenderingOff = false;
    }

    private void OnDestroy()
    {
        if (world)
            Destroy(world);
        if (exitInk) Destroy(exitInk);
        ground?.Dispose();
        air?.Dispose();
        foreach (var asset in new UnityEngine.Object[]
        {
            quad,
            poseMesh,
            body,
            pigment,
            glass,
            sphereInk,
            doorInk,
            scriptureInk,
            spiritInk,
            beastMat
        }

        )
            if (asset)
                Destroy(asset);
    }

    internal void StartRitual(float duration, DarkBarrierBeast prefab)
    {
        ReleaseBeast();
        ritualDuration = duration;
        ritual = Time.time;
        companionPrefab = prefab;
        spirit.transform.localScale = prefab.transform.localScale;
        ward = false;
    }

    internal void Summoned(DarkBarrierBeast beast)
    {
        ward = true;
        birth = Time.time;
        beastArt = beast.GetComponent<SpriteRenderer>();
        previousBeastMaterial = beastArt.sharedMaterial;
        beastArt.sharedMaterial = beastMat;
        wardBars = beast.WardBars;
    }

    internal void WardEnded()
    {
        ReleaseBeast();
        ritual = birth = float.NegativeInfinity;
        ward = false;
    }

    private void ReleaseBeast()
    {
        if (beastArt && beastArt.sharedMaterial == beastMat)
        {
            beastArt.sharedMaterial = previousBeastMaterial;
            if (wardBars != null)
                foreach (var bar in wardBars)
                    if (bar)
                        bar.forceRenderingOff = false;
        }

        beastArt = null;
        wardBars = null;
    }

    internal void Clock(Vector2 origin)
    {
        center = origin;
        clock = Time.time;
    }

    internal void Flash(Vector2 origin, Vector2 aim, float length)
    {
        beamRoot = origin;
        beamAim = aim;
        flash = Time.time;
        blackFlashes.Add((origin, aim, flash, length));
    }

    internal void RegisterBolt(DarkMageBoltTrail bolt)
    {
        bolt.Ordinal = ++shot;
        bolts.Add(bolt);
    }

    internal void ForgetBolt(DarkMageBoltTrail bolt) => bolts.Remove(bolt);
    internal void Impact(Vector2 point, bool heavy, bool beam)
    {
        if (!stopped)
            hits.Add((point, Time.time, shot + hits.Count * 11, heavy, beam));
    }

    internal void SetMuzzle(Transform socket) => muzzle = socket;
    private void Pose(AnimatorStateInfo state, float time)
    {
        if (!tracks.TryGetValue(state.shortNameHash, out var track) || !original.enabled)
        {
            bodyRenderer.enabled = original.forceRenderingOff = false;
            return;
        }

        int a, b;
        float blend, rolling = 0f;
        if (state.shortNameHash == Summon)
        {
            float key = time < 9.50f ? Clamp(time / .19f, 0, 5) : Clamp((10.16f - time) / .132f, 0, 5);
            int first = FloorToInt(key);
            a = 51 + first;
            b = Min(a + 1, 56);
            blend = key - first;
            rolling = SmoothStep(0, 1, Clamp01((time - .70f) / .36f)) * (1 - SmoothStep(0, 1, Clamp01((time - 9.4f) / .37f)));
        }
        else
        {
            float at = track.duration * (track.loop ? Repeat(state.normalizedTime, 1f) : Clamp01(state.normalizedTime));
            if (state.shortNameHash == StaffBlast && encounter.IsImbalanceActive)
                at = Min(track.duration, .75f + .063f * Clamp01((Time.time - flash) / .12f));
            int k = 0;
            while (k + 1 < track.frames.Length && track.times[k + 1] <= at)
                k++;
            int next = Min(k + 1, track.frames.Length - 1);
            a = track.frames[k];
            b = track.frames[next];
            blend = InverseLerp(track.times[k], track.times[next], at);
        }

        int map = flowMap.TryGetValue(a * 100 + b, out var index) ? index : -1;
        body.SetVector("_Keys", new Vector4(a, b, blend, map));
        body.SetVector("_Act", new Vector4(rolling, time, Clamp01(time / 10), SmoothStep(0, 1, Clamp01((time - 8.4f) / 1.5f))));
        body.SetColor("_BodyTint", original.color);
        bodyRenderer.transform.localScale = new Vector3(original.flipX ? -1 : 1, original.flipY ? -1 : 1, 1);
        bodyRenderer.sortingOrder = original.sortingOrder;
        bodyRenderer.enabled = original.forceRenderingOff = true;
    }

    private void LateUpdate()
    {
        if (stopped || !anim.isInitialized)
            return;
        float now = Time.time;
        float time = float.IsNegativeInfinity(ritual) ? 0 : (now - ritual) * 10f / ritualDuration;
        var state = anim.GetCurrentAnimatorStateInfo(0);
        Pose(state, time);
        Vector2 foot = transform.position;
        hand = bodyRenderer.transform.TransformPoint(new Vector2(.487f * size.x - pivot.x, (.313f + .010f * Sin(time * 2) + .010f * Clamp01(time / 10)) * size.y - pivot.y));
        if (!ward && companionPrefab)
            gate = companionPrefab.EntryPoint(owner);
        float sinceBirth = ward ? now - birth : -1f;
        if (beastArt)
        {
            float walk = SmoothStep(0, 1, Clamp01(sinceBirth / .71f));
            var bounds = beastArt.bounds;
            beastMat.SetVector("_Shift", (gate - new Vector2(bounds.center.x, bounds.min.y)) * (1 - walk));
            beastMat.SetVector("_Rise", new Vector4(Lerp(.76f, 1, walk), bounds.min.y, bounds.size.y, 0));
            foreach (var bar in wardBars)
                if (bar)
                    bar.forceRenderingOff = sinceBirth < .68f;
            if (walk >= 1)
                ReleaseBeast();
        }

        DrawRitual(foot, time, sinceBirth);
        if (state.shortNameHash == StaffBlast && now - flash > .80f)
            DarkMageHexCombat.Telegraph(air, muzzle ? (Vector2)muzzle.position : foot + Vector2.up * 1.25f, owner.isFacingLeft ? Vector2.left : Vector2.right, state.normalizedTime * 1.5f);
        for (int j = blackFlashes.Count - 1; j >= 0; j--)
        {
            if (now - blackFlashes[j].started >= DarkMageHexCombat.StaffFlashLife)
                blackFlashes.RemoveAt(j);
        }
        // Draw oldest first so the full new flash sits over earlier fading rays.
        foreach (var ray in blackFlashes)
            DarkMageHexCombat.Staff(air, ray.root, ray.aim, now - ray.started, ray.length);
        DarkMageHexCombat.Clock(ground, center, now - clock);
        foreach (var bolt in bolts)
            DarkMageHexCombat.Bolt(air, bolt.transform.position, bolt.transform.right, now - bolt.Started, bolt.Ordinal);
        for (int j = hits.Count - 1; j >= 0; j--)
        {
            var hit = hits[j];
            if (now - hit.time > .92f)
                hits.RemoveAt(j);
            else
                DarkMageHexCombat.Hit(air, hit.point, now - hit.time, hit.seed, hit.heavy, hit.beam);
        }

        if (encounter.Retreat != null) DrawPassage(encounter.Retreat);
        ground.End();
        air.End();
    }

    private void DrawRitual(Vector2 foot, float time, float sinceBirth)
    {
        if (float.IsNegativeInfinity(ritual) || (ward && sinceBirth >= 1.34f))
        {
            ground.Begin();
            air.Begin();
            sphere.SetActive(false);
            scripture.SetActive(false);
            if (encounter.Retreat == null) door.SetActive(false);
            spirit.enabled = false;
            return;
        }

        float sealLife = ward ? 1 - SmoothStep(0, 1, Clamp01(sinceBirth / .69f)) : 1;
        float progress = Clamp01(time / 10);
        float discharge = SmoothStep(0, 1, Clamp01((time - 9.47f) / .65f));
        hand = Vector2.Lerp(hand, gate + Vector2.up * 1.34f, discharge) + Vector2.up * .61f * Sin(PI * discharge);
        sphere.SetActive(time > .30f && sealLife > .005f);
        sphere.transform.position = hand;
        float orbSize = .30f + 1.36f * SmoothStep(0, 1, Clamp01(time / 6.2f));
        sphere.transform.localScale = Vector3.one * orbSize * (.93f + .07f * Sin(time * 3)) * (1 - .72f * discharge);
        sphereInk.SetVector("_Story", new Vector4(time, progress, sealLife * Clamp01((time - .3f) / 1.2f), 0));
        var sealR = .75f + 2.59f * SmoothStep(0, 1, Clamp01(time / 7));
        scripture.SetActive(sealLife > .01f);
        scripture.transform.position = foot;
        scripture.transform.localScale = new Vector3(sealR * 2.25f, sealR * .83f, 1);
        scriptureInk.SetVector("_Story", new Vector4(time, Clamp01(time / 6.8f), sealLife * .82f, 0));
        float open = SmoothStep(0, 1, Clamp01((time - 7.7f) / 1.65f));
        float close = ward ? 1 - SmoothStep(0, 1, Clamp01((sinceBirth - .12f) / 1.1f)) : 1;
        SetPortalSurface(door, doorInk, gate, open, close, time);
        spirit.enabled = !ward && time > 8.54f;
        if (spirit.enabled)
        {
            spirit.flipX = owner.isFacingLeft;
            spirit.transform.position = gate;
            var bounds = spirit.bounds;
            spirit.transform.position += (Vector3)(gate - new Vector2(bounds.center.x, bounds.min.y));
            float showing = SmoothStep(0, 1, Clamp01((time - 8.54f) / 1.46f));
            bounds = spirit.bounds;
            spiritInk.SetVector("_Rise", new Vector4(.76f * showing, bounds.min.y, bounds.size.y, 0));
            spiritInk.SetColor("_Color", new Color(1, 1, 1, Clamp01(showing * 1.13f)));
        }

        ground.Begin();
        air.Begin();
        if (ritual >= 0 && (!ward || sinceBirth < 1.34f))
            DarkMageConjuring.Draw(ground, air, foot, hand, gate, time, sinceBirth);
        if (time > 7.25f && sealLife > .008f)
        {
            float link = SmoothStep(0, 1, Clamp01((time - 7.25f) / 1.21f));
            for (int i = 0; i < 4; i++)
            {
                float id = i;
                Func<float, Vector2> tether = u => Vector2.Lerp(hand, gate + Vector2.up * .9f, u * link) + new Vector2(.21f * Sin(u * 11 - time * 3 + id), .63f + .35f * Sin(u * 8 - time * 3 + id)) * Sin(PI * u * link);
                air.Ribbon(tether, .032f, DarkMageInk.tint(i == 0 ? DarkMageInk.gold : DarkMageInk.jade, link * sealLife * .79f), 28);
                float bead = Repeat(time * .74f + i * .27f, 1);
                air.Ribbon(u => tether(Clamp01(bead - .17f + u * .17f)), .037f, DarkMageInk.tint(DarkMageInk.light, link * sealLife * .88f), 10);
            }
        }
    }

    internal bool HasScreenEffect => !stopped && (encounter.Retreat != null || Time.time - clock < 4.15f || Time.time - flash < .43f || (!float.IsNegativeInfinity(ritual) && (!ward || Time.time - birth < 1.05f)));
    internal bool ClockActive => Time.time - clock < 4.15f;

    private static Vector4 Lens(Camera camera, Vector2 point, float radius, float strength)
    {
        Vector3 uv = camera.WorldToViewportPoint(point);
        return new Vector4(uv.x, uv.y, radius / (2 * camera.orthographicSize), strength);
    }

    internal Material ScreenMaterial(Camera camera)
    {
        float now = Time.time;
        float age = float.IsNegativeInfinity(ritual) ? 0 : (now - ritual) * 10f / ritualDuration;
        float charge = ward ? 0 : Clamp01(age / 2);
        float warp = ward ? 1 - Clamp01((now - birth) / 1.05f) : Clamp01((age - 7.8f) / 1.9f);
        var origin = Lens(camera, center, 0, 0);
        var portal = Lens(camera, gate + Vector2.up * 1.20f, 0, 0);
        var beam = Lens(camera, beamRoot, 0, 0);
        var projectedAim = (Vector2)camera.WorldToViewportPoint(beamRoot + beamAim) - (Vector2)camera.WorldToViewportPoint(beamRoot);
        projectedAim.x *= camera.aspect;
        glass.SetVector("_BeamDirection", projectedAim.normalized);
        glass.SetFloat("_Aspect", camera.aspect);
        glass.SetVector("_Clock", new Vector4(origin.x, origin.y, Min(now - clock, 5), 0));
        glass.SetVector("_Lens", Lens(camera, hand, .43f + .2f * charge, charge));
        glass.SetVector("_Gate", new Vector4(portal.x, portal.y, warp, 0));
        glass.SetVector("_Bolt", new Vector4(beam.x, beam.y, 1 - Clamp01((now - flash) / .42f), Min(now - flash, 1)));
        var retreat = encounter.Retreat;
        if (retreat != null)
        {
            float t = retreat.Age;
            Vector2 mouth = retreat.AtExit ? retreat.Exit : retreat.Entry;
            float weight = retreat.AtExit ? 1 - Ease((t - 1.72f) / .73f) : Ease(t / .43f);
            var aperture = Lens(camera, mouth + Vector2.up * 1.27f, 0, 0);
            glass.SetVector("_Gate", new Vector4(aperture.x, aperture.y, weight, 0));
        }
        return glass;
    }
}
