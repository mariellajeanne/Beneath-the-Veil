using UnityEngine;

namespace BeneathTheVeil.Presentation
{
    /// <summary>Fades a short-lived flash light (e.g. a shattering elixir) from its start intensity to zero.</summary>
    [RequireComponent(typeof(Light))]
    public class LightFade : MonoBehaviour
    {
        [SerializeField, Min(0.05f)] private float duration = 0.6f;
        [SerializeField] private AnimationCurve intensityOverTime = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

        private Light fadingLight;
        private float startIntensity;
        private float elapsed;

        private void Awake()
        {
            fadingLight = GetComponent<Light>();
            startIntensity = fadingLight.intensity;
        }

        private void OnEnable()
        {
            elapsed = 0f;
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            fadingLight.intensity = startIntensity * intensityOverTime.Evaluate(Mathf.Clamp01(elapsed / duration));
            if (elapsed >= duration)
            {
                fadingLight.enabled = false;
                enabled = false;
            }
        }
    }
}
