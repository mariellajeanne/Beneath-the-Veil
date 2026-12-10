using UnityEngine;

namespace BeneathTheVeil.Data
{
    /// <summary>
    /// One of the six gemstones (DREAMS: Diamond, Ruby, Emerald, Amber, Malachite, Sapphire).
    /// Holds presentation data only: name, home floor and colours used by the gem model,
    /// its sanctuary socket and its monument on Floor 21.
    /// </summary>
    [CreateAssetMenu(menuName = "Beneath the Veil/Gemstone Definition", fileName = "Gem_")]
    public class GemstoneDefinition : ScriptableObject
    {
        [SerializeField] private string displayName = "Gemstone";
        [Tooltip("Floor whose dormant sanctuary this gemstone restores.")]
        [SerializeField, Range(1, 20)] private int homeFloor = 1;
        [Tooltip("Surface colour of the gem.")]
        [SerializeField] private Color baseColor = Color.white;
        [Tooltip("HDR glow colour used for emission, lights and particles.")]
        [SerializeField, ColorUsage(false, true)] private Color glowColor = Color.white;
        [Tooltip("Material used on the gem mesh (created by the builder, editable).")]
        [SerializeField] private Material gemMaterial;

        public string DisplayName => displayName;
        public int HomeFloor => homeFloor;
        public Color BaseColor => baseColor;
        public Color GlowColor => glowColor;
        public Material GemMaterial => gemMaterial;
    }
}
