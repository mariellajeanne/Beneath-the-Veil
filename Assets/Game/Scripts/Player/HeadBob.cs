using UnityEngine;
using BeneathTheVeil.Environment;

namespace BeneathTheVeil.Player
{
    /// <summary>
    /// Restrained first-person head bob: a figure-eight gait (vertical dip, smaller lateral drift), phase-locked to
    /// <see cref="StoneFootsteps"/> so each footfall lands at the bottom of the dip, over the planted foot.
    /// Only the player camera's local position moves (never its rotation), so mouse look is untouched.
    /// It eases back to rest whenever the player stops or control is taken away (travel, cinematics, overlays).
    /// </summary>
    [RequireComponent(typeof(FirstPersonController))]
    public sealed class HeadBob : MonoBehaviour
    {
        // a natural gait rather than a stronger bob. The head traces a small figure-eight (a 1:2
        // Lissajous path): it settles onto each foot (the low point exactly at the footstep sound), rises smoothly
        // between steps, and drifts over the planted foot, alternating left and right. Sideways travel stays well under
        // the vertical, and rotation is a barely-there roll. Sprinting is a little deeper (heavier) and, with the
        // shorter stride, faster; still comfortable. Lift/Sway are amplitudes (half the peak-to-peak travel).
        public const float WalkLift = .019f, WalkSway = .009f, SprintLift = .026f, SprintSway = .011f;
        public const float WalkRoll = .12f, SprintRoll = .16f;
        private const float BlendTime = .16f, Smoothing = .025f;

        private FirstPersonController controller;
        private CharacterController character;
        private StoneFootsteps footsteps;
        private Transform view;
        private Vector3 rest, offset, offsetVelocity;
        private Quaternion restRotation = Quaternion.identity;
        private float weight, sprint, roll, rollVelocity, weightVelocity, sprintVelocity;

        /// <summary>Player preference, applied by GameSettings. Disabling eases the camera back to rest.</summary>
        public bool Enabled { get; set; } = true;
        public Vector3 Offset => offset;
        /// <summary>Current roll in degrees (positive leans toward the left foot).</summary>
        public float Roll => roll;
        /// <summary>The footstep phase driving the bob: integer values are audible footfalls (shared with the audio).</summary>
        public float Phase => footsteps != null ? footsteps.PlayedCount + footsteps.StrideProgress : 0f;

        private void Start()
        {
            controller = GetComponent<FirstPersonController>();
            character = GetComponent<CharacterController>();
            footsteps = GetComponent<StoneFootsteps>();
            Camera camera = controller.CameraPivot != null ? controller.CameraPivot.GetComponentInChildren<Camera>(true) : null;
            view = camera != null && camera.transform != controller.CameraPivot ? camera.transform : null;
            if (view != null) { rest = view.localPosition; restRotation = view.localRotation; }
        }

        private void LateUpdate()
        {
            if (view == null || footsteps == null) return;
            float dt = Time.deltaTime;
            Vector3 velocity = character.velocity; velocity.y = 0f;
            float speed = velocity.magnitude;
            var game = GameSession.Active;
            bool moving = Enabled && dt > 0f && controller.ControlsEnabled && !controller.MovementSuspended && !controller.WalkingLocked
                && character.isGrounded && speed > .25f
                && (game == null || !game.Travelling && !game.Cinematic && !game.Recovering && !game.Interface.IsModal && !game.Player.Suspended);

            // Eased (not linear) blends between standing, walking and sprinting; turning keeps the same rhythm.
            float blend = Mathf.Max(dt, 1e-4f);
            weight = Mathf.SmoothDamp(weight, moving ? Mathf.Clamp01(speed / Mathf.Max(.1f, controller.WalkSpeed)) : 0f, ref weightVelocity, BlendTime, Mathf.Infinity, blend);
            sprint = Mathf.SmoothDamp(sprint, moving ? Mathf.InverseLerp(controller.WalkSpeed, controller.SprintSpeed, speed) : 0f, ref sprintVelocity, BlendTime, Mathf.Infinity, blend);
            weight = Mathf.Clamp01(weight); sprint = Mathf.Clamp01(sprint);

            // One shared rhythm: the phase is the footstep counter itself (an integer at every audible footfall), so the
            // camera can never drift from the audio.
            float phase = Phase;
            float lift = Mathf.Lerp(WalkLift, SprintLift, sprint), sway = Mathf.Lerp(WalkSway, SprintSway, sprint);
            Vector2 path = Gait(phase);
            Vector3 target = new Vector3(sway * path.x, lift * path.y, 0f) * weight;
            float rollTarget = Mathf.Lerp(WalkRoll, SprintRoll, sprint) * path.x * weight;

            float step = Mathf.Max(dt, 1e-4f);
            offset = Vector3.SmoothDamp(offset, target, ref offsetVelocity, Smoothing, Mathf.Infinity, step);
            roll = Mathf.SmoothDamp(roll, rollTarget, ref rollVelocity, Smoothing * 1.5f, Mathf.Infinity, step);
            view.localPosition = rest + offset;
            view.localRotation = restRotation * Quaternion.Euler(0f, 0f, roll);
        }

        /// <summary>
        /// The unit gait path at footstep phase <paramref name="phase"/>: y is lowest (-1) exactly at every footfall (an
        /// integer phase) and highest (+1) between steps, with a slightly quicker settle than rise; x drifts toward the
        /// planted foot, peaking just after it lands and alternating sides on successive steps. Together (x at half
        /// y's frequency, a quarter-cycle apart) they trace a figure-eight. Smooth everywhere: no cusps or bounces.
        /// </summary>
        public static Vector2 Gait(float phase)
        {
            float a = 2f * Mathf.PI * phase;
            float y = -(Mathf.Cos(a) + .12f * Mathf.Cos(2f * a)) / 1.12f;
            float x = Mathf.Sin(Mathf.PI * phase + Mathf.PI / 4f);
            return new Vector2(x, y);
        }

        private void OnDisable()
        {
            if (view != null) { view.localPosition = rest; view.localRotation = restRotation; }
            offset = offsetVelocity = Vector3.zero; weight = sprint = roll = rollVelocity = weightVelocity = sprintVelocity = 0f;
        }
    }
}
