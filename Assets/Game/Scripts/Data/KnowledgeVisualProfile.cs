using UnityEngine;

namespace BeneathTheVeil.Data
{
    /// <summary>What the player currently knows about a floor's inscription.</summary>
    public enum KnowledgeState
    {
        Unknown,
        ConfirmedLight,
        ConfirmedNight
    }

    /// <summary>
    /// Look of one knowledge state around the inscription tablet: colours, light, symbol,
    /// particles, text distortion and the short reveal flash. Three assets exist
    /// (Unknown / Light / Night) in Assets/Game/Data/KnowledgeProfiles and can be tuned in
    /// the Inspector while the game is running.
    ///
    /// These profiles describe what the player KNOWS, never the hidden truth of a floor.
    /// </summary>
    [CreateAssetMenu(menuName = "Beneath the Veil/Knowledge Visual Profile", fileName = "Knowledge_")]
    public class KnowledgeVisualProfile : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private KnowledgeState state = KnowledgeState.Unknown;
        [Tooltip("Short label shown under the inscription, e.g. 'Unconfirmed'. Placeholder wording.")]
        [SerializeField] private string stateLabel = "Unconfirmed";

        [Header("Inscription and engravings")]
        [SerializeField] private Color inscriptionColor = new Color(0.85f, 0.8f, 1f);
        [Tooltip("HDR emission of engraved accents around the tablet.")]
        [SerializeField, ColorUsage(false, true)] private Color accentEmission = new Color(0.6f, 0.4f, 1.2f);
        [Tooltip("Shape shown in the tablet's crest. Different per state so colour is never the only cue.")]
        [SerializeField] private Mesh symbolMesh;
        [Tooltip("Wavering of the inscription letters as a fraction of letter height (0 = steady).")]
        [SerializeField, Range(0f, 0.3f)] private float textDistortion;

        [Header("Local light")]
        [SerializeField] private Color lightColor = new Color(0.7f, 0.6f, 1f);
        [SerializeField, Min(0f)] private float lightIntensity = 1.2f;

        [Header("Particles near the tablet")]
        [SerializeField] private Color particleColor = new Color(0.7f, 0.6f, 1f, 0.6f);
        [SerializeField, Min(0f)] private float particleRate = 6f;
        [Tooltip("Noise strength: calm for Light, restless for Night.")]
        [SerializeField, Min(0f)] private float particleTurbulence = 0.3f;

        [Header("Reveal transition")]
        [SerializeField, ColorUsage(false, true)] private Color revealFlashColor = new Color(2f, 1.6f, 1f);
        [SerializeField, Min(0f)] private float revealFlashIntensity = 6f;
        [SerializeField, Min(0.05f)] private float revealDuration = 1.6f;
        [SerializeField] private AudioClip revealSound;

        public KnowledgeState State => state;
        public string StateLabel => stateLabel;
        public Color InscriptionColor => inscriptionColor;
        public Color AccentEmission => accentEmission;
        public Mesh SymbolMesh => symbolMesh;
        public float TextDistortion => textDistortion;
        public Color LightColor => lightColor;
        public float LightIntensity => lightIntensity;
        public Color ParticleColor => particleColor;
        public float ParticleRate => particleRate;
        public float ParticleTurbulence => particleTurbulence;
        public Color RevealFlashColor => revealFlashColor;
        public float RevealFlashIntensity => revealFlashIntensity;
        public float RevealDuration => revealDuration;
        public AudioClip RevealSound => revealSound;
    }
}
