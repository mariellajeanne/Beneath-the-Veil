using System.Collections.Generic;
using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Presentation;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering.Universal;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Builds Floor 21 (solid foundation, six monuments, dormant ascension platform, concealing haze)
    /// and the crown that caps the tower above Floor 01.
    /// </summary>
    public sealed class FinalChamberBuilder
    {
        public const float ChamberHeight = 7.6f;
        public const float MonumentRadius = 4.45f;

        /// <summary>Monument angle per gem (the elevator at 180° stays clear).</summary>
        public static readonly (string gem, float angle)[] MonumentLayout =
        {
            ("Amber", 330f), ("Diamond", 30f), ("Emerald", 90f), ("Malachite", 270f), ("Ruby", 150f), ("Sapphire", 210f),
        };

        public static readonly float[] HazeHeights = { 4.8f, 5.4f, 6.0f, 6.6f, 7.2f };

        private readonly BuildContext ctx;
        private readonly MaterialLibrary mats;
        private readonly ArchitectureMeshes arch;
        private readonly PropMeshes props;

        public FinalChamberBuilder(BuildContext ctx, MaterialLibrary mats, ArchitectureMeshes arch, PropMeshes props)
        {
            this.ctx = ctx;
            this.mats = mats;
            this.arch = arch;
            this.props = props;
        }

        private Material GlyphMaterial => mats.PlatformDisc;

        public GameObject Monument(GemstoneDefinition gem)
        {
            string path = $"{BuildPaths.PrefabsArchitecture}/Monuments/Monument_{gem.DisplayName}.prefab";
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var root = new GameObject("Monument_" + gem.DisplayName);
            var monument = root.AddComponent<Monument>();
            AudioSource audio = Fx.Audio(root, null, 1f, 30f);
            GameObject body = Make.Mesh("Body", root.transform, props.MonumentBody, new[] { mats.MonumentStone, mats.MonumentCrystal });
            Make.Box(body, new Vector3(0f, 1.3f, 0f), new Vector3(1.1f, 2.6f, 1.1f));
            GameObject crystal = Make.Mesh("Crystal", root.transform, props.MonumentCrystal, mats.MonumentCrystal, new Vector3(0f, 3.35f, 0f), default, false);
            Wire.Float(crystal.AddComponent<Floater>(), "spinSpeed", 12f);
            Make.Mesh("GemInset", body.transform, props.Gem, gem.GemMaterial, new Vector3(0f, 1.2f, -0.33f), new Vector3(-90f, 0f, 0f), false).transform.localScale = Vector3.one * 1.3f;
            Make.Text("Name", body.transform, gem.DisplayName, 2.2f, new Color(0.85f, 0.8f, 0.95f), new Vector3(0f, 0.38f, -0.465f), Vector3.zero, new Vector2(1f, 0.2f));
            Light light = Fx.PointLight(root.transform, "GlowLight", new Vector3(0f, 3.2f, -0.3f), gem.GlowColor.ToLight(), 0f, 7f);
            // Dim violet uplight so dormant monuments stay readable (no gem colour while dormant).
            Fx.PointLight(root.transform, "DormantUplight", new Vector3(0f, 0.6f, -0.9f), new Color(0.55f, 0.45f, 0.85f), 1.4f, 3.6f);
            ParticleSystem motes = Fx.Create(root.transform, "IdleMotes", new Vector3(0f, 3.3f, 0f), new FxSpec
            {
                Material = mats.ParticleSoft, Rate = 10f, LifetimeMin = 1.5f, LifetimeMax = 3f, SpeedMin = 0.05f, SpeedMax = 0.15f,
                SizeMin = 0.04f, SizeMax = 0.09f, Radius = 0.45f, Noise = 0.15f, ColorA = gem.BaseColor, ColorB = Color.white, PlayOnAwake = false
            });
            ParticleSystem burst = Fx.Create(root.transform, "IgniteBurst", new Vector3(0f, 3.3f, 0f), new FxSpec
            {
                Material = mats.ParticleSpark, Loop = false, Duration = 1f, Rate = 0f, Burst = 80, LifetimeMin = 0.6f, LifetimeMax = 1.4f,
                SpeedMin = 1f, SpeedMax = 3f, SizeMin = 0.04f, SizeMax = 0.1f, Radius = 0.2f, Drag = 1.5f, ColorA = gem.BaseColor,
                ColorB = Color.white, PlayOnAwake = false
            });
            Wire.Ref(monument, "gemstone", gem);
            Wire.Refs(monument, "glowRenderers", new Renderer[] { body.GetComponent<MeshRenderer>(), crystal.GetComponent<MeshRenderer>() });
            Wire.Ref(monument, "glowLight", light);
            Wire.Ref(monument, "idleMotes", motes);
            Wire.Ref(monument, "igniteBurst", burst);
            Wire.Ref(monument, "effectAudio", audio);
            Wire.Ref(monument, "igniteSound", Clips.Sfx("sfx_monument_ignite"));
            BeneathTheVeil.EditorTools.FinalVisualRefinements.UpgradeMonument(root);
            return ctx.SavePrefab(root, path);
        }

        public GameObject Chamber(GameObject elevator, IList<GameObject> monumentPrefabs)
        {
            string path = BuildPaths.PrefabsFloors + "/Floor_21_FinalChamber.prefab";
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            ThemeMaterials t = mats.Theme(4);
            var root = new GameObject("Floor_21_FinalChamber");
            var chamber = root.AddComponent<FinalChamber>();

            GameObject architecture = Make.Group("Architecture", root.transform);
            GameObject floorGo = Make.Mesh("Foundation", architecture.transform, props.FoundationFloor, new[] { mats.Floor21Stone, t.Trim, t.Accent }, default, default, true, true);
            floorGo.AddComponent<MeshCollider>().sharedMesh = props.FoundationFloor;
            Mesh wallMesh = arch.FoundationWall(ChamberHeight);
            GameObject wall = Make.Mesh("FoundationWall", architecture.transform, wallMesh, new[] { mats.Floor21Wall, t.Trim }, default, default, true, true);
            wall.AddComponent<MeshCollider>().sharedMesh = wallMesh;
            GameObject pilasters = Make.Group("Pilasters", architecture.transform);
            foreach (float a in new[] { 0f, 60f, 120f, 163f, 197f, 240f, 300f })
            {
                GameObject p = Make.Mesh($"Pilaster_{a:000}", pilasters.transform, arch.Pilaster, t.Trim, MeshBuilder.Polar(FloorDimensions.WallInner, a, 0f), new Vector3(0f, a, 0f), true, true);
                p.transform.localScale = new Vector3(1.2f, ChamberHeight / FloorDimensions.StoreyHeight, 1.2f);
            }

            GameObject elevatorInstance = (GameObject)PrefabUtility.InstantiatePrefab(elevator, root.transform);
            elevatorInstance.transform.Find("Tympanum/FloorNumber").GetComponent<TMP_Text>().text = "21";
            Make.Record(elevatorInstance.transform.Find("Tympanum/FloorNumber").GetComponent<TMP_Text>());
            GameObject arrival = Make.Group("ArrivalPoint", root.transform, FloorPrefabBuilder.ArrivalPosition);
            GameObject plaque = Make.Mesh("Plaque", architecture.transform, props.FlatQuad, t.Trim, new Vector3(0f, 3.2f, 5.9f), new Vector3(-90f, 0f, 0f), false);
            plaque.transform.localScale = new Vector3(1.8f, 1f, 0.5f);
            Make.Text("PlaqueText", architecture.transform, "Floor 21", 3f, new Color(1f, 0.92f, 0.78f), new Vector3(0f, 3.2f, 5.88f), Vector3.zero, new Vector2(1.8f, 0.5f));

            // Monuments in a ring, facing the platform.
            GameObject monumentsRoot = Make.Group("Monuments", root.transform);
            var monuments = new List<Monument>();
            foreach (GameObject prefab in monumentPrefabs)
            {
                string gemName = prefab.name.Replace("Monument_", "");
                float angle = 0f;
                foreach (var entry in MonumentLayout) if (entry.gem == gemName) angle = entry.angle;
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, monumentsRoot.transform);
                instance.transform.localPosition = MeshBuilder.Polar(MonumentRadius, angle, 0f);
                instance.transform.localEulerAngles = new Vector3(0f, angle, 0f);
                Make.Record(instance.transform);
                monuments.Add(instance.GetComponent<Monument>());
            }

            (_, Transform standPoint, Transform focus) = BuildPlatform(root.transform, chamber);
            BuildEnergyStreams(root.transform, monuments, focus);

            // Haze layers that hide Floor 21 from the floors above (deactivated by the Timeline before the lift).
            GameObject haze = Make.Group("Floor21Haze", root.transform);
            Material hazeMaterial = mats.ShaftHaze;
            foreach (float h in HazeHeights)
            {
                Make.Mesh($"HazeLayer_{h:0.0}", haze.transform, props.HazeDisc, hazeMaterial, new Vector3(0f, h, 0f), new Vector3(0f, h * 40f, 0f), false);
            }

            GameObject lighting = Make.Group("Lighting", root.transform);
            Fx.PointLight(lighting.transform, "Fill", new Vector3(0f, 4.2f, 0f), new Color(0.5f, 0.38f, 0.8f), 5f, 16f);
            Fx.PointLight(lighting.transform, "ElevatorFill", new Vector3(0f, 2.5f, -4.5f), new Color(0.6f, 0.5f, 0.9f), 1.2f, 6f);
            Fx.Create(lighting.transform, "DeepMotes", new Vector3(0f, 2.5f, 0f), new FxSpec
            {
                Material = mats.ParticleSoft, Rate = 10f, LifetimeMin = 6f, LifetimeMax = 9f, SpeedMin = 0.02f, SpeedMax = 0.06f,
                SizeMin = 0.04f, SizeMax = 0.1f, Shape = ParticleSystemShapeType.Circle, Radius = 5.5f, RadiusThickness = 0.8f,
                ShapeRotation = new Vector3(-90f, 0f, 0f), Noise = 0.15f, ColorA = new Color(0.5f, 0.32f, 0.8f, 0.5f), ColorB = new Color(0.82f, 0.5f, 0.67f, 0.35f)
            });
            GameObject ambience = Make.Group("Ambience", root.transform, new Vector3(0f, 2f, 0f));
            Fx.Audio(ambience, Clips.Ambience("amb_floor21_deep"), 0.4f, 14f);

            Wire.Ref(chamber, "arrivalPoint", arrival.transform);
            Wire.Refs(chamber, "monuments", monuments);
            Wire.Ref(chamber, "platformStandPoint", standPoint);
            BeneathTheVeil.EditorTools.FinalVisualRefinements.UpgradeChamber(root);
            return ctx.SavePrefab(root, path);
        }

        private (GameObject, Transform, Transform) BuildPlatform(Transform parent, FinalChamber chamber)
        {
            GameObject platform = Make.Group("AscensionPlatform", parent);
            platform.AddComponent<Animator>();
            GameObject lift = Make.Group("Lift", platform.transform);
            GameObject disc = Make.Mesh("Disc", lift.transform, props.AscensionDisc, new[] { mats.MonumentStone, mats.PlatformDisc });
            disc.AddComponent<MeshCollider>().sharedMesh = props.AscensionDisc;
            GameObject focus = Make.Group("EnergyFocus", lift.transform, new Vector3(0f, 1.2f, 0f));

            GameObject activatorGo = Make.Group("Activator", lift.transform, new Vector3(0f, 0f, 0.85f));
            activatorGo.layer = ProjectSetup.InteractableLayer;
            Make.Box(activatorGo, new Vector3(0f, 0.6f, 0f), new Vector3(0.5f, 1.2f, 0.5f));
            var activator = activatorGo.AddComponent<AscensionActivator>();
            Make.Mesh("Pedestal", activatorGo.transform, props.ActivatorPedestal, mats.MonumentStone);
            GameObject orb = Make.Mesh("Orb", activatorGo.transform, props.Orb, mats.MonumentCrystal, new Vector3(0f, 1.18f, 0f), default, false);
            orb.transform.localScale = Vector3.one * 0.32f;
            orb.AddComponent<Floater>();
            Wire.Ref(activator, "chamber", chamber);
            Wire.String(activator, "primaryPrompt", AscensionActivator.AwakenPrompt);
            Wire.String(activator, "displayName", AscensionActivator.HeartName);
            Wire.Float(activator, "primaryHoldDuration", 1.5f);

            GameObject stand = Make.Group("StandPoint", lift.transform, new Vector3(0f, 0.05f, -0.75f));
            GameObject rig = Make.Group("CameraRig", lift.transform, new Vector3(0f, 1.62f, -0.75f));
            GameObject cameraGo = Make.Group("CinematicCamera", rig.transform);
            var camera = cameraGo.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 200f;
            camera.fieldOfView = 62f;
            camera.depth = 10f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = MaterialLibrary.Void;
            var data = cameraGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraGo.AddComponent<AudioListener>();
            cameraGo.SetActive(false);

            GameObject glow = Make.Group("PlatformGlow", lift.transform, new Vector3(0f, 0.3f, 0f));
            Fx.PointLight(glow.transform, "Light", Vector3.zero, new Color(1f, 0.82f, 0.6f), 0f, 6f);
            Fx.Create(glow.transform, "RisingMotes", Vector3.zero, new FxSpec
            {
                Material = mats.ParticleSoft, Rate = 30f, LifetimeMin = 1.5f, LifetimeMax = 2.5f, SpeedMin = 0.1f, SpeedMax = 0.3f,
                SizeMin = 0.05f, SizeMax = 0.12f, Shape = ParticleSystemShapeType.Circle, Radius = PropMeshes.PlatformRadius, RadiusThickness = 0.2f,
                ShapeRotation = new Vector3(-90f, 0f, 0f), Velocity = new Vector3(0f, 0.8f, 0f), World = false,
                ColorA = new Color(1f, 0.9f, 0.63f), ColorB = new Color(0.95f, 0.63f, 0.43f)
            });
            glow.SetActive(false);
            return (platform, stand.transform, focus.transform);
        }

        private void BuildEnergyStreams(Transform parent, IList<Monument> monuments, Transform focus)
        {
            GameObject streams = Make.Group("EnergyStreams", parent);
            foreach (Monument monument in monuments)
            {
                Vector3 position = monument.transform.localPosition + Vector3.up * 3.35f;
                ParticleSystem ps = Fx.Create(streams.transform, "Stream_" + monument.name.Replace("Monument_", ""), position, new FxSpec
                {
                    Material = mats.ParticleSoft, Rate = 45f, LifetimeMin = 2f, LifetimeMax = 2.6f, SpeedMin = 0.2f, SpeedMax = 0.6f,
                    SizeMin = 0.05f, SizeMax = 0.12f, Radius = 0.25f, MaxParticles = 300, FadeIn = 0.05f, FadeOut = 0.1f, ShrinkOut = false,
                    ColorA = monument.Gemstone.BaseColor, ColorB = new Color(1f, 0.9f, 0.63f)
                });
                var attractor = ps.gameObject.AddComponent<ParticleAttractor>();
                attractor.Target = focus;
                Wire.Vector3(attractor, "targetOffset", Vector3.zero);
                Wire.Float(attractor, "strength", 3.5f);
                Wire.Float(attractor, "absorbRadius", 0.25f);
            }

            ParticleSystem burst = Fx.Create(parent, "ConvergenceBurst", new Vector3(0f, 1.2f, 0f), new FxSpec
            {
                Material = mats.ParticleSpark, Loop = false, Duration = 2f, Rate = 0f, Burst = 160, LifetimeMin = 1f, LifetimeMax = 2.2f,
                SpeedMin = 1.5f, SpeedMax = 4f, SizeMin = 0.05f, SizeMax = 0.14f, Radius = 0.4f, Drag = 1.2f, MaxParticles = 300,
                ColorA = new Color(1f, 0.9f, 0.63f), ColorB = new Color(0.95f, 0.63f, 0.43f)
            });
            burst.gameObject.SetActive(false);
            streams.SetActive(false);
        }

        /// <summary>Cap above Floor 01: ring roof with an open oculus over the shaft.</summary>
        public GameObject Crown()
        {
            string path = BuildPaths.PrefabsArchitecture + "/TowerCrown.prefab";
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            ThemeMaterials t = mats.Theme(0);
            var root = new GameObject("TowerCrown");
            GameObject crown = Make.Mesh("Crown", root.transform, arch.Crown, t.Trim, default, default, true, true);
            crown.AddComponent<MeshCollider>().sharedMesh = arch.Crown;
            return ctx.SavePrefab(root, path);
        }
    }
}
