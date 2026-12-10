using System.Linq;
using BeneathTheVeil.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>Scene objects the FinalAscent Timeline tracks are bound to.</summary>
    public struct AscentBindings
    {
        public GameObject Player;
        public GameObject CinematicCamera;
        public GameObject EnergyStreams;
        public GameObject ConvergenceBurst;
        public GameObject Floor21Haze;
        public Animator Platform;
        public Animator Atmosphere;
        public Animator WhiteOut;
    }

    /// <summary>
    /// Builds the "FinalAscent" Timeline: monuments release energy, the platform awakens and lifts through
    /// the shaft, the atmosphere blends purple → pink → orange → gold and the view fades to white.
    /// Every clip is an editable asset under Cinematics; timings are the constants below.
    /// </summary>
    public sealed class AscentTimelineBuilder
    {
        public const string TimelinePath = BuildPaths.Cinematics + "/FinalAscent.playable";
        private const string ClipFolder = BuildPaths.Cinematics + "/Clips";

        // shared with the Tower's Heart cinematic (AscentTiming). The convergence (0–7.5 s) is
        // followed by the Heart's buildup, trembling and burst; the lift (same curve and speed) starts after it.
        public const float StreamsStart = AscentTiming.StreamsStart, StreamsEnd = AscentTiming.Absorbed;
        public const float AwakenStart = 2.5f, AwakenEnd = AscentTiming.Absorbed;
        /// <summary>LiftDuration is the time to clear the crown.</summary>
        public static float LiftStart => AscentTiming.LiftStart;
        public const float LiftDuration = AscentTiming.LiftDuration;
        /// <summary>The lift accelerates until the Timeline ends, so it is rushing upward through the white fade.</summary>
        public static float LiftClipDuration => Duration - LiftStart;
        public static float WhiteStart => AscentTiming.WhiteStart;
        public static float WhiteEnd => AscentTiming.WhiteEnd;
        public static float Duration => AscentTiming.Duration;

        /// <summary>Lift height: from Floor 21 to above the crown (21 floors, Floor 21 being 4 m deeper).</summary>
        public static float LiftHeight => 20f * 4f + 4f + 12f;

        /// <summary>
        /// Normalised velocity over the whole lift: an asymmetric S (the regularised gamma CDF, shape 3).
        /// It starts at rest with zero acceleration, accelerates progressively, bends at about the midpoint
        /// at ~87 % of top speed, then keeps accelerating ever more gently towards top speed at the end:
        /// acceleration is smooth and positive throughout, with no constant-speed section and no braking.
        /// </summary>
        public static float LiftVelocityShape(float u)
        {
            const float theta = 0.101f;
            float Cdf(float x) => 1f - Mathf.Exp(-x) * (1f + x + 0.5f * x * x);
            return Cdf(Mathf.Clamp01(u) / theta) / Cdf(1f / theta);
        }

        /// <summary>Top speed (m/s), chosen so the platform clears the crown <see cref="LiftDuration"/> seconds in (about 3× the previous ascent).</summary>
        public const float LiftAccelerationDuration=15.5f; // Preserve the successfully rebuilt acceleration curve.
        public static float LiftTopSpeed => LiftHeight / IntegrateShape(LiftDuration / LiftAccelerationDuration) / LiftAccelerationDuration;

        private static float IntegrateShape(float until)
        {
            const int steps = 2000;
            float sum = 0f, du = until / steps;
            for (int i = 0; i < steps; i++) sum += LiftVelocityShape((i + 0.5f) * du) * du;
            return sum;
        }

        /// <summary>Height curve whose slope is the velocity profile above: dense keys with exact tangents.</summary>
        public static AnimationCurve LiftCurve()
        {
            float top = LiftTopSpeed, length = LiftAccelerationDuration;
            var keys = new System.Collections.Generic.List<Keyframe>();
            const int segments = 62;
            for (int i = 0; i <= segments; i++)
            {
                float t = length * i / segments;
                float y = top * length * IntegrateShape(t / length);
                float v = top * LiftVelocityShape(t / length);
                keys.Add(new Keyframe(t, y, v, v));
            }
            if(LiftClipDuration>length) keys.Add(new Keyframe(LiftClipDuration, keys[keys.Count-1].value+top*(LiftClipDuration-length),top,top));
            var curve = new AnimationCurve(keys.ToArray());
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Free);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Free);
            }
            return curve;
        }

        private readonly BuildContext ctx;

        public AscentTimelineBuilder(BuildContext ctx)
        {
            this.ctx = ctx;
        }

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

        private AnimationClip Clip(string name, System.Action<AnimationClip> fill) =>
            ctx.GetOrCreate($"{ClipFolder}/{name}.anim", () =>
            {
                var clip = new AnimationClip { name = name, frameRate = 30f };
                fill(clip);
                return clip;
            });

        private AnimationClip PlatformAwaken => Clip("Ascent_PlatformAwaken", c =>
        {
            float d = AwakenEnd - AwakenStart;
            var gold = new Color(2.6f, 1.75f, 0.8f, 1f);
            string[] ch = { "r", "g", "b", "a" };
            for (int i = 0; i < 4; i++)
            {
                Curve(c, AscentPaths.Disc, typeof(MeshRenderer), $"material._EmissionColor.{ch[i]}", new Keyframe(0f, i == 3 ? 1f : 0f), new Keyframe(d, gold[i]));
            }

            var active = new AnimationCurve(new Keyframe(0f, 0f, float.PositiveInfinity, float.PositiveInfinity), new Keyframe(1.2f, 1f, float.PositiveInfinity, float.PositiveInfinity));
            AnimationUtility.SetEditorCurve(c, EditorCurveBinding.FloatCurve(AscentPaths.Glow, typeof(GameObject), "m_IsActive"), active);
            Curve(c, AscentPaths.Glow + "/Light", typeof(Light), "m_Intensity", new Keyframe(0f, 0f), new Keyframe(1.2f, 0.5f), new Keyframe(d, 4.5f));
        });

        private AnimationClip PlatformLift => Clip("Ascent_PlatformLift", FillPlatformLift);
        private AnimationClip CameraLook => Clip("Ascent_CameraLook", FillCameraLook);
        private AnimationClip AtmosphereBlend => Clip("Ascent_Atmosphere", FillAtmosphere);
        private AnimationClip WhiteOutFade => Clip("Ascent_WhiteOut", FillWhiteOut);

        public static void FillPlatformLift(AnimationClip c)
        {
            Curve(c, AscentPaths.Lift, typeof(Transform), "m_LocalPosition.x", new Keyframe(0f, 0f));
            Curve(c, AscentPaths.Lift, typeof(Transform), "m_LocalPosition.z", new Keyframe(0f, 0f));
            AnimationUtility.SetEditorCurve(c, EditorCurveBinding.FloatCurve(AscentPaths.Lift, typeof(Transform), "m_LocalPosition.y"), LiftCurve());
        }

        /// <summary>looking at the Tower's Heart through its awakening, then one fixed forward view across
        /// the shaft for the whole ascent (no turning, orbiting or sweeping): the passing floors stay in view.</summary>
        public const float AscentPitch = 3f;
        public static void FillCameraLook(AnimationClip c)
        {
            string path = AscentPaths.Camera;
            (float t, Vector3 e)[] keys =
            {
                (0f, new Vector3(12f, 0f, 0f)), (AscentTiming.RumbleIn, new Vector3(12f, 0f, 0f)), (AscentTiming.Burst, new Vector3(9f, 0f, 0f)),
                (AscentTiming.Settled, new Vector3(AscentPitch, 0f, 0f)), (WhiteEnd, new Vector3(AscentPitch, 0f, 0f)),
            };
            string[] axes = { "x", "y", "z" };
            for (int a = 0; a < 3; a++)
            {
                Curve(c, path, typeof(Transform), "localEulerAnglesRaw." + axes[a], keys.Select(k => new Keyframe(k.t, k.e[a])).ToArray());
            }
        }

        public static void FillAtmosphere(AnimationClip c)
        {
            Curve(c, "", typeof(AtmosphereBlender), "awakening", new Keyframe(0f, 0f), new Keyframe(LiftDuration * 0.25f, 0.2f), new Keyframe(LiftDuration, 1f));
        }

        public static void FillWhiteOut(AnimationClip c)
        {
            Curve(c, "WhiteOverlay", typeof(CanvasGroup), "m_Alpha", new Keyframe(0f, 0f), new Keyframe(WhiteEnd - WhiteStart, 1f));
        }

        public TimelineAsset Build()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (existing != null && !ctx.Overwrite)
            {
                return existing;
            }

            if (existing != null)
            {
                AssetDatabase.DeleteAsset(TimelinePath);
            }

            BuildContext.EnsureFolder(BuildPaths.Cinematics);
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            timeline.name = "FinalAscent";
            AssetDatabase.CreateAsset(timeline, TimelinePath);
            timeline.editorSettings.frameRate = 30;

            Activation(timeline, "Player (hidden during the ascent)", 0f, 0.02f);
            Activation(timeline, "Cinematic Camera", 0.02f, Duration);
            // particle objects stay active to the end; emission stops and particles fade out naturally.
            Activation(timeline, "Energy Streams", StreamsStart, Duration);
            Activation(timeline, "Convergence Burst", AscentTiming.Burst, Duration);
            Activation(timeline, "Floor 21 Haze (visible until the lift)", 0f, LiftStart - 0.5f);

            AnimationTrack awaken = timeline.CreateTrack<AnimationTrack>(null, "Platform Awaken");
            AddAnimation(awaken, PlatformAwaken, AwakenStart, AwakenEnd - AwakenStart);
            AnimationTrack lift = timeline.CreateTrack<AnimationTrack>(null, "Platform Lift");
            AddAnimation(lift, PlatformLift, LiftStart, LiftClipDuration);
            AnimationTrack look = timeline.CreateTrack<AnimationTrack>(null, "Camera Look");
            AddAnimation(look, CameraLook, 0f, WhiteEnd);
            AnimationTrack atmosphere = timeline.CreateTrack<AnimationTrack>(null, "Atmosphere");
            AddAnimation(atmosphere, AtmosphereBlend, LiftStart, LiftDuration);
            AnimationTrack white = timeline.CreateTrack<AnimationTrack>(null, "White Out");
            AddAnimation(white, WhiteOutFade, WhiteStart, WhiteEnd - WhiteStart);

            AudioTrack audio = timeline.CreateTrack<AudioTrack>(null, "Audio");
            AddAudio(audio, Clips.Sfx("sfx_energy_converge"), StreamsStart);
            // TowersHeart owns the ascent hum and its brightness-timed terminal fade.
            // The legacy swell would continue independently and reintroduce sound during the ending transition.

            timeline.fixedDuration = Duration;
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssets();
            return timeline;
        }

        private static void Activation(TimelineAsset timeline, string name, float start, float end)
        {
            ActivationTrack track = timeline.CreateTrack<ActivationTrack>(null, name);
            track.postPlaybackState = ActivationTrack.PostPlaybackState.Revert;
            TimelineClip clip = track.CreateDefaultClip();
            clip.start = start;
            clip.duration = end - start;
            clip.displayName = "Active";
        }

        private static void AddAnimation(AnimationTrack track, AnimationClip animation, float start, float duration)
        {
            TimelineClip clip = track.CreateClip(animation);
            clip.start = start;
            clip.duration = duration;
            SetExtrapolation(clip, "postExtrapolationMode");
            SetExtrapolation(clip, "preExtrapolationMode");
            ((AnimationPlayableAsset)clip.asset).removeStartOffset = false;
            track.trackOffset = TrackOffset.ApplySceneOffsets;
        }

        /// <summary>Hold the clip's first/last pose outside its range (the setter is internal in the Timeline API).</summary>
        private static void SetExtrapolation(TimelineClip clip, string property)
        {
            System.Reflection.PropertyInfo info = typeof(TimelineClip).GetProperty(property);
            info?.GetSetMethod(true)?.Invoke(clip, new object[] { TimelineClip.ClipExtrapolation.Hold });
        }

        private static void AddAudio(AudioTrack track, AudioClip audio, float start, float maxDuration = float.MaxValue, float easeOut = 0f)
        {
            if (audio == null) return;
            TimelineClip clip = track.CreateClip(audio);
            clip.start = start;
            clip.duration = Mathf.Min(audio.length, maxDuration);
            clip.easeOutDuration = easeOut;
        }

        /// <summary>Binds the tracks (by name) to the scene objects.</summary>
        public static void Bind(PlayableDirector director, AscentBindings b)
        {
            var timeline = (TimelineAsset)director.playableAsset;
            var audio = director.GetComponent<AudioSource>();
            if (audio == null) audio = director.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                if (track is AudioTrack) { director.SetGenericBinding(track, audio); continue; }
                Object target = track.name switch
                {
                    _ when track.name.StartsWith("Player") => b.Player,
                    "Cinematic Camera" => b.CinematicCamera,
                    "Energy Streams" => b.EnergyStreams,
                    "Convergence Burst" => b.ConvergenceBurst,
                    _ when track.name.StartsWith("Floor 21 Haze") => b.Floor21Haze,
                    "Platform Awaken" or "Platform Lift" or "Camera Look" => b.Platform,
                    "Atmosphere" => b.Atmosphere,
                    "White Out" => b.WhiteOut,
                    _ => null,
                };
                if (target != null)
                {
                    director.SetGenericBinding(track, target);
                }
            }
        }
    }
}
