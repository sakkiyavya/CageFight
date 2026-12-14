using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Draws the aim vignette and the short scene refraction on the battle camera only.</summary>
public sealed class MeteorScreenFeature : ScriptableRendererFeature
{
    internal const float ImpactDuration = .64f;
    [SerializeField] Shader screenShader;

    static Camera aimCamera, impactCamera;
    static GameplaySpellBar aimOwner;
    static MeteorSpell impactOwner;
    static SpellRangeGeometry aimArea;
    static Vector3 impactCenter;
    static float impactRadius, impactStart;
    Material material;
    ScreenPass aimPass, impactPass;

    internal static void ShowAim(Camera camera, GameplaySpellBar owner, SpellRangeGeometry area)
    {
        aimCamera = camera;
        aimOwner = owner;
        aimArea = area;
    }

    internal static void ClearAim(GameplaySpellBar owner)
    {
        if (aimOwner != owner) return;
        aimCamera = null;
        aimOwner = null;
    }

    internal static void ShowImpact(Camera camera, MeteorSpell owner, Vector3 center, float radius)
    {
        impactCamera = camera;
        impactOwner = owner;
        impactCenter = center;
        impactRadius = radius;
        impactStart = Time.unscaledTime;
    }

    internal static void ClearImpact(MeteorSpell owner)
    {
        if (impactOwner != owner) return;
        impactCamera = null;
        impactOwner = null;
    }

    public override void Create()
    {
        CoreUtils.Destroy(material);
        if (!screenShader) return;
        material = CoreUtils.CreateEngineMaterial(screenShader);
        aimPass = new ScreenPass(material, false);
        impactPass = new ScreenPass(material, true);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        Camera camera = renderingData.cameraData.camera;
        if (!material || camera.cameraType != CameraType.Game) return;
        if (aimCamera == camera && aimOwner) renderer.EnqueuePass(aimPass);
        if (impactCamera == camera && impactOwner && Time.unscaledTime - impactStart < ImpactDuration)
            renderer.EnqueuePass(impactPass);
    }

    protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

    sealed class ScreenPass : ScriptableRenderPass
    {
        static readonly int SceneCopy = Shader.PropertyToID("_MeteorSceneCopy");
        static readonly int Focus = Shader.PropertyToID("_Focus");
        static readonly int Shock = Shader.PropertyToID("_Shock");
        readonly Material material;
        readonly bool impact;

        internal ScreenPass(Material material, bool impact)
        {
            this.material = material;
            this.impact = impact;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            if (impact) ConfigureInput(ScriptableRenderPassInput.Color);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            var data = renderingData.cameraData;
            Camera camera = data.camera;
            var target = data.renderer.cameraColorTargetHandle.nameID;
            var cmd = CommandBufferPool.Get(impact ? "Meteor refraction" : "Meteor aim shade");
            if (impact)
            {
                Vector3 point = camera.WorldToViewportPoint(impactCenter);
                Vector3 rim = camera.WorldToViewportPoint(impactCenter + Vector3.right * impactRadius);
                material.SetVector(Shock, new Vector4(point.x, point.y, Time.unscaledTime - impactStart,
                    Mathf.Max(.27f, Mathf.Abs(rim.x - point.x) * camera.aspect * 1.32f)));
                var descriptor = data.cameraTargetDescriptor;
                descriptor.depthBufferBits = 0;
                descriptor.msaaSamples = 1;
                cmd.GetTemporaryRT(SceneCopy, descriptor, FilterMode.Bilinear);
                cmd.Blit(target, SceneCopy);
                cmd.Blit(SceneCopy, target, material, 1);
                cmd.ReleaseTemporaryRT(SceneCopy);
            }
            else
            {
                Vector3 point = camera.WorldToViewportPoint(aimArea.center);
                Vector3 rim = camera.WorldToViewportPoint(aimArea.center + (Vector3)aimArea.radii);
                material.SetVector(Focus, new Vector4(point.x, point.y,
                    Mathf.Abs(rim.x - point.x), Mathf.Abs(rim.y - point.y)));
                CoreUtils.SetRenderTarget(cmd, data.renderer.cameraColorTargetHandle);
                // Blitter supplies a triangle mesh on GLES2, where vertex IDs are unavailable.
                Blitter.BlitTexture(cmd, new Vector4(1, 1, 0, 0), material, 0);
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }
}
