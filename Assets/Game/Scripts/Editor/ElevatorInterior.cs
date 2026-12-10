using BeneathTheVeil.EditorTools.Builder;
using BeneathTheVeil.Interactions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BeneathTheVeil.EditorTools
{
    /// <summary>
    /// Applied to every elevator (the prefab, every floor prefab and the scene):
    /// the glowing ceiling rectangle is removed (lights and colliders untouched); the control panel's plate is one
    /// seamless piece with a shallow gold cap; the FLOOR sign is centred between the divider and the dark plate's top edge; and
    /// the panel is centred along the side wall, flush with it, at the same height.
    /// Run: -executeMethod BeneathTheVeil.EditorTools.ElevatorInterior.Apply
    /// </summary>
    public static class ElevatorInterior
    {
        /// <summary>The cab's inner side wall (ArchitectureMeshes.ElevatorCab x = 1.12) less the plate's 3 cm depth.</summary>
        public const float PanelX = 1.09f;
        /// <summary>Centre of the visible side wall: the back wall (z -7.95) to the door header's inner face (z -6.19).</summary>
        public const float PanelZ = (-7.95f + -6.19f) * 0.5f;
        private const float PlateScaleY = 2.5f;
        /// <summary>Panel-local centre of the header: halfway between the divider's top and the plate's top.</summary>
        public const float SignCentreY = ((PropMeshes.PanelDividerY + PropMeshes.PanelDividerHalf) + PropMeshes.PanelPlateTop) * 0.5f * PlateScaleY;

        public static void Apply()
        {
            RefinePlateMesh();
            int prefabs = 0, scenePanels = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Game/Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = PrefabUtility.LoadPrefabContents(path);
                var panels = root.GetComponentsInChildren<ElevatorPanel>(true);
                foreach (var panel in panels) Refine(panel);
                if (panels.Length > 0) { PrefabUtility.SaveAsPrefabAsset(root, path); prefabs++; }
                PrefabUtility.UnloadPrefabContents(root);
            }
            var scene = EditorSceneManager.OpenScene(BuildPaths.MainScene, OpenSceneMode.Single);
            foreach (var panel in Object.FindObjectsByType<ElevatorPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { Refine(panel); scenePanels++; }
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Elevator interior] Plate mesh rebuilt; refined {prefabs} prefabs and {scenePanels} scene panels.");
            if (Application.isBatchMode) EditorApplication.Exit(scenePanels == 21 ? 0 : 1);
        }

        /// <summary>Rewrites the shared plate mesh asset in place, so every reference picks up the new shape.</summary>
        private static void RefinePlateMesh()
        {
            const string path = "Assets/Game/Art/Models/Props/Mesh_ElevatorPanelPlate.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var built = PropMeshes.PanelPlate().Build("Mesh_ElevatorPanelPlate");
            if (mesh == null) { AssetDatabase.CreateAsset(built, path); return; }
            mesh.Clear();
            mesh.SetVertices(built.vertices); mesh.SetNormals(built.normals); mesh.SetUVs(0, built.uv);
            if (built.tangents.Length == built.vertexCount) mesh.SetTangents(built.tangents);
            mesh.subMeshCount = built.subMeshCount;
            for (int i = 0; i < built.subMeshCount; i++) mesh.SetTriangles(built.GetTriangles(i), i);
            mesh.RecalculateBounds();
            Object.DestroyImmediate(built);
            EditorUtility.SetDirty(mesh);
        }

        private static void Refine(ElevatorPanel panel)
        {
            var unit = panel.transform.parent;
            var ceiling = unit != null ? unit.Find("Cab/CeilingGlow") : null;
            if (ceiling != null && ceiling.gameObject.activeSelf) { ceiling.gameObject.SetActive(false); Make.Record(ceiling.gameObject); }
            var t = panel.transform;
            t.localPosition = new Vector3(PanelX, t.localPosition.y, PanelZ);
            Make.Record(t);
            var sign = t.Find("TravelIndicator");
            if (sign != null) FinalVisualRefinements.StyleFloorSign(sign.GetComponent<TMPro.TMP_Text>());
            StyleHeaderCap(panel);
        }

        /// <summary>The cap shares the divider's material, including its animated lavender emission.</summary>
        public static void StyleHeaderCap(ElevatorPanel panel)
        {
            var sign = panel.transform.Find("TravelIndicator")?.GetComponent<TMPro.TMP_Text>();
            var plate = panel.transform.Find("Plate");
            if (sign == null) return;
            if (plate != null)
            {
                var renderer = plate.GetComponent<MeshRenderer>();
                var materials = renderer.sharedMaterials;
                System.Array.Resize(ref materials, 3);
                materials[2] = materials[1];
                renderer.sharedMaterials = materials;
                Make.Record(renderer);
            }
        }
    }
}
