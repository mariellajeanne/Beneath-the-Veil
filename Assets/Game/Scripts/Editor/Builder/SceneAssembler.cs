using System.Collections.Generic;
using BeneathTheVeil.Data;
using BeneathTheVeil.DebugTools;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Player;
using BeneathTheVeil.Presentation;
using BeneathTheVeil.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Assembles a tower scene from the saved prefabs: every floor is a prefab instance with
    /// per-floor overrides (number, labels, placeholder text), plus atmosphere, player, cinematics and
    /// the removable debug tools. An existing scene is never replaced unless explicitly requested.
    /// </summary>
    public static class SceneAssembler
    {
        public const string SandboxScene = BuildPaths.Scenes + "/Sandbox_FiveFloors.unity";

        public static bool Assemble(TowerAssets assets, string scenePath, int firstFloor, int lastFloor, bool includeFinalChamber, int startFloor, bool replaceExisting)
        {
            if (!replaceExisting && BuildContext.Exists(scenePath))
            {
                Debug.Log("[Build] Scene exists, left untouched: " + scenePath);
                return false;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            assets.ReloadAfterSceneChange();
            TowerLayout layout = assets.Layout;

            // ----- Tower -----
            var towerGo = new GameObject("Tower");
            var tower = towerGo.AddComponent<Tower>();
            GameObject floorsRoot = Make.Group("Floors", towerGo.transform);
            var floors = new List<TowerFloor>();
            for (int n = firstFloor; n <= lastFloor; n++)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(assets.FloorPrefab(n), floorsRoot.transform);
                instance.name = $"Floor_{n:00}";
                instance.transform.localPosition = new Vector3(0f, layout.GetFloorHeight(n), 0f);
                var floor = instance.GetComponent<TowerFloor>();
                Wire.Int(floor, "floorNumber", n);
                floor.RefreshFloorNumberLabels();
                foreach (TMP_Text label in instance.GetComponentsInChildren<TMP_Text>(true))
                {
                    Make.Record(label);
                }

                var inscription = floor.InscriptionTablet.GetComponentInChildren<TMP_Text>(true);
                inscription.text = $"<b>Floor {n:00}</b>\nPlaceholder inscription. The final clue for this floor will be written here.";
                Make.Record(inscription);
                floors.Add(floor);
            }

            FinalChamber chamber = null;
            if (includeFinalChamber)
            {
                var chamberGo = (GameObject)PrefabUtility.InstantiatePrefab(assets.FinalChamber, towerGo.transform);
                chamberGo.transform.localPosition = new Vector3(0f, layout.GetFloorHeight(layout.FinalFloor), 0f);
                chamber = chamberGo.GetComponent<FinalChamber>();
            }

            if (firstFloor == 1)
            {
                var crown = (GameObject)PrefabUtility.InstantiatePrefab(assets.Crown, towerGo.transform);
                crown.transform.localPosition = new Vector3(0f, layout.GetFloorHeight(1) + layout.FloorSpacing, 0f);
            }

            Wire.Ref(tower, "layout", layout);
            Wire.Refs(tower, "floors", floors);
            Wire.Ref(tower, "finalChamber", chamber);

            // Elevator panels: the three graph destinations of each floor (re-read at runtime from the router).
            var router = towerGo.AddComponent<ElevatorRouter>();
            Wire.Ref(router, "graph", assets.ElevatorGraph);
            foreach (ElevatorPanel elevatorPanel in towerGo.GetComponentsInChildren<ElevatorPanel>(true))
            {
                var ownerFloor = elevatorPanel.GetComponentInParent<TowerFloor>(true);
                int number = ownerFloor != null ? ownerFloor.FloorNumber : layout.FinalFloor;
                elevatorPanel.Configure(number, assets.ElevatorGraph != null ? assets.ElevatorGraph.DestinationsFor(number) : null);
                Make.Record(elevatorPanel);
                foreach (ElevatorButton button in elevatorPanel.Buttons)
                {
                    Make.Record(button);
                    Make.Record(button.NumberLabel);
                }
            }

            // Restored sanctuaries light their monument on Floor 21 (scene-level wiring between prefabs).
            if (chamber != null)
            {
                foreach (TowerFloor floor in floors)
                {
                    if (floor.Sanctuary == null) continue;
                    Monument monument = chamber.GetMonument(floor.Sanctuary.Gemstone);
                    if (monument == null) continue;
                    UnityEventTools.AddVoidPersistentListener(floor.Sanctuary.OnRestored, monument.Illuminate);
                    Make.Record(floor.Sanctuary);
                }
            }

            // ----- Atmosphere -----
            AtmosphereBlender atmosphere = BuildAtmosphere(assets, layout);

            // ----- Player -----
            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(assets.Player);
            playerGo.name = "Player";
            TowerFloor start = floors.Find(f => f.FloorNumber == startFloor) ?? floors[0];
            playerGo.transform.SetPositionAndRotation(start.ArrivalPoint.position, Quaternion.identity);
            Wire.Ref(playerGo.GetComponent<ElixirTargeting>(), "tower", tower);
            var interactor = playerGo.GetComponent<PlayerInteractor>();
            var controller = playerGo.GetComponent<FirstPersonController>();
            ScreenFader fader = playerGo.GetComponentInChildren<ScreenFader>(true);

            // ----- Cinematics -----
            GameObject cinematics = new GameObject("Cinematics");
            Canvas overlayCanvas = PlayerPrefabBuilder.Canvas("CinematicOverlay", cinematics.transform, 50);
            overlayCanvas.gameObject.AddComponent<Animator>();
            CanvasGroup white = PlayerPrefabBuilder.FullScreenOverlay("WhiteOverlay", overlayCanvas.transform, new Color(1f, 0.99f, 0.95f));
            PlayableDirector director = null;
            if (chamber != null)
            {
                GameObject directorGo = Make.Group("AscentDirector", cinematics.transform);
                director = directorGo.AddComponent<PlayableDirector>();
                director.playableAsset = assets.Ascent;
                director.playOnAwake = false;
                director.extrapolationMode = DirectorWrapMode.Hold;
                Transform c = chamber.transform;
                AscentTimelineBuilder.Bind(director, new AscentBindings
                {
                    Player = playerGo,
                    CinematicCamera = c.Find("AscensionPlatform/" + AscentPaths.Camera).gameObject,
                    EnergyStreams = c.Find("EnergyStreams").gameObject,
                    ConvergenceBurst = c.Find("ConvergenceBurst").gameObject,
                    Floor21Haze = c.Find("Floor21Haze").gameObject,
                    Platform = c.Find("AscensionPlatform").GetComponent<Animator>(),
                    Atmosphere = atmosphere.GetComponent<Animator>(),
                    WhiteOut = overlayCanvas.GetComponent<Animator>(),
                });
                Wire.Ref(chamber, "ascentDirector", director);
            }

            // ----- Development tools (disabled in release players by DebugToolsGate) -----
            GameObject debugGo = new GameObject("DebugTools");
            debugGo.AddComponent<DebugToolsGate>();
            var travel = debugGo.AddComponent<DebugTravel>();
            Wire.Ref(travel, "tower", tower);
            Wire.Ref(travel, "player", controller);
            Wire.Ref(travel, "fader", fader);
            var panel = debugGo.AddComponent<DebugPreviewPanel>();
            Wire.Ref(panel, "tower", tower);
            Wire.Ref(panel, "travel", travel);
            Wire.Ref(panel, "interactor", interactor);
            Wire.Ref(panel, "ascensionActivator", chamber != null ? chamber.GetComponentInChildren<AscensionActivator>(true) : null);
            Wire.Ref(panel, "atmosphere", atmosphere);
            Wire.Ref(panel, "awakeningOverlay", white);
            Wire.Bool(panel, "openOnStart", false);

            // GameSession handles production travel; development-only navigation remains isolated.
            Make.Record(router);

            // ----- Render settings -----
            RenderSettings.skybox = null;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.4f;
            Lightmapping.lightingSettings = assets.Lighting;
            atmosphere.ApplyNow();
            BeneathTheVeil.EditorTools.ProductionInstaller.InstallInScene(scene);

            BuildContext.EnsureFolder(System.IO.Path.GetDirectoryName(scenePath)?.Replace('\\', '/'));
            if (!EditorSceneManager.SaveScene(scene, scenePath))
            {
                throw new System.InvalidOperationException("Could not save scene " + scenePath);
            }

            Debug.Log("[Build] Scene saved: " + scenePath);
            return true;
        }

        private static AtmosphereBlender BuildAtmosphere(TowerAssets assets, TowerLayout layout)
        {
            var root = new GameObject("Atmosphere");
            var blender = root.AddComponent<AtmosphereBlender>();
            root.AddComponent<Animator>();
            AudioSource drone = root.AddComponent<AudioSource>();
            drone.clip = Clips.Ambience("amb_tower_drone");
            drone.loop = true;
            drone.playOnAwake = true;
            drone.volume = 0.35f;
            drone.spatialBlend = 0f;

            GameObject globalGo = Make.Group("GlobalVolume", root.transform);
            var global = globalGo.AddComponent<Volume>();
            global.isGlobal = true;
            global.sharedProfile = assets.BaseProfile;
            GameObject awakeGo = Make.Group("AwakeningVolume", root.transform);
            var awake = awakeGo.AddComponent<Volume>();
            awake.isGlobal = true;
            awake.priority = 10f;
            awake.weight = 0f;
            awake.sharedProfile = assets.AwakeningProfile;

            GameObject lightGo = Make.Group("LightFromAbove", root.transform, new Vector3(0f, layout.GetFloorHeight(1) + 18f, 0f), new Vector3(90f, 0f, 0f));
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 48f;
            light.innerSpotAngle = 20f;
            light.range = 130f;
            light.color = new Color(1f, 0.88f, 0.7f);
            light.intensity = 2f;
            light.shadows = LightShadows.None;

            var fog = new Gradient();
            fog.SetKeys(
                new[]
                {
                    new GradientColorKey(ProjectSetup.Hex("231636"), 0f), new GradientColorKey(ProjectSetup.Hex("5B3C86"), 0.3f),
                    new GradientColorKey(ProjectSetup.Hex("D17EAA"), 0.55f), new GradientColorKey(ProjectSetup.Hex("F2A16E"), 0.78f),
                    new GradientColorKey(ProjectSetup.Hex("FFF4D6"), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            var ambient = new Gradient();
            ambient.SetKeys(
                new[]
                {
                    new GradientColorKey(ProjectSetup.Hex("7462A8"), 0f), new GradientColorKey(ProjectSetup.Hex("8466B4"), 0.3f),
                    new GradientColorKey(ProjectSetup.Hex("B07090"), 0.55f), new GradientColorKey(ProjectSetup.Hex("E0A070"), 0.78f),
                    new GradientColorKey(ProjectSetup.Hex("FFF0C8"), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            var so = new SerializedObject(blender);
            so.FindProperty("fogColor").gradientValue = fog;
            so.FindProperty("ambientSkyColor").gradientValue = ambient;
            so.ApplyModifiedPropertiesWithoutUndo();
            Wire.Ref(blender, "awakeningVolume", awake);
            Wire.Ref(blender, "lightFromAbove", light);
            BeneathTheVeil.EditorTools.FinalVisualRefinements.BuildLuminousVeil(blender);
            return blender;
        }

        /// <summary>Adds the main scene (first) and the sandbox to the build settings.</summary>
        public static void RegisterScenes()
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(new GUID(AssetDatabase.AssetPathToGUID(BuildPaths.MainScene)), true) };
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
