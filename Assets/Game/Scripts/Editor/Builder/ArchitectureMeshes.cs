using System.Collections.Generic;
using UnityEngine;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Shared dimensions of the ordinary floor (floor-local metres, floor surface at y = 0).
    /// Angles follow MeshBuilder: 0 = +Z (Wisdom Area, north), 90 = +X, 180 = elevator (south).
    /// Changing a value here and running "Rebuild Everything" regenerates the meshes in place.
    /// </summary>
    public static class FloorDimensions
    {
        public const float ShaftRadius = 2.75f;
        public const float WallInner = 6.0f;
        public const float WallOuter = 6.5f;
        public const float SlabThickness = 0.4f;
        public const float StoreyHeight = 3.6f;      // clear height between floor surface and the slab above
        public const float FasciaDepth = 0.7f;       // band below the slab edge carrying the floor numbers
        public const float FasciaWidth = 0.2f;

        public const float RailRadius = 2.9f;
        public const float RailHeight = 1.0f;

        // Openings in the outer wall: centre angle, half angle, spring height (arches are semicircular).
        public const float ElevatorAngle = 180f, ElevatorHalfAngle = 10f, ElevatorSpring = 2.1f;
        public const float WisdomAngle = 0f, WisdomHalfAngle = 15f, WisdomSpring = 1.6f;

        // Concealed Wisdom sector: the part of the ring opposite the elevator, from -SectorHalfAngle to
        // +SectorHalfAngle. Its gates meet the outer wall at the pilasters at ±55.4°.
        public const float SectorHalfAngle = 55.4f;
        public const float VeilRadius = 3.0f;          // curved veil along the sector's shaft edge
        public const float SectorPillarRadius = 0.26f; // pillars at both ends of the veil
        public const float GateInner = 3.3f, GateOuter = 5.86f; // radial span of each gate (pillar face to pilaster)

        // Alcove behind the Wisdom opening (straight part then a half-round apse).
        public const float AlcoveHalfWidth = 1.68f;
        public const float AlcoveStraightEnd = 6.9f;

        public static readonly float[] PilasterAngles = { 19.5f, 55.4f, 91.25f, 127.1f, 163f, 197f, 232.9f, 268.75f, 304.6f, 340.5f };
        public static readonly float[] WindowAngles = { 109f, 145f, 215f, 251f };

        public static float ElevatorHalfWidth => WallInner * Mathf.Sin(ElevatorHalfAngle * Mathf.Deg2Rad);
        public static float WisdomHalfWidth => WallInner * Mathf.Sin(WisdomHalfAngle * Mathf.Deg2Rad);
        public static float AlcoveApseRadius => AlcoveHalfWidth;
        public static float AlcoveVaultTop => WisdomSpring + AlcoveHalfWidth;

        /// <summary>Angular span of the always-present shaft railing (outside the Wisdom sector).</summary>
        public static (float from, float to) MainRailSpan => (SectorHalfAngle, 360f - SectorHalfAngle);
    }

    /// <summary>Builds and saves the meshes of the ordinary floor and the elevator.</summary>
    public sealed class ArchitectureMeshes
    {
        private const string Folder = BuildPaths.Models + "/Architecture";
        private readonly BuildContext ctx;

        public ArchitectureMeshes(BuildContext ctx)
        {
            this.ctx = ctx;
        }

        private Mesh Save(string name, System.Func<MeshBuilder> build)
        {
            return ctx.GetOrCreate($"{Folder}/{name}.asset", () => build().Build(name));
        }

        // ----- Slab -----

        /// <summary>Walkable ring slab. Submeshes: 0 floor top, 1 trim (edges, underside, fascia), 2 glowing inlay.</summary>
        public Mesh Slab => Save("Mesh_FloorSlab", () =>
        {
            var mb = new MeshBuilder();
            const float r0 = FloorDimensions.ShaftRadius, r1 = FloorDimensions.WallInner, r2 = FloorDimensions.WallOuter;
            float bottom = -FloorDimensions.SlabThickness;
            // One continuous ring: the Wisdom sector is closed by gates, not by gaps in the floor.
            mb.RingSector(r0, r1, 0f, 360f, bottom, 0f, 3f, topSubmesh: 0, sideSubmesh: 1, outerFace: false, endFaces: false);
            // Fascia band below the shaft edge (carries the floor number labels).
            mb.UseSubmesh(1);
            mb.RingSector(r0, r0 + FloorDimensions.FasciaWidth, 0f, 360f, -FloorDimensions.FasciaDepth, bottom, 3f, topFace: false, endFaces: false);
            // Glowing inlay ring near the railing (outside the sector; the veil stands on the sector's edge).
            mb.UseSubmesh(2);
            (float from, float to) span = FloorDimensions.MainRailSpan;
            mb.RingSector(3.3f, 3.38f, span.from + 2f, span.to - 2f, 0f, 0.006f, 3f, bottomFace: false);

            // Ring under the outer wall: continuous so the wall is always carried.
            mb.RingSector(r1, r2, 0f, 360f, bottom, 0f, 3f, topSubmesh: 0, sideSubmesh: 1, innerFace: false, endFaces: false);
            return mb;
        });

        // ----- Outer wall -----

        private struct Opening
        {
            public float Center, Half, Spring;

            public bool Contains(float theta) => Mathf.Abs(Mathf.DeltaAngle(theta, Center)) < Half - 0.001f;

            /// <summary>Underside of the wall above the opening at an angle (semicircular arch).</summary>
            public float ArchHeight(float theta, float radius)
            {
                // u is the lateral offset as a fraction of the half-width, so every sample lies on the
                // true semicircle (an angle-linear u put the first chord up to ~10 cm inside the arch,
                // exposing a wedge of wall face inside the arch frame beside the tympanum).
                float u = Mathf.Clamp(Mathf.Sin(Mathf.DeltaAngle(Center, theta) * Mathf.Deg2Rad) / Mathf.Sin(Half * Mathf.Deg2Rad), -1f, 1f);
                float halfWidth = radius * Mathf.Sin(Half * Mathf.Deg2Rad);
                return Spring + halfWidth * Mathf.Sqrt(1f - u * u);
            }
        }

        private static readonly Opening[] Openings =
        {
            new Opening { Center = FloorDimensions.ElevatorAngle, Half = FloorDimensions.ElevatorHalfAngle, Spring = FloorDimensions.ElevatorSpring },
            new Opening { Center = FloorDimensions.WisdomAngle, Half = FloorDimensions.WisdomHalfAngle, Spring = FloorDimensions.WisdomSpring },
        };

        /// <summary>Outer wall ring with the two arched openings. Submeshes: 0 wall, 1 trim (plinth, cornice).</summary>
        public Mesh Wall => Save("Mesh_OuterWall", () => BuildWall(FloorDimensions.StoreyHeight, Openings));

        /// <summary>
        /// The same ordinary outer wall with no sanctuary entrance at all (elevator opening only), from the same
        /// generator: swapped in whole once a floor is revealed to hold no sanctuary, so curvature, bricks, UVs,
        /// plinth and cornice are continuous with no patch seams. Submeshes: 0 wall, 1 trim.
        /// </summary>
        // Its texture seam (where 360° meets 0°) is moved into the elevator opening, out of sight: the ordinary wall
        // hides that seam inside the sanctuary opening, which no longer exists here.
        public Mesh SealedWall => Save("Mesh_OuterWallSealed", () => BuildWall(FloorDimensions.StoreyHeight, new[] { Openings[0] }, FloorDimensions.ElevatorAngle));

        /// <summary>Tall wall of the Floor 21 foundation chamber (elevator opening only).</summary>
        public Mesh FoundationWall(float height) => Save("Mesh_FoundationWall", () => BuildWall(height, new[] { Openings[0] }));

        /// <param name="seam">Angle where the ring's texture coordinates start and wrap (0 for every ordinary wall).</param>
        private static MeshBuilder BuildWall(float top, Opening[] openings, float seam = 0f)
        {
            var mb = new MeshBuilder();
            const float ri = FloorDimensions.WallInner, ro = FloorDimensions.WallOuter;

            // Column boundaries: coarse on plain wall, fine across openings.
            var cuts = new List<float>();
            for (float a = 0f; a < 360f; a += 3f) cuts.Add(a);
            foreach (Opening o in openings)
            {
                for (float a = -o.Half; a <= o.Half + 0.001f; a += 1f) cuts.Add(Mathf.Repeat(o.Center + a, 360f));
                // Uniform steps around the arch itself (4°), dense where the arch rises steeply at the springs.
                for (float phi = 0f; phi <= 180.001f; phi += 4f)
                {
                    float lateral = Mathf.Cos(phi * Mathf.Deg2Rad) * Mathf.Sin(o.Half * Mathf.Deg2Rad);
                    cuts.Add(Mathf.Repeat(o.Center + Mathf.Asin(lateral) * Mathf.Rad2Deg, 360f));
                }
            }

            if (seam != 0f) cuts.Add(seam);
            // Unwrap so the ring runs from the seam to seam + 360 (identity for seam 0).
            for (int i = 0; i < cuts.Count; i++) if (cuts[i] < seam - 0.001f) cuts[i] += 360f;
            cuts.Sort();
            var unique = new List<float>();
            foreach (float c in cuts)
            {
                if (unique.Count == 0 || c - unique[unique.Count - 1] > 0.01f) unique.Add(c);
            }

            for (int i = 0; i < unique.Count; i++)
            {
                float a0 = unique[i];
                float a1 = i + 1 < unique.Count ? unique[i + 1] : seam + 360f;
                float mid = (a0 + a1) * 0.5f;
                Opening? inside = null;
                foreach (Opening o in openings)
                {
                    if (o.Contains(mid)) inside = o;
                }

                mb.UseSubmesh(0);
                if (inside == null)
                {
                    mb.ArcQuad(ri, a0, a1, 0f, top, -MeshBuilder.Outward(mid), 2f);
                    mb.ArcQuad(ro, a0, a1, 0f, top, MeshBuilder.Outward(mid), 2f);
                    // Plinth along the foot of the plain wall.
                    mb.UseSubmesh(1);
                    mb.RingSector(ri - 0.12f, ri, a0, a1, 0f, 0.24f, 3f, bottomFace: false, outerFace: false, endFaces: false, tile: 1f);
                    continue;
                }

                Opening op = inside.Value;
                float hi0 = op.ArchHeight(a0, ri), hi1 = op.ArchHeight(a1, ri);
                float ho0 = op.ArchHeight(a0, ro), ho1 = op.ArchHeight(a1, ro);
                mb.Quad(MeshBuilder.Polar(ri, a0, hi0), MeshBuilder.Polar(ri, a1, hi1), MeshBuilder.Polar(ri, a1, top), MeshBuilder.Polar(ri, a0, top), -MeshBuilder.Outward(mid), 2f);
                mb.Quad(MeshBuilder.Polar(ro, a0, ho0), MeshBuilder.Polar(ro, a1, ho1), MeshBuilder.Polar(ro, a1, top), MeshBuilder.Polar(ro, a0, top), MeshBuilder.Outward(mid), 2f);
                // Soffit of the arch (faces down into the opening).
                mb.Quad(MeshBuilder.Polar(ri, a0, hi0), MeshBuilder.Polar(ri, a1, hi1), MeshBuilder.Polar(ro, a1, ho1), MeshBuilder.Polar(ro, a0, ho0), Vector3.down, 1f);
            }

            // Jambs: radial faces at the opening sides, facing into the opening.
            mb.UseSubmesh(0);
            foreach (Opening o in openings)
            {
                float left = o.Center - o.Half, right = o.Center + o.Half;
                mb.Quad(MeshBuilder.Polar(ri, left, 0f), MeshBuilder.Polar(ro, left, 0f), MeshBuilder.Polar(ro, left, o.Spring), MeshBuilder.Polar(ri, left, o.Spring), MeshBuilder.Tangent(left), 1f);
                mb.Quad(MeshBuilder.Polar(ri, right, 0f), MeshBuilder.Polar(ro, right, 0f), MeshBuilder.Polar(ro, right, o.Spring), MeshBuilder.Polar(ri, right, o.Spring), -MeshBuilder.Tangent(right), 1f);
            }

            // Continuous cornice under the ceiling.
            mb.UseSubmesh(1);
            mb.RingSector(ri - 0.16f, ri, seam, seam + 360f, top - 0.3f, top, 3f, topFace: false, outerFace: false, endFaces: false, tile: 1f);
            mb.RingSector(ri - 0.08f, ri, seam, seam + 360f, top - 0.42f, top - 0.3f, 3f, topFace: false, outerFace: false, endFaces: false, tile: 1f);
            return mb;
        }

        /// <summary>Flat "∩" arch frame polygon (outline in XY, y = 0 at the floor), for any opening width.</summary>
        public static List<Vector2> ArchFrameOutline(float halfWidth, float spring, float band, int arcSegments = 14)
        {
            var outline = new List<Vector2> { new Vector2(-halfWidth - band, 0f), new Vector2(-halfWidth - band, spring) };
            for (int i = 1; i < arcSegments; i++)
            {
                float a = Mathf.PI - Mathf.PI * i / arcSegments;
                outline.Add(new Vector2(Mathf.Cos(a) * (halfWidth + band), spring + Mathf.Sin(a) * (halfWidth + band)));
            }

            outline.Add(new Vector2(halfWidth + band, spring));
            outline.Add(new Vector2(halfWidth + band, 0f));
            outline.Add(new Vector2(halfWidth, 0f));
            outline.Add(new Vector2(halfWidth, spring));
            for (int i = 1; i < arcSegments; i++)
            {
                float a = Mathf.PI * i / arcSegments;
                outline.Add(new Vector2(Mathf.Cos(a) * halfWidth, spring + Mathf.Sin(a) * halfWidth));
            }

            outline.Add(new Vector2(-halfWidth, spring));
            outline.Add(new Vector2(-halfWidth, 0f));
            return outline;
        }

        /// <summary>Semicircle-topped panel outline (window pane, tympanum, veil).</summary>
        public static List<Vector2> ArchPanelOutline(float halfWidth, float bottom, float spring, int arcSegments = 16)
        {
            var outline = new List<Vector2> { new Vector2(halfWidth, bottom), new Vector2(halfWidth, spring) };
            for (int i = 1; i < arcSegments; i++)
            {
                float a = Mathf.PI * i / arcSegments;
                outline.Add(new Vector2(Mathf.Cos(a) * halfWidth, spring + Mathf.Sin(a) * halfWidth));
            }

            outline.Add(new Vector2(-halfWidth, spring));
            outline.Add(new Vector2(-halfWidth, bottom));
            return outline;
        }

        /// <summary>Decorative frame around the elevator opening (flat archivolt set into the curved wall). Trim material.</summary>
        public Mesh OpeningFrames => Save("Mesh_OpeningFrames", () =>
        {
            var mb = new MeshBuilder();
            AddFrame(mb, FloorDimensions.ElevatorAngle, FloorDimensions.ElevatorHalfWidth, FloorDimensions.ElevatorSpring, 0.22f);
            return mb;
        });

        /// <summary>Frame around the Wisdom opening; separate so it can be removed when that alcove is walled up.</summary>
        public Mesh WisdomOpeningFrame => Save("Mesh_WisdomOpeningFrame", () =>
        {
            var mb = new MeshBuilder();
            AddFrame(mb, FloorDimensions.WisdomAngle, FloorDimensions.WisdomHalfWidth, FloorDimensions.WisdomSpring, 0.26f);
            return mb;
        });

        /// <summary>
        /// Curved brick infill for the Wisdom opening: exactly the region the outer wall leaves open (floor to the
        /// arch underside, inner to outer radius), with the plain wall's plinth. Its brick U coordinate runs
        /// continuously from the wall on the left and is stretched by a fraction of a tile so it also meets the wall
        /// on the right without a seam. Submeshes: 0 wall, 1 trim.
        /// </summary>
        public Mesh WisdomInfill => Save("Mesh_WisdomInfill", () =>
        {
            var mb = new MeshBuilder();
            var o = Openings[1];
            const float ri = FloorDimensions.WallInner, ro = FloorDimensions.WallOuter, tile = 2f;
            float left = o.Center - o.Half, right = o.Center + o.Half;
            float U(float radius, float angle)
            {
                // Arc-length U at the left edge (as the wall uses there), then the span rounded to the right edge's phase.
                float start = radius * Mathf.Repeat(left, 360f) * Mathf.Deg2Rad / tile;
                float end = radius * Mathf.Repeat(right, 360f) * Mathf.Deg2Rad / tile;
                float natural = radius * (right - left) * Mathf.Deg2Rad / tile;
                float span = natural + Mathf.Repeat(end - (start + natural) + .5f, 1f) - .5f;
                return start + span * (angle - left) / (right - left);
            }
            var cuts = new List<float>();
            for (float a = left; a <= right + 0.001f; a += 1f) cuts.Add(a);
            for (float phi = 0f; phi <= 180.001f; phi += 4f)
                cuts.Add(o.Center + Mathf.Asin(Mathf.Cos(phi * Mathf.Deg2Rad) * Mathf.Sin(o.Half * Mathf.Deg2Rad)) * Mathf.Rad2Deg);
            cuts.Sort();
            var unique = new List<float>();
            foreach (float c in cuts) if (unique.Count == 0 || c - unique[unique.Count - 1] > 0.01f) unique.Add(c);
            for (int i = 0; i + 1 < unique.Count; i++)
            {
                float a0 = unique[i], a1 = unique[i + 1], mid = (a0 + a1) * .5f;
                mb.UseSubmesh(0);
                foreach (float radius in new[] { ri, ro })
                {
                    float h0 = o.ArchHeight(a0, radius), h1 = o.ArchHeight(a1, radius);
                    Vector3 facing = radius == ri ? -MeshBuilder.Outward(mid) : MeshBuilder.Outward(mid);
                    mb.Quad(MeshBuilder.Polar(radius, a0, 0f), MeshBuilder.Polar(radius, a1, 0f), MeshBuilder.Polar(radius, a1, h1), MeshBuilder.Polar(radius, a0, h0), facing,
                        new Vector2(U(radius, a0), 0f), new Vector2(U(radius, a1), 0f), new Vector2(U(radius, a1), h1 / tile), new Vector2(U(radius, a0), h0 / tile));
                }
                mb.UseSubmesh(1);
                mb.RingSector(ri - 0.12f, ri, a0, a1, 0f, 0.24f, 3f, bottomFace: false, outerFace: false, endFaces: false, tile: 1f);
            }
            return mb;
        });

        private static void AddFrame(MeshBuilder mb, float angle, float halfWidth, float spring, float band)
        {
            // Plane just in front of the opening edges; the frame sinks into the wall towards the middle.
            float edgeDepth = Mathf.Sqrt(FloorDimensions.WallInner * FloorDimensions.WallInner - (halfWidth + band) * (halfWidth + band));
            float depth = 0.24f;
            Quaternion rotation = Quaternion.Euler(0f, angle, 0f);
            Vector3 position = rotation * new Vector3(0f, 0f, edgeDepth - 0.04f + depth * 0.5f);
            ArchBand(mb, halfWidth, spring, band, depth, Matrix4x4.TRS(position, rotation, Vector3.one));
        }

        /// <summary>
        /// Solid "∩" arch band built as matched quad strips between its outer and inner rims (front, back,
        /// outer face, inner soffit and the two feet). Unlike a triangulated concave outline it cannot leave
        /// a missing triangle at the spring line, and every face is closed. Local -Z faces the room.
        /// </summary>
        public static void ArchBand(MeshBuilder mb, float halfWidth, float spring, float band, float depth, Matrix4x4 m, int arcSegments = 14)
        {
            List<Vector2> Rim(float r)
            {
                var rim = new List<Vector2> { new Vector2(-r, 0f), new Vector2(-r, spring) };
                for (int i = 1; i < arcSegments; i++)
                {
                    float a = Mathf.PI - Mathf.PI * i / arcSegments;
                    rim.Add(new Vector2(Mathf.Cos(a) * r, spring + Mathf.Sin(a) * r));
                }
                rim.Add(new Vector2(r, spring)); rim.Add(new Vector2(r, 0f));
                return rim;
            }
            List<Vector2> outer = Rim(halfWidth + band), inner = Rim(halfWidth);
            float h = depth * .5f;
            Vector3 P(Vector2 p, float z) => m.MultiplyPoint3x4(new Vector3(p.x, p.y, z));
            Vector3 D(Vector3 v) => m.MultiplyVector(v);
            for (int i = 0; i < outer.Count - 1; i++)
            {
                mb.Quad(P(outer[i], -h), P(outer[i + 1], -h), P(inner[i + 1], -h), P(inner[i], -h), D(Vector3.back));
                mb.Quad(P(outer[i], h), P(outer[i + 1], h), P(inner[i + 1], h), P(inner[i], h), D(Vector3.forward));
                Vector2 eo = outer[i + 1] - outer[i], ei = inner[i + 1] - inner[i];
                // Rims run up the left side, over the top and down the right: outward is to the left of travel.
                mb.Quad(P(outer[i], -h), P(outer[i + 1], -h), P(outer[i + 1], h), P(outer[i], h), D(new Vector3(-eo.y, eo.x, 0f)));
                mb.Quad(P(inner[i], -h), P(inner[i + 1], -h), P(inner[i + 1], h), P(inner[i], h), D(new Vector3(ei.y, -ei.x, 0f)));
            }
            int last = outer.Count - 1;
            mb.Quad(P(outer[0], -h), P(inner[0], -h), P(inner[0], h), P(outer[0], h), D(Vector3.down));
            mb.Quad(P(outer[last], -h), P(inner[last], -h), P(inner[last], h), P(outer[last], h), D(Vector3.down));
        }

        // ----- Pilasters, ribs, windows -----

        /// <summary>One pilaster with base and capital, pivot on the floor at the wall face, facing -Z (into the room).</summary>
        public Mesh Pilaster => Save("Mesh_Pilaster", () =>
        {
            var mb = new MeshBuilder();
            float h = FloorDimensions.StoreyHeight;
            mb.Box(new Vector3(0f, h * 0.5f, -0.12f), new Vector3(0.42f, h, 0.3f), 0.8f);
            mb.Box(new Vector3(0f, 0.15f, -0.17f), new Vector3(0.56f, 0.3f, 0.4f), 0.8f);
            mb.Box(new Vector3(0f, h - 0.5f, -0.19f), new Vector3(0.58f, 0.18f, 0.44f), 0.8f);
            mb.Box(new Vector3(0f, h - 0.36f, -0.22f), new Vector3(0.66f, 0.1f, 0.5f), 0.8f);
            // Carry the plinth through the slab to the capital of the storey below.
            mb.Box(new Vector3(0f, -0.2f, -0.17f), new Vector3(0.56f, 0.44f, 0.4f), 0.8f);
            mb.Box(new Vector3(0f, h - 0.14f, -0.22f), new Vector3(0.66f, 0.36f, 0.5f), 0.8f);
            return mb;
        });

        /// <summary>Ceiling rib under the slab above, from the shaft edge to the wall (pivot at the wall, runs along -Z).</summary>
        public Mesh Rib => Save("Mesh_CeilingRib", () =>
        {
            var mb = new MeshBuilder();
            float length = FloorDimensions.WallInner - (FloorDimensions.ShaftRadius + FloorDimensions.FasciaWidth);
            float h = FloorDimensions.StoreyHeight;
            mb.Box(new Vector3(0f, h - 0.13f, -length * 0.5f), new Vector3(0.24f, 0.26f, length), 0.8f);
            return mb;
        });

        /// <summary>Blind window (arched, softly glowing pane with a frame). Submeshes: 0 frame (trim), 1 pane.</summary>
        public Mesh BlindWindow => Save("Mesh_BlindWindow", () =>
        {
            var mb = new MeshBuilder();
            ArchBand(mb, 0.36f, 1.95f, 0.12f, 0.12f, Matrix4x4.TRS(new Vector3(0f, 0.95f, -0.02f), Quaternion.identity, Vector3.one));
            mb.Box(new Vector3(0f, 0.88f, -0.07f), new Vector3(1.0f, 0.14f, 0.22f), 0.6f);
            mb.UseSubmesh(1);
            mb.ExtrudedPolygon(ArchPanelOutline(0.36f, 0f, 1.95f), 0.04f, Matrix4x4.TRS(new Vector3(0f, 0.95f, 0.02f), Quaternion.identity, Vector3.one));
            return mb;
        });

        // ----- Railing -----

        /// <summary>Railing along the shaft edge outside the Wisdom sector (ends hidden in the sector pillars). Submeshes: 0 metal.</summary>
        public Mesh Railing => Save("Mesh_ShaftRailing", () =>
        {
            var mb = new MeshBuilder();
            (float from, float to) span = FloorDimensions.MainRailSpan;
            AddRailing(mb, span.from + 0.8f, span.to - 0.8f);
            return mb;
        });

        public const int SectorRailSegments = 6;

        /// <summary>
        /// One of the railing segments along the Wisdom sector's shaft edge, which materialise when the area is
        /// revealed (pivot at floor level so scaling Y grows the segment upwards).
        /// </summary>
        public Mesh SectorRailSegment(int index) => Save($"Mesh_SectorRailing_{index}", () =>
        {
            var mb = new MeshBuilder();
            float h = FloorDimensions.SectorHalfAngle - 0.8f;
            float a0 = Mathf.Lerp(-h, h, (float)index / SectorRailSegments), a1 = Mathf.Lerp(-h, h, (float)(index + 1) / SectorRailSegments);
            AddRailing(mb, a0, a1);
            return mb;
        });

        public static void AddRailing(MeshBuilder mb, float from, float to)
        {
            const float r = FloorDimensions.RailRadius, h = FloorDimensions.RailHeight;
            int segments = Mathf.Max(1, Mathf.CeilToInt((to - from) / 4f));
            for (int s = 0; s < segments; s++)
            {
                float a0 = Mathf.Lerp(from, to, (float)s / segments), a1 = Mathf.Lerp(from, to, (float)(s + 1) / segments);
                ArcBar(mb, r, a0, a1, h - 0.07f, 0.07f, 0.09f);
                ArcBar(mb, r, a0, a1, 0.06f, 0.05f, 0.06f);
                ArcBar(mb, r, a0, a1, h - 0.3f, 0.025f, 0.035f);
            }

            float span = to - from;
            int balusters = Mathf.Max(2, Mathf.RoundToInt(span / 3f));
            for (int i = 0; i <= balusters; i++)
            {
                float a = Mathf.Lerp(from, to, (float)i / balusters);
                bool post = i % 5 == 0 || i == balusters;
                Quaternion rot = Quaternion.Euler(0f, a, 0f);
                if (post)
                {
                    mb.Box(MeshBuilder.Polar(r, a, h * 0.5f), new Vector3(0.09f, h, 0.09f), rot, 0.5f);
                    mb.Box(MeshBuilder.Polar(r, a, h + 0.035f), new Vector3(0.14f, 0.07f, 0.14f), rot, 0.5f);
                }
                else
                {
                    mb.Box(MeshBuilder.Polar(r, a, (h - 0.07f) * 0.5f + 0.06f), new Vector3(0.028f, h - 0.13f, 0.028f), rot, 0.5f);
                }
            }
        }

        private static void ArcBar(MeshBuilder mb, float r, float a0, float a1, float y, float height, float width)
        {
            float rIn = r - width * 0.5f, rOut = r + width * 0.5f;
            mb.RingSector(rIn, rOut, a0, a1, y, y + height, 4f, endFaces: false, tile: 0.5f);
        }

        // ----- Wisdom sector: pillars and gates -----

        /// <summary>Round pillar closing one end of the curved veil, floor to ceiling. Pivot on the floor.</summary>
        public Mesh SectorPillar => Save("Mesh_SectorPillar", () =>
        {
            var mb = new MeshBuilder();
            const float r = FloorDimensions.SectorPillarRadius, top = FloorDimensions.StoreyHeight;
            mb.Lathe(new[]
            {
                new Vector2(r + 0.1f, -0.42f), new Vector2(r + 0.1f, 0.12f), new Vector2(r + 0.03f, 0.2f), new Vector2(r, 0.28f),
                new Vector2(r * 0.9f, top - 0.42f), new Vector2(r + 0.03f, top - 0.32f), new Vector2(r + 0.12f, top - 0.18f),
                new Vector2(r + 0.12f, top), new Vector2(0f, top),
            }, 12, false, Vector3.zero, false, false);
            return mb;
        });

        /// <summary>
        /// One iron leaf of a sector gate: frame, bars and a glowing glyph band. Pivot at the hinge (floor level),
        /// the leaf extends along +X. Submeshes: 0 iron, 1 glow.
        /// </summary>
        public Mesh GateLeaf => Save("Mesh_SectorGateLeaf", () =>
        {
            var mb = new MeshBuilder();
            float w = (FloorDimensions.GateOuter - FloorDimensions.GateInner) * 0.5f - 0.02f;
            const float h = 2.55f, bar = 0.05f;
            mb.Box(new Vector3(0.03f, h * 0.5f, 0f), new Vector3(0.07f, h, 0.07f), 0.5f);          // hinge stile
            mb.Box(new Vector3(w - 0.03f, h * 0.5f, 0f), new Vector3(0.07f, h, 0.07f), 0.5f);      // meeting stile
            foreach (float y in new[] { 0.12f, 1.05f, 2.0f, h - 0.04f })
            {
                mb.Box(new Vector3(w * 0.5f, y, 0f), new Vector3(w, 0.07f, 0.06f), 0.5f);
            }

            int bars = Mathf.RoundToInt(w / 0.13f);
            for (int i = 1; i < bars; i++)
            {
                float x = w * i / bars;
                mb.Box(new Vector3(x, h * 0.5f + 0.1f, 0f), new Vector3(bar * 0.6f, h + 0.2f, bar * 0.6f), 0.5f);
                mb.Box(new Vector3(x, h + 0.24f, 0f), new Vector3(0.06f, 0.08f, 0.06f), 0.5f); // finial
            }

            mb.UseSubmesh(1);
            mb.Box(new Vector3(w * 0.5f, 1.52f, 0f), new Vector3(w - 0.14f, 0.035f, 0.075f), 0.5f);
            mb.Box(new Vector3(w * 0.5f, 1.52f, 0f), new Vector3(0.16f, 0.16f, 0.075f), 0.5f);
            return mb;
        });

        /// <summary>
        /// Magical barrier filling one gate from floor to ceiling (centred on X, double-sided grid in the XY plane).
        /// UV (0..1) spans the panel so the veil shader can dissolve it.
        /// </summary>
        public Mesh GateMembrane => Save("Mesh_SectorGateMembrane", () =>
        {
            var mb = new MeshBuilder();
            float w = (FloorDimensions.GateOuter - FloorDimensions.GateInner) * 0.5f + 0.06f;
            const float h = FloorDimensions.StoreyHeight;
            const int cols = 12, rows = 16;
            foreach (float side in new[] { -1f, 1f })
            {
                for (int c = 0; c < cols; c++)
                {
                    for (int r = 0; r < rows; r++)
                    {
                        float u0 = (float)c / cols, u1 = (float)(c + 1) / cols, v0 = (float)r / rows, v1 = (float)(r + 1) / rows;
                        Vector3 P(float u, float v) => new Vector3(Mathf.Lerp(-w, w, u), v * h, side * 0.01f);
                        Vector3 n = new Vector3(0f, 0f, side);
                        int a = mb.Vertex(P(u0, v0), n, new Vector2(u0, v0)), b = mb.Vertex(P(u1, v0), n, new Vector2(u1, v0));
                        int cc = mb.Vertex(P(u1, v1), n, new Vector2(u1, v1)), d = mb.Vertex(P(u0, v1), n, new Vector2(u0, v1));
                        if (side < 0f) { mb.Triangle(a, cc, b); mb.Triangle(a, d, cc); }
                        else { mb.Triangle(a, b, cc); mb.Triangle(a, cc, d); }
                    }
                }
            }

            return mb;
        });

        // ----- Wisdom alcove -----

        /// <summary>Alcove behind the Wisdom opening: floor, side walls, barrel vault and apse. Faces point inwards.</summary>
        public Mesh Alcove => Save("Mesh_WisdomAlcove", () =>
        {
            var mb = new MeshBuilder();
            float w = FloorDimensions.AlcoveHalfWidth, spring = FloorDimensions.WisdomSpring;
            float z0 = 5.9f, z1 = FloorDimensions.AlcoveStraightEnd;

            // Floor slab (outline in XZ).
            var floor = new List<Vector2> { new Vector2(-w, z0), new Vector2(w, z0), new Vector2(w, z1) };
            for (int i = 1; i < 12; i++)
            {
                float a = Mathf.PI * i / 12f;
                floor.Add(new Vector2(Mathf.Cos(a) * w, z1 + Mathf.Sin(a) * w));
            }

            floor.Add(new Vector2(-w, z1));
            mb.UseSubmesh(0);
            mb.ExtrudedPolygon(floor, FloorDimensions.SlabThickness, Matrix4x4.TRS(new Vector3(0f, -FloorDimensions.SlabThickness * 0.5f, 0f), Quaternion.Euler(90f, 0f, 0f), Vector3.one));

            // Barrel-vault cross-section (x, y) from the left foot over the top to the right foot.
            var section = new List<Vector2> { new Vector2(-w, 0f) };
            for (int i = 0; i <= 12; i++)
            {
                float a = Mathf.PI - Mathf.PI * i / 12f;
                section.Add(new Vector2(Mathf.Cos(a) * w, spring + Mathf.Sin(a) * w));
            }

            section.Add(new Vector2(w, 0f));
            mb.UseSubmesh(1);
            for (int i = 0; i < section.Count - 1; i++)
            {
                Vector2 p0 = section[i], p1 = section[i + 1];
                Vector2 mid = (p0 + p1) * 0.5f;
                Vector3 inward = -new Vector3(mid.x, Mathf.Max(0f, mid.y - spring), 0f).normalized;
                if (mid.y < spring) inward = new Vector3(-Mathf.Sign(mid.x), 0f, 0f);
                mb.Quad(new Vector3(p0.x, p0.y, z0), new Vector3(p1.x, p1.y, z0), new Vector3(p1.x, p1.y, z1), new Vector3(p0.x, p0.y, z1), inward, 1.5f);
            }

            // Apse: the same profile revolved through the back half-circle.
            var profile = new List<Vector2> { new Vector2(w, 0f) };
            for (int i = 0; i <= 8; i++)
            {
                float a = Mathf.PI * 0.5f * i / 8f;
                profile.Add(new Vector2(Mathf.Cos(a) * w, spring + Mathf.Sin(a) * w));
            }

            var center = new Vector3(0f, 0f, z1);
            const int steps = 14;
            for (int s = 0; s < steps; s++)
            {
                float t0 = -90f + 180f * s / steps, t1 = -90f + 180f * (s + 1) / steps;
                for (int i = 0; i < profile.Count - 1; i++)
                {
                    Vector2 p0 = profile[i], p1 = profile[i + 1];
                    Vector3 a = center + MeshBuilder.Polar(p0.x, t0, p0.y), b = center + MeshBuilder.Polar(p0.x, t1, p0.y);
                    Vector3 c = center + MeshBuilder.Polar(p1.x, t1, p1.y), d = center + MeshBuilder.Polar(p1.x, t0, p1.y);
                    Vector3 facing = center + Vector3.up * spring - (a + b + c + d) * 0.25f;
                    if (p1.x < 0.001f) mb.Tri(a, b, c, facing, 1.5f);
                    else mb.Quad(a, b, c, d, facing, 1.5f);
                }
            }

            return mb;
        });

        /// <summary>
        /// Soap-bubble veil along the Wisdom sector's shaft edge: a curved band from pillar to pillar, floor to
        /// ceiling, bulging slightly towards the shaft and finely subdivided for the shader's wobble.
        /// UV u runs along the arc, v from floor to ceiling. Faces point towards the shaft.
        /// </summary>
        public Mesh Veil => Save("Mesh_WisdomVeil", () =>
        {
            var mb = new MeshBuilder();
            float half = FloorDimensions.SectorHalfAngle - 2f;
            const float top = FloorDimensions.StoreyHeight;
            const int cols = 56, rows = 24;
            Vector3 Point(float u, float v)
            {
                float a = Mathf.Lerp(-half, half, u);
                float bulge = 0.1f * Mathf.Sin(Mathf.PI * v) * Mathf.Sin(Mathf.PI * u);
                return MeshBuilder.Polar(FloorDimensions.VeilRadius - bulge, a, v * top);
            }

            for (int c = 0; c < cols; c++)
            {
                for (int r = 0; r < rows; r++)
                {
                    float u0 = (float)c / cols, u1 = (float)(c + 1) / cols, v0 = (float)r / rows, v1 = (float)(r + 1) / rows;
                    Vector3 a = Point(u0, v0), b = Point(u1, v0), cc = Point(u1, v1), d = Point(u0, v1);
                    Vector3 facing = -MeshBuilder.Outward(Mathf.Lerp(-half, half, (u0 + u1) * 0.5f));
                    int ia = mb.Vertex(a, -MeshBuilder.Outward(Mathf.Lerp(-half, half, u0)), new Vector2(u0, v0));
                    int ib = mb.Vertex(b, -MeshBuilder.Outward(Mathf.Lerp(-half, half, u1)), new Vector2(u1, v0));
                    int ic = mb.Vertex(cc, -MeshBuilder.Outward(Mathf.Lerp(-half, half, u1)), new Vector2(u1, v1));
                    int id = mb.Vertex(d, -MeshBuilder.Outward(Mathf.Lerp(-half, half, u0)), new Vector2(u0, v1));
                    Vector3 n = Vector3.Cross(b - a, cc - a);
                    if (Vector3.Dot(n, facing) >= 0f) { mb.Triangle(ia, ib, ic); mb.Triangle(ia, ic, id); }
                    else { mb.Triangle(ia, ic, ib); mb.Triangle(ia, id, ic); }
                }
            }

            return mb;
        });

        // ----- Elevator -----

        /// <summary>Elevator cab behind the south opening (faces inward). Submeshes: 0 cab panels, 1 glowing trim.</summary>
        public Mesh ElevatorCab => Save("Mesh_ElevatorCab", () =>
        {
            var mb = new MeshBuilder();
            const float x = 1.12f, zFront = -6.0f, zBack = -7.95f, top = 3.3f;
            mb.Quad(new Vector3(-x, 0f, zBack), new Vector3(x, 0f, zBack), new Vector3(x, top, zBack), new Vector3(-x, top, zBack), Vector3.forward, 1f);
            mb.Quad(new Vector3(-x, 0f, zFront), new Vector3(-x, 0f, zBack), new Vector3(-x, top, zBack), new Vector3(-x, top, zFront), Vector3.right, 1f);
            mb.Quad(new Vector3(x, 0f, zFront), new Vector3(x, 0f, zBack), new Vector3(x, top, zBack), new Vector3(x, top, zFront), Vector3.left, 1f);
            mb.Quad(new Vector3(-x, top, zFront), new Vector3(x, top, zFront), new Vector3(x, top, zBack), new Vector3(-x, top, zBack), Vector3.down, 1f);
            const float zFloor = -6.38f; // overlaps the slab ring under the wall, 2 mm lower to avoid z-fighting
            mb.Box(new Vector3(0f, -0.202f, (zFloor + zBack) * 0.5f), new Vector3(2 * x, 0.4f, zFloor - zBack), 1f);
            // Outside shell so the cab never shows a see-through back face.
            mb.Box(new Vector3(0f, top * 0.5f, zBack - 0.08f), new Vector3(2 * x + 0.3f, top + 0.4f, 0.16f), 1f);
            mb.Box(new Vector3(-x - 0.08f, top * 0.5f, (zFront + zBack) * 0.5f - 0.05f), new Vector3(0.16f, top + 0.4f, zFront - zBack + 0.1f), 1f);
            mb.Box(new Vector3(x + 0.08f, top * 0.5f, (zFront + zBack) * 0.5f - 0.05f), new Vector3(0.16f, top + 0.4f, zFront - zBack + 0.1f), 1f);
            mb.Box(new Vector3(0f, top + 0.08f, (zFront + zBack) * 0.5f - 0.05f), new Vector3(2 * x + 0.3f, 0.16f, zFront - zBack + 0.1f), 1f);
            // A continuous fixed header backs the arch/plaque and closes the exposed spandrels.
            // It is the only header piece: it sits 3 cm behind the tympanum, starts 4 cm above the
            // door leaves and the tympanum sill, and buries its top in the roof shell, so none of its
            // faces is coplanar with another surface (the cause of the shimmering above the doors).
            mb.Box(new Vector3(0f,2.77f,-6.25f),new Vector3(2.70f,1.26f,.12f),1f);
            mb.Box(new Vector3(0f,.15f,zBack+.025f),new Vector3(2.24f,.10f,.04f),1f);
            mb.Box(new Vector3(0f,3.12f,zBack+.025f),new Vector3(2.24f,.12f,.04f),1f);
            foreach(float side in new[]{-1f,1f})
                mb.Box(new Vector3(side*1.10f,1.63f,zBack+.025f),new Vector3(.04f,3.02f,.04f),1f);
            // Glowing strips along the back wall and ceiling.
            mb.UseSubmesh(1);
            mb.Box(new Vector3(0f, 2.2f, zBack + 0.02f), new Vector3(1.6f, 0.05f, 0.03f), 1f);
            mb.Box(new Vector3(0f, top - 0.02f, (zFront + zBack) * 0.5f), new Vector3(0.12f, 0.03f, 1.4f), 1f);
            return mb;
        });

        /// <summary>One sliding door leaf, pivot at its centre bottom. Submeshes: 0 metal, 1 glyph inlay.</summary>
        public Mesh DoorLeaf => Save("Mesh_ElevatorDoorLeaf", () =>
        {
            float w = FloorDimensions.ElevatorHalfWidth + 0.03f;
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, FloorDimensions.ElevatorSpring * 0.5f, 0f), new Vector3(w, FloorDimensions.ElevatorSpring, 0.07f), 1f);
            mb.Box(new Vector3(0f, FloorDimensions.ElevatorSpring * 0.5f, -0.045f), new Vector3(w - 0.16f, FloorDimensions.ElevatorSpring - 0.2f, 0.02f), 1f);
            mb.UseSubmesh(1);
            mb.Box(new Vector3(0f, 1.25f, -0.06f), new Vector3(w - 0.4f, 0.04f, 0.015f), 1f);
            mb.Box(new Vector3(0f, 0.75f, -0.06f), new Vector3(w - 0.4f, 0.04f, 0.015f), 1f);
            return mb;
        });

        /// <summary>Fixed half-round panel above the doors (carries the floor number). Pivot at the spring line.</summary>
        public Mesh Tympanum => Save("Mesh_ElevatorTympanum", () =>
        {
            var mb = new MeshBuilder();
            float w = FloorDimensions.ElevatorHalfWidth + 0.04f;
            mb.ExtrudedPolygon(ArchPanelOutline(w, 0f, 0f, 18), 0.08f, Matrix4x4.identity);
            mb.Box(new Vector3(0f, 0.04f, -0.02f), new Vector3(2f * w, 0.08f, 0.14f), 1f);
            return mb;
        });

        /// <summary>Decorative cap closing the tower above Floor 01, with an open oculus over the shaft.</summary>
        public Mesh Crown => Save("Mesh_TowerCrown", () =>
        {
            var mb = new MeshBuilder();
            mb.RingSector(FloorDimensions.ShaftRadius,FloorDimensions.ShaftRadius+FloorDimensions.FasciaWidth,0f,360f,
                -FloorDimensions.FasciaDepth,-FloorDimensions.SlabThickness,3f,topFace:false,endFaces:false);
            mb.RingSector(FloorDimensions.ShaftRadius, FloorDimensions.WallOuter + 0.3f, 0f, 360f, -FloorDimensions.SlabThickness, 0f, 3f, endFaces: false);
            mb.RingSector(FloorDimensions.ShaftRadius - 0.05f, FloorDimensions.ShaftRadius + 0.25f, 0f, 360f, 0f, 0.5f, 3f, endFaces: false);
            for (int i = 0; i < 12; i++)
            {
                float a = i * 30f + 15f;
                mb.Box(MeshBuilder.Polar(FloorDimensions.WallOuter, a, 0.9f), new Vector3(0.5f, 1.8f, 0.5f), Quaternion.Euler(0f, a, 0f), 1f);
                mb.Box(MeshBuilder.Polar(FloorDimensions.WallOuter, a, 2.1f), new Vector3(0.24f, 0.6f, 0.24f), Quaternion.Euler(45f, a, 45f), 1f);
            }

            return mb;
        });
    }
}
