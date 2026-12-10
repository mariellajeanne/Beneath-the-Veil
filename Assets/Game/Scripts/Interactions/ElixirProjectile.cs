using System;
using BeneathTheVeil.Environment;
using UnityEngine;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// A thrown Elixir of Truth. It follows a guided magical arc (quadratic Bézier) to the chosen
    /// target, so the throw never depends on strength or precision. It is a kinematic Rigidbody
    /// with a trigger collider: touching the target veil's collider counts as the impact
    /// (collision detection); reaching the end of the arc is a fallback impact.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ElixirProjectile : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float speed = 10f;
        [SerializeField, Min(0.1f)] private float minFlightTime = 0.7f;
        [SerializeField, Min(0.1f)] private float maxFlightTime = 1.6f;
        [Tooltip("Height of the arc above the straight line, in metres.")]
        [SerializeField, Min(0f)] private float arcHeight = 1.4f;
        [SerializeField] private AnimationCurve progressCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        [SerializeField] private Transform spinningVisual;
        [SerializeField] private float spinDegreesPerSecond = 540f;
        [Tooltip("Shatter effect spawned at the impact point (particles + sound, destroys itself).")]
        [SerializeField] private GameObject impactEffectPrefab;

        private Rigidbody body;
        private Vector3 start;
        private Vector3 control;
        private Vector3 end;
        private float duration;
        private float elapsed;
        private Collider targetCollider;
        private Action onImpact;
        private bool finished;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        public void Launch(Vector3 targetPoint, WisdomArea target, Action impactCallback)
        {
            start = transform.position;
            end = targetPoint;
            control = (start + end) * 0.5f + Vector3.up * arcHeight;
            duration = Mathf.Clamp(Vector3.Distance(start, end) / speed, minFlightTime, maxFlightTime);
            targetCollider = target != null ? target.VeilCollider : null;
            onImpact = impactCallback;
        }

        private void FixedUpdate()
        {
            if (finished || duration <= 0f)
            {
                return;
            }

            elapsed += Time.fixedDeltaTime;
            float t = progressCurve.Evaluate(Mathf.Clamp01(elapsed / duration));
            float u = 1f - t;
            body.MovePosition(u * u * start + 2f * u * t * control + t * t * end);
            if (elapsed >= duration)
            {
                Impact();
            }
        }

        private void Update()
        {
            if (spinningVisual != null)
            {
                spinningVisual.Rotate(spinDegreesPerSecond * Time.deltaTime, 0f, 0f, Space.Self);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == targetCollider)
            {
                Impact();
            }
        }

        private void Impact()
        {
            if (finished)
            {
                return;
            }

            finished = true;
            if (impactEffectPrefab != null)
            {
                GameObject effect = Instantiate(impactEffectPrefab, transform.position, Quaternion.LookRotation(start - end));
                Destroy(effect, 5f);
            }

            onImpact?.Invoke();
            Destroy(gameObject);
        }
    }
}
