using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class BackgroundParallaxValidation
{
    const string Request="Temp/BackgroundParallaxValidation.request";
    const string Folder="output/Parallax";
    static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static BackgroundParallaxValidation(){EditorApplication.update+=Poll;}
    static void Poll()
    {
        if(!File.Exists(Request)||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
        File.Delete(Request);Run();
    }
    static void Check(bool ok,string message)
    {
        File.AppendAllText(Folder+"/validation.txt",(ok?"PASS ":"FAIL ")+message+"\n");
        if(!ok)throw new Exception(message);
    }
    static object Call(object obj,string name,params object[] args)=>obj.GetType().GetMethod(name,Flags).Invoke(obj,args);
    static void Capture(Camera cam,string path)
    {
        var rt=new RenderTexture(1000,Mathf.RoundToInt(1000/cam.aspect),24);var old=cam.targetTexture;var active=RenderTexture.active;
        Texture2D image=null;
        try{cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());}
        finally{cam.targetTexture=old;RenderTexture.active=active;if(image)UnityEngine.Object.DestroyImmediate(image);rt.Release();UnityEngine.Object.DestroyImmediate(rt);}
    }
    public static void RunBatch()
    {
        if(File.Exists(Request)) File.Delete(Request);
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/ToolTest 1.unity");
        Run();
        EditorApplication.Exit(File.ReadAllText(Folder+"/validation.txt").Contains("FAIL") ? 1 : 0);
    }
    public static void Run()
    {
        Directory.CreateDirectory(Folder);File.WriteAllText(Folder+"/validation.txt","");
        var cam=Camera.main;var follow=cam.GetComponent<EngineerCameraFollow>();
        var environment=UnityEngine.Object.FindObjectOfType<ChapterBattleEnvironment>(true);
        if(!environment)throw new Exception("ChapterBattleEnvironment unavailable");
        var back=environment.backdrop;var road=environment.road;
        Vector3 cameraPosition=cam.transform.position,backPosition=back.transform.position,backScale=back.transform.localScale,roadPosition=road.transform.position,roadScale=road.transform.localScale;
        Sprite backSprite=back.sprite,roadSprite=road.sprite;
        float size=cam.orthographicSize,aspect=cam.aspect;
        var originalBack=follow.background;var originalRenderer=follow.backgroundRenderer;
        bool dirty=UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().isDirty;
        try
        {
            foreach(int chapter in new[]{1,2})
            {
                back.transform.position=backPosition;back.transform.localScale=backScale;back.sprite=backSprite;
                road.transform.position=roadPosition;road.transform.localScale=roadScale;road.sprite=roadSprite;
                environment.Apply(chapter);
                var ground=road.bounds;
                foreach(float ratio in new[]{16f/9f,19.5f/9f,4f/3f})
                {
                    cam.aspect=ratio;cam.orthographicSize=5;
                    Call(follow,"SetBackground",back);
                    Call(follow,"UpdateBackground");
                    float bottom=back.bounds.min.y;
                    foreach(float x in new[]{0f,18f,36f,54f,72f,54f,36f,18f,0f})
                    {
                        cam.transform.position=(Vector3)Call(follow,"ClampCamera",new Vector3(x,6 + follow.skylineExtraView,-10));
                        Call(follow,"UpdateBackground");
                        Bounds b=back.bounds;float half=cam.orthographicSize*cam.aspect;
                        Check(b.min.x<=cam.transform.position.x-half+.001f && b.max.x>=cam.transform.position.x+half-.001f,"chapter "+chapter+" aspect "+ratio+" x "+x+" horizontal coverage");
                        Check(b.max.y>=cam.transform.position.y+cam.orthographicSize-.001f && b.min.y<=ground.max.y+.001f,"chapter "+chapter+" sky and ground remain joined");
                    }
                    cam.transform.position=(Vector3)Call(follow,"ClampCamera",new Vector3(36,6,-10));Call(follow,"UpdateBackground");
                    Vector3 centre=back.transform.position;
                    cam.transform.position=(Vector3)Call(follow,"ClampCamera",new Vector3(60,6,-10));Call(follow,"UpdateBackground");
                    cam.transform.position=(Vector3)Call(follow,"ClampCamera",new Vector3(36,6,-10));Call(follow,"UpdateBackground");
                    Check(Vector3.Distance(back.transform.position,centre)<.001f,"chapter "+chapter+" return travel has no lag or drift");
                    float beforeY=back.bounds.min.y;
                    cam.transform.position=(Vector3)Call(follow,"ClampCamera",new Vector3(36,12,-10));Call(follow,"UpdateBackground");
                    Check(Mathf.Abs(back.bounds.min.y-beforeY)<.001f,"chapter "+chapter+" vertical camera movement preserves horizon");
                    cam.orthographicSize=7;cam.transform.position=(Vector3)Call(follow,"ClampCamera",new Vector3(72,12,-10));Call(follow,"UpdateBackground");
                    Check(back.bounds.min.x<=cam.transform.position.x-7*ratio+.001f && back.bounds.max.x>=cam.transform.position.x+7*ratio-.001f,"chapter "+chapter+" zoom out covers screen edges");
                    Check(Mathf.Abs(back.bounds.min.y-bottom)<.001f,"chapter "+chapter+" zoom out keeps ground overlap");
                    Vector3 largeScale=back.transform.localScale;
                    cam.orthographicSize=5;Call(follow,"UpdateBackground");
                    Check(back.transform.localScale==largeScale,"chapter "+chapter+" zoom in does not shrink background repeatedly");
                    if(Mathf.Abs(ratio-19.5f/9f)<.001f)
                        foreach(float x in new[]{0f,36f,72f})
                        {
                            cam.transform.position=(Vector3)Call(follow,"ClampCamera",new Vector3(x,6 + follow.skylineExtraView,-10));Call(follow,"UpdateBackground");
                            Capture(cam,Folder+"/chapter-"+chapter+"-x-"+x+".png");
                        }
                }
                Check(Vector3.Distance(road.bounds.center,ground.center)<.001f && Vector3.Distance(road.bounds.size,ground.size)<.001f,"chapter "+chapter+" battle ground geometry remains fixed");
            }
        }
        catch(Exception e){File.AppendAllText(Folder+"/validation.txt","FAIL "+e+"\n");Debug.LogException(e);}
        finally
        {
            cam.transform.position=cameraPosition;cam.orthographicSize=size;cam.aspect=aspect;
            back.sprite=backSprite;back.transform.position=backPosition;back.transform.localScale=backScale;
            road.sprite=roadSprite;road.transform.position=roadPosition;road.transform.localScale=roadScale;
            follow.background=originalBack;follow.backgroundRenderer=originalRenderer;
            if(originalRenderer)Call(follow,"SetBackground",originalRenderer);
            else typeof(EngineerCameraFollow).GetField("backgroundReady",Flags).SetValue(follow,false);
            File.AppendAllText(Folder+"/validation.txt","RESTORED scene transforms and chapter artwork; original dirty="+dirty+"\n");
        }
        Debug.Log("Background parallax validation finished.");
    }
}
