using System.IO;
using UnityEditor;
using UnityEngine;

public static class MouseEyesPolishSetup
{
    public const string Unit = "Assets/RemoteResource/Prefabricated body/Mouse/Mouse eyes.prefab";
    public const string Arrow = "Assets/RemoteResource/Prefabricated body/Mouse/Bullet/Bullet-Arrow.prefab";
    const string Folder = "Assets/RemoteResource/EngineerWeapons/Feedback";
    public static void Build()
    {
        Sound("BowRelease", false); Sound("ArrowImpact", true);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var lineMaterial = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Trail.mat");
        var particleMaterial = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Spark.mat");
        if (!lineMaterial || !particleMaterial) throw new System.Exception("Missing feedback materials");
        var unit = PrefabUtility.LoadPrefabContents(Unit);
        try
        {
            var f = unit.GetComponent<MouseEyesFeedback>(); if (!f) f = unit.AddComponent<MouseEyesFeedback>();
            f.shootPoint = unit.transform.Find("ShootPoint");
            if (!f.shootPoint) throw new System.Exception("Mouse eyes ShootPoint is missing");
            var old = unit.transform.Find("ArrowFeedback"); if (old) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject("ArrowFeedback"); root.transform.SetParent(unit.transform, false);
            var arc = root.AddComponent<LineRenderer>(); arc.sharedMaterial = lineMaterial;
            arc.positionCount = 9; arc.useWorldSpace = true; arc.widthMultiplier = .018f; arc.enabled = false;
            var particles = new GameObject("ImpactChips"); particles.transform.SetParent(root.transform, false);
            var ps = particles.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = false; main.playOnAwake = false; main.maxParticles = 64;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = .3f;
            main.startColor = new Color(.94f, .83f, .59f);
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0));
            var color = ps.colorOverLifetime; color.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(.8f, 0), new GradientAlphaKey(0, 1) }); color.color = g;
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = particleMaterial;
            r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 2; r.velocityScale = .03f;
            f.chips = ps; f.releaseArc = arc;
            f.releaseSound = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "/BowRelease.wav");
            f.impactSound = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "/ArrowImpact.wav");
            PrefabUtility.SaveAsPrefabAsset(unit, Unit);
        }
        finally { PrefabUtility.UnloadPrefabContents(unit); }
        var arrow = PrefabUtility.LoadPrefabContents(Arrow);
        try
        {
            var f = arrow.GetComponent<MouseEyesArrowFeedback>(); if (!f) f = arrow.AddComponent<MouseEyesArrowFeedback>();
            var old = arrow.transform.Find("MouseEyesTrail"); if (old) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject("MouseEyesTrail"); root.transform.SetParent(arrow.transform, false);
            root.transform.localPosition = Vector3.left * 1.4f;
            var t = root.AddComponent<TrailRenderer>(); t.sharedMaterial = lineMaterial; t.emitting = false;
            t.time = .065f; t.minVertexDistance = .035f; t.widthMultiplier = .06f;
            t.widthCurve = AnimationCurve.Linear(0, 1, 1, 0); t.numCapVertices = 2;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(new Color(.8f, .75f, .57f), 0), new GradientColorKey(new Color(.55f, .49f, .34f), 1) },
                new[] { new GradientAlphaKey(.62f, 0), new GradientAlphaKey(0, 1) }); t.colorGradient = g;
            f.trail = t;
            f.unlit = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat");
            PrefabUtility.SaveAsPrefabAsset(arrow, Arrow);
        }
        finally { PrefabUtility.UnloadPrefabContents(arrow); }
        AssetDatabase.SaveAssets(); Debug.Log("[MouseEyesPolish] Mouse-only arrow feedback saved; shared arrow gameplay retained.");
    }
    static void Sound(string name, bool impact)
    {
        const int rate = 22050; int count = impact ? 2646 : 3969;
        var rng = new System.Random(impact ? 18 : 12); float filtered = 0;
        using (var w = new BinaryWriter(File.Create(Folder + "/" + name + ".wav")))
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + count * 2); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(count * 2);
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / rate, noise = (float)rng.NextDouble() * 2 - 1;
                filtered += (noise - filtered) * .28f;
                float envelope = Mathf.Min(1, t / .003f) * Mathf.Min(1, (count - i) / 100f);
                float value = impact ? (filtered * .7f + Mathf.Sin(t * 2 * Mathf.PI * 430) * .2f) * Mathf.Exp(-t * 48)
                    : (Mathf.Sin(2 * Mathf.PI * (260 * t - 230 * t * t)) * .18f + filtered * .5f) * Mathf.Exp(-t * 24);
                w.Write((short)(value * envelope * 32767));
            }
        }
    }
}

