using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Shared helpers for the editor build steps: creating folders, saving assets and prefabs
    /// without silently replacing manual edits, and assigning serialized fields.
    ///
    /// Regeneration policy: with Overwrite = false (the default "Build Missing" menu) an asset
    /// that already exists is loaded and left untouched. Only the explicit "Rebuild" menu sets
    /// Overwrite = true; meshes and materials are then updated in place so their GUIDs (and
    /// every reference to them) survive.
    /// </summary>
    public sealed class BuildContext
    {
        public BuildContext(bool overwrite)
        {
            Overwrite = overwrite;
        }

        public bool Overwrite { get; }

        public static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent))
            {
                EnsureFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        public static bool Exists(string path) => AssetDatabase.LoadMainAssetAtPath(path) != null;

        /// <summary>
        /// Returns the asset at <paramref name="path"/>, creating it with <paramref name="create"/>
        /// if it is missing (or replacing its contents in place when overwriting).
        /// </summary>
        public T GetOrCreate<T>(string path, Func<T> create) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null && !Overwrite)
            {
                return existing;
            }

            T created = create();
            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            if (existing == null)
            {
                AssetDatabase.CreateAsset(created, path);
                return created;
            }

            // Keep the GUID so references from prefabs and scenes stay valid.
            created.name = existing.name;
            EditorUtility.CopySerialized(created, existing);
            if (created is Material source && existing is Material target)
            {
                // CopySerialized does not reliably carry shader keywords (e.g. _EMISSION), so a
                // rebuilt material could keep stale keywords from when it was first created.
                target.shader = source.shader;
                target.shaderKeywords = source.shaderKeywords;
                target.globalIlluminationFlags = source.globalIlluminationFlags;
            }

            Object.DestroyImmediate(created);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        /// <summary>
        /// Saves a GameObject hierarchy as a prefab and destroys the temporary scene object.
        /// When the prefab exists and Overwrite is false, the existing prefab is kept instead.
        /// </summary>
        public GameObject SavePrefab(GameObject root, string path)
        {
            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null && !Overwrite)
            {
                Object.DestroyImmediate(root);
                return existing;
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
            Object.DestroyImmediate(root);
            if (!success)
            {
                throw new InvalidOperationException("Could not save prefab " + path);
            }

            return prefab;
        }

        /// <summary>True when an asset must be (re)built at this path.</summary>
        public bool ShouldBuild(string path) => Overwrite || !Exists(path);
    }

    /// <summary>Assigns [SerializeField] private fields of components from editor code.</summary>
    public static class Wire
    {
        public static void Ref(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            Find(so, field, target).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Refs<T>(Object target, string field, IList<T> values) where T : Object
        {
            var so = new SerializedObject(target);
            SerializedProperty array = Find(so, field, target);
            array.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Float(Object target, string field, float value) => Set(target, field, p => p.floatValue = value);

        public static void Int(Object target, string field, int value) => Set(target, field, p => p.intValue = value);

        public static void Bool(Object target, string field, bool value) => Set(target, field, p => p.boolValue = value);

        public static void String(Object target, string field, string value) => Set(target, field, p => p.stringValue = value);

        public static void Color(Object target, string field, Color value) => Set(target, field, p => p.colorValue = value);

        public static void Vector3(Object target, string field, Vector3 value) => Set(target, field, p => p.vector3Value = value);

        public static void Enum(Object target, string field, int index) => Set(target, field, p => p.enumValueIndex = index);

        public static void Mask(Object target, string field, int mask) => Set(target, field, p => p.intValue = mask);

        private static void Set(Object target, string field, Action<SerializedProperty> assign)
        {
            var so = new SerializedObject(target);
            assign(Find(so, field, target));
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static SerializedProperty Find(SerializedObject so, string field, Object target)
        {
            SerializedProperty property = so.FindProperty(field);
            if (property == null)
            {
                throw new ArgumentException($"Field '{field}' not found on {target.GetType().Name}");
            }

            return property;
        }
    }
}
