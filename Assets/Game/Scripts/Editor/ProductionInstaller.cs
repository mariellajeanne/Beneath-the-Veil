using System;
using System.IO;
using System.Linq;
using BeneathTheVeil.Data;
using BeneathTheVeil.EditorTools.Builder;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Player;
using BeneathTheVeil.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace BeneathTheVeil.EditorTools
{
    /// <summary>A narrow, repeatable migration of existing prefabs and the saved main scene. No geometry regeneration.</summary>
    public static class ProductionInstaller
    {
        public const string RulesPath = "Assets/Game/Data/GameRules.asset";
        [Serializable] private class Imported { public Balance config; public FloorDefinition[] floors; }
        [Serializable] private class Balance
        {
            public int startingVitality, maximumVitality, travelCost, restorativeHealing, poisonDamage, throwRange;
        }

        [MenuItem("Beneath the Veil/Production/Install or Update Production Gameplay")]
        public static void Install()
        {
            AssetDatabase.Refresh();
            ImportRules();
            CreateFonts();
            PlayerSettings.defaultScreenWidth=1280;
            PlayerSettings.defaultScreenHeight=720;
            PlayerSettings.resizableWindow=true;
            EditPrefab("Assets/Game/Prefabs/Interactables/InscriptionTablet.prefab", root =>
            {
                var symbol = root.transform.Find("Symbol");
                if (symbol != null) symbol.localScale = Vector3.one * .65f;
            });
            EditPrefab("Assets/Game/Prefabs/Architecture/ElevatorUnit.prefab", root => { UpgradePanel(root.GetComponentInChildren<ElevatorPanel>(true)); UpgradeFloorNumbers(root); });
            EditPrefab("Assets/Game/Prefabs/Architecture/WisdomArea.prefab", root =>
            {
                var stele = root.transform.Find("Contents/WisdomStele");
                if (stele != null) stele.gameObject.SetActive(false);
                var marker = root.transform.Find("HighlightMarker");
                // Target particles use an authored veil mesh; scaling the entire emitter would move its samples.
                // Reduce particle sizes/rate while keeping its target surface and sampling unchanged.
                if (marker != null) foreach (ParticleSystem particle in marker.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = particle.main; main.startSize = 0.035f;
                    var emission = particle.emission; emission.rateOverTime = 18;
                }
            });
            EditPrefab("Assets/Game/Prefabs/Floors/Floor_Base.prefab", root => { UpgradeFloorNumbers(root); UpgradeGuidance(root); });
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Game/Prefabs/Floors/GemFloors" }))
                EditPrefab(AssetDatabase.GUIDToAssetPath(guid), root =>
                {
                    var sanctuary = root.GetComponent<TowerFloor>().Sanctuary;
                    if (sanctuary != null) sanctuary.transform.localPosition = FloorPrefabBuilder.SanctuaryPosition;
                });

            Scene scene = EditorSceneManager.OpenScene(BuildPaths.MainScene, OpenSceneMode.Single);
            InstallInScene(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            SceneAssembler.RegisterScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("[Production] Existing scene and prefabs migrated without regenerating tower geometry.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static void InstallInScene(Scene scene)
        {
            var tower = Object.FindFirstObjectByType<Tower>();
            if (tower == null || tower.FinalChamber == null || tower.Floors.Count != 20) return;
            ImproveVisibility(tower);
            GameRules rules = AssetDatabase.LoadAssetAtPath<GameRules>(RulesPath) ?? ImportRules();
            var graph = tower.GetComponent<ElevatorRouter>().Graph;
            graph.SetRoutes(rules.floors.Select(f => new ElevatorGraph.FloorRoutes { floor = f.floor, destinations = f.destinations }).ToArray());
            Wire.String(graph, "source", ProjectSetup.GraphSourcePath);
            EditorUtility.SetDirty(graph);
            var router = new SerializedObject(tower.GetComponent<ElevatorRouter>());
            router.FindProperty("travelRequested.m_PersistentCalls.m_Calls").ClearArray();
            router.ApplyModifiedPropertiesWithoutUndo();
            var player = Object.FindFirstObjectByType<PlayerInteractor>();
            Wire.Mask(player, "detectionMask", (1 << ProjectSetup.InteractableLayer) | 1);
            var director = tower.FinalChamber.AscentDirector;
            var cinematicAudio = director.GetComponent<AudioSource>();
            if (cinematicAudio == null) cinematicAudio = director.gameObject.AddComponent<AudioSource>();
            cinematicAudio.playOnAwake = false; cinematicAudio.spatialBlend = 0f;
            foreach (TrackAsset track in ((TimelineAsset)director.playableAsset).GetOutputTracks())
                if (track is AudioTrack) director.SetGenericBinding(track, cinematicAudio);
            Make.Record(director);
            var session = Object.FindFirstObjectByType<GameSession>() ?? new GameObject("Game Session").AddComponent<GameSession>();
            var view = Object.FindFirstObjectByType<GameInterface>() ?? new GameObject("Game Interface", typeof(RectTransform)).AddComponent<GameInterface>();
            var vitality = view.GetComponent<VitalityFeedback>();
            if (vitality == null) vitality = view.gameObject.AddComponent<VitalityFeedback>();
            Wire.Ref(vitality,"poisonSound",Clips.Sfx("sfx_reveal_night"));
            Wire.Ref(vitality,"restorativeSound",Clips.Sfx("sfx_reveal_light"));
            Wire.Ref(session, "rules", rules); Wire.Ref(session, "tower", tower); Wire.Ref(session, "player", player); Wire.Ref(session, "interfaceView", view);
            Wire.Ref(view, "titleFont", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/UI/Fonts/Cinzel SDF.asset"));
            Wire.Ref(view, "bodyFont", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/UI/Fonts/Source Sans 3 SDF.asset"));
            var displayTitle = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/UI/Fonts/Cinzel Black SDF.asset");
            if (displayTitle != null) Wire.Ref(view, "displayTitleFont", displayTitle);
            Wire.Ref(view,"endingAmbience",Clips.Ambience("amb_sanctuary_peace"));
            foreach (TowerFloor floor in tower.Floors)
            {
                UpgradeFloorNumbers(floor.gameObject);
                UpgradeGuidance(floor.gameObject);
                floor.RefreshFloorNumberLabels();
                floor.InscriptionTablet.Inscription.text = "Two inscriptions await your attention.\n[E] Read";
                Make.Record(floor.InscriptionTablet.Inscription);
                if (floor.Sanctuary != null)
                {
                    floor.Sanctuary.transform.localPosition = FloorPrefabBuilder.SanctuaryPosition;
                    floor.Sanctuary.InsertionMode = GemInsertionMode.ManualInteract;
                    Make.Record(floor.Sanctuary); Make.Record(floor.Sanctuary.transform);
                }
            }
            foreach (ElevatorPanel panel in tower.GetComponentsInChildren<ElevatorPanel>(true))
            {
                UpgradePanel(panel);
                FinalVisualRefinements.UpgradeCab(panel.transform.parent.gameObject);
                var owner = panel.GetComponentInParent<TowerFloor>();
                int number = owner != null ? owner.FloorNumber : 21;
                panel.Configure(number, rules.Floor(number).destinations);
                Make.Record(panel);
                foreach (ElevatorButton button in panel.Buttons) { Make.Record(button); Make.Record(button.NumberLabel); }
            }
            foreach (ArtifactPedestal artifact in tower.GetComponentsInChildren<ArtifactPedestal>(true)) artifact.gameObject.SetActive(false);
            EditorUtility.SetDirty(session); EditorUtility.SetDirty(view);
        }

        public static void ImproveVisibility(Tower tower)
        {
            void Fill(Transform parent,string name,Vector3 position,float intensity,float range)
            {
                Transform existing=parent.Find(name);
                GameObject root=existing!=null?existing.gameObject:new GameObject(name);
                root.transform.SetParent(parent,false);root.transform.localPosition=position;
                Light light=root.GetComponent<Light>();if(light==null) light=root.AddComponent<Light>();
                light.type=LightType.Point;light.color=new Color(.82f,.78f,1f);
                light.intensity=intensity;light.range=range;light.shadows=LightShadows.None;
                light.bounceIntensity=1.3f;
                Make.Record(root.transform);Make.Record(light);
            }
            foreach(TowerFloor floor in tower.Floors)
            {
                Fill(floor.transform,"Interaction fill",new Vector3(0,2.65f,-4.7f),3.2f,6f);
                Fill(floor.transform,"Left walkway fill",new Vector3(-4.5f,2.7f,0),2.2f,6f);
                Fill(floor.transform,"Right walkway fill",new Vector3(4.5f,2.7f,0),2.2f,6f);
                // This parent remains inactive until an actual reveal: no sanctuary or light leaks.
                Fill(floor.WisdomArea.transform.Find("Contents"),"Unveiled area fill",new Vector3(0,2.7f,4.6f),3f,6f);
                foreach(Light light in floor.GetComponentsInChildren<Light>(true))
                    if(light.name=="CabLight") {light.intensity=5f;Make.Record(light);}
            }
            Fill(tower.FinalChamber.transform,"Final chamber visibility fill",new Vector3(0,4,0),3f,13f);
            foreach(string guid in AssetDatabase.FindAssets("t:KnowledgeVisualProfile",new[]{"Assets/Game/Data/KnowledgeProfiles"}))
            {
                var profile=AssetDatabase.LoadAssetAtPath<KnowledgeVisualProfile>(AssetDatabase.GUIDToAssetPath(guid));
                Wire.Color(profile,"inscriptionColor",profile.State==KnowledgeState.ConfirmedNight?new Color(.92f,.83f,1f):profile.State==KnowledgeState.ConfirmedLight?new Color(1f,.94f,.78f):new Color(.89f,.85f,1f));
                Wire.Float(profile,"textDistortion",profile.State==KnowledgeState.ConfirmedNight?.025f:0f);
                Wire.Float(profile,"lightIntensity",2.2f);
                EditorUtility.SetDirty(profile);
            }
            var atmosphere=Object.FindFirstObjectByType<BeneathTheVeil.Presentation.AtmosphereBlender>();
            if(atmosphere!=null) {atmosphere.ApplyNow();Make.Record(atmosphere);}
        }

        public static GameRules ImportRules()
        {
            const string path = "Assets/Game/Data/MvpConfiguration.json";
            if (!File.Exists(path)) throw new InvalidOperationException("Run python Tools/import_mvp.py before installing production gameplay.");
            Imported imported = JsonUtility.FromJson<Imported>(File.ReadAllText(path));
            GameRules rules = AssetDatabase.LoadAssetAtPath<GameRules>(RulesPath);
            if (rules == null) { rules = ScriptableObject.CreateInstance<GameRules>(); AssetDatabase.CreateAsset(rules, RulesPath); }
            rules.floors = imported.floors;
            rules.startingVitality = imported.config.startingVitality; rules.maximumVitality = imported.config.maximumVitality;
            rules.travelCost = imported.config.travelCost; rules.restorativeHealing = imported.config.restorativeHealing;
            rules.poisonDamage = imported.config.poisonDamage; rules.throwRange = imported.config.throwRange;
            EditorUtility.SetDirty(rules);
            return rules;
        }

        private static void EditPrefab(string path, Action<GameObject> edit)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Existing prefab missing", path);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try { edit(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void UpgradePanel(ElevatorPanel panel)
        {
            var all = panel.GetComponentsInChildren<ElevatorButton>(true);
            if (all.Length != 21)
            {
                GameObject template = all[0].gameObject;
                var buttons = new System.Collections.Generic.List<ElevatorButton>();
                for (int i = 0; i < 21; i++)
                {
                    GameObject go = Object.Instantiate(template, panel.transform, false);
                    go.name = $"Destination_{i + 1:00}";
                    go.transform.localPosition = new Vector3((i % 3 - 1) * .28f, .45f - i / 3 * .15f, -.015f);
                    var button = go.GetComponent<ElevatorButton>();
                    Wire.Ref(button, "panel", panel);
                    button.SetDestination(i + 1);
                    button.NumberLabel.transform.localPosition = new Vector3(0,0,-.065f);
                    button.NumberLabel.rectTransform.sizeDelta = new Vector2(.23f,.13f);
                    button.NumberLabel.fontSize = 1.05f;
                    button.NumberLabel.alignment = TextAlignmentOptions.Center;
                    button.PrimaryHoldDuration = .5f;
                    var mesh = go.transform.Find("Button");
                    if (mesh != null) { mesh.localPosition = new Vector3(0,0,-.03f); mesh.localScale = new Vector3(.7f,.7f,1); }
                    var collider = go.GetComponent<BoxCollider>(); collider.center = new Vector3(0,0,-.035f); collider.size = new Vector3(.25f,.135f,.08f);
                    buttons.Add(button);
                }
                foreach (ElevatorButton old in all) Object.DestroyImmediate(old.gameObject);
                Wire.Refs(panel, "buttons", buttons);
            }
            else Wire.Refs(panel, "buttons", all.OrderBy(b => b.Destination).ToArray());
            // Apply the presentation migration even when the destination count is already correct.
            // Existing scene instances may carry mesh/transform overrides from the original round controls.
            Mesh rectangular = new PropMeshes(new BuildContext(false)).ElevatorButton;
            foreach (ElevatorButton button in panel.Buttons)
            {
                int i=button.Destination-1;
                button.transform.localPosition=new Vector3((i%3-1)*.28f,.40f-i/3*.15f,-.015f);
                button.transform.localRotation=Quaternion.identity;
                button.transform.localScale=Vector3.one;
                Transform face=button.transform.Find("Button");
                face.localPosition=new Vector3(0,0,-.015f);
                face.localRotation=Quaternion.identity;face.localScale=Vector3.one;
                face.GetComponent<MeshFilter>().sharedMesh=rectangular;
                TMP_Text number=button.NumberLabel;
                number.fontSize=.85f;number.alignment=TextAlignmentOptions.Center;
                number.textWrappingMode=TextWrappingModes.NoWrap;
                number.rectTransform.anchorMin=number.rectTransform.anchorMax=number.rectTransform.pivot=new Vector2(.5f,.5f);
                number.rectTransform.sizeDelta=new Vector2(.23f,.12f);
                number.transform.localRotation=Quaternion.identity;number.transform.localScale=Vector3.one;
                number.margin=Vector4.zero;number.ForceMeshUpdate(true,true);
                number.transform.localPosition=new Vector3(0,0,-.065f)-number.textBounds.center;
                var collider=button.GetComponent<BoxCollider>();
                collider.center=new Vector3(0,0,-.035f);collider.size=new Vector3(.25f,.135f,.08f);
                Make.Record(button.transform);Make.Record(face);Make.Record(face.GetComponent<MeshFilter>());
                Make.Record(number);Make.Record(number.transform);Make.Record(collider);
            }
            var plate = panel.transform.Find("Plate");
            if (plate != null) plate.localScale = new Vector3(2.6f, 2.5f, 1);
            var indicator = panel.transform.Find("TravelIndicator");
            TMP_Text label = indicator != null ? indicator.GetComponent<TMP_Text>() :
                Make.Text("TravelIndicator", panel.transform, "FLOOR\n01", .85f, new Color(1,.88f,.65f), new Vector3(0,.72f,-.055f), Vector3.zero, new Vector2(.9f,.4f));
            // Header: label and number sit together between the light strip (y .54) and the plate top
            // (y .83); auto-sizing keeps the longest state ("DESCENDING") inside the plate.
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true; label.fontSizeMin = .36f; label.fontSizeMax = .62f;
            label.lineSpacing = -8;
            label.margin = Vector4.zero;
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(.5f, .5f);
            label.rectTransform.sizeDelta = new Vector2(.80f, .25f);
            label.transform.localPosition = new Vector3(0, .688f, -.055f);
            label.transform.localRotation = Quaternion.identity; label.transform.localScale = Vector3.one;
            Make.Record(label); Make.Record(label.transform);
            FinalVisualRefinements.StyleFloorSign(label);
            Wire.Ref(panel, "indicator", label);
            var light = panel.GetComponentInChildren<Light>();
            if (light != null) { light.intensity = 1.4f; light.range = 2.2f; }
            FinalVisualRefinements.UpgradeButtons(panel);
        }

        private static void UpgradeFloorNumbers(GameObject root)
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/UI/Fonts/Cinzel SDF.asset");
            Material worldNumbers=AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/UI/Fonts/World Numbers.mat");
            foreach (TMP_Text label in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (label.name.StartsWith("ShaftNumber"))
                {
                    TowerFloor.AlignArchitecturalNumber(label);
                    label.rectTransform.sizeDelta = new Vector2(1.5f,.72f);
                    label.fontSize = 5.1f;
                    if (font != null) label.font = font;
                    if(worldNumbers!=null) label.fontSharedMaterial=worldNumbers;
                    TowerFloor.AlignArchitecturalNumber(label);
                    Make.Record(label); Make.Record(label.transform);
                }
                if(label.name=="FloorNumber" && label.transform.parent.name=="Tympanum")
                {
                    if(font!=null) label.font=font;
                    if(worldNumbers!=null) label.fontSharedMaterial=worldNumbers;
                    Make.Record(label);
                }
                if (label.name == "PlaqueNumber") { label.gameObject.SetActive(false); Make.Record(label.gameObject); }
            }
            var plaque = root.transform.Find("Architecture/FloorNumbers/WisdomPlaque");
            if (plaque != null) { plaque.gameObject.SetActive(false); Make.Record(plaque.gameObject); }
        }

        private static void UpgradeGuidance(GameObject root)
        {
            Vector3[] positions={new Vector3(.4f,1.2f,3.7f),new Vector3(0,1.25f,3.8f),new Vector3(0,1.35f,FloorPrefabBuilder.SanctuaryPosition.z-.2f)};
            for(int i=0;i<3;i++)
            {
                Transform point=root.transform.Find($"GemGuidance/Waypoints/Waypoint_{8+i}");
                if(point==null) continue;
                point.localPosition=positions[i]; Make.Record(point);
            }
        }

        private static void CreateFonts()
        {
            TMP_FontAsset Create(string source, string name)
            {
                string path = $"Assets/Game/UI/Fonts/{name} SDF.asset";
                var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                if (existing != null) return existing;
                Font font = AssetDatabase.LoadAssetAtPath<Font>(source);
                if (font == null) throw new FileNotFoundException("Requested font missing", source);
                TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(font, 64, 8, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic);
                asset.name = name + " SDF";
                AssetDatabase.CreateAsset(asset, path);
                AssetDatabase.AddObjectToAsset(asset.material, asset);
                foreach (Texture2D atlas in asset.atlasTextures) AssetDatabase.AddObjectToAsset(atlas, asset);
                asset.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 !?.,:;'\"-+/()[]%·−×↑↓→○●◇➜", out string missing);
                EditorUtility.SetDirty(asset);
                return asset;
            }
            TMP_FontAsset body = Create("Assets/Game/UI/Fonts/SourceSans3-Regular.ttf", "Source Sans 3");
            TMP_FontAsset title = Create("Assets/Game/UI/Fonts/Cinzel.ttf", "Cinzel");
            title.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { body, TMP_Settings.defaultFontAsset };
            body.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };
            EditorUtility.SetDirty(title); EditorUtility.SetDirty(body);
            const string worldPath="Assets/Game/UI/Fonts/World Numbers.mat";
            Material world=AssetDatabase.LoadAssetAtPath<Material>(worldPath);
            if(world==null) {world=new Material(title.material);AssetDatabase.CreateAsset(world,worldPath);}
            world.SetFloat("_CullMode",2f);
            EditorUtility.SetDirty(world);
        }
    }
}
