using BeneathTheVeil.Interactions;
using BeneathTheVeil.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BeneathTheVeil.Player
{
    /// <summary>
    /// Looks for an <see cref="Interactable"/> in front of the camera every frame (sphere cast,
    /// forgiving aim) and shows its name and actions. E / Q either act immediately or, when the
    /// object asks for a hold duration, start a <see cref="HoldInteraction"/> whose progress fills
    /// the key's ring in the HUD. Looking at something never triggers it.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class PlayerInteractor : MonoBehaviour
    {
        public const int PrimarySlot = 0, SecondarySlot = 1;
        /// <summary>Gate flags: the object can be targeted (name shown), its E action, its F action.</summary>
        public const int GateTarget = 1, GatePrimary = 2, GateSecondary = 4, GateAll = 7;

        /// <summary>
        /// Optional restriction installed by the guided tutorial: for each object, which of
        /// <see cref="GateTarget"/>/<see cref="GatePrimary"/>/<see cref="GateSecondary"/> are allowed.
        /// A blocked action shows no prompt and does nothing. Null means everything is allowed.
        /// </summary>
        public static System.Func<Interactable, int> Gate;
        /// <summary>When set, E closes an open text only while this returns true (the guided tutorial reads pages over it).</summary>
        public static System.Func<bool> ReadingCloseGate;

        private static int Allowed(Interactable target) => Gate == null || target == null ? GateAll : Gate(target);

        [Header("References")]
        [SerializeField] private Camera viewCamera;
        [SerializeField] private InteractionPromptUI promptUI;
        [SerializeField] private ScreenFader fader;
        [SerializeField] private PlayerGemCarrier gemCarrier;
        [SerializeField] private ElixirTargeting elixirTargeting;
        [SerializeField] private FirstPersonController controller;
        [SerializeField] private InputActionReference interactAction;
        [SerializeField] private InputActionReference secondaryAction;

        [Header("Detection")]
        [Tooltip("Maximum distance from the camera to an interactable surface, in metres.")]
        [SerializeField, Range(1f, 5f)] private float reach = 3.2f;
        [Tooltip("Radius of the sphere cast; larger values need less precise aim.")]
        [SerializeField, Range(0f, 0.4f)] private float aimForgiveness = 0.12f;
        [Tooltip("Layers that can be interacted with or that block interaction (architecture).")]
        [SerializeField] private LayerMask detectionMask = ~0;

        private readonly HoldInteraction hold = new HoldInteraction();
        private Interactable current;
        private bool wasSuspended;

        public Camera ViewCamera => viewCamera;
        public InteractionPromptUI PromptUI => promptUI;
        public ScreenFader Fader => fader;
        public PlayerGemCarrier GemCarrier => gemCarrier;
        public ElixirTargeting ElixirTargeting => elixirTargeting;
        public FirstPersonController Controller => controller;
        public Interactable Current => current;
        public HoldInteraction Hold => hold;
        public float Reach { get => reach; set => reach = Mathf.Clamp(value, 1f, 5f); }

        /// <summary>Set while another mode (elixir aiming, drinking, reading) owns the keys.</summary>
        public bool Suspended { get; set; }

        public void CancelInteractions()
        {
            hold.Cancel();
            current = null;
            promptUI.ClearPrompt();
            promptUI.SetHoldProgress(-1, 0f);
        }

        private void OnEnable()
        {
            interactAction.action.Enable();
            secondaryAction.action.Enable();
        }

        private void Update()
        {
            bool suspended = Suspended || !controller.ControlsEnabled;
            if (suspended)
            {
                // Clear once: the mode that suspended us may show its own prompt.
                if (!wasSuspended)
                {
                    hold.Cancel();
                    SetCurrent(null);
                }

                wasSuspended = true;
                return;
            }

            wasSuspended = false;
            if (promptUI.IsReading)
            {
                // While a text is open, E closes it again.
                if (interactAction.action.WasPressedThisFrame() && (ReadingCloseGate == null || ReadingCloseGate()))
                {
                    promptUI.HideReading();
                }

                return;
            }

            SetCurrent(FindTarget());
            if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
            {
                hold.Cancel();
                promptUI.SetHoldProgress(-1, 0f);
                return;
            }
            if (hold.IsHolding)
            {
                InputAction key = hold.Slot == PrimarySlot ? interactAction.action : secondaryAction.action;
                if (hold.Tick(current, key.IsPressed(), Time.deltaTime, out object confirmed))
                {
                    Perform((Interactable)confirmed, hold.Slot);
                }

                promptUI.SetHoldProgress(hold.IsHolding ? hold.Slot : -1, hold.Progress);
                return;
            }

            if (current == null)
            {
                return;
            }

            if (interactAction.action.WasPressedThisFrame())
            {
                Press(PrimarySlot);
            }
            else if (secondaryAction.action.WasPressedThisFrame() && current.GetSecondaryPrompt(this) != null)
            {
                Press(SecondarySlot);
            }
        }

        private void Press(int slot)
        {
            if (slot == PrimarySlot && string.IsNullOrEmpty(current.GetPrimaryPrompt(this))) return;
            if ((Allowed(current) & (slot == PrimarySlot ? GatePrimary : GateSecondary)) == 0) return;
            float duration = slot == PrimarySlot ? current.GetPrimaryHoldDuration(this) : current.GetSecondaryHoldDuration(this);
            if (duration <= 0f)
            {
                Perform(current, slot);
            }
            else
            {
                hold.Begin(current, slot, duration);
            }
        }

        private void Perform(Interactable target, int slot)
        {
            promptUI.SetHoldProgress(-1, 0f);
            if (target == null || !target.CanInteract(this) ||
                (Allowed(target) & (slot == PrimarySlot ? GatePrimary : GateSecondary)) == 0)
            {
                return;
            }

            if (slot == PrimarySlot) target.Interact(this);
            else target.InteractSecondary(this);
        }

        private Interactable FindTarget()
        {
            var ray = new Ray(viewCamera.transform.position, viewCamera.transform.forward);
            if (!Physics.Raycast(ray, out RaycastHit hit, reach, detectionMask, QueryTriggerInteraction.Ignore) &&
                !Physics.SphereCast(ray, aimForgiveness, out hit, reach, detectionMask, QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            var interactable = hit.collider.GetComponentInParent<Interactable>();
            return interactable != null && interactable.CanInteract(this) && (Allowed(interactable) & GateTarget) != 0 ? interactable : null;
        }

        private void SetCurrent(Interactable target)
        {
            if (target == null)
            {
                // Clear only when the target goes away, so other HUD users (the held elixir) can draw.
                if (current != null)
                {
                    promptUI.ClearPrompt();
                }

                current = null;
                return;
            }

            current = target;
            promptUI.ShowPrompt(null);
            int allowed = Allowed(target);
            string primary = (allowed & GatePrimary) != 0 ? target.GetPrimaryPrompt(this) : null;
            string secondary = (allowed & GateSecondary) != 0 ? target.GetSecondaryPrompt(this) : null;
            promptUI.ShowActions(target.GetDisplayName(this),
                string.IsNullOrEmpty(primary) ? (ActionHint?)null : new ActionHint("E", primary, target.GetPrimaryHoldDuration(this) > 0f),
                string.IsNullOrEmpty(secondary) ? (ActionHint?)null : new ActionHint("F", secondary, target.GetSecondaryHoldDuration(this) > 0f));
            promptUI.ShowDestination(target.PromptDestination(this));
            promptUI.SetAnchor(target, viewCamera); // after ShowActions, which may finish a fading prompt
            promptUI.ShowTutorialShortcut(Gate == null && BeneathTheVeil.UI.GameInterface.ContextTutorial(target, this) != null);
        }
    }
}
