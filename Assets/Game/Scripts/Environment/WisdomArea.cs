using System.Collections;
using System.Collections.Generic;
using BeneathTheVeil.Presentation;
using UnityEngine;
using UnityEngine.Events;

namespace BeneathTheVeil.Environment
{
    /// <summary>
    /// The concealed Wisdom sector opposite the elevator on every ordinary floor. A curved iridescent
    /// veil closes its shaft edge (its side entrances are closed by <see cref="SectorGates"/>). While
    /// veiled, everything inside (sanctuary or empty niche, plus their lights) stays switched off and
    /// the sector's own railing is hidden, so no unrevealed area can leak what it hides.
    ///
    /// Reveal() dissolves the veil (Shader Graph "Dissolve" property driven by a curve), switches on the
    /// revealed content and grows the sector railing into place; with an absorber it also sends
    /// "wisdom" particles to the player, as for a remote elixir throw. GameSession clears the gates of
    /// empty sectors; sanctuary gates remain closed until their gemstone is collected.
    /// An invisible barrier along the shaft edge (part of the floor) stays active in every state.
    /// </summary>
    public class WisdomArea : MonoBehaviour
    {
        private static readonly List<WisdomArea> ActiveAreas = new List<WisdomArea>();
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int HighlightId = Shader.PropertyToID("_Highlight");

        private enum VeilState { Veiled, Dissolving, Revealed }

        [SerializeField] private TowerFloor floor;

        [Header("Veil")]
        [SerializeField] private Renderer veilRenderer;
        [Tooltip("Collider used for elixir targeting; disabled once revealed.")]
        [SerializeField] private Collider veilCollider;
        [Tooltip("Points on the veil used for aiming and line-of-sight checks.")]
        [SerializeField] private Transform[] targetPoints;
        [SerializeField] private GameObject highlightMarker;
        [SerializeField, Min(0.1f)] private float highlightFadeSpeed = 5f;

        [Header("Reveal")]
        [Tooltip("Content that must stay hidden until reveal (lights, particles, audio of the area behind the veil).")]
        [SerializeField] private GameObject revealedContent;
        [SerializeField, Min(0.1f)] private float dissolveDuration = 2.6f;
        [SerializeField] private AnimationCurve dissolveCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] private ParticleSystem veilSparkles;
        [SerializeField] private ParticleSystem dissolveBurst;
        [SerializeField] private AudioSource veilHum;
        [SerializeField] private AudioSource effectAudio;
        [SerializeField] private AudioClip dissolveSound;
        [Tooltip("Particles that fly to the player after a remote reveal (absorbed wisdom).")]
        [SerializeField] private ParticleAttractor wisdomAbsorptionPrefab;
        [SerializeField] private AudioClip absorbSound;

        [Header("Sector railing")]
        [Tooltip("Railing segments along the sector's shaft edge: hidden while veiled, they grow into place on reveal.")]
        [SerializeField] private Transform[] sectorRailSegments = new Transform[0];
        [SerializeField, Min(0f)] private float railStartDelay = 0.9f;
        [SerializeField, Min(0.05f)] private float railGrowDuration = 0.8f;
        [Tooltip("Delay between segment pairs; the railing closes from both pillars towards the middle.")]
        [SerializeField, Min(0f)] private float railStagger = 0.3f;
        [SerializeField] private ParticleSystem railSparks;

        [Header("Events")]
        [SerializeField] private UnityEvent onRevealed;

        private VeilState state = VeilState.Veiled;
        private MaterialPropertyBlock block;
        private float highlight;
        private float highlightTarget;

        /// <summary>Every enabled Wisdom Area (used by elixir targeting instead of a scene search).</summary>
        public static IReadOnlyList<WisdomArea> All => ActiveAreas;

        public int FloorNumber => floor != null ? floor.FloorNumber : 0;
        public TowerFloor Floor => floor;
        public bool IsRevealed => state != VeilState.Veiled;
        public bool IsTargetable => state == VeilState.Veiled && isActiveAndEnabled;
        public IReadOnlyList<Transform> TargetPoints => targetPoints;
        public Vector3 CenterPoint => targetPoints != null && targetPoints.Length > 0 ? targetPoints[0].position : transform.position;
        public UnityEvent OnRevealed => onRevealed;
        /// <summary>Raised as the veil starts to dissolve, while it still hides the area behind it.</summary>
        public event System.Action<WisdomArea> RevealStarted;
        public Collider VeilCollider => veilCollider;

        /// <summary>True once every sector railing segment stands at full height.</summary>
        public bool IsRailingComplete
        {
            get
            {
                foreach (Transform segment in sectorRailSegments)
                {
                    if (segment != null && (!segment.gameObject.activeSelf || segment.localScale.y < 0.999f)) return false;
                }

                return true;
            }
        }

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            ApplyVeiledState();
        }

        private void OnEnable() => ActiveAreas.Add(this);

        private void OnDisable() => ActiveAreas.Remove(this);

        private void Update()
        {
            if (Mathf.Approximately(highlight, highlightTarget))
            {
                return;
            }

            highlight = Mathf.MoveTowards(highlight, highlightTarget, highlightFadeSpeed * Time.deltaTime);
            SetVeilFloat(HighlightId, highlight);
        }

        /// <summary>The elixir-aim highlight (ElixirTargeting).</summary>
        public void SetHighlighted(bool highlighted)
        {
            aimHighlighted = highlighted;
            ApplyHighlight();
        }

        /// <summary>
        /// the guided tutorial's highlight of this veil: the same effect as aiming an elixir at it, shown
        /// without an elixir. Both requests feed one highlight, so moving between them never doubles or flickers it.
        /// </summary>
        public void SetGuideHighlighted(bool highlighted)
        {
            if (guideHighlighted == highlighted) return;
            guideHighlighted = highlighted;
            ApplyHighlight();
        }

        public bool GuideHighlighted => guideHighlighted;
        /// <summary>The veil's own surface (the tutorial's golden outline traces only this).</summary>
        public Renderer VeilRenderer => veilRenderer;
        /// <summary>The veil's own sparkles, hum and dissolve sound (reused by the tower seal).</summary>
        public ParticleSystem VeilSparkles => veilSparkles;
        public AudioSource VeilHum => veilHum;
        public AudioClip DissolveSound => dissolveSound;
        public bool HighlightShown => highlightTarget > 0f;
        public float HighlightAmount => highlight;

        private bool aimHighlighted, guideHighlighted;

        private void ApplyHighlight()
        {
            bool on = (aimHighlighted || guideHighlighted) && state == VeilState.Veiled;
            highlightTarget = on ? 1f : 0f;
            if (highlightMarker != null)
            {
                highlightMarker.SetActive(on);
            }
        }

        /// <summary>Dissolves the veil. If <paramref name="absorber"/> is given, wisdom particles fly to it afterwards.</summary>
        public void Reveal(Transform absorber = null)
        {
            if (state != VeilState.Veiled)
            {
                return;
            }

            StartCoroutine(DissolveRoutine(absorber));
        }

        /// <summary>Parameterless version for UnityEvents, e.g. the chest's "opened" event (local reveal).</summary>
        public void RevealLocal() => Reveal(null);

        /// <summary>Shows the revealed state immediately (debug / future checkpoint restore).</summary>
        public void RevealInstant()
        {
            StopAllCoroutines();
            state = VeilState.Revealed;
            SetHighlighted(false);
            SetVeilFloat(DissolveId, 1f);
            SetRailing(true);
            FinishReveal();
        }

        /// <summary>Restores the veil (preview tools only).</summary>
        public void ResetPreview()
        {
            StopAllCoroutines();
            if (dissolveBurst != null) dissolveBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (railSparks != null) railSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            state = VeilState.Veiled;
            ApplyVeiledState();
        }

        private IEnumerator DissolveRoutine(Transform absorber)
        {
            state = VeilState.Dissolving;
            SetHighlighted(false);
            RevealStarted?.Invoke(this);
            if (dissolveBurst != null)
            {
                dissolveBurst.Play();
            }

            if (effectAudio != null && dissolveSound != null)
            {
                effectAudio.PlayOneShot(dissolveSound);
            }

            // Content behind the veil becomes visible as the veil thins out.
            if (revealedContent != null)
            {
                revealedContent.SetActive(true);
            }

            StartCoroutine(RailRoutine());

            for (float t = 0f; t < dissolveDuration; t += Time.deltaTime)
            {
                SetVeilFloat(DissolveId, dissolveCurve.Evaluate(t / dissolveDuration));
                if (veilHum != null)
                {
                    veilHum.volume = 1f - t / dissolveDuration;
                }

                yield return null;
            }

            state = VeilState.Revealed;
            FinishReveal();

            if (absorber != null && wisdomAbsorptionPrefab != null)
            {
                SpawnAbsorption(absorber);
            }
        }

        private IEnumerator RailRoutine()
        {
            yield return new WaitForSeconds(railStartDelay);
            if (railSparks != null)
            {
                railSparks.Play();
            }

            int count = sectorRailSegments.Length;
            for (int step = 0; step < (count + 1) / 2; step++)
            {
                StartCoroutine(GrowSegment(sectorRailSegments[step]));
                if (count - 1 - step != step)
                {
                    StartCoroutine(GrowSegment(sectorRailSegments[count - 1 - step]));
                }

                yield return new WaitForSeconds(railStagger);
            }
        }

        private IEnumerator GrowSegment(Transform segment)
        {
            if (segment == null)
            {
                yield break;
            }

            segment.gameObject.SetActive(true);
            for (float t = 0f; t < railGrowDuration; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / railGrowDuration);
                segment.localScale = new Vector3(1f, Mathf.Max(0.01f, k), 1f);
                yield return null;
            }

            segment.localScale = Vector3.one;
        }

        private void SetRailing(bool visible)
        {
            foreach (Transform segment in sectorRailSegments)
            {
                if (segment == null) continue;
                segment.localScale = visible ? Vector3.one : new Vector3(1f, 0.01f, 1f);
                segment.gameObject.SetActive(visible);
            }
        }

        private void SpawnAbsorption(Transform absorber)
            => PlayKnowledgeAbsorption(CenterPoint,absorber);

        public void PlayKnowledgeAbsorption(Vector3 origin, Transform absorber)
        {
            if(wisdomAbsorptionPrefab==null) return;
            ParticleAttractor absorption = Instantiate(wisdomAbsorptionPrefab, origin, Quaternion.identity);
            absorption.Target = absorber;
            if (effectAudio != null && absorbSound != null)
            {
                effectAudio.PlayOneShot(absorbSound);
            }

            Destroy(absorption.gameObject, 6f);
        }

        private void FinishReveal()
        {
            veilRenderer.enabled = false;
            veilCollider.enabled = false;
            if (veilSparkles != null)
            {
                veilSparkles.Stop();
            }

            if (veilHum != null)
            {
                veilHum.Stop();
            }

            if (revealedContent != null)
            {
                revealedContent.SetActive(true);
            }

            onRevealed.Invoke();
        }

        private void ApplyVeiledState()
        {
            highlight = highlightTarget = 0f;
            aimHighlighted = false;
            veilRenderer.enabled = true;
            veilCollider.enabled = true;
            SetVeilFloat(DissolveId, 0f);
            SetVeilFloat(HighlightId, 0f);
            if (highlightMarker != null)
            {
                highlightMarker.SetActive(false);
            }

            if (revealedContent != null)
            {
                revealedContent.SetActive(false);
            }

            SetRailing(false);

            if (veilSparkles != null)
            {
                veilSparkles.Play();
            }

            if (veilHum != null)
            {
                veilHum.volume = 1f;
                if (!veilHum.isPlaying && veilHum.isActiveAndEnabled)
                {
                    veilHum.Play();
                }
            }
        }

        private void SetVeilFloat(int id, float value)
        {
            block ??= new MaterialPropertyBlock();
            veilRenderer.GetPropertyBlock(block);
            block.SetFloat(id, value);
            veilRenderer.SetPropertyBlock(block);
        }
    }
}
