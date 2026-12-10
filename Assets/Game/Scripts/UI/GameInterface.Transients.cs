using System.Collections.Generic;
using UnityEngine;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// overlap-aware placement for transient announcements (identity reveal, notices such as
    /// sanctuary found / no sanctuary, the Floor 21 "way is ready" milestone, checkpoint and elixir notices).
    /// Each one asks for a centred slot at a preferred top; the slot moves down past anything already there:
    /// the guided tutorial panel, an open inscription, and higher-priority transients (the identity reveal ranks
    /// above ordinary notices), always keeping <see cref="TransientSpacing"/> between them. Design units, y down.
    /// </summary>
    public partial class GameInterface
    {
        public const float TransientSpacing = 18f;
        private readonly Dictionary<string, Rect> transientRects = new Dictionary<string, Rect>();
        /// <summary>Lower ranks yield to higher ones.</summary>
        private static int TransientRank(string id) => id == "identity" ? 2 : 1;

        /// <summary>The screen areas a transient must not cover right now.</summary>
        private List<Rect> TransientBlockers(string id)
        {
            var blockers = new List<Rect>();
            // The identity reveal dims everything beneath it (guide panel and open inscription included), so it keeps
            // its centred slot; every other transient yields to it.
            if (TransientRank(id) >= 2) return blockers;
            if (GuidePanelVisible && guidePanel != null) blockers.Add(GuideSectionRect()); // panel and Skip control (168)
            // the top header, the Objectives panel (upper right) and the Route Tracker (middle left).
            if (topHeaderRect.width > 0) blockers.Add(topHeaderRect);
            if (ObjectivesRect.width > 0) blockers.Add(ObjectivesRect);
            if (RouteHudRect.width > 0) blockers.Add(RouteHudRect);
            if (session != null && session.Player != null && session.Player.PromptUI.IsReading)
                blockers.Add(new Rect(460, 285, 1000, 510)); // the inscription reading panel (centred, 1000 × 510)
            foreach (var entry in transientRects)
                if (entry.Key != id && TransientRank(entry.Key) > TransientRank(id)) blockers.Add(entry.Value);
            return blockers;
        }

        /// <summary>
        /// The top (design y) for a centred transient of this size: the preferred top when free, otherwise just below
        /// whatever occupies it. Registers the chosen rectangle under <paramref name="id"/>.
        /// </summary>
        private float TransientTop(string id, float width, float height, float preferred, float left = float.NaN)
        {
            var blockers = TransientBlockers(id);
            float x = float.IsNaN(left) ? (1920 - width) / 2 : left, y = preferred;
            for (int pass = 0; pass < 8; pass++)
            {
                var r = new Rect(x, y - TransientSpacing, width, height + 2 * TransientSpacing);
                bool moved = false;
                foreach (var b in blockers)
                    if (r.Overlaps(b)) { y = Mathf.Max(y, b.yMax + TransientSpacing); moved = true; }
                if (!moved) break;
            }
            // Never off the bottom: fall back to the lowest slot that still fits above the bottom HUD.
            y = Mathf.Min(y, 1080 - 190 - height);
            transientRects[id] = new Rect(x, y, width, height);
            return y;
        }

        private void ReleaseTransient(string id) => transientRects.Remove(id);
    }
}
