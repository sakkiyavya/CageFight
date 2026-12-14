using UnityEngine;
using static WhaleFallSpell;
using static SpellVfxMesh;

public sealed class WhaleFallVisual : MonoBehaviour
{
    [SerializeField] Texture2D hullArt, flukeCels, waterCels;
    [SerializeField] Sprite flukeShadow, flukeImprint;
    [SerializeField] Material surfaceMaterial, effectMaterial;
    [SerializeField] AudioClip call, breach, impact, hydraulics, tailSweep, undertow;
    readonly WhaleSpine spine = new WhaleSpine();
    static readonly int MainTex = Shader.PropertyToID("_MainTex"), Ground = Shader.PropertyToID("_SurfaceY");
    static readonly int Pulse = Shader.PropertyToID("_Pressure"), Pose = Shader.PropertyToID("_HullPose");
    const float SilhouetteAspect = 674f/2048f;
    static readonly Color Deep = new Color(.025f,.085f,.17f), Foam = new Color(.88f,.99f,1f);
    MaterialPropertyBlock properties;
    SpellVfxMesh hull, tail, sea, rearWater, nearWater, drops;
    SpriteRenderer floorShadow, flukeMark;
    Camera cameraView;
    float lastAge;

    void Awake()
    {
        properties=new MaterialPropertyBlock();
        floorShadow=GroundArt("Fluke shadow",flukeShadow,-2);
        flukeMark=GroundArt("Fluke mark",flukeImprint,-1);
        sea=Batch(effectMaterial,-17,48);
        rearWater=Batch(surfaceMaterial,-12,380);
        hull=Batch(surfaceMaterial,11,300);
        tail=Batch(surfaceMaterial,12,300);
        nearWater=Batch(surfaceMaterial,13,650);
        drops=Batch(effectMaterial,14,1400);
        Bind(rearWater,waterCels,-10000f);
        Bind(nearWater,waterCels,-10000f);
    }
    SpellVfxMesh Batch(Material material,int order,int capacity)
        => new SpellVfxMesh(transform,material,null,order,initialCapacity:capacity);

    SpriteRenderer GroundArt(string label,Sprite sprite,int order)
    {
        var r=new GameObject(label).AddComponent<SpriteRenderer>();
        r.transform.SetParent(transform,false);
        r.sprite=sprite;
        r.sharedMaterial=effectMaterial;
        r.sortingLayerName="OnMap";
        r.sortingOrder=order;
        r.enabled=false;
        return r;
    }

    void Bind(SpellVfxMesh mesh,Texture tex,float level,float pressure=-2f,float pose=-1f)
    {
        properties.SetTexture(MainTex,tex);
        properties.SetFloat(Ground,level);
        properties.SetFloat(Pulse,pressure);
        properties.SetFloat(Pose,pose);
        mesh.SetProperties(properties);
    }
    static float Ease(float a,float b,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
    static float Beat(float age,float start,float peak,float end)
        => Ease(start,peak,age)*(1-Ease(peak,end,age));
    static Vector3 Rot(float degrees)
    {
        float a=degrees*Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(a),Mathf.Sin(a));
    }
    static Vector3 Up(Vector3 x)=>new Vector3(-x.y,x.x);

    public void Call()
    {
        cameraView=Camera.main;
        hull.SetSorting(SortingLayer.NameToID("OnMap"),2);
        Play(call,.60f);
    }

    public void Aim(Vector3 start,Vector3 end,Vector2 dir,float age,float finAge,float width)
    {
        float height=cameraView ? width/cameraView.aspect : width*9f/16f;
        float arrive=Ease(0,.65f,age), steer=Ease(0,.23f,finAge);
        float sign=dir.x<0 ? -1 : 1;
        Vector3 p=Vector3.Lerp(start,end,Mathf.Lerp(.2f,1f,steer)*arrive);
        Atmosphere(p,width,height,arrive*.48f);
        hull.Begin();
        float bladeHeight=height*.11f*steer;
        Quad(hull,p+Vector3.up*bladeHeight*.47f,Vector3.right*(width*.056f*sign),Vector3.up*bladeHeight,
            .537f,.592f,.82f,.997f,Alpha(Color.white,steer));
        Bind(hull,hullArt,-10000,pose:0);
        hull.Submit();
        nearWater.Begin();
        Ribbon(nearWater,0,p,width*.19f*sign,height*.040f,0,steer*.85f,age,.08f);
        nearWater.Submit();
    }

    public void Breach()
    {
        lastAge=-1;
        hull.SetSorting(SortingLayer.NameToID("OnMap"),-10);
        Play(breach,.80f);
    }
    public void Impact() { Play(impact,.97f); }

    public void Attack(Vector3 start,Vector3 end,Vector2 dir,float age,float hitWidth,float width,float height,float top)
    {
        if(age==lastAge)return;
        // Use crossings of the actual pose clock so a paused pose cannot replay a cue.
        if(lastAge < 1.08f && age >= 1.08f) Play(hydraulics,.66f);
        if(lastAge < TailDrop && age >= TailDrop && age < TailImpact) Play(tailSweep,.71f);
        if(lastAge < TailImpact + .13f && age >= TailImpact + .13f) Play(undertow,.66f);
        lastAge=age;
        float sign=dir.x<0 ? -1 : 1;
        float ground=Mathf.Lerp(start.y,end.y,Ease(0,1.05f,age));
        float center=cameraView ? cameraView.transform.position.x : (start.x+end.x)*.5f;
        float mid=Mathf.Clamp((start.x+end.x)*.5f,center-width*.07f,center+width*.07f);
        float origin=mid+(start.x-mid+sign*.18f*width)*(1-Ease(0,.60f,age))
            +(end.x-mid-sign*.19f*width)*Ease(.99f,1.79f,age);
        float lift=Mathf.Clamp((top-ground)/.68f,height*.58f,height);
        float after=age-TailImpact;
        float opening=Ease(1.34f,1.59f,age);
        Atmosphere(end,width,height,(.50f+.20f*Ease(0,.40f,age))*(1-Ease(.08f,.62f,after)));
        if(age<2.39f)
        {
            float pressure=Mathf.Lerp(1.2f,-.22f,Mathf.InverseLerp(1.08f,1.86f,age));
            // Rotate the pectoral fin through the three registered hand-drawn side cels.
            float cel = age < .47f ? 1f-Ease(.30f,.47f,age) :
                (age < .63f ? 0f : 2f*Ease(.63f,.82f,age));
            Bind(hull,hullArt,ground-.035f,pressure,cel);
            spine.Draw(hull,age,origin,ground,width,lift,sign,.90f,opening,SilhouetteAspect);
            DrawFluke(spine.Socket,end,sign,width,lift,age,opening);
        }
        else { hull.Hide();tail.Hide(); }
        GroundPose(floorShadow,end,hitWidth*(.71f+.29f*Ease(1.48f,TailImpact,age)),hitWidth*.15f,
            .85f*Ease(1.18f,1.76f,age)*(1-Ease(0,.10f,after)));
        GroundPose(flukeMark,end,hitWidth,hitWidth*.16f,Ease(0,.13f,after)*(1-Ease(.35f,.62f,after)));
        if(flukeMark.enabled)flukeMark.color=Alpha(new Color(.23f,.52f,.64f),flukeMark.color.a);
        Ocean(start,end,sign,width,height,age);
    }

    void Atmosphere(Vector3 center,float width,float height,float amount)
    {
        if(cameraView)center=new Vector3(cameraView.transform.position.x,cameraView.transform.position.y,center.z);
        sea.Begin();
        Color wash=Alpha(Deep,amount);
        Quad(sea,center,Vector3.right*width*1.04f,Vector3.up*height*1.04f,.5f,.5f,.5f,.5f,wash);
        sea.Submit();
    }

    static void GroundPose(SpriteRenderer r,Vector3 at,float width,float height,float alpha)
    {
        r.enabled=alpha>.005f;
        if(!r.enabled)return;
        r.transform.position=at;
        Vector3 sz=r.sprite.bounds.size;
        r.transform.localScale=new Vector3(width/sz.x,height/sz.y,1);
        r.color=Alpha(Color.white,alpha);
    }

    void DrawFluke(Vector3 hinge,Vector3 end,float sign,float width,float height,float age,float opening)
    {
        tail.Begin();
        if(opening>0)
        {
            float arm=Ease(1.39f,1.81f,age);
            float fall=Mathf.InverseLerp(TailDrop,TailImpact,age);
            float strike=fall*fall;
            float recoil=Beat(age,2.01f,2.095f,2.21f);
            float spread=width*Mathf.Lerp(.115f,.68f,arm)*(.92f+.08f*strike);
            float depth=height*Mathf.Lerp(.24f,.285f,arm)*(1-.63f*strike+.13f*recoil);
            float angle=sign*Mathf.Lerp(-117f,-9f,arm)*(1-strike);
            float after=age-TailImpact;
            float fold=Ease(1.60f,1.73f,age), hit=Ease(1.95f,2.008f,age), snap=Ease(2.03f,2.11f,age);
            float curl=.11f*height*(Beat(age,1.83f,1.95f,2.025f)-.35f*recoil);
            Bind(tail,flukeCels,end.y-.06f,Mathf.Lerp(1,0,arm));
            TailCel(0,hinge,sign,spread,depth,angle,curl,(1-fold)*opening,.86f,.98f);
            TailCel(1,hinge,sign,spread,depth,angle,curl,fold*(1-hit),.50f,.99f);
            TailCel(2,hinge,sign,spread,depth,angle,curl,hit*(1-snap),.50f,.74f);
            TailCel(3,hinge,sign,spread,depth,angle,curl,snap*(1-Ease(.23f,.38f,after)),.50f,.99f);
        }
        tail.Submit();
    }

    void TailCel(int cell,Vector3 hinge,float sign,float width,float height,float angle,float curl,float alpha,float pivot,float pivotY)
    {
        if(alpha<.002f)return;
        var uv=Tile(cell,.003f);
        Vector3 axis=Rot(angle)*sign, vertical=Up(Rot(angle));
        Vector3 bottom=hinge-vertical*height*pivotY;
        const int pieces=16;
        for(int i=0;i<pieces;i++)
        {
            float a=i/(float)pieces,b=(i+1f)/pieces;
            float ca=2*a-1,cb=2*b-1;
            Vector3 left=bottom+axis*((a-pivot)*width)+Vector3.up*(ca*ca*curl);
            Vector3 right=bottom+axis*((b-pivot)*width)+Vector3.up*(cb*cb*curl);
            tail.TexturedQuad(left,left+vertical*height,right+vertical*height,right,
                Mathf.Lerp(uv.xMin,uv.xMax,a),Mathf.Lerp(uv.xMin,uv.xMax,b),uv.yMin,uv.yMax,Alpha(Color.white,alpha));
        }
    }

    void Ocean(Vector3 start,Vector3 end,float sign,float width,float height,float age)
    {
        float after=age-TailImpact;
        float sweep=Ease(0,RiseTime,age);
        Vector3 head=Vector3.Lerp(start,end,sweep), r=Vector3.right;
        rearWater.Begin();
        nearWater.Begin();
        // The two contact points stay at the waterline while the middle of the whale clears it.
        float breach=Beat(age,0,.31f,1.15f), returning=Beat(age,.68f,1.13f,1.69f);
        Ribbon(rearWater,1,start-sign*r*.07f*width,-sign*width*(.19f+.09f*sweep),height*.34f*breach,0,breach,age,.17f);
        Ribbon(nearWater,0,head-sign*r*.10f*width,sign*width*.39f,height*.14f*breach,0,breach,age,.14f);
        Ribbon(rearWater,1,end+sign*r*.13f*width,sign*width*.28f,height*.25f*returning,0,returning,age,.15f);
        Ribbon(nearWater,0,end-sign*r*.025f*width,sign*width*.34f,height*.092f*returning,0,returning,age,.11f);
        float whip=Beat(age,1.865f,1.963f,2.025f);
        Ribbon(rearWater,2,spine.Socket+new Vector3(-sign*.11f*width,-height*.012f),sign*width*.43f,height*.29f,sign*-12f,whip*.72f,age,.12f);
        float spread=Ease(0,.38f,after);
        for(int hand=-1;hand<=1;hand+=2)
        {
            float drift=hand==sign ? 0f : .038f;
            float wave=Beat(after-drift,-.022f,.13f,.48f);
            float travel=.13f+(hand==sign ? .36f : .28f)*spread;
            Vector3 foot=end+r*hand*travel*width+Vector3.up*.008f*height;
            Ribbon(nearWater,1,foot,hand*width*(.16f+.17f*spread),height*(hand==sign ? .44f : .36f)*wave,hand*7f,wave,after-drift,.17f);
            float back=Beat(after,.15f,.32f,.62f);
            Ribbon(rearWater,3,end+r*hand*Mathf.Lerp(.30f,.12f,Ease(.23f,.62f,after))*width,
                -hand*width*.31f,height*.072f,0,back*.94f,after,.22f);
        }
        // A narrow white skid is the last contact made by the pointed flukes.
        float skid=Beat(after,.015f,.085f,.22f);
        Ribbon(nearWater,0,end+r*sign*.24f*width,sign*width*.38f,height*.065f*skid,0,skid,after,.13f);
        rearWater.Submit();nearWater.Submit();
        drops.Begin();
        if(age<1.14f) Spray(start,sign,width,height,age,1.14f,20);
        if(age>.74f && age<1.69f) Spray(end,-sign,width*.69f,height*.72f,age-.74f,.95f,18);
        if(after>=0 && after<.57f)
        {
            Spray(end,1,width*1.28f,height*1.40f,after,.57f,28);
            Spray(end,-1,width*1.28f,height*1.40f,after,.57f,27);
        }
        if(after>=.15f)
        {
            float blue = Beat(after,.18f,.34f,.62f);
            drops.Glow(end,width*.087f,height*.013f,Alpha(new Color(.18f,.72f,.91f),.46f*blue));
            float t=Mathf.Clamp01((after-.15f)/.41f);
            Vector3 stone=end+new Vector3(sign*width*(.15f+.037f*t),height*(.007f+.12f*4*t*(1-t)));
            drops.Crystal(stone,Rot(36f+240f*t),.094f,.045f,Alpha(new Color(.59f,.43f,.30f),1-Ease(.55f,.62f,after)));
        }
        drops.Submit();
    }

    void Spray(Vector3 at,float sign,float width,float height,float age,float duration,int count)
    {
        for(int i=0;i<count;i++)
        {
            int seed=i+(sign>0 ? 7 : 41);
            float delay=.22f*Scatter(seed,17), t=(age/duration-delay)/(1-delay);
            if(t<=0||t>=1)continue;
            float lane=.11f+.29f*Scatter(seed,29);
            float lift=.036f+.20f*Scatter(seed,7);
            Vector3 p=at+new Vector3(sign*width*(.026f+.12f*Scatter(seed,67)+lane*t),height*lift*4*t*(1-t));
            Vector3 tangent=new Vector3(sign*width*lane,height*lift*(4-8*t)).normalized;
            float size=(.011f+.026f*Scatter(seed,53))*height*.14f;
            drops.Strip(p-tangent*size*2,p,0f,size*.39f,Alpha(new Color(.32f,.77f,.87f),1-t),Alpha(Foam,1-t));
            drops.Strip(p,p+tangent*size,size*.39f,0f,Alpha(Foam,1-t),Color.clear);
        }
    }

    static float Scatter(int index,int salt)
    {
        uint hash=unchecked((uint)(index*157+salt)*0x9e3779b9u);
        hash=unchecked((hash^(hash>>16))*0x85ebca6bu);
        return (hash & 65535u)/65535f;
    }

    static Rect Tile(int index,float pad)
    {
        float u=(index%2)*.5f,v=index<2 ? .5f : 0;
        return Rect.MinMaxRect(u+pad,v+pad,u+.5f-pad,v+.5f-pad);
    }

    // Warp each painted water cel in strips so its crest leads the base as it rolls.
    static void Ribbon(SpellVfxMesh m,int cell,Vector3 foot,float width,float height,float angle,float opacity,float age,float skew)
    {
        if(opacity<=.004f || height<=.002f)return;
        Rect uv=Tile(cell,.0045f);
        Vector3 axis=Rot(angle), vertical=Up(axis);
        const int strips=9;
        Vector3 baseline=cell==1 ? Vector3.right : axis;
        Vector3 lastTop=default,lastFoot=default;
        for(int i=0;i<=strips;i++)
        {
            float u=(float)i/strips;
            Vector3 low=foot+baseline*((u-.5f)*width);
            float bow=Mathf.Sin(u*Mathf.PI);
            Vector3 high=low+vertical*(height*(1+skew*Mathf.Sin(age*8.3f-u*4.2f)*bow))
                +axis*(height*skew*bow*Mathf.Sin(age*7.1f-u*2));
            if(i>0)m.TexturedQuad(lastFoot,lastTop,high,low,Mathf.Lerp(uv.xMin,uv.xMax,(i-1f)/strips),
                Mathf.Lerp(uv.xMin,uv.xMax,u),uv.yMin,uv.yMax,Alpha(Color.white,opacity));
            lastFoot=low;lastTop=high;
        }
    }
    static void Quad(SpellVfxMesh m,Vector3 p,Vector3 x,Vector3 y,float u,float u1,float v,float v1,Color tint)
    {
        x*=.5f;y*=.5f;
        m.TexturedQuad(p-x-y,p-x+y,p+x+y,p+x-y,u,u1,v,v1,tint);
    }
    void Play(AudioClip clip,float gain)
    {
        if(clip && AudioManager.Instance)AudioManager.Instance.PlayEffectClip(clip,32,transform,gain);
    }

    public void Hide()
    {
        if(!floorShadow)return;
        floorShadow.enabled=flukeMark.enabled=false;
        sea.Hide();hull.Hide();tail.Hide();rearWater.Hide();nearWater.Hide();drops.Hide();
    }
    void OnDestroy()
    {
        sea?.Dispose();hull?.Dispose();tail?.Dispose();rearWater?.Dispose();nearWater?.Dispose();drops?.Dispose();
    }
}
