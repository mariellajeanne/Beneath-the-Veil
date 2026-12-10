using BeneathTheVeil.Data;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Presentation;
using TMPro;
using UnityEngine;

namespace BeneathTheVeil.Environment
{
    /// <summary>
    /// Root component of an ordinary floor prefab instance. Knows its floor number and holds
    /// references to the floor's parts so tools and future gameplay code can reach them
    /// without scene searches. It does not store any hidden Light/Night truth.
    /// </summary>
    public class TowerFloor : MonoBehaviour
    {
        [SerializeField, Range(1, 20)] private int floorNumber = 1;
        [Tooltip("Gemstone whose dormant sanctuary lies behind this floor's veil; empty for floors without one.")]
        [SerializeField] private GemstoneDefinition gemstone;

        [Header("Parts")]
        [SerializeField] private Transform arrivalPoint;
        [SerializeField] private ElevatorDoors elevatorDoors;
        [SerializeField] private FloorKnowledgeView knowledgeView;
        [SerializeField] private InscriptionTablet inscriptionTablet;
        [SerializeField] private TreasureChest chest;
        [SerializeField] private ElixirStand elixirStand;
        [SerializeField] private WisdomArea wisdomArea;
        [Tooltip("Gates closing the Wisdom sector's two side entrances.")]
        [SerializeField] private SectorGates sectorGates;
        [SerializeField] private GemGuidance gemGuidance;
        [Tooltip("Only set on the six gemstone floors.")]
        [SerializeField] private Sanctuary sanctuary;
        [Tooltip("Large floor numbers (veil plaque and shaft edge).")]
        [SerializeField] private TMP_Text[] floorNumberLabels;

        public int FloorNumber => floorNumber;
        public GemstoneDefinition Gemstone => gemstone;
        public bool HasSanctuary => sanctuary != null;
        public Transform ArrivalPoint => arrivalPoint;
        public ElevatorDoors ElevatorDoors => elevatorDoors;
        public FloorKnowledgeView KnowledgeView => knowledgeView;
        public InscriptionTablet InscriptionTablet => inscriptionTablet;
        public TreasureChest Chest => chest;
        public ElixirStand ElixirStand => elixirStand;
        public WisdomArea WisdomArea => wisdomArea;
        public SectorGates SectorGates => sectorGates;
        public GemGuidance GemGuidance => gemGuidance;
        public Sanctuary Sanctuary => sanctuary;

        /// <summary>True once this floor's empty sanctuary opening has been closed by solid tower wall.</summary>
        public bool SanctuaryWalled { get; private set; }

        /// <summary>
        /// Floors physically revealed to hold no sanctuary lose their alcove, archway and gates: the opening is
        /// filled with curved brick wall matching the tower. Floors with a sanctuary are never walled; restoration
        /// preserves their already-dissolved gates. With <paramref name="animateGates"/> gates animate away; otherwise
        /// every part snaps to its state (restore).
        /// </summary>
        public void SetSanctuaryWalled(bool walled, bool animateGates = false)
        {
            walled &= !HasSanctuary;
            Transform architecture = transform.Find("Architecture");
            GameObject infill = Part(architecture, "WisdomInfill");
            GameObject wall = Part(architecture, "OuterWall"), sealedWall = Part(architecture, "OuterWallSealed");
            // Preferred: the entire ordinary wall ring without the entrance replaces the ring with it (no patch).
            bool wholeWall = wall != null && sealedWall != null;
            if (!wholeWall && infill == null) walled = false; // geometry not migrated: keep the alcove rather than leave a hole
            SanctuaryWalled = walled;
            SetSolid(Part(architecture, "WisdomAlcove"), !walled);
            if (wholeWall) { SetSolid(wall, !walled); SetSolid(sealedWall, walled); SetSolid(infill, false); }
            else SetSolid(infill, walled);
            GameObject frame = Part(architecture, "WisdomOpeningFrame");
            if (frame != null) frame.SetActive(!walled);
            if (wisdomArea != null)
            {
                Transform contents = wisdomArea.transform.Find("Contents");
                if (contents != null)
                {
                    foreach (string name in new[] { "AlcoveLight", "Rubble", "WisdomStele" })
                    {
                        Transform part = contents.Find(name);
                        if (part != null && (walled || name != "WisdomStele")) part.gameObject.SetActive(!walled);
                    }
                }
            }

            if (sectorGates == null) return;
            bool withdrawGates = walled || (HasSanctuary && sanctuary.IsRestored);
            if (withdrawGates && animateGates) sectorGates.Withdraw();
            else sectorGates.SetWithdrawn(withdrawGates);
        }

        private static GameObject Part(Transform parent, string name)
        {
            Transform part = parent != null ? parent.Find(name) : null;
            return part != null ? part.gameObject : null;
        }

        /// <summary>Shows or hides a piece of architecture together with its collision, so nothing invisible blocks the way.</summary>
        private static void SetSolid(GameObject part, bool solid)
        {
            if (part == null) return;
            part.SetActive(solid);
            foreach (Collider collider in part.GetComponents<Collider>()) collider.enabled = solid;
        }

        /// <summary>Two-digit label used everywhere a floor is named, e.g. "07".</summary>
        public string Label => floorNumber.ToString("00");

        [ContextMenu("Refresh Floor Number Labels")]
        public void RefreshFloorNumberLabels()
        {
            if (floorNumberLabels == null)
            {
                return;
            }

            foreach (TMP_Text label in floorNumberLabels)
            {
                if (label != null)
                {
                    label.text = Label;
                    AlignArchitecturalNumber(label);
                }
            }
        }

        public static void AlignArchitecturalNumber(TMP_Text label)
        {
            if(!label.name.StartsWith("ShaftNumber")) return;
            float angle=label.name.EndsWith("180")?180f:0f;
            var rect=label.rectTransform;
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
            rect.sizeDelta=new Vector2(1.5f,.7f);
            rect.localScale=Vector3.one;
            rect.localRotation=Quaternion.Euler(0,angle,0);
            label.alignment=TextAlignmentOptions.Center;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.margin=Vector4.zero;
            label.ForceMeshUpdate(true,true);
            Vector3 center=new Vector3(0,3.65f,angle==0?2.725f:-2.725f);
            // TMP's metric centre is not the visible digit centre (Cinzel has asymmetric bearings).
            rect.localPosition=center-rect.localRotation*label.textBounds.center;
        }
    }
}
