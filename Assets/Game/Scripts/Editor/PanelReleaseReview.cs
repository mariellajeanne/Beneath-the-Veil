using BeneathTheVeil.EditorTools.Builder;
using BeneathTheVeil.Interactions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BeneathTheVeil.EditorTools
{
    public static class PanelReleaseReview
    {
        public static void Apply()
        {
            const string path="Assets/Game/Prefabs/Architecture/ElevatorUnit.prefab";
            var prefab=PrefabUtility.LoadPrefabContents(path);
            ProductionInstaller.UpgradePanel(prefab.GetComponentInChildren<ElevatorPanel>(true));
            PrefabUtility.SaveAsPrefabAsset(prefab,path);PrefabUtility.UnloadPrefabContents(prefab);
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            int count=0;
            foreach(var panel in Object.FindObjectsByType<ElevatorPanel>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                ProductionInstaller.UpgradePanel(panel);
                foreach(var button in panel.Buttons)
                    if(button.transform.Find("Button").GetComponent<MeshFilter>().sharedMesh.name!="Mesh_ElevatorButtonRectangular")
                        throw new System.Exception("Stale panel mesh: "+panel.name);
                count++;
            }
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log("[Panel review] Saved rectangular controls to prefab and "+count+" generated scene panels.");
            EditorApplication.Exit(count==21?0:1);
        }
    }
}
