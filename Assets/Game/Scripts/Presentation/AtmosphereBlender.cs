using UnityEngine;
using UnityEngine.Rendering;

namespace BeneathTheVeil.Presentation
{
    /// <summary>
    /// Blends the whole tower's atmosphere from the nightmare look (deep purple fog and
    /// ambient light) through pink and orange to luminous gold. The single
    /// <see cref="awakening"/> value is animated by the FinalAscent Timeline, so the
    /// transition is edited as a curve in the Timeline window; the colours are Gradients
    /// editable in the Inspector.
    /// </summary>
    [ExecuteAlways]
    public class AtmosphereBlender : MonoBehaviour
    {
        [Tooltip("0 = nightmare (normal play), 1 = awakening. Animated by the ascent Timeline.")]
        [SerializeField, Range(0f, 1f)] private float awakening;

        [Header("Fog")]
        [SerializeField] private Gradient fogColor = new Gradient();
        [SerializeField, Min(0f)] private float nightmareFogDensity = 0.035f;
        [SerializeField, Min(0f)] private float awakenedFogDensity = 0.008f;

        [Header("Ambient light (trilight)")]
        [SerializeField] private Gradient ambientSkyColor = new Gradient();
        [SerializeField, Range(0f, 1f)] private float equatorFactor = 0.6f;
        [SerializeField, Range(0f, 1f)] private float groundFactor = 0.3f;
        [SerializeField, Range(1f, 3f)] private float ambientGain = 1.5f;

        [Header("Post-processing and light from above")]
        [Tooltip("Volume with the bright, warm awakening grade; its weight follows the blend.")]
        [SerializeField] private Volume awakeningVolume;
        [SerializeField] private AnimationCurve volumeWeight = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] private Light lightFromAbove;
        [SerializeField, Min(0f)] private float lightFromAboveNightmare = 2f;
        [SerializeField, Min(0f)] private float lightFromAboveAwakened = 40f;

        [Header("Luminous fog above the tower")]
        [Tooltip("Bright haze layers above the crown that the ascent rises into; hidden during normal play.")]
        [SerializeField] private GameObject luminousVeil;
        [SerializeField, Range(0f, 1f)] private float luminousVeilThreshold = 0.02f;

        [Header("Boundless sky")]
        [Tooltip("Golden light the whole sky becomes as the ascent clears the crown (HDR, so it blooms).")]
        [SerializeField, ColorUsage(false, true)] private Color awakenedSky = new Color(1.45f, 1.18f, 0.62f);
        [Tooltip("Awakening range over which camera backgrounds turn from the tower's darkness to light.")]
        [SerializeField] private Vector2 skyRange = new Vector2(0.15f, 0.85f);

        private float appliedValue = -1f;
        private readonly System.Collections.Generic.Dictionary<Camera, Color> skyOriginals = new System.Collections.Generic.Dictionary<Camera, Color>();

        public float Awakening
        {
            get => awakening;
            set => awakening = Mathf.Clamp01(value);
        }

        private void OnEnable()
        {
            appliedValue = -1f;
        }

        private void LateUpdate()
        {
            if (!Mathf.Approximately(appliedValue, awakening))
            {
                Apply();
            }
        }

        private void OnValidate()
        {
            appliedValue = -1f;
        }

        /// <summary>Applies the current blend immediately (also used by the editor tools before saving a scene).</summary>
        [ContextMenu("Apply Now")]
        public void ApplyNow() => Apply();

        private void Apply()
        {
            appliedValue = awakening;
            RenderSettings.fogColor = fogColor.Evaluate(awakening);
            RenderSettings.fogDensity = Mathf.Lerp(nightmareFogDensity, awakenedFogDensity, awakening);

            Color sky = ambientSkyColor.Evaluate(awakening) * Mathf.Lerp(ambientGain,1f,awakening);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = sky * Mathf.Max(.8f,equatorFactor);
            RenderSettings.ambientGroundColor = sky * Mathf.Max(.6f,groundFactor);
            DynamicGI.UpdateEnvironment();

            if (awakeningVolume != null)
            {
                awakeningVolume.weight = volumeWeight.Evaluate(awakening);
            }

            if (lightFromAbove != null)
            {
                lightFromAbove.intensity = Mathf.Lerp(lightFromAboveNightmare, lightFromAboveAwakened, awakening * awakening);
            }

            ApplySky();

            if (luminousVeil != null && luminousVeil.activeSelf != awakening > luminousVeilThreshold)
            {
                luminousVeil.SetActive(awakening > luminousVeilThreshold);
            }
        }

        /// <summary>
        /// The visible sky is each camera's solid background, which fog does not tint. During the ascent it
        /// follows the fog colour and warms into luminous gold, so sky and fogged distance become one
        /// boundless light instead of a fog layer floating in a dark purple void. At 0 (normal play,
        /// Floor 21 before the lift) the original backgrounds are restored exactly. Play mode only.
        /// </summary>
        private void ApplySky()
        {
            if (!Application.isPlaying) return;
            float s = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(skyRange.x, skyRange.y, awakening));
            if (s <= 0f)
            {
                foreach (var pair in skyOriginals) if (pair.Key != null) pair.Key.backgroundColor = pair.Value;
                skyOriginals.Clear();
                return;
            }
            Color fog = fogColor.Evaluate(awakening);
            Color light = Color.Lerp(fog, awakenedSky, Mathf.SmoothStep(0f, 1f, s));
            foreach (Camera camera in Camera.allCameras)
            {
                if (camera.clearFlags != CameraClearFlags.SolidColor || camera.targetTexture != null) continue;
                if (!skyOriginals.ContainsKey(camera)) skyOriginals[camera] = camera.backgroundColor;
                camera.backgroundColor = Color.Lerp(skyOriginals[camera], light, s);
            }
        }
    }
}
