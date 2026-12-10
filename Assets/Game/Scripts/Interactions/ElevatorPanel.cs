using BeneathTheVeil.Environment;
using UnityEngine;
using TMPro;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// Control panel inside an elevator cab: three destination buttons with two-digit floor numbers.
    /// The scene builder calls <see cref="Configure"/> with the floor's three graph destinations;
    /// at runtime the panel re-reads them from the scene's <see cref="ElevatorRouter"/>, so editing
    /// the ElevatorGraph asset updates every panel. A confirmed button is passed to the router.
    /// </summary>
    public class ElevatorPanel : MonoBehaviour
    {
        [SerializeField, Range(0, 21)] private int floorNumber;
        [SerializeField] private ElevatorButton[] buttons = new ElevatorButton[0];
        [SerializeField] private AudioSource clickAudio;
        [SerializeField] private AudioClip clickSound;
        [SerializeField] private TMP_Text indicator;

        private ElevatorRouter router;

        public int FloorNumber => floorNumber;
        public ElevatorButton[] Buttons => buttons;

        private void Start()
        {
            router = GetComponentInParent<ElevatorRouter>();
            if (router != null && floorNumber > 0)
            {
                int[] destinations = router.DestinationsFor(floorNumber);
                if (destinations.Length > 0)
                {
                    Configure(floorNumber, destinations);
                }
            }
        }

        /// <summary>Sets the floor this panel belongs to and its button destinations (missing ones show "--").</summary>
        public void Configure(int floor, int[] destinations)
        {
            floorNumber = floor;
            for (int i = 0; i < buttons.Length; i++)
            {
                int target = buttons.Length == 21 ? i + 1 : destinations != null && i < destinations.Length ? destinations[i] : 0;
                buttons[i].SetDestination(target);
                buttons[i].Available = destinations != null && System.Array.IndexOf(destinations, target) >= 0;
            }
            ShowIndicator(floor, "FLOOR");
        }

        public void ShowIndicator(int number, string direction)
        {
            if (indicator != null) indicator.text = SignText(direction, number);
        }

        /// <summary>Panel header: the word in spaced capitals over a much larger floor number (Cinzel, set up in the editor).</summary>
        public static string SignText(string direction, int number) => $"<cspace=0.12em>{direction}</cspace>\n<size=215%>{number:00}</size>";
        public void Select(ElevatorButton button)
        {
            if (clickAudio != null && clickSound != null)
            {
                clickAudio.PlayOneShot(clickSound);
            }

            router ??= GetComponentInParent<ElevatorRouter>();
            if (router != null)
            {
                router.RequestTravel(button.Destination);
            }
        }
    }
}
