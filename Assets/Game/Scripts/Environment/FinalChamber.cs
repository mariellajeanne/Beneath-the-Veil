using System.Collections.Generic;
using BeneathTheVeil.Data;
using UnityEngine;
using UnityEngine.Playables;

namespace BeneathTheVeil.Environment
{
    /// <summary>
    /// Floor 21: the deepest chamber with six gemstone monuments, the dormant ascension
    /// platform and the final ascent Timeline. Reachable from the start; only the platform's
    /// activation waits for all six monuments.
    /// </summary>
    public class FinalChamber : MonoBehaviour
    {
        [SerializeField] private Transform arrivalPoint;
        [SerializeField] private Monument[] monuments;
        [Tooltip("PlayableDirector holding the FinalAscent Timeline.")]
        [SerializeField] private PlayableDirector ascentDirector;
        [Tooltip("Where the player stands when the ascent starts (centre of the platform).")]
        [SerializeField] private Transform platformStandPoint;

        public Transform ArrivalPoint => arrivalPoint;
        public IReadOnlyList<Monument> Monuments => monuments;
        public PlayableDirector AscentDirector => ascentDirector;
        public Transform PlatformStandPoint => platformStandPoint;
        /// <summary>the Tower's Heart (replaces the activator's orb; driven by the ascent Timeline).</summary>
        public BeneathTheVeil.Presentation.TowersHeart Heart { get; private set; }
        /// <summary>the rainbow seal over the tower's top opening (dissolves as the Heart awakens).</summary>
        public BeneathTheVeil.Presentation.TowerSeal Seal { get; private set; }

        private void Awake()
        {
            Heart = GetComponent<BeneathTheVeil.Presentation.TowersHeart>();
            if (Heart == null) Heart = gameObject.AddComponent<BeneathTheVeil.Presentation.TowersHeart>();
            Seal = GetComponent<BeneathTheVeil.Presentation.TowerSeal>();
            if (Seal == null) Seal = gameObject.AddComponent<BeneathTheVeil.Presentation.TowerSeal>();
        }

        public int IlluminatedCount
        {
            get
            {
                int count = 0;
                foreach (Monument monument in monuments)
                {
                    if (monument.IsIlluminated)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public bool AllMonumentsIlluminated => IlluminatedCount == monuments.Length;

        public Monument GetMonument(GemstoneDefinition gemstone)
        {
            foreach (Monument monument in monuments)
            {
                if (monument.Gemstone == gemstone)
                {
                    return monument;
                }
            }

            return null;
        }
    }
}
