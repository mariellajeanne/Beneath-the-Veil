using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace BeneathTheVeil.Presentation
{
    /// <summary>
    /// Post-elevator dizziness: a full-screen pass on the world camera that bends the rendered image with slow,
    /// overlapping horizontal and vertical waves, as if seen through gently rippling water. It runs before
    /// post-processing and only while <see cref="Strength"/> is above zero; the HUD is a screen-space overlay
    /// canvas drawn afterwards, so interface text is never distorted.
    /// </summary>
    public class NauseaRippleFeature : ScriptableRendererFeature
    {
        /// <summary>Current ripple strength (0 = off, 1 = full arrival strength), set by the arrival effect.</summary>
        public static float Strength;

        private static readonly int StrengthId = Shader.PropertyToID("_RippleStrength");
        private static readonly int TimeId = Shader.PropertyToID("_RippleTime");

        [SerializeField] private Material material;
        private RipplePass pass;

        public Material Material { get => material; set => material = value; }

        public override void Create()
        {
            pass = new RipplePass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (material == null || Strength <= .001f || renderingData.cameraData.cameraType != CameraType.Game) return;
            material.SetFloat(StrengthId, Mathf.Clamp01(Strength));
            material.SetFloat(TimeId, Time.unscaledTime);
            pass.Material = material;
            renderer.EnqueuePass(pass);
        }

        private sealed class RipplePass : ScriptableRenderPass
        {
            public Material Material;

            public RipplePass() { requiresIntermediateTexture = true; }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (Material == null || resources.isActiveTargetBackBuffer) return;
                TextureHandle source = resources.activeColorTexture;
                TextureDesc desc = renderGraph.GetTextureDesc(source);
                desc.name = "_NauseaRipple";
                desc.clearBuffer = false;
                TextureHandle destination = renderGraph.CreateTexture(desc);
                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, destination, Material, 0), "Nausea Ripple");
                resources.cameraColor = destination;
            }
        }
    }
}
