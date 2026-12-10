using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>A transform pose (local) used by both the prefab builder and the generated clips.</summary>
    public struct Pose3
    {
        public Vector3 Position;
        public Vector3 Euler;

        public Pose3(Vector3 position, Vector3 euler)
        {
            Position = position;
            Euler = euler;
        }
    }

    /// <summary>Hierarchy names and poses of the Wisdom sector gates (shared by prefab and clips).</summary>
    public static class GatePoses
    {
        public static readonly string[] Gates = { "Gate_Right", "Gate_Left" };
        public const float OpenAngle = 100f;
        public const float LeafOffset = -0.14f; // leaves hang on the walkway side of the barrier

        public static float HalfWidth => (FloorDimensions.GateOuter - FloorDimensions.GateInner) * 0.5f;

        public static string LeafPath(string gate, int leaf) => $"{gate}/Leaf_{leaf}";

        public static string MembranePath(string gate) => $"{gate}/Membrane";

        /// <summary>Leaf 0 hinges at the pillar end, leaf 1 at the wall end; both swing into the sector.</summary>
        public static Pose3 Leaf(int leaf, bool open)
        {
            return leaf == 0
                ? new Pose3(new Vector3(-HalfWidth, 0f, LeafOffset), new Vector3(0f, open ? -OpenAngle : 0f, 0f))
                : new Pose3(new Vector3(HalfWidth, 0f, LeafOffset), new Vector3(0f, open ? 180f + OpenAngle : 180f, 0f));
        }
    }

    /// <summary>Hierarchy names and poses of the sanctuary (sanctuary-local; -Z faces the room).</summary>
    public static class SanctuaryPoses
    {
        /// <summary>How far the restored halo and the floating cap crystals sit forward of their original depth (item 41).</summary>
        public const float TopForward = 0.2f;
        public static readonly Vector3 HaloCenter = new Vector3(0f, 1.78f, 0.42f - TopForward);
        /// <summary>Floating crystal above each pillar cap (restored state).</summary>
        public static Vector3 CapCrystal(int side) => CapAssembled(side).Position + Vector3.up * 0.45f + Vector3.back * TopForward;
        public static readonly Vector3[] PillarPositions = { new Vector3(-0.84f, 0.2f, 0.3f), new Vector3(0.84f, 0.2f, 0.3f) };
        public const float PillarHeight = 1.52f;

        public static readonly Pose3[] HaloDormant =
        {
            new Pose3(new Vector3(-0.7f, 0.3f, 0.35f), new Vector3(78f, 24f, 8f)),
            new Pose3(new Vector3(0.1f, 0.27f, 0.62f), new Vector3(84f, -32f, 0f)),
            new Pose3(new Vector3(0.68f, 0.31f, 0.12f), new Vector3(70f, 58f, 14f)),
        };

        public static readonly Pose3[] CapDormant =
        {
            new Pose3(new Vector3(-0.92f, 0.33f, -0.32f), new Vector3(88f, 0f, 28f)),
            new Pose3(new Vector3(1.02f, 0.3f, -0.1f), new Vector3(-80f, 40f, 0f)),
        };

        public static Pose3 CapAssembled(int side) => new Pose3(PillarPositions[side] + Vector3.up * (PillarHeight + 0.08f), Vector3.zero);

        public static readonly Color InlayRestored = new Color(2.4f, 1.55f, 0.6f);
        public const float LightRestored = 6f;
    }

    /// <summary>Hierarchy names and keyframes of the ascension platform (animated by the final Timeline).</summary>
    public static class AscentPaths
    {
        public const string Lift = "Lift";
        public const string Disc = "Lift/Disc";
        public const string Camera = "Lift/CameraRig/CinematicCamera";
        public const string Glow = "Lift/PlatformGlow";
    }

    /// <summary>
    /// Builds Animation Clips and Animator Controllers (saved under Assets/Game/Animation). Clips use
    /// relative paths so the same controller drives every instance of a prefab.
    /// </summary>
    public sealed class AnimationAssetBuilder
    {
        private readonly BuildContext ctx;
        private readonly ArchitectureMeshes architecture;
        private readonly PropMeshes props;

        public AnimationAssetBuilder(BuildContext ctx, ArchitectureMeshes architecture, PropMeshes props)
        {
            this.ctx = ctx;
            this.architecture = architecture;
            this.props = props;
        }

        // ----- Clip helpers -----

        private static void Curve(AnimationClip clip, string path, System.Type type, string property, params Keyframe[] keys)
        {
            var curve = new AnimationCurve(keys);
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            }

            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, property), curve);
        }

        private static void PoseCurves(AnimationClip clip, string path, params (float time, Pose3 pose)[] keys)
        {
            string[] pos = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z" };
            string[] rot = { "localEulerAnglesRaw.x", "localEulerAnglesRaw.y", "localEulerAnglesRaw.z" };
            for (int axis = 0; axis < 3; axis++)
            {
                var pk = new Keyframe[keys.Length];
                var rk = new Keyframe[keys.Length];
                for (int i = 0; i < keys.Length; i++)
                {
                    pk[i] = new Keyframe(keys[i].time, keys[i].pose.Position[axis]);
                    rk[i] = new Keyframe(keys[i].time, keys[i].pose.Euler[axis]);
                }

                Curve(clip, path, typeof(Transform), pos[axis], pk);
                Curve(clip, path, typeof(Transform), rot[axis], rk);
            }
        }

        private static void ColorCurves(AnimationClip clip, string path, System.Type rendererType, string property, params (float time, Color color)[] keys)
        {
            string[] channels = { "r", "g", "b", "a" };
            for (int c = 0; c < 4; c++)
            {
                var k = new Keyframe[keys.Length];
                for (int i = 0; i < keys.Length; i++) k[i] = new Keyframe(keys[i].time, keys[i].color[c]);
                Curve(clip, path, rendererType, $"material.{property}.{channels[c]}", k);
            }
        }

        private static void ActiveCurve(AnimationClip clip, string path, params (float time, bool active)[] keys)
        {
            var curve = new AnimationCurve();
            foreach (var key in keys) curve.AddKey(new Keyframe(key.time, key.active ? 1f : 0f, float.PositiveInfinity, float.PositiveInfinity));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(GameObject), "m_IsActive"), curve);
        }

        private AnimationClip Clip(string folder, string name, bool loop, System.Action<AnimationClip> fill, params AnimationEvent[] events)
        {
            return ctx.GetOrCreate($"{BuildPaths.Animation}/{folder}/{name}.anim", () =>
            {
                var clip = new AnimationClip { name = name, frameRate = 30f };
                fill(clip);
                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = loop;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                AnimationUtility.SetAnimationEvents(clip, events);
                return clip;
            });
        }

        private static AnimationEvent Event(float time, string function) => new AnimationEvent { time = time, functionName = function };

        /// <summary>
        /// Creates (or keeps) an Animator Controller. States are added in order; the first is the default.
        /// Controllers are never rewritten in place: when one exists and Overwrite is false it is kept.
        /// </summary>
        private AnimatorController Controller(string path, System.Action<AnimatorController> fill)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && !ctx.Overwrite)
            {
                return existing;
            }

            if (existing != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            BuildContext.EnsureFolder(System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/'));
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            fill(controller);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorState State(AnimatorController c, string name, Motion motion, Vector2 position)
        {
            AnimatorStateMachine sm = c.layers[0].stateMachine;
            AnimatorState state = sm.AddState(name, position);
            state.motion = motion;
            state.writeDefaultValues = false;
            return state;
        }

        private static void ExitTimeTransition(AnimatorState from, AnimatorState to)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = 1f;
            t.duration = 0f;
        }

        private static void TriggerTransition(AnimatorState from, AnimatorState to, string trigger)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = 0f;
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
        }

        // ----- Treasure chest -----

        public const string ChestLidPath = "Lid";
        public const float ChestOpenAngle = 105f;

        public AnimatorController Chest()
        {
            Pose3 closed = new Pose3(new Vector3(0f, PropMeshes.ChestHeight, PropMeshes.ChestDepth * 0.5f), Vector3.zero);
            Pose3 open = new Pose3(closed.Position, new Vector3(ChestOpenAngle, 0f, 0f));
            Pose3 overshoot = new Pose3(closed.Position, new Vector3(ChestOpenAngle + 8f, 0f, 0f));
            AnimationClip closedClip = Clip("Chest", "Chest_Closed", false, c => PoseCurves(c, ChestLidPath, (0f, closed)));
            AnimationClip openedClip = Clip("Chest", "Chest_Opened", false, c => PoseCurves(c, ChestLidPath, (0f, open)));
            AnimationClip opening = Clip("Chest", "Chest_Open", false, c =>
            {
                Pose3 rattle = new Pose3(closed.Position, new Vector3(6f, 0f, 0f));
                PoseCurves(c, ChestLidPath, (0f, closed), (0.18f, rattle), (0.3f, closed), (0.85f, overshoot), (1.1f, open));
            }, Event(0.6f, "OnLidOpened"));

            return Controller($"{BuildPaths.Animation}/Chest/AC_TreasureChest.controller", c =>
            {
                c.AddParameter("Open", AnimatorControllerParameterType.Trigger);
                AnimatorState s0 = State(c, "Closed", closedClip, new Vector2(250, 0));
                AnimatorState s1 = State(c, "Opening", opening, new Vector2(250, 80));
                AnimatorState s2 = State(c, "Opened", openedClip, new Vector2(250, 160));
                c.layers[0].stateMachine.defaultState = s0;
                TriggerTransition(s0, s1, "Open");
                ExitTimeTransition(s1, s2);
            });
        }

        // ----- Elevator doors -----

        public const string LeftLeafPath = "LeafLeft";
        public const string RightLeafPath = "LeafRight";

        public static float LeafClosedX => (FloorDimensions.ElevatorHalfWidth + 0.03f) * 0.5f;
        public static float LeafOpenX => LeafClosedX + FloorDimensions.ElevatorHalfWidth + 0.05f;

        public AnimatorController ElevatorDoors()
        {
            AnimationClip closed = Clip("Elevator", "Doors_Closed", false, c =>
            {
                Curve(c, LeftLeafPath, typeof(Transform), "m_LocalPosition.x", new Keyframe(0f, -LeafClosedX));
                Curve(c, RightLeafPath, typeof(Transform), "m_LocalPosition.x", new Keyframe(0f, LeafClosedX));
            });
            AnimationClip open = Clip("Elevator", "Doors_Open", false, c =>
            {
                Curve(c, LeftLeafPath, typeof(Transform), "m_LocalPosition.x", new Keyframe(0f, -LeafOpenX));
                Curve(c, RightLeafPath, typeof(Transform), "m_LocalPosition.x", new Keyframe(0f, LeafOpenX));
            });

            return Controller($"{BuildPaths.Animation}/Elevator/AC_ElevatorDoors.controller", c =>
            {
                c.AddParameter("IsOpen", AnimatorControllerParameterType.Bool);
                AnimatorState s0 = State(c, "Closed", closed, new Vector2(250, 0));
                AnimatorState s1 = State(c, "Open", open, new Vector2(250, 100));
                c.layers[0].stateMachine.defaultState = s0;
                // The cross-fade between the two poses is the sliding motion (duration in seconds).
                AnimatorStateTransition toOpen = s0.AddTransition(s1);
                toOpen.hasExitTime = false;
                toOpen.hasFixedDuration = true;
                toOpen.duration = 0.9f;
                toOpen.AddCondition(AnimatorConditionMode.If, 0f, "IsOpen");
                AnimatorStateTransition toClosed = s1.AddTransition(s0);
                toClosed.hasExitTime = false;
                toClosed.hasFixedDuration = true;
                toClosed.duration = 1.1f;
                toClosed.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsOpen");
            });
        }

        // ----- Wisdom sector gates -----

        public const float GateOpenDuration = 2.6f;

        /// <summary>Gates: Closed → Opening (barrier dissolves, iron leaves swing into the sector) → Open.</summary>
        public AnimatorController SectorGates()
        {
            void Leaves(AnimationClip c, bool open)
            {
                foreach (string gate in GatePoses.Gates)
                {
                    for (int leaf = 0; leaf < 2; leaf++) PoseCurves(c, GatePoses.LeafPath(gate, leaf), (0f, GatePoses.Leaf(leaf, open)));
                }
            }

            void Membranes(AnimationClip c, params Keyframe[] dissolve)
            {
                foreach (string gate in GatePoses.Gates) Curve(c, GatePoses.MembranePath(gate), typeof(MeshRenderer), "material._Dissolve", dissolve);
            }

            AnimationClip closed = Clip("Gates", "Gates_Closed", false, c =>
            {
                Leaves(c, false);
                Membranes(c, new Keyframe(0f, 0f));
                foreach (string gate in GatePoses.Gates) Curve(c, GatePoses.MembranePath(gate), typeof(MeshRenderer), "m_Enabled", new Keyframe(0f, 1f));
            });
            AnimationClip open = Clip("Gates", "Gates_Open", false, c =>
            {
                Leaves(c, true);
                Membranes(c, new Keyframe(0f, 1f));
                foreach (string gate in GatePoses.Gates) Curve(c, GatePoses.MembranePath(gate), typeof(MeshRenderer), "m_Enabled", new Keyframe(0f, 0f));
            });
            AnimationClip opening = Clip("Gates", "Gates_Opening", false, c =>
            {
                foreach (string gate in GatePoses.Gates)
                {
                    for (int leaf = 0; leaf < 2; leaf++)
                    {
                        Pose3 shut = GatePoses.Leaf(leaf, false), wide = GatePoses.Leaf(leaf, true);
                        var ajar = new Pose3(shut.Position, Vector3.Lerp(shut.Euler, wide.Euler, 0.08f));
                        PoseCurves(c, GatePoses.LeafPath(gate, leaf), (0f, shut), (0.7f, shut), (1.0f, ajar), (2.3f, wide), (GateOpenDuration, wide));
                    }
                }

                Membranes(c, new Keyframe(0f, 0f), new Keyframe(0.2f, 0f), new Keyframe(1.6f, 1f), new Keyframe(GateOpenDuration, 1f));
                foreach (string gate in GatePoses.Gates)
                {
                    Curve(c, GatePoses.MembranePath(gate), typeof(MeshRenderer), "m_Enabled", new Keyframe(0f, 1f), new Keyframe(1.65f, 0f));
                }
            }, Event(GateOpenDuration, "OnGatesOpened"));

            return Controller($"{BuildPaths.Animation}/Gates/AC_SectorGates.controller", c =>
            {
                c.AddParameter("Open", AnimatorControllerParameterType.Trigger);
                AnimatorState s0 = State(c, "Closed", closed, new Vector2(250, 0));
                AnimatorState s1 = State(c, "Opening", opening, new Vector2(250, 80));
                AnimatorState s2 = State(c, "Open", open, new Vector2(250, 160));
                c.layers[0].stateMachine.defaultState = s0;
                TriggerTransition(s0, s1, "Open");
                ExitTimeTransition(s1, s2);
            });
        }

        // ----- Sanctuary -----

        public const float SanctuaryRestoreDuration = 5.2f;
        public const string HaloRoot = "Halo";
        public static string HaloPath(int i) => $"{HaloRoot}/HaloPiece_{i}";
        public static string CapPath(int side) => side == 0 ? "PillarCap_L" : "PillarCap_R";
        public const string InlayPath = "Inlay";
        public const string RestoredGlowPath = "RestoredGlow";
        public const string SanctuaryLightPath = "RestoredGlow/WarmLight";

        public AnimatorController Sanctuary()
        {
            var (dormant, restored, restore) = SanctuaryClips();
            return Controller($"{BuildPaths.Animation}/Sanctuary/AC_Sanctuary.controller", c =>
            {
                c.AddParameter("Restore", AnimatorControllerParameterType.Trigger);
                AnimatorState s0 = State(c, "Dormant", dormant, new Vector2(250, 0));
                AnimatorState s1 = State(c, "Restoring", restore, new Vector2(250, 80));
                AnimatorState s2 = State(c, "Restored", restored, new Vector2(250, 160));
                c.layers[0].stateMachine.defaultState = s0;
                TriggerTransition(s0, s1, "Restore");
                ExitTimeTransition(s1, s2);
            });
        }

        /// <summary>The sanctuary's three clips (rebuilt in place, so the controller and prefabs keep their references).</summary>
        public (AnimationClip dormant, AnimationClip restored, AnimationClip restore) SanctuaryClips()
        {
            var halo = new List<(string path, Pose3 dormant, Pose3 assembled)>();
            for (int i = 0; i < 3; i++)
            {
                props.HaloPiece(i, out Vector3 pivot);
                halo.Add((HaloPath(i), SanctuaryPoses.HaloDormant[i], new Pose3(SanctuaryPoses.HaloCenter + pivot, Vector3.zero)));
            }

            for (int side = 0; side < 2; side++)
            {
                halo.Add((CapPath(side), SanctuaryPoses.CapDormant[side], SanctuaryPoses.CapAssembled(side)));
            }

            string[] glowing = { InlayPath, HaloPath(0), HaloPath(1), HaloPath(2) };
            Color dark = Color.black;

            AnimationClip dormant = Clip("Sanctuary", "Sanctuary_Dormant", false, c =>
            {
                foreach (var p in halo) PoseCurves(c, p.path, (0f, p.dormant));
                foreach (string g in glowing) ColorCurves(c, g, typeof(MeshRenderer), "_EmissionColor", (0f, dark));
                ActiveCurve(c, RestoredGlowPath, (0f, false));
            });
            AnimationClip restored = Clip("Sanctuary", "Sanctuary_Restored", false, c =>
            {
                foreach (var p in halo) PoseCurves(c, p.path, (0f, p.assembled));
                foreach (string g in glowing) ColorCurves(c, g, typeof(MeshRenderer), "_EmissionColor", (0f, SanctuaryPoses.InlayRestored));
                ActiveCurve(c, RestoredGlowPath, (0f, true));
                Curve(c, SanctuaryLightPath, typeof(Light), "m_Intensity", new Keyframe(0f, SanctuaryPoses.LightRestored));
            });
            AnimationClip restore = Clip("Sanctuary", "Sanctuary_Restore", false, c =>
            {
                int i = 0;
                foreach (var p in halo)
                {
                    // Levitate, turn slowly, then glide into place one after another.
                    var lifted = new Pose3(p.dormant.Position + Vector3.up * (0.7f + 0.12f * i), p.dormant.Euler * 0.5f);
                    float settle = 2.4f + 0.35f * i;
                    var near = new Pose3(p.assembled.Position + (p.dormant.Position - p.assembled.Position).normalized * 0.12f, p.assembled.Euler);
                    PoseCurves(c, p.path, (0f, p.dormant), (0.25f + 0.1f * i, p.dormant), (1.3f + 0.1f * i, lifted), (settle, near), (settle + 0.5f, p.assembled),
                        (SanctuaryRestoreDuration, p.assembled));
                    i++;
                }

                foreach (string g in glowing)
                {
                    ColorCurves(c, g, typeof(MeshRenderer), "_EmissionColor", (0f, dark), (3.6f, new Color(0.3f, 0.18f, 0.06f)),
                        (4.4f, SanctuaryPoses.InlayRestored * 1.5f), (SanctuaryRestoreDuration, SanctuaryPoses.InlayRestored));
                }

                ActiveCurve(c, RestoredGlowPath, (0f, false), (3.8f, true));
                Curve(c, SanctuaryLightPath, typeof(Light), "m_Intensity", new Keyframe(0f, 0f), new Keyframe(3.8f, 0f), new Keyframe(4.5f, SanctuaryPoses.LightRestored * 1.6f),
                    new Keyframe(SanctuaryRestoreDuration, SanctuaryPoses.LightRestored));
            }, Event(SanctuaryRestoreDuration, "OnRestorationComplete"));

            return (dormant, restored, restore);
        }
    }
}
