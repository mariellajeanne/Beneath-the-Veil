using System;
using System.Collections;
using System.Collections.Generic;
using BeneathTheVeil.Interactions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using BeneathTheVeil.Environment;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Contextual interaction prompts, immediate and hold-to-confirm key hints (see
    /// <see cref="KeyHintView"/>), target labels, notifications and the inscription-reading panel.
    /// </summary>
    public class InteractionPromptUI : MonoBehaviour
    {
        [Tooltip("Free hint line above the key hints, e.g. aiming instructions.")]
        [SerializeField] private TMP_Text promptText;
        [Tooltip("Name of the looked-at object, above its key hints.")]
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private KeyHintView primaryHint;
        [SerializeField] private KeyHintView secondaryHint;
        [SerializeField] private TMP_Text targetLabelText;
        [SerializeField] private TMP_Text toastText;
        [SerializeField] private CanvasGroup toastGroup;
        [SerializeField] private CanvasGroup readingPanel;
        [SerializeField] private TMP_Text readingTitle;
        [SerializeField] private TMP_Text readingBody;
        [SerializeField, Min(0.1f)] private float toastFadeTime = 0.4f;

        private Coroutine toastRoutine;
        private string shownTitle;
        private ActionHint? shownPrimary, shownSecondary;
        private Image actionBacking;
        private Coroutine readingFade;
        private bool readingOpen;
        private int readingFloor;
        private Transform statementRows;
        private RectTransform tutorialShortcut;
        private Image tutorialDivider;
        // Gap between two main actions, and the wider gap (with a divider centred in it) that separates the
        // secondary tutorial group from the main interaction so they read as two distinct controls.
        private const float ShortcutGap = 28f, GroupGap = 52f;

        // Object-relative prompt: one compact panel placed beside, above or below the targeted object.
        private const float PadX = 18f, PadY = 14f, ObjectGap = 16f, ScreenMargin = 20f, MaxRowWidth = 640f, RowHeight = 60f;
        public const float PromptFadeTime = .17f;
        private RectTransform promptRoot, actionRow;
        private CanvasGroup promptGroup;
        private Interactable anchorTarget;
        private Camera anchorCamera;
        private readonly List<Renderer> anchorRenderers = new List<Renderer>();
        private string placement;
        private float misfitTime, promptAlpha;
        private Vector2 shownPosition;
        private bool placed, pendingClear, holdingPrompt, stacked;
        private static Sprite promptSprite, promptMask;
        // elevator destination card (replaces the name line while aiming at an available destination).
        private RectTransform destinationRoot;
        private Image destinationWash, destinationDivider;
        private int destinationFloor, destinationKey = -1;
        private float destinationHeight;
        private UnityEngine.Object anchorGroup;
        /// <summary>The floor whose destination card is shown (0 = none).</summary>
        public int DestinationFloor => destinationFloor;
        public RectTransform DestinationCardRect => destinationRoot;

        /// <summary>Where the prompt currently sits relative to its object: right, left, above, below, fallback or screen.</summary>
        public string PromptPlacement => placement;
        public RectTransform PromptRect => promptRoot;
        public float PromptAlpha => promptAlpha;
        public Interactable PromptAnchor => anchorTarget;

        public bool IsReading => readingOpen;
        /// <summary>the time (Time.time) at which the open reading panel becomes fully readable.</summary>
        public float ReadableSince { get; private set; } = -1f;
        public const float ReadingFadeIn = .35f;
        public bool HasActions => !pendingClear && (shownPrimary.HasValue || shownSecondary.HasValue);
        public KeyHintView PrimaryHint => primaryHint;
        public KeyHintView SecondaryHint => secondaryHint;

        private void Awake()
        {
            ClearPrompt();
            SetTargetLabel(null);
            toastGroup.alpha = 0f;
            HideReading();
        }

        private void Start()
        {
            var scaler=GetComponent<CanvasScaler>();if(scaler!=null) scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            BuildPromptRoot();
            BuildTutorialShortcut(promptRoot);
            foreach(var text in new[]{titleText,promptText,targetLabelText})
            {if(InterfaceElements.BodyFont!=null) text.font=InterfaceElements.BodyFont;InterfaceElements.Subtitle(text);}
            // the floating target label ("Floor 02 · Wisdom Veil") is a prompt-style panel: the same
            // gradient sprite, faint lavender edge, 26 px bold title text and 18 / 14 padding, hugging its text.
            targetLabelText.fontSize=26;targetLabelText.fontStyle=FontStyles.Bold;targetLabelText.color=new Color(1f,.9f,.72f);
            targetLabelText.alignment=TextAlignmentOptions.Center;targetLabelText.outlineWidth=0;
            targetLabelBacking=InterfaceElements.Panel("Target label backing",targetLabelText.transform.parent,0,0,10,10,Color.white);
            targetLabelBacking.sprite=PromptSprite();targetLabelBacking.type=Image.Type.Sliced;targetLabelBacking.raycastTarget=false;
            var labelEdge=targetLabelBacking.gameObject.AddComponent<FrameBorder>();labelEdge.effectColor=new Color(.93f,.89f,1f,.26f);labelEdge.effectDistance=new Vector2(1f,-1f);
            var lb=targetLabelBacking.rectTransform;var lt=targetLabelText.rectTransform;
            lb.anchorMin=lt.anchorMin;lb.anchorMax=lt.anchorMax;lb.pivot=new Vector2(.5f,.5f);
            targetLabelBacking.transform.SetSiblingIndex(targetLabelText.transform.GetSiblingIndex());
            SetTargetLabel(targetLabelText.enabled?targetLabelText.text:null);
            titleText.color=new Color(1f,.9f,.72f);promptText.color=InterfaceElements.Secondary;
            readingPanel.GetComponent<RectTransform>().sizeDelta=new Vector2(1000,510);
            var readingBackground=readingPanel.GetComponent<Image>();
            InterfaceElements.RoundedSurface(readingBackground);
            readingBackground.color=InterfaceElements.Surface;
            var edge=readingPanel.gameObject.AddComponent<FrameBorder>();edge.effectColor=InterfaceElements.Border;edge.effectDistance=new Vector2(1.25f,-1.25f);
            readingTitle.font=InterfaceElements.TitleFont??readingTitle.font;readingTitle.fontSize=39;readingTitle.color=InterfaceElements.Heading;
            readingTitle.rectTransform.anchorMin=readingTitle.rectTransform.anchorMax=new Vector2(0,1);
            readingTitle.rectTransform.pivot=new Vector2(0,1);readingTitle.rectTransform.anchoredPosition=new Vector2(92,-24);
            readingTitle.rectTransform.sizeDelta=new Vector2(500,58);readingTitle.alignment=TextAlignmentOptions.MidlineLeft;
            var hint=readingPanel.transform.Find("Hint").GetComponent<TMP_Text>();hint.text="E  Close";hint.fontSize=26;
            hint.text="Close";hint.rectTransform.anchorMin=hint.rectTransform.anchorMax=new Vector2(0,1);
            hint.rectTransform.pivot=new Vector2(0,1);hint.rectTransform.anchoredPosition=new Vector2(485,-446);hint.rectTransform.sizeDelta=new Vector2(90,40);
            var closeKey=InterfaceElements.FramedPanel("Reading key outline",readingPanel.transform,435,448,36,36,InterfaceElements.Ink);
            closeKey.raycastTarget=false;InterfaceElements.Text("Reading key",closeKey.transform,"E",0,0,36,36,24,false,TextAlignmentOptions.Center);
            InterfaceElements.Icon(readingPanel.transform,"tablet",32,34,42,InterfaceElements.Accent);
            hint.color=InterfaceElements.Secondary;
            InterfaceElements.Panel("Tablet upper rule",readingPanel.transform,32,122,936,1,InterfaceElements.Border).raycastTarget=false;
            InterfaceElements.Panel("Tablet footer rule",readingPanel.transform,32,430,936,1,InterfaceElements.Border).raycastTarget=false;
        }

        /// <summary>
        /// The prompt panel: a rounded indigo-to-near-black gradient with a faint white-lavender edge, holding the
        /// object name, the key row and the optional hint line. It sizes itself to its content.
        /// </summary>
        private void BuildPromptRoot()
        {
            promptRoot = InterfaceElements.Rect("Interaction prompt", transform, 0, 0, 400, 140);
            promptRoot.anchorMin = promptRoot.anchorMax = new Vector2(.5f, .5f);
            promptRoot.pivot = new Vector2(0, 1);
            promptRoot.SetAsFirstSibling();
            promptGroup = promptRoot.gameObject.AddComponent<CanvasGroup>();
            promptGroup.interactable = promptGroup.blocksRaycasts = false; promptGroup.alpha = 0;
            actionBacking = InterfaceElements.Panel("Interaction backing", promptRoot, 0, 0, 400, 140, Color.white);
            actionBacking.sprite = PromptSprite(); actionBacking.type = Image.Type.Sliced; actionBacking.raycastTarget = false;
            var stretch = actionBacking.rectTransform; stretch.anchorMin = Vector2.zero; stretch.anchorMax = Vector2.one; stretch.offsetMin = stretch.offsetMax = Vector2.zero;
            var edge = actionBacking.gameObject.AddComponent<FrameBorder>(); edge.effectColor = new Color(.93f, .89f, 1f, .26f); edge.effectDistance = new Vector2(1f, -1f);
            edge.useGraphicAlpha = false; // the edge keeps its strength when the elevator card's background is lighter (179)
            destinationWash = InterfaceElements.Panel("Destination wash", promptRoot, 0, 0, 400, 140, Color.clear);
            destinationWash.sprite = PromptMask(); destinationWash.type = Image.Type.Sliced; destinationWash.raycastTarget = false;
            var wash = destinationWash.rectTransform; wash.anchorMin = Vector2.zero; wash.anchorMax = Vector2.one; wash.offsetMin = wash.offsetMax = Vector2.zero;
            destinationWash.gameObject.SetActive(false);
            // the floor-state colour (grey / gold / violet) as a top-lit gradient in the prompt's own
            // panel language, never a flat fill.
            var washGradient = destinationWash.gameObject.AddComponent<VerticalGradient>();
            washGradient.Top = Color.white; washGradient.Bottom = new Color(.5f, .5f, .56f, .38f);
            destinationRoot = InterfaceElements.Rect("Destination card", promptRoot, 0, 0, DestinationCard.Width, 200);
            destinationRoot.anchorMin = destinationRoot.anchorMax = destinationRoot.pivot = new Vector2(0, 1);
            destinationRoot.gameObject.SetActive(false);
            destinationDivider = InterfaceElements.Panel("Destination action divider", promptRoot, 0, 0, DestinationCard.Width, 1, new Color(.93f, .89f, 1f, .16f));
            destinationDivider.raycastTarget = false;
            var dr = destinationDivider.rectTransform; dr.anchorMin = dr.anchorMax = dr.pivot = new Vector2(0, 1);
            destinationDivider.gameObject.SetActive(false);
            actionRow = primaryHint.transform.parent.GetComponent<RectTransform>();
            foreach (RectTransform part in new[] { titleText.rectTransform, promptText.rectTransform, actionRow })
            {
                part.SetParent(promptRoot, false);
                part.anchorMin = part.anchorMax = part.pivot = new Vector2(0, 1);
            }
            // Groups are positioned explicitly from their measured widths: a layout group squeezing a hold hint
            // let its "HOLD" tag spill over the neighbouring tutorial control.
            var layout = actionRow.GetComponent<HorizontalLayoutGroup>();
            if (layout != null) layout.enabled = false;
            foreach (var hint in new[] { primaryHint, secondaryHint })
            {
                var r = (RectTransform)hint.transform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            }
            titleText.fontSize = 26; titleText.fontStyle = FontStyles.Bold; titleText.alignment = TextAlignmentOptions.MidlineLeft;
            titleText.textWrappingMode = TextWrappingModes.NoWrap;
            promptText.fontSize = 22; promptText.alignment = TextAlignmentOptions.MidlineLeft; promptText.textWrappingMode = TextWrappingModes.NoWrap;
            promptRoot.gameObject.SetActive(false);
        }

        /// <summary>The prompt's rounded dark gradient, shared by the guided tutorial panel.</summary>
        public static Sprite PanelSprite => PromptSprite();

        /// <summary>White copy of the prompt's rounded shape, for tinted washes over it.</summary>
        private static Sprite PromptMask()
        {
            if (promptMask != null) return promptMask;
            const int w = 64, h = 96, r = 14;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float cx = Mathf.Clamp(x + .5f, r, w - r), cy = Mathf.Clamp(y + .5f, r, h - r);
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(cx, cy));
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(r - d + .5f)));
            }
            texture.Apply();
            promptMask = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(r + 2, r + 2, r + 2, r + 2));
            FrameBorder.RegisterCornerRadius(promptMask, r);
            return promptMask;
        }

        private static Sprite PromptSprite()
        {
            if (promptSprite != null) return promptSprite;
            const int w = 64, h = 96, r = 14;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            Color top = new Color(.17f, .13f, .34f, .9f), bottom = new Color(.03f, .02f, .07f, .93f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float cx = Mathf.Clamp(x + .5f, r, w - r), cy = Mathf.Clamp(y + .5f, r, h - r);
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(cx, cy));
                Color c = Color.Lerp(bottom, top, y / (h - 1f));
                c.a *= Mathf.Clamp01(r - d + .5f);
                texture.SetPixel(x, y, c);
            }
            texture.Apply();
            promptSprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(r + 2, r + 2, r + 2, r + 2));
            // its border ring follows this 14-unit corner exactly (not the shared 10-unit one).
            FrameBorder.RegisterCornerRadius(promptSprite, r);
            return promptSprite;
        }

        /// <summary>
        /// Anchors the prompt to an interactable (its visible renderers' projected bounds). Called by the interactor
        /// for the one targeted object; a new object starts a fresh placement.
        /// </summary>
        public void SetAnchor(Interactable target, Camera viewCamera)
        {
            if (target == anchorTarget && viewCamera == anchorCamera) return;
            // Targets in one anchor group (an elevator's destination buttons) share one placement beside the whole
            // group, so the card stays put while the aim moves between buttons and never covers the selected one.
            var group = target != null ? target.PromptAnchorGroup : null;
            bool sameGroup = group != null && ReferenceEquals(group, anchorGroup) && viewCamera == anchorCamera && placement != null;
            anchorTarget = target; anchorCamera = viewCamera; anchorGroup = group;
            if (sameGroup) return;
            anchorRenderers.Clear();
            if (target != null)
            {
                var roots = target.PromptAnchorParts;
                if (roots == null) roots = new Component[] { target };
                foreach (var root in roots)
                    if (root != null)
                        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                            if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer) anchorRenderers.Add(renderer);
            }
            placement = null; placed = false; misfitTime = 0;
        }

        /// <summary>
        /// Shows the destination card for <paramref name="floor"/> (0 hides it). Cheap to call every frame: the card
        /// is rebuilt only when the floor, the player's HP or what is known about the floor changes.
        /// </summary>
        public void ShowDestination(int floor)
        {
            var session = BeneathTheVeil.Environment.GameSession.Active;
            if (floor <= 0 || session == null)
            {
                if (destinationFloor != 0 && !pendingClear) HideDestination();
                return;
            }
            if (pendingClear) DoClear();
            int key = floor * 100000 + session.Vitality * 10 + (session.Knowledge.Visited.Contains(floor) ? 1 : 0) ^ (session.Knowledge.Facts.Count << 24);
            if (floor == destinationFloor && key == destinationKey) return;
            destinationFloor = floor; destinationKey = key;
            destinationHeight = DestinationCard.Build(destinationRoot, session, floor);
            destinationRoot.sizeDelta = new Vector2(DestinationCard.Width, destinationHeight);
            destinationRoot.gameObject.SetActive(true);
            // a slightly more transparent background (and floor-state wash) behind the elevator card; its
            // text, icons, dividers, HP bar and keycaps are separate graphics and stay fully opaque.
            var wash = DestinationCard.Wash(session, floor); wash.a *= DestinationBackingAlpha;
            destinationWash.color = wash;
            destinationWash.gameObject.SetActive(destinationWash.color.a > 0);
            actionBacking.color = new Color(1, 1, 1, DestinationBackingAlpha);
        }

        /// <summary>the elevator destination card's background opacity (other prompts stay at 1).</summary>
        public const float DestinationBackingAlpha = .8f;
        public Image PromptBacking => actionBacking;

        private void HideDestination()
        {
            destinationFloor = 0; destinationKey = -1;
            if (actionBacking != null) actionBacking.color = Color.white;
            if (destinationRoot != null) destinationRoot.gameObject.SetActive(false);
            if (destinationWash != null) destinationWash.gameObject.SetActive(false);
            if (destinationDivider != null) destinationDivider.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (promptRoot == null) return;
            bool content = shownPrimary.HasValue || shownSecondary.HasValue || destinationFloor != 0 || promptText.enabled && !string.IsNullOrEmpty(promptText.text);
            bool active = !IsReading && content;
            if (!active)
            {
                if (pendingClear) DoClear();
                promptRoot.gameObject.SetActive(false); promptAlpha = 0; placed = false;
                return;
            }
            promptRoot.gameObject.SetActive(true);
            Vector2 size = LayoutPrompt();
            Vector2 position = PlacePrompt(size);
            float dt = Time.unscaledDeltaTime;
            shownPosition = placed ? Vector2.Lerp(shownPosition, position, 1 - Mathf.Exp(-30f * dt)) : position;
            placed = true;
            promptRoot.anchoredPosition = new Vector2(Mathf.Round(shownPosition.x), Mathf.Round(shownPosition.y));
            promptAlpha = Mathf.MoveTowards(promptAlpha, pendingClear ? 0 : 1, dt / PromptFadeTime);
            promptGroup.alpha = promptAlpha;
            promptRoot.localScale = Vector3.one * Mathf.Lerp(.97f, 1f, Mathf.SmoothStep(0, 1, promptAlpha));
            if (pendingClear && promptAlpha <= 0f) { DoClear(); promptRoot.gameObject.SetActive(false); placed = false; }
        }

        /// <summary>
        /// Lays out the name, then one row: the secondary "[T] Tutorial" group on the left and the main action
        /// group ("HOLD [E] Open chest", plus any second action) on the right, separated by a divider. When the
        /// row is too wide it stacks with the main action first and the tutorial beneath it. Then the hint line.
        /// </summary>
        private Vector2 LayoutPrompt()
        {
            bool shortcut = tutorialShortcut != null && tutorialShortcut.gameObject.activeSelf;
            bool primary = primaryHint.gameObject.activeSelf, secondary = secondaryHint.gameObject.activeSelf;
            // Widths come from the text as it renders now (setup-time measurements could be near zero, which let
            // the HOLD action land on top of the tutorial label).
            if (primary) primaryHint.Remeasure();
            if (secondary) secondaryHint.Remeasure();
            if (shortcut) MeasureTutorialShortcut();
            float pw = primary ? primaryHint.PreferredWidth : 0, sw = secondary ? secondaryHint.PreferredWidth : 0;
            float hints = pw + sw + (primary && secondary ? ShortcutGap : 0);
            float tw = shortcut ? tutorialShortcut.sizeDelta.x : 0;
            bool both = shortcut && (primary || secondary);
            float full = tw + (both ? GroupGap : 0) + hints;
            bool stack = both && full > MaxRowWidth;
            stacked = stack;
            // Each hint gets exactly its measured width, so its HOLD tag, keycap and label never overlap a neighbour.
            PlaceHint(primaryHint, primary, 0, pw);
            PlaceHint(secondaryHint, secondary, pw + (primary ? ShortcutGap : 0), sw);
            float y = PadY, width = 0;
            bool card = destinationFloor != 0;
            float content = card ? Mathf.Max(DestinationCard.Width, stack ? Mathf.Max(hints, tw) : full) : 0;
            if (card)
            {
                destinationRoot.anchoredPosition = new Vector2(PadX + (content - DestinationCard.Width) / 2, -y);
                y += destinationHeight; width = content;
                bool row = full > 0;
                destinationDivider.gameObject.SetActive(row);
                if (row) { y += 10; destinationDivider.rectTransform.anchoredPosition = new Vector2(PadX, -y); destinationDivider.rectTransform.sizeDelta = new Vector2(content, 1); y += 6; }
                else y += 4;
            }
            if (titleText.enabled && !card)
            {
                float w = titleText.GetPreferredValues(titleText.text).x + 4;
                titleText.rectTransform.anchoredPosition = new Vector2(PadX, -y); titleText.rectTransform.sizeDelta = new Vector2(w, 36);
                y += 36 + 4; width = Mathf.Max(width, w);
            }
            if (tutorialDivider != null) tutorialDivider.gameObject.SetActive(both && !stack);
            if (stack)
            {
                actionRow.anchoredPosition = new Vector2(PadX, -y); actionRow.sizeDelta = new Vector2(hints, RowHeight);
                y += RowHeight; width = Mathf.Max(width, hints);
                tutorialShortcut.anchoredPosition = new Vector2(PadX, -y + 4);
                y += RowHeight - 8; width = Mathf.Max(width, tw);
            }
            else if (full > 0)
            {
                // On the destination card the action row ("HOLD [E] Travel") is centred under the card.
                float left = PadX + (card ? Mathf.Max(0, (content - full) / 2) : 0);
                if (shortcut) tutorialShortcut.anchoredPosition = new Vector2(left, -y);
                if (both && tutorialDivider != null) tutorialDivider.rectTransform.anchoredPosition = new Vector2(left + tw + GroupGap / 2 - .75f, -y - 14);
                actionRow.anchoredPosition = new Vector2(left + tw + (both ? GroupGap : 0), -y); actionRow.sizeDelta = new Vector2(hints, RowHeight);
                y += RowHeight; width = Mathf.Max(width, full);
            }
            if (promptText.enabled && !string.IsNullOrEmpty(promptText.text))
            {
                float w = promptText.GetPreferredValues(promptText.text).x + 4;
                promptText.rectTransform.anchoredPosition = new Vector2(PadX, -y - 2); promptText.rectTransform.sizeDelta = new Vector2(w, 32);
                y += 36; width = Mathf.Max(width, w);
            }
            var size = new Vector2(Mathf.Ceil(width + 2 * PadX), Mathf.Ceil(y + PadY));
            promptRoot.sizeDelta = size;
            return size;
        }

        /// <summary>
        /// Top-left corner (canvas units, centre origin) for the panel. Beside the object (the side with room),
        /// else above, else below, 16 units from its projected bounds; a placement is kept while it still fits and
        /// never changes during a hold. Without an object the prompt sits at the bottom centre.
        /// </summary>
        private Vector2 PlacePrompt(Vector2 size)
        {
            var canvasRect = (RectTransform)transform;
            Vector2 half = canvasRect.rect.size / 2;
            Rect screen = Rect.MinMaxRect(-half.x + ScreenMargin, -half.y + ScreenMargin, half.x - ScreenMargin, half.y - ScreenMargin);
            Vector2 bottom = new Vector2(-size.x / 2, -half.y + 64 + size.y);
            if (anchorTarget == null || anchorCamera == null || !ObjectRect(canvasRect, out Rect obj)) { placement = "screen"; return Clamp(bottom, size, screen); }

            Rect At(string side)
            {
                switch (side)
                {
                    case "right": return new Rect(obj.xMax + ObjectGap, obj.center.y - size.y / 2, size.x, size.y);
                    case "left": return new Rect(obj.xMin - ObjectGap - size.x, obj.center.y - size.y / 2, size.x, size.y);
                    case "above": return new Rect(obj.center.x - size.x / 2, obj.yMax + ObjectGap, size.x, size.y);
                    case "below": return new Rect(obj.center.x - size.x / 2, obj.yMin - ObjectGap - size.y, size.x, size.y);
                    default: return new Rect(-size.x / 2, -half.y + 150, size.x, size.y);
                }
            }
            bool Fits(string side)
            {
                Rect r = At(side);
                if (side == "right" || side == "left") r.y = Mathf.Clamp(r.y, screen.yMin, screen.yMax - r.height); // beside: may slide vertically
                else r.x = Mathf.Clamp(r.x, screen.xMin, screen.xMax - r.width);
                if (r.xMin < screen.xMin || r.xMax > screen.xMax || r.yMin < screen.yMin || r.yMax > screen.yMax) return false;
                if (r.Overlaps(new Rect(-30, -30, 60, 60))) return false; // crosshair
                foreach (Rect hud in ReservedHud(half)) if (r.Overlaps(hud)) return false;
                return true;
            }

            bool fits = placement != null && placement != "screen" && placement != "fallback" && Fits(placement);
            if (fits || holdingPrompt && placement != null) misfitTime = 0;
            else if (placement != null && placement != "screen" && (misfitTime += Time.unscaledDeltaTime) < .2f) { }
            else
            {
                float roomRight = screen.xMax - obj.xMax, roomLeft = obj.xMin - screen.xMin;
                string[] order = roomRight >= roomLeft ? new[] { "right", "left", "above", "below" } : new[] { "left", "right", "above", "below" };
                placement = "fallback";
                foreach (string side in order) if (Fits(side)) { placement = side; break; }
                misfitTime = 0;
            }
            Rect chosen = At(placement ?? "fallback");
            return Clamp(new Vector2(chosen.x, chosen.yMax), size, screen);
        }

        private static Vector2 Clamp(Vector2 topLeft, Vector2 size, Rect screen) =>
            new Vector2(Mathf.Clamp(topLeft.x, screen.xMin, Mathf.Max(screen.xMin, screen.xMax - size.x)),
                        Mathf.Clamp(topLeft.y, Mathf.Min(screen.yMax, screen.yMin + size.y), screen.yMax));

        /// <summary>The guided tutorial card while it is shown (centre origin), so prompts never cover it.</summary>
        public static Rect? GuideArea;
        /// <summary>The left HUD column (objectives and planned route; centre origin), kept clear of prompts.</summary>
        public static Rect? LeftHudArea;
        /// <summary>The Objectives panel in the upper-right corner (centre origin), kept clear of prompts.</summary>
        public static Rect? RightHudArea;

        /// <summary>HUD areas (1920×1080 design, centre origin) a prompt must not cover.</summary>
        private static IEnumerable<Rect> ReservedHud(Vector2 half)
        {
            if (GuideArea.HasValue) yield return GuideArea.Value;
            if (LeftHudArea.HasValue) yield return LeftHudArea.Value;
            yield return Rect.MinMaxRect(-922, 410, -518, 514);   // Vitality
            if (RightHudArea.HasValue) yield return RightHudArea.Value; // Objectives
            yield return Rect.MinMaxRect(-350, 456, 350, 520);    // Esc / T / L header
            yield return Rect.MinMaxRect(-920, -476, -800, -330); // Floor indicator
            yield return Rect.MinMaxRect(764, -476, 924, -330);   // Journal
        }

        /// <summary>The targeted object's visible bounds projected to the canvas (centre origin, y up).</summary>
        private bool ObjectRect(RectTransform canvasRect, out Rect rect)
        {
            rect = default;
            bool any = false; Bounds bounds = default;
            var point = anchorTarget != null ? anchorTarget.PromptAnchorBounds : null;
            if (point.HasValue) { bounds = point.Value; any = true; }
            else foreach (Renderer renderer in anchorRenderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (!any) { bounds = renderer.bounds; any = true; } else bounds.Encapsulate(renderer.bounds);
            }
            if (!any)
            {
                foreach (Collider collider in anchorTarget.GetComponentsInChildren<Collider>())
                {
                    if (!collider.enabled) continue;
                    if (!any) { bounds = collider.bounds; any = true; } else bounds.Encapsulate(collider.bounds);
                }
            }
            if (!any) return false;
            var canvas = GetComponent<Canvas>();
            float scale = canvas != null ? canvas.scaleFactor : 1f;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            int visible = 0;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = anchorCamera.WorldToScreenPoint(corner);
                if (p.z <= .05f) continue;
                visible++;
                Vector2 local = ((Vector2)p - new Vector2(Screen.width, Screen.height) / 2) / scale;
                min = Vector2.Min(min, local); max = Vector2.Max(max, local);
            }
            if (visible == 0) return false;
            Vector2 half = canvasRect.rect.size / 2;
            min = Vector2.Max(min, -half); max = Vector2.Min(max, half);
            rect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        private TMP_Text tutorialLabel;
        private const float TutorialCap = 36;

        /// <summary>Sizes the tutorial group to its keycap plus the label's rendered width.</summary>
        private void MeasureTutorialShortcut()
        {
            if (tutorialLabel == null) return;
            float labelWidth = Mathf.Ceil(tutorialLabel.GetPreferredValues(tutorialLabel.text).x) + 2;
            tutorialLabel.rectTransform.sizeDelta = new Vector2(labelWidth, RowHeight);
            tutorialShortcut.sizeDelta = new Vector2(TutorialCap + 12 + labelWidth, RowHeight);
        }

        /// <summary>Gives a hint its exact measured width at a position within the action group.</summary>
        private void PlaceHint(KeyHintView hint, bool visible, float x, float width)
        {
            if (!visible) return;
            var rect = (RectTransform)hint.transform;
            var size = new Vector2(Mathf.Ceil(width), RowHeight);
            if (rect.sizeDelta != size) { rect.sizeDelta = size; LayoutRebuilder.ForceRebuildLayoutImmediate(rect); }
            rect.anchoredPosition = new Vector2(x, 0);
        }

        /// <summary>
        /// The secondary "[T] Tutorial" group: a slightly smaller, dimmer keycap and label, vertically centred in
        /// the row. A separate divider sits centred in the gap between it and the main action.
        /// </summary>
        private void BuildTutorialShortcut(RectTransform parent)
        {
            const float height = RowHeight, cap = 36;
            tutorialShortcut = InterfaceElements.Rect("Tutorial shortcut", parent, 0, 0, 200, height);
            tutorialShortcut.anchorMin = tutorialShortcut.anchorMax = tutorialShortcut.pivot = new Vector2(0, 1);
            var key = InterfaceElements.FramedPanel("Tutorial keycap", tutorialShortcut, 0, (height - cap) / 2, cap, cap, InterfaceElements.Surface);
            key.raycastTarget = false;
            KeyPressFeedback.Bind(key, "T");
            var frame = key.GetComponent<FrameBorder>();
            if (frame != null) { frame.effectColor = new Color(InterfaceElements.Accent.r, InterfaceElements.Accent.g, InterfaceElements.Accent.b, .7f); frame.effectDistance = new Vector2(1.25f, -1.25f); }
            var keyText = InterfaceElements.Text("Key", key.transform, "T", 0, 0, cap, cap, 19, false, TextAlignmentOptions.Center);
            keyText.fontStyle = FontStyles.Bold; keyText.color = InterfaceElements.Secondary;
            var label = InterfaceElements.Text("Tutorial label", tutorialShortcut, "Tutorial", cap + 12, 0, 160, height, 22, false);
            tutorialLabel = label;
            InterfaceElements.Subtitle(label); label.color = InterfaceElements.Secondary;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            float labelWidth = label.GetPreferredValues("Tutorial").x + 2;
            label.rectTransform.sizeDelta = new Vector2(labelWidth, height);
            tutorialShortcut.sizeDelta = new Vector2(cap + 12 + labelWidth, height);
            tutorialDivider = InterfaceElements.Panel("Tutorial divider", parent, 0, 0, 1.5f, height - 28, new Color(InterfaceElements.Border.r, InterfaceElements.Border.g, InterfaceElements.Border.b, .55f));
            tutorialDivider.raycastTarget = false;
            var d = tutorialDivider.rectTransform; d.anchorMin = d.anchorMax = d.pivot = new Vector2(0, 1);
            tutorialDivider.gameObject.SetActive(false);
            tutorialShortcut.gameObject.SetActive(false);
        }

        /// <summary>Shows or hides the contextual "[T] Tutorial" lead-in for the targeted object.</summary>
        public void ShowTutorialShortcut(bool visible)
        {
            if (visible && pendingClear) return; // a fading prompt keeps its look
            if (tutorialShortcut != null && tutorialShortcut.gameObject.activeSelf != visible) tutorialShortcut.gameObject.SetActive(visible);
        }

        public bool TutorialShortcutVisible => !pendingClear && tutorialShortcut != null && tutorialShortcut.gameObject.activeSelf;

        /// <summary>Shows a free hint line (does not change the key hints).</summary>
        public void ShowPrompt(string text)
        {
            if (pendingClear && !string.IsNullOrEmpty(text)) DoClear();
            promptText.text = text;
            promptText.enabled = !string.IsNullOrEmpty(text);
        }

        /// <summary>Shows an object name and up to two actions. Cheap to call every frame (unchanged = no work).</summary>
        public void ShowActions(string title, ActionHint? primary, ActionHint? secondary)
        {
            if (pendingClear) DoClear();
            if (title == shownTitle && Nullable.Equals(primary, shownPrimary) && Nullable.Equals(secondary, shownSecondary))
            {
                return;
            }

            shownTitle = title;
            shownPrimary = primary;
            shownSecondary = secondary;
            titleText.text = title ?? string.Empty;
            titleText.enabled = !string.IsNullOrEmpty(title);
            ShowHint(primaryHint, primary);
            ShowHint(secondaryHint, secondary);
        }

        /// <summary>Fills the ring of one hint (0 = primary, 1 = secondary); a negative slot empties both.</summary>
        public void SetHoldProgress(int slot, float progress)
        {
            holdingPrompt = slot >= 0 && progress > 0f;
            primaryHint.SetProgress(slot == 0 ? progress : 0f);
            secondaryHint.SetProgress(slot == 1 ? progress : 0f);
        }

        /// <summary>Hides the hint line, the object name and the key hints (fading out a visible prompt first).</summary>
        public void ClearPrompt()
        {
            if (promptRoot != null && promptRoot.gameObject.activeSelf && promptAlpha > .01f && !pendingClear && !IsReading) { pendingClear = true; holdingPrompt = false; return; }
            DoClear();
        }

        private void DoClear()
        {
            pendingClear = false; holdingPrompt = false;
            anchorTarget = null; anchorCamera = null; anchorGroup = null; anchorRenderers.Clear(); placement = null;
            HideDestination();
            promptText.enabled = false;
            shownTitle = null;
            shownPrimary = shownSecondary = null;
            titleText.enabled = false;
            primaryHint.Hide();
            secondaryHint.Hide();
            ShowTutorialShortcut(false);
        }

        private static void ShowHint(KeyHintView view, ActionHint? hint)
        {
            if (hint.HasValue) view.Show(hint.Value);
            else view.Hide();
        }

        /// <summary>Large label naming the currently targeted floor; null hides it.</summary>
        public void SetTargetLabel(string text)
        {
            targetLabelText.enabled = !string.IsNullOrEmpty(text);
            targetLabelText.text = text ?? string.Empty;
            if (targetLabelBacking == null) return;
            targetLabelBacking.enabled = targetLabelText.enabled;
            if (!targetLabelText.enabled) return;
            var size = targetLabelText.GetPreferredValues(targetLabelText.text);
            var lt = targetLabelText.rectTransform;
            Vector2 centre = lt.anchoredPosition + new Vector2((.5f - lt.pivot.x) * lt.rect.width, (.5f - lt.pivot.y) * lt.rect.height);
            targetLabelBacking.rectTransform.anchoredPosition = centre;
            targetLabelBacking.rectTransform.sizeDelta = new Vector2(Mathf.Ceil(size.x) + 2 * PadX, Mathf.Ceil(size.y) + 2 * PadY);
        }

        private Image targetLabelBacking;
        public RectTransform TargetLabelBackingRect => targetLabelBacking != null ? targetLabelBacking.rectTransform : null;

        /// <summary>Brief non-blocking message, e.g. "Wisdom acquired · Floor 07".</summary>
        public void ShowToast(string message, float seconds = 3f)
        {
            if (BeneathTheVeil.Environment.GameSession.Active != null)
            {
                BeneathTheVeil.Environment.GameSession.Active.Notify(message);
                return;
            }
            if (toastRoutine != null)
            {
                StopCoroutine(toastRoutine);
            }

            toastRoutine = StartCoroutine(ToastRoutine(message, seconds));
        }

        public void ShowReading(string title, string body)
        {
            readingFloor=0;readingOpen=true;ReadableSince=Time.time+ReadingFadeIn;
            readingTitle.text = title;
            readingBody.text = body;
            readingBody.gameObject.SetActive(true);
            BeginReadingFade();
            ClearPrompt();
        }

        public void ShowInscription(int floor)
        {
            readingFloor=floor;readingOpen=true;ReadableSince=Time.time+ReadingFadeIn;
            RefreshInscription();BeginReadingFade();ClearPrompt();SetTargetLabel(null);
        }

        public void RefreshInscription()
        {
            var game=GameSession.Active;
            if(!readingOpen || readingFloor==0 || game==null || !game.Knowledge.Inscriptions.TryGetValue(readingFloor,out var claims)) return;
            readingTitle.text="Inscription";
            readingBody.gameObject.SetActive(false);
            if(statementRows!=null) {statementRows.gameObject.SetActive(false);Destroy(statementRows.gameObject);}
            statementRows=InterfaceElements.Rect("Revealed statements",readingPanel.transform,0,0,1000,510);
            InterfaceElements.Text("Inscription source",statementRows,$"Floor {readingFloor:00}",94,78,500,30,26).color=InterfaceElements.Secondary;
            var identity=game.Knowledge.Identity(readingFloor);
            string identityName=identity==BeneathTheVeil.Data.KnowledgeState.ConfirmedLight?"Light":identity==BeneathTheVeil.Data.KnowledgeState.ConfirmedNight?"Night":"Unknown";
            if(identityName=="Unknown") InterfaceElements.Text("Unknown identity",statementRows,"?",728,35,34,48,36,true,TextAlignmentOptions.Center);
            else InterfaceElements.Icon(statementRows,identityName=="Light"?"sun":"moon",728,42,34,identityName=="Light"?InterfaceElements.Gold:InterfaceElements.Night);
            InterfaceElements.Text("Established identity",statementRows,identityName,778,32,186,54,29,true).color=identityName=="Light"?InterfaceElements.Gold:identityName=="Night"?InterfaceElements.Night:InterfaceElements.Secondary;
            for(int i=0;i<claims.Length;i++)
            {
                float y=142+i*120;
                var row=InterfaceElements.FramedPanel("Inscription row "+i,statementRows,32,y,936,106,InterfaceElements.Selected,false);
                bool? truth=game.Knowledge.Verification(claims[i]);
                TMP_Text text;
                if(truth==false)
                {
                    // Contradicted: false badge → subordinate statement icon → text.
                    InterfaceElements.FalseRowStyle(row);
                    InterfaceElements.FalseBadge(row.transform,18,30,46);
                    var faded=InterfaceElements.Secondary;faded.a=.62f;
                    InterfaceElements.Icon(row.transform,InterfaceElements.CategoryIcon(claims[i].Category),80,38,30,faded);
                    text=InterfaceElements.Text("Statement "+i,row.transform,InterfaceElements.Quote(claims[i].text),128,9,780,88,31,false,TextAlignmentOptions.MidlineLeft);
                }
                else
                {
                    InterfaceElements.Icon(row.transform,InterfaceElements.CategoryIcon(claims[i].Category),20,35,36,InterfaceElements.Secondary);
                    InterfaceElements.VerificationIcon(row.transform,truth,868,33,40);
                    text=InterfaceElements.Text("Statement "+i,row.transform,InterfaceElements.Quote(claims[i].text),80,9,758,88,31,false,TextAlignmentOptions.MidlineLeft);
                }
                text.lineSpacing=5;
            }
            InterfaceElements.Icon(statementRows,"book",340,388,26,InterfaceElements.TextColor);
            InterfaceElements.Text("Recorded in journal",statementRows,"Recorded in journal",380,380,360,42,24).color=InterfaceElements.Secondary;
        }

        private void BeginReadingFade()
        {
            if(readingFade!=null) StopCoroutine(readingFade);
            readingPanel.alpha=0;
            readingFade=StartCoroutine(RevealReading());
        }

        private IEnumerator RevealReading()
        {
            for(float t=0;t<ReadingFadeIn;t+=Time.unscaledDeltaTime)
            {readingPanel.alpha=Mathf.SmoothStep(0,1,t/ReadingFadeIn);yield return null;}
            readingPanel.alpha=1;readingFade=null;
        }

        public void HideReading()
        {
            if(readingFade!=null) StopCoroutine(readingFade);
            readingFade=null;readingOpen=false;readingFloor=0;
            if(isActiveAndEnabled && readingPanel.alpha>0) readingFade=StartCoroutine(DismissReading());
            else readingPanel.alpha=0;
        }

        private IEnumerator DismissReading()
        {
            float start=readingPanel.alpha;
            for(float t=0;t<.2f;t+=Time.unscaledDeltaTime)
            {readingPanel.alpha=Mathf.Lerp(start,0,Mathf.SmoothStep(0,1,t/.2f));yield return null;}
            readingPanel.alpha=0;readingFade=null;
        }

        private IEnumerator ToastRoutine(string message, float seconds)
        {
            toastText.text = message;
            yield return Fade(toastGroup, 1f);
            yield return new WaitForSeconds(seconds);
            yield return Fade(toastGroup, 0f);
            toastRoutine = null;
        }

        private IEnumerator Fade(CanvasGroup group, float target)
        {
            float start = group.alpha;
            for (float t = 0f; t < toastFadeTime; t += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Lerp(start, target, t / toastFadeTime);
                yield return null;
            }

            group.alpha = target;
        }
    }
}
