using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>Shared layout and original icon drawing for the production interface.</summary>
    public static class InterfaceElements
    {
        // Cool indigo/violet surfaces with near-white text. Overlay canvases bypass lighting and
        // post-processing, so these values are what the player sees regardless of floor lighting.
        public static readonly Color Ink = new Color32(14, 12, 38, 255);
        public static readonly Color Surface = new Color32(29, 24, 66, 255);
        public static readonly Color Selected = new Color32(56, 45, 118, 255);
        public static readonly Color Border = new Color32(136, 118, 222, 255);
        /// <summary>Warm light: reserved for Light identity and restored sanctuaries.</summary>
        public static readonly Color Gold = new Color32(255, 223, 156, 255);
        /// <summary>Serif headings and floor numbers.</summary>
        public static readonly Color Heading = new Color32(244, 239, 255, 255);
        /// <summary>Icons, rules, arrows and selection rims.</summary>
        public static readonly Color Accent = new Color32(182, 162, 255, 255);
        public static readonly Color Night = new Color32(196, 178, 255, 255);
        public static readonly Color TextColor = new Color32(246, 243, 255, 255);
        public static readonly Color Secondary = new Color32(214, 207, 244, 255);
        public static readonly Color Vitality = new Color32(232, 150, 222, 255);
        public static TMP_FontAsset BodyFont, TitleFont;
        /// <summary>Book serif for narrative passages (falls back to the title serif when not assigned).</summary>
        public static TMP_FontAsset NarrativeFont, NarrativeItalicFont;

        /// <summary>
        /// Narrative passage text: the book serif at its natural weight (never faux bold), centred, with
        /// generous line spacing. <paramref name="italic"/> selects the true italic face.
        /// </summary>
        public static TextMeshProUGUI Narrative(string name, Transform parent, string text, float x, float y, float w, float h, float size, bool italic = false, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var label = Text(name, parent, text, x, y, w, h, size, false, alignment);
            TMP_FontAsset font = italic && NarrativeItalicFont != null ? NarrativeItalicFont : NarrativeFont != null ? NarrativeFont : TitleFont;
            if (font != null && font != label.font)
            {
                label.font = font;
                if (!overlayFonts.TryGetValue(font, out var material) || material == null)
                {
                    material = new Material(font.material) { name = "Overlay " + font.name };
                    var shader = Shader.Find("TextMeshPro/Mobile/Distance Field"); if (shader != null) material.shader = shader;
                    material.SetFloat("_FaceDilate", .06f);
                    overlayFonts[font] = material;
                }
                label.fontSharedMaterial = material;
            }
            label.fontStyle = italic && NarrativeItalicFont == null ? FontStyles.Italic : FontStyles.Normal;
            label.lineSpacing = 12;
            return label;
        }
        private static Sprite circle, rounded, softGlow;
        internal static readonly Vector2[] HeartPoints =
        {
            new Vector2(.5f,.85f), new Vector2(.12f,.45f), new Vector2(.1f,.26f),
            new Vector2(.24f,.13f), new Vector2(.4f,.14f), new Vector2(.5f,.3f),
            new Vector2(.6f,.14f), new Vector2(.76f,.13f), new Vector2(.9f,.26f),
            new Vector2(.88f,.45f), new Vector2(.5f,.85f)
        };
        private static readonly Dictionary<TMP_FontAsset,Material> overlayFonts=new Dictionary<TMP_FontAsset,Material>();

        public static RectTransform Rect(string name, Transform parent, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        public static Image Panel(string name, Transform parent, float x, float y, float w, float h, Color color)
        {
            Image image = Rect(name, parent, x, y, w, h).gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        public static Image FramedPanel(string name, Transform parent, float x, float y, float w, float h, Color color, bool border = true)
        {
            var image = Panel(name,parent,x,y,w,h,color);
            image.sprite = Rounded;
            image.type = Image.Type.Sliced;
            if (border)
            {
                var edge = image.gameObject.AddComponent<FrameBorder>();
                edge.effectColor = new Color(Border.r,Border.g,Border.b,.65f);
                edge.effectDistance = new Vector2(1,-1);
            }
            return image;
        }

        public static void Subtitle(TMP_Text text)
        {
            text.color=TextColor;
            // A private TMP material keeps these changes out of other labels sharing the font.
            var material=text.fontMaterial;
            var unlit=Shader.Find("TextMeshPro/Mobile/Distance Field");if(unlit!=null) material.shader=unlit;
            material.SetColor("_OutlineColor",new Color(.015f,.008f,.025f,.95f));
            material.SetFloat("_OutlineWidth",.16f);
            material.EnableKeyword("OUTLINE_ON");
            material.SetColor("_UnderlayColor",new Color(0,0,0,.7f));
            material.SetFloat("_UnderlayOffsetX",.6f);material.SetFloat("_UnderlayOffsetY",-.7f);
            material.SetFloat("_UnderlaySoftness",.25f);material.EnableKeyword("UNDERLAY_ON");
        }

        public static void RoundedSurface(Image image)
        {image.sprite=Rounded;image.type=Image.Type.Sliced;}

        public static string CategoryIcon(string category) => category=="Routes"?"arrow":category=="Truth vs. Lies"?"book":"gem";

        /// <summary>Muted rose tint, border and badge colours that mark a contradicted (false) statement.</summary>
        public static readonly Color FalseTint = new Color32(92, 30, 66, 200), FalseRim = new Color32(238, 128, 168, 230),
            FalseBadgeFill = new Color32(150, 44, 88, 255), FalseMark = new Color32(255, 226, 236, 255);

        /// <summary>standalone status marks, no discs, rings or glows behind them.</summary>
        public static readonly Color FalseCross = new Color32(255, 118, 158, 255), UnverifiedMark = new Color32(190, 176, 246, 255);

        /// <summary>
        /// False-state mark: a clean, standalone, thick rose-pink cross (no circular backing, outline or glow).
        /// It sits at the row's far left. The returned image is an invisible holder for layout.
        /// </summary>
        public static Image FalseBadge(Transform parent, float x, float y, float size)
        {
            var badge = Panel("False badge", parent, x, y, size, size, new Color(0, 0, 0, 0));
            badge.raycastTarget = false;
            Icon(badge.transform, "crossBold", size * .08f, size * .08f, size * .84f, FalseCross);
            return badge;
        }

        /// <summary>Gives a statement row the contradicted treatment: rose-violet tint and a stronger rose border.</summary>
        public static void FalseRowStyle(Image row)
        {
            row.color = FalseTint;
            var rim = row.GetComponent<FrameBorder>();
            if (rim == null) rim = row.gameObject.AddComponent<FrameBorder>();
            rim.effectColor = FalseRim; rim.effectDistance = new Vector2(2f, -2f);
        }

        public static readonly Color TrueTint = new Color32(30, 70, 66, 205), TrueRim = new Color32(132, 226, 192, 215), TrueMark = new Color32(166, 236, 206, 255);
        public static readonly Color UnverifiedTint = new Color32(56, 45, 118, 120), UnverifiedRim = new Color32(136, 118, 222, 110);

        /// <summary>Statement panel tint by truth status: mint (true), rose (false), neutral violet (unverified).</summary>
        public static void TruthRowStyle(Image row, bool? verified)
        {
            if (verified == false) { FalseRowStyle(row); return; }
            row.color = verified == true ? TrueTint : UnverifiedTint;
            var rim = row.GetComponent<FrameBorder>();
            if (rim == null) rim = row.gameObject.AddComponent<FrameBorder>();
            rim.effectColor = verified == true ? TrueRim : UnverifiedRim;
            rim.effectDistance = verified == true ? new Vector2(1.5f, -1.5f) : new Vector2(1f, -1f);
        }

        /// <summary>Status mark placed inside a statement panel: check, the false badge, or a question mark.</summary>
        public static void TruthStatus(Transform parent, bool? verified, float x, float y, float size)
        {
            if (verified == false) { FalseBadge(parent, x, y, size); return; }
            // Same footprint and weight for all three marks: standalone glyphs, no circular backgrounds or outlines.
            if (verified == true)
            {
                var holder = Panel("True badge", parent, x, y, size, size, new Color(0, 0, 0, 0));
                holder.raycastTarget = false;
                Icon(holder.transform, "check", size * .06f, size * .06f, size * .88f, TrueMark);
                return;
            }
            var unknown = Panel("Unverified badge", parent, x, y, size, size, new Color(0, 0, 0, 0));
            unknown.raycastTarget = false;
            var mark = Text("Unverified", unknown.transform, "?", 0, -1, size, size, size * 1.02f, false, TextAlignmentOptions.Center);
            mark.color = UnverifiedMark; mark.fontStyle = FontStyles.Bold; mark.outlineWidth = 0;
        }

        public static void VerificationIcon(Transform parent,bool? verified,float x,float y,float size)
        {
            if(verified.HasValue) Icon(parent,verified.Value?"check":"cross",x,y,size,verified.Value?new Color(.65f,.91f,.8f):new Color(1,.55f,.65f));
            else Text("Unverified",parent,"?",x,y,size,size,size,false,TextAlignmentOptions.Center);
        }

        /// <summary>
        /// hold actions show HOLD and the input inside ONE keycap ("[HOLD E]", "[HOLD Left-click]"):
        /// a slightly smaller bold HOLD, a small gap, then the key, all vertically centred on the key's line.
        /// Plain presses keep the simple "[E]" keycap.
        /// </summary>
        public static string HoldKey(string key) => $"<size=74%><voffset=0.09em><cspace=0.06em>HOLD</cspace></voffset></size><space=0.32em>{key}";

        /// <summary>An inscription statement as quoted speech: the words are a claim, not established fact.</summary>
        public static string Quote(string statement) => "\u201C" + statement + "\u201D";

        /// <summary>
        /// A thin line through every rendered line of <paramref name="text"/> (quotation marks excluded), drawn as
        /// child images so its weight stays fine and the original words remain easy to read beneath it.
        /// </summary>
        public static void StrikeThrough(TMP_Text text, Color color, float thickness = 2f)
        {
            Transform old = text.transform.Find("Strikethrough");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            text.ForceMeshUpdate(true);
            var info = text.textInfo;
            var root = new GameObject("Strikethrough", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(text.transform, false);
            root.anchorMin = root.anchorMax = text.rectTransform.pivot; root.pivot = Vector2.zero; root.anchoredPosition = Vector2.zero; root.sizeDelta = Vector2.zero;
            for (int l = 0; l < info.lineCount; l++)
            {
                var line = info.lineInfo[l];
                float left = float.MaxValue, right = float.MinValue;
                for (int c = line.firstCharacterIndex; c <= line.lastCharacterIndex && c < info.characterCount; c++)
                {
                    var glyph = info.characterInfo[c];
                    if (!glyph.isVisible || glyph.character == '\u201C' || glyph.character == '\u201D') continue;
                    left = Mathf.Min(left, glyph.bottomLeft.x); right = Mathf.Max(right, glyph.topRight.x);
                }
                if (right <= left) continue;
                var stroke = new GameObject("Strike line " + l, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                stroke.transform.SetParent(root, false); stroke.color = color; stroke.raycastTarget = false;
                var rect = stroke.rectTransform; rect.anchorMin = rect.anchorMax = Vector2.zero; rect.pivot = new Vector2(0, .5f);
                rect.anchoredPosition = new Vector2(left - 1, line.baseline + text.fontSize * .27f); rect.sizeDelta = new Vector2(right - left + 2, thickness);
            }
        }

        public static TextMeshProUGUI Text(string name, Transform parent, string text, float x, float y, float w, float h, float size = 26, bool title = false, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var label = Rect(name, parent, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            bool serif=title && (size>=34 || int.TryParse(text,out _));
            label.font = serif && TitleFont != null ? TitleFont : BodyFont != null ? BodyFont : TMP_Settings.defaultFontAsset;
            if(!overlayFonts.TryGetValue(label.font,out var fontMaterial) || fontMaterial==null)
            {
                fontMaterial=new Material(label.font.material){name="Overlay "+label.font.name};
                var shader=Shader.Find("TextMeshPro/Mobile/Distance Field");if(shader!=null) fontMaterial.shader=shader;
                // A slight dilation keeps small sans-serif labels from rendering thin and grey at 720p.
                fontMaterial.SetFloat("_FaceDilate",label.font==TitleFont?.04f:.12f);
                overlayFonts[label.font]=fontMaterial;
            }
            label.fontSharedMaterial=fontMaterial;
            label.text = text;
            label.fontSize = size;
            label.color = serif ? Heading : TextColor;
            label.fontStyle=title && !serif?FontStyles.Bold:FontStyles.Normal;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal;
            return label;
        }

        public static Button Button(string name, Transform parent, string label, float x, float y, float w, float h, UnityAction action, bool round = false, float size = 26)
        {
            var image = Panel(name, parent, x, y, w, h, Surface);
            image.sprite = round ? Circle : Rounded;
            if (!round) image.type = Image.Type.Sliced;
            var outline = image.gameObject.AddComponent<FrameBorder>();
            outline.effectColor = Border;
            outline.effectDistance = new Vector2(1.25f, -1.25f);
            var button = image.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.22f, 1.22f, 1.32f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(.72f,.7f,.88f);
            colors.disabledColor = new Color(.66f, .62f, .82f, .55f); // muted indigo, never grey
            colors.fadeDuration = 0.12f;
            button.colors = colors;
            var caption=Text("Label", image.transform, label, 8, 3, w - 16, h - 6, size, round, TextAlignmentOptions.Center);
            if(!round) caption.fontStyle=FontStyles.Bold;
            if (action != null) button.onClick.AddListener(action);
            return button;
        }

        public static ScrollRect Scroll(Transform parent, float x, float y, float width, float height, out RectTransform content)
        {
            var root = Rect("Scroll", parent, x, y, width, height);
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            var view = Panel("Viewport", root, 0, 0, width - 16, height, new Color(0, 0, 0, 0.015f));
            view.gameObject.AddComponent<RectMask2D>();
            content = Rect("Entries", view.transform, 0, 0, width - 22, 10);
            scroll.viewport = view.rectTransform;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 55;
            // a thin, subtly rounded dark-purple track with a lighter purple thumb, inset within the
            // panel, and hidden whenever the content fits.
            var rail = Panel("Scroll rail", root, width - 10, 4, ScrollbarWidth, height - 8, ScrollTrack);
            StyleScrollbar(rail, out var handle);
            var bar = rail.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return scroll;
        }

        public const float ScrollbarWidth = 6f;
        public static readonly Color ScrollTrack = new Color(.13f, .09f, .23f, .95f), ScrollThumb = new Color(.58f, .49f, .82f, 1f);

        /// <summary>Shared scrollbar look: rounded track and a thumb that fills it (offsets zero, driven by the Scrollbar).</summary>
        public static void StyleScrollbar(Image rail, out Image handle)
        {
            rail.sprite = Rounded; rail.type = Image.Type.Sliced; rail.pixelsPerUnitMultiplier = 4;
            handle = Panel("Handle", rail.transform, 0, 0, 1, 1, ScrollThumb);
            handle.sprite = Rounded; handle.type = Image.Type.Sliced; handle.pixelsPerUnitMultiplier = 4;
            var r = handle.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        }

        public static Sprite Circle
        {
            get
            {
                if (circle != null) return circle;
                var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32, 32));
                    texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(32 - distance)));
                }
                texture.Apply();
                circle = Sprite.Create(texture, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f));
                return circle;
            }
        }

        /// <summary>Radial glow with a soft falloff, for atmospheric light rather than hard discs.</summary>
        public static Sprite SoftGlow
        {
            get
            {
                if (softGlow != null) return softGlow;
                var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    float d = Mathf.Clamp01(Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(32, 32)) / 32f);
                    texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(1 - d, 2.2f)));
                }
                texture.Apply();
                softGlow = Sprite.Create(texture, new Rect(0, 0, 64, 64), new Vector2(.5f, .5f));
                return softGlow;
            }
        }

        private static Sprite windowGradient;

        /// <summary>
        /// Rounded window surface with a baked midnight-indigo (top) to deep-violet (bottom) gradient.
        /// 9-sliced: the stretched centre keeps the vertical gradient; 16-unit corners at multiplier 2.
        /// </summary>
        public static Sprite WindowGradient
        {
            get
            {
                if (windowGradient != null) return windowGradient;
                const int w = 96, h = 256, radius = 32;
                Color top = new Color32(17, 14, 46, 255), bottom = new Color32(36, 21, 70, 255);
                var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Window gradient" };
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    Vector2 q = new Vector2(Mathf.Abs(x + .5f - w / 2f) - (w / 2f - radius), Mathf.Abs(y + .5f - h / 2f) - (h / 2f - radius));
                    float distance = new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - radius;
                    Color c = Color.Lerp(bottom, top, (y + .5f) / h);
                    c.a = Mathf.Clamp01(.5f - distance);
                    texture.SetPixel(x, y, c);
                }
                texture.Apply(false, true);
                windowGradient = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(34, 34, 34, 34));
                return windowGradient;
            }
        }

        /// <summary>
        /// Framed overlay window: gradient surface, thin lavender border and four small diamond corner
        /// marks. Returns the window surface (opaque) so content keeps strong contrast.
        /// </summary>
        public static Image Window(string name, Transform parent, float x, float y, float w, float h)
        {
            var window = Panel(name, parent, x, y, w, h, Color.white);
            window.sprite = WindowGradient; window.type = Image.Type.Sliced; window.pixelsPerUnitMultiplier = 2;
            var rim = window.gameObject.AddComponent<FrameBorder>();
            rim.effectColor = new Color32(176, 160, 232, 200); rim.effectDistance = new Vector2(1.5f, -1.5f);
            var inner = Panel(name + " inner rule", window.transform, 10, 10, w - 20, h - 20, new Color(0, 0, 0, 0));
            inner.raycastTarget = false; inner.sprite = Rounded; inner.type = Image.Type.Sliced;
            var innerRim = inner.gameObject.AddComponent<FrameBorder>(); innerRim.useGraphicAlpha = false;
            innerRim.effectColor = new Color(Accent.r, Accent.g, Accent.b, .16f); innerRim.effectDistance = new Vector2(1.5f, -1.5f);
            foreach (var corner in new[] { new Vector2(10, 10), new Vector2(w - 10, 10), new Vector2(10, h - 10), new Vector2(w - 10, h - 10) })
            {
                var mark = Panel("Corner mark", window.transform, 0, 0, 9, 9, new Color32(196, 180, 246, 230));
                mark.raycastTarget = false;
                mark.rectTransform.pivot = new Vector2(.5f, .5f);
                mark.rectTransform.anchoredPosition = new Vector2(corner.x, -corner.y);
                mark.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            }
            return window;
        }

        private static Sprite arrowSprite;

        /// <summary>
        /// Shared right-pointing arrow: a straight shaft merging into a solid triangular head, rendered once with
        /// 4×4 supersampled coverage so the tip stays sharp and the joint has no notch. Rotate the icon for other
        /// directions.
        /// </summary>
        public static Sprite ArrowSprite
        {
            get
            {
                if (arrowSprite != null) return arrowSprite;
                const int n = 128, samples = 4;
                const float shaftStart = .1f, shaftHalf = .065f, headBase = .54f, headHalf = .27f, tip = .92f;
                var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Arrow" };
                bool Inside(float u, float v)
                {
                    float dy = Mathf.Abs(v - .5f);
                    if (u >= shaftStart && u <= headBase + .01f && dy <= shaftHalf) return true;
                    // Head: a triangle from the base line to the tip.
                    return u >= headBase && u <= tip && dy <= headHalf * (tip - u) / (tip - headBase);
                }
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < samples; sy++) for (int sx = 0; sx < samples; sx++)
                        if (Inside((x + (sx + .5f) / samples) / n, (y + (sy + .5f) / samples) / n)) hits++;
                    texture.SetPixel(x, y, new Color(1, 1, 1, hits / (float)(samples * samples)));
                }
                texture.Apply(false, true);
                arrowSprite = Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
                return arrowSprite;
            }
        }

        /// <summary>The shared rounded-rectangle surface sprite (10-unit corners, 9-sliced).</summary>
        public static Sprite RoundedSprite => Rounded;

        private static Sprite Rounded
        {
            get
            {
                if (rounded != null) return rounded;
                var texture = new Texture2D(32,32,TextureFormat.RGBA32,false);
                texture.wrapMode=TextureWrapMode.Clamp;
                for(int y=0;y<32;y++) for(int x=0;x<32;x++)
                {
                    Vector2 q = new Vector2(Mathf.Abs(x+.5f-16)-6,Mathf.Abs(y+.5f-16)-6);
                    float distance = new Vector2(Mathf.Max(q.x,0),Mathf.Max(q.y,0)).magnitude + Mathf.Min(Mathf.Max(q.x,q.y),0)-10;
                    texture.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(.5f-distance)));
                }
                texture.Apply();
                rounded=Sprite.Create(texture,new Rect(0,0,32,32),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,new Vector4(11,11,11,11));
                return rounded;
            }
        }

        public static void Icon(Transform parent, string kind, float x, float y, float size, Color color)
        {
            if (kind == "heartFilled")
            {
                var fill = Rect(kind + " icon", parent, x, y, size, size).gameObject.AddComponent<FilledHeartGraphic>();
                fill.color = color;
                fill.raycastTarget = false;
                return;
            }
            var root = Rect(kind + " icon", parent, x, y, size, size);
            void Line(float x1, float y1, float x2, float y2, float thickness = 2.5f)
            {
                Vector2 a = new Vector2(x1 * size, -y1 * size), b = new Vector2(x2 * size, -y2 * size);
                var stroke = Panel("Stroke", root, 0, 0, Vector2.Distance(a, b), thickness, color).rectTransform;
                stroke.pivot = new Vector2(0, 0.5f);
                stroke.anchoredPosition = a;
                stroke.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
                stroke.GetComponent<Image>().raycastTarget = false;
            }
            if (kind == "heart")
            {
                float thickness = Mathf.Max(1f, size * 2.5f / 30f);
                for (int i = 0; i < HeartPoints.Length - 1; i++)
                    Line(HeartPoints[i].x, HeartPoints[i].y, HeartPoints[i + 1].x, HeartPoints[i + 1].y, thickness);
            }
            else if (kind == "book")
            {
                Line(.5f,.2f,.5f,.85f); Line(.12f,.15f,.5f,.24f); Line(.5f,.24f,.88f,.15f);
                Line(.12f,.15f,.12f,.76f); Line(.88f,.15f,.88f,.76f); Line(.12f,.76f,.5f,.85f); Line(.5f,.85f,.88f,.76f);
            }
            else if(kind=="floors")
            {
                for(int i=0;i<3;i++)
                {
                    float y0=.18f+i*.28f;
                    Line(.12f,y0,.88f,y0);Line(.12f,y0+.13f,.88f,y0+.13f);
                    Line(.22f,y0,.22f,y0+.13f);Line(.78f,y0,.78f,y0+.13f);
                }
            }

            else if(kind=="route")
            {
                Line(.22f,.25f,.72f,.5f);Line(.72f,.5f,.3f,.8f);
                foreach(var p in new[]{new Vector2(.22f,.25f),new Vector2(.72f,.5f),new Vector2(.3f,.8f)})
                    for(int i=0;i<12;i++)
                    {float a=i*Mathf.PI/6,b=(i+1)*Mathf.PI/6;Line(p.x+.12f*Mathf.Cos(a),p.y+.12f*Mathf.Sin(a),p.x+.12f*Mathf.Cos(b),p.y+.12f*Mathf.Sin(b));}
            }
            else if(kind=="tablet")
            {
                Line(.2f,.12f,.8f,.12f);Line(.2f,.12f,.2f,.88f);Line(.8f,.12f,.8f,.88f);Line(.2f,.88f,.8f,.88f);
                for(int i=0;i<3;i++) Line(.33f,.32f+i*.17f,.67f,.32f+i*.17f);
            }
            else if(kind=="identity")
            {
                for(int i=0;i<24;i++)
                {
                    float a=i*Mathf.PI/12,b=(i+1)*Mathf.PI/12;
                    Line(.5f+.35f*Mathf.Cos(a),.5f+.35f*Mathf.Sin(a),.5f+.35f*Mathf.Cos(b),.5f+.35f*Mathf.Sin(b));
                }
                Line(.5f,.15f,.5f,.85f);
                Line(.61f,.32f,.72f,.43f);Line(.61f,.48f,.75f,.62f);Line(.6f,.65f,.65f,.7f);
            }
            else if(kind=="bulb")
            {
                for(int i=0;i<20;i++)
                {
                    float a=(130+i*14)*Mathf.Deg2Rad,b=(130+(i+1)*14)*Mathf.Deg2Rad;
                    Line(.5f+.27f*Mathf.Cos(a),.35f+.27f*Mathf.Sin(a),.5f+.27f*Mathf.Cos(b),.35f+.27f*Mathf.Sin(b),2);
                }
                Line(.326f,.557f,.37f,.72f,2);Line(.674f,.557f,.63f,.72f,2);
                Line(.37f,.72f,.63f,.72f,2);Line(.38f,.83f,.62f,.83f,2);Line(.44f,.93f,.56f,.93f,2);
            }
            else if(kind=="sun")
            {
                for(int i=0;i<20;i++)
                {
                    float a=i*Mathf.PI*2/20,b=(i+1)*Mathf.PI*2/20;
                    Line(.5f+.22f*Mathf.Cos(a),.5f+.22f*Mathf.Sin(a),.5f+.22f*Mathf.Cos(b),.5f+.22f*Mathf.Sin(b));
                }
                for(int i=0;i<8;i++)
                {
                    float a=i*Mathf.PI/4;
                    Line(.5f+.32f*Mathf.Cos(a),.5f+.32f*Mathf.Sin(a),.5f+.46f*Mathf.Cos(a),.5f+.46f*Mathf.Sin(a));
                }
            }
            else if(kind=="moon")
            {
                for(int i=0;i<20;i++)
                {
                    float a=(60+i*12)*Mathf.Deg2Rad,b=(60+(i+1)*12)*Mathf.Deg2Rad;
                    Line(.5f+.35f*Mathf.Cos(a),.5f+.35f*Mathf.Sin(a),.5f+.35f*Mathf.Cos(b),.5f+.35f*Mathf.Sin(b));
                    float c=(251-i*7.1f)*Mathf.Deg2Rad,d=(251-(i+1)*7.1f)*Mathf.Deg2Rad;
                    Line(.78f+.32f*Mathf.Cos(c),.5f+.32f*Mathf.Sin(c),.78f+.32f*Mathf.Cos(d),.5f+.32f*Mathf.Sin(d));
                }
            }
            else if(kind=="footprints")
            {
                for(int i=0;i<2;i++)
                {
                    var foot=Panel("Foot",root,size*(i==0?.16f:.58f),size*(i==0?.44f:.14f),size*.21f,size*.38f,color);
                    foot.sprite=Circle;foot.raycastTarget=false;foot.rectTransform.localEulerAngles=new Vector3(0,0,i==0?12:-12);
                    var toe=Panel("Toe",root,size*(i==0?.1f:.62f),size*(i==0?.28f:0),size*.18f,size*.18f,color);
                    toe.sprite=Circle;toe.raycastTarget=false;
                }
            }
            else if (kind == "chevron" || kind == "arrow")
            {
                // One shared filled arrow sprite: the shaft runs into a solid pointed head with no seams.
                var arrow = Panel("Arrow", root, 0, 0, size, size, color);
                arrow.sprite = ArrowSprite; arrow.preserveAspect = true; arrow.raycastTarget = false;
            }
            else if (kind == "check") { Line(.15f,.5f,.4f,.75f,4); Line(.4f,.75f,.9f,.2f,4); }
            else if (kind == "cross") { float t = Mathf.Max(4, size * .13f); Line(.22f,.22f,.78f,.78f,t); Line(.22f,.78f,.78f,.22f,t); }
            // Corner brackets pointing outwards (Fullscreen) or inwards (Exit Fullscreen).
            else if (kind == "expand")
            { float t = Mathf.Max(2.5f, size * .1f); Line(.1f,.1f,.42f,.1f,t); Line(.1f,.1f,.1f,.42f,t); Line(.9f,.1f,.58f,.1f,t); Line(.9f,.1f,.9f,.42f,t);
              Line(.1f,.9f,.42f,.9f,t); Line(.1f,.9f,.1f,.58f,t); Line(.9f,.9f,.58f,.9f,t); Line(.9f,.9f,.9f,.58f,t); }
            else if (kind == "collapse")
            { float t = Mathf.Max(2.5f, size * .1f); Line(.38f,.1f,.38f,.38f,t); Line(.1f,.38f,.38f,.38f,t); Line(.62f,.1f,.62f,.38f,t); Line(.62f,.38f,.9f,.38f,t);
              Line(.38f,.9f,.38f,.62f,t); Line(.1f,.62f,.38f,.62f,t); Line(.62f,.9f,.62f,.62f,t); Line(.62f,.62f,.9f,.62f,t); }
            // Action Log: a scroll with written lines.
            else if (kind == "scroll")
            { Line(.22f,.12f,.78f,.12f); Line(.22f,.88f,.78f,.88f); Line(.22f,.12f,.22f,.88f); Line(.78f,.12f,.78f,.88f);
              Line(.34f,.32f,.66f,.32f); Line(.34f,.5f,.66f,.5f); Line(.34f,.68f,.56f,.68f); }
            else if (kind == "flask")
            { Line(.4f,.1f,.6f,.1f); Line(.42f,.1f,.42f,.38f); Line(.58f,.1f,.58f,.38f); Line(.42f,.38f,.18f,.86f); Line(.58f,.38f,.82f,.86f); Line(.18f,.86f,.82f,.86f); Line(.3f,.62f,.7f,.62f); }
            else if (kind == "chest")
            { Line(.12f,.42f,.88f,.42f); Line(.12f,.42f,.12f,.86f); Line(.88f,.42f,.88f,.86f); Line(.12f,.86f,.88f,.86f);
              Line(.12f,.42f,.2f,.18f); Line(.88f,.42f,.8f,.18f); Line(.2f,.18f,.8f,.18f); Line(.5f,.42f,.5f,.58f,4); }
            else if (kind == "elevator")
            { Line(.18f,.1f,.82f,.1f); Line(.18f,.9f,.82f,.9f); Line(.18f,.1f,.18f,.9f); Line(.82f,.1f,.82f,.9f);
              Line(.5f,.24f,.36f,.42f); Line(.5f,.24f,.64f,.42f); Line(.5f,.76f,.36f,.58f); Line(.5f,.76f,.64f,.58f); }
            else if (kind == "hand")
            { Line(.5f,.88f,.5f,.16f,3.5f); Line(.5f,.16f,.28f,.4f,3.5f); Line(.5f,.16f,.72f,.4f,3.5f); Line(.2f,.88f,.8f,.88f); }
            else if (kind == "return")
            { Line(.5f,.12f,.5f,.8f,3.5f); Line(.5f,.8f,.28f,.56f,3.5f); Line(.5f,.8f,.72f,.56f,3.5f); Line(.2f,.9f,.8f,.9f); }
            else if (kind == "throw")
            { Line(.12f,.82f,.4f,.5f); Line(.4f,.5f,.72f,.3f); Line(.72f,.3f,.9f,.26f); Line(.9f,.26f,.74f,.16f); Line(.9f,.26f,.8f,.42f); }
            else if (kind == "flag")
            { Line(.24f,.1f,.24f,.92f,3.5f); Line(.24f,.12f,.82f,.26f); Line(.82f,.26f,.24f,.46f); }
            else if (kind == "crossBold" || kind == "crossOutline")
            { float width=(kind=="crossOutline"?.2f:.13f)*size; Line(.16f,.16f,.84f,.84f,width); Line(.16f,.84f,.84f,.16f,width); }
            else
            {
                Line(.5f,.08f,.9f,.4f); Line(.9f,.4f,.5f,.92f); Line(.5f,.92f,.1f,.4f); Line(.1f,.4f,.5f,.08f);
                Line(.1f,.4f,.9f,.4f); Line(.3f,.4f,.5f,.92f); Line(.7f,.4f,.5f,.92f);
            }
        }

    }
}
