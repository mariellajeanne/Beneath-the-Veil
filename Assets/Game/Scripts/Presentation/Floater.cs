using UnityEngine;

namespace BeneathTheVeil.Presentation
{
    /// <summary>Gentle idle bobbing and spinning for gems, artifacts and floating debris.</summary>
    public class Floater : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float bobHeight = 0.05f;
        [SerializeField, Min(0f)] private float bobSpeed = 1.2f;
        [Tooltip("Degrees per second around the local up axis.")]
        [SerializeField] private float spinSpeed = 20f;

        private Vector3 restPosition;
        private float phase;

        private void OnEnable()
        {
            restPosition = transform.localPosition;
            phase = Random.value * Mathf.PI * 2f;
        }

        private void OnDisable()
        {
            transform.localPosition = restPosition;
        }

        private void Update()
        {
            transform.localPosition = restPosition + Vector3.up * (Mathf.Sin(Time.time * bobSpeed + phase) * bobHeight);
            transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);
        }

        /// <summary>Re-reads the current local position as the resting point (after the object was moved).</summary>
        public void Recenter()
        {
            restPosition = transform.localPosition;
        }
    }
}
