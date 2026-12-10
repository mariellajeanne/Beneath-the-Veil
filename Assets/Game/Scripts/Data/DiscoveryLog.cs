using System;
using System.Collections.Generic;
using System.Linq;

namespace BeneathTheVeil.Data
{
    /// <summary>
    /// Tracks meaningful discoveries at the knowledge level, independent of any UI element. Each discovery has one
    /// stable id derived from earned knowledge, so the same fact shown in several Journal places is one discovery:
    ///   i:F        floor identity established          g:F       sanctuary presence or absence established
    ///   e:A:B      directed route A → B confirmed       n:F:Gem   gemstone identity and location confirmed
    ///   ins:F      inscription recorded                 v:F:K     claim K of F's inscription proven true or false
    /// Negative route and gem-name exclusions are bookkeeping, not discoveries. Only knowledge the player has
    /// earned ever produces an id, so counts and badges never hint at undiscovered information.
    /// </summary>
    public sealed class DiscoveryLog
    {
        private readonly HashSet<string> known = new HashSet<string>();
        private readonly HashSet<string> unseen = new HashSet<string>();

        public IReadOnlyCollection<string> Unseen => unseen;
        public int UnseenCount => unseen.Count;
        public event Action Acknowledged;

        public bool IsNew(string id) => unseen.Contains(id);

        public static IEnumerable<string> Collect(KnowledgeDatabase knowledge)
        {
            foreach (var fact in knowledge.Facts)
            {
                string key = fact.Key;
                if (key.StartsWith("i:") || key.StartsWith("g:")) yield return key;
                else if ((key.StartsWith("e:") || key.StartsWith("n:")) && fact.Value.value && !key.StartsWith("n:21:")) yield return key;
            }
            foreach (var entry in knowledge.Inscriptions)
            {
                yield return $"ins:{entry.Key}";
                for (int i = 0; i < entry.Value.Length; i++)
                    if (knowledge.Verification(entry.Value[i]) != null) yield return $"v:{entry.Key}:{i}";
            }
        }

        /// <summary>
        /// Records every discovery present in <paramref name="knowledge"/> and returns the ones not seen before.
        /// With <paramref name="announce"/> they become unacknowledged; otherwise (new game, restore) they are
        /// simply known. Repeated interactions and unchanged deductions return nothing.
        /// </summary>
        public List<string> Sync(KnowledgeDatabase knowledge, bool announce)
        {
            var added = Collect(knowledge).Where(id => known.Add(id)).ToList();
            if (announce) foreach (string id in added) unseen.Add(id);
            return added;
        }

        /// <summary>Acknowledges discoveries everywhere they are shown. Returns true if any was unacknowledged.</summary>
        public bool Acknowledge(IEnumerable<string> ids)
        {
            bool changed = false;
            foreach (string id in ids) changed |= unseen.Remove(id);
            if (changed) Acknowledged?.Invoke();
            return changed;
        }

        public string[] ExportKnown() => known.ToArray();
        public string[] ExportUnseen() => unseen.ToArray();

        /// <summary>
        /// Restores a saved log against restored knowledge. Ids that no longer derive from the knowledge are dropped;
        /// a save without a log treats everything as already viewed.
        /// </summary>
        public static DiscoveryLog Import(KnowledgeDatabase knowledge, string[] savedKnown, string[] savedUnseen)
        {
            var log = new DiscoveryLog();
            var current = new HashSet<string>(Collect(knowledge));
            foreach (string id in current) log.known.Add(id);
            if (savedUnseen != null) foreach (string id in savedUnseen) if (current.Contains(id)) log.unseen.Add(id);
            return log;
        }
    }
}
