using System;
using UnityEngine;

namespace BeneathTheVeil.Data
{
    /// <summary>
    /// The elevator's three destinations on every floor, in the original button order
    /// (imported from Design/Dungeon_of_Doom_Graph_v0.3.json). Only the edges are stored here:
    /// floor identities (Light/Night) are deliberately not imported, so no truth data lives in the scene.
    /// </summary>
    [CreateAssetMenu(menuName = "Beneath the Veil/Elevator Graph", fileName = "ElevatorGraph")]
    public class ElevatorGraph : ScriptableObject
    {
        [Serializable]
        public struct FloorRoutes
        {
            [Range(1, 21)] public int floor;
            [Tooltip("Exactly three destination floors, in button order.")]
            public int[] destinations;
        }

        [SerializeField] private string source = "Design/Dungeon_of_Doom_Graph_v0.3.json";
        [SerializeField] private FloorRoutes[] floors = new FloorRoutes[0];

        public string Source => source;

        /// <summary>The destinations of a floor, or an empty array if the floor is not in the graph.</summary>
        public int[] DestinationsFor(int floor)
        {
            foreach (FloorRoutes routes in floors)
            {
                if (routes.floor == floor && routes.destinations != null)
                {
                    return routes.destinations;
                }
            }

            return Array.Empty<int>();
        }

        public void SetRoutes(FloorRoutes[] routes)
        {
            floors = routes;
        }
    }
}
