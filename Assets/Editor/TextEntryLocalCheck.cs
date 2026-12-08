using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
[InitializeOnLoad]
static class TextEntryLocalCheck {
 const string KEY="CF.TextEntryLocalCheck", P="Temp/TextEntryLocalCheck";
 static void Log(string s)=>File.AppendAllText(P+".txt",s+"\n");
 static object Field(object o,string n)=>o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(o);
 static TextEntryLocalCheck(){ EditorApplication.update+=Tick; }
 static void Tick(){
 if(EditorApplication.isCompiling||EditorApplication.isUpdating)return;
 string scene=SceneManager.GetActiveScene().path;
 if(!EditorApplication.isPlayingOrWillChangePlaymode && File.Exists(P+".run")){
 File.Delete(P+".run"); string start=AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene);
 Log("Before Play: scene="+scene+", override="+start);
 if(scene!="Assets/Scenes/TEXT.unity"||SceneManager.GetActiveScene().isDirty){Log("Stopped: scene changed");return;}
 if(start=="Assets/Scenes/ToolTest 1.unity"){EditorSceneManager.playModeStartScene=null;Log("Cleared menu-scene override");}
 SessionState.SetInt(KEY,1); SessionState.SetFloat(KEY+"time",(float)EditorApplication.timeSinceStartup);EditorApplication.EnterPlaymode();return;}
 int phase=SessionState.GetInt(KEY,0);
 if(phase==3 && !EditorApplication.isPlayingOrWillChangePlaymode){SessionState.SetInt(KEY,0);Log("Returned to "+scene);return;}
 if(!EditorApplication.isPlaying||phase<1||phase>2)return;
 try {
 EditorApplication.QueuePlayerLoopUpdate();
 if(Time.frameCount<4 && EditorApplication.timeSinceStartup-SessionState.GetFloat(KEY+"time",0)<55)return;
 var arena=UnityEngine.Object.FindObjectOfType<BattleTestArena>();
 if(arena==null){Log("FAIL actual="+scene+" override="+AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));Stop();return;}
 if(phase==1){int units=((Array)Field(arena,"units")).Length;var left=(IList)Field(Field(arena,"left"),"Lines");var right=(IList)Field(Field(arena,"right"),"Lines");Log("Play="+scene+", frame="+Time.frameCount+", units="+units+", rosters="+left.Count+"/"+right.Count+", controls="+Field(arena,"controlsVisible")+", HUDdrawn="+(Field(arena,"heading")!=null)+", status="+Field(arena,"status"));
 arena.GetType().GetMethod("BeginRound",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(arena,null);
 SessionState.SetInt(KEY,2);SessionState.SetFloat(KEY+"time",(float)EditorApplication.timeSinceStartup);return;}
 if((bool)Field(arena,"preparing") && EditorApplication.timeSinceStartup-SessionState.GetFloat(KEY+"time",0)<75)return;
 Log("Round="+Field(arena,"status")+", spawned="+((IList)Field(Field(arena,"left"),"AliveCandidates")).Count+"/"+((IList)Field(Field(arena,"right"),"AliveCandidates")).Count);Stop();
 }catch(Exception e){Log(e.ToString());Stop();}}
 static void Stop(){SessionState.SetInt(KEY,3);EditorApplication.ExitPlaymode();}
}
