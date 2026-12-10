using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>One modal input owner and four journal views over the same earned-knowledge database.</summary>
    [DefaultExecutionOrder(-50)]
    public partial class GameInterface : MonoBehaviour
    {
        [SerializeField] private TMP_FontAsset titleFont;
        [SerializeField] private TMP_FontAsset bodyFont;
        [SerializeField] private TMP_FontAsset narrativeFont, narrativeItalicFont;
        /// <summary>Cinzel Black (weight 900) for the two display titles only.</summary>
        [SerializeField] private TMP_FontAsset displayTitleFont;
        private static Material displayTitleMaterial;
        public bool HasDisplayTitleFont => displayTitleFont != null;
        /// <summary>#10091F at 85%: the main menu title's soft drop shadow.</summary>
        public static readonly Color MenuTitleShadow = new Color32(0x10, 0x09, 0x1F, 217);

        /// <summary>Sets a display title in the genuinely heavy serif (no artificial dilation); false when it is missing.</summary>
        private bool UseDisplayTitleFont(TMP_Text title)
        {
            if (displayTitleFont == null) return false;
            title.font = displayTitleFont;
            if (displayTitleMaterial == null || displayTitleMaterial.mainTexture != displayTitleFont.atlasTexture)
            {
                displayTitleMaterial = new Material(displayTitleFont.material) { name = "Overlay Cinzel Black" };
                var shader = Shader.Find("TextMeshPro/Mobile/Distance Field"); if (shader != null) displayTitleMaterial.shader = shader;
                displayTitleMaterial.SetFloat("_FaceDilate", 0);
            }
            title.fontSharedMaterial = displayTitleMaterial;
            return true;
        }
        private GameSession session;
        private GameSettings settings;
        private RectTransform design, hud, overlay, notifications;
        private TextMeshProUGUI hp, floorNumber, progress, travel;
        private Image healthFill;
        private TextMeshProUGUI vitalityDelta, lowVitality;
        private float shownVitality, targetVitality, vitalityStart, vitalityElapsed, vitalityDuration = .5f, deltaRemaining;
        private bool vitalityInitialized, travelDrainHeld, travelCountdown;
        private RectTransform vitalityHud;
        private Canvas vitalityCanvas;
        private readonly List<Image> sanctuaryGems = new List<Image>();
        private readonly List<RectTransform> lifeHeartSlots = new List<RectTransform>();
        private string screen = "";
        private string settingsReturn = "main";
        private int journalTab, highlightedFloor, modalFrame;
        private ScrollRect journalScroll;
        private Coroutine journalNavigation;
        private Outline selectedEntryOutline;
        private readonly HashSet<string> taught = new HashSet<string>();
        private readonly List<string> tutorialHistory = new List<string>();
        private readonly Dictionary<int,int> recentIncoming = new Dictionary<int,int>();
        public void RecordArrival(int from, int to) {recentIncoming[to]=from;routePlan.Arrive(from,to);RefreshRouteOverlay();}
        public IReadOnlyList<string> EncounteredTutorials => tutorialHistory.AsReadOnly();
        private const float FloorCardPitch = 252;
        private static readonly Color DormantSanctuary = new Color32(78, 68, 132, 255);
        private bool endingReached;
        private Action confirmAction, cancelAction;
        private readonly Queue<Notice> notices = new Queue<Notice>();
        private Notice activeNotice;
        private CanvasGroup noticeGroup;
        private float noticeTime;
        private int openingIndex, openingSeen;
        private bool openingTransition, openingRevisit, enterLatched, openingHolding;
        private float openingReadyTime, openingShownAt, openingHold;
        private Image openingKeyFill;
        private CanvasGroup openingContinueGroup;
        private PointerHold openingPointer;
        /// <summary>Upper limit of the reading time before a newly seen page accepts Next (tests may shorten it).</summary>
        public static float OpeningReadingDelay = ReadingTimeMax;
        public const float ReadingTimeMin = .6f, ReadingTimeMax = 3.5f, ReadingCharsPerSecond = 45f;

        /// <summary>
        /// Minimum viewing time for a page, proportional to its visible text: a short line needs well under two
        /// seconds, a long passage at most <see cref="ReadingTimeMax"/>. Counted from the moment the page appears,
        /// so time spent watching it fade or type in already counts. Rich-text tags are ignored.
        /// </summary>
        public static float ReadingTime(string text, float cap = ReadingTimeMax)
        {
            string plain = System.Text.RegularExpressions.Regex.Replace(text ?? "", "<[^>]+>", "").Trim();
            return Mathf.Min(cap, Mathf.Clamp(.2f + plain.Length / ReadingCharsPerSecond, ReadingTimeMin, ReadingTimeMax));
        }

        /// <summary>The reading time of an opening page (for tests and the footer fill).</summary>
        /// <summary>A page's full unhurried reveal: every fade and pause, then time to read the last statement.</summary>
        public static float OpeningReadingTime(int page)
        {
            var lines = OpeningLines(page);
            float t = OpeningLineStart;
            for (int i = 0; i < lines.Length; i++) t += OpeningLineFade + OpeningLinePause(lines[i]);
            return t;
        }
        /// <summary>The first statement begins once the page itself has started to fade in.</summary>
        private const float OpeningLineStart = .25f;
        private TMP_Text[] openingLines;
        private bool openingRevealing;
        private Coroutine openingReveal;
        private bool openingPointerLatched;
        /// <summary>Statements on the current page still to appear.</summary>
        public bool OpeningRevealing => openingRevealing;
        /// <summary>Checks: each statement's current opacity.</summary>
        public float[] OpeningLineAlphas => openingLines == null ? new float[0] : System.Array.ConvertAll(openingLines, l => l != null ? l.alpha : 0f);
        public const float OpeningHoldDuration = .5f; // a brief, deliberate confirmation (item 45)
        public int OpeningPageIndex => openingIndex;
        public bool OpeningReady => !openingTransition && !openingRevealing && Time.unscaledTime >= openingReadyTime;
        public float OpeningHoldProgress => openingHold;
        private CanvasGroup openingGroup;
        public bool IsModal => screen != "";
        public string CurrentScreen => screen;
        public static bool StartAfterReload;
        private struct Notice { public string title, body, kind; }

        /// <summary>
        /// the opening narrative, one statement per line. Each line fades in whole, in turn, and stays;
        /// the last page is the voice's words (italic, in quotation marks, between the decorative rules).
        /// </summary>
        private static readonly string[][] Opening =
        {
            new[] { "You awaken...", "In an unfamiliar place.", "How did you get here?", "Why can't you remember?" },
            new[] { "Then, a voice...", "Breaks the silence." },
            new[] { "\u201CIn the tower's deepest depths,", "the way beyond the veil shall reveal itself.\u201D" }
        };
        public static int OpeningPageCount => Opening.Length;
        public static string[] OpeningLines(int page) => Opening[Mathf.Clamp(page, 0, Opening.Length - 1)];
        /// <summary>Opening narration timing (base fade .7 s and pauses scaled by 1/1.7).</summary>
        public const float OpeningSpeedUp = 1.7f;
        /// <summary>Each statement's fade-in (still a smooth fade: about 0.41 s).</summary>
        public const float OpeningLineFade = .7f / OpeningSpeedUp;
        /// <summary>Pacing relative to the full reading delay (tests shorten it).</summary>
        private static float OpeningPace => Mathf.Clamp01(OpeningReadingDelay / ReadingTimeMax);
        /// <summary>
        /// The pause after a statement before the next one begins: long enough to read it, a little longer when it
        /// trails off ("...") or asks a question, so those land before the story moves on.
        /// </summary>
        public static float OpeningLinePause(string line)
        {
            float pause = .45f + .028f * line.Length;
            if (line.EndsWith("...") || line.EndsWith("\u2026")) pause += .55f;
            else if (line.EndsWith("?")) pause += .25f;
            // proportionally shorter, but never below a length-based reading floor, so longer
            // statements keep enough time to be read before the next begins.
            pause = Mathf.Max(Mathf.Clamp(pause, .7f, 1.9f) / OpeningSpeedUp, .2f + .022f * line.Length);
            return pause * OpeningPace;
        }

        public void Initialize(GameSession game)
        {
            session = game;
            Application.wantsToQuit -= WantsToQuit;
            Application.wantsToQuit += WantsToQuit;
            BodyFont = bodyFont;
            TitleFont = titleFont;
            NarrativeFont = narrativeFont; NarrativeItalicFont = narrativeItalicFont;
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("UI EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
            }
            design = Rect("Interface", transform, 0, 0, 1920, 1080);
            design.anchorMin = design.anchorMax = design.pivot = new Vector2(0.5f, 0.5f);
            design.anchoredPosition = Vector2.zero;
            hud = Rect("Vitality and progress HUD", design, 0, 0, 1920, 1080);
            overlay = Rect("Active screen", design, 0, 0, 1920, 1080);
            notifications = Rect("Notifications", design, 0, 0, 1920, 1080);
            BuildHud();
            var feedback = GetComponent<VitalityFeedback>();
            if (feedback == null) feedback = gameObject.AddComponent<VitalityFeedback>();
            feedback.Initialize(session,this);
            settings = gameObject.AddComponent<GameSettings>();
            settings.Initialize(session.Player.Controller);
            session.Changed += RefreshHud;
            RefreshHud();
        }

        private void BuildHud()
        {
            Color hudSurface = Surface;
            // The Vitality block has its own nested canvas so elevator travel can lift it above the black transition.
            vitalityHud = Rect("Vitality HUD", hud, 0, 0, 1920, 1080);
            vitalityCanvas = vitalityHud.gameObject.AddComponent<Canvas>();
            FramedPanel("Vitality backing", vitalityHud, 38, HudTopMargin, 402, 94, hudSurface).raycastTarget = false;
            const float hpTitleX = 98f, hpTitleWidth = 60f, hpValueX = 278f, lifeHeartSize = 30f;
            const float hpTextY = 42f, hpTextHeight = 40f;
            float lifeHeartGap = (hpValueX - hpTitleX - hpTitleWidth - GameSession.MaximumLives * lifeHeartSize) /
                (GameSession.MaximumLives + 1);
            float lifeHeartY = hpTextY + (hpTextHeight - lifeHeartSize) / 2f;
            Icon(vitalityHud, "heart", 56, lifeHeartY, lifeHeartSize, new Color(1f, 0.72f, 0.9f));
            Text("Vitality title", vitalityHud, "HP", hpTitleX, hpTextY, hpTitleWidth, hpTextHeight, 24, true).color=Secondary;
            for (int i = 0; i < GameSession.MaximumLives; i++)
            {
                float x = hpTitleX + hpTitleWidth + lifeHeartGap * (i + 1) + lifeHeartSize * i;
                var slot = Rect($"Life heart {i + 1}", vitalityHud, x, lifeHeartY, lifeHeartSize, lifeHeartSize);
                Icon(slot, "heartFilled", 0, 0, lifeHeartSize, InterfaceElements.Vitality);
                Icon(slot, "heart", 0, 0, lifeHeartSize, InterfaceElements.Vitality);
                lifeHeartSlots.Add(slot);
            }
            hp = Text("Vitality amount", vitalityHud, "100 / 100", hpValueX, hpTextY, 138, hpTextHeight, 26, false, TextAlignmentOptions.MidlineRight);
            hp.fontStyle=FontStyles.Bold;
            var track=Panel("Vitality track", vitalityHud, 60, 94, 356, 13, new Color32(52, 40, 96, 255));track.raycastTarget = false;RoundedSurface(track);
            healthFill = Panel("Vitality fill", vitalityHud, 60, 94, 356, 13, InterfaceElements.Vitality);
            healthFill.raycastTarget = false;RoundedSurface(healthFill);
            vitalityDelta = Text("Vitality change", vitalityHud, "", 60, 130, 390, 36, 24, true);Subtitle(vitalityDelta);
            lowVitality = Text("Travel unavailable warning", vitalityHud, LowHpWarning(session.HasCheckpoint, session.RemainingLives), 50, 176, 510, 76, 23);
            Subtitle(lowVitality);lowVitality.color=new Color(1f,.8f,.86f);
            lowVitality.gameObject.SetActive(false);
            // the Objectives panel (left side) replaces the top-right sanctuary tracker; it owns the
            // sanctuary diamonds and the restored count.
            BuildObjectivesHud();
            // Lower corners: each widget is built at its reference layout inside a full-HUD group that is
            // scaled about the widget's outer bottom corner (floor disc / journal button), then placed with the same
            // side and bottom padding on both sides. Everything inside (labels, keycap, glow, rays, badges, rings) scales with it.
            var floorHud = CornerGroup("Floor HUD", new Vector2(51, 1012), new Vector2(CornerSidePad, 1080 - CornerBottomPad));
            Subtitle(Text("Floor label", floorHud, "FLOOR", 44, 874, 110, 38, 21, true, TextAlignmentOptions.Center));
            var disc = Panel("Floor circle", floorHud, 51, 918, 94, 94, Surface);
            disc.sprite = Circle;
            var border = disc.gameObject.AddComponent<FrameBorder>(); border.effectColor = Accent; border.effectDistance = new Vector2(2, -2);
            floorNumber = Text("Current floor", disc.transform, "01", 0, 0, 94, 94, 43, true, TextAlignmentOptions.Center);
            BuildFloorIdentityBadges(disc, border);
            var journalHud = CornerGroup("Journal HUD", new Vector2(1870, 1012), new Vector2(1920 - CornerSidePad, 1080 - CornerBottomPad));
            // keycap and label are one group (the header shortcuts' small gap), centred over the circle.
            var journalLabel=Text("Journal label", journalHud, "JOURNAL", 0, 874, 124, 38, 21, true, TextAlignmentOptions.MidlineLeft);
            Subtitle(journalLabel);
            float journalLabelW=Mathf.Ceil(journalLabel.GetPreferredValues("JOURNAL").x)+2, journalGroupW=28+12+journalLabelW;
            float journalGroupX=1823-journalGroupW/2;
            journalLabel.rectTransform.anchoredPosition=new Vector2(journalGroupX+28+12,-874);
            journalLabel.rectTransform.sizeDelta=new Vector2(journalLabelW,38);
            var journalKey=FramedPanel("Journal key outline",journalHud,journalGroupX,878,28,28,Ink);
            journalKey.raycastTarget=false;
            var keyBorder=journalKey.GetComponent<Outline>();
            keyBorder.effectColor=Border; keyBorder.effectDistance=new Vector2(1,-1);
            Text("Journal shortcut",journalKey.transform,"J",0,0,28,28,20,false,TextAlignmentOptions.Center);
            var journal = Button("Open journal", journalHud, "", 1776, 918, 94, 94, () => { if (screen == "" && !session.Travelling && GuideAllowsMenu('J')) ResumeJournal(); }, true);
            BuildDiscoveryHud(journal.GetComponent<RectTransform>());
            Icon(journal.transform, "book", 25, 25, 44, Heading);
            // Top-centre Tutorial Log shortcut balances Vitality (left) and Sanctuaries (right),
            // leaving the bottom corners to Floor and Journal and the bottom centre to prompts.
            // Esc — Pause sits immediately left of it; the two share keycap styling and are centred as a group.
            var pauseShortcut=HudShortcut("Pause shortcut","Esc","PAUSE",()=>{if(screen=="" && !session.Travelling && !session.Cinematic) Pause();});
            var tutorialLog=HudShortcut("Tutorial log shortcut","T","TUTORIALS",()=>{if(screen=="" && !session.Travelling) TutorialLog();});
            tutorialLogShortcut=tutorialLog;
            // Action Log [G] sits immediately right of the Tutorial Log without an icon;
            // the labels are TUTORIALS / ACTIONS.
            var actionLogButton=HudShortcut("Action log shortcut","G","ACTIONS",()=>{if(screen=="" && !session.Travelling) ActionLogScreen();});
            // [R] ROUTE PLAN toggles the Route Tracker exactly like the R key.
            var routeShortcut=HudShortcut("Route plan shortcut","R","ROUTE PLAN",()=>{if(screen=="" && !session.Travelling && GuideAllowsMenu('R')){routePlan.Visible=!routePlan.Visible;RefreshRouteOverlay();Teach("planner");}});
            // one centred header on the HP panel's top margin. Every button hugs its content (no
            // stretching); the four are spaced by equal gaps and the group is centred. The measured span is TopRow,
            // which the tutorial panel and notifications share.
            const float shortcutGap=ShortcutGap;
            var shortcuts=new[]{pauseShortcut,tutorialLog,actionLogButton,routeShortcut};
            float natural=0;foreach(var s in shortcuts) natural+=s.sizeDelta.x;
            float sx=960-(natural+(shortcuts.Length-1)*shortcutGap)/2;
            foreach(var s in shortcuts)
            {
                s.anchoredPosition=new Vector2(sx,-HudTopMargin);
                sx+=s.sizeDelta.x+shortcutGap;
            }
            topHeaderRect=new UnityEngine.Rect(pauseShortcut.anchoredPosition.x,HudTopMargin,sx-shortcutGap-pauseShortcut.anchoredPosition.x,48);
            travel = Text("Travel indicator", hud, "", 700, 170, 520, 140, 46, true, TextAlignmentOptions.Center);Subtitle(travel);
            routeOverlay=Rect("Planned route overlay",hud,0,0,1920,1080);
        }

        private void RefreshHud()
        {
            if (session == null || hp == null) return;
            if(routePlan.Floors.Count==0) routePlan.Clear(session.CurrentFloor);
            routePlan.CheckPosition(session.CurrentFloor);RefreshRouteOverlay();
            if (!travelCountdown) hp.text = $"{session.Vitality} / {session.Rules.maximumVitality}";
            if (!vitalityInitialized) { shownVitality = vitalityStart = targetVitality = session.Vitality; vitalityElapsed=vitalityDuration; vitalityInitialized = true; }
            if (targetVitality != session.Vitality) { vitalityStart=shownVitality; targetVitality=session.Vitality; vitalityElapsed=0; vitalityDuration=.5f; }
            healthFill.rectTransform.sizeDelta = new Vector2(356f * shownVitality / session.Rules.maximumVitality, 13);
            healthFill.color = session.Vitality <= session.Rules.travelCost ? new Color(1, 0.38f, 0.5f) : InterfaceElements.Vitality;
            lowVitality.gameObject.SetActive(session.Vitality <= session.Rules.travelCost);
            if (lowVitality.gameObject.activeSelf) lowVitality.text = LowHpWarning(session.HasCheckpoint, session.RemainingLives);
            for (int i = 0; i < lifeHeartSlots.Count; i++)
            {
                Transform slot = lifeHeartSlots[i];
                slot.Find("heartFilled icon").gameObject.SetActive(i < session.RemainingLives);
                slot.Find("heart icon").gameObject.SetActive(true);
            }
            floorNumber.text = session.CurrentFloor.ToString("00");
            if (identityRevealFloor != session.CurrentFloor) StyleFloorDisc(session.Knowledge.Identity(session.CurrentFloor), 1f);
            progress.text = $"{session.RestoredCount} / 6";
            for (int i = 0; i < sanctuaryGems.Count; i++)
            {
                bool restored = session.Tower.Floors.Any(f => f.Sanctuary != null && f.Gemstone.DisplayName == KnowledgeDatabase.GemNames[i] && f.Sanctuary.IsRestored);
                sanctuaryGems[i].color = restored ? Gold : DormantSanctuary;
            }
        }

        private void Update()
        {
            if (session == null) return;
            UpdateVitalityAnimation();
            bool titleVisible=atMenuView || startingNew || screen=="starting" || screen=="opening";
            if(menuBackdrop!=null)menuBackdrop.gameObject.SetActive(titleVisible);
            SetTitleSceneVisible(titleVisible);
            UpdateNotices();
            UpdateGuide();
            UpdateDiscoveries();
            UpdateActionLog();
            UpdateObjectives();
            UpdateCutsceneSkip();
            Keyboard keyboard = Keyboard.current;
            if(journalNavigation!=null && Mouse.current!=null &&
                (Mouse.current.scroll.ReadValue().sqrMagnitude>0 || Mouse.current.leftButton.wasPressedThisFrame))
                InterruptJournalNavigation();
            if (keyboard == null || session.Cinematic || session.Recovering || titleModalClosing || Time.frameCount <= modalFrame) return;
            // AnyKeyControl does not implement per-frame press tracking in Input System 1.18.
            if(screen=="ending") {HandleRevelationInput(keyboard);return;}
            if (screen == "opening") { HandleOpeningInput(keyboard); return; }
            bool editingNote=EventSystem.current?.currentSelectedGameObject?.GetComponent<TMP_InputField>()?.isFocused ?? false;
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (session.Player.PromptUI.IsReading) session.Player.PromptUI.HideReading();
                else if (screen == "") Pause();
                else if (screen == "journal") { if (plannerFullscreen) SetPlannerFullscreen(false); else if (!GuideLocksJournal) Close(); }
                else if (screen == "pause" || screen == "tutorialLog" || screen == "actionLog") Close();
                else if (screen == "confirm") cancelAction?.Invoke();
                else if (screen == "settings" || screen == "help") ReturnTo(settingsReturn);
                else if (screen == "detail" || screen == "evidence") Journal(journalTab, highlightedFloor);
            }
            else if (screen == "help" && (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame))
                ShowHelpChapter(helpChapter + (keyboard.rightArrowKey.wasPressedThisFrame ? 1 : -1));
            else if(keyboard.rKey.wasPressedThisFrame && !editingNote && screen=="" && !session.Travelling && GuideAllowsMenu('R'))
            {routePlan.Visible=!routePlan.Visible;RefreshRouteOverlay();Teach("planner");}
            else if (keyboard.tKey.wasPressedThisFrame && !editingNote)
            {
                if(screen=="tutorialLog") Close();
                else if(screen=="journal" && !guideActive)
                {
                    // T in the Journal: the lesson for the open tab; closing it returns to the Journal.
                    TutorialLog(JournalTabTopic(journalTab)); tutorialLogFromJournal=true;
                }
                else if(screen=="" && !session.Travelling && GuideAllowsMenu('T'))
                {
                    // Targeting a chest, inscription or elixir opens its own tutorial; otherwise the full log.
                    var looked = session.Player.Current; // read before cancelling, which may clear the target
                    session.Player.CancelInteractions();
                    TutorialLog(GuideWantsGeneralLog ? null : ContextTutorial(looked, session.Player));
                }
            }
            else if (keyboard.gKey.wasPressedThisFrame && !editingNote)
            {
                if (screen == "actionLog") Close();
                else if (screen == "" && !session.Travelling && !session.Cinematic) ActionLogScreen();
            }
            else if (keyboard.jKey.wasPressedThisFrame && !editingNote)
            {
                if (screen == "journal") { if (!GuideLocksJournal) Close(); }
                else if (screen == "" && !session.Travelling && GuideAllowsMenu('J')) ResumeJournal();
            }
        }

        /// <summary>Scale of the lower-corner Floor and Journal widgets, and their shared edge padding (design units).</summary>
        public const float CornerHudScale = 1.45f, CornerSidePad = 48f, CornerBottomPad = 40f;
        /// <summary>Top of the enlarged corner widgets (design units, y down): guidance stays above it.</summary>
        public const float CornerHudTop = 1080f - CornerBottomPad - (1012f - 874f) * CornerHudScale;

        /// <summary>A full-HUD group scaled by <see cref="CornerHudScale"/> about <paramref name="corner"/> (reference
        /// coordinates, y down) and moved so that corner lands at <paramref name="placed"/>.</summary>
        private RectTransform CornerGroup(string name, Vector2 corner, Vector2 placed)
        {
            var group = Rect(name, hud, 0, 0, 1920, 1080);
            group.pivot = new Vector2(corner.x / 1920f, 1 - corner.y / 1080f);
            group.anchoredPosition = new Vector2(placed.x, -placed.y);
            group.localScale = Vector3.one * CornerHudScale;
            return group;
        }

        private void Open(string name, bool dim = true,bool preserveContents=false)
        {
            if (name != "journal") RememberJournalScroll();
            InterruptJournalNavigation();
            if(openingGroup!=null) openingGroup.alpha=1;
            screen = name;
            modalFrame = Time.frameCount;
            Time.timeScale = 0f;
            session.Player.CancelInteractions();
            session.Player.ElixirTargeting.CancelHold();
            session.Player.Controller.ControlsEnabled = false;
            session.Player.PromptUI.GetComponent<Canvas>().enabled = false;
            hud.gameObject.SetActive(false);
            if(!preserveContents)Clear(overlay);
            SetMenuBlur(false); // compact cards (pause, confirmation) turn it back on
            EventSystem.current?.SetSelectedGameObject(null);
            if (dim)
            {
                // The world stays faintly visible around a framed window with even 40/28 margins.
                Panel("Veil dim", overlay, 0, 0, 1920, 1080, new Color(.02f, .015f, .06f, .78f)).gameObject.AddComponent<ViewportCover>();
                Window("Veil backdrop", overlay, 40, 26, 1840, 1028);
            }
        }

        private static void Clear(Transform root)
        {
            foreach (Transform child in root)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }

        public void Close()
        {
            // The guided tutorial's last lesson keeps the Tutorial Log open for a few seconds first.
            if (screen == "tutorialLog" && GuideLocksLog) return;
            if (screen == "tutorialLog" && tutorialLogFromJournal) { tutorialLogFromJournal = false; Journal(journalTab); return; }
            tutorialLogFromJournal = false;
            RememberJournalScroll();
            plannerFullscreen = false;
            InterruptJournalNavigation();
            screen = "";
            modalFrame = Time.frameCount;
            Clear(overlay);
            SetMenuBlur(false);
            Time.timeScale = 1;
            hud.gameObject.SetActive(true);
            session.Player.PromptUI.GetComponent<Canvas>().enabled = true;
            EventSystem.current?.SetSelectedGameObject(null);
            StartCoroutine(ResumeInput());
        }

        private IEnumerator ResumeInput()
        {
            yield return null;
            yield return null;
            if (!IsModal && !session.Cinematic) session.Player.Controller.ControlsEnabled = true;
        }

        private void FocusFirst()
        {
            Button button = overlay.GetComponentsInChildren<Button>().FirstOrDefault(b => b.interactable);
            if (button != null) EventSystem.current?.SetSelectedGameObject(button.gameObject);
        }

        private void Header(string title, string subtitle = "")
        {
            Text("Title", overlay, title, 90, 50, 1510, 78, 52, true);
            if (!string.IsNullOrEmpty(subtitle)) Text("Subtitle", overlay, subtitle, 94, 132, 1620, 46, 25);
            Panel("Gold rule", overlay, 94, 192, 1732, 2, new Color(Accent.r, Accent.g, Accent.b, 0.5f));
        }

        /// <summary>Gameplay pose saved when a started session opens the title screen, restored by Continue.</summary>
        private (Vector3 position, float yaw, float pitch)? menuPose;
        private bool atMenuView;

        private void ContinueSession()
        {
            if (!session.HasStarted || !menuPose.HasValue) return;
            var pose = menuPose.Value;
            session.Player.Controller.Teleport(pose.position, pose.yaw);
            session.Player.Controller.SetPitch(pose.pitch);
            atMenuView = false;
            Close();
        }

        public void MainMenu()
        {
            if(TitleModalBackgroundActive){CloseTitleModalBackground();return;}
            if (endingReached) { SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); return; }
            if (!atMenuView)
            {
                var body = session.Player.Controller;
                menuPose = session.HasStarted ? (body.transform.position, body.transform.eulerAngles.y, body.Pitch) : ((Vector3, float, float)?)null;
                atMenuView = true;
            }
            Open("main",false);
            BuildMenuAtmosphere();
            var title=Text("Game title", overlay, "BENEATH\nTHE VEIL", TitleX, TitleY, 820, 280, 118, true,TextAlignmentOptions.Center);
            title.lineSpacing=-6;
            // the true Cinzel Black weight; the regular serif is thickened only as a fallback.
            if(UseDisplayTitleFont(title)) {title.lineSpacing=-10;title.characterSpacing=2;}
            else title.fontMaterial.SetFloat("_FaceDilate",.14f);
            // a soft deep-purple shadow from the letters' own silhouette (no offset, no spread, wide
            // feathering), between the unchanged radial glow behind and the crisp gradient lettering in front.
            var shadow=title.fontMaterial;
            shadow.EnableKeyword("UNDERLAY_ON");
            shadow.SetColor("_UnderlayColor",MenuTitleShadow);
            shadow.SetFloat("_UnderlayOffsetX",0);shadow.SetFloat("_UnderlayOffsetY",0);
            shadow.SetFloat("_UnderlayDilate",0);shadow.SetFloat("_UnderlaySoftness",1);
            StartCoroutine(TitleEntrance(title));
            Panel("Title rule",overlay,1160,TitleY+320,580,1.5f,new Color(Accent.r,Accent.g,Accent.b,.5f)).raycastTarget=false;
            var mark=Panel("Title rule mark",overlay,0,0,9,9,new Color32(255,214,160,230));
            mark.raycastTarget=false;mark.rectTransform.pivot=new Vector2(.5f,.5f);
            mark.rectTransform.anchoredPosition=new Vector2(1450,-(TitleY+320.75f));mark.rectTransform.localEulerAngles=new Vector3(0,0,45);
            bool resumable = session.HasStarted && menuPose.HasValue;
            // Continue resumes this session's paused pose, or otherwise loads the persistent save.
            string saveProblem = null;
            bool saved = !resumable && SaveGame.Read(out saveProblem) != null;
            if (saveProblem != null) Notify("Saved progress unavailable", saveProblem + " Settings are unaffected.", "warning");
            var entries=new (string name,string label,UnityEngine.Events.UnityAction action)[]
            {
                ("New game","New Game",() =>
                {
                    if (session.HasStarted || SaveGame.HasFile) Confirm("Begin a new game?", "Your previous save will be kept as a backup. A new run starts with a fresh journal and three lives. Settings are kept.", StartNew, MainMenu, "New Game");
                    else StartNew();
                }),
                ("Continue","Continue",resumable ? (UnityEngine.Events.UnityAction)ContinueSession : ContinueSaved),
                ("Settings","Settings",() => Settings("main")),
                ("How to play","How to Play",() => Help("main")),
                ("Exit","Exit",() => ExitConfirmation(MainMenu)),
            };
            for(int i=0;i<entries.Length;i++) MenuButton(entries[i].name,entries[i].label,ButtonsY+i*94,entries[i].action,entries[i].name!="Continue"||resumable||saved);
            FocusFirst();
        }

        private IEnumerator TitleEntrance(TMP_Text title)
        {
            // The dawn gradient lives in the vertex colours, so the entrance fades a group instead of the colour.
            title.color=Color.white;
            title.gameObject.AddComponent<TitleGradient>();
            var fade=title.gameObject.AddComponent<CanvasGroup>();
            fade.alpha=0;fade.interactable=fade.blocksRaycasts=false;
            for(float time=0;time<.55f;time+=Time.unscaledDeltaTime)
            {
                if(title==null) yield break;
                float t=Mathf.SmoothStep(0,1,time/.55f);
                fade.alpha=t;
                title.rectTransform.anchoredPosition=new Vector2(TitleX,-TitleY-Mathf.Lerp(14,0,t));
                yield return null;
            }
            if(title!=null) {fade.alpha=1;title.rectTransform.anchoredPosition=new Vector2(TitleX,-TitleY);}
        }

        // Title and buttons form one column centred on the screen's vertical middle (180..894 on 1080).
        private const float MenuX=1160, TitleX=1040, TitleY=100, ButtonsY=490;
        private static Sprite menuShade;

        private void MenuButton(string name,string label,float y,UnityEngine.Events.UnityAction action,bool available)
        {
            const float w=580,h=78;
            var button=Button(name,overlay,label,MenuX,y,w,h,action,false,32);
            var surface=(Image)button.targetGraphic;
            surface.sprite=GuidePanelSprite();surface.type=Image.Type.Sliced;
            surface.color=Color.white;
            var colors=button.colors;
            colors.normalColor=new Color(1,1,1,.60f);
            colors.highlightedColor=colors.selectedColor=new Color(1.06f,1.04f,1.10f,.64f);
            colors.pressedColor=new Color(.72f,.65f,.8f,.72f);colors.fadeDuration=.16f;
            // Keep the same translucent surface family when disabled; the label supplies the dim state.
            colors.disabledColor=new Color(.9f,.86f,.94f,.60f);
            button.colors=colors;
            button.GetComponent<FrameBorder>().effectDistance=new Vector2(1f,-1f);
            var caption=button.GetComponentInChildren<TMP_Text>();
            caption.alignment=TextAlignmentOptions.Center;
            caption.characterSpacing=3;
            caption.rectTransform.anchoredPosition=new Vector2(20,-3);
            caption.rectTransform.sizeDelta=new Vector2(w-40,h-6);
            button.interactable=available;
            MenuButtonFx.Attach(button,w,h);
        }

        private RectTransform menuBackdrop;
        private static Sprite menuStar;

        private void BuildMenuAtmosphere()
        {
            if(menuBackdrop!=null){menuBackdrop.gameObject.SetActive(true);return;}
            menuBackdrop=Rect("Dedicated title background",design,0,0,1920,1080);
            menuBackdrop.SetSiblingIndex(overlay.GetSiblingIndex());
            var group=menuBackdrop.gameObject.AddComponent<CanvasGroup>();group.blocksRaycasts=false;group.interactable=false;
            var shade=Panel("Menu atmosphere shade",menuBackdrop,0,0,1920,1080,Color.white);
            shade.sprite=MenuShadeSprite();shade.raycastTarget=false;shade.gameObject.AddComponent<ViewportCover>();
            BuildTitleScene();
            var random=new System.Random(713);var motes=new RectTransform[48];var origins=new Vector2[48];
            for(int i=0;i<motes.Length;i++)
            {
                float x=1040+(float)random.NextDouble()*840;
                float y=30+(float)random.NextDouble()*1020,size=i%7==0?18:3+(float)random.NextDouble()*3;
                var mote=Panel("Title star",menuBackdrop,x,y,size,size,new Color(.8f,.68f,1,.45f));
                mote.sprite=i%7==0?MenuStarSprite():Circle;mote.raycastTarget=false;
                motes[i]=mote.rectTransform;origins[i]=new Vector2(x,-y);
            }
            StartCoroutine(DriftTitleAtmosphere(menuBackdrop,motes,origins));
        }

        private GameObject titleSceneRoot;
        private Camera titleSceneCamera;
        private Sanctuary titleSanctuary;
        private Renderer[] titleOriginalRenderers;
        private bool[] titleOriginalHidden;
        private bool titleSceneVisible;
        public Camera TitleSceneCamera=>titleSceneCamera;

        private void BuildTitleScene()
        {
            var source=session.Tower.Floors.Where(f=>f.Sanctuary!=null).Select(f=>f.Sanctuary)
                .FirstOrDefault(s=>s.Gemstone.DisplayName.Contains("Diamond"))
                ??session.Tower.Floors.First(f=>f.Sanctuary!=null).Sanctuary;
            // Preview only the real sanctuary mesh/animation, in its actual environment. No progress events fire.
            titleSceneRoot=new GameObject("Title scene presentation");
            titleSanctuary=Instantiate(source,source.transform.position,source.transform.rotation,titleSceneRoot.transform);
            titleSanctuary.transform.localScale=source.transform.lossyScale;
            titleSanctuary.name="Title sanctuary scene preview";
            foreach(var collider in titleSanctuary.GetComponentsInChildren<Collider>(true))collider.enabled=false;
            foreach(var audio in titleSanctuary.GetComponentsInChildren<AudioSource>(true)){audio.Stop();audio.enabled=false;}
            titleSanctuary.RestoreInstant();
            var animator=titleSanctuary.GetComponent<Animator>();animator.updateMode=AnimatorUpdateMode.UnscaledTime;animator.Update(0);
            titleSanctuary.enabled=false;
            foreach(var particles in titleSanctuary.GetComponentsInChildren<ParticleSystem>(true)){var main=particles.main;main.useUnscaledTime=true;}
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            titleOriginalRenderers=source.GetComponentsInChildren<Renderer>(true);
            titleOriginalHidden=titleOriginalRenderers.Select(r=>r.forceRenderingOff).ToArray();
            var host=new GameObject("Title sanctuary scene camera");host.transform.SetParent(titleSceneRoot.transform,false);
            titleSceneCamera=host.AddComponent<Camera>();titleSceneCamera.CopyFrom(session.Player.ViewCamera);
            titleSceneCamera.depth=session.Player.ViewCamera.depth+1;titleSceneCamera.targetTexture=null;
            var pipeline=host.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            pipeline.renderPostProcessing=true;pipeline.renderShadows=true;
            titleSceneCamera.usePhysicalProperties=true;titleSceneCamera.gateFit=Camera.GateFitMode.Vertical;
            titleSceneCamera.sensorSize=new Vector2(36,24);titleSceneCamera.fieldOfView=48;
            titleSceneCamera.lensShift=new Vector2(.25f,0);titleSceneCamera.nearClipPlane=.05f;
            Vector3 outward=source.ApproachPoint.position-source.transform.position;outward.y=0;outward.Normalize();outward=Quaternion.AngleAxis(24,Vector3.up)*outward;
            Vector3 anchor=titleSanctuary.Socket.position;
            host.transform.position=anchor+outward*2.9f+Vector3.up*.4f;
            host.transform.rotation=Quaternion.LookRotation(anchor+Vector3.up*.06f-host.transform.position);
            // A paused title still has the genuine gemstone's restrained idle motion.
            var gem=titleSanctuary.Socket.GetComponentInChildren<Renderer>(true);
            if(gem!=null)StartCoroutine(DriftTitleGem(gem.transform));
            SetTitleSceneVisible(true);
        }

        private IEnumerator DriftTitleGem(Transform gem)
        {
            var rest=gem.localPosition;float elapsed=0;
            while(gem!=null)
            {
                if(titleSceneVisible){elapsed+=Time.unscaledDeltaTime;gem.localPosition=rest+Vector3.up*(Mathf.Sin(elapsed*1.2f)*.035f);gem.Rotate(0,20*Time.unscaledDeltaTime,0,Space.Self);}
                yield return null;
            }
        }

        private void SetTitleSceneVisible(bool visible)
        {
            if(titleSceneCamera==null || titleSceneVisible==visible)return;
            titleSceneVisible=visible;titleSceneCamera.enabled=visible;
            if(titleSanctuary==null)return;
            titleSanctuary.gameObject.SetActive(visible);
            if(visible)
            {
                var animator=titleSanctuary.GetComponent<Animator>();animator.Rebind();titleSanctuary.RestoreInstant();animator.Update(0);
            }
            for(int i=0;i<titleOriginalRenderers.Length;i++)if(titleOriginalRenderers[i]!=null)
                titleOriginalRenderers[i].forceRenderingOff=visible || titleOriginalHidden[i];
        }

        private IEnumerator DriftTitleAtmosphere(RectTransform root,RectTransform[] motes,Vector2[] origins)
        {
            float time=0;
            while(root!=null)
            {
                if(root.gameObject.activeInHierarchy)
                {
                    time+=Time.unscaledDeltaTime;
                    for(int i=0;i<motes.Length;i++)
                    {
                        float y=Mathf.Repeat(-origins[i].y-time*(22+i%9*2),1080);
                        motes[i].anchoredPosition=new Vector2(origins[i].x+18*Mathf.Sin(time*.45f+i),-y);
                        float edge=Mathf.SmoothStep(0,1,y/70)*Mathf.SmoothStep(0,1,(1080-y)/70);
                        var image=motes[i].GetComponent<Image>();var c=image.color;c.a=edge*(.22f+.16f*(.5f+.5f*Mathf.Sin(time*.8f+i)));image.color=c;
                    }
                }
                yield return null;
            }
        }

        private static Sprite MenuStarSprite()
        {
            if(menuStar!=null)return menuStar;
            const int n=48;var texture=new Texture2D(n,n,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float u=Mathf.Abs((x+.5f)/n*2-1),v=Mathf.Abs((y+.5f)/n*2-1);
                float a=Mathf.Clamp01(1-u-v)*.3f+Mathf.Pow(Mathf.Clamp01(1-u*2),12)*Mathf.Pow(1-v,2)+Mathf.Pow(Mathf.Clamp01(1-v*2),12)*Mathf.Pow(1-u,2);
                texture.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(a)));
            }
            texture.Apply(false,true);menuStar=Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f));return menuStar;
        }

        private static Sprite MenuShadeSprite()
        {
            if(menuShade!=null) return menuShade;
            var texture=new Texture2D(256,144,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,name="Title indigo veil"};
            for(int y=0;y<144;y++)for(int x=0;x<256;x++)
            {
                float u=(x+.5f)/256f,v=(y+.5f)/144f;
                float veil=Mathf.Exp(-Mathf.Pow((u-v*.75f-.12f)*2.7f,2))*.6f;
                var color=Color.Lerp(new Color(.025f,.018f,.065f,1),new Color(.16f,.075f,.25f,1),veil);
                color.a=.68f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.40f,.64f,u));
                texture.SetPixel(x,y,color);
            }
            texture.Apply(false,true);
            menuShade=Sprite.Create(texture,new Rect(0,0,256,144),new Vector2(.5f,.5f));
            return menuShade;
        }

        private void StartNew()
        {
            if (startingNew) return;
            if (!SaveGame.PreserveExistingForNewRun(out string preserveError))
            {
                Confirm("New Game unavailable", preserveError, MainMenu, MainMenu, "Return");
                return;
            }
            if (endingReached)
            {
                StartAfterReload = true;
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                return;
            }
            atMenuView = false; menuPose = null;
            ClearNotifications();
            // From a visible menu, fade the menu itself into opaque black before the new session
            // moves the player, so the world is never revealed before the narrative.
            if (screen == "main" || screen == "confirm") StartCoroutine(FadeMenuToBlack());
            else session.NewGame();
        }

        private bool startingNew;

        private IEnumerator FadeMenuToBlack()
        {
            startingNew = true;
            screen = "starting";
            EventSystem.current?.SetSelectedGameObject(null);
            var black = Panel("Opening black", overlay, 0, 0, 1920, 1080, new Color(0, 0, 0, 0)); black.gameObject.AddComponent<ViewportCover>();
            const float duration = .7f;
            for (float t = 0; t < duration && black != null; t += Time.unscaledDeltaTime)
            { black.color = new Color(0, 0, 0, Mathf.SmoothStep(0, 1, t / duration)); yield return null; }
            if (black != null) black.color = Color.black;
            FinishTitleModalBackground();
            SetMenuBlur(false);
            startingNew = false;
            session.NewGame();
        }

        public void BeginOpening()
        {
            shownVitality=vitalityStart=targetVitality=session.Vitality;
            vitalityElapsed=vitalityDuration;travelDrainHeld=travelCountdown=false;StopSickness();StopIdentityReveals();StopDiscoveryFeedback();
            taught.Clear(); tutorialHistory.Clear();
            PrepareGuide();
            recentIncoming.Clear();
            graphAnchor = null; graphUndo.Clear(); CloseGraphMenu();
            routePlan.Clear(session.CurrentFloor);routePlan.Visible=false;RefreshRouteOverlay();
            ResetJournalNavigation();
            openingIndex = 0; openingSeen = -1; openingRevisit = false;
            enterLatched = true; // an Enter still held from the menu must be released first
            OpeningPage();
        }

        /// <summary>Tutorial Log > Replay Introduction: revisits the opening pages, then returns to play.</summary>
        public void ReplayIntroduction()
        {
            openingIndex = 0; openingSeen = Opening.Length - 1; openingRevisit = true;
            enterLatched = true;
            session.Player.CancelInteractions();
            OpeningPage();
        }

        private void OpeningPage()
        {
            // The backdrop stays fully opaque black for the whole narrative; only the text group fades.
            Open("opening", false);
            Panel("Veil backdrop", overlay, 0, 0, 1920, 1080, Color.black).gameObject.AddComponent<ViewportCover>();
            var passage = Rect("Opening text", overlay, 0, 0, 1920, 1080);
            openingGroup = passage.gameObject.AddComponent<CanvasGroup>();
            openingGroup.interactable = openingGroup.blocksRaycasts = false;
            Text("Opening marker", passage, "BENEATH THE VEIL", 460, 220, 1000, 60, 34, true, TextAlignmentOptions.Center);
            bool final = openingIndex == Opening.Length - 1;
            // every statement is laid out in its final place before any appears (nothing shifts as
            // the next one fades in), centred as a block between the title and the controls.
            var lines = Opening[openingIndex];
            const float lineWidth = 1080;
            float size = final ? 38 : 36, gap = final ? 12 : 26;
            openingLines = new TMP_Text[lines.Length];
            var heights = new float[lines.Length];
            float total = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                var line = Narrative("Narrative", passage, lines[i], (1920 - lineWidth) / 2, 0, lineWidth, 60, size, final);
                line.textWrappingMode = TextWrappingModes.Normal;
                heights[i] = Mathf.Ceil(line.GetPreferredValues(lines[i], lineWidth, 0).y) + 4;
                total += heights[i] + (i > 0 ? gap : 0);
                openingLines[i] = line;
            }
            float y = 560 - total / 2;
            for (int i = 0; i < lines.Length; i++)
            {
                openingLines[i].rectTransform.anchoredPosition = new Vector2((1920 - lineWidth) / 2, -y);
                openingLines[i].rectTransform.sizeDelta = new Vector2(lineWidth, heights[i]);
                y += heights[i] + gap;
            }
            if (final)
            {
                // The voice's words: italic, in quotation marks, framed by short rules with generous space.
                var rule = new Color(Accent.r, Accent.g, Accent.b, .45f);
                float top = 560 - total / 2;
                Panel("Quote rule above", passage, 900, top - 42, 120, 1.5f, rule).raycastTarget = false;
                Panel("Quote rule below", passage, 900, top + total + 40, 120, 1.5f, rule).raycastTarget = false;
            }
            // New pages reveal their statements one by one; pages seen before (Back, or a replay) show them all.
            bool fresh = openingIndex > openingSeen;
            openingSeen = Mathf.Max(openingSeen, openingIndex);
            openingShownAt = Time.unscaledTime;
            openingReadyTime = openingShownAt + (fresh ? OpeningReadingTime(openingIndex) : .5f);
            if (openingReveal != null) StopCoroutine(openingReveal);
            foreach (var line in openingLines) line.alpha = fresh ? 0 : 1;
            openingRevealing = fresh;
            openingReveal = fresh ? StartCoroutine(RevealOpeningLines()) : null;
            openingHold = 0; openingHolding = false;
            if (openingIndex > 0)
            {
                var back = Button("Opening back", passage, "", 470, 830, 260, 62, OpeningBack);
                back.GetComponent<Image>().color = new Color(0, 0, 0, 0);
                var backRim = back.GetComponent<FrameBorder>(); if (backRim != null) backRim.effectColor = new Color(0, 0, 0, 0);
                float keyWidth = OpeningKey(back.transform, "Q", 0, 10, out _);
                Text("Back label", back.transform, "Back", keyWidth + 14, 0, 120, 62, 24, false).color = Secondary;
            }
            var proceed = Button("Opening continue", passage, "", 1050, 830, 420, 62, OpeningContinueClicked);
            proceed.GetComponent<Image>().color = new Color(0, 0, 0, 0);
            var rim = proceed.GetComponent<FrameBorder>(); if (rim != null) rim.effectColor = new Color(0, 0, 0, 0);
            openingContinueGroup = proceed.gameObject.AddComponent<CanvasGroup>();
            float x = 0;
            // the final page's hold shows [HOLD E] in one keycap.
            if (final) openingPointer = proceed.gameObject.AddComponent<PointerHold>();
            float width = OpeningKey(proceed.transform, "E", x, 10, out openingKeyFill, final);
            var label = Text("Continue label", proceed.transform, final ? (openingRevisit ? "to Resume" : "to Begin") : "Next", x + width + 14, 0, 220, 62, 24, false);
            label.color = TextColor;
            openingGroup.alpha=0;
            StartCoroutine(FadeOpeningIn());
        }

        /// <summary>Footer keycap matching the interaction prompt keycaps; returns its width and its fill image.</summary>
        private float OpeningKey(Transform parent, string key, float x, float y, out Image fill, bool hold = false)
        {
            string shown = hold ? HoldKey(key) : key;
            var probe = Text("Keycap probe", parent, shown, 0, 0, 300, 42, 20, false);
            probe.fontStyle = FontStyles.Bold;
            float width = Mathf.Max(42, probe.GetPreferredValues(shown).x + 22);
            Destroy(probe.gameObject);
            var cap = FramedPanel("Keycap " + key, parent, x, y, width, 42, Surface);
            KeyPressFeedback.Bind(cap, key, hold);
            cap.raycastTarget = false;
            var frame = cap.GetComponent<FrameBorder>(); if (frame != null) { frame.effectColor = Accent; frame.effectDistance = new Vector2(1.5f, -1.5f); }
            fill = Panel("Keycap fill", cap.transform, 0, 0, width, 42, KeyHintView.HoldFillColor(0));
            RoundedFill.Apply(fill, cap.sprite, cap.pixelsPerUnitMultiplier); fill.fillAmount = 0; fill.raycastTarget = false;
            Text("Key", cap.transform, shown, 0, 0, width, 42, 20, false, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
            return width;
        }

        /// <summary>the page's statements fade in one at a time, each whole, and stay.</summary>
        private IEnumerator RevealOpeningLines()
        {
            float wait = OpeningLineStart;
            for (int i = 0; i < openingLines.Length; i++)
            {
                for (float t = 0; t < wait; t += Time.unscaledDeltaTime) { if (!openingRevealing) yield break; yield return null; }
                var line = openingLines[i];
                for (float t = 0; t < OpeningLineFade; t += Time.unscaledDeltaTime)
                {
                    if (!openingRevealing || line == null) yield break;
                    line.alpha = Mathf.SmoothStep(0, 1, t / OpeningLineFade);
                    yield return null;
                }
                if (line != null) line.alpha = 1;
                wait = OpeningLinePause(Opening[openingIndex][i]);
            }
            // All shown: Next waits just long enough to read the last statement.
            openingRevealing = false;
            openingReadyTime = Mathf.Max(Time.unscaledTime, Mathf.Min(openingReadyTime, Time.unscaledTime + wait));
            openingReveal = null;
        }

        /// <summary>E during the reveal: every remaining statement appears at once; a separate press continues.</summary>
        private void RevealOpeningRest()
        {
            if (openingReveal != null) { StopCoroutine(openingReveal); openingReveal = null; }
            if (openingLines != null) foreach (var line in openingLines) if (line != null) line.alpha = 1;
            openingRevealing = false;
            openingReadyTime = Time.unscaledTime;
        }

        private void HandleOpeningInput(Keyboard keyboard)
        {
            if (openingTransition || openingGroup == null) return;
            bool final = openingIndex == Opening.Length - 1;
            // E is Next (Enter and Space still work); Q is Previous (Backspace and Left arrow still work).
            bool enterDown = keyboard.eKey.isPressed || keyboard.enterKey.isPressed || keyboard.numpadEnterKey.isPressed || keyboard.spaceKey.isPressed;
            bool enterPressed = keyboard.eKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame;
            if (!enterDown) enterLatched = false;
            bool pointerDown = openingPointer != null && openingPointer.Held;
            if (!pointerDown) openingPointerLatched = false;
            // during the reveal, a fresh press (or click) shows the rest of the page and nothing more.
            if (openingRevealing && ((enterPressed && !enterLatched) || (pointerDown && !openingPointerLatched)))
            {
                enterLatched = true; openingPointerLatched = pointerDown;
                RevealOpeningRest();
                return;
            }
            bool ready = OpeningReady;

            // Reading time: the E keycap fills subtly and Next stays dimmed until the page is ready.
            float wait = Mathf.Clamp01((Time.unscaledTime - openingShownAt) / Mathf.Max(.01f, openingReadyTime - openingShownAt));
            if (openingContinueGroup != null) openingContinueGroup.alpha = ready ? 1 : .45f;
            if (openingKeyFill != null && !openingHolding)
            {
                openingKeyFill.fillAmount = ready ? 0 : wait;
                openingKeyFill.color = new Color(Accent.r, Accent.g, Accent.b, .28f);
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (openingRevisit) { FinishReplay(); return; }
                if (!final) { openingIndex = Opening.Length - 1; StartCoroutine(SwitchOpeningPage()); }
                return;
            }
            if ((keyboard.qKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame) && openingIndex > 0) { OpeningBack(); return; }

            if (!final)
            {
                if (ready && enterPressed && !enterLatched) { enterLatched = true; OpeningContinue(); }
                return;
            }
            // Final page: a fresh press begins a 1.5 s hold; releasing early cancels it.
            bool pointer = pointerDown && !openingPointerLatched;
            // PointerHold only reports a press that began on the button, so it is always a fresh press.
            if (!openingHolding && ready && ((enterPressed && !enterLatched) || pointer))
            { openingHolding = true; enterLatched = true; }
            if (openingHolding)
            {
                if (!(enterDown || pointer)) { openingHolding = false; openingHold = 0; }
                // A single long frame (a hitch) never completes a deliberate hold on its own.
                else openingHold += Mathf.Min(Time.unscaledDeltaTime, .05f) / OpeningHoldDuration;
                if (openingKeyFill != null) { openingKeyFill.fillAmount = openingHold; openingKeyFill.color = KeyHintView.HoldFillColor(openingHold); }
                if (openingHold >= 1) { openingHolding = false; StartCoroutine(AdvanceOpening()); }
            }
        }

        private void OpeningContinueClicked()
        {
            // Clicking Continue acts like a fresh Enter press; the final page is held instead.
            if (openingTransition) return;
            if (openingRevealing) { RevealOpeningRest(); return; }
            if (openingIndex < Opening.Length - 1 && OpeningReady) OpeningContinue();
        }

        private void OpeningContinue() { openingIndex++; StartCoroutine(SwitchOpeningPage()); }

        private void OpeningBack()
        {
            if (openingTransition || openingIndex == 0) return;
            openingIndex--; StartCoroutine(SwitchOpeningPage());
        }

        private IEnumerator SwitchOpeningPage()
        {
            openingTransition = true;
            yield return OpeningFade(0, .3f);
            OpeningPage();
        }

        private void FinishReplay()
        {
            openingRevisit = false;
            Close();
        }

        private IEnumerator OpeningFade(float target,float duration)
        {
            float start=openingGroup.alpha;
            for(float t=0;t<duration;t+=Time.unscaledDeltaTime)
            {openingGroup.alpha=Mathf.Lerp(start,target,Mathf.SmoothStep(0,1,t/duration));yield return null;}
            openingGroup.alpha=target;
        }

        private IEnumerator FadeOpeningIn()
        {
            openingTransition=true;
            yield return OpeningFade(1,.5f);
            openingTransition=false;
        }

        private IEnumerator AdvanceOpening()
        {
            openingTransition=true;
            yield return OpeningFade(0,.4f);
            if(openingRevisit) {openingTransition=false;FinishReplay();yield break;}
            Close();
            screen="entry";
            // Same-frame replacement of the opaque backdrop: black lifts evenly over world and HUD.
            var reveal=Panel("Opening reveal",overlay,0,0,1920,1080,Color.black);
            reveal.raycastTarget=false;reveal.gameObject.AddComponent<ViewportCover>();
            const float revealDuration=1.4f;
            for(float t=0;t<revealDuration && reveal!=null;t+=Time.unscaledDeltaTime)
            {reveal.color=new Color(0,0,0,1-Mathf.SmoothStep(0,1,t/revealDuration));yield return null;}
            if(reveal!=null) Destroy(reveal.gameObject);
            screen="";
            session.Player.Controller.ControlsEnabled=true;
            openingTransition=false;
            if (guidePending) StartGuide();
            Teach("start");
        }

        public void Pause()
        {
            if (session.Travelling || session.Cinematic) return;
            // a compact card that hugs its title and buttons, over the dimmed, blurred game.
            Open("pause", false);
            int count = guideActive ? 7 : 6;
            const float width = 600, buttonW = 500, buttonH = 65, gap = 18, headTop = 34;
            float height = headTop + 56 + 40 + 26 + count * buttonH + (count - 1) * gap + ModalPadding;
            float left = (1920 - width) / 2, top = (1080 - height) / 2;
            ModalCard("Pause panel", width, height);
            var title = Text("Title", overlay, "Between the floors", left, top + headTop, width, 56, 44, true, TextAlignmentOptions.Center);
            title.textWrappingMode = TextWrappingModes.NoWrap;
            var subtitle = Text("Subtitle", overlay, $"Floor {session.CurrentFloor:00} · {session.Vitality}/{session.Rules.maximumVitality} HP · {session.RemainingLives} lives · {session.RestoredCount}/6 sanctuaries", left, top + headTop + 58, width, 34, 22, false, TextAlignmentOptions.Center);
            subtitle.color = Secondary;
            Panel("Gold rule", overlay, left + 50, top + headTop + 106, width - 100, 2, new Color(Accent.r, Accent.g, Accent.b, 0.5f));
            float x = (1920 - buttonW) / 2, y = top + headTop + 56 + 40 + 26;
            Button("Resume", overlay, "Resume", x, y, buttonW, buttonH, Close); y += buttonH + gap;
            Button("Settings", overlay, "Settings", x, y, buttonW, buttonH, () => Settings("pause")); y += buttonH + gap;
            Button("Help", overlay, "How to Play", x, y, buttonW, buttonH, () => Help("pause")); y += buttonH + gap;
            if (guideActive) { Button("Skip tutorial", overlay, "Skip Tutorial", x, y, buttonW, buttonH, () => ConfirmSkipGuide(Pause)); y += buttonH + gap; }
            var restart = Button("Checkpoint", overlay, "Restart from Checkpoint", x, y, buttonW, buttonH, () =>
            {
                if (!session.HasCheckpoint) return;
                string warning = session.RemainingLives <= 1
                    ? "This will consume your last life and end the run permanently. Physical progress since your checkpoint will be lost."
                    : $"This consumes one life ({session.RemainingLives - 1} will remain). Physical progress since your checkpoint will be lost.";
                warning += " All earned knowledge and notes will remain.";
                Confirm("Return to your checkpoint?", warning, () => { Close(); session.ResetCheckpoint(); }, Pause);
            });
            if (session.HasCheckpoint)
            {
                int remainingAfterRestart = session.RemainingLives - 1;
                string remainingText = remainingAfterRestart == 1 ? "1 life remains" : $"{remainingAfterRestart} lives remain";
                restart.GetComponentInChildren<TMP_Text>().text = $"Restart from Checkpoint\n<size=62%>Costs 1 life · {remainingText}</size>";
            }
            y += buttonH + gap;
            // without a checkpoint the option is disabled and says why.
            if (!session.HasCheckpoint)
            {
                restart.interactable = false;
                var label = restart.GetComponentInChildren<TMP_Text>();
                label.text = "Restart from Checkpoint\n<size=62%>No checkpoint yet · restore or rest at a sanctuary</size>";
                label.lineSpacing = -12; label.color = new Color(Secondary.r, Secondary.g, Secondary.b, .75f);
            }
            // Exit comes before Save & Exit.
            Button("Exit", overlay, "Exit", x, y, buttonW, buttonH, ExitToMenuConfirmation); y += buttonH + gap;
            Button("Save and exit", overlay, "Save & Exit", x, y, buttonW, buttonH, () => Confirm("Save and return to the title screen?", SaveExplanation, SaveAndExit, Pause, "Save & Exit"));
            FocusFirst();
        }

        private void ReturnTo(string target) { if (target == "pause") Pause(); else MainMenu(); }

        /// <summary>a confirmation card sized to its question, explanation and buttons.</summary>
        private void Confirm(string title, string body, Action confirm, Action cancel, string confirmLabel = "Confirm", string alternateLabel = null, Action alternate = null)
        {
            if(atMenuView && screen=="main" && !TitleModalBackgroundActive)BeginTitleModalBackground();
            Open("confirm", false); confirmAction = confirm; cancelAction = cancel;
            bool three = alternate != null;
            float buttonW = three ? 260 : 300, buttonH = 65, gap = 20, wideW = buttonW;
            if (three)
            {
                // Cancel and the confirm action share one width; the alternate (e.g. "Exit without
                // saving") is wider, about 30 / 40 / 30, each sized for comfortable padding at the normal font size.
                var probe = Text("Button probe", overlay, "", 0, 0, 900, 65, 26, true);
                probe.fontStyle = FontStyles.Bold;
                float side = Mathf.Max(probe.GetPreferredValues("Cancel").x, probe.GetPreferredValues(confirmLabel).x) + 2 * 44;
                float wide = probe.GetPreferredValues(alternateLabel).x + 2 * 44;
                Destroy(probe.gameObject);
                buttonW = Mathf.Max(240, side);
                wideW = Mathf.Max(wide, buttonW * 4f / 3f);
            }
            float row = three ? 2 * buttonW + wideW + 2 * gap : 2 * buttonW + gap;
            float textW = Mathf.Max(row, 640), width = textW + 2 * ModalPadding;
            var question = Text("Question", overlay, title, 0, 0, textW, 10, 40, true, TextAlignmentOptions.Center);
            var consequence = Text("Consequence", overlay, body, 0, 0, textW, 10, 26, false, TextAlignmentOptions.Center);
            // the card's own text is bright (styled before measuring, so bold wraps are counted).
            question.color = Color.white; question.fontStyle = FontStyles.Bold;
            consequence.color = TextColor;
            float qh = Measure(question, textW), ch = Measure(consequence, textW);
            float height = ModalPadding + qh + 18 + ch + 34 + buttonH + ModalPadding;
            float left = (1920 - width) / 2, top = (1080 - height) / 2;
            ModalCard("Confirmation", width, height);
            // the dim, shadow and card are created after the text, so the text is brought in front
            // explicitly (a name lookup could find the previous card's dim, still pending destruction).
            question.transform.SetAsLastSibling(); consequence.transform.SetAsLastSibling();
            question.rectTransform.anchoredPosition = new Vector2(left + ModalPadding, -(top + ModalPadding)); question.rectTransform.sizeDelta = new Vector2(textW, qh);
            consequence.rectTransform.anchoredPosition = new Vector2(left + ModalPadding, -(top + ModalPadding + qh + 18)); consequence.rectTransform.sizeDelta = new Vector2(textW, ch);
            float x = (1920 - row) / 2, y = top + height - ModalPadding - buttonH;
            Button("Cancel", overlay, "Cancel", x, y, buttonW, buttonH, () => cancel()); x += buttonW + gap;
            if (three) { Button("Alternate", overlay, alternateLabel, x, y, wideW, buttonH, () => alternate()); x += wideW + gap; }
            Button("Confirm", overlay, confirmLabel, x, y, buttonW, buttonH, () => confirm());
            FocusFirst();
        }

        /// <summary>Elevator ride that would deplete HP: Cancel changes nothing; Proceed Anyway runs checkpoint recovery.</summary>
        public void ConfirmDepletingTravel(Action proceed)
        {
            // with no checkpoint, the ride ends the journey for good.
            if (!session.HasCheckpoint)
                Confirm("Insufficient HP",
                    "This journey will deplete your HP. You have no checkpoint yet, so your journey would end permanently.\n" +
                    "Restore a sanctuary, or rest at a restored one, to set a checkpoint.",
                    () => { Close(); proceed(); }, Close, "Proceed Anyway");
            else
            {
                bool finalLife = session.RemainingLives <= 1;
                string consequence = finalLife
                    ? "This uses your last life and ends the run permanently. The run cannot be continued."
                    : $"This consumes one life; {session.RemainingLives - 1} lives will remain. You will return to your checkpoint with full HP. " +
                      "All restored sanctuaries and Journal discoveries will be preserved. Chests, elixirs and unplaced gemstones return to their checkpoint state.";
                Confirm("Insufficient HP",
                    $"This journey will deplete your HP. {consequence}",
                    () => { Close(); proceed(); }, Close, "Proceed Anyway");
            }
        }

        private const string SaveExplanation = "Your latest checkpoint, remaining lives and all journal discoveries will be saved. Physical progress since your last checkpoint will be lost.";
        private bool quitConfirmed;

        /// <summary>
        /// Exit from gameplay offers to save first (Save &amp; Quit / Quit without saving / Cancel); from the title
        /// screen the saved progress already exists, so it simply confirms.
        /// </summary>
        private void ExitConfirmation(Action cancel, bool fromGameplay = false)
        {
            if (fromGameplay && session.HasStarted && !endingReached)
                Confirm("Save before quitting?", SaveExplanation, () =>
                {
                    if (session.SaveProgress()) Quit();
                    else Confirm("Progress could not be saved", (session.LastSaveError ?? "The save could not be written.") + " Quit anyway?", Quit, cancel, "Quit");
                }, cancel, "Save & Quit", "Quit without saving", Quit);
            else Confirm("Exit Beneath the Veil?", SaveGame.HasFile ? "Your saved progress and settings are kept." : "Your settings are kept.", Quit, cancel, "Exit");
        }

        /// <summary>
        /// In-game Exit returns to the main menu (it never closes the application): the same save choice as
        /// quitting, then the title screen. Only the main menu's Exit (and closing the window) quits.
        /// </summary>
        private void ExitToMenuConfirmation()
        {
            if (session.HasStarted && !endingReached)
                Confirm("Save before returning to the main menu?", SaveExplanation, SaveAndExit, Pause, "Save & Exit", "Exit without saving", ExitToTitle);
            else Confirm("Return to the main menu?", "Your settings are kept.", ExitToTitle, Pause, "Main menu");
        }

        private void Quit()
        {
            quitConfirmed = true;
            PlayerPrefs.Save();
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        /// <summary>Closing the window (Alt+F4 or the close button) during play offers the same save choice.</summary>
        private bool WantsToQuit()
        {
            if (quitConfirmed || session == null || !session.HasStarted || endingReached || atMenuView || screen == "confirm") return true;
            if (screen != "pause") Pause();
            ExitConfirmation(Pause, true);
            return false;
        }

        /// <summary>Pause > Save &amp; Exit: writes the checkpoint and knowledge, then shows the title screen.</summary>
        private void SaveAndExit()
        {
            if (!session.SaveProgress())
            {
                Confirm("Progress could not be saved", (session.LastSaveError ?? "The save could not be written.") + " Return to the title screen anyway?", ExitToTitle, Pause, "Title screen");
                return;
            }
            ExitToTitle();
        }

        private void ExitToTitle()
        {
            StopSickness();
            StopIdentityReveals();
            StopDiscoveryFeedback();
            // The paused pose is discarded: Continue now loads the saved checkpoint, as the dialog explained.
            // atMenuView stops MainMenu from capturing a resumable pose.
            atMenuView = true;
            menuPose = null;
            MainMenu();
        }

        /// <summary>Main menu Continue without an in-memory session: load the persistent checkpoint and knowledge.</summary>
        private void ContinueSaved()
        {
            if (!session.LoadSaved())
            {
                Notify("Saved progress unavailable", session.LastSaveError ?? "No saved progress was found.", "warning");
                MainMenu();
                return;
            }
            atMenuView = false; menuPose = null;
            graphAnchor = null; graphUndo.Clear(); CloseGraphMenu();
            routePlan.Clear(session.CurrentFloor);
            Close();
            Notify("Progress restored", $"Checkpoint on Floor {session.CurrentFloor:00} · {session.RestoredCount}/6 sanctuaries · all journal discoveries kept.", "reset");
        }

        // Settings: see GameInterface.SettingsPanel.cs.

        // How to Play: see GameInterface.HowToPlay.cs.

        /// <summary>
        /// the Journal reopens exactly as it was left (tab, selection, scroll positions; the Route
        /// Planner keeps its zoom, pan, expanded floors and route). Discoveries and floor changes never switch tabs; only a
        /// New Game resets it, and the guided tutorial may still open the tab its lesson needs.
        /// </summary>
        private readonly Dictionary<int, Vector2> journalScrollMemory = new Dictionary<int, Vector2>();
        public Vector2? JournalRememberedScroll(int tab) => journalScrollMemory.TryGetValue(tab, out var p) ? p : (Vector2?)null;

        private void RememberJournalScroll()
        {
            if (screen == "journal" && journalScroll != null) journalScrollMemory[journalTab] = journalScroll.normalizedPosition;
        }

        /// <summary>Opens the Journal where it was left (J or the HUD button); a guided lesson may pick the tab instead.</summary>
        public void ResumeJournal()
        {
            var open = GuideJournalOpen();
            bool guided = guideActive && !guideFinishing && (open.tab != journalTab || open.jump != 0);
            Journal(open.tab, open.jump, !guided);
        }

        private void ResetJournalNavigation()
        {
            journalTab = 0; highlightedFloor = 0; journalScrollMemory.Clear();
            graphPan = Vector2.zero; graphZoom = 1f; plannerSelectorScroll = -1; plannerRouteScroll = 0; plannerFullscreen = false;
        }

        public void Journal(int tab = 0, int jumpTo = 0, bool resume = false)
        {
            float previousScroll=screen=="journal" && journalTab==0 && journalScroll!=null?journalScroll.verticalNormalizedPosition:1;
            if (screen == "journal") RememberJournalScroll();
            int keepSelection = highlightedFloor;
            journalTab = tab; highlightedFloor = resume && jumpTo == 0 ? keepSelection : jumpTo;
            ResetJournalMarkers(); journalAnchors.Clear();
            Open("journal"); Header("The Journal", "Knowledge endures. Physical progress follows your checkpoint.");
            Text("Current floor label", overlay, "CURRENT FLOOR", 1150, 62, 168, 40, 20, true, TextAlignmentOptions.MidlineRight).color = Secondary;
            var here = Button("Current floor badge", overlay, session.CurrentFloor.ToString("00"), 1330, 50, 64, 64, null, true, 30);
            here.image.raycastTarget = false;
            here.GetComponentInChildren<TMP_Text>().name = "Current floor number";
            KnowledgeVisuals.FloorNode(here, FloorKnowledgeOf(session.CurrentFloor), 64);
            string[] names = { "Floors", "Gemstones", "Inscriptions", "Night vs. Light", "Route Planner" };
            string[] icons = { "floors", "gem", "tablet", "identity", "route" };
            for (int i = 0; i < names.Length; i++)
            {
                int captured = i;
                var button = Button("Tab " + names[i], overlay, "", 95 + i * 348, 216, 334, 64, () => Journal(captured));
                journalAnchors["tab:" + i] = (RectTransform)button.transform;
                Icon(button.transform,icons[i],24,16,32,i==tab?Heading:Secondary);
                var tabLabel=Text("Tab label",button.transform,names[i],68,0,252,64,26,false);
                tabLabel.fontStyle=i==tab?FontStyles.Bold:FontStyles.Normal;tabLabel.color=i==tab?TextColor:Secondary;
                AddTabCounter(button.transform,tabLabel,i);
                if (i == tab)
                {
                    button.image.color = Selected;button.GetComponent<Outline>().effectColor=Accent;
                    Panel("Selected tab",button.transform,22,60,290,3,Accent).raycastTarget=false;
                }
            }
            journalAnchors["close"] = (RectTransform)Button("Close journal", overlay, "Close  [J / Esc]", 1430, 50, 390, 65, () => { if (!GuideLocksJournal) Close(); }).transform;
            // Contextual lesson for the open tab (the existing Tutorial Log); closing it returns here.
            float lessonKey = KeyCap(overlay, "T", 1440, 136);
            Text("Journal lesson hint", overlay, "Lesson for this tab", 1440 + lessonKey + 10, 132, 330, 36, 21).color = Secondary;
            journalScroll = Scroll(overlay, 95, 304, 1730, 690, out RectTransform content);
            journalScroll.gameObject.AddComponent<JournalScrollInput>().Interrupted=InterruptJournalNavigation;
            journalScroll.verticalScrollbar.gameObject.AddComponent<JournalScrollInput>().Interrupted=InterruptJournalNavigation;
            switch (tab)
            {
                case 0: BuildFloors(content); Teach("floors"); break;
                case 1: BuildGemstones(content); Teach("gems"); break;
                case 2: BuildInscriptions(content); Teach("inscriptions"); break;
                case 3: BuildIdentities(content); Teach("identity"); break;
                case 4: BuildRoutePlanner(content);Teach("planner");break;
            }
            Teach("journal");
            if (session.Discoveries.Unseen.Any()) Teach("notifications");
            BuildScrollPills(95, 304, 1730, 690);
            RefreshDiscoveryCounters();
            var selectedTab=overlay.GetComponentsInChildren<Button>().First(b=>b.name=="Tab "+names[tab]);
            EventSystem.current?.SetSelectedGameObject(guideActive ? null : selectedTab.gameObject);
            ApplyGuideJournalLocks();
            if (tab == 0 && jumpTo > 0)
            {
                journalScroll.verticalNormalizedPosition=previousScroll;
                journalNavigation=StartCoroutine(Jump(jumpTo, content));
            }
            else if (journalScrollMemory.TryGetValue(tab, out Vector2 remembered))
            {
                // back where the player left this tab.
                Canvas.ForceUpdateCanvases();
                journalScroll.normalizedPosition = remembered;
            }
        }

        private IEnumerator Jump(int floor, RectTransform content)
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
            journalScroll.StopMovement();
            float top = (floor - 1) * FloorCardPitch+119-journalScroll.viewport.rect.height/2;
            float max = Mathf.Max(1, content.rect.height - journalScroll.viewport.rect.height);
            float start=journalScroll.verticalNormalizedPosition,target=1-Mathf.Clamp01(top/max);
            for(float elapsed=0;elapsed<.3f;elapsed+=Time.unscaledDeltaTime)
            {
                float eased=1-Mathf.Pow(1-Mathf.Clamp01(elapsed/.3f),3);
                journalScroll.verticalNormalizedPosition=Mathf.Lerp(start,target,eased);
                if(selectedEntryOutline!=null) selectedEntryOutline.effectColor=new Color(Accent.r,Accent.g,Accent.b,eased);
                yield return null;
            }
            journalScroll.verticalNormalizedPosition=target;
            if(selectedEntryOutline!=null) selectedEntryOutline.effectColor=Accent;
            journalNavigation=null;
        }

        public void InterruptJournalNavigation()
        {
            if(journalNavigation!=null) StopCoroutine(journalNavigation);
            journalNavigation=null;
            if(selectedEntryOutline!=null) selectedEntryOutline.effectColor=Accent;
        }

        private static readonly Color StatementStrike = new Color(1f, .62f, .74f, .92f);

        /// <summary>
        /// The card's background speaks for visitation alone: an unvisited floor keeps the neutral unknown panel even
        /// when its identity has been deduced (the floor circle, identity label and badges still show what is known).
        /// </summary>
        private KnowledgeState CardBackdrop(int floor) =>
            floor < 21 && !session.Knowledge.Visited.Contains(floor) ? KnowledgeState.Unknown : session.Knowledge.Identity(floor);

        private Color FloorColor(int floor)
        {
            switch (CardBackdrop(floor))
            {
                case KnowledgeState.ConfirmedLight: return new Color32(40, 38, 74, 255);
                case KnowledgeState.ConfirmedNight: return new Color32(36, 26, 82, 255);
                default: return Surface;
            }
        }

        private Button FloorCircle(Transform parent, int floor, float x, float y, float size = 60, bool detail = false)
        {
            var button = Button("Floor " + floor.ToString("00"), parent, floor.ToString("00"), x, y, size, size,
                () => { if (detail) FloorDetail(floor); else Journal(0, floor); }, true, size >= 80 ? 36 : 25);
            KnowledgeVisuals.FloorNode(button, FloorKnowledgeOf(floor), size);
            DirectReachBadge(button.transform, floor);
            return button;
        }

        /// <summary>Floors a discovered elevator connection leads to from the player's actual current floor.</summary>
        private bool DirectlyReachable(int floor) => session.CurrentFloor <= 20 && floor >= 1 && floor <= 21
            && System.Array.IndexOf(session.Knowledge.Outgoing(session.CurrentFloor), floor) >= 0;

        /// <summary>
        /// The same small white badge with dark-purple footprints at the top-left of every floor icon (all Journal tabs
        /// and the planner) that is directly reachable from the current floor. Rebuilt with the Journal, so it follows
        /// floor changes. It does not judge whether HP suffices.
        /// </summary>
        private void DirectReachBadge(Transform node, int floor)
        {
            if (!DirectlyReachable(floor)) return;
            var reach = Panel("Direct reach badge", node, -6, -6, 26, 26, Color.white);
            reach.sprite = Circle; reach.raycastTarget = false;
            var rim = reach.gameObject.AddComponent<Outline>(); rim.effectColor = new Color(0, 0, 0, .5f); rim.effectDistance = new Vector2(1, -1);
            Icon(reach.transform, "footprints", 4, 4, 18, DirectReachInk);
            reach.transform.SetAsLastSibling();
        }

        /// <summary>Only earned knowledge and progress the player has made styles a floor node.</summary>
        private FloorKnowledge FloorKnowledgeOf(int floor)
        {
            TowerFloor physical = floor <= 20 ? session.Tower.GetFloor(floor) : null;
            bool restored = physical != null && physical.Sanctuary != null && physical.Sanctuary.IsRestored;
            return KnowledgeVisuals.Of(session.Knowledge, floor, restored);
        }

        /// <summary>An undiscovered route slot styled exactly like a floor circle, showing "?" (not clickable).</summary>
        private void UnknownRouteCircle(Transform parent, float x, float y, float size)
        {
            KnowledgeVisuals.UnknownConnection(parent, x, y, size);
        }

        private string IdentityLabel(int floor) => floor == 21 ? "FINAL CHAMBER" : session.Knowledge.Identity(floor) == KnowledgeState.ConfirmedLight ? "LIGHT" : session.Knowledge.Identity(floor) == KnowledgeState.ConfirmedNight ? "NIGHT" : "? UNKNOWN";

        private void BuildFloors(RectTransform content)
        {
            content.sizeDelta = new Vector2(1708, 21 * FloorCardPitch);
            for (int floor = 1; floor <= 21; floor++)
            {
                int captured = floor;
                var card = FramedPanel("Floor card " + floor, content, 4, (floor - 1) * FloorCardPitch, 1692, 238, FloorColor(floor));
                journalAnchors["card:" + floor] = card.rectTransform;
                var connections = Rect("Connections area", card.transform, 560, 40, 650, 108);
                journalAnchors["conn:" + floor] = connections;
                KnowledgeVisuals.IdentityPanel(card, CardBackdrop(floor), floor == 21);
                if (floor == highlightedFloor)
                {
                    var outline = card.GetComponent<Outline>(); outline.effectColor = new Color(Accent.r,Accent.g,Accent.b,0); outline.effectDistance = new Vector2(2, -2);
                    selectedEntryOutline=outline;
                }
                KnowledgeState identity=session.Knowledge.Identity(floor);
                Color identityTint=floor==21?Heading:KnowledgeVisuals.TextOf(identity);
                if(floor==21 || identity!=KnowledgeState.Unknown)
                    Icon(card.transform,floor==21?"book":identity==KnowledgeState.ConfirmedLight?"sun":"moon",20,16,30,identityTint);
                else Text("Identity symbol",card.transform,"?",20,12,30,38,30,true,TextAlignmentOptions.Center).color=identityTint;
                var identityText=Text("Identity", card.transform, IdentityLabel(floor).Replace("? ",""), 65, 10, floor==21?270:180, 42, 26, true);
                identityText.color=identityTint;
                if(floor<21) MarkNew(identityText.rectTransform,new[]{$"i:{floor}"},identityText.GetPreferredValues(identityText.text).x+10,11,false);
                bool visited=session.Knowledge.Visited.Contains(floor);
                float visitX=floor==21?370:272;
                Panel("Status separator",card.transform,visitX-20,21,1,20,new Color(1,1,1,.2f)).raycastTarget=false;
                Icon(card.transform,"footprints",visitX,16,28,visited?TextColor:Secondary);
                Text("Visited", card.transform, visited?"VISITED":"UNVISITED", visitX+42, 10, 155, 42, 23).color=visited?TextColor:Secondary;
                int recent=recentIncoming.TryGetValue(floor,out int previous)?previous:0;
                int[] incoming = session.Knowledge.Incoming(floor).OrderBy(f=>f==recent?1:0).ToArray(), outgoing = session.Knowledge.Outgoing(floor);
                float incomingWidth=incoming.Length*58+Mathf.Max(0,incoming.Length-1)*6;
                for (int i = 0; i < incoming.Length; i++) MarkNewCircle(FloorCircle(card.transform, incoming[i], 720-incomingWidth+i*64, 61, 58), $"e:{incoming[i]}:{floor}");
                if(incoming.Length>0) Icon(card.transform, "arrow", 742, 70, 40, KnowledgeVisuals.Neutral);
                FloorCircle(card.transform, floor, 806, 48, 84, true);
                Icon(card.transform, "arrow", 914, 70, 40, KnowledgeVisuals.Neutral);
                for (int i = 0; i < outgoing.Length; i++)
                {
                    var outCircle = FloorCircle(card.transform, outgoing[i], 974 + i * 70, 61, 58);
                    journalAnchors[$"out:{floor}:{outgoing[i]}"] = (RectTransform)outCircle.transform;
                    MarkNewCircle(outCircle, $"e:{floor}:{outgoing[i]}");
                }
                // Unknown destinations sit inline as "?" circles: one while none are known, otherwise one per
                // remaining slot of the floor's three destinations.
                int unknownSlots=outgoing.Length==0?1:3-outgoing.Length;
                for(int i=0;i<unknownSlots;i++) UnknownRouteCircle(card.transform,974+(outgoing.Length+i)*70,61,58);
                Panel("Row rule", card.transform, 20, 148, 1652, 1, new Color(1,1,1,0.15f));
                // Gemstone | Chest | Elixir indicators (floors 01-20), then the two statements.
                float infoX = BuildResourceRow(card.transform, floor, 158, 68);
                if (floor <= 20) Panel("Divider", card.transform, infoX, 162, 1, 60, new Color(1,1,1,0.2f));
                float claimW = (1672 - (infoX + 20) - 16) / 2f, secondX = infoX + 20 + claimW + 16;
                if (floor == 21) Text("Final objective", card.transform, "Restore all six sanctuaries to awaken the Tower's Heart.", 34, 164, 1600, 58, 25);
                else if (session.Knowledge.Inscriptions.TryGetValue(floor, out InscriptionClaim[] claims))
                {
                    ClaimRow(card.transform, floor, claims[0], infoX + 20, 158, claimW, 72, false);
                    Panel("Claim divider", card.transform, secondX - 9, 164, 1, 56, new Color(1,1,1,0.16f));
                    ClaimRow(card.transform, floor, claims[1], secondX, 158, claimW, 72, false);
                }
                else
                {
                    Icon(card.transform,"book",infoX+28,182,24,Secondary);
                    Text("Unread first", card.transform, "Unread inscription", infoX+68, 169, claimW-60, 50, 25).color=Secondary;
                    Icon(card.transform,"book",secondX+18,182,24,Secondary);
                    Text("Unread second", card.transform, "Unread inscription", secondX+58, 169, claimW-60, 50, 25).color=Secondary;
                }
            }
        }

        /// <summary>
        /// the floor entry's resource row (Gemstone | Elixir | Chest, final order), in the same states, icons and
        /// colours as the elevator destination card (<see cref="ResourceStatus"/>). Returns the x where the
        /// statements begin. Floor 21 has no resources, so it shows none.
        /// </summary>
        private float BuildResourceRow(Transform card, int floor, float y, float height)
        {
            if (floor > 20) return 14;
            var identity = session.Knowledge.Identity(floor);
            var gem = ResourceStatus.GemOf(session, floor);
            string name = session.Knowledge.KnownGem(floor);
            bool named = name != null && gem != ResourceStatus.Gem.Unknown && gem != ResourceStatus.Gem.Absent;
            string gemCaption = named ? $"{name}\n<size=82%>{ResourceStatus.Label(gem)}</size>" : ResourceStatus.Label(gem);
            var gemPanel = ResourcePanel(card, "Gem status", "Known gemstone", "gem", gemCaption, ResourceStatus.Tint(gem, identity),
                gem == ResourceStatus.Gem.Unknown, gem == ResourceStatus.Gem.Absent, ResourceStatus.Glows(gem), gem == ResourceStatus.Gem.Absent, 14, y, 236, height);
            if (gem == ResourceStatus.Gem.Placed) { var rim = gemPanel.GetComponent<Outline>(); if (rim != null) { rim.effectColor = KnowledgeVisuals.RestoredGold; rim.effectDistance = new Vector2(1.5f, -1.5f); } }
            MarkNew(gemPanel.rectTransform, name != null ? new[] { $"g:{floor}", $"n:{floor}:{name}" } : new[] { $"g:{floor}" }, 236 - 56, -10);
            journalAnchors["gempanel:" + floor] = gemPanel.rectTransform;
            var chest = ResourceStatus.ChestOf(session, floor);
            var chestPanel = ResourcePanel(card, "Chest status", "Chest state", "chest", ResourceStatus.Label(chest), ResourceStatus.Tint(chest, identity),
                chest == ResourceStatus.Chest.Unknown, false, ResourceStatus.Glows(chest), chest == ResourceStatus.Chest.Opened, 428, y, 162, height);
            journalAnchors["chest:" + floor] = chestPanel.rectTransform;
            var elixir = ResourceStatus.ElixirOf(session, floor);
            var elixirPanel = ResourcePanel(card, "Elixir status", "Elixir state", "flask", ResourceStatus.Label(elixir), ResourceStatus.Tint(elixir, identity),
                elixir == ResourceStatus.Elixir.Unknown, false, ResourceStatus.Glows(elixir), elixir == ResourceStatus.Elixir.Used, 258, y, 162, height);
            journalAnchors["elixir:" + floor] = elixirPanel.rectTransform;
            return 598;
        }

        /// <summary>One resource indicator: the shared icon on the left, its bold status caption beside it.</summary>
        private Image ResourcePanel(Transform parent, string name, string captionName, string icon, string caption, Color tint,
            bool unknown, bool absent, bool glow, bool dim, float x, float y, float width, float height)
        {
            var background = FramedPanel(name, parent, x, y, width, height, Surface);
            const float size = 28;
            ResourceStatus.IconFor(background.transform, icon, unknown, absent, glow, tint, 12, (height - size) / 2, size);
            var label = Text(captionName, background.transform, caption, 50, 4, width - 56, height - 8, 21, false);
            label.fontStyle = FontStyles.Bold; label.lineSpacing = -14;
            label.color = ResourceStatus.Caption(tint, unknown, dim);
            return background;
        }

        /// <summary>
        /// One statement panel, sized to its text. The truth status (check, false badge or "?") sits inside the
        /// panel beside the first line; wrapped lines hang under the first line's text, not the mark. Source
        /// rows (Inscriptions tab) carry the floor circle outside on the left, tops aligned; floor-card rows
        /// carry the category icon there instead. <paramref name="maxHeight"/> caps the panel (0 = no cap).
        /// Returns the panel height.
        /// </summary>
        private float ClaimRow(Transform parent, int floor, InscriptionClaim claim, float x, float y, float width, float maxHeight, bool source)
        {
            const float padX = 12, padY = 10, status = 26, gap = 12, circle = 48;
            bool? verified = session.Knowledge.Verification(claim);
            float left = source ? circle + 12 : 36, rowWidth = width - left;
            var button = Button("Claim evidence", parent, "", x + left, y, rowWidth, 60, () => EvidenceDetail(floor, claim));
            var claimColors = button.colors;
            claimColors.highlightedColor = claimColors.selectedColor = new Color(1.25f, 1.25f, 1.35f, 2.4f);
            claimColors.pressedColor = new Color(.9f, .88f, 1f, 2f);
            button.colors = claimColors;

            float textX = padX + status + gap, textW = rowWidth - textX - padX;
            // The original wording, quoted: the Journal records what was claimed, not what is true.
            string quoted = InterfaceElements.Quote(claim.text);
            var statement = Text("Statement", button.transform, quoted, textX, padY, textW, 40, 24, false, TextAlignmentOptions.TopLeft);
            statement.textWrappingMode = TextWrappingModes.Normal;
            statement.fontStyle = FontStyles.Bold; // thick and readable; set before measuring
            float firstLine = statement.GetPreferredValues("Ag", textW, 0).y;
            float textH = Mathf.Max(firstLine, statement.GetPreferredValues(quoted, textW, 0).y);
            if (maxHeight > 0 && textH > maxHeight - 2 * padY) { textH = maxHeight - 2 * padY; statement.overflowMode = TextOverflowModes.Ellipsis; }
            statement.rectTransform.sizeDelta = new Vector2(textW, textH);
            // no strikethrough; the quotes, the rose cross and the row colours carry the false status.
            float height = textH + 2 * padY;
            button.image.rectTransform.sizeDelta = new Vector2(rowWidth, height);
            TruthRowStyle(button.image, verified);
            float markY = padY + (firstLine - status) / 2;
            TruthStatus(button.transform, verified, padX, markY, status);

            if (source) FloorCircle(parent, floor, x, y, circle);
            else Icon(parent, CategoryIcon(claim.Category), x + 1, y + markY + 1, 24, Secondary);
            int index = session.Knowledge.Inscriptions.TryGetValue(floor, out var floorClaims) ? System.Array.IndexOf(floorClaims, claim) : -1;
            if (source) { journalAnchors[$"claim:{floor}:{index}"] = button.image.rectTransform; journalAnchors["fact:" + claim.fact] = button.image.rectTransform; }
            MarkNew(button.image.rectTransform, new[] { $"ins:{floor}", $"v:{floor}:{index}" }, rowWidth - 56, -10);
            return height;
        }

        private void EvidenceDetail(int floor, InscriptionClaim claim)
        {
            EarnedFact evidence = session.Knowledge.Evidence(claim.fact);
            highlightedFloor = floor;
            Open("evidence"); Header("Inscription evidence", $"Floor {floor:00}: {InterfaceElements.Quote(claim.text)}");
            Text("Evidence", overlay, evidence == null ? "Unverified claim. No earned evidence establishes its truth yet." : evidence.kind + ": " + evidence.reason, 150, 280, 1620, 470, 30);
            Button("Back", overlay, "Back to Journal", 100, 930, 450, 65, () => Journal(journalTab, floor));
            FocusFirst();
        }

        private void BuildGemstones(RectTransform content)
        {
            // one centred, vertically stacked column: the unknown-gemstone floors (heading, then their
            // circles on a row of their own), then a content-hugging list of the gemstones.
            const float contentWidth = 1708;
            float y = 6;
            int[] unresolved=Enumerable.Range(1,20).Where(f=>session.Knowledge.Value($"g:{f}")==true && session.Knowledge.KnownGem(f)==null).ToArray();
            if(unresolved.Length>0)
            {
                const string title = "Floors with Unknown Gemstones";
                var heading=Text("Unresolved gemstone locations",content,title,0,y,710,64,29,true);
                float headingWidth=Mathf.Ceil(heading.GetPreferredValues(title).x)+4, group=34+20+headingWidth;
                float hx=(contentWidth-group)/2;
                Icon(content,"gem",hx,y+14,34,Accent);
                heading.rectTransform.anchoredPosition=new Vector2(hx+54,-y);heading.rectTransform.sizeDelta=new Vector2(headingWidth,64);
                const float circle = 60, spacing = 16;
                float row=unresolved.Length*circle+(unresolved.Length-1)*spacing, cx=(contentWidth-row)/2;
                for(int i=0;i<unresolved.Length;i++) MarkNewCircle(FloorCircle(content,unresolved[i],cx+i*(circle+spacing),y+84,circle),$"g:{unresolved[i]}");
                y+=84+circle+40;
            }
            // One row per gemstone: Gemstone | Floor | Status. Every row has the width of the widest possible content
            // (longest name with room for its NEW badge, the floor circle, the longer status), so a status change never
            // resizes the list; the list is centred and the headings share the columns' exact positions.
            const float nameX = 76, newRoom = 84, columnGap = 44, floorWidth = 60, markWidth = 48, padRight = 28;
            var probe = Text("Gem measure", content, "", -4000, 0, 800, 60, 29, true);
            float nameWidth = KnowledgeDatabase.GemNames.Max(n => probe.GetPreferredValues(n).x) + newRoom;
            probe.fontSize = 25; probe.fontStyle = FontStyles.Normal;
            var statusFont = Text("Status measure", content, "", -4000, 0, 400, 60, 25);
            float statusWidth = new[] { "Collected", "Not collected" }.Max(s => statusFont.GetPreferredValues(s).x) + 6;
            Destroy(probe.gameObject); Destroy(statusFont.gameObject);
            float floorX = nameX + nameWidth + columnGap, statusX = floorX + floorWidth + columnGap;
            float rowWidth = Mathf.Ceil(statusX + markWidth + statusWidth + padRight);
            float rowX = Mathf.Round((contentWidth - rowWidth) / 2);
            GemListWidth = rowWidth;
            Text("Gemstone column", content, "Gemstone", rowX + nameX, y, nameWidth, 36, 22).color = Secondary;
            Text("Floor column", content, "Floor", rowX + floorX - 20, y, floorWidth + 40, 36, 22, false, TextAlignmentOptions.Center).color = Secondary;
            Text("Status column", content, "Status", rowX + statusX, y, markWidth + statusWidth, 36, 22).color = Secondary;
            y += 44;
            foreach (string name in KnowledgeDatabase.GemNames)
            {
                int knownFloor = Enumerable.Range(1,20).FirstOrDefault(f => session.Knowledge.Value($"n:{f}:{name}") == true);
                TowerFloor physical = knownFloor > 0 ? session.Tower.GetFloor(knownFloor) : null;
                bool acquired = physical != null && physical.Chest.Contents != null && physical.Chest.Contents.IsCollected;
                bool restored = physical != null && physical.Sanctuary != null && physical.Sanctuary.IsRestored;
                var row = FramedPanel("Gemstone " + name, content, rowX, y, rowWidth, 72, new Color32(34, 28, 74, 255));
                journalAnchors["gem:" + name] = row.rectTransform;
                var nameText = Text("Name", row.transform, name, nameX, 6, nameWidth, 60, 29, true);
                // Shared gemstone states: restored gold, located white, location unknown slate.
                var gemState = knownFloor == 0 ? KnowledgeVisuals.GemState.Unverified : restored ? KnowledgeVisuals.GemState.Restored : KnowledgeVisuals.GemState.Specific;
                KnowledgeVisuals.GemStatus(row, nameText, gemState, 24, statusX, 20, 32);
                if (gemState == KnowledgeVisuals.GemState.Unverified) nameText.color = new Color32(214, 214, 222, 255);
                if (knownFloor > 0) MarkNew(row.rectTransform, new[] { $"n:{knownFloor}:{name}" }, nameX + nameText.GetPreferredValues(name).x + 14, 26);
                if (knownFloor > 0) FloorCircle(row.transform, knownFloor, floorX, 6, floorWidth);
                else Text("Unknown location", row.transform, "—", floorX - 20, 6, floorWidth + 40, 60, 28, false, TextAlignmentOptions.Center).color = Secondary;
                // The status word adds only what the icons cannot show: whether a located gem is in hand.
                string status = knownFloor == 0 ? "" : restored ? "" : acquired ? "Collected" : "Not collected";
                if (status.Length > 0) Text("Status", row.transform, status, statusX + markWidth, 6, statusWidth, 60, 25).color = TextColor;
                y += 84;
            }
            content.sizeDelta = new Vector2(contentWidth, y + 20);
        }
        /// <summary>Checks: the Gemstones list's fixed row width.</summary>
        public float GemListWidth { get; private set; }

        private void BuildInscriptions(RectTransform content)
        {
            string[] categories = { "Gem Presence", "Gem Location", "Routes", "Truth vs. Lies" };
            float maxY = 120;
            for (int i = 0; i < 4; i++)
            {
                float x = 5 + i * 427;
                Icon(content,i==2?"arrow":i==3?"book":"gem",x+8,17,28,Accent);
                Text("Category", content, categories[i], x + 50, 0, 355, 64, 28, true);
                Panel("Column rule", content, x + 8, 75, 400, 1, Accent);
                float y = 92;
                // Each column stacks its own compact panels with one fixed gap, whatever their heights.
                foreach (var source in session.Knowledge.Inscriptions.OrderBy(e => e.Key))
                foreach (var claim in source.Value.Where(c => c.Category == categories[i]))
                {
                    float height = Mathf.Max(48, ClaimRow(content, source.Key, claim, x + 4, y, 405, 0, true));
                    y += height + 12;
                }
                if (y == 92) Text("No read claims", content, "No inscriptions read in this category.", x + 15, y, 370, 110, 25);
                maxY = Mathf.Max(maxY, y + 50);
            }
            content.sizeDelta = new Vector2(1708, maxY);
        }

        private float TextHeight(string text, float width, float size)
        {
            var probe = Text("Measure", overlay, text, -3000, 0, width, 400, size);
            float height = probe.GetPreferredValues(text, width, 0).y;
            Destroy(probe.gameObject);
            return height;
        }

        private void BuildIdentities(RectTransform content)
        {
            string[] names = { "Night", "Unverified", "Light" };
            KnowledgeState[] states = { KnowledgeState.ConfirmedNight, KnowledgeState.Unknown, KnowledgeState.ConfirmedLight };
            var groups = new Image[3]; float groupHeight = 0;
            for (int i = 0; i < 3; i++)
            {
                float x = 15 + i * 565;
                var area = FramedPanel("Identity group", content, x, 10, 540, 620, Surface);
                journalAnchors["group:" + i] = area.rectTransform;
                KnowledgeVisuals.IdentityPanel(area, states[i]);
                Color tint = KnowledgeVisuals.TextOf(states[i]);
                if(i!=1) Icon(area.transform,i==0?"moon":"sun",28,37,38,KnowledgeVisuals.BorderOf(states[i]));
                else Text("Unknown identity icon",area.transform,"?",28,25,38,65,38,true,TextAlignmentOptions.Center).color=tint;
                Text("Group", area.transform, names[i], 86, 25, 420, 65, 38, true).color=tint;
                // visitation is shown apart from identity. Each group lists its visited floors, then its
                // unvisited ones, under a readable VISITED / UNVISITED label; unvisited tiles use the neutral backdrop
                // while every floor circle keeps its identity colours.
                var members = Enumerable.Range(1, 20).Where(f => session.Knowledge.Identity(f) == states[i]).ToList();
                float y = 104;
                foreach (bool visitedSection in new[] { true, false })
                {
                    var floors = members.Where(f => session.Knowledge.Visited.Contains(f) == visitedSection).ToList();
                    if (floors.Count == 0) continue;
                    Icon(area.transform, "footprints", 30, y + 4, 24, visitedSection ? TextColor : Secondary);
                    var label = Text("Visitation label", area.transform, $"{(visitedSection ? "VISITED" : "UNVISITED")}  ·  {floors.Count}", 64, y, 400, 32, 20, false);
                    label.fontStyle = FontStyles.Bold; label.characterSpacing = 3;
                    label.color = visitedSection ? TextColor : new Color(Secondary.r, Secondary.g, Secondary.b, .85f);
                    y += 40;
                    for (int slot = 0; slot < floors.Count; slot++)
                    {
                        int f = floors[slot];
                        float tx = 25 + slot % 5 * 100, ty = y + slot / 5 * 96;
                        IdentityTile(area.transform, f, states[i], visitedSection, tx, ty);
                        var circle = FloorCircle(area.transform, f, tx + 9, ty + 9, 66);
                        if (i != 1) MarkNewCircle(circle, $"i:{f}");
                    }
                    y += Mathf.CeilToInt(floors.Count / 5f) * 96 + 14;
                }
                groupHeight = Mathf.Max(groupHeight, y + 10);
                groups[i] = area;
            }
            foreach (var g in groups) g.rectTransform.sizeDelta = new Vector2(540, Mathf.Max(620, groupHeight));
            content.sizeDelta = new Vector2(1708, Mathf.Max(620, groupHeight) + 40);
        }

        /// <summary>The tile behind a floor in the Night vs. Light tab: identity-tinted once visited, neutral before.</summary>
        private void IdentityTile(Transform parent, int floor, KnowledgeState identity, bool visited, float x, float y)
        {
            Color color = !visited ? KnowledgeVisuals.Slate
                : identity == KnowledgeState.Unknown ? Color.Lerp(KnowledgeVisuals.UnknownFill, KnowledgeVisuals.Base, .25f)
                : Color.Lerp(KnowledgeVisuals.Fill(identity), KnowledgeVisuals.Base, .45f);
            var tile = FramedPanel((visited ? "Visited entry " : "Unvisited entry ") + floor.ToString("00"), parent, x, y, 84, 84, color);
            tile.raycastTarget = false;
            var rim = tile.GetComponent<Outline>();
            if (rim != null)
            {
                Color edge = !visited ? KnowledgeVisuals.UnknownBorder : identity == KnowledgeState.Unknown ? Accent : KnowledgeVisuals.BorderOf(identity);
                rim.effectColor = new Color(edge.r, edge.g, edge.b, visited ? .75f : .45f);
            }
        }

        private void FloorDetail(int floor)
        {
            highlightedFloor = floor;
            Open("detail"); Header($"Floor {floor:00} · {IdentityLabel(floor)}", "Earned evidence and personal notes");
            Scroll(overlay, 95, 225, 1730, 390, out RectTransform content);
            string evidence = string.Join("\n\n", session.Knowledge.Facts.Where(e => e.Key == $"i:{floor}" || e.Key == $"g:{floor}" || e.Key.StartsWith($"n:{floor}:") && e.Value.value).Select(e => $"{(e.Key.StartsWith("i:") ? "Floor identity: " + (e.Value.value ? "Light" : "Night") : e.Key.StartsWith("g:") ? "Original gemstone presence: " + (e.Value.value ? "Present" : "Absent") : "Gemstone: " + e.Key.Split(':')[2])}\n{e.Value.kind}: {e.Value.reason}"));
            if (evidence.Length == 0) evidence = "No evidence has established this floor's identity or gemstone presence.";
            var body = Text("Evidence", content, evidence, 10, 0, 1630, 1000, 27, false, TextAlignmentOptions.TopLeft);
            float height = body.GetPreferredValues(evidence, 1630, 0).y + 30;
            body.rectTransform.sizeDelta = new Vector2(1630, height); content.sizeDelta = new Vector2(1708, height);
            Text("Notes title", overlay, "Your notes", 100, 665, 500, 50, 30, true);
            var inputBackground = Panel("Notes input", overlay, 100, 730, 1710, 150, Surface);
            var input = inputBackground.gameObject.AddComponent<TMP_InputField>();
            var viewport = Rect("Text area", inputBackground.transform, 20, 12, 1670, 126); viewport.gameObject.AddComponent<RectMask2D>();
            var value = Text("Notes", viewport, session.Knowledge.Notes.TryGetValue(floor, out string note) ? note : "", 0, 0, 1670, 126, 27, false, TextAlignmentOptions.TopLeft);
            input.textViewport = viewport; input.textComponent = value;
            input.lineType = TMP_InputField.LineType.MultiLineNewline; input.characterLimit = 2000;
            input.text = note ?? "";
            input.onValueChanged.AddListener(v => session.Knowledge.Notes[floor] = v);
            Button("Back", overlay, "Back to Floors", 100, 940, 400, 65, () => Journal(0, floor));
            FocusFirst();
        }

        public void TeachEncounter(Interactable target)
        {
            if (target is ElixirStand) Teach("elixir");
            else if (target is TreasureChest) Teach("chest");
            else if (target is InscriptionTablet) Teach("inscription");
            else if (target is ElevatorButton) Teach("elevator");
            else if (target is Sanctuary) Teach("sanctuary");
        }

        public void Teach(string topic)
        {
            if (!session.HasStarted || Tutorial(topic) == null || !taught.Add(topic)) return;
            tutorialHistory.Insert(0,topic);
            // no contextual pop-ups. Lessons are only recorded for the Tutorial Log [T] (and the object's
            // own lesson when you look at it and press T); the guided tutorial does the teaching.
        }

        /// <summary>Compact top-centre HUD shortcut: keycap plus label, sized to its content (48 high).</summary>
        /// <summary>shared top margin of HP, the centre header and Objectives; header width = tutorial panel.</summary>
        public const float HudTopMargin = 28f, HudSideMargin = 38f;
        public static float TopHeaderWidth => GuideWidthPublic;
        public const float ShortcutGap = 16f;
        private UnityEngine.Rect topHeaderRect;
        public UnityEngine.Rect TopHeaderRect => topHeaderRect;
        /// <summary>
        /// the one shared reference for top-centre popups (notices and the tutorial panel): the measured
        /// span of [Esc Pause] [T Tutorial Log] [G Action Log], gaps included, in design units (y down). The popups live
        /// in the same design canvas as the shortcuts, so the edges stay aligned at any resolution, aspect or UI scale.
        /// </summary>
        public UnityEngine.Rect TopRow => topHeaderRect.width > 0 ? topHeaderRect
            : new UnityEngine.Rect(960 - TopHeaderWidth / 2, HudTopMargin, TopHeaderWidth, 48);

        private RectTransform HudShortcut(string name,string key,string label,UnityEngine.Events.UnityAction action,string icon=null)
        {
            var button=Button(name,hud,"",0,44,200,48,action);
            float keyWidth=KeyCap(button.transform,key,16,10);
            float iconWidth=0;
            if(icon!=null) {Icon(button.transform,icon,16+keyWidth+10,10,28,Secondary);iconWidth=36;}
            var caption=Text(name+" label",button.transform,label,16+keyWidth+12+iconWidth,7,240,34,20,true);
            caption.color=Secondary;caption.textWrappingMode=TextWrappingModes.NoWrap;
            float width=16+keyWidth+12+iconWidth+caption.GetPreferredValues(label).x+20;
            caption.rectTransform.sizeDelta=new Vector2(width-(16+keyWidth+12+iconWidth),34);
            var rect=(RectTransform)button.transform;
            rect.sizeDelta=new Vector2(width,48);
            return rect;
        }

        /// <summary>Outlined keyboard keycap; returns its width.</summary>
        private float KeyCap(Transform parent, string key, float x, float y, float height = 28)
        {
            var probe = Text("Keycap probe", parent, key, 0, 0, 200, height, 17, false);
            probe.fontStyle = FontStyles.Bold;
            float width = Mathf.Max(height, probe.GetPreferredValues(key).x + 16);
            Destroy(probe.gameObject);
            var cap = FramedPanel("Keycap " + key, parent, x, y, width, height, Surface);
            KeyPressFeedback.Bind(cap, key);
            cap.raycastTarget = false;
            var rim = cap.GetComponent<FrameBorder>(); rim.effectColor = Accent; rim.effectDistance = new Vector2(1.5f, -1.5f);
            Text("Key", cap.transform, key, 0, 0, width, height, 17, false, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
            return width;
        }

        private static string TutorialIcon(string topic)
        {
            switch (topic)
            {
                case "start": return "footprints";
                case "inscription": return "tablet";
                case "elixir": case "pickup": return "flask";
                case "throw": return "throw";
                case "chest": case "gem": return "gem";
                case "sanctuary": return "sun";
                case "elevator": return "elevator";
                case "deduction": return "identity";
                case "planner": case "backward": case "occurrences": return "route";
                case "journal": case "notifications": return "book";
                case "actionlog": return "scroll";
                case "reset": return "flag";
                case "inscriptions": return "tablet";
                case "floors": return "floors";
                case "gems": return "gem";
                case "identity": return "identity";
                default: return "book";
            }
        }

        /// <summary>Tutorial topic for the targeted object (chest, inscription, elixir), or null for none.</summary>
        public static string ContextTutorial(Interactable target, PlayerInteractor player)
        {
            if (target is TreasureChest) return "chest";
            if (target is InscriptionTablet) return "inscription";
            if (target is ElixirStand stand)
                return player != null && player.ElixirTargeting != null && player.ElixirTargeting.IsHolding && player.ElixirTargeting.HeldFrom == stand ? "pickup" : "elixir";
            return null;
        }

        /// <summary>
        /// Opens the Tutorial Log. With a topic it shows that guidance directly (recording it as encountered);
        /// closing returns to play without performing the object's interaction.
        /// </summary>
        public void TutorialLog(string topic)
        {
            var information = topic != null ? Tutorial(topic) : null;
            if (information == null) { TutorialLog(); return; }
            if (taught.Add(topic)) tutorialHistory.Insert(0, topic);
            // an in-context lesson is a focused, centred popup over the dimmed, blurred game (the
            // pause / confirmation card style) with only that topic's teaching text, not the whole log window.
            Open("tutorialLog", false); tutorialLogGeneral = false;
            const float pad = 44, iconSize = 40, iconGap = 18, maxText = 980, buttonH = 58, buttonGap = 16;
            var title = Text("Tutorial title", overlay, information.Item1, 0, 0, maxText, 50, 36, true);
            title.textWrappingMode = TextWrappingModes.NoWrap;
            var text = Text("Tutorial text", overlay, information.Item2, 0, 0, maxText, 10, 27);
            text.lineSpacing = 8; text.color = TextColor;
            float titleW = Mathf.Ceil(title.GetPreferredValues(information.Item1).x) + 2;
            float textW = Mathf.Min(maxText, Mathf.Ceil(text.GetPreferredValues(information.Item2, maxText, 0).x) + 2);
            float textH = Mathf.Ceil(text.GetPreferredValues(information.Item2, textW, 0).y) + 2;
            float allW = 260, closeW = 300, buttonsW = allW + buttonGap + closeW;
            float contentW = Mathf.Max(iconSize + iconGap + titleW, Mathf.Max(textW, buttonsW));
            float width = contentW + 2 * pad, height = pad + 50 + 18 + textH + 34 + buttonH + pad;
            var card = ModalCard("Tutorial entry " + topic, width, height);
            var cardShadow = overlay.Find("Tutorial entry " + topic + " shadow"); if (cardShadow != null) cardShadow.name = "Tutorial popup shadow";
            var rim = card.GetComponent<FrameBorder>(); if (rim != null) rim.effectColor = Accent;
            float left = (1920 - width) / 2, top = (1080 - height) / 2;
            var icon = Rect("Tutorial icon", overlay, left + pad, top + pad + 5, iconSize, iconSize);
            Icon(icon, TutorialIcon(topic), 0, 0, iconSize, Accent);
            title.rectTransform.anchoredPosition = new Vector2(left + pad + iconSize + iconGap, -(top + pad)); title.rectTransform.sizeDelta = new Vector2(titleW, 50);
            text.rectTransform.anchoredPosition = new Vector2(left + pad, -(top + pad + 50 + 18)); text.rectTransform.sizeDelta = new Vector2(textW, textH);
            foreach (var g in new Component[] { icon, title, text }) if (g != null) g.transform.SetAsLastSibling();
            float bx = left + (width - buttonsW) / 2, by = top + height - pad - buttonH;
            Button("All tutorials", overlay, "All Tutorials", bx, by, allW, buttonH, () => TutorialLog(), false, 22);
            tutorialLogClose = Button("Close tutorial log", overlay, "Close  [T / Esc]", bx + allW + buttonGap, by, closeW, buttonH, Close, false, 22);
            FocusFirst(); if (guideActive) EventSystem.current?.SetSelectedGameObject(null);
        }

        public void TutorialLog()
        {
            Open("tutorialLog"); tutorialLogGeneral = true;
            Header("Tutorials","A quick reference for your journey.");
            tutorialLogClose=Button("Close tutorial log",overlay,"Close  [T / Esc]",1430,50,390,65,Close);
            Button("Replay introduction",overlay,"Replay Introduction",1430,216,390,58,ReplayIntroduction);
            Scroll(overlay,95,304,1730,690,out RectTransform content);
            float y=4;
            // alphabetical (A–Z) by heading; the Action Log stays chronological.
            foreach(string topic in tutorialHistory.OrderBy(t=>TutorialHeading(t),System.StringComparer.OrdinalIgnoreCase))
            {
                // compact reference rows (topic icon, title, the concise lines).
                var information=Tutorial(topic);
                float height=Mathf.Max(112,64+TextHeight(information.Item2,1540,25));
                var row=FramedPanel("Tutorial entry "+topic,content,4,y,1688,height,Surface);
                Icon(row.transform,TutorialIcon(topic),24,20,32,Accent);
                Text("Tutorial title",row.transform,information.Item1,76,10,1560,42,28,true);
                var lines=Text("Tutorial text",row.transform,information.Item2,76,54,1580,height-62,25);lines.lineSpacing=4;
                y+=height+12;
            }
            if(tutorialHistory.Count==0)
                Text("No tutorials encountered",content,"Guidance will appear here as you explore.",24,32,1500,80,30);
            content.sizeDelta=new Vector2(1708,Mathf.Max(150,y+12));
            FocusFirst(); if (guideActive) EventSystem.current?.SetSelectedGameObject(null);
        }

        /// <summary>A Tutorial Log entry's heading as plain text (rich-text tags removed), for sorting.</summary>
        private string TutorialHeading(string topic) => System.Text.RegularExpressions.Regex.Replace(Tutorial(topic).Item1 ?? "", "<[^>]*>", "").Trim();

        // Rich-text accents for tutorials: keys in sky blue, Light in gold, Night in violet,
        // Vitality in rose and safety/checkpoints in mint. Hints stay short, one idea per line.
        private static string K(string key) => $"<b><color=#A8DCFF>{key}</color></b>";
        /// <summary>a hold action as one key token, "HOLD E" / "HOLD Left-click".</summary>
        private static string HK(string key) => $"<b><color=#A8DCFF><size=82%>HOLD</size> {key}</color></b>";
        private const string LightWord = "<color=#FFDF9C>Light</color>", NightWord = "<color=#C9B6FF>Night</color>";
        private static string V(string text) => $"<color=#F2A6E6>{text}</color>";
        private static string Safe(string text) => $"<color=#9EF0C6>{text}</color>";

        private Tuple<string,string> Tutorial(string topic)
        {
            switch (topic)
            {
                // concise lessons in the finalized guided tutorial's terms and controls.
                case "start": return Tuple.Create("Your goal", $"Escape the tower by reaching its deepest floor\u2014{B("Floor 21")}\nRestore all six sanctuaries to awaken the {B("Tower\u2019s Heart")}: find the {B("six gemstones")} and place each in its {B("sanctuary")}\nLook around with the mouse · walk {K("W")}{K("A")}{K("S")}{K("D")} · sprint {K("Shift")} · {K("J")} Journal · {K("T")} Tutorials · {K("G")} Actions · {K("R")} Route Plan · {K("Esc")} pause");
                case "inscription": return Tuple.Create("Inscriptions", $"Each floor has {B("two inscriptions")} that offer clues · {K("E")} to read or reopen, {K("E")} or {K("Esc")} to close\nEither {B("both are true")} or {B("both are false")}: if one is false, so is the other\n{NightWord} floors always lie · {LightWord} floors always tell the truth");
                case "elixir": return Tuple.Create("The elixir", $"Drinking the elixir reveals whether this floor's inscriptions are true or false\nIt {B("poisons")} you ({V($"-{session.Rules.poisonDamage} HP")}): they are false · it {B("heals")} you ({V($"+{session.Rules.restorativeHealing} HP")}): they are true\n{K("F")} picks it up · {HK("E")} to drink · each floor has one elixir");
                case "pickup": return Tuple.Create("Holding the elixir", $"{K("F")} at its stand returns it unused · {HK("E")} to drink\nOr look at the {B("Wisdom Veil")} directly above or below and {HK("Left-click")} to throw it, testing a claim without drinking\nThe elixir stays on its own floor");
                case "throw": return Tuple.Create("Wisdom Veils", $"While holding the elixir, look at the glowing {B("Wisdom Veil")} directly above or below until it is targeted\n{HK("Left-click")} to throw · {K("Right-click")} cancels aiming · letting go early cancels the throw\nBreaking it shows whether that floor has a {B("sanctuary")}; the elixir is used up");
                case "chest": return Tuple.Create("Chests", $"Each floor has a {B("chest")} that may contain a {B("gemstone")} · {K("E")} to open\nYour {B("gemstone trackers")} (top right and Journal) update with what you find\n{K("E")} again to collect a gemstone");
                case "gem": return Tuple.Create("Gemstones", $"Every floor with a gemstone has a {B("sanctuary")}\nFollow the light to it and {K("E")} to place the gemstone\nGemstones stay on their own floor");
                case "sanctuary": return Tuple.Create("Sanctuaries", $"{B("Sanctuaries")} restore HP, not lives · you have {B("three lives")}\nAt 0 HP, you lose one life and return to your checkpoint with full HP; your discoveries remain\nWithout a checkpoint, even your first fall ends the journey · {HK("E")} or {K("E")} at a restored sanctuary sets it as your checkpoint");
                case "elevator": return Tuple.Create("Elevators", $"Each floor's elevator leads to {B("three specific floors")} · {HK("E")} on a destination\nEach elevator ride reduces your {B($"current HP by {session.Rules.travelCost}.")} Plan your routes wisely\nA ride that empties your HP uses one life; if you have lives and a checkpoint, you return with full HP");
                case "deduction": return Tuple.Create("Deductions", $"Evidence about one inscription settles its partner: both are true or both are false\nThat proves the floor {NightWord} or {LightWord} · press {K("J")} and select a claim to see why");
                case "reset": return Tuple.Create("Checkpoints", $"Only {B("restored sanctuaries")} are checkpoints: restoring one, or resting at one, sets it\nAt 0 HP you lose one of your {B("three lives")} and return with full HP; you may return only twice\nManually restarting also consumes one life ({session.RemainingLives} {(session.RemainingLives == 1 ? "remains" : "remain")}) · without a checkpoint, your first fall ends the journey\nYour discoveries remain; chests, elixirs and unplaced gemstones return to checkpoint state");
                case "planner": return Tuple.Create("Route Planner", $"Plan {B("routes")} forwards or backwards: select a floor to begin, then {K("Left-click")} floors to expand or collapse their connections\n{K("Right-click")} a floor: {B("Set as Start")}, then {B("Set as Destination")} · the summary totals the HP cost\n{K("R")} shows or hides the planned route during gameplay · Fullscreen enlarges the graph · Clear empties the plan");
                case "backward": return Tuple.Create("Planning backward", $"Floors on the left lead to the floor on their right\nStart from where you want to go and expand leftward to find a way there\nElevators only travel left to right along each line");
                case "occurrences": return Tuple.Create("Repeated floors", $"The same floor can appear in several branches\nSmall numbered badges tell its occurrences apart; it is still one floor");
                case "journal": return Tuple.Create("The Journal", $"Your {B("Journal")} {K("J")} remembers everything you discover, including every route\nSelect any connected floor to view its details\nIn the Journal, press {K("T")} for the lesson on the open tab");
                case "notifications": return Tuple.Create("New discoveries", $"The Journal icon glows while discoveries are unseen\nTab counters and NEW labels mark what is new · seeing it once clears it");
                case "inscriptions": return Tuple.Create("Inscriptions tab", $"Every inscription you have read, beside the floor that made it\n? unverified · check true · cross false\nBoth inscriptions of a floor are true ({LightWord}) or both are false ({NightWord})");
                case "floors": return Tuple.Create("Floors tab", $"Colour shows identity: {NightWord} violet · {LightWord} gold · grey unknown\nOutline: dashed sanctuary unknown · solid none · faceted present · gold diamond restored\nBeside it: gemstone and elixir indicators (bright available · dim used) · left: floors leading here · right: destinations\nWhite footprints badge: a discovered elevator from your current floor leads there directly");
                case "gems": return Tuple.Create("Gemstones tab", $"Your {B("gemstone trackers")}: each gemstone's floor and status\nGrey unknown · white located · gold restored");
                case "identity": return Tuple.Create("Night vs. Light", $"{NightWord} floors always lie · {LightWord} floors always tell the truth\nFloors are sorted by proven identity; unverified means not yet proven");
                case "actionlog": return Tuple.Create("Actions", $"{K("G")} lists your meaningful actions, newest first: rides, elixirs, chests, gemstones, sanctuaries and checkpoints\nIt is kept when you return to a checkpoint");
                default: return null;
            }
        }

        public void Notify(string title, string body, string kind)
        {
            if((activeNotice.title==title && activeNotice.body==body && activeNotice.kind==kind) ||
                notices.Any(n=>n.title==title && n.body==body && n.kind==kind)) return;
            // Duplicate evidence propagation is grouped into one pending journal notification.
            if (kind == "deduction" && (activeNotice.kind == kind || notices.Any(n => n.kind == kind))) return;
            notices.Enqueue(new Notice { title = title, body = body, kind = kind });
        }

        public void ClearNotifications()
        {
            notices.Clear();
            activeNotice=default;
            noticeGroup=null;
            ReleaseTransient("notice");
            Clear(notifications);
        }

        private void UpdateNotices()
        {
            if (IsModal || session.Cinematic) { notifications.gameObject.SetActive(false); return; }
            notifications.gameObject.SetActive(true);
            // ordinary notices wait (queued, timers paused) while a floor identity reveal plays.
            if (IdentityRevealActive || (noticeGroup == null && IdentityRevealPending)) return;
            if (noticeGroup == null && notices.Count > 0)
            {
                activeNotice = notices.Dequeue();
                var panel = NoticePanel(activeNotice.title, activeNotice.body, activeNotice.kind);
                noticeGroup = panel.gameObject.AddComponent<CanvasGroup>(); noticeGroup.alpha = 0;
                noticeTime = 0;
            }
            if (noticeGroup == null) { ReleaseTransient("notice"); return; }
            noticeTime += Time.unscaledDeltaTime;
            const float duration=5;
            noticeGroup.alpha = Mathf.Min(Mathf.Clamp01(noticeTime / .25f), Mathf.Clamp01(duration-noticeTime));
            // stays clear of the guide panel, an open inscription and the identity reveal.
            var noticeRect = (RectTransform)noticeGroup.transform;
            float noticeTop = TransientTop("notice", noticeRect.sizeDelta.x, noticeRect.sizeDelta.y, 30, noticeRect.anchoredPosition.x);
            float shown = -noticeRect.anchoredPosition.y;
            noticeRect.anchoredPosition = new Vector2(noticeRect.anchoredPosition.x, -(noticeTime < .05f ? noticeTop : Mathf.Lerp(shown, noticeTop, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 12f))));
            if (noticeTime >= duration) { Destroy(noticeGroup.gameObject); noticeGroup = null; activeNotice = default; ReleaseTransient("notice"); }
        }

        // Shared top-centre notification layout: the panel hugs its text with equal top and bottom padding,
        // the icon sits on the first line (so single-line notices are centred as a whole), and long text wraps
        // within a width that stays clear of the Vitality and Sanctuaries panels.
        // the same panel as the interaction prompt (gradient rounded sprite, faint lavender edge,
        // 26 px bold title, 22 px secondary detail, 18/14 padding), hugging its content up to NoticeWidth.
        public const float NoticeWidth = 940, NoticePadX = 18, NoticePadY = 14, NoticeIcon = 30, NoticeIconGap = 14, NoticeLineGap = 4;

        public static Image PromptStylePanel(string name, Transform parent, float x, float y, float w, float h)
        {
            var panel = Panel(name, parent, x, y, w, h, Color.white);
            panel.sprite = InteractionPromptUI.PanelSprite; panel.type = Image.Type.Sliced; panel.raycastTarget = false;
            var edge = panel.gameObject.AddComponent<FrameBorder>(); edge.effectColor = new Color(.93f, .89f, 1f, .26f); edge.effectDistance = new Vector2(1f, -1f);
            return panel;
        }

        public static bool StandardWidthNotice(string kind) => kind == "gem" || kind == "checkpoint" || kind == "discovery" || kind == "milestone" || kind == "heal" || kind == "poison";

        private Image NoticePanel(string title, string body, string kind)
        {
            // every top-centre notice spans exactly the shortcut row (left edge on Pause's, right edge on
            // the Action Log's); text wraps inside it and the height follows the content.
            var row = TopRow;
            float noticeW = row.width;
            float textX = NoticePadX + NoticeIcon + NoticeIconGap, textW = noticeW - textX - NoticePadX;
            var panel = PromptStylePanel("Notification " + kind, notifications, row.x, 30, noticeW, 100);
            var heading = Text("Notice title", panel.transform, title, textX, NoticePadY, textW, 40, 26, true, TextAlignmentOptions.TopLeft);
            heading.textWrappingMode = TextWrappingModes.Normal;
            float firstLine = heading.GetPreferredValues("Ag", textW, 0).y;
            float headingH = Mathf.Max(firstLine, heading.GetPreferredValues(title, textW, 0).y);
            heading.rectTransform.sizeDelta = new Vector2(textW, headingH);
            float blockH = headingH;
            if (!string.IsNullOrEmpty(body))
            {
                var detail = Text("Notice detail", panel.transform, body, textX, NoticePadY + headingH + NoticeLineGap, textW, 40, 22, false, TextAlignmentOptions.TopLeft);
                detail.textWrappingMode = TextWrappingModes.Normal; detail.color = Secondary;
                float detailH = detail.GetPreferredValues(body, textW, 0).y;
                detail.rectTransform.sizeDelta = new Vector2(textW, detailH);
                blockH += NoticeLineGap + detailH;
            }
            float contentW = Mathf.Min(textW, Mathf.Max(heading.GetPreferredValues(title, textW, 0).x,
                string.IsNullOrEmpty(body) ? 0 : panel.transform.Find("Notice detail").GetComponent<TMP_Text>().GetPreferredValues(body, textW, 0).x));
            contentW = Mathf.Ceil(contentW) + 2;
            foreach (var t in panel.GetComponentsInChildren<TMP_Text>()) t.rectTransform.sizeDelta = new Vector2(contentW, t.rectTransform.sizeDelta.y);
            float hugW = textX + contentW + NoticePadX, panelW = noticeW;
            // the content block (icon and text) is centred inside the shared width.
            float shift = Mathf.Max(0, (panelW - hugW) / 2);
            if (shift > 0) foreach (var t in panel.GetComponentsInChildren<TMP_Text>()) t.rectTransform.anchoredPosition += new Vector2(shift, 0);
            panel.rectTransform.anchoredPosition = new Vector2(row.x, panel.rectTransform.anchoredPosition.y);
            panel.rectTransform.sizeDelta = new Vector2(panelW, blockH + 2 * NoticePadY);
            string icon = kind == "poison" || kind == "warning" ? "cross" : kind == "heal" ? "heart" : kind == "deduction" ? "book" : "gem";
            Color tint = kind == "poison" ? new Color(1, .6f, .7f) : kind == "heal" ? Gold : Accent;
            Icon(panel.transform, icon, NoticePadX + shift, NoticePadY + (firstLine - NoticeIcon) / 2, NoticeIcon, tint);
            return panel;
        }

        /// <summary>Superseded by the travel reel; the plain top-of-screen text is no longer shown.</summary>
        public void TravelIndicator(int floor, bool descending) => travel.text = "";

        public void AnimateVitality(VitalityChange change)
        {
            if (change.Kind == VitalityChangeKind.Travel)
            {
                // Applied once, on arrival: the bar and number count down as the world reappears, alongside
                // the motion-sickness effect (see TravelReel).
                vitalityStart = shownVitality;
                targetVitality = change.After;
                vitalityElapsed = 0;
                vitalityDuration = 1.2f;
                travelDrainHeld = false; travelCountdown = true;
                vitalityDelta.text = $"{change.Amount:+0;−0;0}  ·  ELEVATOR";
                vitalityDelta.color = new Color(1f, .7f, .86f);
                deltaRemaining = 3.2f;
                BeginArrivalSickness(change);
                return;
            }
            // Elixir feedback (edge pulse and chime) plays first; an identity revelation follows it.
            if (change.Kind == VitalityChangeKind.Poison || change.Kind == VitalityChangeKind.Restorative) identityRevealNotBefore = Time.time + IdentityRevealDelay;
            vitalityStart = shownVitality;
            targetVitality = change.After;
            vitalityElapsed = 0;
            vitalityDuration = change.Kind == VitalityChangeKind.Travel ? .45f : change.Kind == VitalityChangeKind.Sanctuary ? 1.5f : .85f;
            string source = change.Kind == VitalityChangeKind.Travel || change.Kind == VitalityChangeKind.Depletion ? "ELEVATOR" : change.Kind == VitalityChangeKind.Poison ? "POISON" : change.Kind == VitalityChangeKind.Sanctuary ? "SANCTUARY" : change.Kind == VitalityChangeKind.Checkpoint ? "CHECKPOINT" : "RESTORATIVE";
            vitalityDelta.text = change.Amount == 0 ? "FULL HP" : $"{change.Amount:+0;−0;0}  ·  {source}";
            vitalityDelta.color = change.Kind == VitalityChangeKind.Poison || change.Kind == VitalityChangeKind.Depletion ? new Color(1,.62f,.72f) : change.Kind == VitalityChangeKind.Travel ? Heading : Gold;
            deltaRemaining = change.Kind == VitalityChangeKind.Travel ? 1.7f : 2.8f;
        }

        private void UpdateVitalityAnimation()
        {
            if (healthFill == null) return;
            if (!travelDrainHeld) vitalityElapsed += Time.deltaTime;
            shownVitality = Mathf.Lerp(vitalityStart,targetVitality,Mathf.SmoothStep(0,1,Mathf.Clamp01(vitalityElapsed/vitalityDuration)));
            healthFill.rectTransform.sizeDelta = new Vector2(356f * shownVitality/session.Rules.maximumVitality,13);
            if (travelCountdown)
            {
                // The number counts down with the bar so it always reflects the committed change.
                hp.text = $"{Mathf.RoundToInt(shownVitality)} / {session.Rules.maximumVitality}";
                if (!travelDrainHeld && vitalityElapsed >= vitalityDuration) { travelCountdown = false; hp.text = $"{session.Vitality} / {session.Rules.maximumVitality}"; }
            }
            if (deltaRemaining > 0)
            {
                deltaRemaining -= Time.deltaTime;
                Color color=vitalityDelta.color; color.a=Mathf.Clamp01(deltaRemaining/.4f); vitalityDelta.color=color;
            }
            else vitalityDelta.text="";
        }

        /// <summary>the low-HP warning under the HP panel.</summary>
        private static string LowHpWarning(bool checkpoint, int remainingLives) => !checkpoint
            ? "LOW HP\nNo checkpoint: your first fall ends the journey"
            : remainingLives <= 1
                ? "LOW HP\nThe next depletion uses your last life"
                : $"LOW HP\nNext depletion costs 1 life · {remainingLives - 1} remain";

        /// <summary>
        /// zero HP with no checkpoint. Game Over: only New Game or the Main Menu (Continue has nothing
        /// to resume; the save was removed).
        /// </summary>
        public void GameOver(string message = null)
        {
            Open("gameover", false);
            hud.gameObject.SetActive(false);
            collapseGroup = null;
            const float buttonW = 300, buttonH = 65, gap = 20;
            var root = Panel("Game over backdrop", overlay, 0, 0, 1920, 1080, Color.black); root.gameObject.AddComponent<ViewportCover>();
            var title = Text("Game over title", overlay, "YOUR JOURNEY ENDS", 360, 360, 1200, 110, 64, true, TextAlignmentOptions.Center);
            title.color = new Color(.98f, .96f, 1f); title.fontStyle = FontStyles.Bold; title.characterSpacing = 8;
            title.fontSharedMaterial = HeavyMaterial(title.font, .18f);
            var body = Text("Game over body", overlay, message ?? "Your HP ran out before any sanctuary became your checkpoint.\nThis run cannot be continued.", 360, 490, 1200, 100, 28, false, TextAlignmentOptions.Center);
            body.color = new Color(.93f, .91f, .98f);
            float x = (1920 - (2 * buttonW + gap)) / 2, y = 640;
            Button("Game over main menu", overlay, "Main Menu", x, y, buttonW, buttonH, ReturnToMenuAfterDeath);
            Button("Game over new game", overlay, "New Game", x + buttonW + gap, y, buttonW, buttonH, NewGameAfterDeath);
            FocusFirst();
        }

        private void NewGameAfterDeath() { StartAfterReload = true; SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }
        private void ReturnToMenuAfterDeath() { StartAfterReload = false; SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }

        public void CollapseStarted(bool permanent = false, string message = null)
        {
            screen="collapse";
            Clear(overlay);
            hud.gameObject.SetActive(false);
            // one full-screen presentation, a solid black backdrop with bright, heavier text, faded
            // as a whole (0.5 s in, 1.5 s held, 0.5 s out; GameSession.Collapse drives the alpha).
            var root=Rect("Collapse screen",overlay,0,0,1920,1080);
            collapseGroup=root.gameObject.AddComponent<CanvasGroup>();collapseGroup.alpha=0;collapseGroup.blocksRaycasts=false;
            Panel("Collapse backdrop",root,0,0,1920,1080,Color.black).gameObject.AddComponent<ViewportCover>();
            var title=Text("Vitality depleted",root,"HP DEPLETED",360,420,1200,110,64,true,TextAlignmentOptions.Center);
            title.color=new Color(.98f,.96f,1f);title.fontStyle=FontStyles.Bold;title.characterSpacing=10;
            title.fontSharedMaterial=HeavyMaterial(title.font,.18f);
            var body=Text("Knowledge retained",root,message ?? (permanent?"You have no checkpoint. Your journey ends here.":"Returning to your checkpoint. Your knowledge remains."),360,560,1200,60,30,false,TextAlignmentOptions.Center);
            body.color=new Color(.93f,.91f,.98f);body.fontStyle=FontStyles.Bold;
        }

        private static readonly Dictionary<(TMP_FontAsset,float),Material> heavyMaterials=new Dictionary<(TMP_FontAsset,float),Material>();
        /// <summary>A heavier-weight copy of <paramref name="font"/>'s material (SDF face dilation), cached per font and weight.</summary>
        private static Material HeavyMaterial(TMP_FontAsset font,float dilate)
        {
            if(heavyMaterials.TryGetValue((font,dilate),out var m) && m!=null) return m;
            m=new Material(font.material){name="Heavy "+font.name};
            var shader=Shader.Find("TextMeshPro/Mobile/Distance Field");if(shader!=null) m.shader=shader;
            m.SetFloat("_FaceDilate",dilate);
            return heavyMaterials[(font,dilate)]=m;
        }

        private CanvasGroup collapseGroup;
        public float CollapseAlpha { get => collapseGroup!=null?collapseGroup.alpha:0; set { if(collapseGroup!=null) collapseGroup.alpha=value; } }
        public const float CollapseFadeIn=.5f, CollapseHold=1.5f, CollapseFadeOut=.5f;

        public void CinematicStarted()
        {
            HideCutsceneSkip();cutsceneSkipRetired=false;
            screen = ""; Time.timeScale = 1;
            Clear(overlay); hud.gameObject.SetActive(false); notifications.gameObject.SetActive(false);
            session.Player.PromptUI.GetComponent<Canvas>().enabled = false;
        }

        public void Ending()
        {
            endingReached = true;
            KeyboardFocusRing.ResetMode();
            Open("ending",!ascentEndingPrepared,ascentEndingPrepared);
            StartRevelation();
        }

        private void OnDestroy()
        {
            Application.wantsToQuit -= WantsToQuit;
            FinishTitleModalBackground();
            SetTitleSceneVisible(false);
            if(titleSceneRoot!=null)Destroy(titleSceneRoot);
            ApplyGuideRestrictions(false);
            if (session != null) session.Changed -= RefreshHud;
            DestroyTravelSenses();
        }
    }

    public sealed class JournalScrollInput : MonoBehaviour, IBeginDragHandler, IScrollHandler, IPointerDownHandler
    {
        public Action Interrupted;
        public void OnBeginDrag(PointerEventData data) => Interrupted?.Invoke();
        public void OnScroll(PointerEventData data) => Interrupted?.Invoke();
        public void OnPointerDown(PointerEventData data) => Interrupted?.Invoke();
    }
}
