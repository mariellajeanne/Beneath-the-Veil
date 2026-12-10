using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>Tiny helpers for assembling GameObject hierarchies in the builder.</summary>
    public static class Make
    {
        public static GameObject Group(string name, Transform parent, Vector3 localPosition = default, Vector3 localEuler = default)
        {
            var go = new GameObject(name);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.layer = parent.gameObject.layer;
            }

            go.transform.localPosition = localPosition;
            go.transform.localEulerAngles = localEuler;
            return go;
        }

        public static GameObject Mesh(string name, Transform parent, Mesh mesh, Material[] materials, Vector3 localPosition = default,
            Vector3 localEuler = default, bool castShadows = true, bool isStatic = false)
        {
            GameObject go = Group(name, parent, localPosition, localEuler);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (isStatic)
            {
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            }

            return go;
        }

        public static GameObject Mesh(string name, Transform parent, Mesh mesh, Material material, Vector3 localPosition = default,
            Vector3 localEuler = default, bool castShadows = true, bool isStatic = false) =>
            Mesh(name, parent, mesh, new[] { material }, localPosition, localEuler, castShadows, isStatic);

        public static BoxCollider Box(GameObject host, Vector3 center, Vector3 size, bool trigger = false)
        {
            var box = host.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            box.isTrigger = trigger;
            return box;
        }

        /// <summary>Invisible box that only stops the player (layer PlayerBarrier).</summary>
        public static GameObject Barrier(string name, Transform parent, Vector3 localPosition, Vector3 localEuler, Vector3 size)
        {
            GameObject go = Group(name, parent, localPosition, localEuler);
            go.layer = ProjectSetup.PlayerBarrierLayer;
            Box(go, Vector3.zero, size);
            return go;
        }

        public static TextMeshPro Text(string name, Transform parent, string text, float fontSize, Color color, Vector3 localPosition,
            Vector3 localEuler, Vector2 size, TMP_FontAsset font = null, Material fontMaterial = null, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            GameObject go = Group(name, parent, localPosition, localEuler);
            var tmp = go.AddComponent<TextMeshPro>();
            if (font != null)
            {
                tmp.font = font;
            }

            if (fontMaterial != null)
            {
                tmp.fontSharedMaterial = fontMaterial;
            }

            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.rectTransform.sizeDelta = size;
            tmp.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return tmp;
        }

        public static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
            {
                SetLayerRecursive(child.gameObject, layer);
            }
        }

        /// <summary>Registers direct edits made to (part of) a prefab instance so they are saved as overrides.</summary>
        public static void Record(Object target)
        {
            if (target != null && PrefabUtility.IsPartOfPrefabInstance(target))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            }
        }

        public static AnimationCurve Ease() => AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    }
}
