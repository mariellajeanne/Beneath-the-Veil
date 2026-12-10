using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Menu entries for the tower builder. "Build Missing" is always safe: it only creates assets and
    /// scenes that do not exist yet. The "Rebuild" entries overwrite generated content and ask first.
    /// </summary>
    public static class TowerBuildMenu
    {
        private const string Menu = "Beneath the Veil/Build/";

        [MenuItem(Menu + "1. Set Up Project (layers, input, TextMeshPro)", priority = 1)]
        public static void SetUpProject()
        {
            TowerBuildPipeline.Setup(new BuildContext(false));
        }

        [MenuItem(Menu + "2. Build Missing Assets and Scenes (safe)", priority = 2)]
        public static void BuildMissing()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Run(false, false);
        }

        [MenuItem(Menu + "Build Windows Player (Development, with debug tools)", priority = 40)]
        public static void BuildWindowsDevelopment() => BatchCommands.BuildWindows();

        [MenuItem(Menu + "Build Windows Player (Release, debug tools off)", priority = 41)]
        public static void BuildWindowsRelease() => BatchCommands.BuildWindowsRelease();

        [MenuItem(Menu + "Rebuild Generated Assets (overwrites)...", priority = 20)]
        public static void RebuildAssets()
        {
            if (!EditorUtility.DisplayDialog("Rebuild generated assets",
                    "Meshes, materials, prefabs, clips and profiles created by the builder will be regenerated in place. " +
                    "Manual edits to those assets will be lost. Scenes are kept.", "Rebuild", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Run(true, false);
        }

        [MenuItem(Menu + "Reassemble Scenes (overwrites scenes)...", priority = 21)]
        public static void ReassembleScenes()
        {
            if (!EditorUtility.DisplayDialog("Reassemble scenes",
                    "The tower scene and the sandbox scene will be recreated from the prefabs. Changes made directly in those scenes will be lost.",
                    "Reassemble", "Cancel")) return;
            Run(false, true);
        }

        /// <summary>Shared entry for the menu and batch mode.</summary>
        public static void Run(bool overwriteAssets, bool replaceScenes)
        {
            var ctx = new BuildContext(overwriteAssets);
            TowerBuildPipeline.Setup(new BuildContext(false));
            TowerAssets assets = TowerBuildPipeline.BuildAssets(ctx);
            SceneAssembler.Assemble(assets, SceneAssembler.SandboxScene, 8, 12, false, 8, replaceScenes);
            SceneAssembler.Assemble(assets, BuildPaths.MainScene, 1, 20, true, 1, replaceScenes);
            SceneAssembler.RegisterScenes();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(BuildPaths.MainScene);
            Debug.Log("[Build] Done.");
        }
    }
}
