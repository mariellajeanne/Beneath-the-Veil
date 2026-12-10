using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Procedural placement of the per-theme floor decor. Ground and floating pieces stand at the centres of the
    /// wall bays between pilasters (never on a pilaster, rib, brazier or elevator/Wisdom opening), and each piece is
    /// pulled in from the wall by its own mesh extents so no vertex reaches the wall, the window sills or the
    /// pilaster bases. Ground pieces stay outside the walking line; ceiling pieces hang between the ceiling ribs.
    /// The same layout drives the builder and <see cref="Apply"/>, which re-places the existing decor prefabs in place.
    /// </summary>
    public static class DecorPlacement
    {
        /// <summary>Every decor vertex stays at least this far inside the wall (window sills reach in to 0.24 m from it).</summary>
        public const float WallGap = 0.36f;
        /// <summary>Upright ground decor keeps its inner edge outside this radius (the walkway the guidance wisp follows is 4.6).</summary>
        public const float PathEdge = 4.85f;
        /// <summary>Radius of the crystals hanging from the ceiling over the walkway (Hollow floors).</summary>
        public const float HangingRadius = 3.7f;
        public const float MaxRadius = FloorDimensions.WallInner - WallGap;
        /// <summary>Floating pieces drift above head height (the player stands 1.8 m) and below the ceiling.</summary>
        public const float HeadClear = 1.9f, CeilingClear = 0.12f;

        /// <summary>Bay centres outside the Wisdom sector and away from the elevator, ascending.</summary>
        public static readonly float[] Bays = BayCentres();

        /// <summary>
        /// The six decor spots in the order the themes use them. Spots 1 and 3 are the two bays without a blind window
        /// (73° and 287°), where Reliquary's tall statue fragments stand.
        /// </summary>
        public static readonly float[] Spots = { Bays[1], Bays[0], Bays[2], Bays[5], Bays[3], Bays[4] };

        public struct Piece
        {
            public string Name;
            public float Angle, Radius, Height, Scale;
            public Vector3 Euler;
            public bool Floating, Flat;
        }

        private static float[] BayCentres()
        {
            float[] p = FloorDimensions.PilasterAngles;
            var bays = new List<float>();
            for (int i = 0; i < p.Length; i++)
            {
                float a0 = p[i], a1 = i + 1 < p.Length ? p[i + 1] : p[0] + 360f;
                float mid = Mathf.Repeat((a0 + a1) * 0.5f, 360f);
                bool inSector = Mathf.Abs(Mathf.DeltaAngle(mid, FloorDimensions.WisdomAngle)) < FloorDimensions.SectorHalfAngle;
                bool atElevator = Mathf.Abs(Mathf.DeltaAngle(mid, FloorDimensions.ElevatorAngle)) < FloorDimensions.ElevatorHalfAngle + 5f;
                if (!inSector && !atElevator) bays.Add(mid);
            }

            bays.Sort();
            return bays.ToArray();
        }

        /// <summary>The nominal layout of a theme's mesh pieces, in the order the builder creates them.</summary>
        public static List<Piece> Layout(int themeIndex)
        {
            var pieces = new List<Piece>();
            switch (themeIndex)
            {
                case 0:
                    foreach (float a in Spots) pieces.Add(new Piece { Name = "Candles", Angle = a, Radius = 5.55f, Euler = new Vector3(0f, a * 3f, 0f), Scale = 1f });
                    break;
                case 1:
                    foreach (float a in Spots) pieces.Add(new Piece { Name = "Crystals", Angle = a, Radius = 5.6f, Euler = new Vector3(0f, a * 2f, 0f), Scale = 1.2f });
                    pieces.Add(new Piece { Name = "CeilingCrystals", Angle = Bays[0], Radius = 5.4f, Height = FloorDimensions.StoreyHeight, Euler = new Vector3(180f, 0f, 0f), Scale = 1f });
                    break;
                case 2:
                    for (int i = 0; i < Spots.Length; i++)
                    {
                        bool statue = i == 1 || i == 3;
                        pieces.Add(new Piece { Name = statue ? "StatueFragment" : "Urn", Angle = Spots[i], Radius = 5.45f, Euler = new Vector3(0f, Spots[i] + 180f, 0f), Scale = 1f });
                    }

                    break;
                case 3:
                    // Puddles lie along the walkway (long axis tangential) so they never run into the wall or the shaft.
                    pieces.Add(new Piece { Name = "Puddle_East", Angle = Bays[1], Radius = 4.6f, Height = 0.006f, Euler = new Vector3(0f, Bays[1], 0f), Scale = 1f, Flat = true });
                    pieces.Add(new Piece { Name = "Puddle_West", Angle = Bays[4], Radius = 4.6f, Height = 0.006f, Euler = new Vector3(0f, Bays[4], 0f), Scale = 1f, Flat = true });
                    // Drifting stones float above head height; Settle keeps them under the ceiling.
                    for (int i = 0; i < 4; i++) pieces.Add(new Piece { Name = "FloatingStone", Angle = Spots[i], Radius = 5.2f, Height = 2.45f + 0.14f * i, Scale = 1f, Floating = true });
                    break;
                default:
                    for (int i = 0; i < 6; i++)
                    {
                        pieces.Add(new Piece { Name = "FloatingStone", Angle = Spots[i], Radius = 5.1f, Height = 2.2f + 0.25f * (i % 3), Euler = new Vector3(i * 23f, i * 47f, 0f),
                            Scale = 0.7f + 0.15f * (i % 3), Floating = true });
                    }

                    foreach (float a in new[] { Bays[2], Bays[3], Bays[5] })
                    {
                        pieces.Add(new Piece { Name = "HangingCrystals", Angle = a, Radius = HangingRadius, Height = FloorDimensions.StoreyHeight, Euler = new Vector3(180f, a, 0f), Scale = 1f });
                    }

                    break;
            }

            return pieces;
        }

        /// <summary>Local position of a piece, pulled in from the wall by its mesh so every vertex keeps <see cref="WallGap"/>.</summary>
        public static Vector3 Settle(Piece piece, Mesh mesh)
        {
            Vector3 radial = MeshBuilder.Polar(1f, piece.Angle, 0f);
            float radius = piece.Radius, height = piece.Height;
            if (mesh == null) return radial * radius + Vector3.up * height;

            Vector3[] vertices = mesh.vertices;
            if (piece.Floating)
            {
                // Floating pieces spin and bob, so they are cleared by their bounding sphere.
                float reach = vertices.Length == 0 ? 0f : vertices.Max(v => v.magnitude) * piece.Scale;
                radius = Mathf.Min(radius, MaxRadius - reach);
                height = Mathf.Clamp(height, HeadClear + reach, FloorDimensions.StoreyHeight - CeilingClear - reach);
            }
            else
            {
                Quaternion rotation = Quaternion.Euler(piece.Euler);
                for (int pass = 0; pass < 4; pass++)
                {
                    Vector3 centre = radial * radius;
                    float outer = vertices.Max(v => Horizontal(centre + rotation * (v * piece.Scale)).magnitude);
                    if (outer <= MaxRadius + 0.001f) break;
                    radius -= outer - MaxRadius + 0.002f;
                }

                if (!piece.Flat)
                {
                    Vector3 centre = radial * radius;
                    float inner = vertices.Min(v => Horizontal(centre + rotation * (v * piece.Scale)).magnitude);
                    if (inner < PathEdge && piece.Height < 1f)
                    {
                        Debug.LogWarning($"[Decor] {piece.Name} at {piece.Angle:0.#}° reaches the walkway (inner edge {inner:0.00} m).");
                    }
                }
            }

            return radial * radius + Vector3.up * height;
        }

        private static Vector3 Horizontal(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Applies a piece's settled transform to an object.</summary>
        public static void Place(Transform target, Piece piece)
        {
            var filter = target.GetComponent<MeshFilter>();
            target.localPosition = Settle(piece, filter != null ? filter.sharedMesh : null);
            target.localEulerAngles = piece.Euler;
            target.localScale = Vector3.one * piece.Scale;
        }

        private static readonly string[] ThemeNames = { "Cloister", "Amethyst", "Reliquary", "Drowned", "Hollow" };

        /// <summary>Re-places the mesh pieces of every existing decor prefab in place (components and particles kept).</summary>
        public static void Apply()
        {
            int placed = 0;
            bool ok = true;
            for (int theme = 0; theme < ThemeNames.Length; theme++)
            {
                string path = $"{BuildPaths.PrefabsDecor}/Decor_{ThemeNames[theme]}.prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                {
                    Debug.LogError($"[Decor] Missing {path}");
                    ok = false;
                    continue;
                }

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                List<Piece> layout = Layout(theme);
                List<Transform> meshes = root.transform.Cast<Transform>().Where(t => t.GetComponent<MeshFilter>() != null).ToList();
                if (meshes.Count != layout.Count)
                {
                    Debug.LogError($"[Decor] {path}: {meshes.Count} mesh pieces, layout expects {layout.Count}.");
                    ok = false;
                }
                else
                {
                    for (int i = 0; i < layout.Count; i++)
                    {
                        if (meshes[i].name != layout[i].Name)
                        {
                            Debug.LogError($"[Decor] {path}: piece {i} is {meshes[i].name}, layout expects {layout[i].Name}.");
                            ok = false;
                            break;
                        }

                        Place(meshes[i], layout[i]);
                        placed++;
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }

                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Decor] Re-placed {placed} decor pieces at bays {string.Join(", ", Bays.Select(b => b.ToString("0.##")))}.");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
