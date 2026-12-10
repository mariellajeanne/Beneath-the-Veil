using System.Collections.Generic;
using BeneathTheVeil.Data;
using UnityEngine;

namespace BeneathTheVeil.Environment
{
    /// <summary>
    /// Scene directory of the tower: the ordinary floors (01–20) and the final chamber (21),
    /// all wired in the Inspector so other systems never have to search the scene.
    /// </summary>
    public class Tower : MonoBehaviour
    {
        [SerializeField] private TowerLayout layout;
        [Tooltip("Ordinary floors in order, Floor 01 first.")]
        [SerializeField] private TowerFloor[] floors;
        [SerializeField] private FinalChamber finalChamber;

        public TowerLayout Layout => layout;
        public IReadOnlyList<TowerFloor> Floors => floors;
        public FinalChamber FinalChamber => finalChamber;

        /// <summary>The ordinary floor with this number, or null (Floor 21 is the FinalChamber).</summary>
        public TowerFloor GetFloor(int floorNumber)
        {
            foreach (TowerFloor floor in floors)
            {
                if (floor != null && floor.FloorNumber == floorNumber)
                {
                    return floor;
                }
            }

            return null;
        }

        public int GetFloorNumberAt(Vector3 worldPosition) => layout.GetFloorNumberAtHeight(worldPosition.y);

        /// <summary>Arrival point in front of (inside) the elevator of any floor, including 21.</summary>
        public Transform GetArrivalPoint(int floorNumber)
        {
            if (floorNumber == layout.FinalFloor)
            {
                return finalChamber != null ? finalChamber.ArrivalPoint : null;
            }

            TowerFloor floor = GetFloor(floorNumber);
            return floor != null ? floor.ArrivalPoint : null;
        }
    }
}
