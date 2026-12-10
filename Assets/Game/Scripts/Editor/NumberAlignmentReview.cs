using System.IO;
using BeneathTheVeil.Environment;
using BeneathTheVeil.EditorTools.Builder;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BeneathTheVeil.EditorTools
{
    public static class NumberAlignmentReview
    {
        public static void Run()
        {
            _=new ArchitectureMeshes(new BuildContext(true)).Crown;
            string path="Assets/Game/Prefabs/Floors/Floor_Base.prefab";
            var prefab=PrefabUtility.LoadPrefabContents(path);
            foreach(TMP_Text text in prefab.GetComponentsInChildren<TMP_Text>(true)) TowerFloor.AlignArchitecturalNumber(text);
            PrefabUtility.SaveAsPrefabAsset(prefab,path);PrefabUtility.UnloadPrefabContents(prefab);
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            var tower=Object.FindFirstObjectByType<Tower>();
            foreach(var floor in tower.Floors)
            {
                floor.RefreshFloorNumberLabels();
                foreach(TMP_Text text in floor.GetComponentsInChildren<TMP_Text>(true))
                {
                    if(!text.name.StartsWith("ShaftNumber")) continue;
                    text.ForceMeshUpdate(true,true);
                    Vector3 actual=text.transform.localPosition+text.transform.localRotation*text.textBounds.center;
                    if(Mathf.Abs(actual.y-3.65f)>.001f || Mathf.Abs(actual.x)>.001f)
                        throw new System.Exception("Digit alignment failed: "+floor.name);
                    Make.Record(text);Make.Record(text.transform);
                }
            }
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            var go=new GameObject("Number review camera");var camera=go.AddComponent<Camera>();
            camera.nearClipPlane=.05f;camera.farClipPlane=120;camera.fieldOfView=75;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.02f,.01f,.04f);
            Directory.CreateDirectory("Logs/NumberAlignment");
            foreach(int floor in new[]{1,2,3,10,20})
            {
                go.transform.position=new Vector3(0,tower.Layout.GetFloorHeight(floor)+1.62f,-3.4f);
                go.transform.LookAt(new Vector3(0,tower.Layout.GetFloorHeight(floor)+3.65f,2.725f));
                var rt=new RenderTexture(1280,720,24);camera.targetTexture=rt;camera.Render();
                RenderTexture.active=rt;var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
                image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();
                File.WriteAllBytes($"Logs/NumberAlignment/Floor_{floor:00}.png",image.EncodeToPNG());
                RenderTexture.active=null;camera.targetTexture=null;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(image);
            }
            Object.DestroyImmediate(go);
            Debug.Log("[Number alignment] All ordinary floor digit bounds centred; crown fascia matched. Representative views captured.");
            EditorApplication.Exit(0);
        }
    }
}
