using System.Collections;
using BeneathTheVeil.Player;
using BeneathTheVeil.Presentation;
using UnityEngine;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// UNUSED since the artifact mechanic was dropped: kept only as a reusable prefab
    /// (Prefabs/Interactables/ArtifactPedestal) and is not placed on any floor.
    /// Pedestal offering one complete (placeholder) artifact. Artifact families, statistics,
    /// prices and fusion rules are undecided, so this only previews the two visual moments:
    /// acquiring the artifact (it dissolves into motes that flow into the player) and fusing a
    /// duplicate into an existing one (a ghost copy spirals in and merges with a burst).
    /// </summary>
    public class ArtifactPedestal : Interactable
    {
        [SerializeField] private Transform artifact;
        [SerializeField] private Floater artifactFloater;
        [SerializeField] private ParticleAttractor acquireEffectPrefab;
        [SerializeField] private ParticleSystem fusionBurst;
        [SerializeField] private AudioSource effectAudio;
        [SerializeField] private AudioClip acquireSound;
        [SerializeField] private AudioClip fuseSound;
        [SerializeField, Min(0.1f)] private float acquireDuration = 0.9f;
        [SerializeField, Min(0.1f)] private float fusionDuration = 1.4f;
        [SerializeField] private string secondaryPrompt = "Preview fusion";

        private Vector3 artifactScale;
        private bool acquired;
        private bool busy;

        private void Awake()
        {
            artifactScale = artifact.localScale;
        }

        public override bool CanInteract(PlayerInteractor interactor) => base.CanInteract(interactor) && !acquired && !busy;

        public override string GetSecondaryPrompt(PlayerInteractor interactor) => secondaryPrompt;

        public override void Interact(PlayerInteractor interactor) => PreviewAcquire(interactor.ViewCamera.transform);

        public override void InteractSecondary(PlayerInteractor interactor) => PreviewFusion();

        public void PreviewAcquire(Transform receiver)
        {
            if (!acquired && !busy)
            {
                StartCoroutine(AcquireRoutine(receiver));
            }
        }

        public void PreviewFusion()
        {
            if (!acquired && !busy)
            {
                StartCoroutine(FusionRoutine());
            }
        }

        public void ResetPreview()
        {
            StopAllCoroutines();
            busy = false;
            acquired = false;
            artifact.gameObject.SetActive(true);
            artifact.localScale = artifactScale;
            artifactFloater.enabled = true;
        }

        private IEnumerator AcquireRoutine(Transform receiver)
        {
            busy = true;
            PlayOneShot(acquireSound);
            if (acquireEffectPrefab != null)
            {
                ParticleAttractor motes = Instantiate(acquireEffectPrefab, artifact.position, Quaternion.identity);
                motes.Target = receiver;
                Destroy(motes.gameObject, 5f);
            }

            for (float t = 0f; t < acquireDuration; t += Time.deltaTime)
            {
                artifact.localScale = artifactScale * (1f - Mathf.SmoothStep(0f, 1f, t / acquireDuration));
                yield return null;
            }

            artifact.gameObject.SetActive(false);
            acquired = true;
            busy = false;
        }

        private IEnumerator FusionRoutine()
        {
            busy = true;
            artifactFloater.enabled = false;
            Transform ghost = Instantiate(artifact, artifact.parent);
            ghost.name = "FusionGhost";
            Vector3 home = artifact.localPosition;
            PlayOneShot(fuseSound);

            // The duplicate spirals down into the existing artifact.
            for (float t = 0f; t < fusionDuration; t += Time.deltaTime)
            {
                float k = t / fusionDuration;
                float angle = k * Mathf.PI * 3f;
                float radius = Mathf.Lerp(0.6f, 0f, k);
                ghost.localPosition = home + new Vector3(Mathf.Cos(angle) * radius, Mathf.Lerp(0.9f, 0f, k * k), Mathf.Sin(angle) * radius);
                ghost.localScale = artifactScale * Mathf.Lerp(0.8f, 1f, k);
                yield return null;
            }

            Destroy(ghost.gameObject);
            if (fusionBurst != null)
            {
                fusionBurst.Play();
            }

            // A short swell marks the merge.
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                artifact.localScale = artifactScale * (1f + Mathf.Sin(t / 0.5f * Mathf.PI) * 0.25f);
                yield return null;
            }

            artifact.localScale = artifactScale;
            artifactFloater.enabled = true;
            busy = false;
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
