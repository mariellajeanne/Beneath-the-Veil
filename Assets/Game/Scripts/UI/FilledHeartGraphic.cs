using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>Fills the exact HP outline in the same top-down coordinates.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FilledHeartGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            void Vertex(Vector2 p) => mesh.AddVert(
                new Vector3(rect.xMin + p.x * rect.width, rect.yMax - p.y * rect.height), color, Vector2.zero);
            Vertex(new Vector2(.5f, .43f));
            Vector2[] outline = InterfaceElements.HeartPoints;
            for (int i = 0; i < outline.Length; i++) Vertex(outline[i]);
            for (int i = 0; i < outline.Length - 1; i++) mesh.AddTriangle(0, i + 1, i + 2);
        }
    }
}
