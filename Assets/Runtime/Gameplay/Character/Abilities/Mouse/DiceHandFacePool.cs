using UnityEngine;

/// <summary>Bounded, scene-local pool for dice hit reveals; no combat state or randomness.</summary>
public sealed class DiceHandFacePool : MonoBehaviour
{
    private const int Capacity = 32;
    private const int InitialCapacity = 8;
    private const float SpinTime = .22f;
    private const float Lifetime = .80f;
    private const float FaceSize = .52f * 1.35f;

    private static DiceHandFacePool _instance;
    private static Sprite[] _faces;
    private static readonly Color White = Color.white;
    private readonly Entry[] _entries = new Entry[Capacity];
    private int _count;
    private AudioClip _coinRattle;

    private sealed class Entry
    {
        public SpriteRenderer renderer;
        public Vector3 origin;
        public float scale;
        public float age;
    }

    private static void LoadFaces()
    {
        if (_faces != null) return;
        _faces = new Sprite[6];
        for (int i = 0; i < _faces.Length; i++)
            _faces[i] = Resources.Load<Sprite>("DiceHand/Faces/Face" + (i + 1));
    }

    internal static void Warm()
    {
        if (_instance) return;
        LoadFaces();
        _instance = new GameObject("Dice hit face pool").AddComponent<DiceHandFacePool>();
        _instance._coinRattle = Resources.Load<AudioClip>("DiceHand/CoinRattle");
        DiceHandAbility.WarmAudioData(_instance._coinRattle);
        for (int i = 0; i < InitialCapacity; i++)
            _instance.AddEntry();
        _instance.enabled = false;
    }

    internal static void Show(Vector3 point, int roll, int sortingLayer, int sortingOrder)
    {
        if (roll < 1 || roll > 6) return;
        // The loading phase or the shooter has already prepared this scene's pool.
        if (!_instance) return;
        Sprite face = _faces[roll - 1];
        if (!face) return;

        Transform origin = _instance.Reveal(point, face, sortingLayer, sortingOrder);
        var audio = AudioManager.Instance;
        if (audio && _instance._coinRattle)
            audio.PlayEffectClip(_instance._coinRattle, 95, origin, .29f, followPan: true);
    }

    private Entry AddEntry()
    {
        var child = new GameObject("Dice hit face");
        child.transform.SetParent(transform, false);
        var renderer = child.AddComponent<SpriteRenderer>();
        renderer.enabled = false;
        return _entries[_count++] = new Entry { renderer = renderer, age = Lifetime };
    }

    private Transform Reveal(Vector3 point, Sprite face, int sortingLayer, int sortingOrder)
    {
        Entry entry = null;
        Entry oldest = null;
        for (int i = 0; i < _count; i++)
        {
            Entry candidate = _entries[i];
            if (candidate.age >= Lifetime)
            {
                entry = candidate;
                break;
            }
            if (oldest == null || candidate.age > oldest.age)
                oldest = candidate;
        }

        entry = entry ?? (_count < Capacity ? AddEntry() : oldest);
        entry.origin = point + Vector3.up * .36f;
        entry.age = 0f;
        Vector3 size = face.bounds.size;
        entry.scale = FaceSize / Mathf.Max(.001f, Mathf.Max(size.x, size.y));
        entry.renderer.sprite = face;
        entry.renderer.sortingLayerID = sortingLayer;
        entry.renderer.sortingOrder = sortingOrder;
        entry.renderer.enabled = true;
        Animate(entry);
        enabled = true;
        return entry.renderer.transform;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        bool active = false;
        for (int i = 0; i < _count; i++)
        {
            Entry entry = _entries[i];
            if (entry.age >= Lifetime) continue;
            entry.age += dt;
            if (entry.age >= Lifetime)
            {
                entry.renderer.enabled = false;
                continue;
            }
            Animate(entry);
            active = true;
        }

        if (!active) enabled = false;
    }

    private static void Animate(Entry entry)
    {
        float t = Mathf.Clamp01(entry.age / SpinTime);
        float eased = 1f - (1f - t) * (1f - t);
        float angle = 2f * Mathf.PI * eased;
        // Use a positive width to keep the spots readable, including on the back half of the flip.
        float width = Mathf.Max(.10f, Mathf.Abs(Mathf.Cos(angle)));
        float pop = Mathf.Lerp(.68f, 1f, t) + .16f * Mathf.Sin(t * Mathf.PI);
        float rise = .27f * Mathf.Clamp01(entry.age / Lifetime);
        var sprite = entry.renderer;
        var tr = sprite.transform;
        tr.SetPositionAndRotation(entry.origin + Vector3.up * rise,
            Quaternion.Euler(0f, 0f, -360f * (1f - eased)));
        tr.localScale = new Vector3(width * pop, pop, 1f) * entry.scale;
        Color color = White;
        color.a = 1f - Mathf.InverseLerp(Lifetime - .15f, Lifetime, entry.age);
        sprite.color = color;
    }
}
