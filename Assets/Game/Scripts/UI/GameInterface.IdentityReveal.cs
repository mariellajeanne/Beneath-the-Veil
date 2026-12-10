using System.Collections;
using System.Collections.Generic;
using BeneathTheVeil.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Floor identity revelation: when the floor the player stands on changes from Unknown to Light or Night
    /// (by elixir or by deduction), a sun or crescent moon rises at the centre of the screen with the identity
    /// and its meaning, the screen edges glow warm (Light) or darken violet (Night), a chime plays, and the
    /// bottom-left floor indicator takes on the identity's styling. About three seconds; play is never paused.
    /// It waits for elixir feedback, travel and open screens to finish so effects never compete.
    /// </summary>
    public partial class GameInterface
    {
        public const string LightRevelation = "This floor speaks the truth.", NightRevelation = "This floor speaks in lies.";
        public const float IdentityRevealDuration = 2.92f; // twice as fast (1.07 s entrance, 1.5 s hold, .35 s fade)
        private static readonly Color RevealGold = new Color32(255, 212, 128, 255);
        private static readonly Color RevealViolet = new Color32(176, 138, 255, 255);
        /// <summary>bright golden-yellow (Light) and vivid purple (Night) for the reveal card.</summary>
        private static readonly Color RevealSun = new Color32(255, 214, 72, 255), RevealAmethyst = new Color32(196, 112, 255, 255);

        private readonly Queue<(int floor, bool light, AudioClip sound)> identityQueue = new Queue<(int, bool, AudioClip)>();
        private Coroutine identityReveal;
        private RectTransform identityRoot;
        private Image floorDisc, floorDiscRing;
        private FrameBorder floorDiscBorder;
        private Image floorDiscOutline;
        private string floorDiscKey;
        private CanvasGroup floorSunBadge, floorMoonBadge;
        private AudioSource identityAudio;
        /// <summary>Floor whose HUD indicator is currently animating (RefreshHud leaves it alone meanwhile).</summary>
        private int identityRevealFloor = -1;
        /// <summary>Elixir feedback sets this so the revelation follows it instead of overlapping.</summary>
        private float identityRevealNotBefore;

        public bool IdentityRevealActive => identityRoot != null;
        /// <summary>A reveal is queued (waiting for its delay, a closed inscription, travel or a menu).</summary>
        public bool IdentityRevealPending => identityPending.Count > 0;
        public int IdentityRevealsPlayed { get; private set; }

        private void BuildFloorIdentityBadges(Image disc, FrameBorder border)
        {
            floorDisc = disc; floorDiscBorder = border;
            // The disc uses the shared floor-node outline overlays; a rectangular frame component must never draw here.
            if (border != null) border.enabled = false;
            disc.preserveAspect = true;
            // A soft glow behind the disc (a sibling drawn first), so the pulse never covers the number.
            floorDiscRing = Panel("Floor identity ring", disc.transform.parent, 51 - 30, 918 - 30, 154, 154, new Color(1, 1, 1, 0));
            floorDiscRing.sprite = SoftGlow; floorDiscRing.raycastTarget = false;
            floorDiscRing.rectTransform.SetSiblingIndex(disc.transform.GetSiblingIndex());
            floorSunBadge = Badge("Floor identity sun", "sun", RevealGold);
            if (isActiveAndEnabled) StartCoroutine(PrewarmIdentityArt());
            floorMoonBadge = Badge("Floor identity moon", "moon", RevealViolet);

            CanvasGroup Badge(string name, string kind, Color color)
            {
                var badge = Panel(name, disc.transform, 66, -8, 36, 36, Ink);
                badge.sprite = Circle; badge.raycastTarget = false;
                var rim = badge.gameObject.AddComponent<FrameBorder>(); rim.effectColor = color; rim.effectDistance = new Vector2(1.5f, -1.5f);
                Icon(badge.transform, kind, 7, 7, 22, color);
                var group = badge.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0;
                group.interactable = group.blocksRaycasts = false;
                return group;
            }
        }

        /// <summary>Neutral (k = 0) to the identity's styling (k = 1) for the HUD floor indicator.</summary>
        private void StyleFloorDisc(KnowledgeState identity, float k)
        {
            if (floorDisc == null) return;
            // Shared identity palette (KnowledgeVisuals): slate while unknown, amber-gold or amethyst once established.
            bool known = identity != KnowledgeState.Unknown, light = identity == KnowledgeState.ConfirmedLight;
            Color neutralFill = KnowledgeVisuals.UnknownFill, neutralBorder = KnowledgeVisuals.UnknownBorder, neutralText = KnowledgeVisuals.UnknownText;
            floorDisc.sprite = KnowledgeVisuals.GradientDisc();
            floorDisc.color = known ? Color.Lerp(neutralFill, KnowledgeVisuals.Fill(identity), k) : neutralFill;
            Color border = known ? Color.Lerp(neutralBorder, KnowledgeVisuals.BorderOf(identity), k) : neutralBorder;
            // Sanctuary outline (dashed / solid / faceted / restored), rebuilt only when that knowledge changes.
            FloorKnowledge knowledge = FloorKnowledgeOf(session.CurrentFloor);
            string key = $"{session.CurrentFloor}:{knowledge.sanctuary}:{knowledge.restored}";
            if (floorDiscOutline == null || key != floorDiscKey)
            {
                floorDiscKey = key;
                floorDiscOutline = KnowledgeVisuals.NodeOutline(floorDisc.transform, knowledge, floorDisc.rectTransform.sizeDelta.x, border);
                floorNumber.fontSize = knowledge.sanctuary == true ? 43 * .86f : 43;
            }
            if (!(knowledge.sanctuary == true && knowledge.restored)) floorDiscOutline.color = border;
            floorNumber.color = known ? Color.Lerp(neutralText, KnowledgeVisuals.TextOf(identity), k) : neutralText;
            floorSunBadge.alpha = light ? k : 0;
            floorMoonBadge.alpha = known && !light ? k : 0;
        }

        /// <summary>gameplay deductions reveal 0.7 s after the deduction.</summary>
        public const float IdentityRevealDelay = .7f;
        /// <summary>an identity learned by reading an inscription is revealed on whichever
        /// comes first: two seconds after the inscription became readable, or the moment the inscription is closed.
        /// Other deductions keep <see cref="IdentityRevealDelay"/>.</summary>
        public const float IdentityRevealAfterReading = 2f;

        private struct PendingIdentity { public int floor; public bool light; public AudioClip sound; public float at; public bool inscription; public string reason; }
        private readonly List<PendingIdentity> identityPending = new List<PendingIdentity>();
        private readonly HashSet<int> identityRevealedFloors = new HashSet<int>();

        /// <summary>
        /// Queues the revelation for the floor just identified. Knowledge, indicators and the Journal update at once
        /// (GameSession); only the presentation waits. Each floor is revealed once; pending reveals survive blockers.
        /// </summary>
        public void RevealFloorIdentity(int floor, bool light, AudioClip sound)
        {
            if (identityRevealedFloors.Contains(floor) || identityPending.Exists(e => e.floor == floor)) return;
            bool reading = session != null && session.Player != null && session.Player.PromptUI.IsReading;
            // the explanation is captured now, from the evidence that established this floor.
            string reason = session != null ? IdentityReasoning.Explain(session.Knowledge, floor) : null;
            identityPending.Add(new PendingIdentity { floor = floor, light = light, sound = sound, at = Time.time, inscription = reading, reason = reason });
            identityQueue.Enqueue((floor, light, sound));
            if (!IdentityArtReady && identityArtJobs == null) StartCoroutine(PrewarmIdentityArt()); // prepared while it waits
            if (identityReveal == null) identityReveal = StartCoroutine(PlayIdentityReveals());
        }

        private IEnumerator PlayIdentityReveals()
        {
            while (identityPending.Count > 0)
            {
                var next = identityPending[0];
                bool current = session.CurrentFloor == next.floor;
                if (current) { identityRevealFloor = next.floor; StyleFloorDisc(KnowledgeState.Unknown, 0); } // held neutral until shown
                bool closed = false;
                while (true)
                {
                    var prompt = session.Player != null ? session.Player.PromptUI : null;
                    bool reading = prompt != null && prompt.IsReading;
                    float notBefore;
                    if (next.inscription)
                    {
                        // Closing the inscription releases the reveal at once (latched: reopening never re-arms it);
                        // otherwise it follows two seconds of reading, counted from when the panel became readable.
                        if (!reading) closed = true;
                        notBefore = closed ? 0f : Mathf.Max(next.at, prompt.ReadableSince) + IdentityRevealAfterReading;
                    }
                    else notBefore = next.at + IdentityRevealDelay;
                    notBefore = Mathf.Max(notBefore, identityRevealNotBefore);
                    // A previous floor's explanation is never replaced or overlapped before it has been read.
                    if (!IsModal && !session.Travelling && !session.Cinematic && Time.time >= notBefore && reasoningRoot == null) break;
                    yield return null;
                }
                identityPending.RemoveAt(0);
                if (identityQueue.Count > 0) identityQueue.Dequeue();
                identityRevealedFloors.Add(next.floor);
                yield return IdentityReveal(next.floor, next.light, next.sound, next.reason);
            }
            identityRevealFloor = -1;
            identityReveal = null;
        }

        /// <summary>
        /// one large circle (about 61% of the screen height) holds the reveal: a large sun or
        /// moon, LIGHT FLOOR / NIGHT FLOOR in a thick serif, and the floor number. The disc is a smooth radial gradient
        /// with one thin luminous outline (high-resolution, anti-aliased sprites). A full-viewport purple-black radial
        /// gradient (about 75% at the centre to 90% at the edges, at any aspect ratio) dims the HUD, the guide and any
        /// open inscription. Rays, slow motes and a bloom stay behind and around the circle. Sequence (about 2.9 s):
        /// darken, circle, rays / bloom, symbol, text, ~1.5 s hold, fade. A small plaque beneath adds the sanctuary
        /// knowledge when established.
        /// </summary>
        private IEnumerator IdentityReveal(int floor, bool light, AudioClip sound, string reason = null)
        {
            IdentityRevealsPlayed++;
            LastIdentityReason = reason;
            RevealResultMarker.Suppressed = true;
            bool current = session.CurrentFloor == floor;
            Color tone = light ? RevealSun : RevealAmethyst;
            Color outline = light ? new Color32(255, 246, 222, 255) : new Color32(236, 226, 255, 255);
            Color fill = light ? new Color32(30, 23, 10, 250) : new Color32(19, 9, 32, 250);
            bool still = settings != null && settings.NauseaDistortion != 0; // motion comfort: fades only
            identityRoot = Rect("Identity revelation", design, 0, 0, 1920, 1080);
            identityRoot.SetAsLastSibling(); // above the HUD, the guide and notices
            var group = identityRoot.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 1; group.interactable = group.blocksRaycasts = false;

            const float R = 330; // circle radius: 660 of 1080 high
            // The dim covers the whole game viewport (not just the 16:9 design rect), at any aspect ratio or scale.
            var dim = Panel("Identity dim", identityRoot, 0, 0, 1920, 1080, Color.white);
            dim.sprite = RevealGradient(); dim.raycastTarget = false;
            dim.gameObject.AddComponent<ViewportCover>();
            float top = TransientTop("identity", 2 * R + 40, 2 * R + 110, 150);
            float cy = top + R;

            var emblem = Rect("Identity emblem", identityRoot, 960, cy, 0, 0);
            var bloom = Panel("Identity glow", emblem, -R * 1.9f, -R * 1.9f, R * 3.8f, R * 3.8f, new Color(tone.r, tone.g, tone.b, 0));
            bloom.sprite = SoftGlow; bloom.raycastTarget = false;
            var rays = Rect("Identity rays", emblem, 0, 0, 0, 0);
            var rayImages = new List<Image>();
            for (int i = 0; i < 16; i++)
            {
                var ray = Panel("Identity ray", rays, 0, 0, i % 2 == 0 ? 22 : 12, 10, new Color(tone.r, tone.g, tone.b, 0));
                ray.sprite = SoftGlow; ray.raycastTarget = false;
                ray.rectTransform.pivot = new Vector2(.5f, 0); ray.rectTransform.anchoredPosition = Vector2.zero;
                ray.rectTransform.localRotation = Quaternion.Euler(0, 0, i * 22.5f + 11.25f);
                rayImages.Add(ray);
            }
            var motes = new List<(Image image, float angle, float radius, float speed, float phase)>();
            var random = new System.Random(floor * 31 + (light ? 1 : 2));
            for (int i = 0; i < 24; i++)
            {
                float size = 5 + (float)random.NextDouble() * 7;
                var mote = Panel("Identity mote", emblem, 0, 0, size, size, new Color(tone.r, tone.g, tone.b, 0));
                mote.sprite = Circle; mote.raycastTarget = false;
                motes.Add((mote, (float)random.NextDouble() * Mathf.PI * 2, R + 34 + (float)random.NextDouble() * 200, .08f + (float)random.NextDouble() * .12f, (float)random.NextDouble() * 6));
            }

            var disc = Rect("Identity disc", emblem, 0, 0, 0, 0);
            // A soft luminous halo just outside the outline, then the gradient disc and its single thin ring.
            var halo = Panel("Identity halo", disc, -R * 1.18f, -R * 1.18f, R * 2.36f, R * 2.36f, new Color(tone.r, tone.g, tone.b, 0));
            halo.sprite = SoftGlow; halo.raycastTarget = false;
            var backing = Panel("Identity backing", disc, -R, -R, 2 * R, 2 * R, Color.white);
            backing.sprite = RevealDisc(light); backing.raycastTarget = false;
            float ringSize = 2 * R * RingScale;
            var ring = Panel("Identity ring", disc, -ringSize / 2, -ringSize / 2, ringSize, ringSize, outline);
            ring.sprite = RevealCircleRing(); ring.raycastTarget = false;
            var symbol = Rect("Identity symbol", disc, 0, -88, 0, 0);
            var symbolImage = Panel("Identity symbol art", symbol, -118, -118, 236, 236, tone);
            symbolImage.sprite = light ? RevealSunSprite() : RevealMoonSprite(); symbolImage.raycastTarget = false;
            var symbolGroup = symbol.gameObject.AddComponent<CanvasGroup>();

            TextMeshProUGUI Line(string name, string text, float y, float h, float size, Color color, float spacing)
            {
                var line = Text(name, disc, text, -300, y, 600, h, size, false, TextAlignmentOptions.Center);
                line.fontStyle = FontStyles.Bold; line.color = color; line.characterSpacing = spacing;
                line.outlineWidth = 0; line.textWrappingMode = TextWrappingModes.NoWrap;
                line.rectTransform.pivot = new Vector2(.5f, .5f);
                line.rectTransform.anchoredPosition += new Vector2(300, -h / 2); // centre pivot (for scaling), same place
                line.gameObject.AddComponent<CanvasGroup>().alpha = 0;
                return line;
            }
            var title = Line("Identity title", light ? "LIGHT FLOOR" : "NIGHT FLOOR", 52, 92, 70, tone, 2);
            // A thick, elegant serif for the title (glyph weight from the SDF, never an outline or blur).
            if (NarrativeFont != null) { title.font = NarrativeFont; title.fontSharedMaterial = RevealTitleMaterial(NarrativeFont); }
            {
                // Keep the title well inside the circle: no wider than 80% of the chord at its outer edge.
                float edgeY = 52 + 92 - 14, chord = 2 * Mathf.Sqrt(Mathf.Max(0, R * R - edgeY * edgeY));
                float natural = title.GetPreferredValues(title.text).x;
                if (natural > chord * .8f) title.fontSize = Mathf.Floor(title.fontSize * chord * .8f / natural);
            }
            var number = Line("Identity floor", $"Floor {floor:00}", 146, 56, 42, new Color(1, 1, 1, .96f), 1);

            // the reasoning panel beneath the circle explains the evidence (built from the actual facts).
            // It has its own layer, so it stays where it is, readable, after the circle and the dim have faded.
            CanvasGroup plaqueGroup = null, reasoningGroup = null;
            RectTransform reasoningLayer = null;
            float lingerFor = 0;
            Rect plaqueRect = default;
            if (!string.IsNullOrEmpty(reason))
            {
                reasoningLayer = Rect("Identity reasoning", design, 0, 0, 1920, 1080);
                reasoningLayer.SetAsLastSibling();
                reasoningGroup = reasoningLayer.gameObject.AddComponent<CanvasGroup>();
                reasoningGroup.interactable = reasoningGroup.blocksRaycasts = false;
                var label = Text("Identity plaque text", reasoningLayer, reason, 0, 0, 10, 10, IdentityReasonFont, false, TextAlignmentOptions.TopLeft);
                label.fontStyle = FontStyles.Normal; label.outlineWidth = 0; label.richText = true;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                const float iconSize=26, iconGap=10, iconSlot=iconSize+iconGap;
                float textW = Mathf.Min(IdentityReasonMaxWidth-iconSlot, label.GetPreferredValues(reason).x + 2);
                label.textWrappingMode = TextWrappingModes.Normal;
                float textH = label.GetPreferredValues(reason, textW, 0).y;
                float w = textW + iconSlot + 2 * IdentityReasonPadX, h = textH + 2 * IdentityReasonPadY;
                plaqueRect = new Rect(960 - w / 2, cy + R + 26, w, h);
                var plaque = Panel("Identity plaque", reasoningLayer, plaqueRect.x, plaqueRect.y, w, h, new Color(fill.r, fill.g, fill.b, .96f));
                plaque.sprite = RoundedSprite; plaque.type = Image.Type.Sliced; plaque.raycastTarget = false;
                var pr = plaque.rectTransform; var corner = pr.anchoredPosition; // centred pivot: its entrance scales about its centre
                pr.pivot = new Vector2(.5f, .5f); pr.anchoredPosition = corner + new Vector2(w / 2, -h / 2);
                var rim = plaque.gameObject.AddComponent<FrameBorder>(); rim.effectColor = new Color(outline.r, outline.g, outline.b, .7f); rim.effectDistance = new Vector2(1.5f, -1.5f);
                label.transform.SetParent(plaque.transform, false);
                var lr = label.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
                lr.offsetMin = new Vector2(IdentityReasonPadX+iconSlot, IdentityReasonPadY); lr.offsetMax = new Vector2(-IdentityReasonPadX, -IdentityReasonPadY);
                label.color = new Color(1, 1, 1, .94f);
                label.ForceMeshUpdate();
                float capCentre=-IdentityReasonFont*.6f;
                foreach(var glyph in label.textInfo.characterInfo)if(glyph.isVisible){capCentre=(glyph.topLeft.y+glyph.baseLine)*.5f;break;}
                Icon(label.transform,"bulb",-iconSlot,-capCentre-iconSize/2,iconSize,label.color);
                plaqueGroup = plaque.gameObject.AddComponent<CanvasGroup>(); plaqueGroup.alpha = 0;
                lingerFor = IdentityReasonLinger(reason);
            }

            if (sound != null)
            {
                if (identityAudio == null)
                {
                    identityAudio = gameObject.AddComponent<AudioSource>();
                    identityAudio.playOnAwake = false; identityAudio.spatialBlend = 0;
                    if (settings != null) settings.RegisterAudio(identityAudio, .55f); else identityAudio.volume = .55f;
                }
                identityAudio.pitch = light ? 1.12f : .84f; // brighter and rising / lower and resonant
                identityAudio.PlayOneShot(sound);
            }

            float Stage(float t, float start, float length) => Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - start) / length));
            void Reveal(Component c, float k, float from)
            {
                c.GetComponent<CanvasGroup>().alpha = k;
                c.transform.localScale = Vector3.one * (still ? 1f : Mathf.Lerp(from, 1f, k));
            }
            // every stage at twice the previous speed (entrance ~1.07 s, hold 1.5 s, fade .35 s).
            const float hold = IdentityRevealHold, fall = IdentityRevealFade, settled = IdentityRevealEntrance;
            float t = 0;
            while (t < IdentityRevealDuration)
            {
                // A menu opened mid-reveal: hide and resume afterwards rather than drawing over it.
                if (IsModal) { group.alpha = 0; if (reasoningGroup != null) reasoningGroup.alpha = 0; RevealResultMarker.Suppressed = true; yield return null; continue; }
                if (reasoningGroup != null) reasoningGroup.alpha = 1;
                group.alpha = t < settled + hold ? 1 : 1 - Mathf.SmoothStep(0, 1, (t - settled - hold) / fall);
                float darken = Stage(t, 0, .22f), circle = Stage(t, .12f, .25f), open = Stage(t, .3f, .35f), sym = Stage(t, .47f, .25f);
                dim.color = new Color(1, 1, 1, darken);
                backing.color = new Color(1, 1, 1, circle);
                ring.color = new Color(outline.r, outline.g, outline.b, circle);
                halo.color = new Color(tone.r, tone.g, tone.b, .38f * circle);
                disc.localScale = Vector3.one * (still ? 1f : Mathf.Lerp(.86f, 1f, circle) + .008f * Mathf.Sin(t * 4.4f) * open);
                Reveal(symbol, sym, .7f);
                Reveal(title, Stage(t, .62f, .25f), .9f);
                Reveal(number, Stage(t, .72f, .25f), .9f);
                if (plaqueGroup != null) Reveal(plaqueGroup, Stage(t, .82f, .25f), .94f);

                // Behind / around the circle only: the opaque disc keeps rays, bloom and motes off the text.
                bloom.color = new Color(tone.r, tone.g, tone.b, (light ? .34f : .42f) * open * (.88f + .12f * Mathf.Sin(t * 4.8f)));
                bloom.rectTransform.localScale = Vector3.one * Mathf.Lerp(.75f, 1f, open);
                rays.localRotation = Quaternion.Euler(0, 0, still ? 0 : -t * 8f);
                float rayLength = R + Mathf.Lerp(still ? 130 : 20, 150, open) + (still ? 0 : 14 * Mathf.Sin(t * 3.2f));
                for (int i = 0; i < rayImages.Count; i++)
                {
                    var r = rayImages[i].rectTransform;
                    r.sizeDelta = new Vector2(r.sizeDelta.x, rayLength * (i % 2 == 0 ? 1f : .86f));
                    rayImages[i].color = new Color(tone.r, tone.g, tone.b, (.4f + .15f * Mathf.Sin(t * 4.8f + i)) * open);
                }
                foreach (var m in motes)
                {
                    float angle = m.angle + (still ? 0 : t * m.speed);
                    float radius = m.radius + (still ? 0 : 8 * Mathf.Sin(t * 1.6f + m.phase));
                    m.image.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                    float twinkle = .55f + .45f * Mathf.Sin(t * 3.6f + m.phase);
                    m.image.color = new Color(Mathf.Lerp(tone.r, 1, .4f), Mathf.Lerp(tone.g, 1, .4f), Mathf.Lerp(tone.b, 1, .4f), open * twinkle * .8f);
                }

                // The HUD floor indicator turns with the revelation (only when it is this floor's indicator).
                if (current && session.CurrentFloor == floor)
                {
                    float s = Stage(t, .62f, .55f);
                    StyleFloorDisc(light ? KnowledgeState.ConfirmedLight : KnowledgeState.ConfirmedNight, s);
                    float pulseRing = Mathf.Clamp01((t - .62f) / .65f);
                    floorDiscRing.color = new Color(tone.r, tone.g, tone.b, .7f * Mathf.Sin(pulseRing * Mathf.PI));
                    floorDiscRing.rectTransform.localScale = Vector3.one * Mathf.Lerp(.85f, 1.2f, pulseRing);
                }
                t += t <= 0 ? Mathf.Min(Time.deltaTime, 1f / 30f) : Time.deltaTime; // the opening frame never skips the entrance; timing unchanged after
                yield return null;
            }

            floorDiscRing.color = new Color(1, 1, 1, 0);
            identityRevealFloor = -1;
            RefreshHud();
            ReleaseTransient("identity");
            Destroy(identityRoot.gameObject);
            identityRoot = null;
            RevealResultMarker.Suppressed = false;
            if (reasoningLayer != null)
            {
                // Play resumes now; the explanation stays exactly where it was until it has been read, then fades.
                transientRects["identity reasoning"] = plaqueRect;
                reasoningRoot = reasoningLayer;
                reasoningLinger = StartCoroutine(LingerReasoning(reasoningLayer, reasoningGroup, plaqueGroup, lingerFor));
            }
        }

        public const float IdentityReasonFont = 26f, IdentityReasonMaxWidth = 900f, IdentityReasonPadX = 34f, IdentityReasonPadY = 16f, IdentityReasonFade = .6f;
        private RectTransform reasoningRoot;
        private Coroutine reasoningLinger;
        /// <summary>The reasoning panel is still showing after the circle has gone (for checks).</summary>
        public bool IdentityReasoningVisible => reasoningRoot != null;
        /// <summary>The explanation of the most recent reveal (plain text, for checks).</summary>
        public string LastIdentityReason { get; private set; }

        /// <summary>How long the explanation stays after the circle fades: longer for longer text (about 3.5 words a second).</summary>
        public static float IdentityReasonLinger(string reason)
        {
            string plain = System.Text.RegularExpressions.Regex.Replace(reason ?? "", "<[^>]+>", "");
            int words = plain.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Length;
            return Mathf.Clamp(.8f + words / 3.5f, 2.2f, 6.5f);
        }

        private IEnumerator LingerReasoning(RectTransform layer, CanvasGroup layerGroup, CanvasGroup plaque, float seconds)
        {
            for (float t = 0; t < seconds;)
            {
                // A menu hides it and pauses the reading time; it returns where it was.
                if (IsModal) { layerGroup.alpha = 0; yield return null; continue; }
                layerGroup.alpha = 1; t += Time.deltaTime; yield return null;
            }
            for (float t = 0; t < IdentityReasonFade; t += Time.deltaTime)
            {
                if (IsModal) { layerGroup.alpha = 0; yield return null; continue; }
                layerGroup.alpha = 1; plaque.alpha = 1 - Mathf.SmoothStep(0, 1, t / IdentityReasonFade); yield return null;
            }
            ReleaseTransient("identity reasoning");
            if (layer != null) { layer.gameObject.SetActive(false); layer.SetParent(null, false); Destroy(layer.gameObject); } // gone this frame: never beside the next
            if (reasoningRoot == layer) reasoningRoot = null;
            reasoningLinger = null;
        }

        public const float IdentityRevealEntrance = 1.07f, IdentityRevealHold = 1.5f, IdentityRevealFade = .35f;
        private const float RingScale = 1.012f;
        private static Sprite revealGradient, revealCircleRing, revealSun, revealMoon;
        private static readonly Dictionary<bool, Sprite> revealDiscs = new Dictionary<bool, Sprite>();
        private static Material revealTitleMaterial;

        private static Material RevealTitleMaterial(TMP_FontAsset font)
        {
            if (revealTitleMaterial != null) return revealTitleMaterial;
            revealTitleMaterial = new Material(font.material) { name = "Identity title" };
            var shader = Shader.Find("TextMeshPro/Mobile/Distance Field"); if (shader != null) revealTitleMaterial.shader = shader;
            revealTitleMaterial.SetFloat("_FaceDilate", .14f);
            return revealTitleMaterial;
        }

        /// <summary>Full-screen purple-black radial gradient: about 75% at the centre to 90% at the edges.</summary>
        private static Sprite RevealGradient()
        {
            if (revealGradient != null) return revealGradient;
            return revealGradient = MakeRevealSprite(IdentityArt.Gradient, 128, false, "Identity dim");
        }

        private static Color32[] RevealGradientPixels()
        {
            const int size = 128;
            Color tint = new Color(.03f, .015f, .06f);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = new Vector2(x - 63.5f, y - 63.5f).magnitude / (63.5f * 1.4142f);
                pixels[y * size + x] = new Color(tint.r, tint.g, tint.b, Mathf.Lerp(.75f, .9f, Mathf.SmoothStep(0, 1, r)));
            }
            return pixels;
        }

        /// <summary>The reveal disc: a smooth radial gradient (lifted, tinted centre to deep edge), anti-aliased rim.</summary>
        private static Sprite RevealDisc(bool light)
        {
            if (revealDiscs.TryGetValue(light, out var cached) && cached != null) return cached;
            return revealDiscs[light] = MakeRevealSprite(light ? IdentityArt.DiscLight : IdentityArt.DiscNight, 512, true, "Identity disc");
        }

        private static Color32[] RevealDiscPixels(bool light)
        {
            const int size = 512;
            Color centre = light ? new Color32(78, 60, 22, 255) : new Color32(58, 26, 92, 255);
            Color edge = light ? new Color32(22, 16, 6, 252) : new Color32(14, 6, 26, 252);
            var pixels = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x + .5f - half, y + .5f - half).magnitude;
                float k = Mathf.Clamp01(d / half);
                Color c = Color.Lerp(centre, edge, Mathf.SmoothStep(0, 1, k * 1.05f));
                c.a *= Mathf.Clamp01(half - d); // one-pixel anti-aliased edge
                pixels[y * size + x] = c;
            }
            return pixels;
        }

        /// <summary>A single thin, crisp circular outline at high resolution (radius 1/<see cref="RingScale"/> of the sprite).</summary>
        private static Sprite RevealCircleRing()
        {
            if (revealCircleRing != null) return revealCircleRing;
            return revealCircleRing = MakeRevealSprite(IdentityArt.Ring, 1024, true, "Identity ring");
        }

        private static Color32[] RevealRingPixels()
        {
            const int size = 1024;
            var pixels = new Color32[size * size];
            float half = size / 2f, radius = half / RingScale - 1.5f, thickness = 2.4f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x + .5f - half, y + .5f - half).magnitude;
                float a = Mathf.Clamp01(thickness - Mathf.Abs(d - radius) + .5f);
                pixels[y * size + x] = new Color(1, 1, 1, a);
            }
            return pixels;
        }

        private delegate float Shape(Vector2 p);
        private static Color32[] ShapePixels(Shape distance)
        {
            const int size = 512;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Signed distance in pixels (negative inside); one pixel of anti-aliasing.
                float d = distance(new Vector2((x + .5f) / size, (y + .5f) / size)) * size;
                pixels[y * size + x] = new Color(1, 1, 1, Mathf.Clamp01(.5f - d));
            }
            return pixels;
        }

        /// <summary>A substantial sun: solid core and twelve thick, round-ended rays (alternating lengths).</summary>
        private static Sprite RevealSunSprite()
        {
            if (revealSun != null) return revealSun;
            return revealSun = MakeRevealSprite(IdentityArt.Sun, 512, true, "Identity sun");
        }

        private static Color32[] RevealSunPixels()
        {
            return ShapePixels(p =>
            {
                Vector2 c = new Vector2(.5f, .5f);
                float d = (p - c).magnitude - .2f;
                for (int i = 0; i < 12; i++)
                {
                    float a = i * Mathf.PI / 6f, outer = i % 2 == 0 ? .46f : .40f;
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    Vector2 s = c + dir * .28f, e = c + dir * outer, se = e - s;
                    float k = Mathf.Clamp01(Vector2.Dot(p - s, se) / se.sqrMagnitude);
                    d = Mathf.Min(d, (p - (s + se * k)).magnitude - .032f);
                }
                return d;
            });
        }

        /// <summary>A substantial crescent moon: a full disc minus an offset disc.</summary>
        private static Sprite RevealMoonSprite()
        {
            if (revealMoon != null) return revealMoon;
            return revealMoon = MakeRevealSprite(IdentityArt.Moon, 512, true, "Identity moon");
        }

        private static Color32[] RevealMoonPixels()
        {
            return ShapePixels(p =>
            {
                float outer = (p - new Vector2(.47f, .5f)).magnitude - .38f;
                float inner = (p - new Vector2(.63f, .58f)).magnitude - .31f;
                return Mathf.Max(outer, -inner);
            });
        }

        // the reveal art used to be computed on the main thread the moment the first reveal began
        // (about 0.5 s for a Night reveal and over a second for a Light one in the editor), which froze the game just
        // before the animation. The pixels are now computed on worker threads as soon as the HUD is built, and the
        // textures are created one per frame while loading, so the reveal starts without any stall.
        private enum IdentityArt { Gradient, Ring, DiscLight, DiscNight, Sun, Moon }
        private static System.Threading.Tasks.Task<Color32[]>[] identityArtJobs;

        private static Color32[] IdentityArtPixels(IdentityArt art) => art switch
        {
            IdentityArt.Gradient => RevealGradientPixels(),
            IdentityArt.Ring => RevealRingPixels(),
            IdentityArt.DiscLight => RevealDiscPixels(true),
            IdentityArt.DiscNight => RevealDiscPixels(false),
            IdentityArt.Sun => RevealSunPixels(),
            _ => RevealMoonPixels(),
        };

        /// <summary>A prepared job's pixels (waiting only for its remainder), or computed here if none was started.</summary>
        private static Sprite MakeRevealSprite(IdentityArt art, int size, bool mips, string name)
        {
            var job = identityArtJobs != null ? identityArtJobs[(int)art] : null;
            Color32[] pixels = job != null && !job.IsFaulted ? job.Result : IdentityArtPixels(art);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mips) { wrapMode = TextureWrapMode.Clamp, name = name };
            if (mips) texture.filterMode = FilterMode.Trilinear;
            texture.SetPixels32(pixels); texture.Apply(mips, true); // no CPU copy is kept
            return Sprite.Create(texture, new UnityEngine.Rect(0, 0, size, size), new Vector2(.5f, .5f));
        }

        /// <summary>True once every reveal texture exists (for checks).</summary>
        public static bool IdentityArtReady => revealGradient != null && revealCircleRing != null && revealSun != null && revealMoon != null
            && revealDiscs.TryGetValue(true, out var a) && a != null && revealDiscs.TryGetValue(false, out var b) && b != null;

        private IEnumerator PrewarmIdentityArt()
        {
            if (IdentityArtReady) yield break;
            if (identityArtJobs == null)
            {
                identityArtJobs = new System.Threading.Tasks.Task<Color32[]>[6];
                for (int i = 0; i < identityArtJobs.Length; i++)
                {
                    var art = (IdentityArt)i;
                    identityArtJobs[i] = System.Threading.Tasks.Task.Run(() => IdentityArtPixels(art));
                }
            }
            // One texture per frame, each only once its pixels are ready (a reveal needing one sooner just waits for its job).
            for (int i = 0; i < identityArtJobs.Length; i++)
            {
                while (!identityArtJobs[i].IsCompleted) yield return null;
                switch ((IdentityArt)i)
                {
                    case IdentityArt.Gradient: RevealGradient(); break;
                    case IdentityArt.Ring: RevealCircleRing(); break;
                    case IdentityArt.DiscLight: RevealDisc(true); break;
                    case IdentityArt.DiscNight: RevealDisc(false); break;
                    case IdentityArt.Sun: RevealSunSprite(); break;
                    default: RevealMoonSprite(); break;
                }
                yield return null;
            }
            identityArtJobs = null; // pixel arrays released
        }

        private void StopIdentityReveals()
        {
            identityQueue.Clear(); identityPending.Clear(); identityRevealedFloors.Clear();
            RevealResultMarker.Suppressed = false;
            if (identityReveal != null) StopCoroutine(identityReveal);
            identityReveal = null;
            if (identityRoot != null) Destroy(identityRoot.gameObject);
            identityRoot = null;
            ReleaseTransient("identity");
            if (reasoningLinger != null) StopCoroutine(reasoningLinger);
            reasoningLinger = null;
            if (reasoningRoot != null) { reasoningRoot.gameObject.SetActive(false); reasoningRoot.SetParent(null, false); Destroy(reasoningRoot.gameObject); }
            reasoningRoot = null;
            ReleaseTransient("identity reasoning");
            identityRevealFloor = -1;
            if (floorDiscRing != null) floorDiscRing.color = new Color(1, 1, 1, 0);
        }
    }
}
