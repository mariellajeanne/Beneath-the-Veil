using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// a soft dim over the whole rect with exact cut-outs: rounded rectangles whose corner radii match
    /// the highlighted elements (a circle when the radius is half the size). Several separate holes are allowed
    /// . Never a raycast target.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class SpotlightDim : MaskableGraphic
    {
        private readonly List<(Rect rect, float radius)> holes = new List<(Rect, float)>();
        private const int ArcSteps = 12;

        protected override void Awake() { base.Awake(); raycastTarget = false; }

        /// <summary>A single cut-out in this graphic's local space (none when <paramref name="show"/> is false).</summary>
        public void SetHole(Rect localHole, float cornerRadius, bool show)
        {
            SetHoles(show ? new List<(Rect, float)> { (localHole, cornerRadius) } : new List<(Rect, float)>());
        }

        /// <summary>The cut-outs in this graphic's local space; they are expected not to overlap.</summary>
        public void SetHoles(IList<(Rect rect, float radius)> next)
        {
            bool same = next.Count == holes.Count;
            for (int i = 0; same && i < next.Count; i++)
                same = next[i].rect == holes[i].rect && Mathf.Approximately(next[i].radius, holes[i].radius);
            if (same) return;
            holes.Clear(); holes.AddRange(next);
            SetVerticesDirty();
        }

        public int HoleCount => holes.Count;
        /// <summary>Checks: the cut-outs (local rect and corner radius).</summary>
        public IReadOnlyList<(Rect rect, float radius)> Holes => holes;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var o = rectTransform.rect;
            // Clip the holes to the dim and split the rest of it on every hole edge: each grid cell outside all
            // holes' bounds is dimmed as a quad.
            var clipped = new List<(Rect rect, float radius)>();
            var xs = new List<float> { o.xMin, o.xMax }; var ys = new List<float> { o.yMin, o.yMax };
            foreach (var (rect, radius) in holes)
            {
                var h = Rect.MinMaxRect(Mathf.Clamp(rect.xMin, o.xMin, o.xMax), Mathf.Clamp(rect.yMin, o.yMin, o.yMax),
                                        Mathf.Clamp(rect.xMax, o.xMin, o.xMax), Mathf.Clamp(rect.yMax, o.yMin, o.yMax));
                if (h.width <= 0 || h.height <= 0) continue;
                clipped.Add((h, Mathf.Clamp(radius, 0, Mathf.Min(h.width, h.height) / 2)));
                xs.Add(h.xMin); xs.Add(h.xMax); ys.Add(h.yMin); ys.Add(h.yMax);
            }
            xs.Sort(); ys.Sort();
            for (int i = 0; i + 1 < xs.Count; i++)
            for (int j = 0; j + 1 < ys.Count; j++)
            {
                float x0 = xs[i], x1 = xs[i + 1], y0 = ys[j], y1 = ys[j + 1];
                if (x1 - x0 < .001f || y1 - y0 < .001f) continue;
                var mid = new Vector2((x0 + x1) / 2, (y0 + y1) / 2);
                bool inside = false;
                foreach (var c in clipped) if (c.rect.Contains(mid)) { inside = true; break; }
                if (!inside) Quad(vh, x0, y0, x1, y1);
            }
            // Inside each hole's bounds, only the squares between its corners and their arcs stay dimmed.
            foreach (var (h, r) in clipped)
            {
                if (r <= .01f) continue;
                Corner(vh, new Vector2(h.xMin, h.yMin), new Vector2(h.xMin + r, h.yMin + r), r, 180, 270);
                Corner(vh, new Vector2(h.xMax, h.yMin), new Vector2(h.xMax - r, h.yMin + r), r, 270, 360);
                Corner(vh, new Vector2(h.xMax, h.yMax), new Vector2(h.xMax - r, h.yMax - r), r, 0, 90);
                Corner(vh, new Vector2(h.xMin, h.yMax), new Vector2(h.xMin + r, h.yMax - r), r, 90, 180);
            }
        }

        private void Quad(VertexHelper vh, float x0, float y0, float x1, float y1)
        {
            if (x1 <= x0 || y1 <= y0) return;
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0), color, Vector4.zero); vh.AddVert(new Vector3(x0, y1), color, Vector4.zero);
            vh.AddVert(new Vector3(x1, y1), color, Vector4.zero); vh.AddVert(new Vector3(x1, y0), color, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }

        private void Corner(VertexHelper vh, Vector2 corner, Vector2 centre, float r, float from, float to)
        {
            int c = vh.currentVertCount;
            vh.AddVert(corner, color, Vector4.zero);
            for (int s = 0; s <= ArcSteps; s++)
            {
                float a = Mathf.Lerp(from, to, s / (float)ArcSteps) * Mathf.Deg2Rad;
                vh.AddVert(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, color, Vector4.zero);
            }
            for (int s = 0; s < ArcSteps; s++) vh.AddTriangle(c, c + 1 + s, c + 2 + s);
        }
    }
}
