using BeneathTheVeil.Data;
using UnityEngine;
using UnityEngine.Events;

namespace BeneathTheVeil.Environment
{
    /// <summary>
    /// Scene-level hub for elevator travel. Elevator panels ask it for their floor's destinations and
    /// hand it the chosen floor. An active GameSession handles travel costs, restrictions and recovery.
    /// Without a session, requests fall back to <see cref="TravelRequested"/> for standalone previews.
    /// </summary>
    public class ElevatorRouter : MonoBehaviour
    {
        [SerializeField] private ElevatorGraph graph;
        [Tooltip("Receives the destination floor number when a button press is confirmed.")]
        [SerializeField] private UnityEvent<int> travelRequested = new UnityEvent<int>();

        public ElevatorGraph Graph => graph;
        public UnityEvent<int> TravelRequested => travelRequested;

        public int[] DestinationsFor(int floor) => graph != null ? graph.DestinationsFor(floor) : System.Array.Empty<int>();

        public void RequestTravel(int destination)
        {
            if (GameSession.Active != null)
            {
                GameSession.Active.RequestTravel(destination);
                return;
            }
            travelRequested.Invoke(destination);
        }
    }
}
