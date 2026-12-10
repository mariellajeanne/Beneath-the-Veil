using UnityEngine;

namespace BeneathTheVeil.Presentation
{
    /// <summary>Soft candle-like flicker using Perlin noise (no harsh random jumps).</summary>
    [RequireComponent(typeof(Light))]
    public class FlickerLight : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] private float flickerAmount = 0.2f;
        [SerializeField, Min(0f)] private float flickerSpeed = 3f;

        private Light targetLight;
        private float baseIntensity;
        private float seed;

        private void Awake()
        {
            targetLight = GetComponent<Light>();
            baseIntensity = targetLight.intensity;
            seed = Random.value * 100f;
        }

        /// <summary>Call when another script changes the light's resting intensity.</summary>
        public void SetBaseIntensity(float intensity)
        {
            baseIntensity = intensity;
        }

        private void Update()
        {
            float noise = Mathf.PerlinNoise(seed, Time.time * flickerSpeed);
            targetLight.intensity = baseIntensity * (1f - flickerAmount + noise * flickerAmount * 2f);
        }
    }
}
