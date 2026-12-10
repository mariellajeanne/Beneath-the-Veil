using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BeneathTheVeil.EditorTools
{
    /// <summary>
    /// Quick health checks for the project: shader compile errors and missing script /
    /// missing reference problems in the main scene and in project prefabs.
    /// Menu: Beneath the Veil > Validate Project. Also callable from batch mode.
    /// </summary>
    public static class ProjectValidator
    {
        private const string GameFolder = "Assets/Game";

        [MenuItem("Beneath the Veil/Validate Project", priority = 200)]
        public static void ValidateFromMenu()
        {
            int problems = ValidateAll();
            EditorUtility.DisplayDialog("Validate Project",
                problems == 0 ? "No problems found." : $"{problems} problem(s) found. See the Console.", "OK");
        }

        /// <summary>Runs every check and returns the number of problems (also logged).</summary>
        public static int ValidateAll()
        {
            int problems = CheckShaders() + CheckPrefabs();
            if (System.IO.File.Exists(BuildPaths.MainScene))
            {
                problems += CheckScene(BuildPaths.MainScene);
            }

            Debug.Log($"[Validate] Finished with {problems} problem(s).");
            return problems;
        }

        public static int CheckShaders()
        {
            int problems = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Shader", new[] { GameFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (shader == null || ShaderUtil.ShaderHasError(shader))
                {
                    problems++;
                    foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(shader))
                    {
                        Debug.LogError($"[Validate] Shader {path}: {message.message} (line {message.line})");
                    }

                    Debug.LogError($"[Validate] Shader has errors: {path}");
                }
                else
                {
                    Debug.Log($"[Validate] Shader OK: {path} ({shader.name})");
                }
            }

            return problems;
        }

        public static int CheckPrefabs()
        {
            int problems = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { GameFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                problems += CheckHierarchy(root, path);
            }

            return problems;
        }

        public static int CheckScene(string scenePath)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            int problems = scene.GetRootGameObjects().Sum(root => CheckHierarchy(root, scenePath));

            // The Tower is the scene directory every other system relies on: its references must be set.
            foreach (var tower in Object.FindObjectsByType<BeneathTheVeil.Environment.Tower>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (tower.Layout == null)
                {
                    problems++;
                    Debug.LogError($"[Validate] Tower has no TowerLayout assigned in {scenePath}");
                }

                if (tower.Floors == null || tower.Floors.Count == 0 || tower.Floors.Any(f => f == null))
                {
                    problems++;
                    Debug.LogError($"[Validate] Tower floor list is empty or has gaps in {scenePath}");
                }
            }

            return problems;
        }

        private static int CheckHierarchy(GameObject root, string context)
        {
            int problems = 0;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                foreach (Component component in t.GetComponents<Component>())
                {
                    if (component == null)
                    {
                        problems++;
                        Debug.LogError($"[Validate] Missing script on '{GetPath(t)}' in {context}");
                        continue;
                    }

                    problems += CheckMissingReferences(component, t, context);
                }
            }

            return problems;
        }

        /// <summary>Finds object fields that point at a deleted asset (shown as "Missing" in the Inspector).</summary>
        private static int CheckMissingReferences(Component component, Transform owner, string context)
        {
            int problems = 0;
            var serialized = new SerializedObject(component);
            SerializedProperty property = serialized.GetIterator();
            while (property.NextVisible(true))
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference)
                {
                    continue;
                }

                if (property.objectReferenceValue == null && property.objectReferenceInstanceIDValue != 0)
                {
                    problems++;
                    Debug.LogError($"[Validate] Missing reference '{property.propertyPath}' on {component.GetType().Name} at '{GetPath(owner)}' in {context}");
                }
            }

            return problems;
        }

        private static string GetPath(Transform t)
        {
            var names = new List<string>();
            for (Transform current = t; current != null; current = current.parent)
            {
                names.Add(current.name);
            }

            names.Reverse();
            return string.Join("/", names);
        }
    }
}
