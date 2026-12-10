using System.Collections;
using BeneathTheVeil.Data;
using UnityEngine;

namespace BeneathTheVeil.Environment
{
    /// <summary>
    /// One of the six monuments on Floor 21. Dormant: cold stone. Illuminated: its crystal and
    /// engravings glow in its gemstone's colour with a light and slow motes. An illuminated
    /// monument only glows; it sends no energy to the centre until the final activation (the
    /// energy streams are switched on by the ascent Timeline).
    /// </summary>
    public class Monument : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private GemstoneDefinition gemstone;
        [Tooltip("Crystal and engraving renderers using the Magic Emissive shader.")]
        [SerializeField] private Renderer[] glowRenderers;
        [SerializeField] private Light glowLight;
        [SerializeField, Min(0f)] private float illuminatedLightIntensity = 4f;
        [SerializeField, Min(0f)] private float illuminatedEmission = 1.3f;
        [Tooltip("Faint emission while dormant, so the monument still reads in the dark.")]
        [SerializeField, Min(0f)] private float dormantEmission = 0.05f;
        [SerializeField, Min(0.05f)] private float fadeDuration = 2f;
        [SerializeField] private ParticleSystem idleMotes;
        [SerializeField] private ParticleSystem igniteBurst;
        [SerializeField] private AudioSource effectAudio;
        [SerializeField] private AudioClip igniteSound;

        private MaterialPropertyBlock block;
        private Coroutine fadeRoutine;
        private float glow;

        public GemstoneDefinition Gemstone => gemstone;
        /// <summary>The ignition sound (reused, lowered, for the Tower's Heart's magical surge).</summary>
        public AudioClip IgniteSound => igniteSound;
        public bool IsIlluminated { get; private set; }

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            ApplyGlow(0f);
        }

        public void SetIlluminated(bool illuminated, bool animate)
        {
            if (fadeRoutine != null)
            {
                StopCoroutine(fadeRoutine);
                fadeRoutine = null;
            }

            IsIlluminated = illuminated;
            if (illuminated && animate)
            {
                if (igniteBurst != null)
                {
                    igniteBurst.Play();
                }

                if (effectAudio != null && igniteSound != null)
                {
                    effectAudio.PlayOneShot(igniteSound);
                }
            }

            if (idleMotes != null)
            {
                if (illuminated)
                {
                    idleMotes.Play();
                }
                else
                {
                    idleMotes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }

            float target = illuminated ? 1f : 0f;
            if (animate && isActiveAndEnabled)
            {
                fadeRoutine = StartCoroutine(FadeRoutine(target));
            }
            else
            {
                ApplyGlow(target);
            }
        }

        /// <summary>Convenience for UnityEvents (e.g. Sanctuary.OnRestored).</summary>
        public void Illuminate() => SetIlluminated(true, true);

        private IEnumerator FadeRoutine(float target)
        {
            float start = glow;
            for (float t = 0f; t < fadeDuration; t += Time.deltaTime)
            {
                ApplyGlow(Mathf.SmoothStep(start, target, t / fadeDuration));
                yield return null;
            }

            ApplyGlow(target);
            fadeRoutine = null;
        }

        private void ApplyGlow(float amount)
        {
            glow = amount;
            block ??= new MaterialPropertyBlock();
            Color emission = gemstone.GlowColor * Mathf.Lerp(dormantEmission, illuminatedEmission, amount);
            foreach (Renderer glowRenderer in glowRenderers)
            {
                glowRenderer.GetPropertyBlock(block);
                block.SetColor(EmissionColorId, emission);
                glowRenderer.SetPropertyBlock(block);
            }

            glowLight.color = gemstone.BaseColor;
            glowLight.intensity = illuminatedLightIntensity * amount;
            glowLight.enabled = amount > 0.001f;
        }
    }
}
