using System;
using System.Collections;
using BeneathTheVeil.Data;
using BeneathTheVeil.Player;
using BeneathTheVeil.Presentation;
using UnityEngine;
using UnityEngine.Events;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// A gemstone resting inside a chest. It rises and glows when the chest opens, can be taken
    /// (it then floats beside the player's view) and later flies into its sanctuary's socket.
    /// The short flights are scripted because their end points are dynamic (the moving player).
    /// </summary>
    public class Gemstone : Interactable
    {
        private enum GemState { Hidden, Rising, Revealed, Carried, Placed }

        [SerializeField] private GemstoneDefinition definition;
        [SerializeField] private Collider pickupCollider;
        [SerializeField] private Light glowLight;
        [SerializeField] private ParticleSystem sparkles;
        [SerializeField] private Floater floater;
        [SerializeField] private AudioSource effectAudio;
        [SerializeField] private AudioClip revealSound;
        [SerializeField] private AudioClip collectSound;

        [Header("Motion")]
        [SerializeField] private Vector3 revealOffset = new Vector3(0f, 0.6f, 0f);
        [SerializeField, Min(0.1f)] private float riseDuration = 1.4f;
        [SerializeField, Min(0.1f)] private float flightDuration = 0.9f;
        [SerializeField] private AnimationCurve motionCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField, Min(0f)] private float glowIntensity = 2.5f;

        [Header("Events")]
        [Tooltip("Raised when the player takes the gem; passes the gem's transform (e.g. to start the guidance wisp).")]
        [SerializeField] private UnityEvent<Transform> onCollected;

        private GemState state = GemState.Hidden;
        private Transform homeParent;
        private Vector3 homeLocalPosition;
        private Quaternion homeLocalRotation;

        public GemstoneDefinition Definition => definition;
        public bool IsRevealed => state == GemState.Revealed;
        public bool IsCollected => state == GemState.Carried || state == GemState.Placed;

        private void Awake()
        {
            homeParent = transform.parent;
            homeLocalPosition = transform.localPosition;
            homeLocalRotation = transform.localRotation;
            ApplyHidden();
        }

        public override bool CanInteract(PlayerInteractor interactor) => base.CanInteract(interactor) && state == GemState.Revealed;

        public override string GetPrimaryPrompt(PlayerInteractor interactor) => $"Take the {definition.DisplayName}";

        public override void Interact(PlayerInteractor interactor) => Collect(interactor.GemCarrier);

        /// <summary>taking the gemstone is a single press.</summary>
        public override float GetPrimaryHoldDuration(PlayerInteractor interactor) => 0f;

        /// <summary>Rises out of the open chest and starts to glow.</summary>
        public void Reveal()
        {
            if (state != GemState.Hidden)
            {
                return;
            }

            state = GemState.Rising;
            glowLight.enabled = true;
            sparkles.Play();
            PlayOneShot(revealSound);
            StartCoroutine(MoveLocal(homeLocalPosition, homeLocalPosition + revealOffset, riseDuration, () =>
            {
                state = GemState.Revealed;
                pickupCollider.enabled = true;
                floater.enabled = true;
            }));
        }

        public void Collect(PlayerGemCarrier carrier)
        {
            if (state != GemState.Revealed || carrier.Carried != null)
            {
                return;
            }

            state = GemState.Carried;
            pickupCollider.enabled = false;
            floater.enabled = false;
            carrier.Carry(this);
            PlayOneShot(collectSound);
            FlyTo(carrier.Anchor, () => floater.enabled = true);
            onCollected.Invoke(transform);
            BeneathTheVeil.Environment.GameSession.Active?.GemCollected(this);
        }

        public void RestoreState(bool collected)
        {
            ResetPreview();
            state = collected ? GemState.Placed : GemState.Revealed;
            if (collected) { gameObject.SetActive(false); return; }
            transform.localPosition = homeLocalPosition + revealOffset;
            pickupCollider.enabled = true;
            glowLight.enabled = true;
            sparkles.Play();
            floater.Recenter();
            floater.enabled = true;
        }

        public void RestoreCarried(PlayerGemCarrier carrier)
        {
            gameObject.SetActive(true);
            state = GemState.Carried;
            transform.SetParent(carrier.Anchor, false);
            transform.localPosition = Vector3.zero;
            pickupCollider.enabled = false;
            carrier.Carry(this);
            floater.Recenter();
            floater.enabled = true;
        }

        /// <summary>Flies along a short arc to <paramref name="destination"/> and parents itself to it.</summary>
        public void FlyTo(Transform destination, Action onArrived)
        {
            StopAllCoroutines();
            floater.enabled = false;
            StartCoroutine(FlightRoutine(destination, onArrived));
        }

        private IEnumerator FlightRoutine(Transform destination, Action onArrived)
        {
            transform.SetParent(null, true);
            Vector3 start = transform.position;
            for (float t = 0f; t < flightDuration; t += Time.deltaTime)
            {
                float k = motionCurve.Evaluate(t / flightDuration);
                Vector3 end = destination.position;
                Vector3 arcTop = (start + end) * 0.5f + Vector3.up * 0.6f;
                transform.position = QuadraticBezier(start, arcTop, end, k);
                yield return null;
            }

            transform.SetParent(destination, false);
            transform.localPosition = Vector3.zero;
            if (destination != null && state == GemState.Carried)
            {
                floater.Recenter();
            }

            onArrived?.Invoke();
        }

        /// <summary>Back into the closed chest (preview tools only).</summary>
        public void ResetPreview()
        {
            StopAllCoroutines();
            gameObject.SetActive(true);
            transform.SetParent(homeParent, false);
            transform.localPosition = homeLocalPosition;
            transform.localRotation = homeLocalRotation;
            ApplyHidden();
        }

        private void ApplyHidden()
        {
            state = GemState.Hidden;
            pickupCollider.enabled = false;
            floater.enabled = false;
            glowLight.enabled = false;
            glowLight.intensity = glowIntensity;
            sparkles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private IEnumerator MoveLocal(Vector3 from, Vector3 to, float duration, Action onDone)
        {
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                transform.localPosition = Vector3.LerpUnclamped(from, to, motionCurve.Evaluate(t / duration));
                yield return null;
            }

            transform.localPosition = to;
            onDone?.Invoke();
        }

        private static Vector3 QuadraticBezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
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
