using BeneathTheVeil.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>What the player has earned about one floor: drives every floor node and identity panel.</summary>
    public struct FloorKnowledge
    {
        public KnowledgeState identity;
        /// <summary>Sanctuary presence: null unverified, false confirmed none, true confirmed.</summary>
        public bool? sanctuary;
        /// <summary>Restored by the player (physical progress they have seen).</summary>
        public bool restored;
        public bool finalChamber;
    }

    /// <summary>
    /// Shared visual language for earned knowledge, used by every Journal tab and HUD indicator:
    /// Light (amber-gold), Night (amethyst) and Unknown (flat slate) identities; floor nodes whose outline shows
    /// sanctuary knowledge (dashed = unverified, solid = none, faceted gem ring = confirmed, gold facets and a
    /// check = restored); and the five gemstone states. Sprites are generated once at runtime.
    /// </summary>
    public static class KnowledgeVisuals
    {
        public static readonly Color Base = new Color32(24, 19, 56, 255);
        public static readonly Color LightTone = new Color32(214, 142, 34, 255), NightTone = new Color32(138, 66, 206, 255);
        public static readonly Color LightFill = new Color32(150, 92, 20, 255), NightFill = new Color32(98, 48, 156, 255), UnknownFill = new Color32(58, 58, 68, 255);
        public static readonly Color LightBorder = new Color32(255, 202, 102, 255), NightBorder = new Color32(196, 150, 255, 255), UnknownBorder = new Color32(140, 140, 154, 255);
        public static readonly Color LightText = new Color32(255, 232, 186, 255), NightText = new Color32(232, 220, 255, 255), UnknownText = new Color32(214, 214, 222, 255);
        public static readonly Color Slate = new Color32(40, 40, 48, 255);
        public static readonly Color RestoredGold = new Color32(255, 206, 96, 255);
        public static readonly Color Neutral = new Color32(198, 194, 212, 255);

        private static Sprite gradientDisc, solidRing, dashedRing, panelGradient;
        private static Sprite facets6, facets12;

        public static Color Fill(KnowledgeState s) => s == KnowledgeState.ConfirmedLight ? LightFill : s == KnowledgeState.ConfirmedNight ? NightFill : UnknownFill;
        public static Color BorderOf(KnowledgeState s) => s == KnowledgeState.ConfirmedLight ? LightBorder : s == KnowledgeState.ConfirmedNight ? NightBorder : UnknownBorder;
        public static Color TextOf(KnowledgeState s) => s == KnowledgeState.ConfirmedLight ? LightText : s == KnowledgeState.ConfirmedNight ? NightText : UnknownText;

        public static FloorKnowledge Of(KnowledgeDatabase knowledge, int floor, bool restored) => new FloorKnowledge
        {
            identity = floor == 21 ? KnowledgeState.Unknown : knowledge.Identity(floor),
            sanctuary = floor == 21 ? false : knowledge.Value($"g:{floor}"),
            restored = restored,
            finalChamber = floor == 21
        };

        // ----- Panels -----

        /// <summary>
        /// Light and Night: a rich identity gradient flowing into the shared indigo base, with an identity border.
        /// Unknown: flat desaturated slate with a muted border, no gradient or glow.
        /// </summary>
        public static void IdentityPanel(Image panel, KnowledgeState identity, bool finalChamber = false)
        {
            Transform old = panel.transform.Find("Identity gradient");
            if (old != null) Object.Destroy(old.gameObject);
            var rim = panel.GetComponent<Outline>();
            if (finalChamber)
            {
                panel.color = Base;
                if (rim != null) rim.effectColor = InterfaceElements.Accent;
                return;
            }
            if (identity == KnowledgeState.Unknown)
            {
                panel.color = Slate;
                if (rim != null) rim.effectColor = new Color(UnknownBorder.r, UnknownBorder.g, UnknownBorder.b, .7f);
                return;
            }
            panel.color = Base;
            if (rim != null) rim.effectColor = BorderOf(identity);
            Color tone = identity == KnowledgeState.ConfirmedLight ? LightTone : NightTone;
            var gradient = InterfaceElements.Panel("Identity gradient", panel.transform, 0, 0, 10, 10, new Color(tone.r, tone.g, tone.b, .78f));
            gradient.sprite = PanelGradient(); gradient.type = Image.Type.Sliced; gradient.raycastTarget = false;
            var rect = gradient.rectTransform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.SetAsFirstSibling();
        }

        // ----- Floor nodes -----

        /// <summary>
        /// Styles a round floor button as a floor node. The fill, border and number follow the identity of the floor
        /// it represents; the outline follows what is known about its sanctuary. Facets: 12 on large nodes, 6 on small.
        /// </summary>
        public static void FloorNode(Button button, FloorKnowledge k, float size)
        {
            // A button built under an inactive parent (the HUD while the Journal is open) has not run Awake yet,
            // so its target graphic may still be unset.
            var image = button.image != null ? button.image : button.GetComponent<Image>();
            if (button.targetGraphic == null) button.targetGraphic = image;
            image.sprite = GradientDisc();
            image.color = k.finalChamber ? Base : Fill(k.identity);
            var frame = button.GetComponent<Outline>(); if (frame != null) frame.enabled = false;
            Color border = k.finalChamber ? InterfaceElements.Accent : BorderOf(k.identity);
            var label = button.GetComponentInChildren<TMP_Text>();
            if (label != null) label.color = k.finalChamber ? InterfaceElements.Heading : TextOf(k.identity);

            if (k.sanctuary == true)
            {
                bool large = size >= 80;
                var facets = Overlay(button.transform, "Sanctuary facets", large ? Facets12() : Facets6(), size, k.restored ? RestoredGold : border);
                if (label != null) label.fontSize *= large ? .86f : .8f;
                if (k.restored)
                {
                    RestoredBadge(button.transform, size);
                }
                facets.transform.SetSiblingIndex(1);
            }
            else Overlay(button.transform, k.sanctuary == false ? "Sanctuary none ring" : "Sanctuary unverified ring",
                k.sanctuary == false ? SolidRing() : DashedRing(), size, border).transform.SetSiblingIndex(1);
            if (label != null) label.transform.SetAsLastSibling();
            var restoredCheck = button.transform.Find("Restored check");
            if (restoredCheck != null) restoredCheck.SetAsLastSibling();
        }

        /// <summary>
        /// The sanctuary outline of a floor node on any circular image (used by the HUD floor indicator): replaces any
        /// previous outline with a dashed (unverified), solid (none) or faceted (confirmed) ring, plus the gold check
        /// when restored. Returns the ring so its colour can be animated.
        /// </summary>
        public static Image NodeOutline(Transform node, FloorKnowledge k, float size, Color border)
        {
            foreach (string old in new[] { "Sanctuary facets", "Sanctuary none ring", "Sanctuary unverified ring", "Restored check" })
            {
                var existing = node.Find(old);
                if (existing != null) Object.Destroy(existing.gameObject);
            }
            Image ring;
            if (k.sanctuary == true)
            {
                ring = Overlay(node, "Sanctuary facets", size >= 80 ? Facets12() : Facets6(), size, k.restored ? RestoredGold : border);
                if (k.restored)
                {
                    RestoredBadge(node, size);
                }
            }
            else ring = Overlay(node, k.sanctuary == false ? "Sanctuary none ring" : "Sanctuary unverified ring", k.sanctuary == false ? SolidRing() : DashedRing(), size, border);
            ring.transform.SetSiblingIndex(0);
            var label = node.GetComponentInChildren<TMP_Text>();
            if (label != null) label.transform.SetAsLastSibling();
            var restoredCheck = node.Find("Restored check");
            if (restoredCheck != null) restoredCheck.SetAsLastSibling();
            return ring;
        }

        /// <summary>An undiscovered connection: subdued dashed circle with "?", never a number, identity or status.</summary>
        public static Image UnknownConnection(Transform parent, float x, float y, float size)
        {
            var circle = InterfaceElements.Panel("Unknown route", parent, x, y, size, size, new Color(.06f, .05f, .12f, .55f));
            circle.sprite = InterfaceElements.Circle; circle.raycastTarget = false;
            Overlay(circle.transform, "Unknown route ring", DashedRing(), size, new Color(InterfaceElements.Border.r, InterfaceElements.Border.g, InterfaceElements.Border.b, .5f));
            var mark = InterfaceElements.Text("Unknown route mark", circle.transform, "?", 0, 0, size, size, size * .42f, true, TextAlignmentOptions.Center);
            mark.color = new Color(InterfaceElements.Secondary.r, InterfaceElements.Secondary.g, InterfaceElements.Secondary.b, .6f);
            return circle;
        }

        private static Image Overlay(Transform parent, string name, Sprite sprite, float size, Color color)
        {
            var image = InterfaceElements.Panel(name, parent, 0, 0, size, size, color);
            image.sprite = sprite; image.raycastTarget = false; image.preserveAspect = true;
            return image;
        }

        // ----- Gemstone status -----

        public enum GemState { Restored, Specific, Unspecified, Absent, Unverified }

        public static GemState GemStateOf(bool? presence, string name, bool restored) =>
            presence == false ? GemState.Absent : restored ? GemState.Restored : presence == true ? (name != null ? GemState.Specific : GemState.Unspecified) : GemState.Unverified;

        public static string GemLabel(GemState state, string name) =>
            state == GemState.Absent ? "No gemstone" : state == GemState.Unverified ? "Unknown" : state == GemState.Unspecified ? "Gemstone present" : name;

        /// <summary>
        /// Five gemstone states with one layout: panel theme, left icon (gem, X or ?) and right indicator (gold check
        /// disc, solid or dashed white circle, X or ?). Restored is always gold; confirmed-but-unrestored always white.
        /// </summary>
        public static void GemStatus(Image panel, TMP_Text caption, GemState state, float leftX, float rightX, float iconY, float iconSize)
        {
            Color white = new Color(.96f, .95f, 1f), lavender = new Color32(214, 196, 255, 255);
            var rim = panel.GetComponent<Outline>();
            Transform t = panel.transform;
            switch (state)
            {
                case GemState.Restored:
                    panel.color = new Color32(74, 56, 26, 255);
                    if (rim != null) { rim.effectColor = RestoredGold; rim.effectDistance = new Vector2(2, -2); }
                    InterfaceElements.Icon(t, "gem", leftX, iconY, iconSize, RestoredGold);
                    var disc = InterfaceElements.Panel("Gem status mark", t, rightX, iconY, iconSize, iconSize, RestoredGold);
                    disc.sprite = InterfaceElements.Circle; disc.raycastTarget = false;
                    InterfaceElements.Icon(disc.transform, "check", iconSize * .2f, iconSize * .2f, iconSize * .6f, new Color32(48, 32, 8, 255));
                    caption.color = RestoredGold;
                    break;
                case GemState.Specific:
                case GemState.Unspecified:
                {
                    // Confirmed presence is an active state: a light lavender card with white text and a pale gem.
                    // Specific and present differ by wording, solid vs dashed ring and a slight step in emphasis.
                    bool specific = state == GemState.Specific;
                    panel.color = specific ? new Color32(152, 132, 214, 255) : new Color32(136, 118, 198, 255);
                    if (rim != null) { rim.effectColor = new Color(1f, .98f, 1f, specific ? .9f : .7f); rim.effectDistance = new Vector2(1.5f, -1.5f); }
                    Color pale = new Color32(246, 242, 255, 255);
                    InterfaceElements.Icon(t, "gem", leftX, iconY, iconSize, pale);
                    Overlay(t, "Gem status mark", specific ? SolidRing() : DashedRing(), iconSize, pale).rectTransform.anchoredPosition = new Vector2(rightX, -iconY);
                    caption.color = Color.white;
                    break;
                }
                case GemState.Absent:
                    panel.color = new Color32(84, 58, 140, 255);
                    if (rim != null) { rim.effectColor = lavender; rim.effectDistance = new Vector2(1.5f, -1.5f); }
                    InterfaceElements.Icon(t, "cross", leftX + iconSize * .12f, iconY + iconSize * .12f, iconSize * .76f, lavender);
                    InterfaceElements.Icon(t, "cross", rightX + iconSize * .12f, iconY + iconSize * .12f, iconSize * .76f, lavender);
                    caption.color = new Color32(236, 228, 255, 255);
                    break;
                default:
                    panel.color = new Color32(26, 26, 31, 255);
                    if (rim != null) { rim.effectColor = new Color(.42f, .42f, .47f, .8f); rim.effectDistance = new Vector2(1.5f, -1.5f); }
                    Mark(t, leftX, iconY, iconSize);
                    Mark(t, rightX, iconY, iconSize);
                    caption.color = new Color32(190, 190, 198, 255);
                    break;
            }
        }

        private static void Mark(Transform parent, float x, float y, float size)
        {
            var mark = InterfaceElements.Text("Gem status mark", parent, "?", x, y, size, size, size * .9f, true, TextAlignmentOptions.Center);
            mark.color = new Color32(170, 170, 180, 255);
        }

        // ----- Generated sprites -----

        private const int Res = 256;

        private static Sprite Make(System.Func<float, float, Color> pixel, string name)
        {
            var texture = new Texture2D(Res, Res, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = name, filterMode = FilterMode.Trilinear };
            var pixels = new Color[Res * Res];
            for (int y = 0; y < Res; y++)
            for (int x = 0; x < Res; x++)
            {
                // Centre origin, radius 1 at the edge; 2×2 supersampling for clean edges.
                Color sum = Color.clear;
                for (int s = 0; s < 4; s++)
                {
                    float px = ((x + .25f + .5f * (s & 1)) / Res) * 2 - 1, py = ((y + .25f + .5f * (s >> 1)) / Res) * 2 - 1;
                    sum += pixel(px, py);
                }
                pixels[y * Res + x] = sum / 4;
            }
            texture.SetPixels(pixels); texture.Apply(true);
            return Sprite.Create(texture, new Rect(0, 0, Res, Res), new Vector2(.5f, .5f), 100);
        }

        private static float Edge(float distance, float limit) => distance <= limit ? 1 : 0;

        /// <summary>White disc, brighter at the top: tinted, it gives every node a soft vertical gradient.</summary>
        public static Sprite GradientDisc() => gradientDisc != null ? gradientDisc : gradientDisc = Make((x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > .985f) return Color.clear;
            float v = Mathf.Lerp(.62f, 1.08f, (y + 1) / 2) * (1 - .1f * r * r);
            return new Color(Mathf.Min(1, v), Mathf.Min(1, v), Mathf.Min(1, v), 1);
        }, "Node disc");

        public static Sprite SolidRing() => solidRing != null ? solidRing : solidRing = Make((x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            return r <= .985f && r >= .9f ? Color.white : Color.clear;
        }, "Node ring");

        public static Sprite DashedRing() => dashedRing != null ? dashedRing : dashedRing = Make((x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > .985f || r < .9f) return Color.clear;
            float a = (Mathf.Atan2(y, x) / (2 * Mathf.PI) + 1) % 1;
            return (a * 20) % 1 < .58f ? Color.white : Color.clear;
        }, "Node dashed ring");

        private static Sprite restoredDiamond;
        /// <summary>A symmetrical four-point diamond (up, down, left, right) with gently curved sides and softened tips.</summary>
        public static Sprite RestoredDiamond() => restoredDiamond != null ? restoredDiamond : restoredDiamond = Make((x, y) =>
        {
            const float p = .72f; // < 1: concave sides; the radius clamp rounds the tips
            float ax = Mathf.Abs(x) / .96f, ay = Mathf.Abs(y) / .96f;
            float s = Mathf.Pow(ax, p) + Mathf.Pow(ay, p);
            return s <= 1 && x * x + y * y <= .86f * .86f ? Color.white : Color.clear;
        }, "Restored diamond");

        /// <summary>
        /// The restored-sanctuary badge at a floor node's bottom-right: a gold four-point diamond with a dark rim and a
        /// light core (named "Restored check" for compatibility). Unrelated confirmation checkmarks are unchanged.
        /// </summary>
        public static Image RestoredBadge(Transform node, float size)
        {
            float badge = Mathf.Max(18, size * .38f);
            var shadow = InterfaceElements.Panel("Restored check", node, size - badge * .85f, size - badge * .85f, badge, badge, new Color(.12f, .07f, .02f, .85f));
            shadow.sprite = RestoredDiamond(); shadow.raycastTarget = false; shadow.preserveAspect = true;
            float inset = badge * .1f;
            var gem = InterfaceElements.Panel("Restored diamond", shadow.transform, inset, inset, badge - 2 * inset, badge - 2 * inset, RestoredGold);
            gem.sprite = RestoredDiamond(); gem.raycastTarget = false; gem.preserveAspect = true;
            float core = badge * .34f;
            var shine = InterfaceElements.Panel("Restored diamond core", shadow.transform, (badge - core) / 2, (badge - core) / 2, core, core, new Color(1f, .97f, .82f, .95f));
            shine.sprite = RestoredDiamond(); shine.raycastTarget = false; shine.preserveAspect = true;
            return shadow;
        }

        private static Sprite Facets6() => facets6 != null ? facets6 : facets6 = FacetRing(6, .62f);
        private static Sprite Facets12() => facets12 != null ? facets12 : facets12 = FacetRing(12, .7f);

        /// <summary>
        /// A cut-gem ring: outer and inner circles with the band between them divided into diagonal facets,
        /// alternately light and dark, over a soft vertical gradient. The centre stays clear for the number.
        /// </summary>
        private static Sprite FacetRing(int count, float inner) => Make((x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > .985f || r < inner) return Color.clear;
            float line = .028f;
            if (r > .985f - line || r < inner + line) return Color.white; // outer and inner rings
            float a = (Mathf.Atan2(y, x) / (2 * Mathf.PI) + 1) % 1 * count;
            int k = Mathf.FloorToInt(a);
            float u = a - k, v = (r - inner) / (.985f - inner);
            float diagonal = Mathf.Abs(u - v);
            if (diagonal < .05f || u < .035f) return new Color(1, 1, 1, .95f);  // facet edges
            bool upper = v > u;
            float shade = (k + (upper ? 1 : 0)) % 2 == 0 ? .95f : .58f;
            shade *= Mathf.Lerp(.8f, 1.1f, (y + 1) / 2);
            return new Color(Mathf.Min(1, shade), Mathf.Min(1, shade), Mathf.Min(1, shade), .9f);
        }, $"Node facets {count}");

        /// <summary>Rounded panel overlay, opaque at the left fading to clear at the right (9-sliced).</summary>
        private static Sprite PanelGradient()
        {
            if (panelGradient != null) return panelGradient;
            const int w = 128, h = 64, radius = 12;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Identity gradient" };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float cx = Mathf.Clamp(x + .5f, radius, w - radius), cy = Mathf.Clamp(y + .5f, radius, h - radius);
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(cx, cy));
                float fade = Mathf.Pow(1 - x / (w - 1f), 1.3f);
                texture.SetPixel(x, y, new Color(1, 1, 1, fade * Mathf.Clamp01(radius - d + .5f)));
            }
            texture.Apply();
            panelGradient = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(radius + 2, radius + 2, radius + 2, radius + 2));
            return panelGradient;
        }
    }
}
