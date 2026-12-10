using UnityEngine;

namespace BeneathTheVeil.Player
{
    /// <summary>
    /// recorded footstep clips for walking and sprinting (from "Footsteps - Essentials" by Nox_Sound,
    /// Unity Asset Store). Loaded from Resources by <see cref="StoneFootsteps"/>; no third-party scripts are used.
    /// </summary>
    [CreateAssetMenu(menuName = "Beneath the Veil/Footstep Set", fileName = "Footsteps")]
    public sealed class FootstepSet : ScriptableObject
    {
        public const string ResourcePath = "Audio/TileFootsteps";
        public AudioClip[] walk = new AudioClip[0];
        public AudioClip[] run = new AudioClip[0];
        public bool IsValid => walk != null && walk.Length > 0 && run != null && run.Length > 0;
    }
}
