using System.Collections.Generic;
using System.IO;
using BeneathTheVeil.Environment;
using BeneathTheVeil.EditorTools.Builder;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BeneathTheVeil.EditorTools
{
    /// <summary>
    /// Renders a fixed set of review screenshots of the tower scene (Edit Mode, nothing is saved to the
    /// scene). Optional "state" shots sample the restore clips to preview restored sanctuaries.
    /// Output: Design/Screenshots/*.png
    /// </summary>
    public static class ReviewScreenshots
    {
        private const string OutputFolder = "Design/Screenshots";

        private struct Shot
        {
            public string Name;
            public Vector3 Position;
            public Vector3 Euler;
            public float Fov;
        }

        [MenuItem("Beneath the Veil/Review/Capture Review Screenshots")]
        public static void CaptureAll()
        {
            Capture(1600, 900);
        }

        public static int Capture(int width, int height, string only = null)
        {
            EditorSceneManager.OpenScene(BuildPaths.MainScene, OpenSceneMode.Single);
            Directory.CreateDirectory(OutputFolder);
            PrepareEffects();

            float F(int n) => -(n - 1) * 4f;
            var shots = new List<Shot>
            {
                new Shot { Name = "01_Floor08_FromElevator", Position = new Vector3(0f, F(8) + 1.62f, -5.6f), Euler = new Vector3(8f, 0f, 0f), Fov = 70f },
                new Shot { Name = "02_Floor08_Interactables", Position = new Vector3(0f, F(8) + 1.62f, -5.4f), Euler = new Vector3(30f, 0f, 0f), Fov = 70f },
                new Shot { Name = "03_Floor05_BalconyAcross", Position = new Vector3(0.6f, F(5) + 1.62f, -3.3f), Euler = new Vector3(-4f, 0f, 0f), Fov = 70f },
                new Shot { Name = "04_Floor10_LookUpShaft", Position = new Vector3(0f, F(10) + 1.62f, -3.4f), Euler = new Vector3(-42f, 0f, 0f), Fov = 75f },
                new Shot { Name = "05_Floor10_LookDownShaft", Position = new Vector3(0f, F(10) + 1.62f, -3.4f), Euler = new Vector3(40f, 0f, 0f), Fov = 75f },
                new Shot { Name = "06_Floor13_Drowned", Position = new Vector3(3.6f, F(13) + 1.62f, -3.2f), Euler = new Vector3(6f, -40f, 0f), Fov = 70f },
                new Shot { Name = "07_Floor18_Hollow", Position = new Vector3(-3.8f, F(18) + 1.62f, -2.6f), Euler = new Vector3(4f, 50f, 0f), Fov = 70f },
                new Shot { Name = "08_Floor03_ClosedGate", Position = new Vector3(4.32f, F(3) + 1.62f, -1.57f), Euler = new Vector3(6f, -8f, 0f), Fov = 70f },
                new Shot { Name = "09_Floor21_Chamber", Position = new Vector3(0f, F(21) - 4f + 2.2f, -5.3f), Euler = new Vector3(10f, 0f, 0f), Fov = 78f },
                new Shot { Name = "10_Floor21_Monuments", Position = new Vector3(3.6f, F(21) - 4f + 1.7f, -2.2f), Euler = new Vector3(-6f, -60f, 0f), Fov = 75f },
                new Shot { Name = "11_Floor20_LookDownAtHaze", Position = new Vector3(0f, F(20) + 1.62f, -3.3f), Euler = new Vector3(50f, 0f, 0f), Fov = 75f },
                new Shot { Name = "13_Floor08_ElevatorPanel", Position = new Vector3(0.25f, F(8) + 1.45f, -6.78f), Euler = new Vector3(8f, 90f, 0f), Fov = 55f },
                new Shot { Name = "14_Floor08_ElevatorInterior", Position = new Vector3(-0.85f, F(8) + 1.7f, -6.25f), Euler = new Vector3(12f, 125f, 0f), Fov = 80f },
                new Shot { Name = "15_Floor08_WalkwayLeft", Position = new Vector3(-4.6f, F(8) + 1.62f, -1.6f), Euler = new Vector3(4f, 10f, 0f), Fov = 70f },
                new Shot { Name = "12_Floor01_Top", Position = new Vector3(0f, F(1) + 1.62f, -5.4f), Euler = new Vector3(-10f, 0f, 0f), Fov = 75f },
            };

            var cameraGo = new GameObject("ReviewCamera");
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = MaterialLibrary.Void;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 200f;
            var data = cameraGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var readback = new Texture2D(width, height, TextureFormat.RGB24, false);
            int count = 0;
            foreach (Shot shot in shots)
            {
                if (only != null && !shot.Name.Contains(only)) continue;
                cameraGo.transform.SetPositionAndRotation(shot.Position, Quaternion.Euler(shot.Euler));
                camera.fieldOfView = shot.Fov;
                Save(camera, target, readback, shot.Name);
                count++;
            }

            // State previews: veil revealed and sanctuary restored on Floor 05 (sampled, not saved).
            Tower tower = Object.FindFirstObjectByType<Tower>();
            TowerFloor floor = tower != null ? tower.GetFloor(5) : null;
            if (floor != null && (only == null || only == "state"))
            {
                Transform area = floor.WisdomArea.transform;
                area.Find("Veil").gameObject.SetActive(false);
                area.Find("Contents").gameObject.SetActive(true);
                var railing = new SerializedObject(floor.WisdomArea).FindProperty("sectorRailSegments");
                for (int i = 0; i < railing.arraySize; i++)
                {
                    var segment = railing.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                    if (segment == null) continue;
                    segment.localScale = Vector3.one;
                    segment.gameObject.SetActive(true);
                }
                var restore = AssetDatabase.LoadAssetAtPath<AnimationClip>(BuildPaths.Animation + "/Sanctuary/Sanctuary_Restored.anim");
                restore.SampleAnimation(floor.Sanctuary.gameObject, 0f);
                PrepareEffects();
                cameraGo.transform.SetPositionAndRotation(new Vector3(0f, F(5) + 1.62f, -5.4f), Quaternion.Euler(6f, 0f, 0f));
                camera.fieldOfView = 70f;
                Save(camera, target, readback, "20_Floor05_SectorRevealed");
                var open = AssetDatabase.LoadAssetAtPath<AnimationClip>(BuildPaths.Animation + "/Gates/Gates_Open.anim");
                open.SampleAnimation(floor.SectorGates.gameObject, 0f);
                foreach (Transform gate in floor.SectorGates.transform)
                {
                    Transform membrane = gate.Find("Membrane");
                    if (membrane != null) membrane.gameObject.SetActive(false);
                }
                cameraGo.transform.SetPositionAndRotation(new Vector3(4.32f, F(5) + 1.62f, -1.57f), Quaternion.Euler(6f, -8f, 0f));
                Save(camera, target, readback, "21_Floor05_GateOpen");
                count += 2;
            }

            Object.DestroyImmediate(cameraGo);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(readback);
            Debug.Log($"[Capture] Saved {count} screenshots to {OutputFolder}");
            return count;
        }

        /// <summary>
        /// Close-ups of a restored sanctuary in its alcove (front and side), for placement review.
        /// The file names carry the BTV_SHOT_TAG environment variable (e.g. "before"/"after").
        /// </summary>
        public static void CaptureSanctuaryCloseups()
        {
            string tag = System.Environment.GetEnvironmentVariable("BTV_SHOT_TAG") ?? "now";
            EditorSceneManager.OpenScene(BuildPaths.MainScene, OpenSceneMode.Single);
            Directory.CreateDirectory(OutputFolder);
            Tower tower = Object.FindFirstObjectByType<Tower>();
            TowerFloor floor = tower.GetFloor(5);
            Transform area = floor.WisdomArea.transform;
            area.Find("Veil").gameObject.SetActive(false);
            area.Find("Contents").gameObject.SetActive(true);
            AssetDatabase.LoadAssetAtPath<AnimationClip>(BuildPaths.Animation + "/Sanctuary/Sanctuary_Restored.anim").SampleAnimation(floor.Sanctuary.gameObject, 0f);
            PrepareEffects();
            var cameraGo = new GameObject("ReviewCamera");
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = MaterialLibrary.Void;
            camera.nearClipPlane = 0.05f; camera.farClipPlane = 200f;
            var data = cameraGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var readback = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            Transform f = floor.transform;
            void Shot(string name, Vector3 local, Vector3 lookAtLocal, float fov)
            {
                Vector3 p = f.TransformPoint(local);
                cameraGo.transform.SetPositionAndRotation(p, Quaternion.LookRotation(f.TransformPoint(lookAtLocal) - p));
                camera.fieldOfView = fov;
                Save(camera, target, readback, $"Sanctuary_{name}_{tag}");
            }
            Shot("Front", new Vector3(0f, 1.7f, 1.2f), new Vector3(0f, 1.7f, 6f), 60f);
            Shot("Side", new Vector3(2.2f, 1.9f, 3.4f), new Vector3(0f, 1.6f, 5.6f), 60f);
            Shot("Top", new Vector3(0.01f, 3.3f, 4.6f), new Vector3(0f, 0f, 5.4f), 70f);
            // Elevator signage on the same floor: the tympanum above the doors and the cab panel header.
            Shot("ElevatorFront", new Vector3(0f, 1.62f, -3.2f), new Vector3(0f, 2.2f, -6.2f), 60f);
            Transform panel = f.Find("ElevatorUnit/ControlPanel") ?? f.GetComponentInChildren<BeneathTheVeil.Interactions.ElevatorPanel>(true)?.transform;
            if (panel != null)
            {
                Vector3 header = f.InverseTransformPoint(panel.TransformPoint(new Vector3(0f, 0.6f, 0f)));
                Vector3 facing = f.InverseTransformDirection(-panel.forward);
                Shot("ElevatorPanel", header + facing * 0.9f, header, 50f);
                Shot("ElevatorPanelFar", header + facing * 1.9f + Vector3.left * 0.3f, header, 55f);
            }
            Object.DestroyImmediate(cameraGo); Object.DestroyImmediate(target); Object.DestroyImmediate(readback);
            Debug.Log($"[Capture] Sanctuary close-ups saved ({tag}).");
        }

        private static void PrepareEffects()
        {
            foreach (ParticleSystem ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            {
                if (ps.main.playOnAwake && ps.main.loop)
                {
                    ps.Simulate(4f, true, true);
                }
            }
        }

        private static void Save(Camera camera, RenderTexture target, Texture2D readback, string name)
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            readback.Apply();
            RenderTexture.active = null;
            camera.targetTexture = null;
            File.WriteAllBytes(Path.Combine(OutputFolder, name + ".png"), readback.EncodeToPNG());
        }
    }
}
