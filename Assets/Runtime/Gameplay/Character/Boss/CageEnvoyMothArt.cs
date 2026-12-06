using System;
using UnityEngine;

/// <summary>Trimmed world-space paintings. Frame centers are relative to a spell's gameplay anchor.</summary>
public sealed class CageEnvoyMothArt : ScriptableObject
{
    internal enum Clip { Guard, Deflect, Wave, FuryWave, Collapse, Cocoon, Rift, Apparition, FinalCut, Wick }

    [Serializable]
    internal struct Cel
    {
        public int page;
        public Vector4 uv;
        public Vector4 geometry;
    }

    [Serializable]
    internal sealed class Sequence
    {
        public string name;
        public float fps;
        public Cel[] frames;
    }

    [SerializeField] private Material[] pages;
    [SerializeField] private Material particleInk;
    internal Material ParticleInk => particleInk;
    [SerializeField] private Sequence[] sequences;
    [SerializeField] private AudioClip wickSound, deflectSound, waveSound, collapseSound, emergenceSound;

    internal Sequence Get(Clip clip) => sequences[(int)clip];
    internal Material Page(int index) => pages[index];

    internal void Play(Clip clip, Transform source)
    {
        AudioClip cue;
        switch (clip)
        {
            case Clip.Deflect: cue = deflectSound; break;
            case Clip.Wave: case Clip.FuryWave: cue = waveSound; break;
            case Clip.Collapse: cue = collapseSound; break;
            case Clip.Apparition: cue = emergenceSound; break;
            default: cue = wickSound; break;
        }
        if (cue && AudioManager.Instance) AudioManager.Instance.PlayEffectClip(cue, 32, source, .67f);
    }
}
