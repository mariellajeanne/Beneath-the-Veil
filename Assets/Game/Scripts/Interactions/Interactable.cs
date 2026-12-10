using BeneathTheVeil.Player;
using UnityEngine;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// Base class for anything the player can use with the interact keys.
    /// The <see cref="PlayerInteractor"/> finds it with a short sphere cast from the camera,
    /// so the object needs a collider on the Interactable layer (on itself or a child).
    /// Primary action = E, optional secondary action = Q.
    ///
    /// Looking at an object never triggers anything: it only shows the object's name and its actions.
    /// Actions that commit to something (open, drink, take, insert, travel, activate) use a hold
    /// duration, so they need a deliberate press-and-hold; reading and inspecting stay immediate (0).
    /// </summary>
    public abstract class Interactable : MonoBehaviour
    {
        [Tooltip("Name shown above the action hints, e.g. 'Treasure chest'. Leave empty for no title.")]
        [SerializeField] protected string displayName;
        [Tooltip("Text next to the E key hint, e.g. 'Open'.")]
        [SerializeField] protected string primaryPrompt = "Inspect";
        [Tooltip("Seconds E must be held to confirm the primary action. 0 = immediate (reading, inspecting).")]
        [SerializeField, Min(0f)] protected float primaryHoldDuration;
        [Tooltip("Seconds F must be held to confirm the secondary action. 0 = immediate.")]
        [SerializeField, Min(0f)] protected float secondaryHoldDuration;

        /// <summary>Whether the object currently accepts interaction (also hides its prompt).</summary>
        public virtual bool CanInteract(PlayerInteractor interactor) => isActiveAndEnabled;

        public virtual string GetDisplayName(PlayerInteractor interactor) => displayName;

        /// <summary>A floor whose destination card the prompt shows for this target (0 = none).</summary>
        public virtual int PromptDestination(PlayerInteractor interactor) => 0;
        /// <summary>Targets sharing a group keep one prompt placement (an elevator's buttons). Null = this target alone.</summary>
        public virtual Object PromptAnchorGroup => null;
        /// <summary>Objects whose renderers the prompt is placed beside (null = this target).</summary>
        public virtual Component[] PromptAnchorParts => null;
        /// <summary>A world-space point region the prompt is placed beside, overriding renderers (null = use renderers).</summary>
        public virtual Bounds? PromptAnchorBounds => null;

        public virtual string GetPrimaryPrompt(PlayerInteractor interactor) => primaryPrompt;

        /// <summary>Return null when there is no secondary action.</summary>
        public virtual string GetSecondaryPrompt(PlayerInteractor interactor) => null;

        public virtual float GetPrimaryHoldDuration(PlayerInteractor interactor) => primaryHoldDuration;

        public virtual float GetSecondaryHoldDuration(PlayerInteractor interactor) => secondaryHoldDuration;

        public float PrimaryHoldDuration
        {
            get => primaryHoldDuration;
            set => primaryHoldDuration = Mathf.Max(0f, value);
        }

        public abstract void Interact(PlayerInteractor interactor);

        public virtual void InteractSecondary(PlayerInteractor interactor)
        {
        }
    }
}
