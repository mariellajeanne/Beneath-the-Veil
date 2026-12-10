namespace BeneathTheVeil.UI
{
    /// <summary>One action shown in the HUD: key glyph, label and whether it needs a hold to confirm.</summary>
    public readonly struct ActionHint : System.IEquatable<ActionHint>
    {
        public readonly string Key;
        public readonly string Label;
        public readonly bool Hold;

        public ActionHint(string key, string label, bool hold)
        {
            Key = key;
            Label = label;
            Hold = hold;
        }

        public bool Equals(ActionHint other) => Key == other.Key && Label == other.Label && Hold == other.Hold;

        public override bool Equals(object obj) => obj is ActionHint other && Equals(other);

        public override int GetHashCode() => (Key, Label, Hold).GetHashCode();
    }
}
