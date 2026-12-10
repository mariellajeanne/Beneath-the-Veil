using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Subtle top-to-bottom tint for a UI graphic's own mesh (works with sliced rounded sprites): each vertex colour
    /// is multiplied by the colour interpolated at its height. Used by the tutorial marker's gold panel.
    /// </summary>
    public sealed class VerticalGradient : BaseMeshEffect
    {
        public Color Top = Color.white, Bottom = Color.white;

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;
            var vertex = new UIVertex();
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < vh.currentVertCount; i++) { vh.PopulateUIVertex(ref vertex, i); min = Mathf.Min(min, vertex.position.y); max = Mathf.Max(max, vertex.position.y); }
            float range = Mathf.Max(.0001f, max - min);
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vertex, i);
                Color tint = Color.Lerp(Bottom, Top, (vertex.position.y - min) / range);
                vertex.color = (Color)vertex.color * tint;
                vh.SetUIVertex(vertex, i);
            }
        }
    }
}
