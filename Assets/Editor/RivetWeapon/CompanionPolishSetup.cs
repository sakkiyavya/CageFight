using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Add presentation without rebuilding combat settings or existing sprite imports.</summary>
public static class CompanionPolishSetup
{
    const string Folder = "Assets/RemoteResource/EngineerWeapons/Feedback";
    static AudioClip[] LoadTakes(string bank, string cue)
    {
        var clips = new AudioClip[4];
        for (int i = 0; i < clips.Length; i++)
        {
            string path = $"{Folder}/{bank}/{cue}-{i + 1}.wav";
            clips[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (!clips[i]) throw new FileNotFoundException("Missing companion sound", path);
        }
        return clips;
    }
    public static void Build()
    {
        Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
        var texture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
        {
            float a = Mathf.Clamp01((1 - Mathf.Abs((x - 15.5f) / 15.5f) - Mathf.Abs((y - 15.5f) / 15.5f)) * 5);
            texture.SetPixel(x, y, new Color(1, 1, 1, a));
        }
        texture.Apply(); File.WriteAllBytes(Folder + "/Spark.png", texture.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(Folder + "/Spark.png");
        var importer = (TextureImporter)AssetImporter.GetAtPath(Folder + "/Spark.png");
        importer.alphaIsTransparency = true; importer.mipmapEnabled = true; importer.wrapMode = TextureWrapMode.Clamp; importer.SaveAndReimport();
        Material spark = Material("Spark", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Spark.png"));
        Material trail = Material("Trail", null);
        for (int i = 0; i < 4; i++) WriteSound(i);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        string[] engineers = { RivetWeaponSetup.EngineerPath, BroomWeaponSetup.EngineerPath, WrenchWeaponSetup.EngineerPath };
        string[] projectiles = { RivetWeaponSetup.ProjectilePath, BroomWeaponSetup.ProjectilePath, WrenchWeaponSetup.ProjectilePath };
        Color[] colors = { new Color(.92f, .58f, .24f), new Color(.68f, .84f, .72f), new Color(.33f, .76f, .88f) };
        for (int i = 0; i < 3; i++)
        {
            var root = PrefabUtility.LoadPrefabContents(engineers[i]);
            try
            {
                var old = root.transform.Find("CompanionAccents"); if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
                var f = root.GetComponent<CompanionFeedback>(); if (!f) f = root.AddComponent<CompanionFeedback>();
                f.style = (CompanionFeedback.Style)i;
                f.shotSound = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "/Sound" + i + ".wav");
                f.dockSound = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "/Sound3.wav");
                f.volume = i == 1 ? .32f : .22f;
                if (i == 0)
                {
                    var w = root.GetComponent<HoverRivetWeapon>(); w.feedback = f;
                    f.rivetSounds = new CompanionFeedback.RivetSounds {
                        feed = LoadTakes("Rivet", "feed"), lead = LoadTakes("Rivet", "lead"),
                        repeat = LoadTakes("Rivet", "repeat"), last = LoadTakes("Rivet", "last"),
                        impact = LoadTakes("Rivet", "impact")
                    };
                    f.shotSound = f.rivetSounds.lead[0];
                    f.volume = 1f;
                    f.body = w.visualRoot.Find("Body"); f.movingPart = w.barrel; f.muzzle = w.muzzle;
                }
                else if (i == 1)
                {
                    var w = root.GetComponent<HoverBroomWeapon>(); w.feedback = f;
                    f.broomSounds = new CompanionFeedback.BroomSounds {
                        draw = LoadTakes("Broom", "draw"), sweep = LoadTakes("Broom", "sweep"),
                        blade = LoadTakes("Broom", "blade"), contact = LoadTakes("Broom", "contact")
                    };
                    f.shotSound = f.broomSounds.sweep[0];
                    f.volume = .501187f;
                    f.body = f.movingPart = w.barrel; f.hanging = w.chimes; f.muzzle = w.muzzle;
                }
                else
                {
                    var w = root.GetComponent<HoverWrenchWeapon>(); w.feedback = f;
                    f.wrenchSounds = new CompanionFeedback.WrenchSounds {
                        charge = LoadTakes("Wrench", "charge"), release = LoadTakes("Wrench", "throw"),
                        outbound = LoadTakes("Wrench", "flight_out"), turn = LoadTakes("Wrench", "turn"),
                        inbound = LoadTakes("Wrench", "flight_in"), catchSounds = LoadTakes("Wrench", "dock")
                    };
                    f.shotSound = f.wrenchSounds.release[0];
                    f.dockSound = f.wrenchSounds.catchSounds[0];
                    f.volume = 1f;
                    f.body = f.movingPart = w.barrel; f.dock = w.dockedWrench.transform; f.muzzle = w.muzzle;
                    var arcHost = w.muzzle.Find("MagneticArc");
                    if (!arcHost) { arcHost = new GameObject("MagneticArc").transform; arcHost.SetParent(w.muzzle, false); }
                    var arc = arcHost.GetComponent<LineRenderer>(); if (!arc) arc = arcHost.gameObject.AddComponent<LineRenderer>();
                    arc.sharedMaterial = trail; arc.useWorldSpace = false; arc.positionCount = 7;
                    arc.widthMultiplier = .015f; arc.numCornerVertices = 1; arc.enabled = false;
                    f.magneticArc = arc;
                }
                var host = new GameObject("CompanionAccents"); host.transform.SetParent(root.transform, false);
                var ps = host.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main; main.playOnAwake = false; main.loop = false; main.maxParticles = 96;
                main.simulationSpace = ParticleSystemSimulationSpace.World; main.startColor = colors[i];
                main.gravityModifier = i == 1 ? 0 : .18f; main.useUnscaledTime = false;
                var emission = ps.emission; emission.enabled = false;
                var shape = ps.shape; shape.enabled = false;
                var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, 0));
                var fade = ps.colorOverLifetime; fade.enabled = true;
                var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(colors[i], 1) },
                    new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(0, 1) }); fade.color = gradient;
                var renderer = ps.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = spark;
                renderer.renderMode = ParticleSystemRenderMode.Stretch; renderer.lengthScale = i == 1 ? 3 : 2; renderer.velocityScale = .035f;
                f.accents = ps;
                PrefabUtility.SaveAsPrefabAsset(root, engineers[i]);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            var shot = PrefabUtility.LoadPrefabContents(projectiles[i]);
            try
            {
                var f = shot.GetComponent<CompanionProjectileFeedback>(); if (!f) f = shot.AddComponent<CompanionProjectileFeedback>();
                f.style = (CompanionFeedback.Style)i;
                var t = shot.GetComponent<TrailRenderer>(); if (!t) t = shot.AddComponent<TrailRenderer>();
                t.sharedMaterial = trail; t.time = i == 0 ? .055f : .11f; t.minVertexDistance = .035f;
                t.widthCurve = AnimationCurve.Linear(0, 1, 1, 0); t.widthMultiplier = i == 0 ? .045f : .10f;
                t.numCapVertices = 2; t.numCornerVertices = 2; t.autodestruct = false; t.emitting = false;
                var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(colors[i], 0), new GradientColorKey(colors[i], 1) },
                    new[] { new GradientAlphaKey(i == 0 ? .65f : .38f, 0), new GradientAlphaKey(0, 1) });
                t.colorGradient = gradient; f.trail = t;
                PrefabUtility.SaveAsPrefabAsset(shot, projectiles[i]);
            }
            finally { PrefabUtility.UnloadPrefabContents(shot); }
        }
        AssetDatabase.SaveAssets(); Debug.Log("[CompanionPolish] Three presentation rigs saved; combat tuning retained.");
    }
    static Material Material(string name, Texture texture)
    {
        string path = Folder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(m, path); }
        m.mainTexture = texture; EditorUtility.SetDirty(m); return m;
    }
    // Authored short mechanical/air transients, no external sound dependencies.
    static void WriteSound(int kind)
    {
        int rate = 22050; float duration = kind == 1 ? .26f : kind == 2 ? .18f : .13f;
        int count = (int)(rate * duration); var samples = new short[count];
        var random = new System.Random(71 + kind); float filtered = 0;
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / rate, phase = t / duration;
            float noise = (float)random.NextDouble() * 2 - 1; filtered += (noise - filtered) * .16f;
            float fade = Mathf.Min(1, t / .005f) * Mathf.Min(1, (duration - t) / .008f);
            float sample;
            if (kind == 1) sample = filtered * 2.3f * Mathf.Sin(Mathf.PI * phase) * Mathf.Exp(-phase);
            else if (kind == 2) sample = (.24f * Mathf.Sin(2 * Mathf.PI * (360 * t - 620 * t * t)) + filtered * .8f) * Mathf.Exp(-phase * 4);
            else sample = (noise * .34f * Mathf.Exp(-t * 95) + .22f * Mathf.Sin(t * 2 * Mathf.PI * (kind == 3 ? 1270 : 840)) * Mathf.Exp(-t * 38)
                + .13f * Mathf.Sin(t * 2 * Mathf.PI * 2131) * Mathf.Exp(-t * 65));
            samples[i] = (short)(Mathf.Clamp(sample * fade, -.9f, .9f) * 32767);
        }
        using (var writer = new BinaryWriter(File.Create(Folder + "/Sound" + kind + ".wav")))
        {
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + count * 2); writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(count * 2); foreach (short sample in samples) writer.Write(sample);
        }
    }
}

