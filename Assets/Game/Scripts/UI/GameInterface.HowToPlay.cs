using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// How to Play: an illustrated companion book. A stationary chapter list on the left, the selected chapter on the
    /// right (title, the approved narrative from <see cref="HowToPlayText"/> word for word, and illustrations rendered
    /// from the real game in Resources/HowToPlay), and stationary Previous / n of 9 / Next controls. Any chapter can be
    /// opened directly; changing chapter resets the scroll. Chapter 9 is an illustrated controls reference built from
    /// the current bindings. Reading is never timed. Opened from the title screen or the pause menu; it pauses play
    /// like every other screen and Back (or Esc) returns to where it was opened.
    /// </summary>
    public partial class GameInterface
    {
        public const int HelpChapterCount = 9;
        public static readonly string[] HelpChapterTitles =
        {
            HowToPlayText.Chapters[0], HowToPlayText.Chapters[1], HowToPlayText.Chapters[2], HowToPlayText.Chapters[3],
            HowToPlayText.Chapters[4], HowToPlayText.Chapters[5], HowToPlayText.Chapters[6], HowToPlayText.Chapters[7], "Controls"
        };
        private static readonly Color HelpSun = new Color32(255, 214, 72, 255), HelpAmethyst = new Color32(196, 112, 255, 255);
        private static readonly Color HelpCream = new Color32(255, 240, 214, 255), HelpRose = new Color32(232, 150, 196, 255);
        private static readonly Color HelpPage = new Color(.035f, .028f, .085f, .72f);
        private const float HelpContentWidth = 1220, HelpFullText = 940, HelpSideText = 690, HelpFigureX = 730, HelpFigureW = 490;
        private const float HelpBody = 29, HelpParagraphGap = 24, HelpBlockGap = 44;

        private int helpChapter;
        private ScrollRect helpScroll;
        private RectTransform helpPage;
        private float helpY;
        private readonly HashSet<int> helpPlaced = new HashSet<int>();
        private readonly Dictionary<string, Texture2D> helpImages = new Dictionary<string, Texture2D>();
        [Serializable] public class HelpAnnotation { public UnityEngine.Rect area; public string label; public bool round; }
        [Serializable] public class HelpFigureLayout { public string image; public UnityEngine.Rect crop; public HelpAnnotation[] annotations; }
        [Serializable] public class HelpFigureLayouts { public HelpFigureLayout[] figures; }
        private HelpFigureLayouts helpFigureLayouts;

        public int HelpChapter => helpChapter;
        public ScrollRect HelpScroll => helpScroll;
        /// <summary>Paragraph indices of the current chapter that have been placed (every one must be).</summary>
        public IReadOnlyCollection<int> HelpPlacedParagraphs => helpPlaced;

        public void Help(string returnScreen)
        {
            settingsReturn = returnScreen;
            ShowHelpChapter(helpChapter);
        }

        public void ShowHelpChapter(int chapter)
        {
            helpChapter = Mathf.Clamp(chapter, 0, HelpChapterCount - 1);
            Open("help");
            Text("Title", overlay, "How to Play", 90, 50, 900, 78, 52, true);
            var brand = Text("Help brand", overlay, HowToPlayText.Title, 94, 134, 420, 40, 22, true);
            brand.color = Gold; brand.characterSpacing = 10; brand.textWrappingMode = TextWrappingModes.NoWrap;
            float bx = 94 + brand.GetPreferredValues(brand.text).x + 22;
            Diamond(overlay, bx, 154, 10, new Color(Gold.r, Gold.g, Gold.b, .8f));
            Narrative("Help tagline", overlay, HowToPlayText.Tagline, bx + 24, 130, 700, 46, 26, true, TextAlignmentOptions.MidlineLeft).color = Secondary;
            Panel("Gold rule", overlay, 94, 192, 1732, 2, new Color(Accent.r, Accent.g, Accent.b, 0.5f));

            // ----- left: chapter navigation (stationary) -----
            var nav = FramedPanel("Help chapters", overlay, 94, 216, 420, 724, HelpPage); nav.raycastTarget = false;
            for (int i = 0; i < HelpChapterCount; i++)
            {
                int captured = i; bool selected = i == helpChapter;
                var button = Button("Help chapter " + (i + 1).ToString("00"), overlay, "", 104, 226 + i * 78, 400, 70, () => ShowHelpChapter(captured));
                button.image.color = selected ? new Color(Selected.r, Selected.g, Selected.b, .95f) : new Color(1, 1, 1, .0f);
                button.GetComponent<FrameBorder>().effectColor = selected ? new Color(Gold.r, Gold.g, Gold.b, .7f) : new Color(Border.r, Border.g, Border.b, .0f);
                if (selected) { var bar = Panel("Selected marker", button.transform, 0, 10, 4, 50, Gold); bar.raycastTarget = false; }
                var number = Text("Number", button.transform, (i + 1).ToString("00"), 18, 0, 50, 70, 30, true, TextAlignmentOptions.MidlineLeft);
                number.font = TitleFont != null ? TitleFont : number.font; number.color = selected ? Gold : new Color(Accent.r, Accent.g, Accent.b, .9f);
                var name = Text("Chapter title", button.transform, HelpChapterTitles[i], 70, 0, 320, 70, 22, true, TextAlignmentOptions.MidlineLeft);
                name.color = selected ? Gold : TextColor;
                name.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
            }

            // ----- right: the chapter (scrolls) -----
            FramedPanel("Help page", overlay, 536, 216, 1290, 724, HelpPage).raycastTarget = false;
            helpScroll = Scroll(overlay, 552, 228, 1262, 700, out RectTransform content);
            helpScroll.scrollSensitivity = 60;
            helpPage = content;
            helpY = 18; helpPlaced.Clear();
            ChapterHeading();
            switch (helpChapter)
            {
                case 0: HelpAwakening(); break;
                case 1: HelpJourney(); break;
                case 2: HelpTruths(); break;
                case 3: HelpDrink(); break;
                case 4: HelpVeil(); break;
                case 5: HelpRestore(); break;
                case 6: HelpKnowledge(); break;
                case 7: HelpBeyond(); break;
                default: HelpControls(); break;
            }
            content.sizeDelta = new Vector2(HelpContentWidth + 18, helpY + 30);
            Canvas.ForceUpdateCanvases();
            helpScroll.verticalNormalizedPosition = 1; // every chapter opens at its top
            bool needsBar = helpY + 30 > 700;
            helpScroll.verticalScrollbar.gameObject.SetActive(needsBar);
            if (!needsBar) helpScroll.verticalScrollbar = null;

            // ----- bottom: stationary navigation -----
            Button("Back", overlay, "Back", 94, 962, 420, 62, () => ReturnTo(settingsReturn));
            var previous = Button("Previous chapter", overlay, "Previous Chapter", 536, 962, 330, 62, () => ShowHelpChapter(helpChapter - 1));
            previous.interactable = helpChapter > 0;
            var next = Button("Next chapter", overlay, "Next Chapter", 1496, 962, 330, 62, () => ShowHelpChapter(helpChapter + 1));
            next.interactable = helpChapter < HelpChapterCount - 1;
            var counter = Text("Chapter counter", overlay, $"{helpChapter + 1:00} / {HelpChapterCount:00}", 866, 962, 630, 62, 30, true, TextAlignmentOptions.Center);
            counter.font = TitleFont != null ? TitleFont : counter.font; counter.color = Gold;
            FocusFirst();
        }

        // ===================== chapters =====================

        private void HelpAwakening()
        {
            Photo("awakening", 0, helpY, HelpContentWidth, 560, null, new UnityEngine.Rect(0, .1f, 1, .78f));
            helpY += 560 + HelpBlockGap;
            FullText(0, 4);
        }

        private void HelpJourney()
        {
            Side(0, 1, (x, y, w) => Photo("tower", x, y, w, w * .5625f, "The ring-shaped floors around the central opening"));
            Side(2, 2, (x, y, w) => Photo("elevator", x, y, w, w * .5f, "Every floor number is listed; only three destinations light up", new UnityEngine.Rect(.18f, .05f, .64f, .9f)));
            FullText(3, 3);
            helpY += HpJourney(0, helpY) + HelpBlockGap;
            FullText(4, 4);
            Side(5, 7, (x, y, w) => Photo("elixir", x, y, w, w * .66f, "An elixir on its stand", new UnityEngine.Rect(.18f, .02f, .62f, .96f)));
            Side(8, 9, (x, y, w) => Photo("sanctuary_restored", x, y, w, w * .66f, "A restored sanctuary", new UnityEngine.Rect(.12f, 0, .76f, 1)));
            FullText(10, 11);
        }

        private void HelpTruths()
        {
            FullText(0, 2);
            helpY += ComparisonPanels(0, helpY) + HelpBlockGap;
            helpPlaced.Add(3);
            FullText(4, 5);
        }

        private void HelpDrink()
        {
            FullText(0, 1);
            helpY += ElixirOutcomes(0, helpY) + HelpBlockGap;
            FullText(2, 2);
        }

        private void HelpVeil()
        {
            Side(0, 1, (x, y, w) => Photo("veil_intact", x, y, w, w * .62f, "A Wisdom Veil on the floor below, seen across the central opening", new UnityEngine.Rect(.1f, .1f, .8f, .85f)));
            Side(2, 2, ThrowRange);
            FullText(3, 3);
            helpY += BeforeAfter(0, helpY) + HelpBlockGap;
            // The worked example, step by step beside its paragraphs.
            DeductionStep(4, 5, StepQuote, null);
            DeductionStep(6, 6, StepEmpty, "Break the Wisdom Veil");
            DeductionStep(7, 7, StepLied, " ");
            DeductionStep(8, 8, StepNight, " ");
            FullText(9, 10);
            Side(11, 12, (x, y, w) => ThrowCost(x, y, w));
            FullText(13, 13);
            FullText(14, 14);
        }

        private void HelpRestore()
        {
            FullText(0, 0);
            helpY += RestorationFlow(0, helpY) + HelpBlockGap;
            Side(1, 2, (x, y, w) =>
            {
                float h = HpBar("Recovery HP", helpPage, x, y, w, 20, 100, "Restoring or resting at a sanctuary", true);
                var flag = Text("Checkpoint note", helpPage, "Checkpoint saved", x + 54, y + h + 14, w - 54, 34, 22, true);
                flag.color = Gold; Icon(helpPage, "flag", x + 14, y + h + 16, 28, Gold);
                return h + 56;
            });
            FullText(3, 4);
            FullText(5, 7);
        }

        private void HelpKnowledge()
        {
            FullText(0, 0);
            JournalFigure("journal_floors", new UnityEngine.Rect(0, 170, 1740, 245), "Floors: every discovery about a floor in one entry",
                (new UnityEngine.Rect(990, 205, 240, 100), "Where its elevator leads"),
                (new UnityEngine.Rect(48, 328, 590, 78), "Gemstone · Elixir · Chest"),
                (new UnityEngine.Rect(688, 328, 1030, 60), "Its inscriptions"));
            FullText(1, 1);
            JournalFigure("journal_inscriptions", new UnityEngine.Rect(30, 170, 1720, 200), "Inscriptions: every statement you have read, sorted by subject",
                (new UnityEngine.Rect(40, 255, 420, 105), "Claims about gemstones"),
                (new UnityEngine.Rect(890, 255, 420, 105), "Claims about routes"));
            JournalFigure("journal_identity", new UnityEngine.Rect(40, 180, 1700, 690), "Night vs. Light: floors sorted by what you have proven",
                (new UnityEngine.Rect(48, 185, 545, 90), "Proven Night"),
                (new UnityEngine.Rect(1178, 185, 545, 90), "Proven Light"));
            FullText(2, 2);
            JournalFigure("journal_planner", new UnityEngine.Rect(410, 175, 1340, 670), "Route Planner: test a journey and its HP cost before you ride",
                (new UnityEngine.Rect(1030, 375, 245, 275), "Known destinations"),
                (new UnityEngine.Rect(424, 742, 478, 100), "Travel cost and HP left"));
            FullText(3, 3);
        }

        private void HelpBeyond()
        {
            Photo("depths", 0, helpY, HelpContentWidth, 500, null, new UnityEngine.Rect(0, .14f, 1, .72f));
            helpY += 500 + HelpBlockGap;
            FullText(0, 4);
            // The closing line, set apart.
            helpY += 10;
            var glow = Panel("Closing glow", helpPage, (HelpContentWidth - 900) / 2, helpY - 40, 900, 200, new Color(Gold.r, Gold.g, Gold.b, .16f));
            glow.sprite = SoftGlow; glow.raycastTarget = false; glow.gameObject.AddComponent<HelpGlowPulse>();
            Panel("Closing rule left", helpPage, 180, helpY + 2, 340, 1.5f, new Color(Gold.r, Gold.g, Gold.b, .5f)).raycastTarget = false;
            Diamond(helpPage, HelpContentWidth / 2 - 7, helpY - 5, 14, Gold);
            Panel("Closing rule right", helpPage, HelpContentWidth - 520, helpY + 2, 340, 1.5f, new Color(Gold.r, Gold.g, Gold.b, .5f)).raycastTarget = false;
            helpY += 30;
            var line = Paragraph(5, 60, helpY, HelpContentWidth - 120, true);
            line.fontSize = 40; line.color = Gold; line.alignment = TextAlignmentOptions.Center;
            float h = Measure(line, HelpContentWidth - 120); line.rectTransform.sizeDelta = new Vector2(HelpContentWidth - 120, h);
            helpY += h + 34;
            Diamond(helpPage, HelpContentWidth / 2 - 7, helpY - 7, 14, Gold);
            helpY += 20;
        }

        // ===================== text =====================

        private void ChapterHeading()
        {
            var label = Text("Chapter label", helpPage, helpChapter < 8 ? $"CHAPTER {helpChapter + 1:00}" : "REFERENCE", 0, helpY, 600, 30, 20, true);
            label.color = Gold; label.characterSpacing = 8;
            var title = Text("Chapter heading", helpPage, HelpChapterTitles[helpChapter], 0, helpY + 30, HelpContentWidth, 70, 50, true);
            title.color = HelpCream; title.textWrappingMode = TextWrappingModes.NoWrap;
            Ornament(helpY + 112);
            helpY += 146;
        }

        private void Ornament(float y)
        {
            Panel("Ornament rule", helpPage, 0, y, 520, 1.5f, new Color(Gold.r, Gold.g, Gold.b, .45f)).raycastTarget = false;
            Diamond(helpPage, 528, y - 5, 11, new Color(Gold.r, Gold.g, Gold.b, .8f));
            Panel("Ornament fade", helpPage, 548, y, 160, 1.5f, new Color(Gold.r, Gold.g, Gold.b, .18f)).raycastTarget = false;
        }

        /// <summary>One approved paragraph, styled by its emphasis: voice / closing lines in the italic book serif,
        /// a fully bold line set apart in gold, everything else in large, solid body text.</summary>
        private TMP_Text Paragraph(int index, float x, float y, float width, bool centred = false)
        {
            helpPlaced.Add(index);
            string source = HowToPlayText.Paragraphs[helpChapter][index];
            bool italic = source.StartsWith("<i>") && source.EndsWith("</i>") && source.IndexOf("<i>", 1, StringComparison.Ordinal) < 0;
            bool bold = source.StartsWith("<b>") && source.EndsWith("</b>") && source.IndexOf("<b>", 1, StringComparison.Ordinal) < 0;
            TMP_Text text;
            if (italic)
            {
                text = Narrative($"Paragraph {index + 1:00}", helpPage, source.Substring(3, source.Length - 7), x + 28, y, width - 28, 10, 31, true, centred ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft);
                text.color = HelpCream;
                if (!centred) { var rule = Panel("Voice rule", helpPage, x + 4, y + 4, 3, 10, new Color(Gold.r, Gold.g, Gold.b, .65f)); rule.raycastTarget = false; text.gameObject.AddComponent<HelpRuleFollower>().rule = rule.rectTransform; }
            }
            else
            {
                text = Text($"Paragraph {index + 1:00}", helpPage, source, x, y, width, 10, bold ? 32 : HelpBody, false, centred ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft);
                text.lineSpacing = 10;
                if (bold) { text.color = Gold; text.fontStyle = FontStyles.Bold; }
            }
            float h = Measure(text, width - (italic ? 28 : 0));
            text.rectTransform.sizeDelta = new Vector2(width - (italic ? 28 : 0), h);
            return text;
        }

        /// <summary>Paragraphs <paramref name="from"/>..<paramref name="to"/> stacked at x, returns their height.</summary>
        private float Paragraphs(int from, int to, float x, float y, float width)
        {
            float top = y;
            for (int i = from; i <= to; i++)
            {
                var p = Paragraph(i, x, y, width);
                y += p.rectTransform.sizeDelta.y + HelpParagraphGap;
            }
            return y - top - HelpParagraphGap;
        }

        private void FullText(int from, int to) => helpY += Paragraphs(from, to, 0, helpY, HelpFullText) + HelpBlockGap;

        /// <summary>Paragraphs on the left, an illustration on the right, aligned at the top.</summary>
        private void Side(int from, int to, Func<float, float, float, float> figure)
        {
            float text = Paragraphs(from, to, 0, helpY, HelpSideText);
            float fig = figure(HelpFigureX, helpY, HelpFigureW);
            helpY += Mathf.Max(text, fig) + HelpBlockGap;
        }

        // ===================== illustration parts =====================

        private Texture2D HelpImage(string name)
        {
            if (!helpImages.TryGetValue(name, out var texture) || texture == null)
                helpImages[name] = texture = Resources.Load<Texture2D>("HowToPlay/" + name);
            return texture;
        }

        /// <summary>A framed in-game image (optionally cropped by <paramref name="uv"/>) with a caption; returns its height.</summary>
        private float Photo(string image, float x, float y, float w, float h, string caption, UnityEngine.Rect? uv = null, Transform parent = null)
        {
            parent = parent != null ? parent : helpPage;
            var frame = FramedPanel("Illustration " + image, parent, x, y, w, h, Ink);
            frame.raycastTarget = false; frame.GetComponent<FrameBorder>().effectColor = new Color(Border.r, Border.g, Border.b, .6f);
            var picture = Rect("Picture", frame.transform, 3, 3, w - 6, h - 6).gameObject.AddComponent<RawImage>();
            picture.texture = HelpImage(image); picture.raycastTarget = false;
            var r = uv ?? new UnityEngine.Rect(0, 0, 1, 1);
            // Keep the picture's aspect: trim the crop to the frame's proportions.
            if (picture.texture != null)
            {
                float texAspect = picture.texture.width * r.width / (picture.texture.height * r.height), frameAspect = (w - 6) / (h - 6);
                if (texAspect > frameAspect) { float nw = r.width * frameAspect / texAspect; r.x += (r.width - nw) / 2; r.width = nw; }
                else { float nh = r.height * texAspect / frameAspect; r.y += (r.height - nh) / 2; r.height = nh; }
            }
            picture.uvRect = r;
            if (string.IsNullOrEmpty(caption)) return h;
            var label = Text("Caption", parent, caption, x, y + h + 8, w, 30, 21, false, TextAlignmentOptions.TopLeft);
            label.color = Secondary; label.fontStyle = FontStyles.Italic;
            float ch = Measure(label, w); label.rectTransform.sizeDelta = new Vector2(w, ch);
            return h + 8 + ch;
        }

        private static void Diamond(Transform parent, float x, float y, float size, Color color)
        {
            var d = Panel("Diamond", parent, x, y, size, size, color); d.raycastTarget = false;
            d.rectTransform.pivot = new Vector2(.5f, .5f); d.rectTransform.anchoredPosition += new Vector2(size / 2, -size / 2);
            d.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            d.rectTransform.localScale = Vector3.one * .72f;
        }

        /// <summary>The HUD's HP block (heart, "HP", amount, rounded rose track) for a change from → to. Returns its height.</summary>
        private float HpBar(string name, Transform parent, float x, float y, float w, int from, int to, string caption, bool gain = false)
        {
            const float h = 94;
            var back = FramedPanel(name, parent, x, y, w, h, Surface); back.raycastTarget = false;
            Icon(back.transform, "heart", 18, 18, 30, new Color(1f, .72f, .9f));
            var title = Text("HP title", back.transform, "HP", 60, 14, 80, 40, 24, true); title.color = Secondary;
            var amount = Text("HP amount", back.transform, from == to ? $"{to} / 100" : $"{from} → {to} / 100", 120, 14, w - 140, 40, 26, false, TextAlignmentOptions.MidlineRight);
            amount.fontStyle = FontStyles.Bold;
            float track = w - 44;
            var bar = Panel("HP track", back.transform, 22, 66, track, 13, new Color32(52, 40, 96, 255)); bar.raycastTarget = false; RoundedSurface(bar);
            float lo = Mathf.Min(from, to) / 100f, hi = Mathf.Max(from, to) / 100f;
            if (lo > 0) { var fill = Panel("HP fill", back.transform, 22, 66, track * lo, 13, Vitality); fill.raycastTarget = false; RoundedSurface(fill); }
            if (hi > lo)
            {
                var change = Panel(gain ? "HP gained" : "HP spent", back.transform, 22 + track * lo, 66, track * (hi - lo), 13,
                    gain ? new Color(1f, .86f, .95f, .95f) : new Color(Vitality.r, Vitality.g, Vitality.b, .28f));
                change.raycastTarget = false; RoundedSurface(change);
            }
            if (string.IsNullOrEmpty(caption)) return h;
            var label = Text("HP caption", parent, caption, x, y + h + 8, w, 30, 21, false, TextAlignmentOptions.TopLeft);
            label.color = Secondary; label.fontStyle = FontStyles.Italic;
            return h + 8 + 30;
        }

        private float HpJourney(float x, float y)
        {
            float w = 470;
            HpBar("HP before", helpPage, x, y, w, 100, 100, "You begin with 100 HP");
            var link = Rect("Ride", helpPage, x + w, y, 280, 94);
            Icon(link, "elevator", 124, 0, 32, HelpCream);
            Arrow(link, 30, 40, 220, HelpRose);
            var cost = Text("Ride cost", link, "One elevator ride", 0, 48, 280, 30, 20, true, TextAlignmentOptions.Center); cost.color = HelpCream;
            var minus = Text("Ride minus", link, "−20 HP", 0, 78, 280, 32, 22, true, TextAlignmentOptions.Center); minus.color = HelpRose;
            HpBar("HP after", helpPage, x + w + 280, y, w, 100, 80, "After one ride: 80 HP");
            return 94 + 38;
        }

        /// <summary>An arrow from one design point to another (y down).</summary>
        private static void ArrowTo(Transform parent, Vector2 from, Vector2 to, Color color)
        {
            Vector2 d = to - from;
            Arrow(parent, from.x, from.y, d.magnitude, color, Mathf.Atan2(-d.y, d.x) * Mathf.Rad2Deg);
        }

        /// <summary>A thin horizontal arrow (shaft and head) inside <paramref name="parent"/>.</summary>
        private static void Arrow(Transform parent, float x, float y, float length, Color color, float angle = 0)
        {
            var root = Rect("Arrow", parent, x, y, length, 14);
            root.pivot = new Vector2(0, .5f); root.localRotation = Quaternion.Euler(0, 0, angle);
            var shaft = Panel("Shaft", root, 0, 6, length - 8, 2.5f, color); shaft.raycastTarget = false;
            var head = Panel("Head", root, length - 16, 0, 14, 14, color); head.raycastTarget = false;
            head.sprite = ArrowSprite; head.preserveAspect = true;
        }

        private float ComparisonPanels(float x, float y)
        {
            const float w = 590, gap = 40, h = 430;
            var table = HowToPlayText.Table;
            for (int c = 0; c < 2; c++)
            {
                bool light = c == 0; Color tone = light ? HelpSun : HelpAmethyst;
                float px = x + c * (w + gap);
                var panel = FramedPanel(light ? "Light floors panel" : "Night floors panel", helpPage, px, y, w, h, new Color(tone.r * .16f, tone.g * .12f, tone.b * .2f + .04f, .95f));
                panel.raycastTarget = false; var rim = panel.GetComponent<FrameBorder>(); rim.effectColor = new Color(tone.r, tone.g, tone.b, .85f); rim.effectDistance = new Vector2(2, -2);
                Icon(panel.transform, light ? "sun" : "moon", 26, 22, 58, tone);
                var icon=panel.transform.Find((light?"sun":"moon")+" icon");
                var glow = Panel("Panel glow", icon, 0, 0, 260, 220, new Color(tone.r, tone.g, tone.b, .22f)); glow.sprite = SoftGlow; glow.raycastTarget = false;
                glow.rectTransform.anchorMin=glow.rectTransform.anchorMax=new Vector2(.5f,.5f);
                glow.rectTransform.pivot=new Vector2(.5f,.5f);glow.rectTransform.anchoredPosition=Vector2.zero;glow.transform.SetAsFirstSibling();
                // "☀ Light Floors" / "☾ Night Floors": the symbol is drawn as the game's own icon.
                string heading = table[0][c].Substring(table[0][c].IndexOf(' ') + 1);
                var title = Text("Panel title", panel.transform, heading.ToUpperInvariant(), 102, 24, w - 120, 56, 40, true); title.color = tone;
                Panel("Panel rule", panel.transform, 26, 100, w - 52, 1.5f, new Color(tone.r, tone.g, tone.b, .5f)).raycastTarget = false;
                Row(panel.transform, 120, "tablet", new UnityEngine.Rect(.31f, .3f, .38f, .42f), table[1][c], light ? "check" : "cross");
                Row(panel.transform, 270, "elixir", new UnityEngine.Rect(.38f, .2f, .26f, .55f), table[2][c], null);

                void Row(Transform parent, float ry, string image, UnityEngine.Rect uv, string text, string mark)
                {
                    Photo(image, 26, ry, 170, 130, null, uv, parent);
                    if (mark != null)
                    {
                        var badge = Panel("Truth mark", parent, 26 + 170 - 34, ry + 130 - 34, 40, 40, light ? TrueTint : FalseTint); badge.sprite = Circle; badge.raycastTarget = false;
                        Icon(badge.transform, mark, 8, 8, 24, light ? TrueMark : FalseRim);
                    }
                    var line = Text("Panel line", parent, text, 222, ry, w - 246, 130, 28, false, TextAlignmentOptions.MidlineLeft);
                    line.lineSpacing = 6;
                }
            }
            return h;
        }

        private float ElixirOutcomes(float x, float y)
        {
            float cx = x + HelpContentWidth / 2;
            float ph = Photo("elixir", cx - 170, y, 340, 300, null, new UnityEngine.Rect(.34f, .14f, .34f, .8f));
            var badge = Panel("Unknown badge", helpPage, cx + 120, y - 18, 64, 64, Ink); badge.sprite = Circle; badge.raycastTarget = false;
            var badgeRim = badge.gameObject.AddComponent<FrameBorder>(); badgeRim.effectColor = Gold; badgeRim.effectDistance = new Vector2(2, -2);
            var q = Text("Unknown mark", badge.transform, "?", 0, 0, 64, 64, 40, true, TextAlignmentOptions.Center); q.color = Gold;
            var caption = Text("Unknown caption", helpPage, "An unfamiliar elixir. Which will it be?", cx - 300, y + ph + 10, 600, 32, 22, false, TextAlignmentOptions.Center);
            caption.color = Secondary; caption.fontStyle = FontStyles.Italic;
            float by = y + ph + 70;
            var branch = new Color(HelpRose.r, HelpRose.g, HelpRose.b, .8f);
            ArrowTo(helpPage, new Vector2(cx - 175, y + ph * .62f), new Vector2(x + 280, by - 8), branch);
            ArrowTo(helpPage, new Vector2(cx + 175, y + ph * .62f), new Vector2(x + HelpContentWidth - 280, by - 8), branch);
            Outcome(x + 20, "If it heals", "+40 HP", 30, 70, true);
            Outcome(x + HelpContentWidth - 540, "If it poisons", "−30 HP", 30, 0, false);
            return by - y + 190;

            void Outcome(float ox, string label, string change, int from, int to, bool heal)
            {
                var head = Text(heal ? "Healing outcome" : "Poisoning outcome", helpPage, label, ox, by, 340, 40, 28, true); head.color = HelpCream;
                var delta = Text("Outcome change", helpPage, change, ox + 340, by, 180, 40, 30, true, TextAlignmentOptions.MidlineRight); delta.color = heal ? new Color(1f, .86f, .95f) : HelpRose;
                HpBar(heal ? "Healed HP" : "Poisoned HP", helpPage, ox, by + 48, 520, from, to, null, heal);
            }
        }

        private float ThrowRange(float x, float y, float w)
        {
            string[] labels = { "Floor above", "Your floor", "Floor below", "Two floors below" };
            string[] notes = { "Within throwing range", "", "Within throwing range", "Out of range" };
            float rowH = 74, gap = 22;
            for (int i = 0; i < 4; i++)
            {
                float ry = y + i * (rowH + gap);
                bool you = i == 1, reach = i == 0 || i == 2;
                var slab = FramedPanel("Range " + labels[i], helpPage, x, ry, w, rowH, you ? new Color(Selected.r, Selected.g, Selected.b, .9f) : Surface);
                slab.raycastTarget = false; slab.GetComponent<FrameBorder>().effectColor = you ? Gold : new Color(Border.r, Border.g, Border.b, reach ? .9f : .35f);
                var name = Text("Range label", slab.transform, labels[i], 18, 4, 220, 36, 23, true); name.color = you ? Gold : TextColor;
                if (!you)
                {
                    // The veil itself, from the real game.
                    Photo("veil_intact", w - 128, 8, 110, rowH - 16, null, new UnityEngine.Rect(.38f, .55f, .24f, .3f), slab.transform);
                    var note = Text("Range note", slab.transform, notes[i], 18, 38, 280, 30, 20, false); note.color = reach ? Secondary : new Color(Secondary.r, Secondary.g, Secondary.b, .6f);
                    Icon(slab.transform, reach ? "check" : "cross", w - 166, 22, 28, reach ? TrueMark : FalseRim);
                    if (!reach) slab.color = new Color(Surface.r, Surface.g, Surface.b, .45f);
                }
                else
                {
                    Icon(slab.transform, "flask", 240, 18, 36, HelpCream);
                    var note = Text("Range note", slab.transform, "Throw from here", 286, 18, 200, 36, 21, false); note.color = HelpCream;
                }
            }
            // Throws reach one floor up and one floor down.
            Arrow(helpPage, x + w / 2 + 60, y + rowH + gap + 10, 34, Gold, 90);
            Arrow(helpPage, x + w / 2 + 60, y + 2 * rowH + gap + 4, 34, Gold, -90);
            return 4 * rowH + 3 * gap;
        }

        private float BeforeAfter(float x, float y)
        {
            float w = (HelpContentWidth - 40) / 2, h = w * .56f;
            var crop = new UnityEngine.Rect(.14f, .12f, .72f, .8f);
            float a = Photo("veil_intact", x, y, w, h, "Before: an intact Wisdom Veil", crop);
            Photo("veil_broken", x + w + 40, y, w, h, "After: the veil is broken, and no sanctuary lies behind it", crop);
            var tag1 = Chip(x + 16, y + 16, "INTACT", Accent); var tag2 = Chip(x + w + 56, y + 16, "BROKEN", Gold);
            return a + 10;
        }

        private RectTransform Chip(float x, float y, string text, Color color, Transform parent = null)
        {
            parent = parent != null ? parent : helpPage;
            var chip = Panel("Chip " + text, parent, x, y, 10, 34, new Color(Ink.r, Ink.g, Ink.b, .9f)); chip.sprite = RoundedSprite; chip.type = Image.Type.Sliced; chip.raycastTarget = false;
            var rim = chip.gameObject.AddComponent<FrameBorder>(); rim.effectColor = color; rim.effectDistance = new Vector2(1.5f, -1.5f);
            var label = Text("Chip text", chip.transform, text, 12, 0, 300, 34, 18, true); label.color = color; label.characterSpacing = 4;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            float tw = label.GetPreferredValues(text).x;
            chip.rectTransform.sizeDelta = new Vector2(tw + 24, 34); label.rectTransform.sizeDelta = new Vector2(tw + 4, 34);
            return chip.rectTransform;
        }

        // ----- Chapter 5: the worked deduction, one step beside each paragraph -----
        private const string StepQuote = "quote", StepEmpty = "empty", StepLied = "lied", StepNight = "night";

        private void DeductionStep(int from, int to, string step, string connector)
        {
            float x = HelpFigureX - 40, w = HelpFigureW + 40;
            if (connector != null)
            {
                // A downward connector between steps, with the action that links them when there is one.
                Arrow(helpPage, x + 40, helpY - HelpBlockGap + 6, HelpBlockGap - 10, Gold, -90);
                if (connector.Trim().Length > 0)
                {
                    Icon(helpPage, "throw", x + 64, helpY - HelpBlockGap + 4, 28, Gold);
                    var label = Text("Step action", helpPage, connector, x + 100, helpY - HelpBlockGap + 2, w - 100, 34, 22, true); label.color = Gold;
                }
            }
            float text = Paragraphs(from, to, 0, helpY, HelpSideText - 40);
            float h = 0;
            switch (step)
            {
                case StepQuote:
                    h = StepCard(x, helpY, w, "tablet", null, "“The floor below holds a sanctuary.”", "An inscription on your floor", Accent, true);
                    break;
                case StepEmpty:
                    h = StepCard(x, helpY, w, null, "veil_broken", "No sanctuary found.", "Behind the broken veil", Gold, false);
                    break;
                case StepLied:
                    h = StepCard(x, helpY, w, "cross", null, "The inscription lied.", "Its claim is false", FalseRim, false);
                    break;
                case StepNight:
                    h = StepCard(x, helpY, w, "moon", null, "Your floor is Night.", null, HelpAmethyst, false);
                    Arrow(helpPage, x + 40, helpY + h + 4, 26, HelpAmethyst, -90);
                    float h2 = StepCard(x, helpY + h + 34, w, "flask", null, "Its other inscription also lies, and its elixir is poisonous.", "Elixir: −30 HP", HelpAmethyst, false);
                    h += 34 + h2;
                    break;
            }
            helpY += Mathf.Max(text, h) + HelpBlockGap;
        }

        private float StepCard(float x, float y, float w, string icon, string image, string text, string note, Color tone, bool serif)
        {
            var card = FramedPanel("Deduction step", helpPage, x, y, w, 100, new Color(tone.r * .14f, tone.g * .1f, tone.b * .18f + .04f, .95f));
            card.raycastTarget = false; card.GetComponent<FrameBorder>().effectColor = new Color(tone.r, tone.g, tone.b, .85f);
            float tx = 96;
            if (image != null) { Photo(image, 12, 12, 140, 76, null, new UnityEngine.Rect(.3f, .35f, .4f, .4f), card.transform); tx = 168; }
            else Icon(card.transform, icon, 24, 28, 44, tone);
            TMP_Text line = serif
                ? Narrative("Step text", card.transform, text, tx, 14, w - tx - 16, 40, 25, true, TextAlignmentOptions.TopLeft)
                : Text("Step text", card.transform, text, tx, 14, w - tx - 16, 40, 25, true, TextAlignmentOptions.TopLeft);
            line.color = serif ? HelpCream : TextColor;
            float lh = Measure(line, w - tx - 16); line.rectTransform.sizeDelta = new Vector2(w - tx - 16, lh);
            float h = 14 + lh + 12;
            if (note != null)
            {
                var n = Text("Step note", card.transform, note, tx, 14 + lh + 4, w - tx - 16, 28, 20, false, TextAlignmentOptions.TopLeft);
                n.color = new Color(tone.r, tone.g, tone.b, 1); h += 30;
            }
            h = Mathf.Max(h, image != null ? 100 : 96);
            card.rectTransform.sizeDelta = new Vector2(w, h);
            return h;
        }

        private float ThrowCost(float x, float y, float w)
        {
            float h = Photo("elixir", x, y, w, w * .55f, null, new UnityEngine.Rect(.2f, .1f, .6f, .85f));
            var chip = Chip(x + 14, y + 14, "THROWN OR DRUNK: USED UP", Gold);
            Icon2(x + w - 70, y + 14, "throw", HelpCream);
            return h;
        }

        private RectTransform Icon2(float x, float y, string kind, Color color)
        {
            var back = Panel("Icon badge", helpPage, x, y, 56, 56, new Color(Ink.r, Ink.g, Ink.b, .85f)); back.sprite = Circle; back.raycastTarget = false;
            Icon(back.transform, kind, 12, 12, 32, color);
            return back.rectTransform;
        }

        private float RestorationFlow(float x, float y)
        {
            const float gap = 46; float w = (HelpContentWidth - 3 * gap) / 4, h = w * .8f;
            (string image, UnityEngine.Rect uv, string caption, string chip, Color tone)[] steps =
            {
                ("chest_gem", new UnityEngine.Rect(.3f, .1f, .5f, .75f), "A chest holding a gemstone", null, Gold),
                ("chest_gem", new UnityEngine.Rect(.4f, .5f, .16f, .2f), "Collect the gemstone", null, Gold),
                ("sanctuary_dormant", new UnityEngine.Rect(.25f, .1f, .5f, .85f), "Place it in its sanctuary", "UNRESTORED", Secondary),
                ("sanctuary_restored", new UnityEngine.Rect(.25f, .1f, .5f, .85f), "The sanctuary is restored", "RESTORED", Gold),
            };
            float tallest = 0;
            for (int i = 0; i < steps.Length; i++)
            {
                float sx = x + i * (w + gap);
                float sh = Photo(steps[i].image, sx, y, w, h, steps[i].caption, steps[i].uv);
                tallest = Mathf.Max(tallest, sh);
                var number = Panel("Step number", helpPage, sx + 10, y + 10, 40, 40, new Color(Ink.r, Ink.g, Ink.b, .9f)); number.sprite = Circle; number.raycastTarget = false;
                var nRim = number.gameObject.AddComponent<FrameBorder>(); nRim.effectColor = Gold; nRim.effectDistance = new Vector2(1.5f, -1.5f);
                var n = Text("Step digit", number.transform, (i + 1).ToString(), 0, 0, 40, 40, 22, true, TextAlignmentOptions.Center); n.color = Gold;
                if (steps[i].chip != null) Chip(sx + w - 150, y + h - 46, steps[i].chip, steps[i].tone);
                if (i < steps.Length - 1) Arrow(helpPage, sx + w + 6, y + h / 2 - 7, gap - 12, Gold);
            }
            return tallest;
        }

        private void JournalFigure(string image, UnityEngine.Rect crop, string caption, params (UnityEngine.Rect area, string label)[] highlights)
        {
            if(helpFigureLayouts==null)
            {
                var data=Resources.Load<TextAsset>("HowToPlay/illustration_layout");
                if(data!=null)helpFigureLayouts=JsonUtility.FromJson<HelpFigureLayouts>(data.text);
            }
            var layout=helpFigureLayouts?.figures!=null?Array.Find(helpFigureLayouts.figures,f=>f.image==image):null;
            if(layout!=null)crop=layout.crop;
            var texture = HelpImage(image);
            float w = HelpContentWidth, scale = w / crop.width, h = crop.height * scale;
            float tw = texture != null ? texture.width : 1800, th = texture != null ? texture.height : 900;
            var uv = new UnityEngine.Rect(crop.x / tw, 1 - (crop.y + crop.height) / th, crop.width / tw, crop.height / th);
            var frame = FramedPanel("Illustration " + image, helpPage, 0, helpY, w, h, Ink);
            frame.raycastTarget = false; frame.GetComponent<FrameBorder>().effectColor = new Color(Border.r, Border.g, Border.b, .6f);
            var picture = Rect("Picture", frame.transform, 0, 0, w, h).gameObject.AddComponent<RawImage>();
            picture.texture = texture; picture.uvRect = uv; picture.raycastTarget = false;
            var annotations=layout!=null?layout.annotations:Array.ConvertAll(highlights,a=>new HelpAnnotation{area=a.area,label=a.label});
            foreach (var annotation in annotations)
            {
                var area=annotation.area;
                float hx = (area.x - crop.x) * scale, hy = (area.y - crop.y) * scale, hw = area.width * scale, hh = area.height * scale;
                var box = Rect("Highlight", frame.transform, hx, hy, hw, hh);
                if(annotation.round)
                {
                    var ring=Panel("Highlight ring",box,0,0,hw,hh,Gold);ring.sprite=KnowledgeVisuals.SolidRing();ring.raycastTarget=false;
                }
                else foreach (var edge in new[] { (0f, 0f, hw, 2f), (0f, hh - 2f, hw, 2f), (0f, 0f, 2f, hh), (hw - 2f, 0f, 2f, hh) })
                    Panel("Highlight edge", box, edge.Item1, edge.Item2, edge.Item3, edge.Item4, Gold).raycastTarget = false;
            }
            var c = Text("Caption", helpPage, caption, 0, helpY + h + 8, w, 30, 21, false, TextAlignmentOptions.TopLeft);
            c.color = Secondary; c.fontStyle = FontStyles.Italic;
            float captionHeight=Measure(c,w);c.rectTransform.sizeDelta=new Vector2(w,captionHeight);
            helpY+=h+8+captionHeight+12;
            // Labels outside the screenshot never obscure the very UI being explained.
            foreach(var annotation in annotations)
            {
                var key=Text("Figure annotation",helpPage,"• "+annotation.label,0,helpY,w,30,24,false);key.color=Gold;
                float height=Measure(key,w);key.rectTransform.sizeDelta=new Vector2(w,height);helpY+=height+8;
            }
            helpY+=HelpBlockGap;
        }

        // ===================== Chapter 9: controls =====================

        private enum Mode { Press, Hold, Release, Move }

        private void HelpControls()
        {
            // Legend: how each control is used.
            float lx = 0;
            lx += Legend(lx, Mode.Press, "Press and release once") + 36;
            lx += Legend(lx, Mode.Hold, "Keep held until the keycap fills") + 36;
            Legend(lx, Mode.Release, "Let go early to cancel a hold");
            helpY += 64;

            // One full-width column: keys, then the action, then how the control is used.
            float w = HelpContentWidth;
            Group("footprints", "MOVEMENT", new[]
            {
                Row(Mode.Hold, "Move", "W", "A", "S", "D"),
                Row(Mode.Hold, "Move (alternative)", "↑", "←", "↓", "→"),
                Row(Mode.Move, "Look around", "@mouse"),
                Row(Mode.Hold, "Sprint while moving", "Left Shift"),
            });
            Group("hand", "INTERACTIONS", new[]
            {
                Row(Mode.Press, "Read or reopen an inscription", "E"),
                Row(Mode.Press, "Close an open inscription", "E", "/", "Esc"),
                Row(Mode.Press, "Open a chest, take a gemstone, place it in its sanctuary, or rest at a restored sanctuary (sets your checkpoint)", "E"),
                Row(Mode.Hold, "Choose an elevator floor, or awaken the Tower's Heart", "E"),
                Row(Mode.Press, "Pick up an elixir from its stand; press again at the same stand to return it", "F"),
                Row(Mode.Hold, "Drink the elixir you are holding", "E"),
                Row(Mode.Hold, "Throw the elixir you are holding at a Wisdom Veil one floor above or below", "@left"),
                Row(Mode.Press, "Cancel an interaction or a throw in progress", "@right"),
                Row(Mode.Release, "Let go before the keycap fills to cancel a hold", "E", "/", "@left"),
            });
            Group("book", "JOURNAL AND TOOLS", new[]
            {
                Row(Mode.Press, "Open or close the Journal", "J"),
                Row(Mode.Press, "Tutorials. While aiming at a chest, inscription or elixir, it opens that lesson; in the Journal, the lesson for the open tab", "T"),
                Row(Mode.Press, "Actions: your journey so far", "G"),
                Row(Mode.Press, "Route Plan: show or hide your planned route", "R"),
                Row(Mode.Press, "Route Planner: expand or collapse a floor's connections", "@left"),
                Row(Mode.Press, "Route Planner: set a floor as start or destination", "@right"),
                Row(Mode.Hold, "Route Planner: drag to pan the graph", "@drag"),
                Row(Mode.Move, "Route Planner: zoom (or use the + and − buttons)", "@wheel"),
            });
            Group("arrow", "NAVIGATION", new[]
            {
                Row(Mode.Press, "Pause, or close the open screen", "Esc"),
                Row(Mode.Press, "Tutorial explanations and observations: reveal the remaining text; press again to continue (Enter also works). Action steps advance automatically upon completion.", "E"),
                Row(Mode.Press, "Tutorial guide: previous page (Backspace also works)", "Q"),
                Row(Mode.Hold, "Skip the guided tutorial: keep held until the keycap fills", "X"),
                Row(Mode.Press, "Story pages: reveal the remaining text, then press again when ready to continue (Enter or Space also work)", "E"),
                Row(Mode.Press, "Story pages: go back", "Q"),
                Row(Mode.Hold, "Last opening page: begin your journey", "E"),
                Row(Mode.Press, "Dismiss a tutorial hint", "Enter"),
                Row(Mode.Press, "How to Play: previous or next chapter", "←", "/", "→"),
            });

            void Group(string icon, string title, (Mode mode, string action, string[] keys)[] rows)
            {
                helpY += ControlGroup(0, helpY, w, icon, title, rows) + 26;
            }
        }

        private static (Mode mode, string action, string[] keys) Row(Mode mode, string action, params string[] keys) => (mode, action, keys);

        private float Legend(float x, Mode mode, string text)
        {
            float w = ModeTag(helpPage, x, helpY + 8, mode);
            var t = Text("Legend " + mode, helpPage, text, x + w + 10, helpY + 4, 360, 40, 21, false); t.color = Secondary;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return w + 10 + t.GetPreferredValues(text).x;
        }

        private float ControlGroup(float x, float y, float w, string icon, string title, (Mode mode, string action, string[] keys)[] rows)
        {
            var group = FramedPanel("Controls " + title, helpPage, x, y, w, 100, new Color(Surface.r, Surface.g, Surface.b, .55f));
            group.raycastTarget = false;
            Icon(group.transform, icon, 22, 20, 30, Gold);
            var head = Text("Group title", group.transform, title, 64, 14, w - 80, 40, 22, true); head.color = Gold; head.characterSpacing = 6;
            Panel("Group rule", group.transform, 22, 60, w - 44, 1.5f, new Color(Gold.r, Gold.g, Gold.b, .35f)).raycastTarget = false;
            float ry = 74;
            foreach (var row in rows)
            {
                float kx = 22;
                // hold-to-confirm actions show HOLD inside the keycap ([HOLD E], [HOLD Left-click]).
                bool holdAction = row.mode == Mode.Hold && row.keys.Length == 1 && (row.keys[0] == "E" || row.keys[0] == "X" || row.keys[0] == "@left");
                if (holdAction) kx += row.keys[0] == "@left" ? HoldMouseKey(group.transform,kx,ry)+6 : Key(group.transform,row.keys[0],kx,ry,true,true)+6;
                else foreach (string key in row.keys) kx += Key(group.transform, key, kx, ry, row.mode == Mode.Hold) + 6;
                float ax = Mathf.Max(kx + 12, 22 + 330), aw = w - ax - 130;
                var action = Text("Control action", group.transform, row.action, ax, ry, aw, 44, 22, false, TextAlignmentOptions.MidlineLeft);
                float ah = Mathf.Max(44, Measure(action, aw)); action.rectTransform.sizeDelta = new Vector2(aw, ah);
                ModeTag(group.transform, w - 104, ry + 8, row.mode);
                ry += ah + 14;
            }
            float h = ry + 8;
            group.rectTransform.sizeDelta = new Vector2(w, h);
            return h;
        }

        /// <summary>Press / Hold / Release tag (Move rows have none).</summary>
        private float ModeTag(Transform parent, float x, float y, Mode mode)
        {
            if (mode == Mode.Move) return 0;
            string label = mode == Mode.Press ? "PRESS" : mode == Mode.Hold ? "HOLD" : "RELEASE";
            Color tone = mode == Mode.Press ? Accent : mode == Mode.Hold ? Gold : HelpRose;
            var tag = Panel("Mode " + label, parent, x, y, 86, 28, new Color(tone.r, tone.g, tone.b, mode == Mode.Hold ? .22f : .12f));
            tag.sprite = RoundedSprite; tag.type = Image.Type.Sliced; tag.raycastTarget = false;
            var rim = tag.gameObject.AddComponent<FrameBorder>(); rim.effectColor = tone; rim.effectDistance = new Vector2(1.25f, -1.25f);
            var t = Text("Mode text", tag.transform, label, 0, 0, 86, 28, 16, true, TextAlignmentOptions.Center); t.color = tone; t.characterSpacing = 3;
            if (mode == Mode.Hold) { var fill = Panel("Hold fill", tag.transform, 4, 22, 50, 3, tone); fill.raycastTarget = false; }
            return 86;
        }

        /// <summary>A keycap, mouse or separator; held keys carry a partial fill along the bottom. Returns its width.</summary>
        /// <summary>One keycap holding HOLD, the mouse with its left button lit, and "Left-click".</summary>
        private float HoldMouseKey(Transform parent, float x, float y)
        {
            const float h = 44;
            var cap = FramedPanel("Keycap HOLD Left-click", parent, x, y, 100, h, Selected);
            cap.sprite = RoundedSprite; cap.type = Image.Type.Sliced; cap.raycastTarget = false;
            var rim = cap.GetComponent<FrameBorder>(); rim.effectColor = Accent; rim.effectDistance = new Vector2(1.5f, -2.5f);
            var hold = Text("Key", cap.transform, "HOLD", 12, 0, 80, h - 4, 15, false, TextAlignmentOptions.MidlineLeft);
            hold.fontStyle = FontStyles.Bold; hold.color = Heading; hold.characterSpacing = 1;
            float hw = hold.GetPreferredValues("HOLD").x;
            float mw = MouseGlyph(cap.transform, "left", 12 + hw + 8, 0, Heading);
            float w = 12 + hw + 8 + mw + 12;
            cap.rectTransform.sizeDelta = new Vector2(w, h);
            var fill = Panel("Key hold fill", cap.transform, 4, h - 7, (w - 8) * .6f, 3, Gold); fill.raycastTarget = false;
            return w;
        }

        private float Key(Transform parent, string key, float x, float y, bool held, bool holdInside = false)
        {
            if (key == "|" || key == "/")
            {
                var sep = Text("Key separator", parent, key == "|" ? "or" : "/", x, y, key == "|" ? 30 : 16, 44, 19, false, TextAlignmentOptions.Center);
                sep.color = Secondary; return key == "|" ? 30 : 16;
            }
            if (key.StartsWith("@")) return MouseGlyph(parent, key.Substring(1), x, y);
            const float h = 44;
            string shown = holdInside ? HoldKey(key) : key;
            var probe = Text("Keycap probe", parent, shown, 0, 0, 300, h, 20, true);
            if (holdInside) probe.fontStyle = FontStyles.Bold;
            float w = Mathf.Max(h, probe.GetPreferredValues(shown).x + 24);
            Destroy(probe.gameObject);
            var cap = FramedPanel("Keycap " + key, parent, x, y, w, h, Selected);
            KeyPressFeedback.Bind(cap, key, held);
            cap.sprite = RoundedSprite; cap.type = Image.Type.Sliced; cap.raycastTarget = false;
            var rim = cap.GetComponent<FrameBorder>(); rim.effectColor = Accent; rim.effectDistance = new Vector2(1.5f, -2.5f);
            Panel("Keycap face", cap.transform, 3, 3, w - 6, h - 10, new Color(1, 1, 1, .06f)).raycastTarget = false;
            var label = Text("Key", cap.transform, shown, 0, 0, w, h - 4, 20, true, TextAlignmentOptions.Center); label.color = Heading;
            if (holdInside) label.fontStyle = FontStyles.Bold;
            if (held) { var fill = Panel("Key hold fill", cap.transform, 4, h - 7, (w - 8) * .6f, 3, Gold); fill.raycastTarget = false; }
            return w;
        }

        /// <summary>A small mouse: left / right button lit, "move" with arrows, "wheel" lit in the middle, "drag" with a lit left button and arrows.</summary>
        private float MouseGlyph(Transform parent, string kind, float x, float y) => MouseGlyph(parent, kind, x, y, Gold);

        private float MouseGlyph(Transform parent, string kind, float x, float y, Color wordColor)
        {
            const float mh = 44, mw = 32, half = mw / 2;
            var body = Panel("Mouse " + kind, parent, x, y, mw, mh, new Color(.92f, .89f, 1f, 1f));
            body.sprite = RoundedSprite; body.type = Image.Type.Sliced; body.raycastTarget = false;
            if (kind == "left" || kind == "drag") Panel("Mouse button lit", body.transform, 2, 2, half - 3, mh * .42f, Gold).raycastTarget = false;
            if (kind == "right") Panel("Mouse button lit", body.transform, half + 1, 2, half - 3, mh * .42f, Gold).raycastTarget = false;
            Panel("Mouse split", body.transform, half - .75f, 2, 1.5f, mh * .44f, Ink).raycastTarget = false;
            Panel("Mouse seam", body.transform, 2, mh * .44f, mw - 4, 1.5f, Ink).raycastTarget = false;
            if (kind == "wheel") Panel("Mouse wheel lit", body.transform, half - 3, 6, 6, 12, Gold).raycastTarget = false;
            float width = mw;
            string word = kind == "left" ? "Left-click" : kind == "right" ? "Right-click" : kind == "wheel" ? "Wheel" : kind == "drag" ? "Drag" : "Move mouse";
            var t = Text("Mouse word", parent, word, x + mw + 8, y, 160, mh, 19, true); t.color = wordColor;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            width += 8 + t.GetPreferredValues(word).x;
            return width;
        }

        /// <summary>Gentle, unscaled pulse for the closing line's glow (the game is paused while How to Play is open).</summary>
        private sealed class HelpGlowPulse : MonoBehaviour
        {
            private Image image; private float baseAlpha;
            private void Awake() { image = GetComponent<Image>(); baseAlpha = image.color.a; }
            private void Update()
            {
                var c = image.color; c.a = baseAlpha * (.7f + .3f * Mathf.Sin(Time.unscaledTime * 1.3f)); image.color = c;
            }
        }

        /// <summary>Keeps the gold rule beside a voice line as tall as the text.</summary>
        private sealed class HelpRuleFollower : MonoBehaviour
        {
            public RectTransform rule;
            private void LateUpdate()
            {
                if (rule == null) return;
                rule.sizeDelta = new Vector2(rule.sizeDelta.x, ((RectTransform)transform).sizeDelta.y - 4);
            }
        }
    }
}
