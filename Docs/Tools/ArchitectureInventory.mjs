import fs from 'node:fs';
import path from 'node:path';
const visited=new Set(),files=[],assemblies=[],sources=new Map();
function moduleOf(p){const parts=p.split('/');return parts.slice(0,3).join('/').replace(/\/[^/]+\.cs$/,'/(root)');}
function scan(dir){
 const real=fs.realpathSync(dir);if(visited.has(real))return;visited.add(real);
 for(const entry of fs.readdirSync(dir,{withFileTypes:true})){
  const p=path.join(dir,entry.name),stat=fs.statSync(p);
  if(stat.isDirectory()){scan(p);continue;}
  const logical=p.replaceAll('\\','/');
  if(p.endsWith('.asmdef')){const data=JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));assemblies.push({path:logical,name:data.name,references:data.references??[],includePlatforms:data.includePlatforms??[]});}
  if(!p.endsWith('.cs'))continue;
  const text=fs.readFileSync(p,'utf8');sources.set(logical,text);
  files.push({path:logical,lines:text.split('\n').length,update:/void\s+(?:LateUpdate|Update|FixedUpdate)\s*\(/.test(text),editorReference:/\bUnityEditor\b/.test(text),physicalPath:fs.realpathSync(p)});
 }
}
scan('Assets/Runtime');scan('Assets/Editor');
const modules={};for(const f of files){const key=moduleOf(f.path),m=modules[key]??={files:0,lines:0,updateCallbacks:0};m.files++;m.lines+=f.lines;if(f.update)m.updateCallbacks++;}
// Identifier references are structural hints, not a substitute for compiler/semantic analysis.
const declarations=new Map();for(const [p,text]of sources)for(const match of text.matchAll(/\b(?:class|struct|interface|enum)\s+([A-Za-z_]\w*)/g)){let owners=declarations.get(match[1]);if(!owners)declarations.set(match[1],owners=new Set());owners.add(p);}
const unique=new Map([...declarations].filter(([,owners])=>owners.size===1).map(([name,owners])=>[name,[...owners][0]])),edges=new Map();
for(const [p,text]of sources){const used=new Set(text.match(/\b[A-Za-z_]\w*\b/g)??[]);for(const token of used){const owner=unique.get(token);if(!owner||owner===p)continue;const from=moduleOf(p),to=moduleOf(owner);if(from===to)continue;const key=from+' -> '+to;edges.set(key,(edges.get(key)??0)+1);}}
const hints=[];for(const [p,text]of sources){if(p.includes('/Buff/')&&text.includes('Destroy(this)'))hints.push({path:p,rule:'status-deferred-destruction',note:'Review same-frame cancel/reapply before changing; not proven defective by this text match.'});if(/void\s+(?:Update|Start|LateUpdate|FixedUpdate)\s*\([^)]*\)\s*\{\s*\}/.test(text))hints.push({path:p,rule:'empty-unity-callback',note:'Potential avoidable callback; confirm actual prefab usage.'});}
const report={scope:'Project-owned Runtime and Editor code, including linked CageFight-Tools directories; third-party SDK source excluded',files:files.length,lines:files.reduce((n,f)=>n+f.lines,0),modules,assemblies,structuralEdges:[...edges].map(([edge,referencingTypes])=>({edge,referencingTypes})).sort((a,b)=>b.referencingTypes-a.referencingTypes),reviewHints:hints,largest:[...files].sort((a,b)=>b.lines-a.lines).slice(0,25),inventory:files};
fs.mkdirSync('output/Architecture',{recursive:true});fs.writeFileSync('output/Architecture/inventory.json',JSON.stringify(report,null,2));console.log(JSON.stringify({files:report.files,lines:report.lines,assemblies:assemblies.map(a=>a.name),topStructuralEdges:report.structuralEdges.slice(0,12),reviewHints:hints.length},null,2));
