using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Opt-in live validation; write 'run' to Temp/CompanionPolish.request while in Edit Mode.</summary>
[InitializeOnLoad]
public static class CompanionPolishValidation
{
    const string Key = "CageFight.CompanionPolish";
    const string Report = "output/CompanionPolish/validation.txt";
    static IEnumerator checks;
    static double deadline;
    static CompanionPolishValidation() { EditorApplication.update += Tick; }
    public static void RunBatch()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch entry requires a separate batch Editor.");
        CompanionPolishSetup.Build();
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        Directory.CreateDirectory("output/CompanionPolish"); File.WriteAllText(Report, "");
        SessionState.SetBool(Key, true); EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (File.Exists("Temp/CompanionPolish.request"))
        {
            string request = File.ReadAllText("Temp/CompanionPolish.request").Trim();
            File.Delete("Temp/CompanionPolish.request");
            try
            {
                
                if (request == "refresh") { AssetDatabase.Refresh(); return; }
                if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode before running validation.");
                CompanionPolishSetup.Build();
                if (request == "build") return;
                Directory.CreateDirectory("output/CompanionPolish"); File.WriteAllText(Report, "");
                SessionState.SetBool(Key, true); EditorApplication.EnterPlaymode();
            }
            catch (Exception error) { Failure(error); }
            return;
        }
        if (SessionState.GetBool(Key, false) && EditorApplication.isPlaying)
        {
            SessionState.SetBool(Key, false); checks = Run(); deadline = EditorApplication.timeSinceStartup + 180;
        }
        if (checks == null) return;
        Application.runInBackground = true; EditorApplication.QueuePlayerLoopUpdate();
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Wrench validation timed out.");
            if (!checks.MoveNext())
            {
                (checks as IDisposable)?.Dispose(); checks = null;
                if (Application.isBatchMode) EditorApplication.Exit(0); else EditorApplication.ExitPlaymode();
            }
        }
        catch (Exception error)
        {
            Failure(error); (checks as IDisposable)?.Dispose(); checks = null;
            Time.timeScale = 1; Time.captureFramerate = 0;
            if (Application.isBatchMode) EditorApplication.Exit(1); else EditorApplication.ExitPlaymode();
        }
    }
    static void Failure(Exception error)
    {
        Directory.CreateDirectory("output/CompanionPolish"); File.AppendAllText(Report, "FAIL " + error + "\n"); Debug.LogException(error);
    }
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        File.AppendAllText(Report, "PASS " + message + "\n"); Debug.Log("[WrenchValidation] " + message);
    }
    static GameObject Target(string name, Vector3 point, int side)
    {
        var root = new GameObject(name); root.SetActive(false); root.transform.position = point;
        var prop = root.AddComponent<GameObjectProperty>(); prop.side = side; prop.maxHp = 10000;
        root.AddComponent<CharacterHealth>();
        var collider = root.AddComponent<BoxCollider2D>(); collider.size = new Vector2(.4f, .8f); collider.isTrigger = true;
        var child = new GameObject("Second hurtbox"); child.transform.SetParent(root.transform, false);
        child.AddComponent<CircleCollider2D>().radius = .2f;
        root.SetActive(true); return root;
    }
    static IEnumerator Run()
    {
        while (SceneFSM.Instance && SceneFSM.Instance.CurrentStateEnum != GameState.Menu) yield return null;
        float wait = Time.time + 1; while (Time.time < wait) yield return null;
        var fsm = SceneFSM.Instance;
        var stages = FairyGuiMenuServices.Ensure().Stages;
        while (stages.LoadedConfigs.Count == 0) yield return null;
        fsm.BeginStageLoad(stages.LoadedConfigs[0]);
        while (fsm.CurrentStateEnum != GameState.Gameplay || !EngineerController.Active) yield return null;
        var pool = GameObjectPool.Instance;
        var original = EngineerController.Active;
        Vector3 origin = original.transform.position + Vector3.right * 2;
        foreach (var behaviour in original.GetComponents<Behaviour>())
            if (behaviour is HoverRivetWeapon || behaviour is HoverBroomWeapon || behaviour is HoverWrenchWeapon) behaviour.enabled = false;
        original.GetComponent<SpriteRenderer>().enabled = false;
        string[] paths = { RivetWeaponSetup.EngineerPath, BroomWeaponSetup.EngineerPath, WrenchWeaponSetup.EngineerPath };
        Type[] types = { typeof(HoverRivetWeapon), typeof(HoverBroomWeapon), typeof(HoverWrenchWeapon) };
        GameObject engineer = null, target = null;
        try
        {
            for (int i = 0; i < 3; i++)
            {
                engineer = pool.Get(AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]));
                engineer.transform.position = origin;
                var stats = engineer.GetComponent<GameObjectProperty>(); stats.side = 1; stats.atk = 20;
                var weapon = (Behaviour)engineer.GetComponent(types[i]);
                // Isolate damage tests from stage enemies while keeping actual scene rendering/audio.
                types[i].GetField("targetLayers").SetValue(weapon, (LayerMask)(1 << 30));
                var fx = engineer.GetComponent<CompanionFeedback>();
                Check(fx && fx.accents && fx.shotSound && fx.body, "Rig " + i + ": presentation and sound references complete");
                Check(fx.shotSound.length > .08f, "Rig " + i + ": authored sound clip is valid");
                wait = Time.time + .3f; while (Time.time < wait) yield return null;
                var visual = (Transform)types[i].GetField("visualRoot").GetValue(weapon);
                target = Target("Polish target", visual.position + Vector3.right * 2.5f, 2);
                target.layer = 30; target.transform.GetChild(0).gameObject.layer = 30;
                var prop = target.GetComponent<GameObjectProperty>();
                int hits = 0; prop.OnHitted += d => hits++;
                Physics2D.SyncTransforms();
                int particleSystems = engineer.GetComponentsInChildren<ParticleSystem>(true).Length;
                float minAngle = float.MaxValue, maxAngle = float.MinValue;
                int sampled = 0; int frame = Time.frameCount; Time.captureFramerate = 30;
                wait = Time.time + 2.0f;
                while (Time.time < wait)
                {
                    yield return null;
                    if (frame == Time.frameCount) continue; frame = Time.frameCount;
                    float angle = Mathf.DeltaAngle(0, fx.body.localEulerAngles.z);
                    minAngle = Mathf.Min(minAngle, angle); maxAngle = Mathf.Max(maxAngle, angle);
                    if (sampled < 60)
                    {
                        Capture(engineer.transform.position + new Vector3(.65f, 1.35f), "rig" + i + "-" + sampled.ToString("D2") + ".png");
                        sampled++;
                    }
                }
                Time.captureFramerate = 0;
                Check(hits > 0 && fx.EmissionCount > 1, "Rig " + i + ": real attack and impact produce feedback");
                Check(maxAngle - minAngle > 2, "Rig " + i + ": body has readable anticipation/recovery motion");
                Check(engineer.GetComponentsInChildren<ParticleSystem>(true).Length == particleSystems,
                    "Rig " + i + ": repeated events reuse one particle system");
                Check(fx.AcceptedSounds > 0, "Rig " + i + ": audio manager accepts weapon sound requests");
                Vector3 pos = fx.body.position; Quaternion rotation = fx.body.rotation;
                Time.timeScale = 0; double pause = EditorApplication.timeSinceStartup + .25;
                while (EditorApplication.timeSinceStartup < pause) yield return null;
                Check(fx.body.position == pos && fx.body.rotation == rotation, "Rig " + i + ": pause freezes motion");
                Time.timeScale = 1; Time.captureFramerate = 0;
                weapon.enabled = false;
                var shotPrefab = (GameObject)types[i].GetField("projectilePrefab").GetValue(weapon);
                var shot = pool.Get(shotPrefab);
                var projectileFx = shot.GetComponent<CompanionProjectileFeedback>();
                Check(projectileFx && projectileFx.trail.positionCount == 0 && !projectileFx.trail.emitting,
                    "Rig " + i + ": pooled projectile starts without stale trail");
                pool.Release(shot);
                pool.Release(engineer);
                Check(fx.accents.particleCount == 0, "Rig " + i + ": owner release clears particles");
                UnityEngine.Object.DestroyImmediate(target); target = null; engineer = null;
            }
            Check(true, "Validation complete");
        }
        finally
        {
            Time.timeScale = 1; Time.captureFramerate = 0;
            if (engineer) pool.Release(engineer);
            if (target) UnityEngine.Object.DestroyImmediate(target);
        }
    }
    static void Capture(Vector3 center, string name)
    {
        var host = new GameObject("RivetPreviewCamera");
        var camera = host.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 2.1f;
        camera.transform.position = new Vector3(center.x, center.y, -10);
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .15f, .17f);
        var rt = RenderTexture.GetTemporary(1200, 800, 24);
        var previous = RenderTexture.active;
        Texture2D image = null;
        try
        {
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            image = new Texture2D(1200, 800, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, 1200, 800), 0, 0); image.Apply();
            File.WriteAllBytes("output/CompanionPolish/" + name, image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            if (image) UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(host);
        }
    }
}





