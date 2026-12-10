using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace BeneathTheVeil.Presentation
{
    /// <summary>
    /// the guided tutorial's highlight for a physical objective. A thin bright golden line traces the
    /// object's visible silhouette and a soft glow fades outward from it. It is computed on screen from the object's own
    /// rendered pixels, so it follows its exact shape from every viewing angle, never covers the object itself, and
    /// adds no light to the scene. It runs on the player's camera only while <see cref="Strength"/> is above zero.
    /// </summary>
    public class GuideSilhouetteFeature : ScriptableRendererFeature
    {
        /// <summary>The renderers outlined together (one objective).</summary>
        public static readonly List<Renderer> Targets = new List<Renderer>();
        /// <summary>0 = off, 1 = full (the tutorial fades and breathes it).</summary>
        public static float Strength;
        /// <summary>Warm gold, matching the tutorial's markers.</summary>
        public static Color GlowColor = new Color32(255, 214, 102, 255);
        /// <summary>The camera that draws it (the player's view); others never do.</summary>
        public static Camera TargetCamera;
        /// <summary>Checks: the last frame the pass was recorded.</summary>
        public static int LastRecordedFrame { get; private set; } = -1;

        public const string ShaderName = "Hidden/BeneathTheVeil/GuideSilhouette";
        private Material material;
        private SilhouettePass pass;

        public override void Create()
        {
            pass = new SilhouettePass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (Strength <= .001f || Targets.Count == 0) return;
            var camera = renderingData.cameraData.camera;
            if (renderingData.cameraData.cameraType != CameraType.Game || camera == null || camera != TargetCamera) return;
            if (material == null)
            {
                var shader = Shader.Find(ShaderName);
                if (shader == null) return;
                material = CoreUtils.CreateEngineMaterial(shader);
            }
            pass.Material = material;
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            material = null;
        }

        private sealed class SilhouettePass : ScriptableRenderPass
        {
            public Material Material;

            private static readonly int BlitTextureId = Shader.PropertyToID("_BlitTexture");
            private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int BlurStepId = Shader.PropertyToID("_GuideBlurStep");
            private static readonly int MaskId = Shader.PropertyToID("_GuideMask");
            private static readonly int GlowId = Shader.PropertyToID("_GuideGlow");
            private static readonly int TexelId = Shader.PropertyToID("_GuideTexel");
            private static readonly int ColorId = Shader.PropertyToID("_GuideColor");
            private const int MaskPass = 0, BlurPass = 1, CompositePass = 2;

            private readonly List<(Renderer renderer, int submesh)> draws = new List<(Renderer, int)>();

            private sealed class MaskData { public Material material; public List<(Renderer renderer, int submesh)> draws; }
            private sealed class FullscreenData
            {
                public Material material; public int pass;
                public TextureHandle source, mask, glow;
                public Vector4 step, texel; public Color color;
                public MaterialPropertyBlock properties;
            }

            private readonly MaterialPropertyBlock[] blocks = { new MaterialPropertyBlock(), new MaterialPropertyBlock(), new MaterialPropertyBlock() };

            public SilhouettePass() { requiresIntermediateTexture = true; }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var cameraData = frameData.Get<UniversalCameraData>();
                if (Material == null || resources.isActiveTargetBackBuffer) return;
                draws.Clear();
                foreach (var r in Targets)
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    int count = Mathf.Max(1, r.sharedMaterials.Length);
                    for (int i = 0; i < count; i++) draws.Add((r, i));
                }
                if (draws.Count == 0) return;
                LastRecordedFrame = Time.frameCount;

                // The mask shares the scene's depth buffer for occlusion, so it takes its exact size (render scale included).
                var depthDesc = renderGraph.GetTextureDesc(resources.activeDepthTexture);
                if (depthDesc.msaaSamples != MSAASamples.None) return; // the project renders without MSAA
                var target = cameraData.cameraTargetDescriptor;
                int width = Mathf.Max(1, depthDesc.width > 0 ? depthDesc.width : target.width), height = Mathf.Max(1, depthDesc.height > 0 ? depthDesc.height : target.height);
                var maskDesc = new TextureDesc(width, height)
                {
                    name = "_GuideSilhouetteMask", format = GraphicsFormat.R8_UNorm, clearBuffer = true, clearColor = Color.clear,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                TextureHandle mask = renderGraph.CreateTexture(maskDesc);
                using (var builder = renderGraph.AddRasterRenderPass<MaskData>("Guide Silhouette Mask", out var data))
                {
                    data.material = Material; data.draws = draws;
                    builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc((MaskData d, RasterGraphContext context) =>
                    {
                        foreach (var (renderer, submesh) in d.draws)
                            if (renderer != null) context.cmd.DrawRenderer(renderer, d.material, submesh, MaskPass);
                    });
                }

                // Feathered glow: the mask blurred at half resolution, so its reach scales with the screen.
                int halfW = Mathf.Max(1, width / 2), halfH = Mathf.Max(1, height / 2);
                var halfDesc = new TextureDesc(halfW, halfH)
                {
                    name = "_GuideSilhouetteGlowA", format = GraphicsFormat.R8_UNorm, clearBuffer = false,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                TextureHandle glowA = renderGraph.CreateTexture(halfDesc);
                halfDesc.name = "_GuideSilhouetteGlowB";
                TextureHandle glowB = renderGraph.CreateTexture(halfDesc);
                const float tap = 1.9f;
                Fullscreen(renderGraph, "Guide Silhouette Blur H", mask, glowA, BlurPass, blocks[0], new Vector4(tap / halfW, 0, 0, 0));
                Fullscreen(renderGraph, "Guide Silhouette Blur V", glowA, glowB, BlurPass, blocks[1], new Vector4(0, tap / halfH, 0, 0));

                TextureHandle source = resources.activeColorTexture;
                TextureDesc colorDesc = renderGraph.GetTextureDesc(source);
                colorDesc.name = "_GuideSilhouetteColor";
                colorDesc.clearBuffer = false;
                TextureHandle destination = renderGraph.CreateTexture(colorDesc);
                // A line about two pixels wide at 1080p, proportionally thicker on larger screens.
                float radius = Mathf.Max(1.5f, 2f * height / 1080f);
                using (var builder = renderGraph.AddRasterRenderPass<FullscreenData>("Guide Silhouette Composite", out var data))
                {
                    data.material = Material; data.pass = CompositePass; data.properties = blocks[2];
                    data.source = source; data.mask = mask; data.glow = glowB;
                    data.texel = new Vector4(1f / width, 1f / height, radius, 0);
                    var color = GlowColor.linear; color.a = Mathf.Clamp01(Strength);
                    data.color = color;
                    builder.UseTexture(source); builder.UseTexture(mask); builder.UseTexture(glowB);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);
                    builder.SetRenderFunc((FullscreenData d, RasterGraphContext context) =>
                    {
                        var p = d.properties; p.Clear();
                        p.SetTexture(BlitTextureId, (Texture)(RTHandle)d.source);
                        p.SetTexture(MaskId, (Texture)(RTHandle)d.mask);
                        p.SetTexture(GlowId, (Texture)(RTHandle)d.glow);
                        p.SetVector(BlitScaleBiasId, new Vector4(1, 1, 0, 0));
                        p.SetVector(TexelId, d.texel);
                        p.SetVector(ColorId, d.color);
                        context.cmd.DrawProcedural(Matrix4x4.identity, d.material, d.pass, MeshTopology.Triangles, 3, 1, p);
                    });
                }
                resources.cameraColor = destination;
            }

            private void Fullscreen(RenderGraph renderGraph, string name, TextureHandle source, TextureHandle destination, int shaderPass, MaterialPropertyBlock block, Vector4 step)
            {
                using (var builder = renderGraph.AddRasterRenderPass<FullscreenData>(name, out var data))
                {
                    data.material = Material; data.pass = shaderPass; data.properties = block;
                    data.source = source; data.step = step;
                    builder.UseTexture(source);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);
                    builder.SetRenderFunc((FullscreenData d, RasterGraphContext context) =>
                    {
                        var p = d.properties; p.Clear();
                        p.SetTexture(BlitTextureId, (Texture)(RTHandle)d.source);
                        p.SetVector(BlitScaleBiasId, new Vector4(1, 1, 0, 0));
                        p.SetVector(BlurStepId, d.step);
                        context.cmd.DrawProcedural(Matrix4x4.identity, d.material, d.pass, MeshTopology.Triangles, 3, 1, p);
                    });
                }
            }
        }
    }
}
