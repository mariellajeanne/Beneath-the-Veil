using System.Collections.Generic;
using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Presentation;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Builds the ordinary floor: nested building blocks (elevator, Wisdom Area sector, sector gates), the
    /// base floor prefab, one variant per depth theme (materials + decor) and one variant per gem floor
    /// (gem in the chest, sanctuary behind the veil, guidance and gate events wired).
    /// </summary>
    public sealed class FloorPrefabBuilder
    {
        // Layout of the interactables (floor-local, metres). Facing the shaft from the elevator: chest on its
        // pedestal on the left, tablet in the middle, elixir on the right, in a tight arc by the inner railing,
        // all facing one standing spot so each is a small turn of the head away. Both walkways stay clear.
        public static readonly Vector3 StandPoint = new Vector3(0f, 0f, -5.4f);
        public static readonly Vector3 TabletPosition = MeshBuilder.Polar(3.45f, 180f, 0f);
        public static readonly Vector3 ChestPosition = MeshBuilder.Polar(3.66f, 201f, 0f);
        public static readonly Vector3 ElixirPosition = MeshBuilder.Polar(3.66f, 159f, 0f);
        public static readonly Vector3 ArrivalPosition = new Vector3(0f, 0.05f, -7.0f);
        // Set back so the restored halo stands at the alcove's entrance arch (item 41; was z 4.75).
        public static readonly Vector3 SanctuaryPosition = new Vector3(0f, 0f, 5.7f);

        /// <summary>Yaw that turns a prop's front (-Z) towards the standing spot.</summary>
        public static Vector3 FacingStand(Vector3 position)
        {
            Vector3 away = position - StandPoint;
            return new Vector3(0f, Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg, 0f);
        }

        private readonly BuildContext ctx;
        private readonly MaterialLibrary mats;
        private readonly ArchitectureMeshes arch;
        private readonly PropMeshes props;
        private readonly AnimationAssetBuilder anim;
        private readonly ThemeMaterials baseTheme;

        public FloorPrefabBuilder(BuildContext ctx, MaterialLibrary mats, ArchitectureMeshes arch, PropMeshes props, AnimationAssetBuilder anim)
        {
            this.ctx = ctx;
            this.mats = mats;
            this.arch = arch;
            this.props = props;
            this.anim = anim;
            baseTheme = mats.Theme(0);
        }

        private GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

        private static GameObject Instance(GameObject prefab, Transform parent, Vector3 position, Vector3 euler = default)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.localPosition = position;
            go.transform.localEulerAngles = euler;
            Make.Record(go.transform);
            return go;
        }

        // ----- Elevator -----

        public GameObject ElevatorUnit()
        {
            string path = BuildPaths.PrefabsArchitecture + "/ElevatorUnit.prefab";
            if (!ctx.ShouldBuild(path)) return Load(path);

            var root = new GameObject("ElevatorUnit");
            GameObject cab = Make.Mesh("Cab", root.transform, arch.ElevatorCab, new[] { mats.ElevatorCab, mats.ElevatorGlow });
            Make.Box(cab, new Vector3(0f, 1.65f, -8.03f), new Vector3(2.6f, 3.3f, 0.16f));
            Make.Box(cab, new Vector3(-1.2f, 1.65f, -7f), new Vector3(0.16f, 3.3f, 2.1f));
            Make.Box(cab, new Vector3(1.2f, 1.65f, -7f), new Vector3(0.16f, 3.3f, 2.1f));
            Make.Box(cab, new Vector3(0f, -0.2f, -7.17f), new Vector3(2.4f, 0.4f, 1.6f));
            // Bright enough to read the panel and see the way out, still in the violet palette.
            Fx.PointLight(cab.transform, "CabLight", new Vector3(0f, 2.85f, -7.0f), new Color(0.86f, 0.76f, 1f), 3.4f, 4.6f);
            Fx.PointLight(cab.transform, "DoorwayLight", new Vector3(0f, 2.3f, -6.3f), new Color(0.95f, 0.8f, 0.9f), 1.2f, 3f);
            // no glowing rectangle on the ceiling (the cab lights are unchanged).
            BuildElevatorPanel(root.transform);

            GameObject doors = Make.Group("Doors", root.transform, new Vector3(0f, 0f, -6.16f));
            Make.Box(doors, new Vector3(0f, 1f, -0.3f), new Vector3(2.4f, 2f, 3.2f), true);
            var animator = doors.AddComponent<Animator>();
            animator.runtimeAnimatorController = anim.ElevatorDoors();
            AudioSource audio = Fx.Audio(doors);
            var elevatorDoors = doors.AddComponent<ElevatorDoors>();
            float leafX = AnimationAssetBuilder.LeafClosedX;
            foreach ((string name, float x) in new[] { (AnimationAssetBuilder.LeftLeafPath, -leafX), (AnimationAssetBuilder.RightLeafPath, leafX) })
            {
                GameObject leaf = Make.Mesh(name, doors.transform, arch.DoorLeaf, new[] { mats.DarkMetal, mats.ElevatorGlow }, new Vector3(x, 0f, 0f));
                Make.Box(leaf, new Vector3(0f, FloorDimensions.ElevatorSpring * 0.5f, 0f), new Vector3(leafX * 2f, FloorDimensions.ElevatorSpring, 0.1f));
            }

            Wire.Ref(elevatorDoors, "effectAudio", audio);
            Wire.Ref(elevatorDoors, "moveSound", Clips.Sfx("sfx_elevator_door"));

            GameObject tympanum = Make.Mesh("Tympanum", root.transform, arch.Tympanum, mats.Metal,
                new Vector3(0f, FloorDimensions.ElevatorSpring, -6.12f), new Vector3(0f, 180f, 0f));
            Make.Text("FloorNumber", tympanum.transform, "00", 4.2f, new Color(0.85f, 0.78f, 1f), new Vector3(0f, 0.42f, -0.06f),
                Vector3.zero, new Vector2(1.6f, 0.6f));
            BeneathTheVeil.EditorTools.FinalVisualRefinements.UpgradeCab(root);
            return ctx.SavePrefab(root, path);
        }

        /// <summary>Three-button destination panel on the cab's right-hand wall (as seen when leaving the cab).</summary>
        private void BuildElevatorPanel(Transform parent)
        {
            // centred along the side wall, flush with it, at the same height.
            GameObject panelGo = Make.Group("ControlPanel", parent, new Vector3(ElevatorInterior.PanelX, 1.32f, ElevatorInterior.PanelZ), new Vector3(0f, 90f, 0f));
            Make.Mesh("Plate", panelGo.transform, props.ElevatorPanelPlate, new[] { mats.DarkMetal, mats.ElevatorGlow }, default, default, false);
            Fx.PointLight(panelGo.transform, "PanelLight", new Vector3(0f, 0.25f, -0.35f), new Color(1f, 0.88f, 0.72f), 0.7f, 1.4f);
            var panel = panelGo.AddComponent<ElevatorPanel>();
            var buttons = new List<ElevatorButton>();
            for (int i = 0; i < 3; i++)
            {
                float y = 0.19f - 0.19f * i;
                GameObject row = Make.Group($"Button_{i + 1}", panelGo.transform, new Vector3(0f, y, 0f));
                Make.Mesh("Button", row.transform, props.ElevatorButton, new[] { mats.Metal, mats.ElevatorGlow }, new Vector3(0.085f, 0f, -0.03f), default, false);
                TMP_Text number = Make.Text("Number", row.transform, "00", 1.0f, new Color(1f, 0.92f, 0.78f), new Vector3(-0.055f, 0f, -0.035f),
                    Vector3.zero, new Vector2(0.18f, 0.12f));
                Make.Box(row, new Vector3(0.01f, 0f, -0.03f), new Vector3(0.32f, 0.17f, 0.08f));
                Make.SetLayerRecursive(row, ProjectSetup.InteractableLayer);
                var button = row.AddComponent<ElevatorButton>();
                Wire.Ref(button, "panel", panel);
                Wire.Ref(button, "numberLabel", number);
                Wire.String(button, "displayName", "Elevator");
                Wire.Float(button, "primaryHoldDuration", 0.5f);
                buttons.Add(button);
            }

            Wire.Refs(panel, "buttons", buttons);
            BeneathTheVeil.EditorTools.ProductionInstaller.UpgradePanel(panel);
            ElevatorInterior.StyleHeaderCap(panel);
        }

        // ----- Wisdom Area -----

        public GameObject WisdomAreaPrefab(GameObject absorption)
        {
            string path = BuildPaths.PrefabsArchitecture + "/WisdomArea.prefab";
            if (!ctx.ShouldBuild(path)) return Load(path);

            var root = new GameObject("WisdomArea");
            var area = root.AddComponent<WisdomArea>();
            float half = FloorDimensions.SectorHalfAngle, rv = FloorDimensions.VeilRadius;

            // Curved veil along the sector's shaft edge, floor to ceiling (floor-local mesh, so no offset).
            GameObject veil = Make.Mesh("Veil", root.transform, arch.Veil, mats.Veil, default, default, false);
            veil.layer = ProjectSetup.WisdomTargetLayer;
            veil.GetComponent<MeshRenderer>().receiveShadows = false;
            veil.GetComponent<MeshRenderer>().lightProbeUsage = LightProbeUsage.Off;
            var veilCollider = veil.AddComponent<MeshCollider>();
            veilCollider.sharedMesh = arch.Veil;

            // Pillars closing both ends of the veil (the gates run from them to the outer wall).
            GameObject pillars = Make.Group("SectorPillars", root.transform);
            foreach (float a in new[] { half, -half })
            {
                GameObject pillar = Make.Mesh(a > 0f ? "Pillar_Right" : "Pillar_Left", pillars.transform, arch.SectorPillar, baseTheme.Trim,
                    MeshBuilder.Polar(rv, a, 0f), new Vector3(0f, a, 0f), true, true);
                var capsule = pillar.AddComponent<CapsuleCollider>();
                capsule.radius = FloorDimensions.SectorPillarRadius + 0.05f;
                capsule.height = FloorDimensions.StoreyHeight;
                capsule.center = new Vector3(0f, FloorDimensions.StoreyHeight * 0.5f, 0f);
            }

            GameObject targets = Make.Group("TargetPoints", root.transform);
            var points = new List<Transform>();
            foreach ((float a, float y) in new[] { (0f, 1.8f), (0f, 2.8f), (-22f, 1.5f), (22f, 1.5f), (0f, 0.8f), (-40f, 2.1f), (40f, 2.1f) })
            {
                points.Add(Make.Group("Target_" + points.Count, targets.transform, MeshBuilder.Polar(rv - 0.12f, a, y)).transform);
            }

            GameObject marker = Make.Group("HighlightMarker", root.transform);
            Fx.Create(marker.transform, "TargetMotes", Vector3.zero, new FxSpec
            {
                Material = mats.ParticleSpark, Rate = 60f, LifetimeMin = 0.6f, LifetimeMax = 1.1f, SpeedMin = 0.1f, SpeedMax = 0.3f,
                SizeMin = 0.04f, SizeMax = 0.08f, Shape = ParticleSystemShapeType.Mesh, Mesh = arch.Veil, World = false,
                ColorA = new Color(1f, 0.8f, 0.55f), ColorB = new Color(1f, 0.6f, 0.7f)
            });
            marker.SetActive(false);

            ParticleSystem sparkles = Fx.Create(root.transform, "VeilSparkles", Vector3.zero, new FxSpec
            {
                Material = mats.ParticleSoft, Rate = 16f, LifetimeMin = 2f, LifetimeMax = 3.5f, SpeedMin = 0.02f, SpeedMax = 0.08f,
                SizeMin = 0.03f, SizeMax = 0.08f, Shape = ParticleSystemShapeType.Mesh, Mesh = arch.Veil, Noise = 0.2f, World = false,
                ColorA = new Color(0.82f, 0.5f, 0.67f, 0.7f), ColorB = new Color(0.55f, 0.65f, 1f, 0.6f)
            });
            ParticleSystem burst = Fx.Create(root.transform, "DissolveBurst", Vector3.zero, new FxSpec
            {
                Material = mats.ParticleSpark, Loop = false, Duration = 2.5f, Rate = 90f, Burst = 220, LifetimeMin = 1f, LifetimeMax = 2.4f,
                SpeedMin = 0.3f, SpeedMax = 1.2f, SizeMin = 0.03f, SizeMax = 0.1f, Shape = ParticleSystemShapeType.Mesh, Mesh = arch.Veil,
                Drag = 0.8f, Noise = 0.4f, PlayOnAwake = false, MaxParticles = 600, World = false,
                ColorA = new Color(1f, 0.75f, 0.9f), ColorB = new Color(0.7f, 0.8f, 1f)
            });

            // Sector railing: hidden while veiled, grows into place on reveal. (The invisible shaft-edge
            // barrier belongs to the floor and is always active.)
            GameObject railing = Make.Group("SectorRailing", root.transform);
            var segments = new List<Transform>();
            for (int i = 0; i < ArchitectureMeshes.SectorRailSegments; i++)
            {
                GameObject segment = Make.Mesh($"Segment_{i}", railing.transform, arch.SectorRailSegment(i), mats.Metal);
                segment.SetActive(false);
                segments.Add(segment.transform);
            }

            ParticleSystem railSparks = Fx.Create(railing.transform, "RailSparks", Vector3.zero, new FxSpec
            {
                Material = mats.ParticleSpark, Loop = false, Duration = 2f, Rate = 70f, LifetimeMin = 0.5f, LifetimeMax = 1.1f,
                SpeedMin = 0.1f, SpeedMax = 0.4f, SizeMin = 0.02f, SizeMax = 0.05f, Shape = ParticleSystemShapeType.Mesh,
                Mesh = arch.SectorRailSegment(2), PlayOnAwake = false, World = false, Gravity = 0.2f,
                ColorA = new Color(1f, 0.9f, 0.63f), ColorB = new Color(0.95f, 0.63f, 0.43f)
            });
            railSparks.transform.localScale = Vector3.one;

            GameObject hum = Make.Group("VeilHum", root.transform, MeshBuilder.Polar(rv, 0f, 1.6f));
            AudioSource humSource = Fx.Audio(hum, Clips.Ambience("amb_veil_hum"), 0.45f, 9f);
            AudioSource effects = Fx.Audio(veil, null, 1f, 30f);

            // Everything inside the sector lives here and stays inactive until the reveal (no light or particle leaks).
            GameObject contents = Make.Group("Contents", root.transform);
            Fx.PointLight(contents.transform, "AlcoveLight", new Vector3(0f, 2.6f, 7.1f), new Color(0.85f, 0.62f, 0.9f), 1.6f, 5f);
            Fx.PointLight(contents.transform, "SectorLight", new Vector3(0f, 2.9f, 4.4f), new Color(0.78f, 0.62f, 0.95f), 1.4f, 5.5f);
            GameObject stele = Make.Mesh("WisdomStele", contents.transform, props.WisdomStele, new[] { mats.PedestalStone, mats.KnowledgeAccent },
                new Vector3(0f, 0f, 7.6f));
            Make.Text("WisdomText", stele.transform, "<b>Wisdom</b>\nPlaceholder wisdom text.", 0.5f, new Color(1f, 0.9f, 0.7f),
                new Vector3(0f, 0.85f, -0.1f), new Vector3(0f, 180f, 0f), new Vector2(0.55f, 0.6f));
            stele.SetActive(false);
            Make.Mesh("Rubble", contents.transform, props.RubblePile, mats.Rubble, new Vector3(0.9f, 0f, 7.8f));
            contents.SetActive(false);

            Wire.Ref(area, "veilRenderer", veil.GetComponent<MeshRenderer>());
            Wire.Ref(area, "veilCollider", veilCollider);
            Wire.Refs(area, "targetPoints", points);
            Wire.Ref(area, "highlightMarker", marker);
            Wire.Ref(area, "revealedContent", contents);
            Wire.Ref(area, "veilSparkles", sparkles);
            Wire.Ref(area, "dissolveBurst", burst);
            Wire.Ref(area, "veilHum", humSource);
            Wire.Ref(area, "effectAudio", effects);
            Wire.Ref(area, "dissolveSound", Clips.Sfx("sfx_veil_dissolve"));
            Wire.Ref(area, "wisdomAbsorptionPrefab", absorption.GetComponent<ParticleAttractor>());
            Wire.Ref(area, "absorbSound", Clips.Sfx("sfx_wisdom_absorb"));
            Wire.Refs(area, "sectorRailSegments", segments);
            Wire.Ref(area, "railSparks", railSparks);
            return ctx.SavePrefab(root, path);
        }

        // ----- Sector gates -----

        /// <summary>
        /// The two gates closing the Wisdom sector's side entrances: a magical barrier from pillar to outer
        /// wall with two iron leaves in front of it. Animator: Closed → Opening → Open (see GatePoses).
        /// </summary>
        public GameObject SectorGatesPrefab()
        {
            string path = BuildPaths.PrefabsArchitecture + "/SectorGates.prefab";
            if (!ctx.ShouldBuild(path)) return Load(path);

            var root = new GameObject("SectorGates");
            var animator = root.AddComponent<Animator>();
            animator.runtimeAnimatorController = anim.SectorGates();
            AudioSource audio = Fx.Audio(root, null, 1f, 25f);
            var gates = root.AddComponent<SectorGates>();
            float mid = (FloorDimensions.GateInner + FloorDimensions.GateOuter) * 0.5f, hw = GatePoses.HalfWidth;
            var barriers = new List<Collider>();
            var bursts = new List<ParticleSystem>();
            foreach (string name in GatePoses.Gates)
            {
                bool right = name == GatePoses.Gates[0];
                float a = right ? FloorDimensions.SectorHalfAngle : -FloorDimensions.SectorHalfAngle;
                // Local X runs along the gate (radially), local +Z points into the sector.
                GameObject gate = Make.Group(name, root.transform, MeshBuilder.Polar(mid, a, 0f), new Vector3(0f, right ? a - 90f : a + 90f, 0f));
                GameObject membrane = Make.Mesh("Membrane", gate.transform, arch.GateMembrane, mats.GateBarrier, default, default, false);
                membrane.GetComponent<MeshRenderer>().receiveShadows = false;
                for (int leaf = 0; leaf < 2; leaf++)
                {
                    Pose3 pose = GatePoses.Leaf(leaf, false);
                    Make.Mesh("Leaf_" + leaf, gate.transform, arch.GateLeaf, new[] { mats.DarkMetal, mats.ElevatorGlow }, pose.Position, pose.Euler);
                }

                GameObject barrier = Make.Barrier("Barrier", gate.transform, new Vector3(0f, FloorDimensions.StoreyHeight * 0.5f, 0f), Vector3.zero,
                    new Vector3(2f * hw + 0.4f, FloorDimensions.StoreyHeight, 0.3f));
                barriers.Add(barrier.GetComponent<Collider>());
                bursts.Add(Fx.Create(gate.transform, "OpenBurst", new Vector3(0f, 1.6f, 0f), new FxSpec
                {
                    Material = mats.ParticleSpark, Loop = false, Duration = 1.8f, Rate = 50f, Burst = 90, LifetimeMin = 0.8f, LifetimeMax = 1.8f,
                    SpeedMin = 0.2f, SpeedMax = 0.8f, SizeMin = 0.03f, SizeMax = 0.08f, Shape = ParticleSystemShapeType.Box,
                    BoxSize = new Vector3(2f * hw, 3.2f, 0.1f), PlayOnAwake = false, Noise = 0.3f, Drag = 0.6f,
                    ColorA = new Color(1f, 0.85f, 0.6f), ColorB = new Color(0.82f, 0.5f, 0.67f)
                }));
            }

            Wire.Refs(gates, "barriers", barriers);
            Wire.Refs(gates, "openBursts", bursts);
            Wire.Ref(gates, "effectAudio", audio);
            Wire.Ref(gates, "openSound", Clips.Sfx("sfx_walkway_rebuild"));
            return ctx.SavePrefab(root, path);
        }

        // ----- Base floor -----

        public GameObject FloorBase(GameObject elevator, GameObject wisdomArea, GameObject gates, GameObject tablet, GameObject chest,
            GameObject elixir)
        {
            string path = BuildPaths.PrefabsFloors + "/Floor_Base.prefab";
            if (!ctx.ShouldBuild(path)) return Load(path);

            ThemeMaterials t = baseTheme;
            var root = new GameObject("Floor_Base");
            var floor = root.AddComponent<TowerFloor>();

            // Architecture (static geometry).
            GameObject architecture = Make.Group("Architecture", root.transform);
            GameObject slab = Make.Mesh("Slab", architecture.transform, arch.Slab, new[] { t.Floor, t.Trim, t.Accent }, default, default, true, true);
            slab.AddComponent<MeshCollider>().sharedMesh = arch.Slab;
            GameObject wall = Make.Mesh("OuterWall", architecture.transform, arch.Wall, new[] { t.Wall, t.Trim }, default, default, true, true);
            wall.AddComponent<MeshCollider>().sharedMesh = arch.Wall;
            // The whole ring again without the sanctuary entrance, swapped in once the floor is revealed to hold none.
            GameObject sealedWall = Make.Mesh("OuterWallSealed", architecture.transform, arch.SealedWall, new[] { t.Wall, t.Trim }, default, default, true, true);
            sealedWall.AddComponent<MeshCollider>().sharedMesh = arch.SealedWall;
            sealedWall.SetActive(false);
            Make.Mesh("OpeningFrames", architecture.transform, arch.OpeningFrames, t.Trim, default, default, true, true);
            Make.Mesh("WisdomOpeningFrame", architecture.transform, arch.WisdomOpeningFrame, t.Trim, default, default, true, true);
            GameObject alcove = Make.Mesh("WisdomAlcove", architecture.transform, arch.Alcove, new[] { t.Floor, t.Wall }, default, default, true, true);
            alcove.AddComponent<MeshCollider>().sharedMesh = arch.Alcove;
            // Solid curved wall that replaces the alcove once the floor is revealed to hold no sanctuary.
            GameObject infill = Make.Mesh("WisdomInfill", architecture.transform, arch.WisdomInfill, new[] { t.Wall, t.Trim }, default, default, true, true);
            infill.AddComponent<MeshCollider>().sharedMesh = arch.WisdomInfill;
            infill.SetActive(false);
            Make.Mesh("Railing", architecture.transform, arch.Railing, mats.Metal, default, default, true, true);

            GameObject pilasters = Make.Group("Pilasters", architecture.transform);
            GameObject ribs = Make.Group("CeilingRibs", architecture.transform);
            foreach (float a in FloorDimensions.PilasterAngles)
            {
                Make.Mesh($"Pilaster_{a:000}", pilasters.transform, arch.Pilaster, t.Trim, MeshBuilder.Polar(FloorDimensions.WallInner, a, 0f), new Vector3(0f, a, 0f), true, true);
                Make.Mesh($"Rib_{a:000}", ribs.transform, arch.Rib, t.Trim, MeshBuilder.Polar(FloorDimensions.WallInner, a, 0f), new Vector3(0f, a, 0f), true, true);
            }

            GameObject windows = Make.Group("BlindWindows", architecture.transform);
            foreach (float a in FloorDimensions.WindowAngles)
            {
                Make.Mesh($"Window_{a:000}", windows.transform, arch.BlindWindow, new[] { t.Trim, t.Window }, MeshBuilder.Polar(FloorDimensions.WallInner - 0.06f, a, 0f), new Vector3(0f, a, 0f), false, true);
            }

            // Collision helper: an invisible wall along the whole shaft edge (only stops the player). It also runs
            // in front of the Wisdom sector, so the edge stays safe whatever state the veil and railing are in.
            GameObject colliders = Make.Group("PlayerBarriers", architecture.transform);
            AddRailingColliders(colliders.transform, 0f, 360f);

            // Floor numbers: on the shaft fascia (seen from other floors) and above the Wisdom arch.
            GameObject labels = Make.Group("FloorNumbers", architecture.transform);
            var numberLabels = new List<TMP_Text>();
            foreach (float a in new[] { 0f, 180f })
            {
                Vector3 pos = MeshBuilder.Polar(FloorDimensions.ShaftRadius - 0.025f, a, 3.65f);
                numberLabels.Add(Make.Text($"ShaftNumber_{a:000}", labels.transform, "00", 6f, new Color(0.92f, 0.85f, 1f), pos, new Vector3(0f, a, 0f), new Vector2(1.4f, 0.7f)));
            }

            GameObject plaque = Make.Mesh("WisdomPlaque", labels.transform, props.FlatQuad, t.Trim, new Vector3(0f, 3.25f, 5.78f), new Vector3(-90f, 0f, 0f), false);
            plaque.transform.localScale = new Vector3(1.4f, 1f, 0.36f);
            numberLabels.Add(Make.Text("PlaqueNumber", labels.transform, "00", 4f, new Color(1f, 0.92f, 0.78f), new Vector3(0f, 3.25f, 5.76f),
                Vector3.zero, new Vector2(1.4f, 0.36f)));
            labels.transform.Find("PlaqueNumber").gameObject.SetActive(false);
            plaque.SetActive(false);

            // Elevator, interactables, Wisdom Area sector and its gates.
            GameObject elevatorInstance = Instance(elevator, root.transform, Vector3.zero);
            numberLabels.Add(elevatorInstance.transform.Find("Tympanum/FloorNumber").GetComponent<TMP_Text>());
            GameObject arrival = Make.Group("ArrivalPoint", root.transform, ArrivalPosition);

            GameObject interactables = Make.Group("Interactables", root.transform);
            Make.Group("StandPoint", interactables.transform, StandPoint);
            GameObject tabletInstance = Instance(tablet, interactables.transform, TabletPosition, FacingStand(TabletPosition));
            GameObject chestPedestal = Make.Mesh("ChestPedestal", interactables.transform, props.ChestPedestal, mats.PedestalStone, ChestPosition, FacingStand(ChestPosition));
            Make.Box(chestPedestal, new Vector3(0f, PropMeshes.ChestPedestalHeight * 0.5f, 0f), new Vector3(1.12f, PropMeshes.ChestPedestalHeight, 0.78f));
            GameObject chestInstance = Instance(chest, interactables.transform, ChestPosition + Vector3.up * PropMeshes.ChestPedestalHeight, FacingStand(ChestPosition));
            GameObject elixirInstance = Instance(elixir, interactables.transform, ElixirPosition, FacingStand(ElixirPosition));

            GameObject wisdomInstance = Instance(wisdomArea, root.transform, Vector3.zero);
            GameObject gatesInstance = Instance(gates, root.transform, Vector3.zero);
            var guidance = BuildGuidance(root.transform);

            // Lighting and atmosphere.
            GameObject lighting = Make.Group("Lighting", root.transform);
            foreach (float a in new[] { 91.25f, 268.75f })
            {
                AddBrazier(lighting.transform, a);
            }

            Fx.Create(lighting.transform, "DriftingMotes", new Vector3(0f, 1.8f, 0f), new FxSpec
            {
                Material = mats.ParticleSoft, Rate = 4f, LifetimeMin = 5f, LifetimeMax = 8f, SpeedMin = 0.01f, SpeedMax = 0.05f,
                SizeMin = 0.03f, SizeMax = 0.06f, Shape = ParticleSystemShapeType.Circle, Radius = 5.6f, RadiusThickness = 0.45f,
                ShapeRotation = new Vector3(-90f, 0f, 0f), Noise = 0.1f, ColorA = new Color(0.62f, 0.5f, 0.9f, 0.45f), ColorB = new Color(0.82f, 0.5f, 0.67f, 0.35f)
            });
            GameObject ambience = Make.Group("Ambience", root.transform, new Vector3(0f, 1.8f, 0f));
            Fx.Audio(ambience, Clips.Ambience("amb_floor_whispers"), 0.22f, 9f);
            Make.Group("Decor", root.transform);

            // References.
            var area = wisdomInstance.GetComponent<WisdomArea>();
            Wire.Ref(area, "floor", floor);
            Wire.Ref(floor, "arrivalPoint", arrival.transform);
            Wire.Ref(floor, "elevatorDoors", elevatorInstance.GetComponentInChildren<ElevatorDoors>());
            Wire.Ref(floor, "knowledgeView", tabletInstance.GetComponent<FloorKnowledgeView>());
            Wire.Ref(floor, "inscriptionTablet", tabletInstance.GetComponent<InscriptionTablet>());
            Wire.Ref(floor, "chest", chestInstance.GetComponent<TreasureChest>());
            Wire.Ref(floor, "elixirStand", elixirInstance.GetComponent<ElixirStand>());
            Wire.Ref(floor, "wisdomArea", area);
            Wire.Ref(floor, "sectorGates", gatesInstance.GetComponent<SectorGates>());
            Wire.Ref(floor, "gemGuidance", guidance);
            Wire.Refs(floor, "floorNumberLabels", numberLabels);

            // An opened chest always reveals its own floor's Wisdom Area locally (gem or not).
            var chestComponent = chestInstance.GetComponent<TreasureChest>();
            UnityEventTools.AddPersistentListener(GetEvent(chestComponent, "onOpened"), area.RevealLocal);
            Make.Record(chestComponent);
            return ctx.SavePrefab(root, path);
        }

        private static UnityEvent GetEvent(Object target, string field)
        {
            return (UnityEvent)target.GetType().GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(target);
        }

        private static UnityEvent<Transform> GetTransformEvent(Object target, string field)
        {
            return (UnityEvent<Transform>)target.GetType().GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(target);
        }

        private static void AddRailingColliders(Transform parent, float from, float to)
        {
            int segments = Mathf.CeilToInt((to - from) / 9f);
            for (int s = 0; s < segments; s++)
            {
                float a0 = Mathf.Lerp(from, to, (float)s / segments), a1 = Mathf.Lerp(from, to, (float)(s + 1) / segments);
                float mid = (a0 + a1) * 0.5f;
                float chord = 2f * FloorDimensions.RailRadius * Mathf.Sin((a1 - a0) * 0.5f * Mathf.Deg2Rad) + 0.08f;
                Make.Barrier($"Rail_{Mathf.Repeat(mid, 360f):000}", parent, MeshBuilder.Polar(FloorDimensions.RailRadius + 0.02f, mid, 0.75f), new Vector3(0f, mid, 0f), new Vector3(chord, 1.5f, 0.2f));
            }
        }

        private GemGuidance BuildGuidance(Transform parent)
        {
            GameObject root = Make.Group("GemGuidance", parent);
            var guidance = root.AddComponent<GemGuidance>();
            GameObject waypoints = Make.Group("Waypoints", root.transform);
            var points = new List<Transform>();
            // From the interactables along the right-hand walkway, through the right gate, across the sector to the alcove.
            var positions = new List<Vector3> { MeshBuilder.Polar(4.6f, 180f, 1.1f) };
            foreach (float a in new[] { 152f, 124f, 96f, 72f, FloorDimensions.SectorHalfAngle, 38f, 20f })
            {
                positions.Add(MeshBuilder.Polar(4.6f, a, 1.2f));
            }

            positions.Add(new Vector3(.4f,1.2f,3.7f));
            positions.Add(new Vector3(0f, 1.25f, 3.8f));
            positions.Add(new Vector3(0f, 1.35f, SanctuaryPosition.z - 0.2f));
            foreach (Vector3 p in positions)
            {
                points.Add(Make.Group("Waypoint_" + points.Count, waypoints.transform, p).transform);
            }

            GameObject wisp = Make.Group("Wisp", root.transform, positions[0]);
            GameObject orb = Make.Mesh("Core", wisp.transform, props.Orb, mats.GuidanceWisp, default, default, false);
            orb.transform.localScale = Vector3.one * 0.12f;
            Fx.PointLight(wisp.transform, "WispLight", Vector3.zero, new Color(1f, 0.88f, 0.6f), 1.5f, 3f);
            Fx.Create(wisp.transform, "Trail", Vector3.zero, new FxSpec
            {
                Material = mats.ParticleSoft, Rate = 45f, LifetimeMin = 0.6f, LifetimeMax = 1.1f, SpeedMin = 0f, SpeedMax = 0.05f,
                SizeMin = 0.05f, SizeMax = 0.11f, Radius = 0.05f, ColorA = new Color(1f, 0.9f, 0.63f, 0.9f), ColorB = new Color(0.95f, 0.63f, 0.43f, 0.7f)
            });
            Wire.Refs(guidance, "waypoints", points);
            Wire.Ref(guidance, "wisp", wisp.transform);
            return guidance;
        }

        private void AddBrazier(Transform parent, float angle)
        {
            Vector3 pos = MeshBuilder.Polar(FloorDimensions.WallInner - 0.42f, angle, 1.95f);
            GameObject brazier = Make.Mesh($"Brazier_{angle:000}", parent, props.Brazier, mats.DarkMetal, pos, new Vector3(0f, angle + 180f, 0f));
            Fx.Create(brazier.transform, "Flame", new Vector3(0f, 0.22f, 0f), new FxSpec
            {
                Material = mats.Flame, Rate = 26f, LifetimeMin = 0.5f, LifetimeMax = 0.9f, SpeedMin = 0.25f, SpeedMax = 0.5f,
                SizeMin = 0.1f, SizeMax = 0.2f, Shape = ParticleSystemShapeType.Cone, ConeAngle = 8f, Radius = 0.06f,
                ShapeRotation = new Vector3(-90f, 0f, 0f), ColorA = new Color(0.62f, 0.4f, 1f, 0.9f), ColorB = new Color(0.82f, 0.5f, 0.75f, 0.8f), World = false
            });
            Light light = Fx.PointLight(brazier.transform, "FireLight", new Vector3(0f, 0.45f, 0f), new Color(0.66f, 0.5f, 1f), 2.6f, 7.5f);
            light.gameObject.AddComponent<FlickerLight>();
        }

        // ----- Themes -----

        /// <summary>Variant of the base floor for one depth band: material swap plus its decor.</summary>
        public GameObject ThemeVariant(GameObject floorBase, int themeIndex, GameObject decor, VolumeProfile themeProfile)
        {
            ThemeMaterials theme = mats.Theme(themeIndex);
            string path = $"{BuildPaths.PrefabsFloors}/Floor_{theme.Name}.prefab";
            if (!ctx.ShouldBuild(path)) return Load(path);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(floorBase);
            instance.name = "Floor_" + theme.Name;
            var map = new Dictionary<Material, Material>
            {
                { baseTheme.Wall, theme.Wall }, { baseTheme.Floor, theme.Floor }, { baseTheme.Trim, theme.Trim },
                { baseTheme.Accent, theme.Accent }, { baseTheme.Window, theme.Window },
            };
            if (themeIndex != 0)
            {
                foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] materials = renderer.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] != null && map.TryGetValue(materials[i], out Material replacement))
                        {
                            materials[i] = replacement;
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        renderer.sharedMaterials = materials;
                        Make.Record(renderer);
                    }
                }
            }

            Transform decorRoot = instance.transform.Find("Decor");
            if (decor != null)
            {
                Instance(decor, decorRoot, Vector3.zero);
            }

            if (themeProfile != null)
            {
                GameObject volumeGo = Make.Group("ThemeVolume", instance.transform, new Vector3(0f, 1.8f, 0f));
                var box = Make.Box(volumeGo, Vector3.zero, new Vector3(13.5f, 3.9f, 17f), true);
                box.center = new Vector3(0f, 0f, 0.6f);
                var volume = volumeGo.AddComponent<Volume>();
                volume.isGlobal = false;
                volume.blendDistance = 1.5f;
                volume.priority = 1f;
                volume.sharedProfile = themeProfile;
            }

            return ctx.SavePrefab(instance, path);
        }

        /// <summary>Gem floor variant: gem in the chest, sanctuary inside the sector, guidance and gate opening wired.</summary>
        public GameObject GemVariant(GameObject themeVariant, GemstoneDefinition gem, GameObject gemPrefab, GameObject sanctuaryPrefab)
        {
            string path = $"{BuildPaths.PrefabsFloors}/GemFloors/Floor_{gem.HomeFloor:00}_{gem.DisplayName}.prefab";
            if (!ctx.ShouldBuild(path)) return Load(path);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(themeVariant);
            instance.name = $"Floor_{gem.HomeFloor:00}_{gem.DisplayName}";
            var floor = instance.GetComponent<TowerFloor>();
            var chest = instance.GetComponentInChildren<TreasureChest>(true);
            var area = instance.GetComponentInChildren<WisdomArea>(true);
            var gates = instance.GetComponentInChildren<SectorGates>(true);
            var guidance = instance.GetComponentInChildren<GemGuidance>(true);

            Transform slot = chest.transform.Find("ContentsSlot");
            GameObject gemInstance = Instance(gemPrefab, slot, Vector3.zero);
            var gemstone = gemInstance.GetComponent<Gemstone>();

            Transform contents = area.transform.Find("Contents");
            foreach (string hidden in new[] { "WisdomStele", "Rubble" })
            {
                GameObject child = contents.Find(hidden).gameObject;
                child.SetActive(false);
                Make.Record(child);
            }
            GameObject sanctuaryInstance = Instance(sanctuaryPrefab, contents, SanctuaryPosition);
            var sanctuary = sanctuaryInstance.GetComponent<Sanctuary>();

            Wire.Ref(chest, "contents", gemstone);
            Wire.Ref(floor, "gemstone", gem);
            Wire.Ref(floor, "sanctuary", sanctuary);
            UnityEventTools.AddPersistentListener(GetTransformEvent(gemstone, "onCollected"), guidance.Begin);
            // Collecting the gem opens the sector's side gates (the reveal itself is a separate event: the chest opening).
            UnityEventTools.AddVoidPersistentListener(GetTransformEvent(gemstone, "onCollected"), gates.Open);
            UnityEventTools.AddVoidPersistentListener(sanctuary.OnRestored, guidance.Stop);
            Make.Record(gemstone);
            Make.Record(sanctuary);
            return ctx.SavePrefab(instance, path);
        }

        // ----- Decor per theme -----

        public GameObject Decor(int themeIndex)
        {
            ThemeMaterials theme = mats.Theme(themeIndex);
            string path = $"{BuildPaths.PrefabsDecor}/Decor_{theme.Name}.prefab";
            if (!ctx.ShouldBuild(path)) return Load(path);

            var root = new GameObject("Decor_" + theme.Name);
            // Placement (bay centres between pilasters, mesh-based wall and walkway clearance) lives in DecorPlacement,
            // which also re-places existing decor prefabs in place.
            List<DecorPlacement.Piece> layout = DecorPlacement.Layout(themeIndex);
            for (int i = 0; i < layout.Count; i++)
            {
                DecorPlacement.Piece piece = layout[i];
                Mesh mesh;
                Material material;
                switch (piece.Name)
                {
                    case "Candles": mesh = props.CandleCluster; material = mats.Wax; break;
                    case "Crystals":
                    case "CeilingCrystals": mesh = props.CrystalCluster; material = mats.DecorCrystal; break;
                    case "HangingCrystals": mesh = props.CrystalCluster; material = mats.VoidCrystal; break;
                    case "StatueFragment": mesh = props.StatueFragment; material = theme.Trim; break;
                    case "Urn": mesh = props.Urn; material = theme.Trim; break;
                    case "Puddle_East":
                    case "Puddle_West": mesh = props.PuddlePlane; material = mats.Water; break;
                    default: mesh = props.FloatingStone(themeIndex == 3 ? 20 + i - 2 : 40 + i); material = theme.Trim; break;
                }

                GameObject go = Make.Mesh(piece.Name, root.transform, mesh, material, default, default, !piece.Flat);
                DecorPlacement.Place(go.transform, piece);
                if (piece.Name == "Candles")
                {
                    Fx.Create(go.transform, "CandleGlow", new Vector3(0f, 0.3f, 0f), new FxSpec
                    {
                        Material = mats.Flame, Rate = 6f, LifetimeMin = 0.4f, LifetimeMax = 0.7f, SpeedMin = 0.05f, SpeedMax = 0.15f,
                        SizeMin = 0.05f, SizeMax = 0.09f, Radius = 0.15f, ColorA = new Color(1f, 0.8f, 0.6f, 0.7f), ColorB = new Color(0.9f, 0.7f, 1f, 0.6f)
                    });
                }
                else if (piece.Floating)
                {
                    var floater = go.AddComponent<Floater>();
                    if (themeIndex != 3) Wire.Float(floater, "spinSpeed", 6f + i);
                }
            }

            if (themeIndex == 3) // Drowned: dripping water
            {
                Fx.Create(root.transform, "Drips", new Vector3(0f, 3.5f, 0f), new FxSpec
                {
                    Material = mats.ParticleSpark, Rate = 3f, LifetimeMin = 0.8f, LifetimeMax = 1f, SpeedMin = 0f, SpeedMax = 0f, Gravity = 1f,
                    SizeMin = 0.02f, SizeMax = 0.03f, Shape = ParticleSystemShapeType.Circle, Radius = 5.5f, RadiusThickness = 0.3f,
                    ShapeRotation = new Vector3(90f, 0f, 0f), ColorA = new Color(0.6f, 0.65f, 1f, 0.6f), ColorB = new Color(0.7f, 0.7f, 1f, 0.5f), Stretch = true
                });
            }
            else if (themeIndex >= 4) // Hollow: void motes
            {
                Fx.Create(root.transform, "VoidMotes", new Vector3(0f, 1.6f, 0f), new FxSpec
                {
                    Material = mats.ParticleSoft, Rate = 8f, LifetimeMin = 4f, LifetimeMax = 6f, SpeedMin = 0.02f, SpeedMax = 0.06f,
                    SizeMin = 0.05f, SizeMax = 0.12f, Shape = ParticleSystemShapeType.Circle, Radius = 5.6f, RadiusThickness = 0.4f,
                    ShapeRotation = new Vector3(-90f, 0f, 0f), Noise = 0.25f, ColorA = new Color(0.22f, 0.14f, 0.37f, 0.7f), ColorB = new Color(0.48f, 0.18f, 0.77f, 0.5f)
                });
            }

            return ctx.SavePrefab(root, path);
        }
    }
}
