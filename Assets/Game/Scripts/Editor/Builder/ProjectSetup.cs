using System.IO;
using System.Linq;
using BeneathTheVeil.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// One-time project configuration: physics layers, TextMeshPro essentials, the input actions
    /// asset and the ScriptableObject data assets (tower layout, gemstones, knowledge profiles).
    /// Every step leaves existing assets alone unless the context overwrites.
    /// </summary>
    public static class ProjectSetup
    {
        public const int PlayerLayer = 6;
        public const int InteractableLayer = 7;
        public const int WisdomTargetLayer = 8;
        public const int PlayerBarrierLayer = 9;

        public const string InputActionsPath = BuildPaths.Input + "/BeneathTheVeilControls.inputactions";
        public const string LayoutPath = BuildPaths.Data + "/TowerLayout.asset";
        public const string ElevatorGraphPath = BuildPaths.Data + "/ElevatorGraph.asset";
        public const string GraphSourcePath = "Design/Beneath_the_Veil_MVP_Floors_v1.2.json";
        public const string GemFolder = BuildPaths.Data + "/Gemstones";
        public const string ProfileFolder = BuildPaths.Data + "/KnowledgeProfiles";

        private const string TmpEssentialsPackage = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";

        /// <summary>Gem name, home floor, base colour, glow colour (HDR). Gem floors are fixed by the design.</summary>
        public static readonly (string name, int floor, Color baseColor, Color glow)[] Gems =
        {
            ("Amber", 1, Hex("E89A3C"), Hex("FF9A2E") * 1.7f),
            ("Diamond", 4, Hex("E8F1FF"), Hex("DDEBFF") * 1.8f),
            ("Emerald", 5, Hex("2FB24A"), Hex("38E83A") * 1.5f),
            ("Malachite", 13, Hex("1F8A6A"), Hex("12C79A") * 1.4f),
            ("Ruby", 18, Hex("C8264C"), Hex("FF2E58") * 1.6f),
            ("Sapphire", 19, Hex("2C4FD0"), Hex("3A6BFF") * 1.7f),
        };

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return c;
        }

        public static void ConfigureLayers()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            SetLayer(layers, PlayerLayer, "Player");
            SetLayer(layers, InteractableLayer, "Interactable");
            SetLayer(layers, WisdomTargetLayer, "WisdomTarget");
            SetLayer(layers, PlayerBarrierLayer, "PlayerBarrier");
            tagManager.ApplyModifiedPropertiesWithoutUndo();

            // Barriers only block the player; interactable and wisdom triggers never collide with barriers.
            for (int i = 0; i < 32; i++)
            {
                Physics.IgnoreLayerCollision(PlayerBarrierLayer, i, i != PlayerLayer);
            }
        }

        private static void SetLayer(SerializedProperty layers, int index, string name)
        {
            SerializedProperty element = layers.GetArrayElementAtIndex(index);
            if (string.IsNullOrEmpty(element.stringValue))
            {
                element.stringValue = name;
            }
            else if (element.stringValue != name)
            {
                Debug.LogWarning($"[Build] Layer {index} is '{element.stringValue}', expected '{name}'. Leaving it.");
            }
        }

        /// <summary>Imports TMP Essential Resources if they are missing (fonts, settings, shaders).</summary>
        public static bool EnsureTextMeshProEssentials()
        {
            if (AssetDatabase.FindAssets("t:TMP_Settings").Length > 0)
            {
                return false;
            }

            AssetDatabase.ImportPackage(TmpEssentialsPackage, false);
            AssetDatabase.Refresh();
            return true;
        }

        public static void CreateInputActions(BuildContext ctx)
        {
            if (!ctx.ShouldBuild(InputActionsPath))
            {
                return;
            }

            BuildContext.EnsureFolder(BuildPaths.Input);
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.name = "BeneathTheVeilControls";
            InputActionMap map = asset.AddActionMap("Player");

            InputAction move = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick");

            InputAction look = map.AddAction("Look", InputActionType.Value, expectedControlLayout: "Vector2");
            look.AddBinding("<Mouse>/delta");
            look.AddBinding("<Gamepad>/rightStick").WithProcessors("scaleVector2(x=12,y=12)");

            map.AddAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift").AddBinding("<Gamepad>/leftStickPress");
            map.AddAction("Interact", InputActionType.Button, "<Keyboard>/e").AddBinding("<Gamepad>/buttonSouth");
            InputAction secondary = map.AddAction("Secondary", InputActionType.Button, "<Keyboard>/f");
            secondary.AddBinding("<Gamepad>/buttonWest");
            InputAction throwAction = map.AddAction("Throw", InputActionType.Button, "<Mouse>/leftButton");
            throwAction.AddBinding("<Gamepad>/rightTrigger");
            InputAction cancel = map.AddAction("Cancel", InputActionType.Button, "<Mouse>/rightButton");
            cancel.AddBinding("<Gamepad>/buttonEast");

            File.WriteAllText(InputActionsPath, asset.ToJson());
            Object.DestroyImmediate(asset);
            AssetDatabase.ImportAsset(InputActionsPath);
        }

        public static InputActionReference GetAction(string actionName)
        {
            InputActionReference reference = AssetDatabase.LoadAllAssetsAtPath(InputActionsPath)
                .OfType<InputActionReference>()
                .FirstOrDefault(r => r.action != null && r.action.name == actionName);
            if (reference == null)
            {
                throw new System.InvalidOperationException($"Input action '{actionName}' not found in {InputActionsPath}");
            }

            return reference;
        }

        // Only the fields declared here are read from the design graph; floor identities (Light/Night)
        // and other truth data are never deserialised into the project.
        [System.Serializable]
        private class GraphFile
        {
            public GraphFloor[] floors;
        }

        [System.Serializable]
        private class GraphFloor
        {
            public int floor;
            public int[] destinations;
        }

        /// <summary>Elevator destinations (three per floor, original button order) from the design graph.</summary>
        public static ElevatorGraph CreateElevatorGraph(BuildContext ctx)
        {
            return ctx.GetOrCreate(ElevatorGraphPath, () =>
            {
                var graph = ScriptableObject.CreateInstance<ElevatorGraph>();
                if (!File.Exists(GraphSourcePath))
                {
                    Debug.LogWarning("[Build] Elevator graph source not found: " + GraphSourcePath + " (panels will show --)");
                    return graph;
                }

                var file = JsonUtility.FromJson<GraphFile>(File.ReadAllText(GraphSourcePath));
                graph.SetRoutes(file.floors
                    .Select(f => new ElevatorGraph.FloorRoutes { floor = f.floor, destinations = f.destinations })
                    .ToArray());
                return graph;
            });
        }

        public static TowerLayout CreateLayout(BuildContext ctx)
        {
            return ctx.GetOrCreate(LayoutPath, () =>
            {
                var layout = ScriptableObject.CreateInstance<TowerLayout>();
                layout.name = "TowerLayout";
                return layout;
            });
        }

        public static GemstoneDefinition[] CreateGemstones(BuildContext ctx, MaterialLibrary materials)
        {
            return Gems.Select(g => ctx.GetOrCreate($"{GemFolder}/Gem_{g.name}.asset", () =>
            {
                var def = ScriptableObject.CreateInstance<GemstoneDefinition>();
                def.name = "Gem_" + g.name;
                Wire.String(def, "displayName", g.name);
                Wire.Int(def, "homeFloor", g.floor);
                Wire.Color(def, "baseColor", g.baseColor);
                Wire.Color(def, "glowColor", g.glow);
                Wire.Ref(def, "gemMaterial", materials.Gem(g.name));
                return def;
            })).ToArray();
        }

        public static GemstoneDefinition LoadGem(string name) =>
            AssetDatabase.LoadAssetAtPath<GemstoneDefinition>($"{GemFolder}/Gem_{name}.asset");

        /// <summary>The three knowledge profiles; each uses a different symbol mesh, not only a colour.</summary>
        public static KnowledgeVisualProfile[] CreateKnowledgeProfiles(BuildContext ctx, PropMeshes props)
        {
            KnowledgeVisualProfile Make(string file, KnowledgeState state, string label, Color text, Color accent, Mesh symbol,
                float distortion, Color light, float lightIntensity, Color particles, float rate, float turbulence,
                Color flash, float flashIntensity, string sound)
            {
                return ctx.GetOrCreate($"{ProfileFolder}/{file}.asset", () =>
                {
                    var p = ScriptableObject.CreateInstance<KnowledgeVisualProfile>();
                    p.name = file;
                    Wire.Enum(p, "state", (int)state);
                    Wire.String(p, "stateLabel", label);
                    Wire.Color(p, "inscriptionColor", text);
                    Wire.Color(p, "accentEmission", accent);
                    Wire.Ref(p, "symbolMesh", symbol);
                    Wire.Float(p, "textDistortion", distortion);
                    Wire.Color(p, "lightColor", light);
                    Wire.Float(p, "lightIntensity", lightIntensity);
                    Wire.Color(p, "particleColor", particles);
                    Wire.Float(p, "particleRate", rate);
                    Wire.Float(p, "particleTurbulence", turbulence);
                    Wire.Color(p, "revealFlashColor", flash);
                    Wire.Float(p, "revealFlashIntensity", flashIntensity);
                    Wire.Ref(p, "revealSound", sound == null ? null : AssetDatabase.LoadAssetAtPath<AudioClip>($"{BuildPaths.Audio}/SFX/{sound}.wav"));
                    return p;
                });
            }

            return new[]
            {
                Make("Knowledge_Unknown", KnowledgeState.Unknown, "Unconfirmed", Hex("C7B8EA"), Hex("8051AB") * 1.2f, props.SymbolUnknown,
                    0f, Hex("9C7FD0"), 1.1f, new Color(0.62f, 0.5f, 0.9f, 0.5f), 4f, 0.25f, Hex("C7B8EA") * 2f, 3f, null),
                Make("Knowledge_ConfirmedLight", KnowledgeState.ConfirmedLight, "Confirmed · Light", Hex("FFE6A1"), Hex("F2A16E") * 2.4f, props.SymbolLight,
                    0f, Hex("FFC98A"), 2.2f, new Color(1f, 0.85f, 0.55f, 0.7f), 7f, 0.1f, new Color(3f, 2.3f, 1.4f), 7f, "sfx_reveal_light"),
                Make("Knowledge_ConfirmedNight", KnowledgeState.ConfirmedNight, "Confirmed · Night", Hex("B07FE0"), Hex("39245E") * 3.2f, props.SymbolNight,
                    0.18f, Hex("6A3FB0"), 1.8f, new Color(0.45f, 0.2f, 0.75f, 0.75f), 10f, 1.2f, new Color(1.2f, 0.4f, 2.6f), 6f, "sfx_reveal_night"),
            };
        }

        public static KnowledgeVisualProfile LoadProfile(string file) =>
            AssetDatabase.LoadAssetAtPath<KnowledgeVisualProfile>($"{ProfileFolder}/{file}.asset");
    }
}
