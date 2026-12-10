using BeneathTheVeil.Interactions;
using UnityEngine;

namespace BeneathTheVeil.Player
{
    /// <summary>Holds the gemstone the player is carrying to its sanctuary (at most one, no inventory).</summary>
    public class PlayerGemCarrier : MonoBehaviour
    {
        [Tooltip("Point beside the view where a carried gem floats.")]
        [SerializeField] private Transform carryAnchor;

        public Transform Anchor => carryAnchor;
        public Gemstone Carried { get; private set; }

        public void Carry(Gemstone gem)
        {
            Carried = gem;
        }

        /// <summary>Hands the carried gem over (e.g. to a sanctuary) and returns it.</summary>
        public Gemstone Release()
        {
            Gemstone gem = Carried;
            Carried = null;
            return gem;
        }
    }
}
