using UnityEngine;
using UnityEngine.InputSystem;

namespace BeneathTheVeil.Player
{
    /// <summary>
    /// First-person walking with mouse look and unlimited sprint (no stamina, no Vitality cost).
    /// Uses a CharacterController for reliable collision against walls, railings and barriers.
    /// No jumping: the tower has no platforming.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-30)]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Child transform that pitches up/down; the camera sits on it.")]
        [SerializeField] private Transform cameraPivot;
        [SerializeField] private InputActionReference moveAction;
        [SerializeField] private InputActionReference lookAction;
        [SerializeField] private InputActionReference sprintAction;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float walkSpeed = 3.2f;
        [SerializeField, Min(0f)] private float sprintSpeed = 6.0f;
        [Tooltip("How quickly the player reaches the target speed (higher = snappier).")]
        [SerializeField, Min(0.1f)] private float acceleration = 14f;
        [SerializeField] private float gravity = -20f;

        [Header("Look")]
        [Tooltip("Degrees of rotation per pixel of mouse movement.")]
        [SerializeField, Range(0.01f, 0.5f)] private float mouseSensitivity = 0.08f;
        [SerializeField] private bool invertY;
        [SerializeField, Range(30f, 89f)] private float maxPitch = 85f;

        private CharacterController characterController;
        private Vector3 horizontalVelocity;
        private float verticalVelocity;
        private float pitch;
        private bool controlsEnabled = true;

        public float WalkSpeed { get => walkSpeed; set => walkSpeed = Mathf.Max(0f, value); }
        public float SprintSpeed { get => sprintSpeed; set => sprintSpeed = Mathf.Max(0f, value); }
        public float MouseSensitivity { get => mouseSensitivity; set => mouseSensitivity = Mathf.Clamp(value, 0.01f, 0.5f); }
        public Transform CameraPivot => cameraPivot;
        public float Pitch => pitch;
        public bool InvertY { get => invertY; set => invertY = value; }
        public bool WalkingLocked { get; set; }
        /// <summary>The sprint control is held (footsteps choose the first step's clip set from it).</summary>
        public bool SprintHeld => sprintAction != null && sprintAction.action != null && sprintAction.action.IsPressed();

        /// <summary>When false the player neither moves nor looks (menus, cinematics, debug panel).</summary>
        public bool ControlsEnabled
        {
            get => controlsEnabled;
            set
            {
                // Returning from a pop-up: the first frames after re-locking carry the cursor's travel back to the
                // centre (and the OS cursor's own accumulated motion) as one large delta; skip them so the view never jumps.
                if (value && !controlsEnabled) lookSettleFrames = 2;
                controlsEnabled = value;
                SetCursorLocked(value);
                if (!value)
                {
                    horizontalVelocity = Vector3.zero;
                }
            }
        }

        /// <summary>
        /// When true, walking, gravity and collision are switched off so the player can be moved
        /// freely with <see cref="MoveFreely"/> (used by the debug fly mode). Looking still works.
        /// </summary>
        public bool MovementSuspended
        {
            get => !characterController.enabled;
            set
            {
                characterController.enabled = !value;
                horizontalVelocity = Vector3.zero;
                verticalVelocity = 0f;
            }
        }

        private void Awake()
        {
            characterController = GetComponent<CharacterController>();
            if(GetComponent<StoneFootsteps>()==null) gameObject.AddComponent<StoneFootsteps>();
            if(GetComponent<HeadBob>()==null) gameObject.AddComponent<HeadBob>();
        }

        private void OnEnable()
        {
            moveAction.action.Enable();
            lookAction.action.Enable();
            sprintAction.action.Enable();
            SetCursorLocked(controlsEnabled);
        }

        private void OnDisable()
        {
            SetCursorLocked(false);
        }

        private void Update()
        {
            if (!controlsEnabled)
            {
                return;
            }

            UpdateLook();
            if (!MovementSuspended && !WalkingLocked)
            {
                UpdateMovement();
            }
        }

        private int lookSettleFrames;

        private void UpdateLook()
        {
            // Raw mouse counts, one consistent scale; no frame-time multiplier and no acceleration is applied here.
            Vector2 raw = lookAction.action.ReadValue<Vector2>();
            if (lookSettleFrames > 0) { lookSettleFrames--; return; }
            Vector2 delta = raw * mouseSensitivity;
            transform.Rotate(0f, delta.x, 0f, Space.Self);
            pitch += invertY ? delta.y : -delta.y;
            pitch = Mathf.Clamp(pitch, -maxPitch, maxPitch);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        private void UpdateMovement()
        {
            Vector2 input = Vector2.ClampMagnitude(moveAction.action.ReadValue<Vector2>(), 1f);
            float targetSpeed = sprintAction.action.IsPressed() ? sprintSpeed : walkSpeed;
            Vector3 desired = (transform.right * input.x + transform.forward * input.y) * targetSpeed;

            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, desired, acceleration * targetSpeed * Time.deltaTime);

            if (characterController.isGrounded && verticalVelocity < 0f)
            {
                verticalVelocity = -2f; // keeps the controller pressed onto slopes and steps
            }

            verticalVelocity += gravity * Time.deltaTime;
            Vector3 motion = horizontalVelocity + Vector3.up * verticalVelocity;
            characterController.Move(motion * Time.deltaTime);
        }

        /// <summary>Instantly places the player (the CharacterController must be disabled while moving it).</summary>
        public void Teleport(Vector3 position, float yawDegrees, bool preservePitch = false)
        {
            bool wasEnabled = characterController.enabled;
            characterController.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
            if (!preservePitch) SetPitch(0f);
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            characterController.enabled = wasEnabled;
            GetComponent<StoneFootsteps>()?.ResetStride();
        }

        public void SetPitch(float value)
        {
            pitch = Mathf.Clamp(value, -maxPitch, maxPitch);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        /// <summary>Moves the player without collision. Only has an effect while <see cref="MovementSuspended"/>.</summary>
        public void MoveFreely(Vector3 worldOffset)
        {
            if (MovementSuspended)
            {
                transform.position += worldOffset;
            }
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
