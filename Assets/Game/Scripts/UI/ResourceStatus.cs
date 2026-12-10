using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// one vocabulary for a floor's three resources (gemstone, chest, elixir), shared by the elevator
    /// destination card and the Journal's floor entries. Every state comes from earned knowledge or the player's own
    /// physical progress (a visited floor's chest and elixir, a gemstone they carried or placed); nothing hidden leaks.
    /// </summary>
    public static class ResourceStatus
    {
        public enum Gem { Unknown, Absent, Present, Collected, Placed }
        public enum Chest { Unknown, Unopened, Opened }
        public enum Elixir { Unknown, Available, Held, Used }

        /// <summary>Unknown information: neutral grey.</summary>
        public static readonly Color UnknownTint = new Color(.6f, .6f, .66f, .9f);
        /// <summary>Depleted or absent resources: a dim lavender that stays legible.</summary>
        public static readonly Color DimTint = new Color(.6f, .55f, .72f, .78f);
        /// <summary>Confirmed gemstone (present or carried): the pale lavender-white of the gem panels.</summary>
        public static readonly Color GemBright = new Color32(246, 242, 255, 255);

        public static Gem GemOf(GameSession session, int floor)
        {
            if (floor < 1 || floor > 20) return Gem.Unknown;
            TowerFloor physical = session.Tower.GetFloor(floor);
            if (physical != null && physical.Sanctuary != null && physical.Sanctuary.IsRestored) return Gem.Placed;
            var gem = physical != null && physical.Chest != null ? physical.Chest.Contents : null;
            if (gem != null && gem.IsCollected) return Gem.Collected;
            bool? presence = session.Knowledge.Value($"g:{floor}");
            return presence == true ? Gem.Present : presence == false ? Gem.Absent : Gem.Unknown;
        }

        public static Chest ChestOf(GameSession session, int floor)
        {
            if (floor < 1 || floor > 20 || !session.Knowledge.Visited.Contains(floor)) return Chest.Unknown;
            var chest = session.Tower.GetFloor(floor)?.Chest;
            return chest == null ? Chest.Unknown : chest.IsOpen ? Chest.Opened : Chest.Unopened;
        }

        public static Elixir ElixirOf(GameSession session, int floor)
        {
            if (floor < 1 || floor > 20 || !session.Knowledge.Visited.Contains(floor)) return Elixir.Unknown;
            var stand = session.Tower.GetFloor(floor)?.ElixirStand;
            return stand == null ? Elixir.Unknown : stand.IsConsumed ? Elixir.Used : stand.IsAvailable ? Elixir.Available : Elixir.Held;
        }

        public static string Label(Gem s) => s.ToString();
        public static string Label(Chest s) => s.ToString();
        public static string Label(Elixir s) => s.ToString();

        /// <summary>Bright accent for an available resource on a floor of this identity (warm lavender when unknown).</summary>
        public static Color Bright(KnowledgeState identity) =>
            identity == KnowledgeState.Unknown ? new Color32(232, 222, 255, 255) : KnowledgeVisuals.BorderOf(identity);

        public static Color Tint(Gem s, KnowledgeState identity) =>
            s == Gem.Placed ? KnowledgeVisuals.RestoredGold : s == Gem.Present || s == Gem.Collected ? GemBright : s == Gem.Absent ? DimTint : UnknownTint;
        public static Color Tint(Chest s, KnowledgeState identity) =>
            s == Chest.Unopened ? Bright(identity) : s == Chest.Opened ? DimTint : UnknownTint;
        public static Color Tint(Elixir s, KnowledgeState identity) =>
            s == Elixir.Available || s == Elixir.Held ? Bright(identity) : s == Elixir.Used ? DimTint : UnknownTint;

        /// <summary>Bright states carry a soft glow behind the icon.</summary>
        public static bool Glows(Gem s) => s == Gem.Present || s == Gem.Collected || s == Gem.Placed;
        public static bool Glows(Chest s) => s == Chest.Unopened;
        public static bool Glows(Elixir s) => s == Elixir.Available || s == Elixir.Held;

        /// <summary>
        /// The shared resource icon: unknown is a dashed grey ring with "?"; an absent gemstone is a dim cross;
        /// otherwise the resource's own icon (gem, chest, flask) in its state colour, with a glow when bright.
        /// </summary>
        public static void IconFor(Transform parent, string icon, bool unknown, bool absent, bool glow, Color tint, float x, float y, float size)
        {
            if (unknown)
            {
                var ring = InterfaceElements.Panel(icon + " unknown ring", parent, x, y, size, size, tint);
                ring.sprite = KnowledgeVisuals.DashedRing(); ring.raycastTarget = false;
                var q = InterfaceElements.Text(icon + " unknown mark", ring.transform, "?", 0, 0, size, size, size * .55f, true, TextAlignmentOptions.Center);
                q.color = tint;
                return;
            }
            if (glow)
            {
                float g = size * 1.9f;
                var halo = InterfaceElements.Panel(icon + " glow", parent, x - (g - size) / 2, y - (g - size) / 2, g, g, new Color(tint.r, tint.g, tint.b, .3f));
                halo.sprite = InterfaceElements.SoftGlow; halo.raycastTarget = false;
            }
            if (absent) InterfaceElements.Icon(parent, "cross", x + size * .14f, y + size * .14f, size * .72f, tint);
            else InterfaceElements.Icon(parent, icon, x, y, size, tint);
        }

        /// <summary>Caption colour for a state: unknown grey, dim states muted, bright states near white.</summary>
        public static Color Caption(Color tint, bool unknown, bool dim) =>
            unknown ? new Color32(190, 190, 198, 255) : dim ? new Color(InterfaceElements.Secondary.r, InterfaceElements.Secondary.g, InterfaceElements.Secondary.b, .72f)
            : Color.Lerp(tint, Color.white, .35f);
    }
}
