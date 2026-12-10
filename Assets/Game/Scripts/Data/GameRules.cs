using System;
using UnityEngine;

namespace BeneathTheVeil.Data
{
    [Serializable]
    public class InscriptionClaim
    {
        public string fact;
        public bool polarity;
        public string text;
        public string Category => fact.StartsWith("g:") ? "Gem Presence" : fact.StartsWith("n:") ? "Gem Location" : fact.StartsWith("e:") ? "Routes" : "Truth vs. Lies";
    }

    [Serializable]
    public class FloorDefinition
    {
        public int floor;
        public int[] destinations;
        public string identity;
        public string gemstone;
        public InscriptionClaim[] claims;
    }

    /// <summary>Authoritative v1.2 data. Hidden answers are used only to resolve physical observations.</summary>
    [CreateAssetMenu(menuName = "Beneath the Veil/Game Rules")]
    public class GameRules : ScriptableObject
    {
        [Min(1)] public int startingVitality = 100;
        [Min(1)] public int maximumVitality = 100;
        [Min(0)] public int travelCost = 20;
        [Min(0)] public int restorativeHealing = 40;
        [Min(0)] public int poisonDamage = 30;
        [Range(1, 1)] public int throwRange = 1;
        [Range(1.5f, 2.5f)] public float travelDuration = 2.1f;
        public FloorDefinition[] floors = Array.Empty<FloorDefinition>();

        public FloorDefinition Floor(int number) => Array.Find(floors, f => f.floor == number);
    }
}
