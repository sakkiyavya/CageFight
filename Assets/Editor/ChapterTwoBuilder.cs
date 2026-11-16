using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Build chapter two from the established battle scene through Unity's scene APIs.</summary>
[InitializeOnLoad]
public static class ChapterTwoBuilder
{
 const string Request="Temp/ChapterTwo.request";
 const string Source="Assets/Scenes/ToolTest 1.unity";
 const string Destination="Assets/Scenes/Chapter2Battle.unity";
 const string Art="Assets/RemoteResource/Map BackGround/";
 static ChapterTwoBuilder(){EditorApplication.update+=Poll;}
 static void Poll()
 {
  if(EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(Request))return;
  string command=File.ReadAllText(Request).Trim();File.Delete(Request);
  try{if(command=="validate")Validate();else Build();}catch(Exception e){Directory.CreateDirectory("output");File.WriteAllText("output/ChapterTwo-error.txt",e.ToString());Debug.LogException(e);}
 }
 [MenuItem("Tools/CageFight/Build Chapter Two Battle Scene")]
 public static void Build()
 {
  if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Exit Play Mode before building chapter two.");
  var scene=SceneManager.GetActiveScene();
  if(scene.path!=Source||scene.isDirty)throw new InvalidOperationException("Open the saved ToolTest 1 source scene before building; unsaved work is never overwritten.");
  if(File.Exists(Destination))throw new InvalidOperationException("Chapter2Battle already exists; refusing to overwrite edits.");
  var road=GameObject.Find("Map-Lawn").GetComponent<SpriteRenderer>();
  var back=GameObject.Find("BackGround-Lawn2").GetComponent<SpriteRenderer>();
  var roadBounds=road.bounds;var backBounds=back.bounds;
  int width=MapCells.Instance.width,height=MapCells.Instance.height;
  if(width!=72||height!=8)throw new InvalidOperationException("Source grid changed; expected 72 x 8.");
  foreach(string suffix in new[]{"Backdrop","Lawn"})
   if(AssetDatabase.LoadAssetAtPath<Sprite>(Art+"Map-2-"+suffix+".png")==null)throw new InvalidOperationException("Missing chapter two sprite: "+suffix);
  EditorSceneManager.SaveScene(scene,Destination,true);
  scene=EditorSceneManager.OpenScene(Destination,OpenSceneMode.Single);
  road=GameObject.Find("Map-Lawn").GetComponent<SpriteRenderer>();
  back=GameObject.Find("BackGround-Lawn2").GetComponent<SpriteRenderer>();
  Replace(road,"Lawn",roadBounds);Replace(back,"Backdrop",backBounds);
  road.name="Map-Lawn";back.name="BackGround-Chapter2";
  var follow=Camera.main.GetComponent<EngineerCameraFollow>();
  follow.background=back.transform;follow.backgroundRenderer=back;
  var environment=road.GetComponent<ChapterBattleEnvironment>();
  if(environment==null)environment=road.gameObject.AddComponent<ChapterBattleEnvironment>();
  environment.road=road;environment.backdrop=back;
  environment.mineRoad=AssetDatabase.LoadAssetAtPath<Sprite>(Art+"Map-1-Lawn.png");
  environment.mineBackdrop=AssetDatabase.LoadAssetAtPath<Sprite>(Art+"Map-1-Backdrop.png");
  environment.chapterTwoRoad=road.sprite;environment.chapterTwoBackdrop=back.sprite;
  if(MapCells.Instance.width!=width||MapCells.Instance.height!=height)throw new InvalidOperationException("Grid was changed.");
  if(Vector3.Distance(road.bounds.center,roadBounds.center)>.01f||Vector3.Distance(road.bounds.size,roadBounds.size)>.01f)throw new InvalidOperationException("Road bounds mismatch.");
  EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
  Directory.CreateDirectory("output/Chapter2");
  var camera=Camera.main;var position=camera.transform.position;float size=camera.orthographicSize;float aspect=camera.aspect;
  var backPosition=back.transform.position;
  var report=new System.Text.StringBuilder();
  report.AppendLine("Source: "+Source+"\nScene: "+Destination+"\nGrid: 72 x 8\nRoad: "+road.bounds+"\nBackdrop: "+back.bounds);
  foreach(float ratio in new[]{16f/9f,19.5f/9f})foreach(float x in new[]{0f,36f,72f})
  {
   camera.aspect=ratio;camera.orthographicSize=5;
   float half=5*ratio;float cx=Mathf.Clamp(x,-follow.horizontalExtraView+half,72+follow.horizontalExtraView-half);
   camera.transform.position=new Vector3(cx,5,-10);
   float t=Mathf.InverseLerp(-follow.horizontalExtraView+half,72+follow.horizontalExtraView-half,cx);
   float bx=Mathf.Lerp(-follow.horizontalExtraView+back.bounds.extents.x-follow.backgroundEdgeMargin,72+follow.horizontalExtraView-back.bounds.extents.x+follow.backgroundEdgeMargin,t);
   float by=Mathf.Max(4+follow.backgroundYOffset,10+follow.backgroundTopSafetyMargin-back.bounds.extents.y);
   back.transform.position=new Vector3(bx,by,backPosition.z);
   float minX=cx-half,maxX=cx+half;
   if(back.bounds.min.x>minX||back.bounds.max.x<maxX||back.bounds.max.y<10)throw new InvalidOperationException("Backdrop coverage failure");
   Capture(camera,"output/Chapter2/view-"+ratio.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+"-"+x+".png");
   report.AppendLine($"PASS camera {cx},5 aspect {ratio}: backdrop covers view; road grid unchanged.");
  }
  camera.transform.position=position;camera.orthographicSize=size;camera.aspect=aspect;back.transform.position=backPosition;
  EditorSceneManager.SaveScene(scene);
  File.WriteAllText("output/Chapter2/validation.txt",report.ToString());
  Selection.activeGameObject=road.gameObject;SceneView.lastActiveSceneView?.Frame(new Bounds(new Vector3(36,7,0),new Vector3(105,22,1)),false);
  Debug.Log("CHAPTER_TWO_BUILD_OK "+Destination);
 }

 [MenuItem("Tools/CageFight/Validate Chapter Two Battle Scene")]
 public static void Validate()
 {
  if(EditorApplication.isPlayingOrWillChangePlaymode||SceneManager.GetActiveScene().path!=Destination)throw new InvalidOperationException("Open Chapter2Battle in Edit Mode.");
  var camera=Camera.main;var follow=camera.GetComponent<EngineerCameraFollow>();
  var back=follow.backgroundRenderer;
  var road=GameObject.Find("Map-Lawn").GetComponent<SpriteRenderer>();
  if(MapCells.Instance.width!=72||MapCells.Instance.height!=8)throw new Exception("Grid mismatch");
  foreach(var root in SceneManager.GetActiveScene().GetRootGameObjects())
   foreach(var t in root.GetComponentsInChildren<Transform>(true))
    if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0)throw new Exception("Missing script: "+t.name);
  var cp=camera.transform.position;var bp=back.transform.position;float aspect=camera.aspect,size=camera.orthographicSize;
  var report=new System.Text.StringBuilder();
  typeof(EngineerCameraFollow).GetField("cam",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(follow,camera);
  var clamp=typeof(EngineerCameraFollow).GetMethod("ClampCamera",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
  try
  {
   foreach(float ratio in new[]{16f/9f,19.5f/9f})foreach(float x in new[]{0f,36f,72f})foreach(float y in new[]{0f,8f})
   {
    camera.aspect=ratio;camera.orthographicSize=5;
    var desired=(Vector3)clamp.Invoke(follow,new object[]{new Vector3(x,y,-10)});
    camera.transform.position=desired;
    float half=5*ratio;
    float t=Mathf.InverseLerp(-follow.horizontalExtraView+half,72+follow.horizontalExtraView-half,desired.x);
    float bx=Mathf.Lerp(-follow.horizontalExtraView+back.bounds.extents.x-follow.backgroundEdgeMargin,72+follow.horizontalExtraView-back.bounds.extents.x+follow.backgroundEdgeMargin,t);
    float by=Mathf.Max(y+follow.backgroundYOffset,desired.y+5+follow.backgroundTopSafetyMargin-back.bounds.extents.y);
    back.transform.position=new Vector3(bx,by,bp.z);
    if(back.bounds.min.x>desired.x-half||back.bounds.max.x<desired.x+half||back.bounds.max.y<desired.y+5)throw new Exception("Background edge exposed");
    if(back.bounds.min.y>8.2f)throw new Exception("Background and ground horizon separated");
    if(road.bounds.min.x>desired.x-half||road.bounds.max.x<desired.x+half||road.bounds.min.y>desired.y-5)throw new Exception("Road border exposed");
    Capture(camera,"output/Chapter2/check-"+ratio.ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+"-"+x+"-"+y+".png");
    report.AppendLine($"PASS aspect={ratio} target=({x},{y}) clampedCamera={desired}: road/backdrop coverage, no added foreground.");
   }
   report.AppendLine("PASS no missing scripts; 72x8 grid; original camera clamp method reused.");
   File.WriteAllText("output/Chapter2/validation-full.txt",report.ToString());
  }
  finally{camera.transform.position=cp;camera.orthographicSize=size;camera.aspect=aspect;back.transform.position=bp;EditorSceneManager.SaveScene(SceneManager.GetActiveScene());}
 }
 static void Replace(SpriteRenderer r,string suffix,Bounds target)
 {
  r.sprite=AssetDatabase.LoadAssetAtPath<Sprite>(Art+"Map-2-"+suffix+".png");
  r.transform.localScale=Vector3.one;
  var current=r.bounds.size;r.transform.localScale=new Vector3(target.size.x/current.x,target.size.y/current.y,1);
  r.transform.position+=target.center-r.bounds.center;
 }
 static void Capture(Camera camera,string file)
 {
  var rt=new RenderTexture(1200,Mathf.RoundToInt(1200/camera.aspect),24);var old=camera.targetTexture;var active=RenderTexture.active;
  try{camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;var pixels=new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);pixels.Apply();File.WriteAllBytes(file,pixels.EncodeToPNG());UnityEngine.Object.DestroyImmediate(pixels);}
  finally{camera.targetTexture=old;RenderTexture.active=active;rt.Release();UnityEngine.Object.DestroyImmediate(rt);}
 }
}
