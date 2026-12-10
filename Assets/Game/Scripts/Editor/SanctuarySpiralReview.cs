using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Presentation;
using BeneathTheVeil.EditorTools.Builder;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Linq;

namespace BeneathTheVeil.EditorTools
{
    public static class SanctuarySpiralReview
    {
        public static void Apply()
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Art/Materials/Particles/M_Particle_Soft.mat");
            if(material==null)
            {
                foreach(string guid in AssetDatabase.FindAssets("M_Particle_Soft t:Material"))
                {material=AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));if(material!=null) break;}
            }
            if(material==null) throw new System.Exception("Existing soft particle material not found.");
            foreach(string path in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Game/Prefabs/Interactables"})
                .Select(AssetDatabase.GUIDToAssetPath).Where(p=>p.Contains("/Sanctuary")).OrderBy(p=>p.Length))
            {
                var root=PrefabUtility.LoadPrefabContents(path);
                var sanctuary=root.GetComponent<Sanctuary>();
                if(sanctuary!=null)
                {
                    RemoveAddedDuplicates(root.transform);
                    var ps=SanctuarySpiral.Configure(root.transform,material,sanctuary.Gemstone.BaseColor);
                    EditorUtility.SetDirty(ps);EditorUtility.SetDirty(ps.GetComponent<ParticleSystemRenderer>());
                    Make.Record(ps);Make.Record(ps.GetComponent<ParticleSystemRenderer>());
                    PrefabUtility.SaveAsPrefabAsset(root,path);
                }
                PrefabUtility.UnloadPrefabContents(root);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            }
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            foreach(var sanctuary in Object.FindObjectsByType<Sanctuary>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                RemoveAddedDuplicates(sanctuary.transform);
                var ps=SanctuarySpiral.Configure(sanctuary.transform,material,sanctuary.Gemstone.BaseColor);
                EditorUtility.SetDirty(ps);EditorUtility.SetDirty(ps.GetComponent<ParticleSystemRenderer>());
                Make.Record(ps);Make.Record(ps.GetComponent<ParticleSystemRenderer>());
            }
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log("[Spiral] Shared sanctuary assets and scene instances updated; guidance wisp preserved.");
            EditorApplication.Exit(0);
        }

        private static void RemoveAddedDuplicates(Transform root)
        {
            var particles=root.GetComponentsInChildren<ParticleSystem>(true).Where(p=>p.name=="Gemstone spiral").ToArray();
            if(particles.Length<2) return;
            foreach(var ps in particles)
                if(PrefabUtility.IsAddedGameObjectOverride(ps.gameObject)) Object.DestroyImmediate(ps.gameObject);
        }
    }
}
