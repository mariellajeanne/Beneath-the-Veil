using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Discovery feedback. New knowledge (see <see cref="BeneathTheVeil.Data.DiscoveryLog"/>) is announced once per
    /// chain of reasoning with "Wisdom deepens." beside the Journal icon, a soft white-gold edge pulse and a chime,
    /// and the Journal icon glows gold until every new discovery has been viewed. In the Journal each new element
    /// carries a small golden NEW label and glow; it is acknowledged only after it has stayed fully in view for a
    /// moment, everywhere it appears at once. Tabs show golden counters, and scroll views show "N NEW" pills that
    /// jump to new items above or below the visible area. Golden accents are reserved for new information.
    /// </summary>
    public partial class GameInterface
    {
        public const string WisdomMessage = "Wisdom deepens.";
        /// <summary>Seconds a NEW item must stay fully visible before it counts as viewed.</summary>
        public static float DiscoveryDwell = .8f;
        /// <summary>The discovery accent: a restrained, desaturated ivory-lavender (never healing gold or pure white).</summary>
        public static readonly Color NewGold = new Color32(226, 218, 240, 255);
        private float journalPulse;
        private const float HaloAlpha = .5f;
        private static Sprite edgeGlowRect, edgeGlowCircle;

        /// <summary>9-sliced rounded rectangle whose alpha peaks (about 0.5) at the edge and fades out within ~18 px.</summary>
        private static Sprite EdgeGlowRect
        {
            get
            {
                if (edgeGlowRect != null) return edgeGlowRect;
                const int n = 64, r = 10; const float band = 18f;
                var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Edge glow" };
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    // Signed distance to the rounded boundary (negative inside).
                    Vector2 q = new Vector2(Mathf.Abs(x + .5f - n / 2f), Mathf.Abs(y + .5f - n / 2f)) - new Vector2(n / 2f - r, n / 2f - r);
                    float sd = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - r;
                    float fromEdge = -sd;
                    float a = fromEdge < 0 ? 0 : Mathf.Pow(1 - Mathf.Clamp01(fromEdge / band), 2.2f) * .5f;
                    texture.SetPixel(x, y, new Color(1, 1, 1, a * Mathf.Clamp01(fromEdge + .5f)));
                }
                texture.Apply();
                edgeGlowRect = Sprite.Create(texture, new UnityEngine.Rect(0, 0, n, n), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
                return edgeGlowRect;
            }
        }

        /// <summary>Circular inner glow for floor nodes: brightest at the rim, clear in the middle.</summary>
        private static Sprite EdgeGlowCircle
        {
            get
            {
                if (edgeGlowCircle != null) return edgeGlowCircle;
                const int n = 128;
                var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Edge glow circle" };
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    float a = d > .98f ? 0 : Mathf.Pow(Mathf.Clamp01((d - .55f) / .43f), 2.2f) * .55f;
                    texture.SetPixel(x, y, new Color(1, 1, 1, a));
                }
                texture.Apply();
                edgeGlowCircle = Sprite.Create(texture, new UnityEngine.Rect(0, 0, n, n), new Vector2(.5f, .5f), 100);
                return edgeGlowCircle;
            }
        }

        private sealed class NewMarker
        {
            public string[] ids;
            public RectTransform target;
            public CanvasGroup badge;
            public Image halo;
            public float dwell;
            public bool fading;
        }

        [SerializeField] private AudioClip discoveryChime;
        private readonly List<NewMarker> newMarkers = new List<NewMarker>();
        private readonly List<(int tab, Image disc, TextMeshProUGUI count)> tabCounters = new List<(int, Image, TextMeshProUGUI)>();
        private readonly Dictionary<string, (Button button, TextMeshProUGUI label)> scrollPills = new Dictionary<string, (Button, TextMeshProUGUI)>();
        private Image journalGlow, journalRays;
        private Image journalUnreadBadge;
        private TextMeshProUGUI journalUnreadLabel;
        private float raysBoost, raysAngle;
        private static Sprite raySprite;
        private static readonly Color RayTint = new Color(.9f, .88f, 1f, 1f); // silver-lavender, never the healing gold
        public float JournalRaysAlpha => journalRays != null ? journalRays.color.a : 0f;
        public float JournalRaysScale => journalRays != null ? journalRays.rectTransform.localScale.x : 0f;
        public RectTransform JournalRaysRect => journalRays != null ? journalRays.rectTransform : null;
        private RectTransform wisdomToast;
        private Coroutine wisdomRoutine;
        private AudioSource discoveryAudio;
        private int pendingDiscoveries;
        private bool pendingSignificant;
        private float lastDiscoveryTime;

        public int WisdomAnnouncements { get; private set; }
        public int LastWisdomCount { get; private set; }
        public bool WisdomVisible => wisdomToast != null;
        /// <summary>Gap between the Wisdom toast and the top of the Journal corner widget (room for its glow and rays).</summary>
        public const float WisdomClearance = 56f;
        public float JournalGlowAlpha => journalGlow != null ? journalGlow.color.a : 0f;
        public int VisibleNewMarkers => newMarkers.Count(m => m.target != null && !m.fading);

        private RectTransform journalHudButton;

        private void BuildDiscoveryHud(RectTransform journalButton)
        {
            journalHudButton = journalButton;
            journalGlow = Panel("Journal discovery glow", journalButton.parent, 1776 - 34, 918 - 34, 162, 162, new Color(NewGold.r, NewGold.g, NewGold.b, 0));
            journalGlow.sprite = SoftGlow; journalGlow.raycastTarget = false;
            journalGlow.rectTransform.SetSiblingIndex(journalButton.GetSiblingIndex());
            var glowRect=journalGlow.rectTransform;
            glowRect.pivot=new Vector2(.5f,.5f);glowRect.anchorMin=glowRect.anchorMax=journalButton.anchorMin;
            glowRect.sizeDelta=journalButton.rect.size*1.18f;
            glowRect.anchoredPosition=journalButton.anchoredPosition+new Vector2((.5f-journalButton.pivot.x)*journalButton.rect.width,(.5f-journalButton.pivot.y)*journalButton.rect.height);
            journalGlow.sprite=Circle;
            journalUnreadBadge=Panel("Journal unread badge",journalButton, journalButton.rect.width-27,-8,36,36,Color.white);
            journalUnreadBadge.sprite=Circle;journalUnreadBadge.raycastTarget=false;
            journalUnreadLabel=Text("Journal unread count",journalUnreadBadge.transform,"",0,0,36,36,20,true,TextAlignmentOptions.Center);
            journalUnreadLabel.color=new Color(.23f,.16f,.30f,1);
            journalUnreadBadge.gameObject.SetActive(false);
            // Soft rotating rays centred exactly on the icon, behind the icon, its keycap and its label.
            journalRays = Panel("Journal discovery rays", journalButton.parent, 0, 0, 460, 460, new Color(RayTint.r, RayTint.g, RayTint.b, 0));
            journalRays.sprite = RaySprite; journalRays.raycastTarget = false;
            var rays = journalRays.rectTransform; rays.pivot = new Vector2(.5f, .5f);
            Vector3[] corners = new Vector3[4]; journalButton.GetLocalCorners(corners);
            rays.anchorMin = rays.anchorMax = journalButton.anchorMin;
            rays.anchoredPosition = journalButton.anchoredPosition + new Vector2((.5f - journalButton.pivot.x) * journalButton.rect.width, (.5f - journalButton.pivot.y) * journalButton.rect.height);
            int behind = journalGlow.rectTransform.GetSiblingIndex();
            foreach (string name in new[] { "Journal label", "Journal key outline" })
            { Transform part = journalButton.parent.Find(name); if (part != null) behind = Mathf.Min(behind, part.GetSiblingIndex()); }
            rays.SetSiblingIndex(behind);
            rays.localScale = Vector3.one * .8f;
            journalRays.gameObject.SetActive(false);
        }

        /// <summary>Broad soft rays: smooth angular lobes fading towards their outer ends and clear at the centre.</summary>
        private static Sprite RaySprite
        {
            get
            {
                if (raySprite != null) return raySprite;
                const int n = 256, rays = 9;
                var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Journal rays" };
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float dx = (x + .5f) / n * 2 - 1, dy = (y + .5f) / n * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float angle = Mathf.Atan2(dy, dx);
                    float lobe = Mathf.Pow(.5f + .5f * Mathf.Cos(angle * rays), 2.4f);
                    float outer = Mathf.Pow(Mathf.Clamp01(1 - r), 1.7f);
                    float inner = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, .3f, r));
                    texture.SetPixel(x, y, new Color(1, 1, 1, lobe * outer * inner));
                }
                texture.Apply();
                raySprite = Sprite.Create(texture, new UnityEngine.Rect(0, 0, n, n), new Vector2(.5f, .5f), 100);
                return raySprite;
            }
        }

        // ----- Announcement -----

        /// <summary>Called by the session with the discoveries one knowledge change produced; batched briefly.</summary>
        public void AnnounceDiscoveries(IReadOnlyCollection<string> ids)
        {
            pendingDiscoveries += ids.Count;
            pendingSignificant |= ids.Any(id => id.StartsWith("n:"));
            lastDiscoveryTime = Time.unscaledTime;
            RefreshDiscoveryCounters();
            if (wisdomRoutine == null) wisdomRoutine = StartCoroutine(WisdomAnnouncement());
        }

        private IEnumerator WisdomAnnouncement()
        {
            while (pendingDiscoveries > 0)
            {
                // One notice per chain of reasoning, after elixir feedback and any identity revelation.
                while (Time.unscaledTime - lastDiscoveryTime < .45f || identityReveal != null || session.Travelling || session.Cinematic
                       || IsModal || Time.time < identityRevealNotBefore) yield return null;
                int count = pendingDiscoveries; bool significant = pendingSignificant;
                pendingDiscoveries = 0; pendingSignificant = false;
                WisdomAnnouncements++; LastWisdomCount = count;
                // No full-screen vignette: the Journal icon itself brightens and pulses.
                journalPulse = significant ? 1.6f : 1.2f;
                raysBoost = 1f;
                if (discoveryChime != null)
                {
                    if (discoveryAudio == null)
                    {
                        discoveryAudio = gameObject.AddComponent<AudioSource>();
                        discoveryAudio.playOnAwake = false; discoveryAudio.spatialBlend = 0;
                        if (settings != null) settings.RegisterAudio(discoveryAudio, .3f); else discoveryAudio.volume = .3f;
                    }
                    discoveryAudio.pitch = significant ? 1f : 1.26f;
                    discoveryAudio.PlayOneShot(discoveryChime, significant ? 1.4f : 1f);
                }
                yield return ShowWisdom(count, significant);
            }
            wisdomRoutine = null;
        }

        private IEnumerator ShowWisdom(int count, bool significant)
        {
            if (wisdomToast != null) Destroy(wisdomToast.gameObject);
            // Safe area: the backing's bottom stays WisdomClearance above the Journal widget's top edge (its unread badge,
            // glow and J hint all sit below CornerHudTop), whatever the corner scale; the HUD canvas scales uniformly.
            // the interaction-prompt panel style (see PromptStylePanel), hugging its content and
            // right-aligned with the HUD margin; its bottom stays WisdomClearance above the Journal widget.
            const float padX = 18, padY = 14, rowH = 34, pillH = 30, gap = 12, lineGap = 4;
            var backing = PromptStylePanel("Wisdom deepens", hud, 0, 0, 300, 100);
            wisdomToast = backing.rectTransform;
            var group = wisdomToast.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0; group.interactable = group.blocksRaycasts = false;
            var message = Text("Wisdom message", wisdomToast, WisdomMessage, padX, padY, 400, rowH, 26, true, TextAlignmentOptions.MidlineLeft);
            float messageW = Mathf.Ceil(message.GetPreferredValues(WisdomMessage).x) + 2;
            message.rectTransform.sizeDelta = new Vector2(messageW, rowH);
            var number = Text("Wisdom count label", wisdomToast, $"+{count}", 0, 0, 80, pillH, 20, true, TextAlignmentOptions.Center);
            float pillW = Mathf.Max(48, Mathf.Ceil(number.GetPreferredValues(number.text).x) + 24);
            var pill = Panel("Wisdom count", wisdomToast, padX + messageW + gap, padY + (rowH - pillH) / 2, pillW, pillH, NewGold);
            pill.sprite = RoundedSprite; pill.type = Image.Type.Sliced; pill.raycastTarget = false;
            number.transform.SetParent(pill.transform, false);
            number.rectTransform.anchoredPosition = Vector2.zero; number.rectTransform.sizeDelta = new Vector2(pillW, pillH);
            number.color = Ink;
            float contentW = messageW + gap + pillW, height = padY * 2 + rowH;
            if (significant)
            {
                var detail = Text("Wisdom detail", wisdomToast, "Gemstone location confirmed", padX, padY + rowH + lineGap, 400, 28, 22, false, TextAlignmentOptions.MidlineLeft);
                detail.color = NewGold;
                float detailW = Mathf.Ceil(detail.GetPreferredValues(detail.text).x) + 2;
                detail.rectTransform.sizeDelta = new Vector2(detailW, 28);
                contentW = Mathf.Max(contentW, detailW); height += lineGap + 28;
            }
            float panelW = contentW + 2 * padX;
            wisdomToast.sizeDelta = new Vector2(panelW, height);
            wisdomToast.anchoredPosition = new Vector2(1920 - HudSideMargin - panelW, -(CornerHudTop - WisdomClearance - height));
            const float rise = .3f, hold = 2.4f, fall = .6f;
            for (float t = 0; t < rise + hold + fall; t += Time.unscaledDeltaTime)
            {
                group.alpha = t < rise ? Mathf.SmoothStep(0, 1, t / rise) : t < rise + hold ? 1 : 1 - Mathf.SmoothStep(0, 1, (t - rise - hold) / fall);
                pill.rectTransform.localScale = Vector3.one * (1 + .18f * Mathf.Sin(Mathf.Clamp01(t / .5f) * Mathf.PI));
                yield return null;
            }
            Destroy(wisdomToast.gameObject); wisdomToast = null;
        }

        /// <summary>
        /// New knowledge: the rays swell and brighten, then settle over a few seconds into a smaller, fainter slow
        /// rotation while anything remains unseen, and fade away completely once everything is acknowledged.
        /// </summary>
        private void UpdateJournalRays()
        {
            if (journalRays == null) return;
            float dt = Time.unscaledDeltaTime;
            bool unseen = session.Discoveries.UnseenCount > 0;
            if (!unseen) raysBoost = 0;
            raysBoost = Mathf.MoveTowards(raysBoost, 0, dt / 3.2f);
            float progress = 1-raysBoost;
            float burst = Mathf.Sin(progress*Mathf.PI);
            float target = unseen && raysBoost>0 ? .85f * burst : 0f;
            Color c = journalRays.color;
            // Rise quickly but smoothly, fall slowly: no flashing.
            c.a = target;
            journalRays.color = c;
            journalRays.gameObject.SetActive(c.a > .002f);
            if (c.a <= .002f) return;
            raysAngle = (raysAngle + dt * (7f + 5f * burst)) % 360f;
            var rays = journalRays.rectTransform;
            rays.localEulerAngles = new Vector3(0, 0, -raysAngle);
            float breathe = 1 + .03f * Mathf.Sin(Time.unscaledTime * 1.1f);
            rays.localScale = Vector3.one * (.55f + .75f * burst);
        }

        private void StopDiscoveryFeedback()
        {
            if (wisdomRoutine != null) StopCoroutine(wisdomRoutine);
            wisdomRoutine = null; pendingDiscoveries = 0; pendingSignificant = false; raysBoost = 0;
            if (journalRays != null) { journalRays.color = new Color(RayTint.r, RayTint.g, RayTint.b, 0); journalRays.gameObject.SetActive(false); }
            if (wisdomToast != null) Destroy(wisdomToast.gameObject);
            wisdomToast = null;
        }

        // ----- Journal markers -----

        /// <summary>
        /// Marks <paramref name="target"/> as new when any of <paramref name="ids"/> is unacknowledged: a golden NEW
        /// label at the given local position and, with <paramref name="glow"/>, a soft golden glow behind its content.
        /// </summary>
        private void MarkNew(RectTransform target, IEnumerable<string> ids, float badgeX, float badgeY, bool glow = true, bool round = false)
        {
            if (target == null || session == null) return;
            string[] fresh = ids.Where(session.Discoveries.IsNew).Distinct().ToArray();
            if (fresh.Length == 0) return;
            Image halo = null;
            if (glow)
            {
                // Edge-in inner glow: strongest at the boundary, fading to nothing toward the centre, drawn beneath the
                // element's own text and icons so they stay untouched.
                halo = Panel("New glow", target, 0, 0, target.sizeDelta.x, target.sizeDelta.y, new Color(NewGold.r, NewGold.g, NewGold.b, HaloAlpha));
                halo.sprite = round ? EdgeGlowCircle : EdgeGlowRect; halo.type = round ? Image.Type.Simple : Image.Type.Sliced;
                halo.raycastTarget = false; halo.rectTransform.SetAsFirstSibling();
            }
            var badge = Panel("NEW badge", target, badgeX, badgeY, 46, 20, NewGold);
            badge.sprite = RoundedSprite; badge.type = Image.Type.Sliced; badge.raycastTarget = false;
            var label = Text("NEW label", badge.transform, "NEW", 0, 0, 46, 20, 13, true, TextAlignmentOptions.Center);
            label.color = Ink; label.characterSpacing = 4;
            var group = badge.gameObject.AddComponent<CanvasGroup>(); group.interactable = group.blocksRaycasts = false;
            newMarkers.Add(new NewMarker { ids = fresh, target = target, badge = group, halo = halo });
        }

        /// <summary>NEW label centred just above a floor circle (routes, identities, unresolved gem locations).</summary>
        private void MarkNewCircle(Button circle, params string[] ids)
        {
            var rect = circle.GetComponent<RectTransform>();
            MarkNew(rect, ids, (rect.sizeDelta.x - 46) / 2, -24, true, true);
        }

        /// <summary>Unique unacknowledged discoveries a Journal tab shows (never anything unearned).</summary>
        private IEnumerable<string> TabDiscoveries(int tab)
        {
            var unseen = session.Discoveries.Unseen;
            switch (tab)
            {
                case 0: return unseen;
                case 1: return unseen.Where(id => id.StartsWith("n:") || id.StartsWith("g:") && GemUnresolved(int.Parse(id.Substring(2))));
                case 2: return unseen.Where(id => id.StartsWith("ins:") || id.StartsWith("v:"));
                case 3: return unseen.Where(id => id.StartsWith("i:"));
                default: return Enumerable.Empty<string>();
            }
        }

        private bool GemUnresolved(int floor) => session.Knowledge.Value($"g:{floor}") == true && session.Knowledge.KnownGem(floor) == null;

        public int TabDiscoveryCount(int tab) => TabDiscoveries(tab).Count();

        private void AddTabCounter(Transform tabButton, TextMeshProUGUI tabLabel, int tab)
        {
            float x = tabLabel.rectTransform.anchoredPosition.x + tabLabel.GetPreferredValues(tabLabel.text).x + 10;
            var disc = Panel("Tab discovery counter", tabButton, x, 18, 28, 28, NewGold);
            disc.sprite = Circle; disc.raycastTarget = false;
            var count = Text("Tab discovery count", disc.transform, "", 0, 0, 28, 28, 15, true, TextAlignmentOptions.Center);
            count.color = Ink;
            tabCounters.Add((tab, disc, count));
        }

        private void RefreshDiscoveryCounters()
        {
            tabCounters.RemoveAll(c => c.disc == null);
            foreach (var counter in tabCounters)
            {
                int n = TabDiscoveryCount(counter.tab);
                counter.disc.gameObject.SetActive(n > 0);
                counter.count.text = n > 99 ? "99" : n.ToString();
            }
        }

        private void ResetJournalMarkers()
        {
            newMarkers.Clear();
            tabCounters.Clear();
            scrollPills.Clear();
        }

        /// <summary>Compact "N NEW" pills at the edges of the Journal's scroll view (left/right only if it scrolls sideways).</summary>
        private void BuildScrollPills(float x, float y, float w, float h)
        {
            void Pill(string direction, float cx, float cy, float angle)
            {
                // NEW on the left; the count and a solid, tailless triangle grouped on the right; all three
                // vertically centred in the unchanged pill (background, border, size and click).
                const float W = 140, H = 36, Tri = 22, TriH = 13, Pad = 14, Space = 8;
                var button = Button("New " + direction, overlay, "", cx - W / 2, cy - H / 2, W, H, () => ScrollToNew(direction));
                button.image.color = NewGold;
                var rim = button.GetComponent<FrameBorder>(); if (rim != null) rim.effectColor = new Color(.35f, .25f, .05f, .8f);
                var caption = button.GetComponentInChildren<TextMeshProUGUI>();
                caption.text = "NEW"; caption.name = "New caption";
                caption.rectTransform.sizeDelta = new Vector2(56, H); caption.rectTransform.anchoredPosition = new Vector2(Pad, 0);
                caption.fontSize = 17; caption.color = Ink; caption.alignment = TextAlignmentOptions.MidlineLeft;
                float triangleX = W - Pad - Tri / 2;
                var count = Text("New count", button.transform, "", triangleX - Tri / 2 - Space - 44, 0, 44, H, 17, false, TextAlignmentOptions.MidlineRight);
                count.fontStyle = FontStyles.Bold; count.color = Ink; count.raycastTarget = false;
                var holder = Rect("New arrow", button.transform, 0, 0, Tri, TriH);
                holder.pivot = new Vector2(.5f, .5f); holder.anchoredPosition = new Vector2(triangleX, -H / 2);
                var triangle = Panel("New triangle", holder, 0, 0, Tri, TriH, Ink); triangle.sprite = GuideTriangleSprite(); triangle.raycastTarget = false;
                Stretch(triangle.rectTransform, 0, 0);
                // The triangle points down at rest; it turns towards the other edges for the up / left / right pills.
                holder.localEulerAngles = new Vector3(0, 0, angle + 90);
                button.gameObject.SetActive(false);
                scrollPills[direction] = (button, count);
            }
            Pill("up", x + w / 2, y + 26, 90);
            Pill("down", x + w / 2, y + h - 26, -90);
            if (journalScroll != null && journalScroll.horizontal)
            {
                Pill("left", x + 86, y + h / 2, 180);
                Pill("right", x + w - 86, y + h / 2, 0);
            }
        }

        private static UnityEngine.Rect WorldRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return UnityEngine.Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        private string Direction(UnityEngine.Rect item, UnityEngine.Rect view)
        {
            if (item.yMin >= view.yMax - .5f) return "up";
            if (item.yMax <= view.yMin + .5f) return "down";
            if (item.xMax <= view.xMin + .5f) return "left";
            if (item.xMin >= view.xMax - .5f) return "right";
            return null;
        }

        /// <summary>Per frame: Journal icon glow, NEW dwell and acknowledgement, and the off-screen pills.</summary>
        private void UpdateDiscoveries()
        {
            if (journalGlow != null)
            {
                // A brief soft pulse when knowledge arrives, then a faint steady highlight until it has been viewed.
                float persistent = session.Discoveries.UnseenCount > 0 ? .14f : 0f;
                float pulse = 0;
                if (journalPulse > 0)
                {
                    journalPulse = Mathf.Max(0, journalPulse - Time.unscaledDeltaTime);
                    pulse = .45f * Mathf.Abs(Mathf.Sin(journalPulse * Mathf.PI * 1.25f)) * Mathf.Clamp01(journalPulse);
                }
                Color c = Color.white; c.a = persistent;
                journalGlow.color = c;
                journalGlow.rectTransform.localScale=Vector3.one*(1+.045f*Mathf.Sin(Time.unscaledTime*1.8f));
                int unread=session.Discoveries.UnseenCount;
                journalUnreadBadge.gameObject.SetActive(unread>0);
                journalUnreadLabel.text=unread>99?"99+":unread.ToString();
            }
            UpdateJournalRays();
            newMarkers.RemoveAll(m => m.target == null);
            if (screen != "journal" || journalScroll == null) return;
            UnityEngine.Rect view = WorldRect(journalScroll.viewport);
            var ahead = new Dictionary<string, HashSet<string>>();
            foreach (NewMarker marker in newMarkers)
            {
                if (marker.fading) continue;
                if (!marker.ids.Any(session.Discoveries.IsNew)) { StartCoroutine(FadeMarker(marker)); continue; } // viewed elsewhere
                UnityEngine.Rect item = WorldRect(marker.target);
                bool scrolled = marker.target.IsChildOf(journalScroll.content);
                bool fully = !scrolled || view.Contains(item.min) && view.Contains(item.max);
                // Rows that scroll sideways inside the Journal (Route Planner) must also show the item in their own view.
                var row = marker.target.GetComponentInParent<ScrollRect>();
                if (fully && row != null && row != journalScroll)
                {
                    UnityEngine.Rect rowView = WorldRect(row.viewport);
                    if (!(rowView.Contains(item.min) && rowView.Contains(item.max))) { marker.dwell = 0; continue; }
                }
                if (fully)
                {
                    marker.dwell += Time.unscaledDeltaTime;
                    if (marker.dwell >= DiscoveryDwell) { session.Discoveries.Acknowledge(marker.ids); RefreshDiscoveryCounters(); StartCoroutine(FadeMarker(marker)); }
                    continue;
                }
                marker.dwell = 0;
                string direction = Direction(item, view);
                if (direction == null) continue;
                if (!ahead.TryGetValue(direction, out var set)) ahead[direction] = set = new HashSet<string>();
                foreach (string id in marker.ids) if (session.Discoveries.IsNew(id)) set.Add(id);
            }
            foreach (var pill in scrollPills)
            {
                if (pill.Value.button == null) continue;
                int n = ahead.TryGetValue(pill.Key, out var set) ? set.Count : 0;
                pill.Value.button.gameObject.SetActive(n > 0);
                pill.Value.label.text = n.ToString();
            }
        }

        /// <summary>The element briefly brightens as it is acknowledged, then its NEW label and glow fade out.</summary>
        private IEnumerator FadeMarker(NewMarker marker)
        {
            marker.fading = true;
            const float duration = 1f;
            for (float t = 0; t < duration && marker.target != null; t += Time.unscaledDeltaTime)
            {
                float k = t / duration;
                if (marker.halo != null) marker.halo.color = new Color(NewGold.r, NewGold.g, NewGold.b, HaloAlpha + .35f * Mathf.Sin(Mathf.Min(1, k * 2) * Mathf.PI) * (1 - k) - HaloAlpha * k);
                if (marker.badge != null) { marker.badge.alpha = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01((k - .35f) / .65f)); marker.badge.transform.localScale = Vector3.one * (1 + .15f * Mathf.Sin(Mathf.Min(1, k * 2.5f) * Mathf.PI)); }
                yield return null;
            }
            if (marker.halo != null) Destroy(marker.halo.gameObject);
            if (marker.badge != null) Destroy(marker.badge.gameObject);
        }

        /// <summary>Smoothly scrolls to the nearest new item in that direction and highlights it.</summary>
        private void ScrollToNew(string direction)
        {
            if (journalScroll == null) return;
            UnityEngine.Rect view = WorldRect(journalScroll.viewport);
            NewMarker nearest = newMarkers.Where(m => !m.fading && m.target != null && m.ids.Any(session.Discoveries.IsNew) && Direction(WorldRect(m.target), view) == direction)
                .OrderBy(m => Vector2.Distance(WorldRect(m.target).center, view.center)).FirstOrDefault();
            if (nearest == null) return;
            InterruptJournalNavigation();
            journalNavigation = StartCoroutine(ScrollToMarker(nearest));
        }

        private IEnumerator ScrollToMarker(NewMarker marker)
        {
            Canvas.ForceUpdateCanvases();
            journalScroll.StopMovement();
            RectTransform content = journalScroll.content, viewport = journalScroll.viewport;
            Vector3 centre = content.InverseTransformPoint(WorldRect(marker.target).center);
            Vector2 start = journalScroll.normalizedPosition, goal = start;
            float maxY = Mathf.Max(1, content.rect.height - viewport.rect.height), maxX = Mathf.Max(1, content.rect.width - viewport.rect.width);
            if (journalScroll.vertical) goal.y = 1 - Mathf.Clamp01((content.rect.yMax - centre.y - viewport.rect.height / 2) / maxY);
            if (journalScroll.horizontal) goal.x = Mathf.Clamp01((centre.x - content.rect.xMin - viewport.rect.width / 2) / maxX);
            for (float t = 0; t < .4f; t += Time.unscaledDeltaTime)
            {
                journalScroll.normalizedPosition = Vector2.Lerp(start, goal, 1 - Mathf.Pow(1 - t / .4f, 3));
                yield return null;
            }
            journalScroll.normalizedPosition = goal;
            journalNavigation = null;
            // A brief golden flash on the item just brought into view.
            for (float t = 0; t < .6f && marker.halo != null && !marker.fading; t += Time.unscaledDeltaTime)
            {
                marker.halo.color = new Color(NewGold.r, NewGold.g, NewGold.b, HaloAlpha + .3f * Mathf.Sin(t / .6f * Mathf.PI));
                yield return null;
            }
        }
    }
}
