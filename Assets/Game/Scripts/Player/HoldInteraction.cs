using UnityEngine;

namespace BeneathTheVeil.Player
{
    /// <summary>
    /// Press-and-hold confirmation, independent of input and UI so it can be reused and tested.
    /// A hold starts on a key press with a target and completes once, after <see cref="Duration"/>
    /// seconds, if the key stays held and the same target stays in view the whole time.
    /// Releasing the key or losing the target (looking away, walking out of reach) cancels it.
    /// Because a hold only starts on a new key press, keeping the key down never repeats the action.
    /// </summary>
    public sealed class HoldInteraction
    {
        public object Target { get; private set; }
        public int Slot { get; private set; }
        public float Duration { get; private set; }
        public float Elapsed { get; private set; }

        public bool IsHolding => Target != null;
        public float Progress => IsHolding && Duration > 0f ? Mathf.Clamp01(Elapsed / Duration) : 0f;

        public void Begin(object target, int slot, float duration)
        {
            Target = target;
            Slot = slot;
            Duration = Mathf.Max(0.01f, duration);
            Elapsed = 0f;
        }

        public void Cancel()
        {
            Target = null;
            Elapsed = 0f;
        }

        /// <summary>
        /// Advances the hold. Returns true exactly once, on the frame the hold completes, with the
        /// target that was confirmed; the hold is then cleared.
        /// </summary>
        public bool Tick(object lookedAt, bool keyHeld, float deltaTime, out object completed)
        {
            completed = null;
            if (!IsHolding)
            {
                return false;
            }

            if (!keyHeld || !ReferenceEquals(lookedAt, Target))
            {
                Cancel();
                return false;
            }

            Elapsed += deltaTime;
            if (Elapsed < Duration)
            {
                return false;
            }

            completed = Target;
            Cancel();
            return true;
        }
    }
}
