using System;
using System.Collections.Generic;
using System.Linq;

namespace BeneathTheVeil.Data
{
    public enum EvidenceKind { Inferred, Observed }

    [Serializable]
    public class EarnedFact
    {
        public bool value;
        public EvidenceKind kind;
        public string reason;
        /// <summary>the inscription that settled this fact, when it was inferred from one (session only):
        /// either a claim on an established floor (this fact is the claim's subject) or a verified claim (this fact is
        /// the identity of the claim's floor).</summary>
        [NonSerialized] public InscriptionClaim claim;
        [NonSerialized] public int claimFloor;
    }

    /// <summary>Serializable form of all earned knowledge (facts, read inscriptions, visits and notes).</summary>
    [Serializable]
    public class KnowledgeSave
    {
        [Serializable] public class FactRecord { public string key; public bool value; public EvidenceKind kind; public string reason; }
        [Serializable] public class InscriptionRecord { public int floor; public InscriptionClaim[] claims; }
        [Serializable] public class NoteRecord { public int floor; public string text; }
        public FactRecord[] facts = new FactRecord[0];
        public InscriptionRecord[] inscriptions = new InscriptionRecord[0];
        public int[] visited = new int[0];
        public NoteRecord[] notes = new NoteRecord[0];
    }

    /// <summary>
    /// An evidence-only fixed-point solver. It deliberately has no reference to GameRules,
    /// hidden floor identities, the graph asset, or unearned inscriptions.
    /// </summary>
    public sealed class KnowledgeDatabase
    {
        public static readonly string[] GemNames = { "Amber", "Diamond", "Emerald", "Malachite", "Ruby", "Sapphire" };
        private readonly Dictionary<string, EarnedFact> facts = new Dictionary<string, EarnedFact>();
        private readonly Dictionary<int, InscriptionClaim[]> inscriptions = new Dictionary<int, InscriptionClaim[]>();
        public readonly HashSet<int> Visited = new HashSet<int>();
        public readonly Dictionary<int, string> Notes = new Dictionary<int, string>();
        public IReadOnlyDictionary<string, EarnedFact> Facts => facts;
        public IReadOnlyDictionary<int, InscriptionClaim[]> Inscriptions => inscriptions;
        public event Action Changed;

        public KnowledgeDatabase()
        {
            Put("g:21", false, EvidenceKind.Inferred, "Public rule: the final chamber has no gemstone chest.");
            foreach (string name in GemNames) Put($"n:21:{name}", false, EvidenceKind.Inferred, "Public rule: gemstones belong to ordinary floors.");
        }

        public KnowledgeSave Export() => new KnowledgeSave
        {
            facts = facts.Select(f => new KnowledgeSave.FactRecord { key = f.Key, value = f.Value.value, kind = f.Value.kind, reason = f.Value.reason }).ToArray(),
            inscriptions = inscriptions.Select(i => new KnowledgeSave.InscriptionRecord
            { floor = i.Key, claims = i.Value.Select(c => new InscriptionClaim { fact = c.fact, polarity = c.polarity, text = c.text }).ToArray() }).ToArray(),
            visited = Visited.OrderBy(f => f).ToArray(),
            notes = Notes.Where(n => !string.IsNullOrEmpty(n.Value)).Select(n => new KnowledgeSave.NoteRecord { floor = n.Key, text = n.Value }).ToArray()
        };

        /// <summary>
        /// Rebuilds earned knowledge from a save. Facts pass through the same contradiction checks and the solver
        /// re-runs, so an inconsistent or tampered save throws instead of producing impossible knowledge.
        /// </summary>
        public static KnowledgeDatabase Import(KnowledgeSave save)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            var database = new KnowledgeDatabase();
            foreach (var fact in save.facts ?? new KnowledgeSave.FactRecord[0])
            {
                if (fact == null || string.IsNullOrEmpty(fact.key)) throw new FormatException("Saved fact without a key.");
                database.Put(fact.key, fact.value, fact.kind, fact.reason ?? "");
            }
            foreach (var record in save.inscriptions ?? new KnowledgeSave.InscriptionRecord[0])
            {
                if (record == null || record.floor < 1 || record.floor > 21 || record.claims == null || record.claims.Any(c => c == null || string.IsNullOrEmpty(c.fact)))
                    throw new FormatException("Saved inscription is incomplete.");
                if (!database.inscriptions.ContainsKey(record.floor)) database.inscriptions.Add(record.floor, record.claims);
            }
            foreach (int floor in save.visited ?? new int[0])
                if (floor >= 1 && floor <= 21) database.Visited.Add(floor);
            foreach (var note in save.notes ?? new KnowledgeSave.NoteRecord[0])
                if (note != null && note.floor >= 1 && note.floor <= 21) database.Notes[note.floor] = note.text ?? "";
            database.Solve();
            return database;
        }

        public bool? Value(string key) => facts.TryGetValue(key, out EarnedFact fact) ? fact.value : (bool?)null;
        public EarnedFact Evidence(string key) => facts.TryGetValue(key, out EarnedFact fact) ? fact : null;
        public KnowledgeState Identity(int floor) => Value($"i:{floor}") is bool light ? (light ? KnowledgeState.ConfirmedLight : KnowledgeState.ConfirmedNight) : KnowledgeState.Unknown;
        public string KnownGem(int floor) => GemNames.FirstOrDefault(name => Value($"n:{floor}:{name}") == true);
        public int[] Outgoing(int floor) => Enumerable.Range(1, 21).Where(t => Value($"e:{floor}:{t}") == true).ToArray();
        public int[] Incoming(int floor) => Enumerable.Range(1, 21).Where(f => Value($"e:{f}:{floor}") == true).ToArray();
        public bool? Verification(InscriptionClaim claim) => Value(claim.fact) is bool fact ? fact == claim.polarity : (bool?)null;

        public void Visit(int floor)
        {
            if (Visited.Add(floor)) Changed?.Invoke();
        }

        public void Read(int floor, InscriptionClaim[] claims)
        {
            if (inscriptions.ContainsKey(floor)) return;
            inscriptions.Add(floor, claims.Select(c => new InscriptionClaim { fact = c.fact, polarity = c.polarity, text = c.text }).ToArray());
            Solve();
            Changed?.Invoke();
        }

        public void Observe(string key, bool value, string reason)
        {
            Put(key, value, EvidenceKind.Observed, reason);
            Solve();
            Changed?.Invoke();
        }

        public void ObserveRoutes(int floor, int[] destinations)
        {
            for (int t = 1; t <= 21; t++)
                Put($"e:{floor}:{t}", destinations.Contains(t), EvidenceKind.Observed, $"Inspected elevator controls on Floor {floor:00}.");
            Solve();
            Changed?.Invoke();
        }

        private bool Put(string key, bool value, EvidenceKind kind, string reason, InscriptionClaim claim = null, int claimFloor = 0)
        {
            if (facts.TryGetValue(key, out EarnedFact existing))
            {
                if (existing.value != value) throw new InvalidOperationException($"Contradictory evidence for {key}: {existing.reason} / {reason}");
                if (kind == EvidenceKind.Observed && existing.kind != kind)
                {
                    existing.kind = kind;
                    existing.reason = reason;
                }
                return false;
            }
            facts.Add(key, new EarnedFact { value = value, kind = kind, reason = reason, claim = claim, claimFloor = claimFloor });
            return true;
        }

        private void Solve()
        {
            bool changed;
            do
            {
                changed = false;
                foreach (var entry in inscriptions)
                foreach (InscriptionClaim claim in entry.Value)
                {
                    string identity = $"i:{entry.Key}";
                    if (Value(identity) is bool light)
                        changed |= Put(claim.fact, light == claim.polarity, EvidenceKind.Inferred, $"Read inscription on established {(light ? "Light" : "Night")} Floor {entry.Key:00}: {claim.text}", claim, entry.Key);
                    if (Value(claim.fact) is bool fact)
                        changed |= Put(identity, fact == claim.polarity, EvidenceKind.Inferred, $"Verified claim on Floor {entry.Key:00}: {claim.text} Evidence: {Evidence(claim.fact).reason}", claim, entry.Key);
                }

                int[] present = Enumerable.Range(1, 20).Where(f => Value($"g:{f}") == true).ToArray();
                int[] absent = Enumerable.Range(1, 20).Where(f => Value($"g:{f}") == false).ToArray();
                if (present.Length > 6 || absent.Length > 14) throw new InvalidOperationException("Evidence contradicts the public six-gem rule.");
                if (present.Length == 6 || absent.Length == 14)
                    for (int f = 1; f <= 20; f++)
                        if (Value($"g:{f}") == null) changed |= Put($"g:{f}", present.Length != 6, EvidenceKind.Inferred, "Exactly six ordinary floors contain a gemstone.");

                for (int f = 1; f <= 20; f++)
                {
                    foreach (string name in GemNames)
                    {
                        string key = $"n:{f}:{name}";
                        if (Value($"g:{f}") == false)
                            changed |= Put(key, false, EvidenceKind.Inferred, "Observed or established absence of a gemstone on this floor.");
                        if (Value(key) != true) continue;
                        changed |= Put($"g:{f}", true, EvidenceKind.Inferred, $"Established location of {name}.");
                        foreach (string other in GemNames)
                            if (other != name) changed |= Put($"n:{f}:{other}", false, EvidenceKind.Inferred, "At most one gemstone per floor.");
                        for (int other = 1; other <= 20; other++)
                            if (other != f) changed |= Put($"n:{other}:{name}", false, EvidenceKind.Inferred, $"There is only one {name}.");
                    }
                    string[] possible = GemNames.Where(n => Value($"n:{f}:{n}") != false).ToArray();
                    if (possible.Length == 0) changed |= Put($"g:{f}", false, EvidenceKind.Inferred, "All six gemstone names have been excluded from this floor.");
                    if (possible.Length == 1 && Value($"g:{f}") == true)
                        changed |= Put($"n:{f}:{possible[0]}", true, EvidenceKind.Inferred, "Confirmed anonymous presence; all other names excluded.");
                }

                foreach (string name in GemNames)
                {
                    int[] candidates = Enumerable.Range(1, 20).Where(f => Value($"n:{f}:{name}") != false).ToArray();
                    if (candidates.Length == 0) throw new InvalidOperationException($"No possible location remains for {name}.");
                    if (candidates.Length == 1) changed |= Put($"n:{candidates[0]}:{name}", true, EvidenceKind.Inferred, $"Only remaining possible location for {name}.");
                }

                for (int f = 1; f <= 21; f++)
                {
                    int yes = 0, no = 0;
                    for (int t = 1; t <= 21; t++) { if (Value($"e:{f}:{t}") == true) yes++; else if (Value($"e:{f}:{t}") == false) no++; }
                    if (yes > 3 || no > 18) throw new InvalidOperationException($"Evidence contradicts three destinations on Floor {f:00}.");
                    if (yes == 3 || no == 18)
                        for (int t = 1; t <= 21; t++)
                            if (Value($"e:{f}:{t}") == null) changed |= Put($"e:{f}:{t}", yes != 3, EvidenceKind.Inferred, "Every floor has exactly three directed destinations.");
                }
            } while (changed);
        }
    }
}
