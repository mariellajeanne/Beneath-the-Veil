using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Small procedural modelling helper used by the builder to author low-poly meshes
    /// (saved as .asset files). Faces are flat-shaded unless stated otherwise, which suits the
    /// stylised look. Every face is given an explicit outward direction and the winding is
    /// fixed automatically, so callers never have to think about triangle order.
    ///
    /// Angles: theta in degrees, 0 = +Z, increasing clockwise seen from above (90 = +X).
    /// </summary>
    public sealed class MeshBuilder
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<List<int>> submeshes = new List<List<int>> { new List<int>() };
        private int submesh;

        public int VertexCount => vertices.Count;

        public static Vector3 Polar(float radius, float thetaDegrees, float y)
        {
            float a = thetaDegrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * radius, y, Mathf.Cos(a) * radius);
        }

        public static Vector3 Outward(float thetaDegrees) => Polar(1f, thetaDegrees, 0f);

        /// <summary>Direction of increasing theta at an angle.</summary>
        public static Vector3 Tangent(float thetaDegrees)
        {
            float a = thetaDegrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
        }

        public MeshBuilder UseSubmesh(int index)
        {
            while (submeshes.Count <= index)
            {
                submeshes.Add(new List<int>());
            }

            submesh = index;
            return this;
        }

        public int Vertex(Vector3 position, Vector3 normal, Vector2 uv)
        {
            vertices.Add(position);
            normals.Add(normal);
            uvs.Add(uv);
            return vertices.Count - 1;
        }

        public void Triangle(int a, int b, int c)
        {
            submeshes[submesh].Add(a);
            submeshes[submesh].Add(b);
            submeshes[submesh].Add(c);
        }

        /// <summary>Flat quad a-b-c-d (a loop around the perimeter) whose front faces <paramref name="facing"/>.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-12f)
            {
                normal = Vector3.Cross(c - a, d - a);
            }

            if (Vector3.Dot(normal, facing) < 0f)
            {
                (b, d) = (d, b);
                (uvB, uvD) = (uvD, uvB);
            }

            Vector3 n = facing.normalized;
            int ia = Vertex(a, n, uvA);
            int ib = Vertex(b, n, uvB);
            int ic = Vertex(c, n, uvC);
            int id = Vertex(d, n, uvD);
            Triangle(ia, ib, ic);
            Triangle(ia, ic, id);
        }

        /// <summary>Quad with UVs projected in world metres divided by <paramref name="tile"/>.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, float tile = 1f)
        {
            Quad(a, b, c, d, facing, Project(a, facing, tile), Project(b, facing, tile), Project(c, facing, tile), Project(d, facing, tile));
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 facing, float tile = 1f)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, facing) < 0f)
            {
                (b, c) = (c, b);
            }

            Vector3 n = facing.normalized;
            Triangle(Vertex(a, n, Project(a, n, tile)), Vertex(b, n, Project(b, n, tile)), Vertex(c, n, Project(c, n, tile)));
        }

        public static Vector2 Project(Vector3 p, Vector3 facing, float tile)
        {
            Vector3 n = facing.normalized;
            if (Mathf.Abs(n.y) > 0.7f)
            {
                return new Vector2(p.x, p.z) / tile;
            }

            Vector3 t = Vector3.Cross(Vector3.up, n).normalized;
            return new Vector2(Vector3.Dot(p, t), p.y) / tile;
        }

        /// <summary>Axis-aligned (then rotated) box.</summary>
        public void Box(Vector3 center, Vector3 size, Quaternion rotation, float tile = 1f)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + rotation * new Vector3(x * h.x, y * h.y, z * h.z);
            Vector3 right = rotation * Vector3.right, up = rotation * Vector3.up, fwd = rotation * Vector3.forward;
            Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), right, tile);
            Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), -right, tile);
            Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), up, tile);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), -up, tile);
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), fwd, tile);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), -fwd, tile);
        }

        public void Box(Vector3 center, Vector3 size, float tile = 1f) => Box(center, size, Quaternion.identity, tile);

        /// <summary>
        /// Surface of revolution around the local Y axis from a profile of (radius, height) points,
        /// listed bottom to top. Smooth shading suits round props (bottles); flat suits stone.
        /// </summary>
        public void Lathe(IList<Vector2> profile, int segments, bool smooth, Vector3 offset, bool capBottom = true, bool capTop = true)
        {
            float totalLength = 0f;
            for (int i = 1; i < profile.Count; i++)
            {
                totalLength += Vector2.Distance(profile[i - 1], profile[i]);
            }

            float v0 = 0f;
            for (int i = 1; i < profile.Count; i++)
            {
                Vector2 p0 = profile[i - 1];
                Vector2 p1 = profile[i];
                float v1 = v0 + Vector2.Distance(p0, p1) / Mathf.Max(totalLength, 0.0001f);
                // Profile normal (outward in the radius/height plane).
                Vector2 edge = (p1 - p0).normalized;
                var profileNormal = new Vector2(edge.y, -edge.x);
                for (int s = 0; s < segments; s++)
                {
                    float a0 = s * 360f / segments;
                    float a1 = (s + 1) * 360f / segments;
                    Vector3 A = offset + Polar(p0.x, a0, p0.y);
                    Vector3 B = offset + Polar(p0.x, a1, p0.y);
                    Vector3 C = offset + Polar(p1.x, a1, p1.y);
                    Vector3 D = offset + Polar(p1.x, a0, p1.y);
                    float u0 = (float)s / segments, u1 = (float)(s + 1) / segments;
                    if (smooth)
                    {
                        Vector3 n0 = (Outward(a0) * profileNormal.x + Vector3.up * profileNormal.y).normalized;
                        Vector3 n1 = (Outward(a1) * profileNormal.x + Vector3.up * profileNormal.y).normalized;
                        Vector3 faceDir = (Outward((a0 + a1) * 0.5f) * profileNormal.x + Vector3.up * profileNormal.y);
                        SmoothQuad(A, B, C, D, n0, n1, n1, n0, faceDir, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
                    }
                    else
                    {
                        Vector3 faceDir = Outward((a0 + a1) * 0.5f) * profileNormal.x + Vector3.up * profileNormal.y;
                        if (p0.x < 0.0001f || p1.x < 0.0001f)
                        {
                            // Degenerate quad at the axis: emit a triangle.
                            if (p0.x < 0.0001f) Tri(A, C, D, faceDir);
                            else Tri(A, B, C, faceDir);
                        }
                        else
                        {
                            Quad(A, B, C, D, faceDir, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
                        }
                    }
                }

                v0 = v1;
            }

            if (capBottom && profile[0].x > 0.0001f)
            {
                Disc(offset + Vector3.up * profile[0].y, profile[0].x, segments, Vector3.down);
            }

            Vector2 last = profile[profile.Count - 1];
            if (capTop && last.x > 0.0001f)
            {
                Disc(offset + Vector3.up * last.y, last.x, segments, Vector3.up);
            }
        }

        private void SmoothQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd,
            Vector3 facing, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-12f)
            {
                normal = Vector3.Cross(c - a, d - a);
            }

            if (Vector3.Dot(normal, facing) < 0f)
            {
                (b, d) = (d, b);
                (nb, nd) = (nd, nb);
                (ub, ud) = (ud, ub);
            }

            int ia = Vertex(a, na, ua), ib = Vertex(b, nb, ub), ic = Vertex(c, nc, uc), id = Vertex(d, nd, ud);
            Triangle(ia, ib, ic);
            Triangle(ia, ic, id);
        }

        /// <summary>Flat disc (fan) in the horizontal plane.</summary>
        public void Disc(Vector3 center, float radius, int segments, Vector3 facing)
        {
            for (int s = 0; s < segments; s++)
            {
                Vector3 a = center + Polar(radius, s * 360f / segments, 0f);
                Vector3 b = center + Polar(radius, (s + 1) * 360f / segments, 0f);
                Tri(center, a, b, facing);
            }
        }

        /// <summary>
        /// Annular sector (a piece of ring slab) between two radii and angles. Flags choose which
        /// faces to emit; separate submeshes can be given for the top face and the other faces.
        /// </summary>
        public void RingSector(float innerRadius, float outerRadius, float fromDegrees, float toDegrees, float bottom, float top,
            float degreesPerSegment = 3f, bool topFace = true, bool bottomFace = true, bool innerFace = true, bool outerFace = true,
            bool endFaces = true, int topSubmesh = -1, int sideSubmesh = -1, float tile = 2f)
        {
            int segments = Mathf.Max(1, Mathf.CeilToInt((toDegrees - fromDegrees) / degreesPerSegment));
            int previous = submesh;
            for (int s = 0; s < segments; s++)
            {
                float a0 = Mathf.Lerp(fromDegrees, toDegrees, (float)s / segments);
                float a1 = Mathf.Lerp(fromDegrees, toDegrees, (float)(s + 1) / segments);
                float mid = (a0 + a1) * 0.5f;
                if (topFace)
                {
                    if (topSubmesh >= 0) UseSubmesh(topSubmesh);
                    Quad(Polar(innerRadius, a0, top), Polar(outerRadius, a0, top), Polar(outerRadius, a1, top), Polar(innerRadius, a1, top), Vector3.up, tile);
                }

                if (sideSubmesh >= 0) UseSubmesh(sideSubmesh);
                if (bottomFace)
                {
                    Quad(Polar(innerRadius, a0, bottom), Polar(outerRadius, a0, bottom), Polar(outerRadius, a1, bottom), Polar(innerRadius, a1, bottom), Vector3.down, tile);
                }

                if (innerFace)
                {
                    ArcQuad(innerRadius, a0, a1, bottom, top, -Outward(mid), tile);
                }

                if (outerFace)
                {
                    ArcQuad(outerRadius, a0, a1, bottom, top, Outward(mid), tile);
                }

                UseSubmesh(previous);
            }

            if (endFaces)
            {
                if (sideSubmesh >= 0) UseSubmesh(sideSubmesh);
                Quad(Polar(innerRadius, fromDegrees, bottom), Polar(outerRadius, fromDegrees, bottom), Polar(outerRadius, fromDegrees, top), Polar(innerRadius, fromDegrees, top), -Tangent(fromDegrees), tile);
                Quad(Polar(innerRadius, toDegrees, bottom), Polar(outerRadius, toDegrees, bottom), Polar(outerRadius, toDegrees, top), Polar(innerRadius, toDegrees, top), Tangent(toDegrees), tile);
                UseSubmesh(previous);
            }
        }

        /// <summary>Vertical curved strip at one radius with UVs along the arc length.</summary>
        public void ArcQuad(float radius, float a0, float a1, float bottom, float top, Vector3 facing, float tile)
        {
            float u0 = radius * a0 * Mathf.Deg2Rad / tile;
            float u1 = radius * a1 * Mathf.Deg2Rad / tile;
            Quad(Polar(radius, a0, bottom), Polar(radius, a1, bottom), Polar(radius, a1, top), Polar(radius, a0, top), facing,
                new Vector2(u0, bottom / tile), new Vector2(u1, bottom / tile), new Vector2(u1, top / tile), new Vector2(u0, top / tile));
        }

        /// <summary>Extruded flat polygon (outline in the XY plane, counter-clockwise), centred on z = 0.</summary>
        public void ExtrudedPolygon(IList<Vector2> outline, float depth, Matrix4x4 transform)
        {
            var mb = new MeshBuilder();
            float half = depth * 0.5f;
            List<int> triangles = Triangulate(outline);
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector2 a = outline[triangles[i]], b = outline[triangles[i + 1]], c = outline[triangles[i + 2]];
                mb.Tri(new Vector3(a.x, a.y, -half), new Vector3(b.x, b.y, -half), new Vector3(c.x, c.y, -half), Vector3.back);
                mb.Tri(new Vector3(a.x, a.y, half), new Vector3(b.x, b.y, half), new Vector3(c.x, c.y, half), Vector3.forward);
            }

            float signedArea = 0f;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 p = outline[i], q = outline[(i + 1) % outline.Count];
                signedArea += p.x * q.y - q.x * p.y;
            }

            float side = signedArea >= 0f ? 1f : -1f;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
                Vector2 edge = b - a;
                var outward = new Vector3(edge.y, -edge.x, 0f) * side;
                mb.Quad(new Vector3(a.x, a.y, -half), new Vector3(b.x, b.y, -half), new Vector3(b.x, b.y, half), new Vector3(a.x, a.y, half), outward);
            }

            Append(mb, transform);
        }

        /// <summary>Low-poly rock: a jittered octahedron subdivided once, flat shaded.</summary>
        public void Rock(Vector3 center, Vector3 size, int seed, Quaternion rotation)
        {
            var random = new System.Random(seed);
            float J() => 0.75f + (float)random.NextDouble() * 0.5f;
            var dirs = new List<Vector3>
            {
                Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
                new Vector3(1, 1, 1).normalized, new Vector3(-1, 1, 1).normalized, new Vector3(1, 1, -1).normalized, new Vector3(-1, 1, -1).normalized,
                new Vector3(1, -1, 1).normalized, new Vector3(-1, -1, 1).normalized, new Vector3(1, -1, -1).normalized, new Vector3(-1, -1, -1).normalized
            };
            var points = new List<Vector3>();
            foreach (Vector3 d in dirs)
            {
                points.Add(Vector3.Scale(d * J(), size * 0.5f));
            }

            // Faces of the "octahedron + corners" (each octant: three axis points + one corner).
            int[,] octants =
            {
                { 0, 3, 4, 6 }, { 0, 4, 2, 7 }, { 0, 5, 3, 8 }, { 0, 2, 5, 9 },
                { 1, 4, 3, 10 }, { 1, 2, 4, 11 }, { 1, 3, 5, 12 }, { 1, 5, 2, 13 }
            };
            for (int o = 0; o < 8; o++)
            {
                Vector3 axisA = points[octants[o, 0]], axisB = points[octants[o, 1]], axisC = points[octants[o, 2]], corner = points[octants[o, 3]];
                AddRockFace(center, rotation, axisA, axisB, corner);
                AddRockFace(center, rotation, axisB, axisC, corner);
                AddRockFace(center, rotation, axisC, axisA, corner);
            }
        }

        private void AddRockFace(Vector3 center, Quaternion rotation, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 wa = center + rotation * a, wb = center + rotation * b, wc = center + rotation * c;
            Vector3 facing = (wa + wb + wc) / 3f - center;
            Tri(wa, wb, wc, facing, 0.6f);
        }

        /// <summary>Appends another builder's geometry, transformed, keeping its submesh layout.</summary>
        public void Append(MeshBuilder other, Matrix4x4 transform)
        {
            int baseIndex = vertices.Count;
            for (int i = 0; i < other.vertices.Count; i++)
            {
                vertices.Add(transform.MultiplyPoint3x4(other.vertices[i]));
                normals.Add(transform.MultiplyVector(other.normals[i]).normalized);
                uvs.Add(other.uvs[i]);
            }

            // A single-submesh builder is appended into the current submesh; otherwise layouts match index for index.
            int previous = submesh;
            bool single = other.submeshes.Count == 1;
            for (int s = 0; s < other.submeshes.Count; s++)
            {
                UseSubmesh(single ? previous : s);
                foreach (int index in other.submeshes[s])
                {
                    submeshes[submesh].Add(baseIndex + index);
                }
            }

            UseSubmesh(previous);
        }

        /// <summary>Moves all vertices so the bounds centre is at the origin; returns that centre.</summary>
        public Vector3 Recenter()
        {
            if (vertices.Count == 0)
            {
                return Vector3.zero;
            }

            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (Vector3 v in vertices)
            {
                bounds.Encapsulate(v);
            }

            Vector3 c = bounds.center;
            for (int i = 0; i < vertices.Count; i++)
            {
                vertices[i] -= c;
            }

            return c;
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            if (vertices.Count > 65000)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = submeshes.Count;
            for (int i = 0; i < submeshes.Count; i++)
            {
                mesh.SetTriangles(submeshes[i], i);
            }

            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>Ear-clipping triangulation of a simple polygon (either winding).</summary>
        public static List<int> Triangulate(IList<Vector2> polygon)
        {
            var result = new List<int>();
            var indices = new List<int>();
            float area = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i], b = polygon[(i + 1) % polygon.Count];
                area += a.x * b.y - b.x * a.y;
                indices.Add(i);
            }

            bool counterClockwise = area > 0f;
            int guard = 0;
            while (indices.Count > 3 && guard++ < 10000)
            {
                bool clipped = false;
                for (int i = 0; i < indices.Count; i++)
                {
                    int prev = indices[(i - 1 + indices.Count) % indices.Count];
                    int curr = indices[i];
                    int next = indices[(i + 1) % indices.Count];
                    Vector2 a = polygon[prev], b = polygon[curr], c = polygon[next];
                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (counterClockwise ? cross <= 0f : cross >= 0f)
                    {
                        continue;
                    }

                    bool containsOther = false;
                    foreach (int other in indices)
                    {
                        if (other != prev && other != curr && other != next && PointInTriangle(polygon[other], a, b, c))
                        {
                            containsOther = true;
                            break;
                        }
                    }

                    if (containsOther)
                    {
                        continue;
                    }

                    result.Add(prev);
                    result.Add(curr);
                    result.Add(next);
                    indices.RemoveAt(i);
                    clipped = true;
                    break;
                }

                if (!clipped)
                {
                    break;
                }
            }

            if (indices.Count == 3)
            {
                result.AddRange(indices);
            }

            return result;
        }

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool hasNeg = d1 < 0 || d2 < 0 || d3 < 0;
            bool hasPos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(hasNeg && hasPos);
        }
    }
}
