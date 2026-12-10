using System.Collections;
using BeneathTheVeil.Data;
using TMPro;
using UnityEngine;

namespace BeneathTheVeil.Presentation
{
    /// <summary>
    /// Shows what the player knows about this floor's inscription: Unknown, Confirmed Light
    /// (truthful) or Confirmed Night (deceptive). Drives the inscription text, a crest symbol,
    /// engraved accents, the local light and nearby particles from three
    /// <see cref="KnowledgeVisualProfile"/> assets.
    ///
    /// It contains no deduction logic and no hidden truth data: something else (currently only
    /// the debug preview tools) decides which state to show.
    /// </summary>
    public class FloorKnowledgeView : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Profiles")]
        [SerializeField] private KnowledgeVisualProfile unknownProfile;
        [SerializeField] private KnowledgeVisualProfile lightProfile;
        [SerializeField] private KnowledgeVisualProfile nightProfile;

        [Header("Inscription")]
        [SerializeField] private TMP_Text inscriptionText;
        [SerializeField] private TMP_Text stateLabelText;
        [SerializeField] private InscriptionDistortion distortion;

        [Header("Accents")]
        [Tooltip("Renderers using the Magic Emissive shader whose emission follows the state (crest, engraved rings).")]
        [SerializeField] private Renderer[] accentRenderers;
        [SerializeField] private MeshFilter symbolFilter;
        [SerializeField] private Light accentLight;
        [SerializeField] private ParticleSystem ambientParticles;
        [SerializeField] private ParticleSystem revealBurst;
        [SerializeField] private AudioSource revealAudio;
        [Tooltip("Emission multiplier for the tablet slab's engraved border, kept low so the inscription stays comfortable to read.")]
        [SerializeField, Range(0f, 1f)] private float slabEmissionScale = .4f;
        private Transform plaqueIcon;

        private KnowledgeState currentState = KnowledgeState.Unknown;
        private MaterialPropertyBlock propertyBlock;
        private Coroutine revealRoutine;
        private Color currentAccent;
        // Final spec: read = slow drifting white motes (unread = none); identity = strong edge glow; floating icon only once identified.
        private bool unread;
        private Vector3 symbolBaseScale;
        private bool symbolScaled;
        public const float IdentifiedIconScale = 1.4f;
        public bool Unread => unread;
        public bool SymbolVisible => symbolFilter != null && symbolFilter.gameObject.activeSelf;

        /// <summary>Accent (edge glow and floating icon) per state: neutral grey, bright golden-yellow, vivid purple.</summary>
        public static Color AccentFor(KnowledgeState state) =>
            state == KnowledgeState.ConfirmedLight ? new Color(1f, .78f, .22f) * 3.2f
            : state == KnowledgeState.ConfirmedNight ? new Color(.66f, .2f, 1f) * 3.6f
            : new Color(.42f, .42f, .48f) * .8f;
        private static Color LightFor(KnowledgeState state, KnowledgeVisualProfile profile) =>
            state == KnowledgeState.ConfirmedLight ? new Color(1f, .82f, .45f) : state == KnowledgeState.ConfirmedNight ? new Color(.72f, .36f, 1f) : new Color(.78f, .78f, .86f);

        /// <summary>Whether the tablet still holds unread information (read tablets show slow white particles).</summary>
        public void SetUnread(bool value)
        {
            unread = value;
            ApplyParticles(GetProfile(currentState));
        }

        private void ApplySymbol()
        {
            if (symbolFilter == null) return;
            if (!symbolScaled) { symbolBaseScale = symbolFilter.transform.localScale; symbolScaled = true; }
            symbolFilter.transform.localScale = symbolBaseScale * IdentifiedIconScale;
            symbolFilter.gameObject.SetActive(currentState != KnowledgeState.Unknown);
        }

        public KnowledgeState CurrentState => currentState;

        private void Awake()
        {
            propertyBlock = new MaterialPropertyBlock();
        }

        private void Start()
        {
            ApplyInstant(GetProfile(currentState));
        }

        /// <summary>Changes the displayed knowledge. With <paramref name="animate"/> a short local reveal plays first.</summary>
        public void SetState(KnowledgeState state, bool animate) => SetState(state, animate, true);

        /// <summary>The identity's authored reveal sound (used by the on-screen identity revelation).</summary>
        public AudioClip RevealSoundFor(KnowledgeState state) => GetProfile(state) != null ? GetProfile(state).RevealSound : null;

        /// <summary>As <see cref="SetState(KnowledgeState,bool)"/>; <paramref name="playSound"/> false keeps the flare silent.</summary>
        public void SetState(KnowledgeState state, bool animate, bool playSound)
        {
            if (!animate && state == currentState && revealRoutine != null) return; // let a running reveal finish
            currentState = state;
            KnowledgeVisualProfile profile = GetProfile(state);
            if (revealRoutine != null)
            {
                StopCoroutine(revealRoutine);
                revealRoutine = null;
            }

            if (animate && isActiveAndEnabled)
            {
                revealRoutine = StartCoroutine(RevealRoutine(profile, playSound));
            }
            else
            {
                ApplyInstant(profile);
            }
        }

        private KnowledgeVisualProfile GetProfile(KnowledgeState state)
        {
            switch (state)
            {
                case KnowledgeState.ConfirmedLight: return lightProfile;
                case KnowledgeState.ConfirmedNight: return nightProfile;
                default: return unknownProfile;
            }
        }

        private void ApplyInstant(KnowledgeVisualProfile profile)
        {
            if (profile == null)
            {
                return;
            }

            propertyBlock ??= new MaterialPropertyBlock();
            inscriptionText.color = profile.InscriptionColor;
            if (stateLabelText != null) stateLabelText.color = profile.InscriptionColor;
            RefreshPlaque(profile);

            if (distortion != null)
            {
                distortion.Strength = profile.TextDistortion;
            }

            if (symbolFilter != null && profile.SymbolMesh != null)
            {
                symbolFilter.sharedMesh = profile.SymbolMesh;
            }
            ApplySymbol();

            SetAccentEmission(AccentFor(currentState));
            accentLight.color = LightFor(currentState, profile);
            SetLightIntensity(profile.LightIntensity);
            ApplyParticles(profile);
        }

        /// <summary>
        /// Brief local flash: light and engravings flare in the profile's reveal colour, a particle
        /// burst and a sound play, then everything settles into the persistent look.
        /// </summary>
        private IEnumerator RevealRoutine(KnowledgeVisualProfile profile, bool playSound = true)
        {
            if (revealBurst != null)
            {
                ParticleSystem.MainModule main = revealBurst.main;
                main.startColor = profile.ParticleColor;
                revealBurst.Play();
            }

            if (playSound && revealAudio != null && profile.RevealSound != null)
            {
                revealAudio.PlayOneShot(profile.RevealSound);
            }

            Color startAccent = currentAccent;
            Color startLight = accentLight.color;
            float duration = profile.RevealDuration;
            float flashEnd = duration * 0.35f;

            // Flare up: everything rushes toward the flash colour.
            for (float t = 0f; t < flashEnd; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / flashEnd);
                SetAccentEmission(Color.Lerp(startAccent, profile.RevealFlashColor, k));
                accentLight.color = Color.Lerp(startLight, ToLightColor(profile.RevealFlashColor), k);
                SetLightIntensity(Mathf.Lerp(accentLight.intensity, profile.RevealFlashIntensity, k));
                yield return null;
            }

            // At the peak the symbol, text and particles switch to the new state.
            ApplyParticles(profile);
            if (symbolFilter != null && profile.SymbolMesh != null)
            {
                symbolFilter.sharedMesh = profile.SymbolMesh;
            }
            ApplySymbol();

            RefreshPlaque(profile);

            if (distortion != null)
            {
                distortion.Strength = profile.TextDistortion;
            }

            // Settle into the persistent look.
            Color textStart = inscriptionText.color;
            float settle = duration - flashEnd;
            float peakIntensity = accentLight.intensity;
            for (float t = 0f; t < settle; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / settle);
                SetAccentEmission(Color.Lerp(profile.RevealFlashColor, AccentFor(currentState), k));
                accentLight.color = Color.Lerp(ToLightColor(profile.RevealFlashColor), LightFor(currentState, profile), k);
                SetLightIntensity(Mathf.Lerp(peakIntensity, profile.LightIntensity, k));
                inscriptionText.color = Color.Lerp(textStart, profile.InscriptionColor, k);
                if (stateLabelText != null)
                {
                    stateLabelText.color = inscriptionText.color;
                }

                yield return null;
            }

            ApplyInstant(profile);
            revealRoutine = null;
        }

        /// <summary>
        /// The status plaque under the inscription: the established identity with its Sun, Moon or
        /// Unknown mark centred as one group on the plaque's front face.
        /// </summary>
        private void RefreshPlaque(KnowledgeVisualProfile profile)
        {
            if (stateLabelText == null || profile == null) return;
            string label = currentState == KnowledgeState.ConfirmedLight ? "Light" : currentState == KnowledgeState.ConfirmedNight ? "Night" : "Unknown";
            stateLabelText.text = label;
            if (!Application.isPlaying) return;
            const float size = .05f, gap = .022f;
            Vector4 margin = stateLabelText.margin;
            stateLabelText.margin = new Vector4(size + gap, margin.y, 0f, margin.w);
            float width = stateLabelText.GetPreferredValues(label).x - (size + gap);
            if (plaqueIcon != null) { plaqueIcon.gameObject.SetActive(false); Destroy(plaqueIcon.gameObject); }
            var root = new GameObject("Plaque identity icon", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(stateLabelText.transform, false);
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(40f, 40f); rect.pivot = new Vector2(.5f, .5f);
            rect.localScale = Vector3.one * (size / 40f);
            rect.localPosition = new Vector3(-width * .5f - gap * .5f, 0f, -.002f);
            Color tint = currentState == KnowledgeState.ConfirmedLight ? new Color(1f, .86f, .55f)
                : currentState == KnowledgeState.ConfirmedNight ? new Color(.8f, .68f, 1f) : profile.InscriptionColor;
            if (currentState == KnowledgeState.Unknown)
                BeneathTheVeil.UI.InterfaceElements.Text("Unknown identity", rect, "?", 0, 0, 40, 40, 38, true, TextAlignmentOptions.Center).color = tint;
            else BeneathTheVeil.UI.InterfaceElements.Icon(rect, currentState == KnowledgeState.ConfirmedLight ? "sun" : "moon", 0, 0, 40, tint);
            plaqueIcon = root.transform;
        }

        /// <summary>HDR colours are fine for emission, but a light colour should stay within 0..1.</summary>
        private static Color ToLightColor(Color hdr)
        {
            float max = Mathf.Max(1f, hdr.maxColorComponent);
            return new Color(hdr.r / max, hdr.g / max, hdr.b / max, 1f);
        }

        private void SetAccentEmission(Color emission)
        {
            currentAccent = emission;
            if (accentRenderers == null)
            {
                return;
            }

            foreach (Renderer accent in accentRenderers)
            {
                if (accent == null)
                {
                    continue;
                }

                accent.GetPropertyBlock(propertyBlock);
                // The slab's accent submesh is its engraved border: identified floors glow strongly along that edge.
                float slab = currentState == KnowledgeState.Unknown ? slabEmissionScale : Mathf.Max(slabEmissionScale, .8f);
                propertyBlock.SetColor(EmissionColorId, accent.name == "Slab" ? emission * slab : emission);
                accent.SetPropertyBlock(propertyBlock);
            }
        }

        private void SetLightIntensity(float intensity)
        {
            accentLight.intensity = intensity;
            if (accentLight.TryGetComponent(out FlickerLight flicker))
            {
                flicker.SetBaseIntensity(intensity);
            }
        }

        private void ApplyParticles(KnowledgeVisualProfile profile)
        {
            if (ambientParticles == null)
            {
                return;
            }

            ParticleSystem.MainModule main = ambientParticles.main;
            ParticleSystem.EmissionModule emission = ambientParticles.emission;
            ParticleSystem.NoiseModule noise = ambientParticles.noise;
            // Read status: read status and identity are independent. Unread tablets show no
            // particles; once read, a few slow white motes drift around and above the tablet whatever its identity.
            main.startColor = new Color(1f, 1f, 1f, .55f);
            main.startSpeed = .1f;
            emission.rateOverTime = unread ? 0f : 5f;
            noise.enabled = !unread; noise.strength = .06f;
            if (unread) ambientParticles.Clear();
        }

        [ContextMenu("Preview/Unknown")]
        private void PreviewUnknown() => SetState(KnowledgeState.Unknown, Application.isPlaying);

        [ContextMenu("Preview/Confirmed Light")]
        private void PreviewLight() => SetState(KnowledgeState.ConfirmedLight, Application.isPlaying);

        [ContextMenu("Preview/Confirmed Night")]
        private void PreviewNight() => SetState(KnowledgeState.ConfirmedNight, Application.isPlaying);
    }
}
