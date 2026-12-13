using System;
using FairyGUI;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>Plays only the keys already granted by settlement. The reward strip owns the final icons.</summary>
internal sealed class VictoryKeyDrop : IDisposable
{
    readonly GComponent overlay = new() { name = "VictoryKeyDrop", opaque = true };
    readonly GComponent stage = new() { touchable = false };
    readonly GGraph dim = new() { touchable = false };
    readonly Key[] keys;
    readonly Lights rear, glints;
    readonly Transform origin;
    readonly AudioClip clip;
    readonly float lastLanding;
    GTweener timeline;
    bool finished;

    internal VictoryKeyDrop(GComponent viewport, GComponent layout, GImage brass, GImage crystal)
    {
        overlay.SetSize(viewport.width, viewport.height);
        overlay.AddRelation(viewport, RelationType.Size);
        viewport.AddChild(overlay);
        dim.DrawRect(viewport.width, viewport.height, 0, Color.clear, new Color32(9, 5, 18, 209));
        overlay.AddChild(dim);
        dim.AddRelation(overlay, RelationType.Size);
        overlay.AddChild(stage);
        stage.size = layout.size;
        Fit(layout);

        bool pair = brass != null && crystal != null;
        keys = new Key[pair ? 2 : 1];
        rear = new Lights(stage, keys, false);
        if (brass != null) keys[0] = new Key(stage, brass, false, pair);
        if (crystal != null) keys[keys.Length - 1] = new Key(stage, crystal, true, pair);
        glints = new Lights(stage, keys, true);
        lastLanding = keys[keys.Length - 1].Landing;
        Pose(0);
        overlay.onClick.Add(Dispose);
        var audio = AudioManager.Instance;
        if (audio)
        {
            origin = audio.MainCamera ? audio.MainCamera.transform : audio.transform;
            clip = Resources.Load<AudioClip>("FairyGUI/Victory/Drop" + (pair ? "Both" : brass != null ? "Brass" : "Crystal"));
            if (clip) audio.PlayEffectClip(clip, 32, origin);
        }
        float duration = lastLanding + .8f;
        timeline = GTween.To(0, duration, duration).SetEase(EaseType.Linear).SetIgnoreEngineTimeScale(true)
            .OnUpdate(t => Pose(t.value.x)).OnComplete(Finish);
    }

    internal void Fit(GComponent layout)
    {
        if (finished) return;
        stage.xy = layout.xy;
        stage.SetScale(layout.scaleX, layout.scaleY);
    }

    void Pose(float t)
    {
        dim.alpha = Ease((t - .31f) / .58f) * (1 - Ease((t - lastLanding + .81f) / .56f));
        foreach (Key key in keys) key.Pose(t);
        rear.Dirty();
        glints.Dirty();
        // The final sparkle must not block navigation or the double-reward button.
        if (t >= lastLanding) overlay.touchable = false;
    }

    void Finish()
    {
        if (finished) return;
        finished = true;
        timeline = null;
        foreach (Key key in keys) key.Dock.visible = true;
        overlay.Dispose();
    }

    public void Dispose()
    {
        timeline?.Kill(false);
        if (clip && AudioManager.Instance) AudioManager.Instance.StopEffectsAt(origin, clip);
        Finish();
    }

    static float Ease(float x) => SmoothStep(0, 1, x);
    static float Out(float x) => 1 - Pow(1 - Clamp01(x), 3);
    static Vector2 Dir(float a) => new(Cos(a), Sin(a));

    sealed class Key
    {
        internal readonly GImage Dock, Sprite;
        internal readonly bool Crystal;
        internal readonly float Landing, Side;
        internal readonly Vector2 Center, Target;
        internal readonly Color Glow, Lit, Hot;
        internal float Time, Age, Flight;
        readonly float impact;

        internal Key(GComponent stage, GImage dock, bool crystal, bool pair)
        {
            Dock = dock;
            Crystal = crystal;
            Side = crystal ? 1 : -1;
            impact = pair && crystal ? 1.445f : 1.035f;
            Landing = pair ? crystal ? 3.97f : 3.805f : 3.155f;
            Center = new Vector2(stage.width * .5f + (pair ? Side * 252 : 0), 334);
            // The controls' entrance offset is gone by the time we reach the strip.
            Target = dock.parent.xy + dock.xy + dock.size * .5f;
            Glow = crystal ? new Color32(133,34,255,255) : new Color32(255,106,10,255);
            Lit = crystal ? new Color32(196,100,255,255) : new Color32(255,176,39,255);
            Hot = crystal ? new Color32(241,197,255,255) : new Color32(255,237,140,255);
            dock.visible = false;
            Sprite = new GImage { texture = dock.texture, name = dock.name, touchable = false };
            Sprite.SetSize(220, 360);
            Sprite.SetPivot(.5f, .5f, true);
            stage.AddChild(Sprite);
        }

        internal Vector2 Position(float t)
        {
            float d = t - impact;
            if (d < 0)
            {
                float fall = Pow(Clamp01(1 + d / .5f), 2.15f);
                return new Vector2(Center.x + Side * 165 * (1 - fall), Lerp(-235, Center.y + (Crystal ? 50 : 19), fall));
            }
            var hover = Center + new Vector2(Side * (8 * Sin(d*6) * Exp(-3*d) + 6 * Sin(d*3.9f)),
                (Crystal ? 50 : 19) * Exp(-6.4f*d) * Cos(15*d) - 18*Sin(17*d)*Exp(-4.7f*d) - 8*Sin(4.3f*d));
            float f = Ease(1 + (t - Landing) / .685f);
            return Vector2.Lerp(hover, Target, f) + new Vector2(Side * 158, -200) * Sin(PI*f);
        }

        internal void Pose(float t)
        {
            Time = t;
            float d = Age = t - impact;
            float f = Flight = Ease(1 + (t - Landing) / .685f);
            Sprite.visible = d > -.5f;
            if (!Sprite.visible) return;
            Sprite.xy = Position(t);
            float angle = Crystal ? .06f : -.61f;
            angle += Side * (d < 0 ? -d*8.4f : .125f*Sin(13*d)*Exp(-4*d) + .07f*Sin(3*d));
            Sprite.rotation = Rad2Deg * (angle*(1-f) + Side*1.06f*Sin(PI*f));
            float size = d < 0 ? .68f + .42f*Pow(1+2*d,2.15f) : 1 + .107f*Exp(-6*d)*Cos(17*d) + .017f*Sin(5.2f*d);
            float dock = t - Landing;
            float bounce = dock > 0 ? .045f*Exp(-7*dock)*Sin(19*dock) : 0;
            Sprite.SetScale(Lerp(size, Dock.width / Sprite.width, Ease(f)) + bounce,
                Lerp(size, Dock.height / Sprite.height, Ease(f)) + bounce);
        }
    }

    // Two additive meshes for the entire drop, independent of the number of sparks.
    sealed class Lights : IMeshFactory
    {
        readonly GImage image;
        readonly Key[] keys;
        readonly bool front;
        VertexBuffer mesh;
        static readonly Vector2 White = new(.5f, .5f);

        internal Lights(GComponent parent, Key[] keys, bool front)
        {
            this.keys = keys;
            this.front = front;
            image = new GImage { texture = ChestEffects.Glow, touchable = false, blendMode = BlendMode.Add };
            image.size = parent.size;
            image.displayObject.graphics.meshFactory = this;
            parent.AddChild(image);
        }

        internal void Dirty() => image.displayObject.graphics.SetMeshDirty();

        public void OnPopulateMesh(VertexBuffer vb)
        {
            mesh = vb;
            foreach (Key k in keys)
            {
                if (k.Age < -.5f) continue;
                if (front) Highlights(k);
                else
                {
                    Trail(k);
                    Aura(k);
                    Impact(k);
                }
            }
            vb.AddTriangles();
            mesh = null;
        }

        // Use stable seeds so visual effects never advance the game's loot RNG.
        static float Noise(int seed)
        {
            uint x = unchecked((uint)seed * 2654435761u);
            x = unchecked((x ^ (x >> 16)) * 0x45d9f3bu);
            return ((x ^ (x >> 16)) & 65535) / 65535f;
        }

        void Light(Vector2 p, float w, float h, Color c, float alpha)
        {
            if (alpha <= .003f) return;
            c.a = Clamp01(alpha);
            mesh.AddQuad(new Rect(p.x-w,p.y-h,w*2,h*2), c, mesh.uvRect);
        }

        void Beam(Vector2 p, Vector2 q, float width, Color c, float alpha, float taper = 1, bool fadeEnd = false)
        {
            if (alpha <= .003f) return;
            Vector2 normal = Vector2.Perpendicular(q-p).normalized * (.5f*width);
            c.a = Clamp01(alpha);
            mesh.AddVert(p+normal,c,White);
            mesh.AddVert(p-normal,c,White);
            if (fadeEnd) c.a = 0;
            mesh.AddVert(q-normal*taper,c,White);
            mesh.AddVert(q+normal*taper,c,White);
        }

        void Star(Vector2 p, float size, Color c, float a, float rotation = 0)
        {
            if (a < .01f) return;
            Light(p,size*1.6f,size*1.6f,c,a*.83f);
            for (int i=0; i<4; i++)
                Beam(p,p+Dir(rotation+i*PI/2)*size,size*.19f,Color.white,a,0);
        }

        void Ring(Vector2 p, float r, float aspect, Color c, float a, float width, float rotation = 0)
        {
            if (a < .01f) return;
            Vector2 prev = p + new Vector2(r,0);
            for (int i=1; i<=80; i++)
            {
                float angle = PI*i/40;
                Vector2 next = p + new Vector2(Cos(angle)*r, Sin(angle)*r*aspect);
                Beam(prev,next,width,c,a);
                if (aspect == 1)
                {
                    Vector2 axis = Dir(angle+rotation);
                    if (i%10 == 0) Star(p+r*axis,9,c,a,PI/4);
                    else Beam(p+(r-9)*axis,p+(r-7)*axis,2,c,a*.7f);
                }
                prev = next;
            }
        }

        void Trail(Key k)
        {
            float d = k.Age, dock = k.Time-k.Landing;
            float a = d < .25f ? Ease((d+.46f)/.19f)*(1-Ease(d/.14f))
                : Ease((dock+.685f)/.24f)*(1-Ease((dock+.085f)/.16f));
            if (a <= 0) return;
            Vector2 prev = k.Sprite.xy;
            for (int i=1; i<=24; i++)
            {
                Vector2 p = k.Position(k.Time-i*.012f);
                float f = 1-i/25f, width = f*f*(d<.25f ? 1 : .62f);
                if (i%3==1) Light(p,108,108,k.Glow,.33f*a*f);
                Beam(prev,p,106*width,k.Glow,.32f*a);
                Beam(prev,p,48*width,k.Lit,.55f*a);
                Beam(prev,p,13*width,k.Hot,.95f*a);
                prev = p;
            }
        }

        void Aura(Key k)
        {
            float t = k.Time, d = k.Age;
            Vector2 ground = new(k.Center.x,542);
            float a = Ease((d+.42f)/.31f)*(1-Ease(k.Flight*1.65f));
            Light(ground,320,57,k.Glow,.8f*a);
            Light(ground,216,18,k.Lit,.96f*a);
            if (d < .21f) Light(ground-Vector2.up*210,124,427,k.Glow,.42f*a*(1-Ease(d/.20f)));
            if (d<0 || a<=0) return;
            Vector2 center = k.Sprite.xy;
            float strength = Ease(d/.22f)*(1-Ease(k.Flight*2.2f));
            float r = 194*Out(d/.43f)+6*Sin(3*d);
            Light(center,362,343,k.Glow,.65f*strength);
            Light(center,240,260,k.Lit,.53f*strength);
            for (int i=0; i<33; i++)
            {
                float angle = i*(2*PI/33)+.054f*t;
                Vector2 axis = Dir(angle);
                float len = (1.1f+.72f*Noise(i+19))*r;
                float width = 6+27*Noise(i+3);
                float intensity = strength*(.06f+.15f*Noise(i+29));
                Vector2 mid = center + axis*(len*.52f);
                Beam(mid,center,width*.52f,k.Lit,intensity,0);
                Beam(mid,center+axis*len,width*.52f,k.Lit,intensity,1.92f,true);
            }
            float rot = k.Side*(.19f*t+.52f*Out(d/.43f));
            Ring(center,r,1,k.Lit,strength*.86f,2,rot);
            for (int i=0; i<3; i++) Light(center+r*Dir(i*2*PI/3-d*1.6f*k.Side),24,24,k.Hot,strength);
            Ring(ground,144+7*Sin(d*4),.155f,k.Lit,strength,2.6f);
            Ring(ground,119,.155f,k.Hot,.72f*strength,1.5f);
            for (int i=0; i<58; i++)
            {
                int seed = i+(k.Crystal?201:1);
                float phase = Repeat(Noise(seed)+t*(Noise(seed+164)*.29f+.26f),1);
                float angle = Noise(seed+70)*PI*2;
                Vector2 p = ground + new Vector2((Noise(seed+135)*209+45)*Cos(angle+.42f*phase*k.Side),
                    -393*phase+35*Sin(angle+3*phase));
                float op = strength*Sin(PI*phase)*(.38f+.6f*Abs(Sin(5*t+i)));
                if (i%5==0) Star(p,4+Noise(seed+111)*7,k.Lit,op);
                else
                {
                    Light(p,12,12,k.Glow,.7f*op);
                    Beam(p,p+Vector2.up*5,3,k.Hot,op,0);
                }
            }
        }

        void Impact(Key k)
        {
            float d = k.Age;
            if (d < -.14f || d > 1.4f) return;
            if (k.Crystal)
            {
                float bolt = 1-Min(Ease((d+.08f)/.46f), Ease(Abs(d-.91f)/.155f));
                if (bolt>0)
                {
                    for (int side=-1; side<=1; side+=2)
                    {
                        var p = k.Sprite.xy + new Vector2(44,-200);
                        for (int j=1; j<=19; j++)
                        {
                            int seed = j+FloorToInt(k.Time*16)*47+side*23;
                            float b = j*PI/19;
                            var q = k.Sprite.xy + new Vector2(side*(143+Noise(seed)*66)*Sin(b)+44*Cos(b),
                                -200*Cos(b)+Noise(seed+55)*37);
                            Beam(p,q,14,k.Glow,bolt*.24f);
                            Beam(p,q,6,k.Lit,bolt*.62f);
                            Beam(p,q,2,k.Hot,bolt);
                            p=q;
                        }
                    }
                }
            }
            if (d<0) return;
            var ground = new Vector2(k.Center.x,542);
            float hot = 1-Ease(d/.25f);
            Light(ground,420,172,k.Glow,1-Ease(d/.47f));
            Light(ground,477,8,k.Hot,hot);
            Light(ground,320,62,k.Hot,hot);
            Light(ground-Vector2.up*135,242,339,k.Lit,hot);
            Ring(ground,12+Out(d/.55f)*330,.21f,k.Lit,1-Ease(d/.55f),6);
            for (int i=0; i<64; i++)
            {
                int seed = i+(k.Crystal?119:1);
                float angle = (Noise(seed)-.5f)*PI*1.1f;
                float speed = 380+650*Noise(seed+77);
                Vector2 p = ground + new Vector2(Sin(angle)*speed*(1-Exp(-2.7f*d))/2.7f,
                    -speed*Cos(angle)*d+(810+540*Noise(seed+90))*d*d*.5f);
                float alpha = (1-Ease(d/(.53f+.83f*Noise(seed+160))))*(1-Ease((p.y-ground.y)/54));
                Light(p,17,14,k.Glow,alpha);
                Beam(p,p+new Vector2(-Sin(angle),Cos(angle))*(6+hot*52),1+Noise(seed+130)*5,k.Hot,alpha,0);
            }
        }

        void Highlights(Key k)
        {
            float d = k.Age, dock = k.Time-k.Landing;
            if (dock >= 0)
            {
                float a = 1-Ease(dock/.56f);
                Light(k.Target,110,94,k.Lit,a);
                Ring(k.Target,27+Out(dock/.37f)*33,.98f,k.Lit,a,2);
                Star(k.Target+new Vector2(13,-19),14,k.Hot,1-Ease(Abs(dock-.57f)/.3f));
                return;
            }
            if (d<0) return;
            var x = Dir(k.Sprite.rotation*Deg2Rad)*k.Sprite.scaleX;
            var y = Vector2.Perpendicular(x);
            Vector2 p = k.Sprite.xy;
            float phase = Min(Abs(d-.33f),Abs(d-1.34f));
            float a1 = 1-Ease(phase/.32f);
            Star(p+x*48-y*140,50*a1,k.Lit,a1,k.Time*.85f);
            float a2 = 1-Ease(Abs(d-.83f)/.34f);
            Star(p-x*48+y*84,37*a2,k.Hot,a2,1.1f+k.Time*.85f);
            if (k.Crystal) Light(p+x*51-y*113,93*k.Sprite.scaleX,90*k.Sprite.scaleX,k.Glow,.36f);
        }
    }
}
