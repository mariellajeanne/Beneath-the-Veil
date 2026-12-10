using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// a bottom-up progress fill that keeps the exact silhouette of a 9-sliced rounded keycap.
    /// The host Image stays <see cref="Image.Type.Sliced"/> (so corners match the keycap's outline) and this effect
    /// cuts its mesh at <c>fillAmount</c> of the height, re-mapping UVs, instead of a stretched Filled image.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public class RoundedFill : BaseMeshEffect
    {
        private static readonly List<UIVertex> stream = new List<UIVertex>();
        /// <summary>fill left to right instead of bottom-up (same exact rounded silhouette).</summary>
        public bool Horizontal;

        /// <summary>Turns <paramref name="image"/> into a silhouette-matching vertical fill (amount = image.fillAmount).</summary>
        public static Image Apply(Image image, Sprite sprite, float pixelsPerUnitMultiplier = 1f)
        {
            image.sprite = sprite; image.type = Image.Type.Sliced; image.fillCenter = true;
            image.pixelsPerUnitMultiplier = pixelsPerUnitMultiplier;
            if (image.GetComponent<RoundedFill>() == null) image.gameObject.AddComponent<RoundedFill>();
            return image;
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            var image = (Image)graphic;
            var rect = image.rectTransform.rect;
            int axis = Horizontal ? 0 : 1;
            float cut = Horizontal ? rect.xMin + rect.width * Mathf.Clamp01(image.fillAmount) : rect.yMin + rect.height * Mathf.Clamp01(image.fillAmount);
            stream.Clear(); vh.GetUIVertexStream(stream);
            for (int t = 0; t + 2 < stream.Count; t += 3)
            {
                // Each triangle belongs to an axis-aligned quad: its vertices sit at the quad's low or high edge.
                float low = Mathf.Min(stream[t].position[axis], Mathf.Min(stream[t + 1].position[axis], stream[t + 2].position[axis]));
                float high = Mathf.Max(stream[t].position[axis], Mathf.Max(stream[t + 1].position[axis], stream[t + 2].position[axis]));
                if (cut >= high) continue;
                float uvLow = 0, uvHigh = 0;
                for (int k = 0; k < 3; k++)
                {
                    var v = stream[t + k];
                    if (Mathf.Approximately(v.position[axis], low)) uvLow = v.uv0[axis]; else uvHigh = v.uv0[axis];
                }
                for (int k = 0; k < 3; k++)
                {
                    var v = stream[t + k];
                    if (cut <= low) { v.position[axis] = low; v.color.a = 0; }
                    else if (v.position[axis] > cut)
                    {
                        v.position[axis] = cut;
                        var uv = v.uv0; uv[axis] = Mathf.Lerp(uvLow, uvHigh, (cut - low) / Mathf.Max(.0001f, high - low)); v.uv0 = uv;
                    }
                    stream[t + k] = v;
                }
            }
            vh.Clear(); vh.AddUIVertexTriangleStream(stream);
        }
    }
}
