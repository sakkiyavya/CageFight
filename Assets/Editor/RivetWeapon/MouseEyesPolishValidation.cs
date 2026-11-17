using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Opt-in live validation; write 'run' to Temp/MouseEyesPolish.request while in Edit Mode.</summary>
[InitializeOnLoad]
public static class MouseEyesPolishValidation
{
    const string Key = "CageFight.MouseEyesPolish";
    const string Report = "output/MouseEyesPolish/validation.txt";
    static IEnumerator checks;
    static double deadline;
    static MouseEyesPolishValidation() { EditorApplication.update += Tick; }
    public static void RunBatch()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch entry requires a separate batch Editor.");
        MouseEyesPolishSetup.Build();
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        Directory.CreateDirectory("output/MouseEyesPolish"); File.WriteAllText(Report, "");
        SessionState.SetBool(Key, true); EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (File.Exists("Temp/MouseEyesPolish.request"))
        {
            string request = File.ReadAllText("Temp/MouseEyesPolish.request").Trim();
            File.Delete("Temp/MouseEyesPolish.request");
            try
            {
                
                if (request == "stop") { EditorApplication.ExitPlaymode(); return; }
                if (request == "refresh") { AssetDatabase.Refresh(); return; }
                if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode before running validation.");
                MouseEyesPolishSetup.Build();
                if (request == "build") return;
                Directory.CreateDirectory("output/MouseEyesPolish"); File.WriteAllText(Report, "");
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
        Directory.CreateDirectory("output/MouseEyesPolish"); File.AppendAllText(Report, "FAIL " + error + "\n"); Debug.LogException(error);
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
        float until = Time.time + 1; while (Time.time < until) yield return null;
        var stages = FairyGuiMenuServices.Ensure().Stages;
        while (stages.LoadedConfigs.Count == 0) yield return null;
        SceneFSM.Instance.BeginStageLoad(stages.LoadedConfigs[0]);
        while (SceneFSM.Instance.CurrentStateEnum != GameState.Gameplay || !EngineerController.Active) yield return null;
        Vector3 origin = EngineerController.Active.transform.position + Vector3.right * 4;
        var loader = ResourceManager.Instance.LoadRegisteredGameObject("Bullet-Arrow");
        while (loader.MoveNext()) yield return loader.Current;
        var pool = GameObjectPool.Instance;
        GameObject unit = null, enemy = null, ally = null;
        try
        {
            unit = pool.Get(AssetDatabase.LoadAssetAtPath<GameObject>(MouseEyesPolishSetup.Unit));
            unit.transform.position = origin;
            var prop = unit.GetComponent<GameObjectProperty>(); prop.side = 1; prop.atk = 20; prop.isFacingLeft = false;
            var ai = unit.GetComponent<CharacterAI>(); ai.enabled = false;
            unit.GetComponent<Animator>().enabled = false;
            var fx = unit.GetComponent<MouseEyesFeedback>();
            Check(fx && fx.chips && fx.releaseArc && fx.releaseSound, "Mouse eyes presentation references complete");
            Check(unit.GetComponent<MouseEyesAbility>(), "Original precision passive retained");
            var arrowPrefab = ResourceManager.Instance.GetGameObject("Bullet-Arrow");
            Check(arrowPrefab.GetComponent<ProjectileDirector>().speed == 20 &&
                arrowPrefab.GetComponent<DamageSource>().collideTimes == 2 &&
                arrowPrefab.GetComponent<DamageSource>().sustainTime == 5, "Arrow speed, penetration and lifetime unchanged");
            Vector3 point = fx.shootPoint.position + Vector3.right * 4;
            enemy = Target("ArrowTarget", point, 2);
            ally = Target("Ally", fx.shootPoint.position + Vector3.right * 2, 3);
            var targetVisual = new GameObject("TargetVisual"); targetVisual.transform.SetParent(enemy.transform, false); targetVisual.transform.localPosition = Vector3.down * .9f;
            var sprite = targetVisual.AddComponent<SpriteRenderer>();
            var cat = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RemoteResource/Prefabricated body/Cat/Cat Knight.prefab").GetComponent<SpriteRenderer>();
            sprite.sprite = cat.sprite; sprite.sharedMaterial = cat.sharedMaterial;
            sprite.sortingLayerID = unit.GetComponent<SpriteRenderer>().sortingLayerID;
            prop.target = enemy;
            int events = 0;
            enemy.GetComponent<GameObjectProperty>().OnHitted += d => events++;
            Physics2D.SyncTransforms();
            until = Time.time + .15f; while (Time.time < until) yield return null;
            // Start through the game's real animation-event entry.
            float rateBefore = prop.atkRate;
            ai.ShootProjectile();
            Check(!Mathf.Approximately(prop.atkRate, rateBefore), "Original precision passive still modifies attack rate on release");
            Time.captureFramerate = 30;
            int last = Time.frameCount;
            for (int i = 0; i < 30;)
            {
                yield return null; if (last == Time.frameCount) continue; last = Time.frameCount;
                Capture(origin + new Vector3(1.7f, .9f), "arrow-" + i.ToString("D2") + ".png"); i++;
            }
            Time.captureFramerate = 0;
            Check(fx.Releases == 1, "Attack event triggers one bow release");
            Check(events == 1 && fx.Impacts == 1, "Compound enemy colliders produce one damage and one impact");
            Check(ally.GetComponent<GameObjectProperty>().currentHp == 10000, "Arrow ignores allied collider");
            Check(fx.Sounds > 0, "AudioManager accepts bow/impact sounds");
            Check(!fx.releaseArc.enabled && fx.chips.particleCount == 0, "Release and impact effects expire cleanly");
            enemy.SetActive(false); ally.SetActive(false);
            var shot = pool.Get(arrowPrefab);
            shot.transform.position = origin + Vector3.up * 3;
            var damage = shot.GetComponent<DamageSource>(); damage.damage.source = unit; damage.damage.side = 1;
            var arrowFx = shot.GetComponent<MouseEyesArrowFeedback>();
            until = Time.time + .1f; while (Time.time < until) yield return null;
            Check(arrowFx.trail.emitting, "Mouse eyes arrows enable a short trail");
            Vector3 paused = shot.transform.position;
            Time.timeScale = 0; double pause = EditorApplication.timeSinceStartup + .2;
            while (EditorApplication.timeSinceStartup < pause) yield return null;
            Check(shot.transform.position == paused, "Pause freezes arrow flight");
            Time.timeScale = 1;
            pool.Release(shot);
            Check(arrowFx.trail.positionCount == 0 && !arrowFx.trail.emitting, "Pool release clears arrow trail");
            shot = pool.Get(arrowPrefab); shot.transform.position = origin + Vector3.up * 3;
            damage = shot.GetComponent<DamageSource>(); damage.damage.source = ally; damage.damage.side = 1;
            until = Time.time + .1f; while (Time.time < until) yield return null;
            Check(!shot.GetComponent<MouseEyesArrowFeedback>().trail.emitting, "Reused arrow from a non-mouse-eyes source has no special trail");
            Check(shot.GetComponent<SpriteRenderer>().sharedMaterial == arrowPrefab.GetComponent<SpriteRenderer>().sharedMaterial,
                "Shared arrow restores original material for other shooters");
            pool.Release(shot);
            var tower = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RemoteResource/Prefabricated body/Build/Mouse Sentry tower1.prefab");
            Check(!tower.GetComponent<MouseEyesFeedback>() && tower.GetComponent<GameObjectProperty>().atkObj == "Bullet-Arrow",
                "Sentry tower remains on its original shared arrow configuration");
            pool.Release(unit);
            Check(fx.chips.particleCount == 0 && !fx.releaseArc.enabled, "Unit pooling clears presentation");
            unit = null;
            Check(true, "Validation complete");
        }
        finally
        {
            Time.timeScale = 1; Time.captureFramerate = 0;
            if (unit) pool.Release(unit);
            if (enemy) UnityEngine.Object.DestroyImmediate(enemy);
            if (ally) UnityEngine.Object.DestroyImmediate(ally);
        }
    }
    static void Capture(Vector3 center, string name)
    {
        var host = new GameObject("RivetPreviewCamera");
        var camera = host.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 2.3f;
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
            File.WriteAllBytes("output/MouseEyesPolish/" + name, image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = null; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            if (image) UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(host);
        }
    }
}









