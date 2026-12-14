using UnityEngine;
using static SpellVfxMesh;

public sealed class MeteorFallVisual : MonoBehaviour, IGroundImpactVisual
{
    public float AftermathDuration => 1.12f;

    [SerializeField] Texture2D flightAtlas;
    [SerializeField] Material effectMaterial;
    [SerializeField] AudioClip impactSound, approachSound;

    static readonly Color Amber = new Color(1f, .32f, .045f);
    static readonly Color Hot = new Color(1f, .87f, .44f);
    const int WakeSteps = 28;
    SpellVfxMesh paint, glowMesh;
    Vector3 forward, across;
    float entryDistance;
    const float HullWidth = 1.04f;
    const float HullHeight = .43f;

    void Awake()
    {
        paint = new SpellVfxMesh(transform, effectMaterial, null, 6, initialCapacity: 720);
        glowMesh = new SpellVfxMesh(transform, effectMaterial, null, 7, initialCapacity: 400);
        var properties = new MaterialPropertyBlock();
        properties.SetTexture("_MainTex", flightAtlas);
        paint.SetProperties(properties);
    }

    static float Ease(float from, float to, float value)
        => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

    // Solve the approach once per cast. The nose starts beyond the left edge,
    // already moving, and stays on a single line in world space until contact.
    void BeginApproach(float radius)
    {
        Vector3 landing = transform.position;
        Camera camera = Camera.main;
        Vector3 edge = landing + new Vector3(-2.4f, .95f) * radius;
        if (camera && camera.orthographic)
        {
            float depth = camera.WorldToViewportPoint(landing).z;
            Vector3 topLeft = camera.ViewportToWorldPoint(new Vector3(0f, .86f, depth));
            float run = Mathf.Max(radius * .4f, landing.x - topLeft.x);
            float rise = Mathf.Clamp(run * .40f, 0f, Mathf.Max(0f, topLeft.y - landing.y));
            edge = landing + new Vector3(-run, rise);
        }
        forward = (landing - edge).normalized;
        across = new Vector3(-forward.y, forward.x);
        entryDistance = Vector3.Distance(edge, landing) + radius * 2.1f;
        if (approachSound && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(approachSound, 40, transform, .66f);
    }

    public void Flight(float progress, int direction, float radius)
    {
        if (entryDistance <= 0f) BeginApproach(radius);
        paint.Begin();
        glowMesh.Begin();
        // Nonzero entry velocity, continuous acceleration all the way to the target.
        float travel = progress * (.78f + .22f * progress);
        Vector3 tip = transform.position - forward * (entryDistance * (1f - travel));
        DrawWake(tip, radius, progress, 0f);
        DrawCore(tip, radius, float.NegativeInfinity, Color.white);
        DrawBow(tip, radius, progress, 1f);
        paint.Submit();
        glowMesh.Submit();
    }

    void DrawBow(Vector3 tip, float radius, float flight, float opacity)
    {
        // The pressure flare crosses the frame before the leading face of the rock.
        float lead = Mathf.Lerp(.49f,.075f,Ease(.45f,.96f,flight));
        Vector3 glint = tip + forward * (radius * lead);
        glowMesh.FeatheredStrip(tip, glint, radius*.048f, radius*.005f, Alpha(Amber,.92f*opacity));
        glowMesh.Strip(tip, glint, radius*.012f, 0f, Alpha(Hot,opacity), Alpha(Hot,.21f*opacity));
    }

    public void PlayImpact()
    {
        if (impactSound && AudioManager.Instance)
            AudioManager.Instance.PlayEffectClip(impactSound, 32, transform, .98f);
        Camera camera = Camera.main;
        if (camera && camera.TryGetComponent<EngineerCameraFollow>(out var follow) && follow.isActiveAndEnabled)
            follow.KickOnImpact();
    }

    public void Land(float age, int direction, float radius)
    {
        paint.Begin();
        glowMesh.Begin();
        Vector3 ground = transform.position;
        // Carry the last flight velocity into a short braking stroke. The core
        // does not park on the contact point while the tail catches up.
        float drive = 1f - Mathf.Exp(-age * 15f);
        float settle = Ease(.12f, .64f, age);
        Vector3 tip = ground + forward * (radius * .43f * drive)
            - Vector3.up * (radius * (.13f * drive + .37f * settle));
        if (age < .39f) DrawWake(tip, radius, 1f, age);
        if (age < .70f)
        {
            Color charred = Color.Lerp(Color.white, new Color(.46f,.32f,.26f), Ease(.09f,.58f,age));
            DrawCore(tip, radius, ground.y, charred);
        }
        if (age < .13f)
        {
            float flash = 1f - Ease(0f,.13f,age);
            glowMesh.Glow(ground + Vector3.up * .07f * radius, radius*.38f*flash, radius*.26f*flash, Alpha(Hot, flash*.90f));
        }
        FireFront(ground, radius, age, 1f);
        FireFront(ground, radius, age, -1f);
        Ejecta(ground, radius, age);
        paint.Submit();
        glowMesh.Submit();
    }

    void DrawCore(Vector3 tip, float radius, float soil, Color tint)
    {
        float width = radius * HullWidth, height = radius * HullHeight;
        Vector3 rear = tip - forward * width;
        Vector3 baseLeft = rear - across * (.5f * height);
        Vector3 span = across * height;
        if (float.IsNegativeInfinity(soil))
        {
            Vector3 baseRight = baseLeft + forward * width;
            paint.TexturedQuad(baseLeft, baseLeft+span, baseRight+span, baseRight, 0,.5f,.5f,1,tint);
            return;
        }

        // Clip each column against the ground in world space. Its UVs stay
        // attached to the rock so the buried leading edge never stretches.
        const int columns = 16;
        Vector3 left = baseLeft;
        float cutLeft = Mathf.Clamp01((soil - left.y) / span.y);
        for (int i = 1; i <= columns; i++)
        {
            float u = i / (float)columns;
            Vector3 right = baseLeft + forward * (width * u);
            float cutRight = Mathf.Clamp01((soil - right.y) / span.y);
            if (cutLeft < 1f || cutRight < 1f)
                paint.TexturedQuad(left+span*cutLeft,left+span,right+span,right+span*cutRight,
                    .5f*(i-1)/columns,.5f*u,.5f+.5f*cutLeft,1,tint,.5f+.5f*cutRight);
            left = right;
            cutLeft = cutRight;
        }
    }

    void DrawWake(Vector3 tip, float radius, float flight, float age)
    {
        float clock = flight * .82f + age;
        float fade = 1f - Ease(.22f,.39f,age);
        float length = Mathf.Lerp(2.28f,2.78f,flight);
        // Anchor inside the broad rear of the core. After contact hot material
        // keeps streaming down the old path; only material at the nose turns up.
        Vector3 nozzle = tip - forward * (radius * .67f * Mathf.Exp(-age*8f));
        if (age > 0f) nozzle.y = Mathf.Max(nozzle.y, transform.position.y+.025f*radius);
        float catchup = age * 3.4f;
        Vector3 lower=default, upper=default;
        for (int j=0; j<=WakeSteps; j++)
        {
            float u = j / (float)WakeSteps;
            float q = catchup - u;
            float lag = Mathf.Max(0f,-q);
            float turn = Mathf.Max(0f,q);
            Vector3 path = -forward * (length*lag);
            Vector3 tangent = -forward;
            if (turn > 0f)
            {
                // An initially forward jet rises, crests, then curls back.
                float angle = turn * 3.85f;
                path = forward * (.26f*turn) + Vector3.right*(.60f*Mathf.Sin(angle))
                    + Vector3.up*(.40f*(1f-Mathf.Cos(angle)));
                tangent = -(forward*.26f + Vector3.right*(2.31f*Mathf.Cos(angle))
                    + Vector3.up*(1.54f*Mathf.Sin(angle))).normalized;
            }
            float wobble = u * (.038f*Mathf.Sin(10f*u-clock*16f)+.013f*Mathf.Sin(23f*u-clock*30f));
            Vector3 center = nozzle + radius*(path + across*wobble);
            Vector3 normal = new Vector3(tangent.y,-tangent.x);
            float half = radius * Mathf.Lerp(.235f,.090f,u) * (1f+.13f*Mathf.Sin(14f*u-clock*20f));
            Vector3 lo=center-normal*half, hi=center+normal*half;
            if (j>0)
                paint.TexturedQuad(lo,hi,upper,lower,1f-.5f*u,1f-.5f*(j-1)/WakeSteps,.5f,1f,Alpha(Color.white,fade));
            lower=lo;
            upper=hi;
        }
        // Cinders peel from the flanks and lag behind the faster head.
        float sparkFade = fade*(1f-Ease(0f,.18f,age));
        for (int i=0; i<10; i++)
        {
            float t = Mathf.Repeat(clock*(1.3f+.08f*(i%4))+i*.618034f,1f);
            float side = (i&1)==0 ? 1f : -1f;
            Vector3 p = nozzle + radius*(-forward*(.12f+2.56f*t) + across*(side*(.12f+.20f*t)+.045f*Mathf.Sin(8f*t+i)));
            float alpha = sparkFade * Ease(0f,.12f,t)*(1f-Ease(.62f,1f,t));
            glowMesh.Strip(p-forward*(radius*(.05f+.22f*t)),p,0f,radius*(.006f+.005f*(i%3)),
                Alpha(Amber,0f),Alpha(Hot,alpha));
        }
    }

    // Each drawn crest moves across the battle plane and burns out behind its front.
    void FireFront(Vector3 ground, float radius, float age, float side)
    {
        // A broad leading breaker has two smaller tongues peeling off its back.
        // Stagger the backwash so both sides have different silhouettes.
        for (int i=0; i<3; i++)
        {
            bool forward=side>0f;
            float delay=(forward?.015f:.045f)+i*(forward?.045f:.062f);
            float t=(age-delay)/((forward?.64f:.52f)-.045f*i);
            if (t<=0f || t>=1f) continue;
            float reach=1f-Mathf.Pow(1f-t,2.2f);
            float distance=(forward?1.06f:.90f)*(1f-.105f*i);
            float height=radius*(forward?.37f:.23f)*(1f-.21f*i)*Ease(0f,.13f,t)*(1f-Ease(.31f,1f,t));
            float width=radius*(.31f+.39f*Mathf.Sin(t*Mathf.PI))*(1f-.21f*i);
            float lane=i==1?.14f:(i==2?-.14f:0);
            Vector3 front=ground+radius*new Vector3(side*(.03f+reach*distance),lane*reach);
            const int columns=8;
            for (int j=0;j<columns;j++)
            {
                float u0=j/(float)columns, u1=(j+1)/(float)columns;
                Vector3 low0=front+Vector3.right*(side*width*(u0-.91f));
                Vector3 low1=front+Vector3.right*(side*width*(u1-.91f));
                Vector3 high0=low0+CrestOffset(u0,t,height,width,side,i);
                Vector3 high1=low1+CrestOffset(u1,t,height,width,side,i);
                paint.TexturedQuad(low0,high0,high1,low1,.5f*u0,.5f*u1,0,.5f,
                    Alpha(Color.white,1f-Ease(.59f,1f,t)));
            }
        }
    }

    static Vector3 CrestOffset(float u,float t,float height,float width,float side,int tongue)
    {
        float billow=1f+.29f*Mathf.Sin(5.1f*u-6f*t+tongue*1.8f);
        return new Vector3(side*width*(.26f*t+.10f*Mathf.Sin(6f*u-4f*t)),height*billow);
    }

    void Ejecta(Vector3 ground,float radius,float age)
    {
        for (int i=0;i<13;i++)
        {
            float t = (age-.012f*(i%5))/(.43f+.069f*(i%8));
            if(t<0f || t>=1f) continue;
            float lane=Mathf.Repeat(i*.618034f,1f);
            float travel=(i%6==0?-.48f:1f)*(.23f+.92f*lane);
            Vector3 p=ground + radius*new Vector3(.04f+travel*t,4f*t*(1f-t)*(.12f+.46f*Mathf.Repeat(i*.381f+.3f,1f)));
            float size=radius*(.028f+.058f*Mathf.Repeat(i*.734f,1f))*(1f-Ease(.77f,1f,t));
            Vector3 x=Dir(i*2.31f+t*(3.7f+lane*4f))*size;
            Vector3 y=new Vector3(-x.y,x.x)*(.55f+.22f*lane);
            paint.TexturedQuad(p-x-y,p-x+y,p+x+y,p+x-y,.5f,1f,0,.5f,Color.white);
            if(i%3==1 && t<.72f)
            {
                Vector3 motion=new Vector3(travel,4f*(1f-2f*t)*(.12f+.46f*Mathf.Repeat(i*.381f+.3f,1f)));
                glowMesh.Strip(p-motion*radius*.047f,p,0f,size*.14f,Alpha(Amber,0),Alpha(Hot,.83f*(1f-t)));
            }
        }
    }

    public void Hide()
    {
        entryDistance = 0f;
        paint.Hide();
        glowMesh.Hide();
    }
    void OnDestroy() { paint?.Dispose(); glowMesh?.Dispose(); }
}
