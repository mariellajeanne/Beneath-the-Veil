using UnityEngine;

namespace BeneathTheVeil.Data
{
    /// <summary>
    /// Physical dimensions of the tower, shared by the editor builder (which shapes the
    /// geometry from these values) and by runtime code (which converts heights to floor
    /// numbers). All values are provisional and were chosen after sightline tests; see
    /// Design/02_TECHNICAL_FEATURE_LOG.md. Changing them requires rebuilding the generated
    /// architecture meshes (Beneath the Veil > Build menu).
    /// </summary>
    [CreateAssetMenu(menuName = "Beneath the Veil/Tower Layout", fileName = "TowerLayout")]
    public class TowerLayout : ScriptableObject
    {
        [Header("Floors")]
        [SerializeField, Min(2)] private int floorCount = 21;
        [Tooltip("Vertical distance between the walking surfaces of two ordinary floors.")]
        [SerializeField, Min(2.5f)] private float floorSpacing = 4f;
        [Tooltip("World height of Floor 01's walking surface (the top floor).")]
        [SerializeField] private float topFloorHeight = 0f;
        [Tooltip("Extra depth of the final chamber below the regular spacing, so Floor 21 is taller.")]
        [SerializeField, Min(0f)] private float finalChamberExtraDepth = 4f;
        [SerializeField, Min(0.1f)] private float slabThickness = 0.4f;

        [Header("Rings")]
        [Tooltip("Radius of the open central shaft (inner edge of every ordinary floor).")]
        [SerializeField, Min(1f)] private float shaftRadius = 2.75f;
        [Tooltip("Radius of the inner face of the outer wall.")]
        [SerializeField, Min(2f)] private float outerRadius = 6f;
        [SerializeField, Min(0.1f)] private float wallThickness = 0.5f;
        [SerializeField, Min(0.5f)] private float railingHeight = 1.0f;

        public int FloorCount => floorCount;
        public int FinalFloor => floorCount;
        public float FloorSpacing => floorSpacing;
        public float SlabThickness => slabThickness;
        public float ShaftRadius => shaftRadius;
        public float OuterRadius => outerRadius;
        public float WallThickness => wallThickness;
        public float RailingHeight => railingHeight;
        public float FinalChamberExtraDepth => finalChamberExtraDepth;

        /// <summary>Clear height between a floor surface and the slab above it.</summary>
        public float StoreyClearHeight => floorSpacing - slabThickness;

        /// <summary>World Y of the walking surface of a floor (1 = top, FloorCount = bottom).</summary>
        public float GetFloorHeight(int floorNumber)
        {
            float height = topFloorHeight - (floorNumber - 1) * floorSpacing;
            if (floorNumber >= floorCount)
            {
                height -= finalChamberExtraDepth;
            }

            return height;
        }

        /// <summary>The floor whose storey contains the given world height (clamped to 1..FloorCount).</summary>
        public int GetFloorNumberAtHeight(float worldY)
        {
            // A point belongs to the floor whose walking surface is the nearest one below it.
            for (int floor = 1; floor <= floorCount; floor++)
            {
                if (worldY >= GetFloorHeight(floor) - 0.5f)
                {
                    return floor;
                }
            }

            return floorCount;
        }
    }
}
