using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Composite the mage's refraction and time stop onto the world camera after sprites.</summary>
public sealed class DarkMageScreenFeature : ScriptableRendererFeature
{
    private ScreenPass pass;
    public override void Create() => pass = new ScreenPass();
    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        var camera = renderingData.cameraData.camera;
        if (DarkMageVisuals.Active.Count == 0 || camera.cameraType != CameraType.Game || camera != Camera.main)
            return;
        foreach (var mage in DarkMageVisuals.Active)
        {
            if (!VisibleLayer(camera, mage) || !mage.HasScreenEffect)
                continue;
            renderer.EnqueuePass(pass);
            break;
        }
    }

    private static bool VisibleLayer(Camera camera, DarkMageVisuals mage) => mage && (camera.cullingMask & (1 << mage.gameObject.layer)) != 0;
    private sealed class ScreenPass : ScriptableRenderPass
    {
        private static readonly int Scratch = Shader.PropertyToID("_DarkMageSceneCopy");
        internal ScreenPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Color);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            var data = renderingData.cameraData;
            var descriptor = data.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            var target = data.renderer.cameraColorTargetHandle.nameID;
            var cmd = CommandBufferPool.Get("Dark Mage Time Glass");
            cmd.GetTemporaryRT(Scratch, descriptor, FilterMode.Bilinear);
            // A second mage's local colour grading must not recolour a running time stop.
            for (int clockPass = 0; clockPass < 2; clockPass++)
            {
                foreach (var mage in DarkMageVisuals.Active)
                {
                    if (!VisibleLayer(data.camera, mage) || !mage.HasScreenEffect || mage.ClockActive != (clockPass == 1))
                        continue;
                    cmd.Blit(target, Scratch, mage.ScreenMaterial(data.camera));
                    cmd.Blit(Scratch, target);
                }
            }

            cmd.ReleaseTemporaryRT(Scratch);
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }
}
