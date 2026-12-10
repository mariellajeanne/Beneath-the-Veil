using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// the elevator destination card shown in the interaction prompt while the player aims at an
    /// available destination. Top: the floor circle, identity · visitation and sanctuary status. Middle: Gemstone |
    /// Elixir | Chest (final order, matching the Journal). Lower: current → resulting HP with the travel cost and a three-part HP preview bar. Only earned
    /// knowledge and the player's own progress are shown (see <see cref="ResourceStatus"/>).
    /// </summary>
    public static class DestinationCard
    {
        public const float Width = 460;
        private const float Node = 64, TopHeight = 72, Gap = 10;
        public static readonly Color RemainingHp = InterfaceElements.Vitality;
        public static readonly Color ConsumedHp = new Color32(156, 70, 104, 255);
        public static readonly Color MissingHp = new Color(.07f, .05f, .11f, .95f);
        public static readonly Color CostInk = new Color32(222, 128, 156, 255);

        /// <summary>Builds the card's content under <paramref name="root"/> (cleared first) and returns its height.</summary>
        public static float Build(RectTransform root, GameSession session, int floor)
        {
            foreach (Transform child in root) Object.Destroy(child.gameObject);
            var knowledge = session.Knowledge;
            bool final = floor == 21, visited = knowledge.Visited.Contains(floor);
            KnowledgeState identity = final ? KnowledgeState.Unknown : knowledge.Identity(floor);
            TowerFloor physical = final ? null : session.Tower.GetFloor(floor);
            bool restored = physical != null && physical.Sanctuary != null && physical.Sanctuary.IsRestored;

            // ---- Top: floor circle, identity · visitation, sanctuary ----
            var node = InterfaceElements.Button("Floor " + floor.ToString("00"), root, floor.ToString("00"), 0, (TopHeight - Node) / 2, Node, Node, null, true, 25);
            node.transition = Selectable.Transition.None;
            KnowledgeVisuals.FloorNode(node, KnowledgeVisuals.Of(knowledge, floor, restored), Node);
            const float textX = Node + 16, rowIcon = 26;
            Color identityInk = final ? InterfaceElements.Heading : KnowledgeVisuals.TextOf(identity);
            if (final) InterfaceElements.Icon(root, "book", textX, 6, rowIcon, identityInk);
            else if (identity == KnowledgeState.Unknown)
            {
                var q = InterfaceElements.Text("Identity symbol", root, "?", textX, 4, rowIcon, 30, 26, true, TextAlignmentOptions.Center);
                q.color = KnowledgeVisuals.UnknownText;
            }
            else InterfaceElements.Icon(root, identity == KnowledgeState.ConfirmedLight ? "sun" : "moon", textX, 6, rowIcon,
                identity == KnowledgeState.ConfirmedLight ? KnowledgeVisuals.LightBorder : KnowledgeVisuals.NightBorder);
            string identityName = final ? "Final Chamber" : identity == KnowledgeState.ConfirmedLight ? "Light Floor" : identity == KnowledgeState.ConfirmedNight ? "Night Floor" : "Unknown Identity";
            string visitHex = ColorUtility.ToHtmlStringRGBA(new Color(InterfaceElements.Secondary.r, InterfaceElements.Secondary.g, InterfaceElements.Secondary.b, .82f));
            var identityText = InterfaceElements.Text("Destination identity", root, $"{identityName}<color=#{visitHex}> · {(visited ? "Visited" : "Unvisited")}</color>",
                textX + rowIcon + 10, 2, Width - textX - rowIcon - 10, 34, 22, false);
            identityText.textWrappingMode = TextWrappingModes.NoWrap;
            identityText.fontStyle = FontStyles.Bold; identityText.color = identityInk;

            string sanctuaryText; Color diamond;
            if (final)
            {
                int count = session.RestoredCount;
                sanctuaryText = $"Sanctuaries restored {count}/6";
                diamond = count >= 6 ? KnowledgeVisuals.RestoredGold : ResourceStatus.DimTint;
            }
            else
            {
                bool? sanctuary = knowledge.Value($"g:{floor}");
                sanctuaryText = restored ? "Sanctuary restored" : sanctuary == true ? "Sanctuary unrestored" : sanctuary == false ? "No sanctuary" : "Sanctuary unknown";
                diamond = restored ? KnowledgeVisuals.RestoredGold : sanctuary == true ? ResourceStatus.GemBright : sanctuary == false ? ResourceStatus.DimTint : ResourceStatus.UnknownTint;
            }
            var gemIcon = InterfaceElements.Panel("Sanctuary diamond", root, textX + 2, 42, 22, 22, diamond);
            gemIcon.sprite = KnowledgeVisuals.RestoredDiamond(); gemIcon.preserveAspect = true; gemIcon.raycastTarget = false;
            var sanctuaryLabel = InterfaceElements.Text("Destination sanctuary", root, sanctuaryText, textX + rowIcon + 10, 37, Width - textX - rowIcon - 10, 32, 21, false);
            sanctuaryLabel.fontStyle = FontStyles.Bold;
            sanctuaryLabel.color = diamond == ResourceStatus.UnknownTint || diamond == ResourceStatus.DimTint ? new Color(InterfaceElements.Secondary.r, InterfaceElements.Secondary.g, InterfaceElements.Secondary.b, .85f) : InterfaceElements.TextColor;
            float y = TopHeight + Gap;

            // ---- Middle: three equally spaced resource columns (none in the final chamber) ----
            if (!final)
            {
                Divider(root, y - Gap / 2 - .5f);
                float column = Width / 3f, icon = 34;
                var gem = ResourceStatus.GemOf(session, floor);
                var chest = ResourceStatus.ChestOf(session, floor);
                var elixir = ResourceStatus.ElixirOf(session, floor);
                Column(root, 0, column, y + 4, icon, "Gemstone", "gem", ResourceStatus.Label(gem), ResourceStatus.Tint(gem, identity),
                    gem == ResourceStatus.Gem.Unknown, gem == ResourceStatus.Gem.Absent, ResourceStatus.Glows(gem), gem == ResourceStatus.Gem.Absent);
                Column(root, 2, column, y + 4, icon, "Chest", "chest", ResourceStatus.Label(chest), ResourceStatus.Tint(chest, identity),
                    chest == ResourceStatus.Chest.Unknown, false, ResourceStatus.Glows(chest), chest == ResourceStatus.Chest.Opened);
                Column(root, 1, column, y + 4, icon, "Elixir", "flask", ResourceStatus.Label(elixir), ResourceStatus.Tint(elixir, identity),
                    elixir == ResourceStatus.Elixir.Unknown, false, ResourceStatus.Glows(elixir), elixir == ResourceStatus.Elixir.Used);
                y += 4 + icon + 6 + 28 + Gap;
            }

            // ---- Lower: current → resulting HP, travel cost, and the preview bar ----
            Divider(root, y - Gap / 2 - .5f);
            int current = session.Vitality, max = Mathf.Max(1, session.Rules.maximumVitality), cost = session.Rules.travelCost;
            int after = Mathf.Max(0, current - cost);
            string pink = ColorUtility.ToHtmlStringRGB(RemainingHp), muted = ColorUtility.ToHtmlStringRGBA(new Color(InterfaceElements.Secondary.r, InterfaceElements.Secondary.g, InterfaceElements.Secondary.b, .8f));
            var transition = InterfaceElements.Text("HP transition", root, $"{current} <color=#{muted}>→</color> <color=#{pink}>{after}</color><color=#{muted}> / {max} HP</color>",
                0, y + 2, Width * .7f, 32, 24, false);
            transition.fontStyle = FontStyles.Bold; transition.color = InterfaceElements.TextColor;
            var costText = InterfaceElements.Text("Travel cost", root, $"−{cost} HP", Width * .7f, y + 2, Width * .3f, 32, 22, false, TextAlignmentOptions.MidlineRight);
            costText.fontStyle = FontStyles.Bold; costText.color = CostInk;
            y += 38;
            HpBar(root, y, current, after, max);
            y += 12;
            if (current - cost <= 0)
            {
                var active = BeneathTheVeil.Environment.GameSession.Active;
                string outcome = active == null || !active.HasCheckpoint
                    ? "HP runs out · no checkpoint: journey ends"
                    : active.RemainingLives <= 1
                        ? "HP runs out · last life: journey ends"
                        : $"HP runs out · 1 life used, {active.RemainingLives - 1} remain";
                var warning = InterfaceElements.Text("Checkpoint warning", root, outcome, 0, y + 6, Width, 28, 19, false);
                warning.fontStyle = FontStyles.Bold; warning.color = CostInk;
                y += 34;
            }
            return Mathf.Ceil(y);
        }

        /// <summary>Three segments over the full width: remaining after travel, consumed by travel, already missing.</summary>
        private static void HpBar(RectTransform root, float y, int current, int after, int max)
        {
            var track = InterfaceElements.Panel("HP preview bar", root, 0, y, Width, 12, MissingHp);
            InterfaceElements.RoundedSurface(track); track.raycastTarget = false;
            float remaining = Width * Mathf.Clamp01(after / (float)max), consumed = Width * Mathf.Clamp01((current - after) / (float)max);
            if (consumed > 0)
            {
                var used = InterfaceElements.Panel("HP preview consumed", track.transform, remaining, 0, consumed, 12, ConsumedHp);
                InterfaceElements.RoundedSurface(used); used.raycastTarget = false;
            }
            if (remaining > 0)
            {
                var left = InterfaceElements.Panel("HP preview remaining", track.transform, 0, 0, remaining, 12, RemainingHp);
                InterfaceElements.RoundedSurface(left); left.raycastTarget = false;
            }
        }

        private static void Column(RectTransform root, int index, float column, float y, float icon, string name, string kind, string label, Color tint,
            bool unknown, bool absent, bool glow, bool dim)
        {
            float x = index * column;
            var cell = InterfaceElements.Rect(name + " column", root, x, y, column, icon + 34);
            ResourceStatus.IconFor(cell, kind, unknown, absent, glow, tint, (column - icon) / 2, 0, icon);
            var caption = InterfaceElements.Text(name + " state", cell, label, 0, icon + 6, column, 28, 21, false, TextAlignmentOptions.Center);
            caption.fontStyle = FontStyles.Bold;
            caption.color = ResourceStatus.Caption(tint, unknown, dim);
        }

        private static void Divider(RectTransform root, float y)
        {
            var rule = InterfaceElements.Panel("Card divider", root, 0, y, Width, 1, new Color(.93f, .89f, 1f, .16f));
            rule.raycastTarget = false;
        }

        /// <summary>Background wash: neutral slate until the floor is visited, then a faint identity tone.</summary>
        public static Color Wash(GameSession session, int floor)
        {
            if (floor < 21 && !session.Knowledge.Visited.Contains(floor)) return new Color(KnowledgeVisuals.Slate.r, KnowledgeVisuals.Slate.g, KnowledgeVisuals.Slate.b, .9f);
            var identity = floor == 21 ? KnowledgeState.Unknown : session.Knowledge.Identity(floor);
            if (identity == KnowledgeState.ConfirmedLight) return new Color(KnowledgeVisuals.LightTone.r, KnowledgeVisuals.LightTone.g, KnowledgeVisuals.LightTone.b, .34f);
            if (identity == KnowledgeState.ConfirmedNight) return new Color(KnowledgeVisuals.NightTone.r, KnowledgeVisuals.NightTone.g, KnowledgeVisuals.NightTone.b, .36f);
            return Color.clear;
        }
    }
}
