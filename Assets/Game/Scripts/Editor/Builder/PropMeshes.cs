using System.Collections.Generic;
using UnityEngine;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Low-poly meshes for the interactables, sanctuaries, Floor 21 and decor. Each mesh is saved once
    /// as an asset under Art/Models/Props and shared by every prefab that uses it.
    /// </summary>
    public sealed class PropMeshes
    {
        private const string Folder = BuildPaths.Models + "/Props";
        private readonly BuildContext ctx;

        public PropMeshes(BuildContext ctx)
        {
            this.ctx = ctx;
        }

        private Mesh Save(string name, System.Func<MeshBuilder> build) =>
            ctx.GetOrCreate($"{Folder}/{name}.asset", () => build().Build(name));

        private static List<Vector2> P(params float[] xy)
        {
            var list = new List<Vector2>();
            for (int i = 0; i < xy.Length; i += 2) list.Add(new Vector2(xy[i], xy[i + 1]));
            return list;
        }

        private static List<Vector2> Circle(float radius, int segments, Vector2 center, float startDeg = 0f, float endDeg = 360f, bool closed = true)
        {
            var list = new List<Vector2>();
            int count = closed ? segments : segments + 1;
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.Lerp(startDeg, endDeg, (float)i / segments) * Mathf.Deg2Rad;
                list.Add(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }

            return list;
        }

        /// <summary>Flat ring in the XY plane made of convex pieces (ear clipping needs simple polygons).</summary>
        private static void FlatRing(MeshBuilder mb, float inner, float outer, float depth, int segments, Matrix4x4 m, float fromDeg = 0f, float toDeg = 360f)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = Mathf.Lerp(fromDeg, toDeg, (float)i / segments) * Mathf.Deg2Rad;
                float a1 = Mathf.Lerp(fromDeg, toDeg, (float)(i + 1) / segments) * Mathf.Deg2Rad;
                var quad = new List<Vector2>
                {
                    new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * inner, new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * outer,
                    new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * outer, new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * inner,
                };
                mb.ExtrudedPolygon(quad, depth, m);
            }
        }

        // ----- Knowledge symbols (shape, not only colour, tells the states apart) -----

        /// <summary>Unknown: an open ring with a small hollow diamond, the "unanswered" eye.</summary>
        public Mesh SymbolUnknown => Save("Mesh_Symbol_Unknown", () =>
        {
            var mb = new MeshBuilder();
            FlatRing(mb, 0.11f, 0.14f, 0.025f, 20, Matrix4x4.identity, 110f, 430f);
            mb.ExtrudedPolygon(P(0f, -0.06f, 0.045f, 0f, 0f, 0.06f, -0.045f, 0f), 0.03f, Matrix4x4.identity);
            return mb;
        });

        /// <summary>Confirmed Light: a radiant eight-pointed star around a full disc.</summary>
        public Mesh SymbolLight => Save("Mesh_Symbol_Light", () =>
        {
            var mb = new MeshBuilder();
            var star = new List<Vector2>();
            for (int i = 0; i < 16; i++)
            {
                float r = i % 2 == 0 ? 0.16f : 0.065f;
                float a = (90f + i * 22.5f) * Mathf.Deg2Rad;
                star.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }

            mb.ExtrudedPolygon(star, 0.02f, Matrix4x4.identity);
            mb.ExtrudedPolygon(Circle(0.055f, 14, Vector2.zero), 0.04f, Matrix4x4.identity);
            return mb;
        });

        /// <summary>Confirmed Night: a crescent pierced by a small diamond.</summary>
        public Mesh SymbolNight => Save("Mesh_Symbol_Night", () =>
        {
            var mb = new MeshBuilder();
            var crescent = new List<Vector2>();
            crescent.AddRange(Circle(0.15f, 20, Vector2.zero, 60f, 300f, false));
            List<Vector2> inner = Circle(0.12f, 16, new Vector2(0.065f, 0f), 280f, 80f, false);
            crescent.AddRange(inner);
            mb.ExtrudedPolygon(crescent, 0.025f, Matrix4x4.identity);
            mb.ExtrudedPolygon(P(0.08f, -0.035f, 0.105f, 0f, 0.08f, 0.035f, 0.055f, 0f), 0.03f, Matrix4x4.identity);
            return mb;
        });

        // ----- Inscription tablet -----

        /// <summary>Low lectern base (stone). Pivot on the floor.</summary>
        public Mesh TabletStand => Save("Mesh_TabletStand", () =>
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, 0.06f, 0f), new Vector3(0.95f, 0.12f, 0.6f), 0.7f);
            mb.Box(new Vector3(0f, 0.45f, 0.03f), new Vector3(0.46f, 0.7f, 0.3f), 0.7f);
            mb.Box(new Vector3(0f, 0.82f, 0.02f), new Vector3(0.7f, 0.1f, 0.42f), 0.7f);
            mb.Box(new Vector3(0f, 0.18f, 0f), new Vector3(0.66f, 0.12f, 0.44f), 0.7f);
            return mb;
        });

        /// <summary>The tilted slab itself (horizontal here, the prefab tilts it). Submeshes: 0 stone, 1 engraved border.</summary>
        public Mesh TabletSlab => Save("Mesh_TabletSlab", () =>
        {
            var mb = new MeshBuilder();
            mb.Box(Vector3.zero, new Vector3(1.0f, 0.08f, 0.66f), 0.7f);
            mb.UseSubmesh(1);
            mb.Box(new Vector3(0f, 0.041f, 0.3f), new Vector3(0.9f, 0.004f, 0.018f), 1f);
            // The lower edge carries the raised status plaque instead of a glowing strip.
            mb.Box(new Vector3(0.45f, 0.041f, 0f), new Vector3(0.018f, 0.004f, 0.6f), 1f);
            mb.Box(new Vector3(-0.45f, 0.041f, 0f), new Vector3(0.018f, 0.004f, 0.6f), 1f);
            return mb;
        });

        // ----- Treasure chest -----

        public const float ChestWidth = 0.9f, ChestDepth = 0.56f, ChestHeight = 0.48f, LidRadius = 0.28f, LidBandInset = 0.004f;

        /// <summary>Chest body. Submeshes: 0 wood, 1 metal bands, 2 interior glow. Pivot on the floor, front faces -Z.</summary>
        public Mesh ChestBase => Save("Mesh_ChestBase", () =>
        {
            var mb = new MeshBuilder();
            const float w = ChestWidth, d = ChestDepth, h = ChestHeight, t = 0.05f;
            mb.Box(new Vector3(0f, 0.03f, 0f), new Vector3(w, 0.06f, d), 0.5f);
            mb.Box(new Vector3(0f, h * 0.5f, -d * 0.5f + t * 0.5f), new Vector3(w, h, t), 0.5f);
            mb.Box(new Vector3(0f, h * 0.5f, d * 0.5f - t * 0.5f), new Vector3(w, h, t), 0.5f);
            mb.Box(new Vector3(-w * 0.5f + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d - 2 * t), 0.5f);
            mb.Box(new Vector3(w * 0.5f - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d - 2 * t), 0.5f);
            mb.UseSubmesh(1);
            foreach (float x in new[] { -0.3f, 0.3f })
            {
                mb.Box(new Vector3(x, h * 0.5f, 0f), new Vector3(0.07f, h + 0.01f, d + 0.02f), 0.5f);
            }

            mb.Box(new Vector3(0f, 0.04f, 0f), new Vector3(w + 0.02f, 0.06f, d + 0.02f), 0.5f);
            mb.Box(new Vector3(0f, h - 0.1f, -d * 0.5f - 0.012f), new Vector3(0.14f, 0.16f, 0.03f), 0.5f);
            mb.UseSubmesh(2);
            mb.Quad(new Vector3(-w * 0.5f + t, h - 0.12f, -d * 0.5f + t), new Vector3(w * 0.5f - t, h - 0.12f, -d * 0.5f + t),
                new Vector3(w * 0.5f - t, h - 0.12f, d * 0.5f - t), new Vector3(-w * 0.5f + t, h - 0.12f, d * 0.5f - t), Vector3.up, 0.5f);
            return mb;
        });

        /// <summary>Barrel lid; pivot on the hinge line at the back top edge (lid extends towards -Z). Submeshes: 0 wood, 1 metal.</summary>
        public Mesh ChestLid => Save("Mesh_ChestLid", () =>
        {
            var mb = new MeshBuilder();
            // Outline in (z, y) of the half-round lid; rotated so that u -> z and extrusion -> x.
            List<Vector2> Outline(float r)
            {
                var o = new List<Vector2>();
                for (int i = 0; i <= 10; i++)
                {
                    float a = Mathf.PI * i / 10f;
                    o.Add(new Vector2(-ChestDepth * 0.5f + Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.75f));
                }

                return o;
            }

            Matrix4x4 m = Matrix4x4.Rotate(Quaternion.Euler(0f, -90f, 0f));
            mb.ExtrudedPolygon(Outline(LidRadius), ChestWidth, m);
            mb.UseSubmesh(1);
            // each band's flat underside sits a few millimetres inside the lid, so it is never coplanar
            // with the lid's own underside (which z-fought as jagged bronze streaks inside the opened lid).
            foreach (float x in new[] { -0.3f, 0.3f })
            {
                mb.ExtrudedPolygon(Outline(LidRadius + 0.012f), 0.07f, Matrix4x4.Translate(new Vector3(x, LidBandInset, 0f)) * m);
            }

            mb.Box(new Vector3(0f, 0.02f, -ChestDepth - 0.01f), new Vector3(0.12f, 0.1f, 0.03f), 0.5f);
            return mb;
        });

        /// <summary>Stone pedestal that raises the chest to a comfortable height. Pivot on the floor; top at <see cref="ChestPedestalHeight"/>.</summary>
        public const float ChestPedestalHeight = 0.42f;

        public Mesh ChestPedestal => Save("Mesh_ChestPedestal", () =>
        {
            var mb = new MeshBuilder();
            const float h = ChestPedestalHeight;
            mb.Box(new Vector3(0f, 0.06f, 0f), new Vector3(1.12f, 0.12f, 0.78f), 0.7f);
            mb.Box(new Vector3(0f, 0.2f, 0f), new Vector3(0.92f, 0.18f, 0.62f), 0.7f);
            mb.Box(new Vector3(0f, h - 0.06f, 0f), new Vector3(1.06f, 0.12f, 0.72f), 0.7f);
            return mb;
        });

        // ----- Elevator controls -----

        /// <summary>Panel plate facing -Z. Submeshes: 0 metal, 1 glowing frame, 2 warm-gold top cap.</summary>
        public Mesh ElevatorPanelPlate => Save("Mesh_ElevatorPanelPlate", PanelPlate);

        /// <summary>top of the plate and of its header divider (mesh units; the plate is scaled 2.6 × 2.5).</summary>
        public const float PanelPlateTop = 0.35f, PanelDividerY = 0.215f, PanelDividerHalf = 0.006f;
        public const float PanelCapHeight = 0.016f;

        /// <summary>
        /// One continuous dark plate, finished with a shallow gold cap touching its top edge.
        /// </summary>
        public static MeshBuilder PanelPlate()
        {
            var mb = new MeshBuilder();
            const float bottom = -0.33f;
            mb.Box(new Vector3(0f, (bottom + PanelPlateTop) * 0.5f, 0.015f), new Vector3(0.36f, PanelPlateTop - bottom, 0.03f), 1f);
            mb.UseSubmesh(1);
            // Upper light strip divides the FLOOR header from the destination grid (below the header text).
            mb.Box(new Vector3(0f, PanelDividerY, -0.002f), new Vector3(0.3f, PanelDividerHalf * 2, 0.01f), 1f);
            mb.Box(new Vector3(0f, -0.31f, -0.002f), new Vector3(0.3f, 0.012f, 0.01f), 1f);
            mb.UseSubmesh(2);
            mb.Box(new Vector3(0f, PanelPlateTop + PanelCapHeight * 0.5f, 0.0125f), new Vector3(0.376f, PanelCapHeight, 0.035f), 1f);
            return mb;
        }

        /// <summary>Rectangular push button facing -Z. Submeshes: 0 bezel, 1 inset face.</summary>
        public Mesh ElevatorButton => Save("Mesh_ElevatorButtonRectangular", () =>
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0,0,-.012f),new Vector3(.245f,.125f,.024f),1f);
            mb.UseSubmesh(1);
            mb.Box(new Vector3(0,0,-.027f),new Vector3(.225f,.105f,.008f),1f);
            return mb;
        });

        // ----- Elixir -----

        public Mesh ElixirPedestal => Save("Mesh_ElixirPedestal", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0.24f, 0f, 0.24f, 0.08f, 0.16f, 0.12f, 0.11f, 0.2f, 0.09f, 0.78f, 0.15f, 0.84f, 0.2f, 0.9f, 0.2f, 0.95f, 0f, 0.95f), 8, false, Vector3.zero, true, false);
            return mb;
        });

        public Mesh BottleGlass => Save("Mesh_ElixirBottle", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0.0f, 0f, 0.07f, 0f, 0.088f, 0.03f, 0.088f, 0.12f, 0.055f, 0.17f, 0.026f, 0.195f, 0.026f, 0.245f, 0.034f, 0.255f, 0.0f, 0.255f), 14, true, Vector3.zero, false, false);
            return mb;
        });

        public Mesh BottleLiquid => Save("Mesh_ElixirLiquid", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0f, 0.008f, 0.074f, 0.008f, 0.08f, 0.03f, 0.08f, 0.115f, 0f, 0.118f), 14, true, Vector3.zero, false, false);
            return mb;
        });

        public Mesh BottleStopper => Save("Mesh_ElixirStopper", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0f, 0.24f, 0.022f, 0.24f, 0.03f, 0.27f, 0.018f, 0.295f, 0f, 0.3f), 8, false, Vector3.zero, false, false);
            return mb;
        });

        // ----- Artifact -----

        public Mesh ArtifactPedestal => Save("Mesh_ArtifactPedestal", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0.28f, 0f, 0.28f, 0.1f, 0.2f, 0.14f, 0.14f, 0.2f, 0.12f, 0.72f, 0.2f, 0.8f, 0.26f, 0.86f, 0.26f, 0.9f, 0f, 0.9f), 6, false, Vector3.zero, true, false);
            return mb;
        });

        /// <summary>Reliquary lantern artifact (a complete object). Submeshes: 0 metal frame, 1 glowing core.</summary>
        public Mesh Artifact => Save("Mesh_Artifact_Reliquary", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0f, 0f, 0.1f, 0f, 0.12f, 0.03f, 0.08f, 0.05f, 0f, 0.05f), 6, false, Vector3.zero, false, false);
            mb.Lathe(P(0f, 0.3f, 0.08f, 0.3f, 0.11f, 0.33f, 0.04f, 0.38f, 0.02f, 0.44f, 0f, 0.45f), 6, false, Vector3.zero, false, false);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + 45f;
                mb.Box(MeshBuilder.Polar(0.085f, a, 0.175f), new Vector3(0.018f, 0.26f, 0.018f), Quaternion.Euler(0f, a, 0f), 0.3f);
            }

            mb.UseSubmesh(1);
            var sphere = new List<Vector2>();
            for (int i = 0; i <= 8; i++)
            {
                float a = -Mathf.PI * 0.5f + Mathf.PI * i / 8f;
                sphere.Add(new Vector2(Mathf.Cos(a) * 0.055f, 0.175f + Mathf.Sin(a) * 0.055f));
            }

            mb.Lathe(sphere, 10, true, Vector3.zero, false, false);
            return mb;
        });

        // ----- Gem -----

        /// <summary>Classic faceted cut, pivot at its centre.</summary>
        public Mesh Gem => Save("Mesh_Gem", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0f, -0.1f, 0.085f, 0f, 0.07f, 0.035f, 0.035f, 0.05f, 0f, 0.05f), 8, false, Vector3.zero, false, false);
            return mb;
        });

        // ----- Sanctuary -----

        public Mesh SanctuaryDais => Save("Mesh_SanctuaryDais", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(1.12f, 0f, 1.12f, 0.1f, 0.96f, 0.1f, 0.96f, 0.2f, 0f, 0.2f), 16, false, Vector3.zero, false, false);
            return mb;
        });

        /// <summary>Golden inlay ring on the dais (lit by the restoration).</summary>
        public Mesh SanctuaryInlay => Save("Mesh_SanctuaryInlay", () =>
        {
            var mb = new MeshBuilder();
            mb.RingSector(0.7f, 0.78f, 0f, 360f, 0.2f, 0.212f, 10f, bottomFace: false, endFaces: false);
            mb.RingSector(1.0f, 1.05f, 0f, 360f, 0.1f, 0.112f, 10f, bottomFace: false, endFaces: false);
            return mb;
        });

        /// <summary>Altar column with a socket bowl at y = 1.05. Pivot on the floor.</summary>
        public Mesh SanctuaryAltar => Save("Mesh_SanctuaryAltar", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0.3f, 0f, 0.3f, 0.08f, 0.2f, 0.14f, 0.15f, 0.22f, 0.13f, 0.82f, 0.2f, 0.9f, 0.26f, 0.98f, 0.16f, 1.0f, 0.06f, 0.96f, 0f, 0.96f), 8, false, Vector3.zero, true, false);
            return mb;
        });

        /// <summary>One third of the halo arc standing behind the altar, recentred on its pivot.</summary>
        public Mesh HaloPiece(int index, out Vector3 pivot)
        {
            float from = -90f + index * 60f, to = from + 60f;
            Quaternion stand = Quaternion.Euler(-90f, 0f, 0f);
            Vector3 center = stand * MeshBuilder.Polar(0.91f, (from + to) * 0.5f, 0f);
            pivot = center;
            return Save($"Mesh_SanctuaryHalo_{index}", () =>
            {
                var piece = new MeshBuilder();
                piece.RingSector(0.84f, 0.98f, from + 0.6f, to - 0.6f, -0.05f, 0.05f, 6f);
                var shifted = new MeshBuilder();
                shifted.Append(piece, Matrix4x4.Translate(-center) * Matrix4x4.Rotate(stand));
                return shifted;
            });
        }

        public Mesh SanctuaryPillar => Save("Mesh_SanctuaryPillar", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0.2f, 0f, 0.2f, 0.12f, 0.14f, 0.16f, 0.12f, 1.4f, 0.17f, 1.46f, 0.17f, 1.52f, 0f, 1.52f), 8, false, Vector3.zero, true, false);
            return mb;
        });

        public Mesh SanctuaryPillarCap => Save("Mesh_SanctuaryPillarCap", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0f, -0.08f, 0.17f, -0.08f, 0.22f, 0.02f, 0.08f, 0.12f, 0f, 0.16f), 8, false, Vector3.zero, false, false);
            return mb;
        });

        /// <summary>Small floating crystal used for the sanctuary's lit pillar caps and Floor 21.</summary>
        public Mesh ShardCrystal => Save("Mesh_ShardCrystal", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0f, -0.25f, 0.08f, -0.05f, 0.08f, 0.12f, 0f, 0.32f), 6, false, Vector3.zero, false, false);
            return mb;
        });

        /// <summary>Stele for an Wisdom Area without a sanctuary. Submeshes: 0 stone, 1 engraving glow.</summary>
        public Mesh WisdomStele => Save("Mesh_WisdomStele", () =>
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, 0.08f, 0f), new Vector3(1.0f, 0.16f, 0.5f), 0.7f);
            mb.ExtrudedPolygon(ArchitectureMeshes.ArchPanelOutline(0.36f, 0.16f, 1.25f, 12), 0.16f, Matrix4x4.identity);
            mb.UseSubmesh(1);
            mb.ExtrudedPolygon(ArchitectureMeshes.ArchPanelOutline(0.27f, 0.35f, 1.2f, 10), 0.02f, Matrix4x4.Translate(new Vector3(0f, 0f, -0.085f)));
            return mb;
        });

        public Mesh RubblePile => Save("Mesh_RubblePile", () =>
        {
            var mb = new MeshBuilder();
            var random = new System.Random(7);
            for (int i = 0; i < 9; i++)
            {
                float a = (float)random.NextDouble() * 360f, r = 0.1f + (float)random.NextDouble() * 0.7f;
                float s = 0.12f + (float)random.NextDouble() * 0.22f;
                mb.Rock(MeshBuilder.Polar(r, a, s * 0.35f), new Vector3(s * 1.4f, s, s * 1.2f), 100 + i, Quaternion.Euler(0f, a * 2f, (float)random.NextDouble() * 25f));
            }

            return mb;
        });

        // ----- Floor 21 -----

        public const float PlatformRadius = 1.8f;

        /// <summary>Foundation floor with a shallow ring pit around the platform. Submeshes: 0 floor, 1 trim, 2 inlay.</summary>
        public Mesh FoundationFloor => Save("Mesh_FoundationFloor", () =>
        {
            var mb = new MeshBuilder();
            mb.RingSector(PlatformRadius + 0.25f, FloorDimensions.WallOuter, 0f, 360f, -0.6f, 0f, 3f, topSubmesh: 0, sideSubmesh: 1, outerFace: false, endFaces: false);
            mb.UseSubmesh(1);
            mb.RingSector(0f, PlatformRadius + 0.25f, 0f, 360f, -0.6f, -0.35f, 6f, innerFace: false, outerFace: false, endFaces: false);
            mb.UseSubmesh(2);
            for (int i = 0; i < 6; i++)
            {
                float a = 30f + i * 60f;
                mb.Box(MeshBuilder.Polar(3.3f, a, 0.004f), new Vector3(0.08f, 0.01f, 2.2f), Quaternion.Euler(0f, a, 0f), 1f);
            }

            mb.RingSector(2.35f, 2.45f, 0f, 360f, 0f, 0.008f, 4f, bottomFace: false, endFaces: false);
            mb.RingSector(4.45f, 4.55f, 0f, 360f, 0f, 0.008f, 4f, bottomFace: false, endFaces: false);
            return mb;
        });

        /// <summary>Ascension platform disc; pivot at the top centre. Submeshes: 0 stone/metal, 1 glyph inlay (emission animated).</summary>
        public Mesh AscensionDisc => Save("Mesh_AscensionDisc", () =>
        {
            var mb = new MeshBuilder();
            const float r = PlatformRadius;
            mb.Lathe(P(r * 0.55f, -0.7f, r * 0.9f, -0.5f, r, -0.3f, r, -0.05f, r - 0.08f, 0f, 0f, 0f), 24, false, Vector3.zero, true, false);
            mb.UseSubmesh(1);
            mb.RingSector(r - 0.3f, r - 0.2f, 0f, 360f, 0f, 0.01f, 5f, bottomFace: false, endFaces: false);
            mb.RingSector(0.6f, 0.68f, 0f, 360f, 0f, 0.01f, 8f, bottomFace: false, endFaces: false);
            for (int i = 0; i < 6; i++)
            {
                float a = 30f + i * 60f;
                mb.Box(MeshBuilder.Polar(1.08f, a, 0.005f), new Vector3(0.06f, 0.01f, 0.8f), Quaternion.Euler(0f, a, 0f), 1f);
            }

            return mb;
        });

        public Mesh ActivatorPedestal => Save("Mesh_ActivatorPedestal", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0.22f, 0f, 0.22f, 0.06f, 0.12f, 0.1f, 0.09f, 0.85f, 0.18f, 0.92f, 0.12f, 0.98f, 0f, 0.98f), 6, false, Vector3.zero, true, false);
            return mb;
        });

        public Mesh Orb => Save("Mesh_Orb", () =>
        {
            var mb = new MeshBuilder();
            var sphere = new List<Vector2>();
            for (int i = 0; i <= 10; i++)
            {
                float a = -Mathf.PI * 0.5f + Mathf.PI * i / 10f;
                sphere.Add(new Vector2(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f));
            }

            mb.Lathe(sphere, 16, true, Vector3.zero, false, false);
            return mb;
        });

        /// <summary>Monument obelisk; the floating crystal is a separate mesh. Submeshes: 0 stone, 1 glowing inlay.</summary>
        public Mesh MonumentBody => Save("Mesh_MonumentBody", () =>
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, 0.15f, 0f), new Vector3(1.1f, 0.3f, 1.1f), 1f);
            mb.Box(new Vector3(0f, 0.38f, 0f), new Vector3(0.9f, 0.16f, 0.9f), 1f);
            mb.Lathe(P(0.42f, 0.46f, 0.3f, 2.5f, 0.38f, 2.6f, 0.38f, 2.7f, 0f, 2.7f), 4, false, Vector3.zero, false, false);
            mb.UseSubmesh(1);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + 45f;
                Quaternion rot = Quaternion.Euler(0f, a, 0f) * Quaternion.Euler(-2.8f, 0f, 0f);
                mb.Box(MeshBuilder.Polar(0.27f, a, 1.5f), new Vector3(0.06f, 1.7f, 0.04f), rot, 1f);
            }

            mb.RingSector(0.39f, 0.4f, 0f, 360f, 2.6f, 2.66f, 90f, endFaces: false);
            return mb;
        });

        public Mesh MonumentCrystal => Save("Mesh_MonumentCrystal", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0f, -0.45f, 0.2f, -0.1f, 0.2f, 0.2f, 0f, 0.55f), 6, false, Vector3.zero, false, false);
            return mb;
        });

        public Mesh HazeDisc => Save("Mesh_HazeDisc", () =>
        {
            var mb = new MeshBuilder();
            const int rings = 6, segments = 32;
            float radius = FloorDimensions.WallInner;
            for (int r = 0; r < rings; r++)
            {
                float r0 = radius * r / rings, r1 = radius * (r + 1) / rings;
                for (int s = 0; s < segments; s++)
                {
                    float a0 = s * 360f / segments, a1 = (s + 1) * 360f / segments;
                    Vector3 A = MeshBuilder.Polar(r0, a0, 0f), B = MeshBuilder.Polar(r1, a0, 0f), C = MeshBuilder.Polar(r1, a1, 0f), D = MeshBuilder.Polar(r0, a1, 0f);
                    Vector2 uv(Vector3 p) => new Vector2(p.x / (2 * radius) + 0.5f, p.z / (2 * radius) + 0.5f);
                    if (r == 0)
                    {
                        // Centre fan with radial UVs (the shader fades by distance from UV 0.5, 0.5).
                        int ia = mb.Vertex(A, Vector3.up, uv(A)), ib = mb.Vertex(B, Vector3.up, uv(B)), ic = mb.Vertex(C, Vector3.up, uv(C));
                        if (Vector3.Dot(Vector3.Cross(B - A, C - A), Vector3.up) > 0f) mb.Triangle(ia, ib, ic);
                        else mb.Triangle(ia, ic, ib);
                    }
                    else
                    {
                        mb.Quad(A, B, C, D, Vector3.up, uv(A), uv(B), uv(C), uv(D));
                    }
                }
            }

            return mb;
        });

        /// <summary>1 x 1 quad lying flat (faces up), UV 0..1. Used for glow decals such as the target ring.</summary>
        public Mesh FlatQuad => Save("Mesh_FlatQuad", () =>
        {
            var mb = new MeshBuilder();
            mb.Quad(new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f), Vector3.up,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f));
            return mb;
        });

        /// <summary>Upright 1 x 1 quad facing -Z (pivot at its bottom centre), UV 0..1. Used for light shafts.</summary>
        public Mesh UprightQuad => Save("Mesh_UprightQuad", () =>
        {
            var mb = new MeshBuilder();
            mb.Quad(new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(0.5f, 1f, 0f), new Vector3(-0.5f, 1f, 0f), Vector3.back,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f));
            return mb;
        });

        // ----- Decor -----

        public Mesh CandleCluster => Save("Mesh_CandleCluster", () =>
        {
            var mb = new MeshBuilder();
            var random = new System.Random(3);
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f + (float)random.NextDouble() * 30f, r = i == 0 ? 0f : 0.12f + (float)random.NextDouble() * 0.06f;
                float h = 0.12f + (float)random.NextDouble() * 0.2f;
                Vector3 c = MeshBuilder.Polar(r, a, 0f);
                mb.Lathe(P(0.028f, 0f, 0.028f, h, 0f, h), 6, false, c, false, false);
            }

            return mb;
        });

        public Mesh CrystalCluster => Save("Mesh_CrystalCluster", () =>
        {
            var mb = new MeshBuilder();
            var random = new System.Random(11);
            for (int i = 0; i < 6; i++)
            {
                float h = 0.35f + (float)random.NextDouble() * 0.6f, w = 0.06f + (float)random.NextDouble() * 0.05f;
                var piece = new MeshBuilder();
                piece.Lathe(P(w, 0f, w, h * 0.75f, 0f, h), 6, false, Vector3.zero, false, false);
                Quaternion tilt = Quaternion.Euler((float)random.NextDouble() * 40f - 20f, i * 60f, (float)random.NextDouble() * 40f - 20f);
                mb.Append(piece, Matrix4x4.TRS(MeshBuilder.Polar(0.08f * i % 0.25f, i * 60f, 0f), tilt, Vector3.one));
            }

            return mb;
        });

        public Mesh Urn => Save("Mesh_Urn", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0.1f, 0f, 0.16f, 0.08f, 0.2f, 0.25f, 0.14f, 0.42f, 0.09f, 0.48f, 0.12f, 0.52f, 0f, 0.52f), 8, false, Vector3.zero, true, false);
            return mb;
        });

        public Mesh StatueFragment => Save("Mesh_StatueFragment", () =>
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, 0.2f, 0f), new Vector3(0.6f, 0.4f, 0.6f), 0.7f);
            mb.Lathe(P(0.18f, 0.4f, 0.22f, 0.9f, 0.16f, 1.3f, 0f, 1.3f), 6, false, Vector3.zero, false, false);
            mb.Rock(new Vector3(0.45f, 0.1f, 0.2f), new Vector3(0.3f, 0.2f, 0.25f), 4, Quaternion.identity);
            return mb;
        });

        public Mesh FloatingStone(int seed) => Save($"Mesh_FloatingStone_{seed}", () =>
        {
            var mb = new MeshBuilder();
            mb.Rock(Vector3.zero, new Vector3(0.5f, 0.35f, 0.45f), seed, Quaternion.identity);
            return mb;
        });

        public Mesh Brazier => Save("Mesh_Brazier", () =>
        {
            var mb = new MeshBuilder();
            mb.Lathe(P(0f, 0f, 0.06f, 0f, 0.05f, 0.1f, 0.14f, 0.2f, 0.15f, 0.26f, 0.12f, 0.24f, 0f, 0.2f), 8, false, Vector3.zero, false, false);
            // Wall bracket: from the stem back (-Z, towards the wall the brazier faces away from) into the
            // pilaster face 0.15 behind the bowl's axis, embedded slightly so no gap shows.
            mb.Box(new Vector3(0f, 0.05f, -0.08f), new Vector3(0.05f, 0.05f, 0.2f), 0.3f);
            return mb;
        });

        public Mesh PuddlePlane => Save("Mesh_Puddle", () =>
        {
            var mb = new MeshBuilder();
            var outline = new List<Vector2>();
            var random = new System.Random(5);
            for (int i = 0; i < 14; i++)
            {
                float a = i * Mathf.PI * 2f / 14f;
                float r = 1f + (float)random.NextDouble() * 0.25f;
                outline.Add(new Vector2(Mathf.Cos(a) * r * 1.3f, Mathf.Sin(a) * r * 0.7f));
            }

            mb.ExtrudedPolygon(outline, 0.01f, Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f)));
            return mb;
        });
    }
}
