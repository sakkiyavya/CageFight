using UnityEngine;

/// <summary>独立于兵种回收的逐帧爆炸表现。</summary>
[RequireComponent(typeof(SpriteRenderer))]
public sealed class EggBombBurst : MonoBehaviour
{
    [SerializeField] Sprite[] frames;
    [SerializeField] AudioSource blastAudio;
    [SerializeField, Min(1)] float framesPerSecond = 14f;
    SpriteRenderer art;
    float elapsed;
    bool playing;

    void Awake() => art = GetComponent<SpriteRenderer>();

    void OnDisable() => playing = false;

    internal void Play(Vector3 origin)
    {
        transform.position = origin;
        elapsed = 0f;
        art.sprite = frames[0];
        playing = true;
        if (blastAudio && AudioManager.Instance)
            AudioManager.Instance.PlayEffectAt(blastAudio, 28, transform);
    }

    void Update()
    {
        if (!playing) return;
        elapsed += Time.deltaTime;
        int index = (int)(elapsed * framesPerSecond);
        if (index >= frames.Length) GameObjectPool.Instance.Release(gameObject);
        else art.sprite = frames[index];
    }
}
