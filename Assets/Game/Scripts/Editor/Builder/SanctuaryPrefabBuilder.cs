using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Presentation;
using UnityEditor;
using UnityEngine;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Builds the dormant sanctuary prefab (one shared base plus one variant per gemstone).
    /// The scene shows the dormant pose; the Animator's "Sanctuary_Restore" clip levitates the
    /// fallen pieces back into place and lights the inlays.
    /// </summary>
    public sealed class SanctuaryPrefabBuilder
    {
        private readonly BuildContext ctx;
        private readonly MaterialLibrary mats;
        private readonly PropMeshes props;
        private readonly AnimationAssetBuilder anim;

        public SanctuaryPrefabBuilder(BuildContext ctx, MaterialLibrary mats, PropMeshes props, AnimationAssetBuilder anim)
        {
            this.ctx = ctx;
            this.mats = mats;
            this.props = props;
            this.anim = anim;
        }

        public GameObject Base()
        {
            string path = BuildPaths.PrefabsInteractables + "/Sanctuary.prefab";
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            GemstoneDefinition amber = ProjectSetup.LoadGem("Amber");
            var root = new GameObject("Sanctuary") { layer = ProjectSetup.InteractableLayer };
            Make.Box(root, new Vector3(0f, 0.75f, 0f), new Vector3(0.8f, 1.5f, 0.8f));
            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1f, -0.5f);
            trigger.radius = 1.4f;
            var animator = root.AddComponent<Animator>();
            animator.runtimeAnimatorController = anim.Sanctuary();
            AudioSource audio = Fx.Audio(root, null, 1f, 18f);
            var sanctuary = root.AddComponent<Sanctuary>();

            Material stone = mats.SanctuaryStoneDormant, inlay = mats.SanctuaryInlay;
            Make.Mesh("Dais", root.transform, props.SanctuaryDais, stone);
            Make.Mesh("Inlay", root.transform, props.SanctuaryInlay, inlay, default, default, false);
            Make.Mesh("Altar", root.transform, props.SanctuaryAltar, stone, new Vector3(0f, 0.2f, 0f));
            GameObject socket = Make.Group("Socket", root.transform, new Vector3(0f, 1.3f, 0f));
            GameObject socketGem = Make.Mesh("SocketGem", socket.transform, props.Gem, amber.GemMaterial, default, default, false);
            socketGem.transform.localScale = Vector3.one * 1.5f;
            socketGem.AddComponent<Floater>();
            socketGem.SetActive(false);

            for (int side = 0; side < 2; side++)
            {
                Make.Mesh(side == 0 ? "Pillar_L" : "Pillar_R", root.transform, props.SanctuaryPillar, stone, SanctuaryPoses.PillarPositions[side]);
                Pose3 cap = SanctuaryPoses.CapDormant[side];
                Make.Mesh(AnimationAssetBuilder.CapPath(side), root.transform, props.SanctuaryPillarCap, stone, cap.Position, cap.Euler);
            }

            GameObject halo = Make.Group(AnimationAssetBuilder.HaloRoot, root.transform);
            for (int i = 0; i < 3; i++)
            {
                Mesh piece = props.HaloPiece(i, out _);
                Pose3 pose = SanctuaryPoses.HaloDormant[i];
                Make.Mesh("HaloPiece_" + i, halo.transform, piece, inlay, pose.Position, pose.Euler);
            }

            // Everything that only exists once restored (also keeps unrestored sanctuaries from leaking light).
            GameObject glow = Make.Group(AnimationAssetBuilder.RestoredGlowPath, root.transform);
            Fx.PointLight(glow.transform, "WarmLight", new Vector3(0f, 1.7f, -0.3f), new Color(1f, 0.78f, 0.5f), SanctuaryPoses.LightRestored, 7.5f);
            Fx.Create(glow.transform, "Motes", new Vector3(0f, 1.0f, 0f), new FxSpec
            {
                Material = mats.ParticleSoft, Rate = 10f, LifetimeMin = 2.5f, LifetimeMax = 4f, SpeedMin = 0.02f, SpeedMax = 0.1f,
                SizeMin = 0.04f, SizeMax = 0.09f, Radius = 1f, Noise = 0.15f, Velocity = new Vector3(0f, 0.12f, 0f),
                ColorA = new Color(1f, 0.9f, 0.63f, 0.8f), ColorB = new Color(0.95f, 0.63f, 0.43f, 0.6f)
            });
            for (int side = 0; side < 2; side++)
            {
                GameObject crystal = Make.Mesh(side == 0 ? "CapCrystal_L" : "CapCrystal_R", glow.transform, props.ShardCrystal, mats.SanctuaryHalo,
                    SanctuaryPoses.CapCrystal(side), default, false);
                crystal.transform.localScale = Vector3.one * 0.6f;
                crystal.AddComponent<Floater>();
            }

            GameObject shaft = Make.Mesh("LightShaft", glow.transform, props.UprightQuad, mats.LightBeam, new Vector3(0f, 0.2f, 0.1f), default, false);
            shaft.transform.localScale = new Vector3(1.4f, 3.2f, 1f);
            SanctuarySpiral.Configure(root.transform,mats.ParticleSoft,amber.BaseColor);
            glow.SetActive(false);

            ParticleSystem recovery = Fx.Create(root.transform, "RecoveryEffect", new Vector3(0f, 0.25f, -0.7f), new FxSpec
            {
                Material = mats.ParticleSoft, Loop = false, Duration = 3f, Rate = 30f, Burst = 40, LifetimeMin = 2f, LifetimeMax = 3.5f,
                SpeedMin = 0.1f, SpeedMax = 0.3f, SizeMin = 0.05f, SizeMax = 0.12f, Shape = ParticleSystemShapeType.Circle, Radius = 1.2f,
                Velocity = new Vector3(0f, 0.6f, 0f), Orbital = 0.6f, PlayOnAwake = false,
                ColorA = new Color(1f, 0.9f, 0.63f), ColorB = new Color(0.95f, 0.63f, 0.43f)
            });
            GameObject approach = Make.Group("ApproachPoint", root.transform, new Vector3(0f, 0f, -1.4f));

            Wire.Ref(sanctuary, "gemstone", amber);
            Wire.Ref(sanctuary, "socket", socket.transform);
            Wire.Ref(sanctuary, "approachPoint", approach.transform);
            Wire.Ref(sanctuary, "socketGem", socketGem);
            Wire.Ref(sanctuary, "recoveryEffect", recovery);
            Wire.Ref(sanctuary, "effectAudio", audio);
            Wire.Ref(sanctuary, "insertSound", Clips.Sfx("sfx_sanctuary_restore"));
            Wire.Ref(sanctuary, "recoverySound", Clips.Sfx("sfx_recovery_chime"));
            Wire.String(sanctuary, "primaryPrompt", "Sanctuary");
            Wire.String(sanctuary, "displayName", "Sanctuary");
            Wire.Float(sanctuary, "primaryHoldDuration", 0.8f);
            return ctx.SavePrefab(root, path);
        }

        public GameObject Variant(GameObject basePrefab, GemstoneDefinition gem)
        {
            string path = $"{BuildPaths.PrefabsInteractables}/Sanctuaries/Sanctuary_{gem.DisplayName}.prefab";
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            instance.name = "Sanctuary_" + gem.DisplayName;
            Wire.Ref(instance.GetComponent<Sanctuary>(), "gemstone", gem);
            var socketGem = instance.transform.Find("Socket/SocketGem").GetComponent<MeshRenderer>();
            socketGem.sharedMaterial = gem.GemMaterial;
            var spiral=SanctuarySpiral.Configure(instance.transform,mats.ParticleSoft,gem.BaseColor);
            Make.Record(spiral);Make.Record(spiral.GetComponent<ParticleSystemRenderer>());
            Make.Record(socketGem);
            return ctx.SavePrefab(instance, path);
        }
    }
}
