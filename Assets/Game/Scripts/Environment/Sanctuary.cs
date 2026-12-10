using BeneathTheVeil.Data;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Player;
using UnityEngine;
using UnityEngine.Events;

namespace BeneathTheVeil.Environment
{
    /// <summary>How a carried gemstone gets into its sanctuary. The final rule is undecided, so both are kept.</summary>
    public enum GemInsertionMode
    {
        [Tooltip("The player presses E at the sanctuary.")]
        ManualInteract,
        [Tooltip("Insertion starts as soon as the player carrying the gem arrives.")]
        AutomaticOnArrival
    }

    /// <summary>
    /// Dormant sanctuary behind the veil of a gemstone floor. Inserting the matching gem plays
    /// the restoration Animation Clip (stones levitate and reconnect, warm light, particles,
    /// peaceful audio — all authored in "Sanctuary_Restore"). The clip's final Animation Event
    /// calls <see cref="OnRestorationComplete"/>, which plays the calm recovery effect.
    ///
    /// Healing and checkpoints are future gameplay; here they are only represented visually.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class Sanctuary : Interactable
    {
        private static readonly int RestoreTrigger = Animator.StringToHash("Restore");
        private static readonly int DormantState = Animator.StringToHash("Dormant");
        private static readonly int RestoredState = Animator.StringToHash("Restored");

        private enum SanctuaryState { Dormant, Inserting, Restoring, Restored }

        [SerializeField] private GemstoneDefinition gemstone;
        [SerializeField] private GemInsertionMode insertionMode = GemInsertionMode.ManualInteract;

        [Header("Parts")]
        [SerializeField] private Transform socket;
        [Tooltip("Where a visitor stands in front of the sanctuary (used by preview travel).")]
        [SerializeField] private Transform approachPoint;
        [Tooltip("Gem shown in the socket once inserted (coloured from the gemstone definition).")]
        [SerializeField] private GameObject socketGem;
        [SerializeField] private ParticleSystem recoveryEffect;
        [SerializeField] private AudioSource effectAudio;
        [SerializeField] private AudioClip insertSound;
        [SerializeField] private AudioClip recoverySound;
        [SerializeField] private Color recoveryFlashColor = new Color(1f, 0.78f, 0.45f);

        [Header("Events")]
        [Tooltip("Raised when restoration finishes, e.g. to light this gem's monument on Floor 21.")]
        [SerializeField] private UnityEvent onRestored;

        private Animator animator;
        private SanctuaryState state = SanctuaryState.Dormant;
        private PlayerInteractor witness;

        public GemstoneDefinition Gemstone => gemstone;
        public Transform ApproachPoint => approachPoint;
        /// <summary>Where the gemstone is placed (the guidance wisp's destination).</summary>
        public Transform Socket => socket;
        public bool IsRestored => state == SanctuaryState.Restored;
        /// <summary>the prompt sits just beside the gemstone placement point (restored or not), not the whole structure.</summary>
        public override Bounds? PromptAnchorBounds => socket != null ? new Bounds(socket.position, Vector3.one * .45f) : (Bounds?)null;
        public bool IsRestoring => state == SanctuaryState.Inserting || state == SanctuaryState.Restoring;
        public UnityEvent OnRestored => onRestored;

        public GemInsertionMode InsertionMode
        {
            get => insertionMode;
            set => insertionMode = value;
        }

        private void Awake()
        {
            animator = GetComponent<Animator>();
            socketGem.SetActive(state == SanctuaryState.Restored);
        }

        private void OnEnable()
        {
            animator ??= GetComponent<Animator>();
            animator.Rebind();
            animator.Update(0f);
            animator.Play(state == SanctuaryState.Restored ? RestoredState : DormantState, 0, state == SanctuaryState.Restored ? 1f : 0f);
            animator.Update(0f);
            socketGem.SetActive(state == SanctuaryState.Restored);
        }

        public override bool CanInteract(PlayerInteractor interactor)
        {
            return base.CanInteract(interactor) && (state == SanctuaryState.Dormant || state == SanctuaryState.Restored);
        }

        public override string GetPrimaryPrompt(PlayerInteractor interactor)
        {
            if (state == SanctuaryState.Restored)
            {
                return "Recover HP & Set Checkpoint";
            }

            return CarriesMyGem(interactor) ? $"Place the {gemstone.DisplayName}" : "A dormant sanctuary. Something is missing.";
        }

        /// <summary>placing the gemstone and resting at a restored sanctuary are single presses.</summary>
        public override float GetPrimaryHoldDuration(PlayerInteractor interactor) => 0f;

        public override void Interact(PlayerInteractor interactor)
        {
            if (state == SanctuaryState.Restored)
            {
                witness = interactor;
                PlayRecoveryEffect();
                GameSession.Active?.Recover(this);
            }
            else if (CarriesMyGem(interactor))
            {
                InsertCarriedGem(interactor);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (insertionMode != GemInsertionMode.AutomaticOnArrival || state != SanctuaryState.Dormant)
            {
                return;
            }

            var interactor = other.GetComponentInParent<PlayerInteractor>();
            if (interactor != null && CarriesMyGem(interactor))
            {
                InsertCarriedGem(interactor);
            }
        }

        private bool CarriesMyGem(PlayerInteractor interactor)
        {
            return interactor != null && interactor.GemCarrier.Carried != null &&
                   interactor.GemCarrier.Carried.Definition == gemstone;
        }

        private void InsertCarriedGem(PlayerInteractor interactor)
        {
            witness = interactor;
            state = SanctuaryState.Inserting;
            Gemstone gem = interactor.GemCarrier.Release();
            PlayRestoreSound();
            gem.FlyTo(socket, () =>
            {
                gem.gameObject.SetActive(false);
                BeginRestoration();
            });
        }

        /// <summary>Preview: restore without a carried gem (the socket gem simply appears).</summary>
        public void PreviewInsertAndRestore(PlayerInteractor observer)
        {
            if (state != SanctuaryState.Dormant)
            {
                return;
            }

            witness = observer;
            PlayRestoreSound();
            BeginRestoration();
        }

        /// <summary>the restoration plays 1.75× faster (same clip and final state; completion fires sooner).</summary>
        public const float AnimationSpeed = 1.75f;
        private AudioSource restoreAudio;
        private Coroutine restoreFade;
        private float restoreVolume = 1f;

        private void BeginRestoration()
        {
            // Once placed, guidance has reached its destination; avoid its short reset loop above the socket.
            GetComponentInParent<TowerFloor>()?.GemGuidance?.Stop();
            state = SanctuaryState.Restoring;
            socketGem.SetActive(true);
            animator.speed = AnimationSpeed;
            animator.SetTrigger(RestoreTrigger);
        }

        /// <summary>Called by the Animation Event at the end of "Sanctuary_Restore".</summary>
        public void OnRestorationComplete()
        {
            if (state != SanctuaryState.Restoring) return;
            state = SanctuaryState.Restored;
            // The long restoration sound would outlast the faster animation: let it fade under the recovery chime.
            if (restoreAudio != null && restoreAudio.isPlaying) restoreFade = StartCoroutine(FadeRestoreSound(.9f));
            PlayRecoveryEffect();
            onRestored.Invoke();
            GameSession.Active?.Recover(this,true);
            GetComponentInParent<TowerFloor>()?.SectorGates?.Withdraw();
        }

        /// <summary>The calm effect that will later accompany full healing and the checkpoint.</summary>
        private void PlayRecoveryEffect()
        {
            if (recoveryEffect != null)
            {
                recoveryEffect.Play();
            }

            PlayOneShot(recoverySound);
            if (witness != null)
            {
                if (GameSession.Active == null) witness.Fader.Flash(recoveryFlashColor, 0.35f, 2.5f);
                if (GameSession.Active == null) witness.PromptUI.ShowToast("A calm warmth surrounds you · Sanctuary restored");
            }
        }

        public void RestoreInstant()
        {
            animator ??= GetComponent<Animator>();
            state = SanctuaryState.Restored;
            socketGem.SetActive(true);
            if (gameObject.activeInHierarchy) animator.Play(RestoredState, 0, 1f);
            GetComponentInParent<TowerFloor>()?.SectorGates?.SetWithdrawn(true);
        }

        public void ResetPreview()
        {
            animator ??= GetComponent<Animator>();
            StopAllCoroutines();
            restoreFade = null;
            if (restoreAudio != null) { restoreAudio.Stop(); restoreAudio.volume = restoreVolume; }
            witness = null;
            state = SanctuaryState.Dormant;
            socketGem.SetActive(false);
            if (gameObject.activeInHierarchy)
            {
                animator.ResetTrigger(RestoreTrigger);
                animator.Play(DormantState, 0, 0f);
            }
        }

        /// <summary>The insert/restoration sound on its own source (same settings as the effect source) so it can fade.</summary>
        private void PlayRestoreSound()
        {
            if (effectAudio == null || insertSound == null) return;
            if (restoreAudio == null)
            {
                restoreAudio = effectAudio.gameObject.AddComponent<AudioSource>();
                restoreAudio.playOnAwake = false; restoreAudio.loop = false;
                restoreAudio.outputAudioMixerGroup = effectAudio.outputAudioMixerGroup;
                restoreAudio.spatialBlend = effectAudio.spatialBlend; restoreAudio.rolloffMode = effectAudio.rolloffMode;
                restoreAudio.minDistance = effectAudio.minDistance; restoreAudio.maxDistance = effectAudio.maxDistance;
                restoreAudio.dopplerLevel = effectAudio.dopplerLevel; restoreAudio.spread = effectAudio.spread;
                restoreAudio.priority = effectAudio.priority;
            }
            if (restoreFade != null) { StopCoroutine(restoreFade); restoreFade = null; }
            restoreVolume = effectAudio.volume;
            restoreAudio.volume = restoreVolume;
            restoreAudio.clip = insertSound;
            restoreAudio.Play();
        }

        private System.Collections.IEnumerator FadeRestoreSound(float seconds)
        {
            for (float t = 0; t < seconds && restoreAudio != null; t += Time.deltaTime)
            {
                restoreAudio.volume = restoreVolume * (1 - t / seconds);
                yield return null;
            }
            if (restoreAudio != null) { restoreAudio.Stop(); restoreAudio.volume = restoreVolume; }
            restoreFade = null;
        }

        private void PlayOneShot(AudioClip clip)
        {
            if (effectAudio != null && clip != null)
            {
                effectAudio.PlayOneShot(clip);
            }
        }
    }
}
