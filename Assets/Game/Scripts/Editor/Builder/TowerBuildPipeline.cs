using System.Collections.Generic;
using System.Linq;
using BeneathTheVeil.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>Everything the scene assembler needs, produced by <see cref="TowerBuildPipeline.BuildAssets"/>.</summary>
    public sealed class TowerAssets
    {
        public TowerLayout Layout;
        public ElevatorGraph ElevatorGraph;
        public GameObject Player;
        public GameObject Crown;
        public GameObject FinalChamber;
        public readonly GameObject[] ThemeFloors = new GameObject[MaterialLibrary.ThemeDefinitions.Length];
        public readonly Dictionary<int, GameObject> GemFloors = new Dictionary<int, GameObject>();
        public readonly Dictionary<int, GemstoneDefinition> GemByFloor = new Dictionary<int, GemstoneDefinition>();
        public VolumeProfile BaseProfile;
        public VolumeProfile AwakeningProfile;
        public LightingSettings Lighting;
        public UnityEngine.Timeline.TimelineAsset Ascent;

        /// <summary>
        /// Opening a new scene can unload assets created earlier in the same run; reload them by path so
        /// the references written into the scene are valid.
        /// </summary>
        public void ReloadAfterSceneChange()
        {
            T Reload<T>(T asset) where T : Object
            {
                string path = AssetDatabase.GetAssetPath(asset);
                return string.IsNullOrEmpty(path) ? asset : AssetDatabase.LoadAssetAtPath<T>(path);
            }

            Ascent = AssetDatabase.LoadAssetAtPath<UnityEngine.Timeline.TimelineAsset>(AscentTimelineBuilder.TimelinePath);
            BaseProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookBuilder.BaseProfilePath);
            AwakeningProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookBuilder.AwakeningProfilePath);
            Lighting = AssetDatabase.LoadAssetAtPath<LightingSettings>(LookBuilder.LightingPath);
            Layout = AssetDatabase.LoadAssetAtPath<TowerLayout>(ProjectSetup.LayoutPath);
            ElevatorGraph = AssetDatabase.LoadAssetAtPath<ElevatorGraph>(ProjectSetup.ElevatorGraphPath);
            Player = Reload(Player);
            Crown = Reload(Crown);
            FinalChamber = Reload(FinalChamber);
        }

        /// <summary>The prefab to place for a floor number (1..20): its gem variant or its depth theme.</summary>
        public GameObject FloorPrefab(int floorNumber)
        {
            if (GemFloors.TryGetValue(floorNumber, out GameObject gemFloor)) return gemFloor;
            return ThemeFloors[ThemeIndex(floorNumber)];
        }

        public static int ThemeIndex(int floorNumber)
        {
            int index = 0;
            for (int i = 0; i < MaterialLibrary.ThemeDefinitions.Length; i++)
            {
                if (floorNumber >= MaterialLibrary.ThemeDefinitions[i].firstFloor) index = i;
            }

            return index;
        }
    }

    /// <summary>
    /// Runs every build step in dependency order. With Overwrite = false only missing assets are created,
    /// so manual edits to existing prefabs, materials and scenes are never replaced.
    /// </summary>
    public static class TowerBuildPipeline
    {
        public static void Setup(BuildContext ctx)
        {
            ProjectSetup.ConfigureLayers();
            ProjectSetup.EnsureTextMeshProEssentials();
            ProjectSetup.CreateInputActions(ctx);
            MaterialLibrary.ConfigureTextureImporters();

            // Name the player build (window title, exe metadata) unless someone already chose a name.
            if (PlayerSettings.productName == "GAMEDEV-mariella-final-project")
            {
                PlayerSettings.productName = "Beneath the Veil";
            }

            AssetDatabase.SaveAssets();
        }

        public static TowerAssets BuildAssets(BuildContext ctx)
        {
            var result = new TowerAssets();
            var mats = new MaterialLibrary(ctx);
            var arch = new ArchitectureMeshes(ctx);
            var props = new PropMeshes(ctx);
            var anim = new AnimationAssetBuilder(ctx, arch, props);
            var look = new LookBuilder(ctx);

            result.Layout = ProjectSetup.CreateLayout(ctx);
            result.ElevatorGraph = ProjectSetup.CreateElevatorGraph(ctx);
            GemstoneDefinition[] gems = ProjectSetup.CreateGemstones(ctx, mats);
            ProjectSetup.CreateKnowledgeProfiles(ctx, props);
            AssetDatabase.SaveAssets();

            var interactables = new InteractablePrefabs(ctx, mats, props, anim);
            GameObject shatter = interactables.ElixirShatter();
            GameObject projectile = interactables.ElixirProjectile(shatter);
            GameObject absorption = interactables.WisdomAbsorption();
            GameObject acquire = interactables.ArtifactAcquire();
            GameObject gemBase = interactables.GemstoneBase();
            GameObject chest = interactables.Chest();
            GameObject tablet = interactables.Tablet();
            GameObject elixir = interactables.ElixirStand();
            interactables.ArtifactPedestal(acquire); // unused prefab, kept (artifact mechanic dropped)

            var sanctuaries = new SanctuaryPrefabBuilder(ctx, mats, props, anim);
            GameObject sanctuaryBase = sanctuaries.Base();

            var floors = new FloorPrefabBuilder(ctx, mats, arch, props, anim);
            GameObject elevator = floors.ElevatorUnit();
            GameObject wisdom = floors.WisdomAreaPrefab(absorption);
            GameObject gates = floors.SectorGatesPrefab();
            GameObject floorBase = floors.FloorBase(elevator, wisdom, gates, tablet, chest, elixir);
            for (int i = 0; i < result.ThemeFloors.Length; i++)
            {
                result.ThemeFloors[i] = floors.ThemeVariant(floorBase, i, floors.Decor(i), look.Theme(i));
            }

            foreach (GemstoneDefinition gem in gems)
            {
                GameObject gemPrefab = interactables.GemstoneVariant(gemBase, gem);
                GameObject sanctuary = sanctuaries.Variant(sanctuaryBase, gem);
                GameObject theme = result.ThemeFloors[TowerAssets.ThemeIndex(gem.HomeFloor)];
                result.GemFloors[gem.HomeFloor] = floors.GemVariant(theme, gem, gemPrefab, sanctuary);
                result.GemByFloor[gem.HomeFloor] = gem;
            }

            var chamberBuilder = new FinalChamberBuilder(ctx, mats, arch, props);
            List<GameObject> monuments = gems.Select(chamberBuilder.Monument).ToList();
            result.FinalChamber = chamberBuilder.Chamber(elevator, monuments);
            result.Crown = chamberBuilder.Crown();

            result.Player = new PlayerPrefabBuilder(ctx, interactables).Player(projectile);
            result.BaseProfile = look.Base;
            result.AwakeningProfile = look.Awakening;
            result.Lighting = look.Lighting;
            result.Ascent = new AscentTimelineBuilder(ctx).Build();

            AssetDatabase.SaveAssets();
            Debug.Log("[Build] Assets ready (overwrite = " + ctx.Overwrite + ")");
            return result;
        }
    }
}
