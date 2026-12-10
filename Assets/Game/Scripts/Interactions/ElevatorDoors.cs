using BeneathTheVeil.Player;
using UnityEngine;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// Sliding elevator doors that open while the player is inside the trigger zone around the
    /// elevator. The motion is the transition between the "Closed" and "Open" Animator states
    /// (edit the transition duration in the Elevator Animator Controller to change its speed).
    /// Elevator travel itself is future gameplay; for now the debug tools move the player.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class ElevatorDoors : MonoBehaviour
    {
        private static readonly int IsOpenParameter = Animator.StringToHash("IsOpen");

        [SerializeField] private AudioSource effectAudio;
        [SerializeField] private AudioClip moveSound;
        [Tooltip("Relative level of the door slide within the effects group.")]
        [SerializeField, Range(0f, 1f)] private float moveVolume = .38f;

        private Animator animator;
        private int occupants;

        public bool IsOpen { get; private set; }
        public bool TravelLocked { get; set; }

        private void Awake()
        {
            animator = GetComponent<Animator>();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<FirstPersonController>() == null)
            {
                return;
            }

            occupants++;
            if (!TravelLocked) SetOpen(true);
        }

        private void OnTriggerExit(Collider other)
        {
            if (other.GetComponentInParent<FirstPersonController>() == null)
            {
                return;
            }

            occupants = Mathf.Max(0, occupants - 1);
            if (occupants == 0 && !TravelLocked)
            {
                SetOpen(false);
            }
        }

        public void SetOpen(bool open)
        {
            if (open == IsOpen)
            {
                return;
            }

            IsOpen = open;
            animator.SetBool(IsOpenParameter, open);
            if (effectAudio != null && moveSound != null)
            {
                effectAudio.PlayOneShot(moveSound, moveVolume);
            }
        }
    }
}
