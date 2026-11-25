using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Storypinner.Rendering
{
    // urp renderer feature that draws the volumetric fog (VolumetricFog.shader) over the image,
    // before the transparent stuff, so it doesnt cover the cards and the ui (and bloom still catches the moon rays)
    // the pass asks for all global textures (the moon shadow map) and the camera depth
    // so render graph keeps them alive until here
    public class VolumetricFogFeature : ScriptableRendererFeature
    {
        public Material material;
        public RenderPassEvent passEvent = RenderPassEvent.BeforeRenderingTransparents; // before cards and ui so the fog isnt drawn over them

        FogPass pass;

        public override void Create()
        {
            pass = new FogPass { renderPassEvent = passEvent };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (material == null)
                return;
            // not on the quest: a full screen raymarch plus a depth copy per eye made it laggy
            if (Application.isMobilePlatform)
                return;
            var type = renderingData.cameraData.cameraType;
            if (type == CameraType.Preview || type == CameraType.Reflection)
                return;
            pass.material = material;
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(pass);
        }

        class FogPass : ScriptableRenderPass
        {
            public Material material;

            class PassData
            {
                public Material material;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                using var builder = renderGraph.AddRasterRenderPass<PassData>("Storypinner Volumetric Fog", out var data);
                data.material = material;
                builder.UseAllGlobalTextures(true);
                if (resources.cameraDepthTexture.IsValid())
                    builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (PassData d, RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd, new Vector4(1f, 1f, 0f, 0f), d.material, 0));
            }
        }
    }
}
