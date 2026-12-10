using TMPro;
using UnityEngine;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Sweeps one dawn gradient (yellow, orange, pink, violet) across the whole title block rather
    /// than per glyph, and re-applies it whenever TextMeshPro regenerates the mesh (resolution
    /// changes, font atlas updates). Fade the title through a CanvasGroup, not its colour.
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public class TitleGradient : MonoBehaviour
    {
        private static readonly Color32[] Stops =
        {
            new Color32(255, 238, 176, 255), // clarity yellow
            new Color32(255, 194, 146, 255), // hope orange
            new Color32(248, 164, 206, 255), // discovery pink
            new Color32(196, 164, 255, 255), // dream violet
        };

        private TMP_Text text;
        private bool applying;

        private void OnEnable()
        {
            text = GetComponent<TMP_Text>();
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(Changed);
            Apply();
        }

        private void OnDisable() => TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(Changed);

        private void Changed(Object changed)
        {
            if (changed == text && !applying) Apply();
        }

        public static Color32 Sample(float t)
        {
            t = Mathf.Clamp01(t) * (Stops.Length - 1);
            int i = Mathf.Min(Mathf.FloorToInt(t), Stops.Length - 2);
            return Color32.Lerp(Stops[i], Stops[i + 1], t - i);
        }

        public void Apply()
        {
            if (text == null) return;
            applying = true;
            text.ForceMeshUpdate();
            var info = text.textInfo;
            Bounds bounds = text.textBounds;
            Vector2 min = bounds.min, size = Vector2.Max(bounds.size, Vector2.one);
            for (int m = 0; m < info.meshInfo.Length; m++)
            {
                var mesh = info.meshInfo[m];
                if (mesh.vertices == null || mesh.colors32 == null) continue;
                for (int v = 0; v < mesh.vertexCount; v++)
                {
                    Vector2 p = mesh.vertices[v];
                    // Mostly left-to-right with a gentle top-to-bottom lean, so both lines share the sweep.
                    float t = .78f * (p.x - min.x) / size.x + .22f * (1f - (p.y - min.y) / size.y);
                    Color32 c = Sample(t);
                    c.a = mesh.colors32[v].a;
                    mesh.colors32[v] = c;
                }
            }
            text.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
            applying = false;
        }
    }
}
