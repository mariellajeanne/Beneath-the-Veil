using System.Linq;

namespace BeneathTheVeil.Data
{
    /// <summary>
    /// a short, specific explanation of the evidence that established a floor's identity, built only
    /// from what the player has actually earned (the identity fact, the inscription that settled it, and that claim's
    /// own evidence). It follows the deduction system's real reasoning, one step deep:
    ///   the floor's own elixir was drunk; another established floor's inscription names this floor's identity; or one
    ///   of this floor's inscriptions was confirmed or contradicted by a known fact (a veil, a chest, a gemstone, an
    ///   elevator, another floor's identity, a truthful or lying floor's inscription, or the six-gem / three-route rules).
    /// It never mentions anything undiscovered and does not restate the identity itself (the circle shows it).
    /// Returns null when no explanation can be given faithfully.
    /// </summary>
    public static class IdentityReasoning
    {
        private static string F(int floor) => $"<b>Floor {floor:00}</b>";

        public static string Explain(KnowledgeDatabase knowledge, int floor)
        {
            var evidence = knowledge?.Evidence($"i:{floor}");
            if (evidence == null) return null;
            bool light = evidence.value;
            if (evidence.kind == EvidenceKind.Observed)
                return evidence.reason != null && evidence.reason.Contains("elixir")
                    ? (light ? "This floor's <b>elixir healed you</b>. Its inscriptions speak the truth." : "This floor's <b>elixir poisoned you</b>. Its inscriptions lie.")
                    : null;
            if (evidence.claim == null) return null;
            if (evidence.claimFloor != floor)
            {
                // Another floor's inscription states this floor's identity; that floor's own identity is established.
                bool truthful = knowledge.Value($"i:{evidence.claimFloor}") == true;
                return truthful
                    ? $"{F(evidence.claimFloor)} speaks the truth. Its inscription reveals this floor's identity."
                    : $"{F(evidence.claimFloor)} tells lies, so its inscription about this floor is false.";
            }
            // One of this floor's own inscriptions was checked against a known fact.
            var claim = evidence.claim;
            bool? fact = knowledge.Value(claim.fact);
            if (fact == null) return null;
            string why = Fact(knowledge, claim.fact, floor);
            if (why == null) return null;
            return fact == claim.polarity ? $"{why} This confirms this floor's inscription." : $"{why} This floor's inscription claimed otherwise.";
        }

        /// <summary>One sentence: what is known about <paramref name="key"/>, and how it was learned.</summary>
        public static string Fact(KnowledgeDatabase knowledge, string key, int here)
        {
            var e = knowledge.Evidence(key);
            if (e == null) return null;
            bool v = e.value;
            string[] part = key.Split(':');
            string reason = e.reason ?? "";
            string Via(string what)
            {
                // Learned from an established floor's inscription (truthful: as written; lying: the opposite).
                bool truthful = knowledge.Value($"i:{e.claimFloor}") == true;
                return truthful ? $"{F(e.claimFloor)} speaks the truth, and its inscription shows {what}." : $"{F(e.claimFloor)} tells lies, so its inscription shows {what}.";
            }
            bool viaInscription = e.kind == EvidenceKind.Inferred && e.claim != null && e.claimFloor != 0 && e.claim.fact == key;
            switch (part[0])
            {
                case "g":
                {
                    int x = int.Parse(part[1]);
                    string holds = v ? "holds a <b>gemstone</b>" : "holds <b>no gemstone</b>";
                    if (viaInscription) return Via($"{F(x)} {holds}");
                    if (reason.Contains("Wisdom Veil") || reason.Contains("Elixir impact"))
                        return $"Behind {F(x)}'s <b>Wisdom Veil</b> lay {(v ? "a sanctuary, so it holds a gemstone" : "no sanctuary, so it holds no gemstone")}.";
                    if (reason.StartsWith("Opened the chest"))
                        return v ? $"You found a <b>gemstone</b> in {F(x)}'s chest." : $"{F(x)}'s chest held <b>no gemstone</b>.";
                    if (reason.StartsWith("Exactly six"))
                        return v ? $"Every other floor is ruled out, so {F(x)} {holds}." : $"All six gemstone floors are known, so {F(x)} {holds}.";
                    if (reason.StartsWith("Established location of "))
                        return $"The <b>{reason.Substring(24).TrimEnd('.')}</b> rests on {F(x)}.";
                    if (reason.StartsWith("All six gemstone names"))
                        return $"Every gemstone is accounted for elsewhere, so {F(x)} {holds}.";
                    return $"{F(x)} {holds}.";
                }
                case "n":
                {
                    int x = int.Parse(part[1]); string name = part[2];
                    if (viaInscription) return Via(v ? $"the <b>{name}</b> rests on {F(x)}" : $"the <b>{name}</b> does not rest on {F(x)}");
                    if (v)
                    {
                        if (e.kind == EvidenceKind.Observed) return $"You found the <b>{name}</b> on {F(x)}.";
                        if (reason.StartsWith("Only remaining")) return $"{F(x)} is the only place left for the <b>{name}</b>.";
                        if (reason.StartsWith("Confirmed anonymous")) return $"{F(x)} holds a gemstone, and only the <b>{name}</b> remains possible.";
                        return $"The <b>{name}</b> rests on {F(x)}.";
                    }
                    if (reason.StartsWith("There is only one"))
                    {
                        int at = Enumerable.Range(1, 20).FirstOrDefault(f => knowledge.Value($"n:{f}:{name}") == true);
                        if (at != 0) return $"The <b>{name}</b> rests on {F(at)}, not {F(x)}.";
                    }
                    if (reason.StartsWith("At most one"))
                    {
                        string other = knowledge.KnownGem(x);
                        if (other != null) return $"{F(x)} already holds the <b>{other}</b>.";
                    }
                    if (reason.StartsWith("Observed or established absence")) return $"{F(x)} holds <b>no gemstone</b>.";
                    return $"The <b>{name}</b> does not rest on {F(x)}.";
                }
                case "e":
                {
                    int x = int.Parse(part[1]), t = int.Parse(part[2]);
                    if (viaInscription) return Via(v ? $"{F(x)} leads to {F(t)}" : $"{F(x)} does not lead to {F(t)}");
                    if (e.kind == EvidenceKind.Observed) return $"{F(x)}'s <b>elevator</b> {(v ? "leads" : "does not lead")} to {F(t)}.";
                    if (reason.StartsWith("Every floor has exactly three"))
                        return v ? $"Every other destination is ruled out, so {F(x)}'s <b>elevator</b> leads to {F(t)}." : $"{F(x)}'s three destinations are known, and {F(t)} is not among them.";
                    return $"{F(x)}'s <b>elevator</b> {(v ? "leads" : "does not lead")} to {F(t)}.";
                }
                case "i":
                {
                    int y = int.Parse(part[1]);
                    string speaks = v ? "speaks the truth" : "tells lies";
                    if (y == here) return null;
                    if (viaInscription) return Via($"{F(y)} {speaks}");
                    if (e.kind == EvidenceKind.Observed && reason.Contains("elixir")) return $"{F(y)}'s <b>elixir {(v ? "healed" : "poisoned")} you</b>, so it {speaks}.";
                    if (e.claim != null && e.claimFloor == y) return $"{F(y)}'s own inscriptions were proven {(v ? "true" : "false")}.";
                    return $"{F(y)} {speaks}.";
                }
            }
            return null;
        }
    }
}
