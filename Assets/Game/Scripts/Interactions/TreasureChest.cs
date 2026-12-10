using BeneathTheVeil.Player;
using UnityEngine;
using UnityEngine.Events;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// Safe treasure chest in front of the inscription. Opening is the "Chest_Open" Animation
    /// Clip; an Animation Event in that clip calls <see cref="OnLidOpened"/>, which lets the
    /// gemstone (if any) rise and raises <c>onOpened</c> (wired in the floor prefab to dissolve
    /// the local Wisdom veil — an empty chest reveals the area too).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class TreasureChest : Interactable
    {
        private static readonly int OpenTrigger = Animator.StringToHash("Open");
        private static readonly int ClosedState = Animator.StringToHash("Closed");
        private static readonly int OpenedState = Animator.StringToHash("Opened");

        [Tooltip("Gemstone inside this chest; empty on floors without a gemstone.")]
        [SerializeField] private Gemstone contents;
        [SerializeField] private AudioSource effectAudio;
        [SerializeField] private AudioClip openSound;
        [SerializeField] private ParticleSystem openGlow;
        [SerializeField] private UnityEvent onOpened;

        private Animator animator;

        public bool IsOpen { get; private set; }
        public Gemstone Contents => contents;
        public UnityEvent OnOpened => onOpened;

        /// <summary>the lid opens 1.75× faster (same clip and final pose; its event fires sooner).</summary>
        public const float AnimationSpeed = 1.75f;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            animator.speed = AnimationSpeed;
            if (openGlow != null) { var main = openGlow.main; main.simulationSpeed = AnimationSpeed; }
        }

        public override bool CanInteract(PlayerInteractor interactor) => base.CanInteract(interactor) && (!IsOpen || contents!=null && contents.CanInteract(interactor));
        public override string GetPrimaryPrompt(PlayerInteractor interactor) => !IsOpen?"Open chest":contents!=null && contents.CanInteract(interactor)?"Collect gemstone":null;
        /// <summary>opening the chest and taking its gemstone are single presses (each its own press).</summary>
        public override float GetPrimaryHoldDuration(PlayerInteractor interactor) => 0f;

        public override void Interact(PlayerInteractor interactor)
        {
            if(!IsOpen) Open();
            else if(contents!=null && contents.CanInteract(interactor)) contents.Interact(interactor);
        }

        public void Open()
        {
            if (IsOpen)
            {
                return;
            }

            IsOpen = true;
            animator.speed = AnimationSpeed;
            animator.SetTrigger(OpenTrigger);
            if (effectAudio != null && openSound != null)
            {
                effectAudio.PlayOneShot(openSound);
            }

            if (openGlow != null)
            {
                openGlow.Play();
            }
        }

        /// <summary>Called by the Animation Event in "Chest_Open" once the lid is up.</summary>
        public void OnLidOpened()
        {
            if (!IsOpen) return;
            if (contents != null)
            {
                contents.Reveal();
            }

            onOpened.Invoke();
            BeneathTheVeil.Environment.GameSession.Active?.ChestOpened(GetComponentInParent<BeneathTheVeil.Environment.TowerFloor>());
        }

        public void RestoreState(bool open, bool collected)
        {
            ResetPreview();
            if (!open) return;
            IsOpen = true;
            animator.Play(OpenedState, 0, 1f);
            if (contents != null) contents.RestoreState(collected);
        }

        public void ResetPreview()
        {
            IsOpen = false;
            if (openGlow != null) openGlow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            animator.ResetTrigger(OpenTrigger);
            animator.Play(ClosedState, 0, 0f);
            if (contents != null)
            {
                contents.ResetPreview();
            }
        }
    }
}
