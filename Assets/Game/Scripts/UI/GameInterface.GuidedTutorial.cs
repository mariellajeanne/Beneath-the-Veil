using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Player;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// The guided introductory tutorial: short instructional pages and a closing quote, shown one at a time in a compact
    /// panel. Explanation pages continue with a fresh E after the typewriter reveal; action
    /// pages complete themselves when the real gameplay action happens. Progress is judged from actual game state
    /// and events only, so nothing is ever revealed by the tutorial itself, actions done early are recognised,
    /// and a lesson that can no longer be performed (elixir used, away from Floor 01) can be skipped. Back
    /// revisits earlier pages without repeating their actions. The old passive hints stay quiet while it runs.
    /// </summary>
    public partial class GameInterface
    {
        /// <summary>Counted instructional pages, including the closing confirmation.</summary>
        public const int GuidePageCount = 34;
        public const int GuideLayoutVersion = 1;
        private const int GuideQuote = GuidePageCount - 1;
        public static bool GuidedTutorialEnabled = true;
        /// <summary>Upper limit of an explanation page's reading time (proportional to its text; tests may shorten it).</summary>
        public static float GuideReadingDelay = ReadingTimeMax;
        public const float GuideTypeSpeed = 55f, GuideFinishHold = 1.5f, GuideLogDwell = 3f, GuideJournalDwell = 1.5f;
        private const float GuideWidth = 680, GuidePadX = 26, GuidePadTop = 22, GuideBodyGap = 14, FooterPad = 12, FooterKey = 36, GuideBodySize = 23;
        // directly under the centre header (top margin 28 + 48 tall + 14 gap), same width as the header.
        private const float GuidePanelTop = HudTopMargin + 48 + 14;
        public const float GuidePanelTopPublic = GuidePanelTop;
        public const float GuideWidthPublic = GuideWidth;
        private const float GuideElixirGrace = 4f;
        /// <summary>How long a "check" step of a multi-step page keeps its highlight before the next step (tests may shorten it).</summary>
        public static float GuideCheckDwell = 1.5f;

        // The 34-page sequence (index = page number - 1). Pages needing several actions
        // guide them as sequential steps (guideStep) inside the one page. Tests refer to these names.
        public const int PMove = 2, PRead = 3, PReadBoth = 4, PCloseRead = 5, PLookElixir = 6, PPickUp = 7, PReturn = 8, PSigil = 10, PThrow = 11,
            PEvaluate = 12, PJournalCheck = 13, PNightLight = 14, PChest = 15, PTrackers = 16, PRestore = 17, PRecover = 18, PCheckpoint = 19, PElevator = 20,
            PRoutesJournal = 23, PConnected = 24, PPlannerOpen = 25, PSelectCurrent = 26, PSelectNext = 27, PSetStart = 28, PSetDest = 29,
            PShowRoute = 30, PLogInfo = 31, PObjectLesson = 32, PFinal = 33;
        private static readonly HashSet<int> GuideActions = new HashSet<int> { PMove, PRead, PCloseRead, PLookElixir, PPickUp, PReturn, PThrow, PJournalCheck,
            PNightLight, PChest, PTrackers, PRestore, PElevator, PRoutesJournal, PConnected, PPlannerOpen, PSelectCurrent, PSelectNext, PSetStart, PSetDest,
            PShowRoute, PObjectLesson };
        // Lessons that can only be performed on Floor 01.
        private static readonly HashSet<int> GuideFloorLessons = new HashSet<int> { PRead, PLookElixir, PPickUp, PReturn, PThrow, PChest, PRestore, PObjectLesson };
        // Topics the guide teaches itself; their passive popups never appear while it runs (they are still logged).
        private static readonly HashSet<string> GuideTopics = new HashSet<string> { "start", "inscription", "elixir", "pickup", "throw", "chest", "gem", "sanctuary", "elevator", "deduction",
            "journal", "notifications", "inscriptions", "floors", "identity", "gems", "planner" };
        /// <summary>The destination the route lessons use: Floor 16 when Floor 01's elevator reaches it, else its first destination.</summary>
        public int GuideRouteFloor { get { var d = session.Rules.Floor(1).destinations; return d.Contains(16) || d.Length == 0 ? 16 : d[0]; } }

        // Sequential steps inside one page.
        private int guideStep; private float guideStepTime; private bool guidePlannerAnchorPicked;
        public int GuideStep => guideStep;
        public int JournalTab => journalTab;
        public static int GuideStepCount(int page) => page == PJournalCheck ? 4 : page == PNightLight ? 3 : page == PTrackers ? 6 : page == PRoutesJournal ? 2
            : page == PShowRoute ? 3 : page == PObjectLesson || page == PSelectCurrent ? 2 : 1;

        private bool guideActive, guidePending, guideFinishing;
        private int guidePage, guideReached;
        private readonly bool[] guideDone = new bool[GuidePageCount + 1], guideSeen = new bool[GuidePageCount + 1],
            guideFreeContinue = new bool[GuidePageCount + 1];
        private float guideShownAt, guideTyped, guideFinishFade, guideHold;
        private int guideShownFrame, guideTotalChars;
        private bool guideTyping;
        private string guideBodyShown, guideFooterShown;
        // Action progress (reset when the page becomes the live page).
        private float guideYaw, guideDistance, guideSprint, guideElixirGone;
        private bool guideElixirObserved, guideElevatorObserved;
        private float lastGuideYaw; private Vector3 lastGuidePosition; private bool guideTracking;
        private bool tutorialLogGeneral;
        private Button tutorialLogClose;
        private RectTransform tutorialLogShortcut;

        private RectTransform guideLayer, guidePanel, guideMarker, guideHighlight;
        private CanvasGroup guideGroup;
        private TextMeshProUGUI guideText, guideCounter;
        private RectTransform guideFooterLeft, guideFooterRight;
        private readonly List<(Image fill, int part)> guideKeyFills = new List<(Image, int)>();
        // the required control pulses and a white chevron points at it.
        private readonly List<Image> guideFooterCaps = new List<Image>();
        private RectTransform guideAttentionChevron, guideFooterLabelRect;
        private float guideAttentionStart;
        private bool guideAttentionOn;
        /// <summary>The footer control the chevron currently points at ("" when none), for tests.</summary>
        public string GuideAttentionTarget { get; private set; } = "";
        private float guidePanelHeight;
        // Journal / Tutorial Log overlays hug their content (the HUD panel keeps the header width);
        // a reserved zone above the footer holds the attention pointer inside the panel.
        private const float GuideMinWidth = 420, GuidePointerZone = 12, GuidePointerW = 40, GuidePointerH = 24;
        private float guideWidth = GuideWidth, guideFooterNeed;
        // The Journal / Tutorial Log window's content area (inside its frame at 40/26, 1840×1028), with padding.
        public const float JournalContentLeft = 95, JournalContentRight = 1825, JournalContentBottom = 1000;
        public float GuideWidthNow => guideWidth;
        private bool guideHudMode = true;

        public bool GuideActive => guideActive;
        /// <summary>The zero-based page currently on screen.</summary>
        public int GuidePage => guidePage;
        /// <summary>The furthest page reached: the live lesson.</summary>
        public int GuideReached => guideReached;
        public bool GuidePageDone(int page) => guideDone[page];
        public bool GuideTyping => guideTyping;
        /// <summary>Movement lesson progress (degrees looked, metres walked, seconds sprinted), for checks.</summary>
        public Vector3 GuideMoveProgress => new Vector3(guideYaw, guideDistance, guideSprint);
        public bool GuideReady => guideActive && !guideTyping && GuideReadyFor(guidePage);
        public bool GuideHoldsTutorialLog => GuideLocksLog;
        public float GuideHoldProgress => guideHold;
        public bool GuidePanelVisible => guidePanel != null && guidePanel.gameObject.activeInHierarchy;
        public RectTransform GuidePanelRect => guidePanel;
        /// <summary>Saved with progress: 0 finished, skipped or an older save; n resumes at page n - 1.</summary>
        public int GuideSaveValue => guideActive && !guideFinishing ? guideReached + 1 : guidePending ? 1 : 0;

        /// <summary>A new game will show the guide once its opening ends (kept in a save made before then).</summary>
        private void PrepareGuide() { StopGuide(); guidePending = GuidedTutorialEnabled; }

        /// <summary>Begins the guided tutorial for a new game (after the opening).</summary>
        public void StartGuide()
        {
            StopGuide();
            guidePending = false;
            if (!GuidedTutorialEnabled) return;
            System.Array.Clear(guideDone, 0, guideDone.Length);
            System.Array.Clear(guideSeen, 0, guideSeen.Length);
            System.Array.Clear(guideFreeContinue, 0, guideFreeContinue.Length);
            guideActive = true;
            EnterGuidePage(0, true);
        }

        /// <summary>Resumes from a save at the stored page; finished or older saves never restart the guide.</summary>
        public void RestoreGuide(int saved, int layoutVersion = GuideLayoutVersion)
        {
            // Old pages 19/20 both teach healing; subsequent pages shift by one.
            if (layoutVersion < GuideLayoutVersion && saved >= 20) saved--;
            StopGuide();
            guidePending = false;
            if (!GuidedTutorialEnabled || saved < 1 || saved > GuidePageCount + 1) return;
            StartGuide();
            int page = saved - 1;
            for (int i = 0; i < page; i++) { guideDone[i] = guideSeen[i] = true; guideFreeContinue[i] = true; LogGuideTopics(i); }
            EnterGuidePage(page, true);
        }

        /// <summary>Ends the guided tutorial at once (skip, new game, tests).</summary>
        public void StopGuide()
        {
            ClearGuideActionArrow();
            guideActive = guideFinishing = false;
            if (guidePanel != null) Destroy(guidePanel.gameObject);
            if (guideMarker != null) Destroy(guideMarker.gameObject);
            ClearJournalHighlights(false);
            if (guideHighlight != null) Destroy(guideHighlight.gameObject);
            if (guideSpotlight != null) Destroy(guideSpotlight.gameObject);
            guideSpotlightAlpha = 0;
            ClearGuideGuidance();
            guidePanel = guideMarker = guideHighlight = null; guideGroup = null; guideText = guideCounter = null;
            EndSkipFade();
            guideBodyShown = guideFooterShown = null;
            InteractionPromptUI.GuideArea = null;
            if (tutorialLogClose != null) tutorialLogClose.interactable = true;
            ApplyGuideRestrictions(false);
            ApplyGuideJournalLocks();
        }

        // ----------------------------------------------------------------- restrictions

        private System.Func<Interactable, int> guideGateFn;
        private System.Func<WisdomArea, bool> guideThrowFn;
        private bool guideWalkLock;

        /// <summary>The live action page that still waits for its action (Back, free-continue and done pages allow nothing).</summary>
        private bool GuideLive(int page) => guideActive && !guideFinishing && guidePage == page && guideReached == page
                                            && !guideDone[page] && !guideFreeContinue[page] && GuideBlocked(page) == null;

        private bool GuideRouteHideStep => screen == "" && GuideLive(PShowRoute) && guideStep == 2
            && routePlan != null && routePlan.Visible;

        /// <summary>The live lesson (and step) needs the Journal open: it may be opened with J and stays open until told.</summary>
        private bool GuideNeedsJournal()
        {
            if (!guideActive || guideFinishing || guideDone[guideReached] || guideFreeContinue[guideReached]) return false;
            int s = guideStep;
            switch (guideReached)
            {
                case PJournalCheck: case PRoutesJournal: case PConnected: case PPlannerOpen: case PSelectCurrent: case PSelectNext: case PSetStart: case PSetDest: return true;
                case PNightLight: return s < 2;
                case PTrackers: return s >= 1 && s < 5;
                case PShowRoute: return s < 1;
                default: return false;
            }
        }

        /// <summary>Whether a menu key may open its screen: J when a Journal step needs it, T on the lesson pages, R when hiding the route.</summary>
        private bool GuideAllowsMenu(char key)
        {
            if (!guideActive || guideFinishing) return true;
            switch (key)
            {
                case 'J': return guidePage == guideReached && GuideNeedsJournal();
                case 'T': return guidePage == guideReached && (guideReached == PLogInfo || (GuideLive(PObjectLesson) && guideStep == 0));
                case 'R': return GuideLive(PShowRoute) && guideStep == 2;
                default: return false;
            }
        }

        /// <summary>While the guide runs, only the objects the live lesson needs respond, and only with its action.</summary>
        private int GuideGate(Interactable target)
        {
            TowerFloor floor = GuideFloor;
            if (floor == null) return 0;
            const int pick = PlayerInteractor.GateTarget | PlayerInteractor.GateSecondary;
            const int use = PlayerInteractor.GateTarget | PlayerInteractor.GatePrimary;
            if (target == floor.InscriptionTablet) return GuideLive(PRead) ? use : GuideLive(PObjectLesson) ? PlayerInteractor.GateTarget : 0;
            // F picks up or returns; E (drink) is never offered during the guide.
            if (target == floor.ElixirStand)
                return GuideLive(PLookElixir) ? PlayerInteractor.GateTarget
                    : GuideLive(PPickUp) || GuideLive(PReturn) || (GuideLive(PThrow) && !session.Player.ElixirTargeting.IsHolding) ? pick : 0;
            if (target == floor.Chest) return GuideLive(PChest) || GuideLive(PRestore) ? use : 0;
            if (target is Gemstone) return GuideLive(PChest) || GuideLive(PRestore) ? use : 0;
            if (target == floor.Sanctuary) return GuideLive(PRestore) ? use : 0;
            // The elevator lesson only asks the player to look at the destinations; travelling stays blocked.
            if (target is ElevatorButton) return GuideLive(PElevator) ? PlayerInteractor.GateTarget : 0;
            return 0;
        }

        /// <summary>Throws are allowed only on the Floor 02 lesson, and only at Floor 02's Wisdom Veil.</summary>
        private bool GuideThrowGate(WisdomArea area) => GuideLive(PThrow) && area == GuideSigil;

        private static readonly System.Func<bool> GuideNoDrinkFn = () => false;

        /// <summary>Installs (or lifts) the guide's gameplay restrictions; called every guide frame and on stop.</summary>
        private void ApplyGuideRestrictions(bool on)
        {
            if (on)
            {
                guideGateFn ??= GuideGate; guideThrowFn ??= GuideThrowGate;
                PlayerInteractor.Gate = guideGateFn;
                PlayerInteractor.ReadingCloseGate = GuideAllowsReadingClose;
                ElixirTargeting.ThrowGate = guideThrowFn;
                ElixirTargeting.DrinkGate = GuideNoDrinkFn;
            }
            else
            {
                if (PlayerInteractor.Gate == guideGateFn) PlayerInteractor.Gate = null;
                PlayerInteractor.ReadingCloseGate = null;
                if (ElixirTargeting.ThrowGate == guideThrowFn) ElixirTargeting.ThrowGate = null;
                ElixirTargeting.DrinkGate = null;
            }
            // Walking starts with the movement lesson; the opening objective page only asks to read.
            bool lockWalk = on && guideReached < PMove && session != null && !session.Travelling;
            if (lockWalk != guideWalkLock && session != null && session.Player != null && session.Player.Controller != null)
            {
                session.Player.Controller.WalkingLocked = lockWalk;
                guideWalkLock = lockWalk;
            }
        }

        /// <summary>Pause menu / Tutorial Log: skipping always asks first.</summary>
        private void ConfirmSkipGuide(System.Action back)
        {
            Confirm("Skip the guided tutorial?",
                "You can revisit every lesson in Tutorials, or press T while looking at an object for its lesson. Your progress in the tower is unaffected.",
                () => { StopGuide(); guidePending = false; Close(); Notify("Tutorial skipped", "Open Tutorials with T whenever you need guidance.", "reset"); },
                back, "Skip Tutorial");
        }

        private TowerFloor GuideFloor => session.Tower.GetFloor(1);
        private WisdomArea GuideSigil => session.Tower.GetFloor(2) != null ? session.Tower.GetFloor(2).WisdomArea : null;
        // Only an actual observation counts: a deduction (e.g. after drinking) never stands in for the throw.
        private bool SigilTested => session.Knowledge.Facts.TryGetValue("g:2", out var fact) && fact.kind == EvidenceKind.Observed;
        private bool GuideLocksLog => false;
        private bool GuideWantsGeneralLog => guideActive && guideReached == PLogInfo;
        /// <summary>Pages 4-6 are read with the inscription open; E closes it only on page 6 (and not on the frame that page appeared).</summary>
        private bool GuideReadingPage => guideActive && !guideFinishing && (guidePage == PRead || guidePage == PReadBoth || guidePage == PCloseRead);
        private bool GuideAllowsReadingClose() => !guideActive || guideFinishing || (guidePage != PRead && guidePage != PReadBoth && Time.frameCount > guideShownFrame + 1);
        private bool GuideScreen => screen == "" || screen == "journal" || screen == "detail" || screen == "evidence" || screen == "tutorialLog";

        // ----------------------------------------------------------------- page content

        private static string B(string text) => $"<b>{text}</b>";
        private const string GuideLight = "<b><color=#FFDF9C>Light</color></b>", GuideNight = "<b><color=#C9B6FF>Night</color></b>";

        private string GuideBody(int page)
        {
            switch (page)
            {
                case 0: return $"Your goal is to reach the tower\u2019s deepest floor\u2014{B("Floor 21.")}";
                case 1: return $"Restore all six sanctuaries to awaken the {B("Tower\u2019s Heart.")} Find the {B("six gemstones")} and place each in its {B("sanctuary.")}";
                case PMove: return $"First, try looking around {K("[MOUSE]")}, walking {K("[W A S D]")}, and sprinting {K("[SHIFT]")}.";
                case PRead: return $"Now, search for clues. Each floor has {B("two inscriptions")} that offer them.";
                case PReadBoth: return $"Read them carefully. Either {B("both inscriptions are true")} or {B("both are false.")}";
                case PCloseRead: return $"If one is {B("false")}, so is the other. If one is {B("true")}, so is the other.";
                case PLookElixir: return $"But which is it? Drinking this floor's {B("elixir")} can reveal whether the inscriptions are {B("true")} or {B("false.")}";
                case PPickUp: return $"If the {B("elixir poisons")} you (-{session.Rules.poisonDamage} HP), the inscriptions are {B("false.")} If it {B("heals")} you (+{session.Rules.restorativeHealing} HP), they are {B("true.")}";
                case PReturn: return $"For now, return the {B("elixir")} to its stand.";
                case 9: return $"There is another way to test inscriptions\u2014without drinking the {B("elixir.")}";
                case PSigil: return $"When thrown, the {B("elixir")} can reveal whether the floor directly above or below has a {B("sanctuary.")}";
                case PThrow: return $"One inscription claims that {B("Floor 02")} has a {B("sanctuary.")} Break its {B("Wisdom Veil")} to find out.";
                case PEvaluate: return $"So the inscription {B("lies.")} That means the elixir is {B("poisonous")}, and the other inscription {B("lies")} too.";
                case PJournalCheck: return $"Everything you learn is recorded. Open your {B("Journal")} to see what you've discovered.";
                case PNightLight: return $"{GuideNight} floors always lie. {GuideLight} floors always tell the truth.";
                case PChest: return $"Now, back to your goal. Each floor has a {B("chest")} that may contain a {B("gemstone.")}";
                case PTrackers: return $"Your {B("gemstone trackers")} have been updated.";
                case PRestore: return $"Every floor with a {B("gemstone")} has a {B("sanctuary.")} Restore this floor's sanctuary.";
                case PRecover: return "Interact with any restored sanctuary to fully replenish your HP.";
                case PCheckpoint: return $"Restored sanctuaries also serve as {B("checkpoints")}, allowing you to recover from death twice. Your third death, or dying without a single restored sanctuary, ends your journey.";
                case PElevator: return $"When you're ready to move on, check the {B("elevator")} to see which {B("floors")} you can travel to.";
                case 21: return $"Each floor's {B("elevator")} leads to three specific floors.";
                case 22: return $"Each elevator ride reduces your {B($"current HP by {session.Rules.travelCost}.")} Plan your routes wisely.";
                case PRoutesJournal: return $"Your {B("Journal")} remembers every discovered route.";
                case PConnected: return $"Select any {B("connected floor")} to view its details.";
                case PPlannerOpen: return $"You can also plan {B("routes")} forwards or backwards.";
                case PSelectCurrent: return guideStep == 0 ? "Here's the list of discovered floors." : $"Select your {B("current floor.")}";
                case PSelectNext: return $"Select the {B("next floor")} you wish to visit.";
                case PSetStart: return $"Right-click {B("Floor 01")} and set it as the {B("Start.")}";
                case PSetDest: return $"Right-click {B($"Floor {GuideRouteFloor:00}")} and set it as the {B("Destination.")}";
                case PShowRoute: return $"You can {B("show")} or {B("hide")} your planned route during gameplay.";
                case PLogInfo: return $"If you ever need a reminder, press {K("[T]")} to revisit these lessons.";
                case PObjectLesson: return $"You can also look at an object and press {K("[T]")} to revisit its specific lesson.";
                default: return "You are ready. Good luck on your journey.";
            }
        }

        private static string RestoredSentence(int restored)
        {
            string[] words = { "None", "One", "Two", "Three", "Four", "Five", "Six" };
            restored = Mathf.Clamp(restored, 0, 6);
            if (restored == 6) return "All six are now restored.";
            string remain = $"{words[6 - restored]} remain{(6 - restored == 1 ? "s" : "")}.";
            return restored == 0 ? $"None is restored yet. {remain}" : $"{words[restored]} {(restored == 1 ? "is" : "are")} now restored. {remain}";
        }

        /// <summary>Why the live lesson cannot be performed right now (with a way forward), or null.</summary>
        private string GuideBlocked(int page)
        {
            if (!GuideActions.Contains(page) || guideDone[page]) return null;
            if (GuideFloorLessons.Contains(page) && session.CurrentFloor != 1 && !session.Travelling)
                return "This lesson continues on Floor 01. Return there to continue, or skip it.";
            if (page == PThrow && !SigilTested && guideElixirGone >= GuideElixirGrace)
                return "Your elixir has already been used, so this claim cannot be tested now. Restart from your checkpoint to try again, or skip this lesson.";
            return null;
        }

        private string GuideFullBody(int page)
        {
            string body = GuideBody(page), blocked = page == guideReached ? GuideBlocked(page) : null;
            return blocked == null ? body : $"{body}\n<color=#D6CFF4><i>{blocked}</i></color>";
        }

        private bool GuideIsAction(int page) => GuideActions.Contains(page);

        /// <summary>Enter continues this page: explanation pages, revisited pages, already-done or blocked lessons, the quote is held.</summary>
        private bool GuideContinues(int page) => page != GuideQuote && (!GuideIsAction(page) || page < guideReached || guideFreeContinue[page] || GuideBlocked(page) != null
            || (page == guidePage && GuideObserving && GuideObservationCanContinue(page, guideStep)));

        private bool GuideReadyFor(int page) => page != GuideQuote || guideSeenBefore || Time.unscaledTime - guideShownAt >= GuideReadingTime(page);
        /// <summary>Minimum viewing time, proportional to the page's text and counted from when it appeared (typing time included).</summary>
        private float GuideReadingTime(int page) => page == GuideQuote ? 1f : ReadingTime(guideBodyShown, GuideReadingDelay);
        private bool guideSeenBefore;

        // ----------------------------------------------------------------- state judging

        /// <summary>Whether the live lesson's real action has been performed (never granted by the guide).</summary>
        private bool GuideSatisfied(int page)
        {
            TowerFloor floor = GuideFloor;
            var player = session.Player;
            var targeting = player.ElixirTargeting;
            var stand = floor.ElixirStand;
            if (GuideStepCount(page) > 1) return page == guideReached && guideStep >= GuideStepCount(page);
            switch (page)
            {
                case PMove: return LookedAround && Moved && Sprinted;
                case PRead: return session.Knowledge.Inscriptions.ContainsKey(1);
                case PCloseRead: return !player.PromptUI.IsReading;
                case PLookElixir: return guideElixirObserved || stand == null || !stand.IsAvailable || targeting.IsHolding || SigilTested;
                case PPickUp: return targeting.IsHolding || stand == null || !stand.IsAvailable || SigilTested;
                // Judged only while live (in sequence): back on its stand. A used elixir skips it.
                case PReturn: return stand == null || stand.IsConsumed || SigilTested || (!targeting.IsHolding && stand.IsAvailable);
                case PThrow: return SigilTested;
                // opening the chest AND collecting its gemstone; the tracker lesson follows at once.
                case PChest: return floor.Chest == null || floor.Sanctuary == null || floor.Sanctuary.IsRestored
                                    || (floor.Chest.IsOpen && (floor.Chest.Contents == null || floor.Chest.Contents.IsCollected));
                case PRestore: return floor.Sanctuary == null || floor.Sanctuary.IsRestored;
                case PElevator: return guideElevatorObserved;
                case PConnected: return screen == "journal" && journalTab == 0 && highlightedFloor == GuideRouteFloor && journalNavigation == null;
                case PPlannerOpen: return screen == "journal" && journalTab == 4;
                case PSelectCurrent: return guidePlannerAnchorPicked && graphAnchor != null && graphAnchor.floor == session.CurrentFloor;
                case PSelectNext: return graphAnchor != null && graphAnchor.children.Any(c => c.side > 0 && c.floor == GuideRouteFloor && c.expanded);
                case PSetStart: return GraphNodes().Any(n => n.id == graphStartId && n.floor == 1);
                case PSetDest: return routePlan.Floors.Count > 1 && GraphNodes().Any(n => n.id == graphDestId && n.floor == GuideRouteFloor);
                default: return true;
            }
        }

        /// <summary>Steps that explain an observation; the player advances them with a fresh E after the target is visible.</summary>
        public static bool GuideObservationStep(int page, int step) =>
            (page == PJournalCheck && (step == 1 || step == 3)) || (page == PNightLight && step == 1)
            || (page == PTrackers && (step == 0 || step == 2 || step == 4)) || (page == PRoutesJournal && step == 1)
            || (page == PSelectCurrent && step == 0) || ((page == PLookElixir || page == PElevator) && step == 0);

        /// <summary>Every highlighted element is on screen, unclipped by its scroll view, and its highlight has faded in.</summary>
        private bool GuideObservedTargetVisible()
        {
            if (guideStepTime < GuideHighlightFadeIn + .05f) return false;
            var targets = GuideHighlightTargets(guidePage);
            if (targets.Count == 0) return false;
            foreach (var t in targets)
            {
                if (t == null || !t.gameObject.activeInHierarchy) return false;
                var r = DesignRect(t);
                if (r.xMin < -1 || r.yMin < -1 || r.xMax > 1921 || r.yMax > 1081) return false;
                var scroll = t.GetComponentInParent<ScrollRect>();
                if (scroll != null && scroll.viewport != null)
                {
                    var v = DesignRect(scroll.viewport);
                    if (r.xMin < v.xMin - 1 || r.yMin < v.yMin - 1 || r.xMax > v.xMax + 1 || r.yMax > v.yMax + 1) return false;
                }
            }
            return true;
        }
        private bool guideStepConfirmed;
        /// <summary>The live page waits for a player-confirmed observation.</summary>
        public bool GuideObserving => guideActive && !guideFinishing && guidePage == guideReached && !guideDone[guidePage] && !guideFreeContinue[guidePage]
            && guideStep < GuideStepCount(guidePage) && GuideObservationStep(guidePage, guideStep);

        private bool GuideObservationCanContinue(int page, int step)
        {
            if (!GuideObservationStep(page, step)) return false;
            if (page == PLookElixir) return GuideSatisfied(page);
            if (page == PElevator) return GuideSatisfied(page);
            return GuideObservedTargetVisible();
        }

        /// <summary>Whether the current step of a multi-step page is complete (checked in order, live page only).</summary>
        private bool GuideStepDone(int page, int step)
        {
            bool inJournal = screen == "journal";
            bool seen = guideStepConfirmed;
            switch (page)
            {
                case PJournalCheck:
                    return step == 0 ? inJournal : step == 1 ? inJournal && journalTab == 0 && seen : step == 2 ? inJournal && journalTab == 2 : inJournal && journalTab == 2 && seen;
                case PNightLight: return step == 0 ? inJournal && journalTab == 3 : step == 1 ? inJournal && journalTab == 3 && seen : screen == "";
                case PTrackers:
                    switch (step)
                    {
                        case 0: return screen == "" && seen;
                        case 1: return inJournal;
                        case 2: return inJournal && journalTab == 0 && seen;
                        case 3: return inJournal && journalTab == 1;
                        case 4: return inJournal && journalTab == 1 && seen;
                        default: return screen == "";
                    }
                case PRoutesJournal: return step == 0 ? inJournal : inJournal && journalTab == 0 && seen;
                case PSelectCurrent: return inJournal && journalTab == 4 && (step == 0 ? seen : guidePlannerAnchorPicked && graphAnchor != null && graphAnchor.floor == session.CurrentFloor);
                case PShowRoute: return step == 0 ? inJournal && routePlan.Visible : step == 1 ? screen == "" : screen == "" && !routePlan.Visible;
                case PObjectLesson: return step == 0 ? screen == "tutorialLog" && !tutorialLogGeneral : screen == "";
                default: return true;
            }
        }

        /// <summary>The route lesson: picking the current floor in the planner's Select floor row.</summary>
        private void GuideNotePlannerAnchor(int floor) { if (guideActive && floor == session.CurrentFloor) { guidePlannerAnchorPicked = true; guideLocksDirty = true; } }

        private bool GuideInspectingElevator()
        {
            var panel = session.Tower.GetFloor(session.CurrentFloor).GetComponentInChildren<ElevatorPanel>();
            if (panel == null || !panel.Buttons.Any(b => b.Available)) return false;
            var colliders = panel.GetComponentsInChildren<Collider>();
            if (colliders.Length == 0) return false;
            Bounds bounds = colliders[0].bounds;
            foreach (var collider in colliders) bounds.Encapsulate(collider.bounds);
            var camera = session.Player.ViewCamera.transform;
            if (Vector3.Distance(camera.position, bounds.ClosestPoint(camera.position)) > session.Player.Reach) return false;
            if (Vector3.Dot(camera.forward, (bounds.center-camera.position).normalized) < .82f) return false;
            Vector3 near = bounds.ClosestPoint(camera.position);
            return !Physics.Linecast(camera.position, near, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)
                || hit.transform.IsChildOf(panel.transform);
        }

        private bool LookedAround => guideYaw >= 90f;
        private bool Moved => guideDistance >= 3f;
        private bool Sprinted => guideSprint >= .4f;

        private void TrackGuideProgress(bool playing)
        {
            var player = session.Player;
            float yaw = player.transform.eulerAngles.y; Vector3 position = player.transform.position;
            if (playing && guideTracking && guideReached == PMove)
            {
                float dt = Mathf.Max(Time.deltaTime, 1e-4f);
                guideYaw += Mathf.Abs(Mathf.DeltaAngle(lastGuideYaw, yaw));
                Vector3 step = position - lastGuidePosition; step.y = 0;
                if (step.magnitude < 2f) guideDistance += step.magnitude; // ignore teleports
                if (step.magnitude < 2f && step.magnitude / dt > player.Controller.WalkSpeed * 1.2f) guideSprint += dt;
            }
            guideTracking = true; lastGuideYaw = yaw; lastGuidePosition = position;
            float now = Time.unscaledDeltaTime;
            var stand = GuideFloor.ElixirStand;
            if (GuideLive(PElevator))
            {
                guideElevatorObserved = playing && !guideTyping && GuideInspectingElevator();
                if (guideElevatorObserved) session.ObserveRoutes(session.CurrentFloor);
            }
            if (GuideLive(PLookElixir))
            {
                var look = GuideFloor.ElixirStand; var current = session.Player.Current;
                guideElixirObserved = stand == null || !stand.IsAvailable || session.Player.ElixirTargeting.IsHolding || SigilTested
                    || (playing && !guideTyping && look != null && current != null && current.transform.IsChildOf(look.transform));
            }
            guideStepTime += now;
            bool gone = stand != null && stand.IsConsumed && !player.ElixirTargeting.IsHolding && !SigilTested;
            guideElixirGone = gone ? guideElixirGone + Time.unscaledDeltaTime : 0;
        }

        // ----------------------------------------------------------------- flow

        private void EnterGuidePage(int page, bool live)
        {
            ClearGuideActionArrow();
            guideKeyArrowCandidate = null;
            if (live)
            {
                guideReached = page;
                guideYaw = guideDistance = guideSprint = 0;
                guideTracking = false;
                guideElixirObserved = guideElevatorObserved = false;
                guideStep = 0; guideStepTime = 0; guidePlannerAnchorPicked = false; guideStepConfirmed = false;
                // A lesson already performed (out of order) keeps its explanation and simply continues with Enter.
                if (GuideIsAction(page) && !guideDone[page] && GuideSatisfied(page)) { guideDone[page] = true; guideFreeContinue[page] = true; }
                LogGuideTopics(page);
            }
            guidePage = page;
            guideLocksDirty = true; guideScrollKey = null;
            guideSeenBefore = guideSeen[page];
            guideSeen[page] = true;
            guideShownAt = Time.unscaledTime; guideShownFrame = Time.frameCount;
            guideHold = 0;
            guideBodyShown = guideFooterShown = null;
            if (guidePanel != null) { guidePanel.gameObject.SetActive(false); Destroy(guidePanel.gameObject); guidePanel = null; guideSkip = null; guideSkipFill = null; }
        }

        private void LogGuideTopics(int page)
        {
            switch (page)
            {
                case PMove: Teach("start"); break;
                case PRead: Teach("inscription"); break;
                case PLookElixir: Teach("elixir"); break;
                case PReturn: Teach("pickup"); break;
                case PSigil: Teach("throw"); break;
                case PEvaluate: Teach("deduction"); break;
                case PJournalCheck: Teach("journal"); Teach("notifications"); Teach("floors"); Teach("inscriptions"); break;
                case PNightLight: Teach("identity"); break;
                case PChest: Teach("chest"); break;
                case PTrackers: Teach("gems"); break;
                case PRestore: Teach("gem"); Teach("sanctuary"); break;
                case PElevator: Teach("elevator"); break;
                case PPlannerOpen: Teach("planner"); break;
            }
        }

        private void AdvanceGuide()
        {
            if (guidePage < guideReached) { EnterGuidePage(guidePage + 1, false); return; }
            int next = guideReached + 1;
            if (GuideBlocked(guideReached) != null)
            {
                // Skipping a lesson also skips the explanations that depend on its outcome.
                if (guideReached == PThrow) next = PChest;
                else if (guideReached == PChest) next = PRecover;
            }
            guideDone[guideReached] = true;
            if (guideReached >= GuideQuote) { FinishGuide(); return; }
            EnterGuidePage(next, true);
        }

        private void GuideBack()
        {
            if (guidePage <= 0) return;
            EnterGuidePage(guidePage - 1, false);
        }

        private void FinishGuide()
        {
            guideFinishing = true; guidePending = false; guideFinishFade = .45f;
            ApplyGuideRestrictions(false);
            if (guideMarker != null) Destroy(guideMarker.gameObject);
            ClearJournalHighlights(false);
            if (guideHighlight != null) Destroy(guideHighlight.gameObject);
            if (guideSpotlight != null) Destroy(guideSpotlight.gameObject);
            guideSpotlightAlpha = 0;
            ClearGuideGuidance();
            guideMarker = guideHighlight = null;
            InteractionPromptUI.GuideArea = null;
            ApplyGuideJournalLocks();
            // the planned route the lessons built is shown by default once the tutorial ends (the last
            // route lesson ends with it hidden); R still hides and shows it as usual.
            if (routePlan != null && routePlan.Floors.Count > 1 && !routePlan.Visible) { routePlan.Visible = true; RefreshRouteOverlay(); }
        }

        private void UpdateGuide()
        {
            ClearGuideActionArrow();
            guideKeyArrowCandidate = null;
            if (guideFinishing)
            {
                guideFinishFade -= Time.unscaledDeltaTime;
                float fade = Mathf.Clamp01(guideFinishFade / .45f);
                if (guideGroup != null) guideGroup.alpha = fade;
                FadeSkippedGuide(fade);
                if (guideFinishFade <= 0) StopGuide();
                return;
            }
            if (!guideActive || session == null || !session.HasStarted) return;
            if (GuideFloor == null) { StopGuide(); return; }
            ApplyGuideRestrictions(true);
            bool playing = screen == "" && !session.Travelling && !session.Cinematic && !session.Recovering;
            TrackGuideProgress(playing);

            // Real actions advance immediately; notification lifetimes are independent of the guide.
            bool onLive = guidePage == guideReached;
            // Multi-step pages: one step at a time, in order.
            int steps = GuideStepCount(guideReached);
            if (steps > 1 && !guideDone[guideReached] && !guideFreeContinue[guideReached] && guideStep < steps && GuideStepDone(guideReached, guideStep))
            { guideStep++; guideStepTime = 0; guideStepConfirmed = false; guideLocksDirty = true; guideScrollKey = null; }
            bool manualObservation = GuideObservationStep(guideReached, guideStep);
            if (GuideIsAction(guideReached) && !manualObservation && !guideDone[guideReached] && GuideSatisfied(guideReached))
                guideDone[guideReached] = true;
            if (onLive && GuideIsAction(guideReached) && !manualObservation && guideDone[guideReached]
                && !guideFreeContinue[guideReached] && (screen == "" || screen == "journal"))
                AdvanceGuide();

            // Pages 4-6 stay readable while the inscription is open.
            bool visible = GuideScreen && !session.Travelling && !session.Cinematic && !session.Recovering && (!session.Player.PromptUI.IsReading || GuideReadingPage);
            if (!visible) { if (guidePanel != null) guidePanel.gameObject.SetActive(false); UpdateGuideSkip(false); }
            else
            {
                if (guidePanel == null) BuildGuidePanel();
                guidePanel.gameObject.SetActive(true);
                // input first, so a page change rebuilds the panel in this same frame (never a blank or
                // half-built frame); then its text, footer and final size, and only then its position.
                if (guideBodyShown != null) HandleGuideInput();
                if (guidePanel == null) BuildGuidePanel();
                string body = GuideFullBody(guidePage);
                if (body != guideBodyShown) SetGuideBody(body);
                UpdateGuideTyping();
                UpdateGuideFooter();
                PlaceGuidePanel();
                // the floating [HOLD X] Skip Tutorial control (a completed hold ends the guide here).
                UpdateGuideSkip(true);
                if (guideFinishing) return;
            }
            InteractionPromptUI.GuideArea = visible && screen == "" && guidePanel != null ? GuideAreaRect() : (UnityEngine.Rect?)null;
            UpdateGuideMarker(visible && screen == "" && onLive && session.CurrentFloor == 1 && !session.Travelling ? GuideObjective(guidePage) : null);
            UpdateGuideHighlight(visible ? GuideHighlightTargets(guidePage) : null);
            SelectGuideActionArrow(visible);
            if (guideLocksDirty && screen == "journal") ApplyGuideJournalLocks();
            if (tutorialLogClose != null) tutorialLogClose.interactable = !GuideLocksLog;
        }

        private void UpdateGuideTyping()
        {
            if (!guideTyping || guideText == null) return;
            guideTyped += Time.unscaledDeltaTime * GuideTypeSpeed;
            if (guideTyped >= guideTotalChars) FinishGuideTyping();
            else guideText.maxVisibleCharacters = Mathf.FloorToInt(guideTyped);
        }

        private void FinishGuideTyping()
        {
            guideTyping = false; guideTyped = guideTotalChars;
            if (guideText != null) guideText.maxVisibleCharacters = 99999;
            // The reading time counts from the moment the full text is available at the earliest.
        }

        private void HandleGuideInput()
        {
            var keyboard = Keyboard.current; var mouse = Mouse.current;
            // In the Journal the guide's Q/E still work (its lessons are read there); clicks belong to the Journal.
            bool inJournal = screen == "journal";
            if (keyboard == null || (screen != "" && !inJournal) || Time.frameCount <= guideShownFrame) return;
            // E is Next (Enter still works) unless gameplay owns it; a ready observation step uses E for Next.
            // Q is Previous (Backspace too).
            var player = session.Player;
            // While an inscription is open on pages 4-5, E turns the guide's page; on page 6 it closes the inscription.
            bool manualObservationNext = GuideObserving && GuideObservationCanContinue(guidePage, guideStep) && !player.Hold.IsHolding;
            bool gameplayE = !inJournal && (player.PromptUI.IsReading ? !GuideReadingPage || guidePage == PCloseRead
                : (player.Current != null || player.Hold.IsHolding) && !manualObservationNext);
            bool enterPressed = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || (keyboard.eKey.wasPressedThisFrame && !gameplayE);
            // The left mouse button may reveal the text too, unless it is about to throw an elixir.
            bool click = !inJournal && mouse != null && mouse.leftButton.wasPressedThisFrame && !player.ElixirTargeting.IsHolding;
            if ((keyboard.qKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame) && guidePage > 0) { GuideBack(); return; }
            if (guideTyping)
            {
                if (enterPressed || click) FinishGuideTyping(); // reveals only: never also continues or acts
                return;
            }
            if (guidePage == GuideQuote && guidePage == guideReached)
            {
                // a single fresh E press begins the journey (no hold); an earlier press cannot carry over.
                if (enterPressed && GuideReadyFor(guidePage)) { guideHold = 1; AdvanceGuide(); }
                return;
            }
            if (enterPressed && GuideObserving && GuideBlocked(guidePage) == null && GuideObservationCanContinue(guidePage, guideStep))
            {
                if (GuideStepCount(guidePage) > 1) guideStepConfirmed = true;
                else AdvanceGuide();
                return;
            }
            if (enterPressed && GuideContinues(guidePage) && GuideReadyFor(guidePage)) AdvanceGuide();
        }

        // ----------------------------------------------------------------- presentation

        private void BuildGuidePanel()
        {
            if (guideLayer == null) guideLayer = Rect("Guided tutorial layer", design, 0, 0, 1920, 1080);
            guideLayer.SetAsLastSibling();
            var panel = Panel("Guided tutorial", guideLayer, 38, 176, GuideWidth, 200, Color.white);
            // a noticeably darker, near-opaque card so the guide stands clearly in front of the scene.
            panel.sprite = GuidePanelSprite(); panel.type = Image.Type.Sliced; panel.raycastTarget = false;
            var edge = panel.gameObject.AddComponent<FrameBorder>(); edge.effectColor = new Color(.93f, .89f, 1f, .42f); edge.effectDistance = new Vector2(1f, -1f);
            guidePanel = panel.rectTransform;
            guideGroup = panel.gameObject.AddComponent<CanvasGroup>(); guideGroup.blocksRaycasts = guideGroup.interactable = false;
            bool quote = false; // the final page keeps the regular style; only its held E differs
            guideText = quote
                ? Narrative("Guide text", guidePanel, "", GuidePadX, GuidePadTop, GuideWidth - 2 * GuidePadX, 60, 32, true)
                : Text("Guide text", guidePanel, "", GuidePadX, GuidePadTop, GuideWidth - 2 * GuidePadX, 60, GuideBodySize);
            guideText.alignment = quote ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft;
            if (!quote) { guideText.lineSpacing = 4; guideText.paragraphSpacing = 10; }
            Panel("Guide separator", guidePanel, GuidePadX, 0, GuideWidth - 2 * GuidePadX, 1, new Color(.93f, .89f, 1f, .16f)).raycastTarget = false;
            guideFooterLeft = Rect("Guide back", guidePanel, GuidePadX, 0, 260, FooterKey);
            guideFooterRight = Rect("Guide action", guidePanel, 0, 0, 10, FooterKey);
            // the page counter has the lowest priority in the footer: small and dim, centred in the
            // space between Skip and the action, and hidden when that space is too tight.
            guideCounter = Text("Guide counter", guidePanel, $"{guidePage + 1} / {GuidePageCount}", 0, 0, 80, FooterKey, GuideCounterSize, false, TextAlignmentOptions.Center);
            guideCounter.color = new Color(Secondary.r, Secondary.g, Secondary.b, .55f); guideCounter.textWrappingMode = TextWrappingModes.NoWrap;
            guideCounter.characterSpacing = 2;
            guideCounter.gameObject.SetActive(!quote);
            if (guidePage > 0)
            {
                float key = GuideKey(guideFooterLeft, "Q", 0, -1);
                var back = Text("Guide back label", guideFooterLeft, "Back", key + 8, 0, 90, FooterKey, 21);
                back.color = Secondary;
            }
            // [HOLD X] Skip Tutorial lives in the footer row, right of [Q] Back.
            guideSkip = null; EnsureGuideSkip();
            guideBodyShown = guideFooterShown = null;
            guideTyped = 0; guideFooterNeed = 0;
            guidePageFooterNeed = GuidePageFooterNeed(guidePage);
        }

        private float guidePageFooterNeed;

        /// <summary>The width the widest footer this page can show needs.</summary>
        private float GuidePageFooterNeed(int page)
        {
            var e = GuideNextKeys; var none = new string[0];
            var options = new List<(string[] keys, string label, bool hold)> { (e, "Reveal text", false), (e, "Next", false), (e, "Skip lesson", false) };
            if (page == GuideQuote) options.Add((e, "Begin your journey", false));
            if (GuideIsAction(page))
                for (int s = 0; s < GuideStepCount(page); s++) { var a = GuideLiveAction(page, s, false); options.Add((a.keys, a.label, a.hold)); }
            // Footers that change with the situation inside one step.
            string gem = GuideFloor != null && GuideFloor.Gemstone != null ? GuideFloor.Gemstone.DisplayName : "gemstone";
            if (page == PThrow)
            {
                options.Add((new[] { "F" }, "Pick up the elixir", false));
                options.Add((none, "Face toward Floor 02's Wisdom Veil.", false));
                options.Add((new[] { "Left-click" }, "Throw elixir", true));
            }
            if (page == PChest || page == PRestore)
            {
                options.Add((e, "Open the chest", false));
                options.Add((e, $"Collect the {gem}", false));
                if (page == PRestore) options.Add((e, $"Place the {gem}", false));
            }
            var probe = Text("Guide footer probe", guidePanel, "", 0, 0, 800, FooterKey, 19, false);
            float widest = 0;
            foreach (var (keys, label, hold) in options)
            {
                probe.fontSize = 19; probe.fontStyle = FontStyles.Bold;
                float x = 0;
                for (int i = 0; i < keys.Length; i++)
                {
                    string shown = hold && i == 0 ? HoldKey(keys[i]) : keys[i];
                    x += Mathf.Max(FooterKey, probe.GetPreferredValues(shown).x + 20) + 6;
                }
                if (keys.Length > 0) x += 4;
                probe.fontSize = 21; probe.fontStyle = FontStyles.Normal;
                float labelWidth = probe.GetPreferredValues(label).x + 2;
                widest = Mathf.Max(widest, 2 * GuidePadX + GuideFooterLeftWidth + GuideFooterMinGap + x + labelWidth);
            }
            Destroy(probe.gameObject);
            return widest;
        }

        private void SetGuideBody(string body)
        {
            bool first = guideBodyShown == null;
            guideBodyShown = body;
            guideText.text = body;
            // Reserve the complete text's space up front: the typewriter only changes visibility, never layout.
            RefitGuide();
            guideText.ForceMeshUpdate();
            guideTotalChars = guideText.textInfo.characterCount;
            if (first)
            {
                bool type = !guideSeenBefore && guidePage != GuideQuote;
                guideTyping = type; guideTyped = type ? 0 : guideTotalChars;
                guideText.maxVisibleCharacters = type ? 0 : 99999;
            }
            else if (!guideTyping) guideText.maxVisibleCharacters = 99999;
        }

        /// <summary>Width (hugging in the Journal and Tutorial Log), text height, separator, footer and panel size.</summary>
        private void RefitGuide()
        {
            if (guidePanel == null || guideText == null) return;
            guideHudMode = screen == "";
            // A footer that needs more room (long action labels) widens the panel a little rather than crowding the counter.
            // sized for the widest footer this page can show (every step, state and Done), settled
            // before the page appears, so completing an action never resizes it.
            float need = Mathf.Max(guideFooterNeed, guidePageFooterNeed);
            float widest = Mathf.Clamp(need, GuideWidth, GuideWidth + GuideFooterGrow);
            // on the HUD the panel spans exactly the shortcut row (the shared top-centre width).
            float w = guideHudMode ? TopRow.width : widest;
            if (!guideHudMode && guideBodyShown != null)
            {
                float natural = Mathf.Ceil(guideText.GetPreferredValues(guideBodyShown, GuideWidth - 2 * GuidePadX, 0).x) + 2;
                w = Mathf.Clamp(Mathf.Max(natural + 2 * GuidePadX, need), GuideMinWidth, widest);
            }
            guideWidth = w;
            float width = w - 2 * GuidePadX;
            float height = Mathf.Ceil(guideText.GetPreferredValues(guideBodyShown ?? "", width, 0).y) + 4;
            guideText.rectTransform.sizeDelta = new Vector2(width, height);
            float separator = GuidePadTop + height + GuideBodyGap;
            var line = guidePanel.Find("Guide separator").GetComponent<RectTransform>();
            line.anchoredPosition = new Vector2(GuidePadX, -separator); line.sizeDelta = new Vector2(width, 1);
            // Padding above the footer is FooterPad plus the pointer zone; below it, FooterPad.
            // a compact panel (text→divider 14, divider→footer 25); the attention chevron may cross
            // the divider but stays clear of the text above and the keycap / label it points at.
            float footer = separator + 1 + FooterPad + GuidePointerZone;
            guideFooterLeft.anchoredPosition = new Vector2(GuidePadX, -footer);
            // [Q] Back | modest gap | [HOLD X] Skip Tutorial ... counter ... action (right-aligned).
            if (guideSkip != null) guideSkip.anchoredPosition = new Vector2(GuidePadX + GuideSkipLocalX, -footer);
            guideFooterRight.anchoredPosition = new Vector2(w - GuidePadX - guideFooterRight.sizeDelta.x, -footer);
            guidePanelHeight = footer + FooterKey + FooterPad;
            guidePanel.sizeDelta = new Vector2(w, guidePanelHeight);
            PlaceGuideCounter();
        }

        /// <summary>the counter sits centred in the free space between Skip and the action, if it fits.</summary>
        private void PlaceGuideCounter()
        {
            if (guideCounter == null || guidePanel == null) return;
            guideCounterShift = 0;
            float left = GuidePadX + GuideFooterLeftWidth, right = guideFooterRight.anchoredPosition.x;
            float width = Mathf.Ceil(guideCounter.GetPreferredValues(guideCounter.text).x) + 2;
            bool fits = guidePage != GuideQuote && right - left >= width + 2 * GuideCounterGap;
            guideCounter.gameObject.SetActive(fits);
            guideCounter.rectTransform.sizeDelta = new Vector2(width, FooterKey);
            guideCounter.rectTransform.anchoredPosition = new Vector2((left + right - width) / 2, guideFooterRight.anchoredPosition.y);
        }

        private void PlaceGuidePanel()
        {
            if ((screen == "") != guideHudMode) RefitGuide();
            // the tutorial section (panel and Skip control) sits beside the element the lesson is about;
            // with no such element it stays put (top centre on the HUD, its last place in the Journal).
            PlaceGuideSection(screen == "");
            guidePanel.anchoredPosition = new Vector2(guidePanelAt.x, -guidePanelAt.y);
            if (guideGroup != null) guideGroup.alpha = guidePage == GuideQuote ? Mathf.Clamp01((Time.unscaledTime - guideShownAt) / .6f) : 1;
        }

        private bool guideJournalLeft;
        /// <summary>Checks: the Journal / Tutorial Log side the guide panel sits on.</summary>
        public bool GuidePanelOnLeft => guideJournalLeft;

        private UnityEngine.Rect GuideAreaRect()
        {
            // the whole tutorial section (panel and Skip control).
            var s = GuideSectionRect();
            return UnityEngine.Rect.MinMaxRect(-960 + s.xMin, 540 - s.yMax, -960 + s.xMax, 540 - s.yMin);
        }

        /// <summary>What the footer's right side asks for: keys, label, whether it is held, and a progress per key.</summary>
        private (string[] keys, string label, bool hold, bool done) GuideAction(int page)
        {
            if (page == GuideQuote) return (new[] { "E" }, "Begin your journey", false, false);
            if (page < guideReached || guideFreeContinue[page]) return (new[] { "E" }, guideTyping ? "Reveal text" : "Next", false, false);
            if (GuideBlocked(page) != null) return (new[] { "E" }, "Skip lesson", false, false);
            if (GuideObservationStep(page, guideStep))
            {
                if (guideTyping) return (new[] { "E" }, "Reveal text", false, false);
                var observation = GuideLiveAction(page, guideStep, guideDone[page]);
                return GuideObservationCanContinue(page, guideStep)
                    ? (new[] { "E" }, "Next", false, false)
                    : (new string[0], observation.label, observation.hold, observation.done);
            }
            if (!GuideIsAction(page)) return (new[] { "E" }, guideTyping ? "Reveal text" : "Next", false, false);
            return GuideLiveAction(page, guideStep, guideDone[page]);
        }

        private static readonly string[] GuideNextKeys = { "E" };

        /// <summary>The live footer of an action page at step <paramref name="s"/>.</summary>
        private (string[] keys, string label, bool hold, bool done) GuideLiveAction(int page, int s, bool done)
        {
            TowerFloor floor = GuideFloor;
            string[] none = new string[0];
            string route = $"Floor {GuideRouteFloor:00}";
            switch (page)
            {
                case PMove: return (new[] { "Mouse", "WASD", "Shift" }, "Explore", false, done);
                case PRead: return (new[] { "E" }, "Read the inscription", false, done);
                case PCloseRead: return (new[] { "E" }, "Close the inscription", false, done);
                case PLookElixir: return (none, "Look at the elixir", false, done);
                case PPickUp: return (new[] { "F" }, "Pick up the elixir", false, done);
                case PReturn: return (new[] { "F" }, "Return the elixir", false, done);
                case PThrow:
                    if (!session.Player.ElixirTargeting.IsHolding && !done) return (new[] { "F" }, "Pick up the elixir", false, false);
                    // first only the direction to face; once the veil is targeted, the short held action.
                    if (done) return (none, "Throw elixir", false, true); // a clean "Done" without the keycap row
                    if (GuideSigil == null || session.Player.ElixirTargeting.CurrentTarget != GuideSigil)
                        return (none, "Face toward Floor 02's Wisdom Veil.", false, false);
                    return (new[] { "Left-click" }, "Throw elixir", true, false);
                case PJournalCheck:
                    return s == 0 ? (new[] { "J" }, "Open the Journal", false, done) : s == 1 ? (none, "Check Floor 01", false, done)
                        : s == 2 ? (new[] { "Left-click" }, "Select Inscriptions", false, done) : (none, "Review the inscriptions", false, done);
                case PNightLight:
                    return s == 0 ? (new[] { "Left-click" }, "Select Night vs. Light", false, done) : s == 1 ? (none, "Review the floors", false, done) : (new[] { "J" }, "Close the Journal", false, done);
                case PChest:
                    if (floor.Chest != null && floor.Chest.IsOpen && floor.Chest.Contents != null && !floor.Chest.Contents.IsCollected && !done)
                        return (new[] { "E" }, $"Collect the {(floor.Gemstone != null ? floor.Gemstone.DisplayName : "gemstone")}", false, false);
                    return (new[] { "E" }, "Open the chest", false, done);
                case PTrackers:
                    switch (s)
                    {
                        case 0: return (none, "Check the tracker", false, done);
                        case 1: return (new[] { "J" }, "Open the Journal", false, done);
                        case 2: return (none, "Check Floor 01's gemstone", false, done);
                        case 3: return (new[] { "Left-click" }, "Select Gemstones", false, done);
                        case 4: return (none, "Review the gemstones", false, done);
                        default: return (new[] { "J" }, "Close the Journal", false, done);
                    }
                case PRestore:
                {
                    string gem = floor.Gemstone != null ? floor.Gemstone.DisplayName : "gemstone";
                    if (floor.Chest != null && !floor.Chest.IsOpen && !done) return (new[] { "E" }, "Open the chest", false, false);
                    if (floor.Chest != null && floor.Chest.Contents != null && !floor.Chest.Contents.IsCollected && !done) return (new[] { "E" }, $"Collect the {gem}", false, false);
                    return (new[] { "E" }, $"Place the {gem}", false, done);
                }
                case PElevator: return (none, "Inspect the elevator buttons", false, done);
                case PRoutesJournal: return s == 0 ? (new[] { "J" }, "Open the Journal", false, done) : (none, "Check Floor 01's routes", false, done);
                case PConnected: return (new[] { "Left-click" }, $"Select {route}", false, done);
                case PPlannerOpen: return (new[] { "Left-click" }, "Open the Route Planner", false, done);
                case PSelectCurrent: return s == 0 ? (none, "Review the route display", false, done) : (new[] { "Left-click" }, "Select Floor 01", false, done);
                case PSelectNext: return (new[] { "Left-click" }, $"Select {route}", false, done);
                case PSetStart: return (new[] { "Right-click" }, "Set Floor 01 as Start", false, done);
                case PSetDest: return (new[] { "Right-click" }, $"Set {route} as Destination", false, done);
                case PShowRoute:
                    return s == 0 ? (new[] { "Left-click" }, "Show route", false, done) : s == 1 ? (new[] { "J" }, "Close the Journal", false, done) : (new[] { "R" }, "Hide the route", false, done);
                case PObjectLesson: return s == 0 ? (new[] { "T" }, "Inscription lesson", false, done) : (new[] { "T" }, "Close the lesson", false, done);
                default: return (new[] { "E" }, "Next", false, false);
            }
        }

        private void UpdateGuideFooter()
        {
            var action = GuideAction(guidePage);
            string signature = string.Join("+", action.keys) + "|" + action.label + "|" + action.hold + "|" + action.done;
            if (signature != guideFooterShown) BuildGuideFooter(action, signature);
            // Live feedback on the keycaps: reading wait, hold progress, completed sub-steps, the log's minimum time.
            bool ready = !guideTyping && GuideReadyFor(guidePage);
            float wait = Mathf.Clamp01((Time.unscaledTime - guideShownAt) / Mathf.Max(.01f, GuideReadingTime(guidePage)));
            bool enterAction = GuideContinues(guidePage); // the E keycap means Next here (not a gameplay action)
            foreach (var (fill, part) in guideKeyFills)
            {
                if (fill == null) continue;
                Color mint = new Color(TrueMark.r, TrueMark.g, TrueMark.b, .55f);
                if (action.done) { fill.fillAmount = 1; fill.color = mint; continue; }
                if (guidePage == PMove && guidePage == guideReached && !guideFreeContinue[PMove])
                {
                    bool partDone = part == 0 ? LookedAround : part == 1 ? Moved : Sprinted;
                    fill.fillAmount = partDone ? 1 : 0; fill.color = mint; continue;
                }
                if (enterAction && !ready && !guideSeenBefore) { fill.fillAmount = guideTyping ? 0 : wait; fill.color = new Color(Accent.r, Accent.g, Accent.b, .28f); continue; }
                fill.fillAmount = 0;
            }
            var group = guideFooterRight.GetComponent<CanvasGroup>();
            bool dim = (enterAction && !ready) || (guidePage == GuideQuote && !GuideReadyFor(guidePage));
            if (group != null) group.alpha = dim ? .5f : 1f;
            UpdateGuideAttention(action, enterAction, ready);
        }

        /// <summary>
        /// draws the eye to the one control that moves the guide on. The required keycap pulses
        /// smoothly bright-to-dim and a white chevron above it points down at it. Next is only highlighted once it is
        /// available; nothing is highlighted while text types out or after the action is done. With reduced motion
        /// (Settings: Nausea effects Reduced/Off) the keycap stays bright and the chevron stays still.
        /// </summary>
        private void UpdateGuideAttention((string[] keys, string label, bool hold, bool done) action, bool enterAction, bool ready)
        {
            bool blocked = GuideBlocked(guidePage) != null;
            bool observationReady = !GuideObserving || GuideObservationCanContinue(guidePage, guideStep);
            bool attention = !action.keys.Contains("Left-click") && !guideTyping && !action.done && !blocked && observationReady && (enterAction || guidePage == GuideQuote ? ready && GuideReadyFor(guidePage) : true);
            bool continueWithE = action.keys.Contains("E") && (enterAction || guidePage == GuideQuote);
            // On the movement page point at the first input still to try.
            int target = 0;
            if (continueWithE)
                for (int i = 0; i < action.keys.Length; i++)
                    if (action.keys[i] == "E") { target = i; break; }
            if (guidePage == PMove && guidePage == guideReached && !guideFreeContinue[PMove])
                target = !LookedAround ? 0 : !Moved ? 1 : !Sprinted ? 2 : -1;
            RectTransform aim = guideFooterCaps.Count > 0 ? (target >= 0 && target < guideFooterCaps.Count ? guideFooterCaps[target].rectTransform : null) : guideFooterLabelRect;
            if (aim == null) attention = false;
            if (attention && !guideAttentionOn) guideAttentionStart = Time.unscaledTime;
            guideAttentionOn = attention;
            bool still = settings != null && settings.NauseaDistortion != 0;
            float t = Time.unscaledTime - guideAttentionStart;
            float pulse = still ? 1f : .5f + .5f * Mathf.Cos(t * 3.4f); // starts bright, ~1.85 s per cycle
            for (int i = 0; i < guideFooterCaps.Count; i++)
            {
                var cap = guideFooterCaps[i]; if (cap == null) continue;
                bool lit = attention && cap.rectTransform == aim;
                cap.color = lit ? Color.Lerp(Surface, new Color(.42f, .34f, .78f, 1f), .35f + .65f * pulse) : Surface;
                var frame = cap.GetComponent<FrameBorder>();
                if (frame != null) { frame.effectColor = lit ? Color.Lerp(Accent, Color.white, .3f + .7f * pulse) : Accent; frame.effectDistance = lit ? new Vector2(2f, -2f) : new Vector2(1.25f, -1.25f); }
            }
            if (guideAttentionChevron == null && guidePanel != null)
            {
                // the white rounded V chevron (thick round-capped strokes), inside the panel in the
                // zone reserved above the footer, pointing down at the control. (The solid triangle is for Journal targets.)
                guideAttentionChevron = GuideChevron(guidePanel, "Guide attention chevron", 30);
                guideAttentionChevron.gameObject.SetActive(false);
                guideAttentionChevron.anchorMin = guideAttentionChevron.anchorMax = new Vector2(0, 1);
                guideAttentionChevron.localEulerAngles = new Vector3(0, 0, -90);
                foreach (var image in guideAttentionChevron.GetComponentsInChildren<Image>(true))
                    image.color = image.name.EndsWith("glow") ? new Color(1, 1, 1, .55f) : Color.white;
            }
            if (guideAttentionChevron == null) return;
            bool showArrow = attention && target >= 0 && target < action.keys.Length
                && action.keys[target] != "Mouse" && !action.keys[target].EndsWith("-click");
            guideAttentionChevron.gameObject.SetActive(false);
            guideKeyArrowCandidate = showArrow ? guideAttentionChevron : null;
            guideKeyArrowTarget = showArrow ? aim.name : "";
            if (!showArrow) return;
            float cx = guideFooterRight.anchoredPosition.x + aim.anchoredPosition.x + (guideFooterCaps.Count > 0 ? aim.sizeDelta.x / 2 : 14);
            float bob = still ? 0 : 3f * Mathf.Sin(t * 5f);
            guideAttentionChevron.anchoredPosition = new Vector2(cx, guideFooterRight.anchoredPosition.y + 17 + bob);
            guideAttentionChevron.SetAsLastSibling();
        }

        private RectTransform guideActionArrow, guideKeyArrowCandidate;
        private string guideKeyArrowTarget;

        private void ClearGuideActionArrow()
        {
            if (guideActionArrow != null) guideActionArrow.gameObject.SetActive(false);
            guideActionArrow = null;
            GuideAttentionTarget = "";
        }

        /// <summary>Selects at most one UI action arrow. Yellow world guidance has its own visibility and fades.</summary>
        private void SelectGuideActionArrow(bool visible)
        {
            ClearGuideActionArrow();
            if (!visible || guideTyping || guideFinishing) return;
            var action = GuideAction(guidePage);
            if (action.done || GuideBlocked(guidePage) != null) return;

            bool mouse = action.keys.Any(key => key.EndsWith("-click"));
            if (mouse)
            {
                for (int i = 0; i < journalHighlightTargets.Count; i++)
                {
                    var target = journalHighlightTargets[i];
                    var button = target != null ? target.GetComponentInParent<Button>() : null;
                    if (button == null || !button.isActiveAndEnabled || !button.interactable) continue;
                    guideActionArrow = journalHighlights[i].Find("Guide highlight arrow") as RectTransform;
                    break;
                }
            }
            else if (guideKeyArrowCandidate != null)
            {
                guideActionArrow = guideKeyArrowCandidate;
                GuideAttentionTarget = guideKeyArrowTarget;
            }

            if (guideActionArrow != null) guideActionArrow.gameObject.SetActive(true);
        }

        private void BuildGuideFooter((string[] keys, string label, bool hold, bool done) action, string signature)
        {
            guideFooterShown = signature;
            foreach (Transform child in guideFooterRight) Destroy(child.gameObject);
            guideKeyFills.Clear(); guideFooterCaps.Clear();
            if (guideFooterRight.GetComponent<CanvasGroup>() == null) guideFooterRight.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            float x = 0;
            // a hold shows [HOLD E] in one keycap (on the first key of the action).
            for (int i = 0; i < action.keys.Length; i++) x += GuideKey(guideFooterRight, action.keys[i], x, i, action.hold && i == 0) + 6;
            if (action.keys.Length > 0) x += 4;
            var label = Text("Guide action label", guideFooterRight, action.done ? "Done" : action.label, x, 0, 400, FooterKey, 21, false);
            guideFooterLabelRect = label.rectTransform;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.color = action.done ? (Color)TrueMark : TextColor;
            float labelWidth = label.GetPreferredValues(label.text).x + 2;
            // a hugging panel is wide enough for Back, Skip and the action at the normal label size.
            guideFooterNeed = 2 * GuidePadX + GuideFooterLeftWidth + GuideFooterMinGap + x + labelWidth;
            guideFooterRight.sizeDelta = new Vector2(x + labelWidth, FooterKey);
            RefitGuide();
            float room = guideWidth - 2 * GuidePadX - GuideFooterLeftWidth - GuideFooterMinGap;
            while (x + labelWidth > room && label.fontSize > 17) { label.fontSize -= 1; labelWidth = label.GetPreferredValues(label.text).x + 2; }
            label.rectTransform.sizeDelta = new Vector2(labelWidth, FooterKey);
            float width = x + labelWidth;
            guideFooterRight.sizeDelta = new Vector2(width, FooterKey);
            guideFooterRight.anchoredPosition = new Vector2(guideWidth - GuidePadX - width, guideFooterRight.anchoredPosition.y);
            PlaceGuideCounter();
        }

        /// <summary>A compact keycap matching the prompt keycaps, with a fill for waits, holds and completion.</summary>
        private float GuideKey(Transform parent, string key, float x, int part, bool hold = false)
        {
            string shown = hold ? HoldKey(key) : key;
            var probe = Text("Keycap probe", parent, shown, 0, 0, 300, FooterKey, 19, false);
            probe.fontStyle = FontStyles.Bold;
            float width = Mathf.Max(FooterKey, probe.GetPreferredValues(shown).x + 20);
            Destroy(probe.gameObject);
            var cap = FramedPanel("Guide key " + key, parent, x, 0, width, FooterKey, Surface);
            cap.raycastTarget = false;
            KeyPressFeedback.Bind(cap, key, hold);
            var frame = cap.GetComponent<FrameBorder>(); if (frame != null) { frame.effectColor = Accent; frame.effectDistance = new Vector2(1.25f, -1.25f); }
            var fill = Panel("Guide key fill", cap.transform, 0, 0, width, FooterKey, new Color(Accent.r, Accent.g, Accent.b, .28f));
            RoundedFill.Apply(fill, cap.sprite, cap.pixelsPerUnitMultiplier); fill.fillAmount = 0; fill.raycastTarget = false;
            if (part >= 0) { guideKeyFills.Add((fill, part)); guideFooterCaps.Add(cap); }
            Text("Key", cap.transform, shown, 0, 0, width, FooterKey, 19, false, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
            return width;
        }

        /// <summary>
        /// The live lesson's objective: the object to guide the player to, its short name, and whether the player is
        /// already aimed at it within reach (or, for the throw, has the Floor 02 veil targeted). Null when the page has
        /// no objective or its action is complete.
        /// </summary>
        private (Transform target, string label, bool ready)? GuideObjective(int page)
        {
            TowerFloor floor = GuideFloor;
            var player = session.Player;
            var targeting = player.ElixirTargeting;
            if (page != PSigil && (!GuideIsAction(page) || guideDone[page] || guideFreeContinue[page] || GuideBlocked(page) != null)) return null;
            bool Aimed(Component c) => c != null && player.Current != null && (player.Current.transform == c.transform || player.Current.transform.IsChildOf(c.transform) || c.transform.IsChildOf(player.Current.transform));
            (Transform, string, bool)? Of(Component c, string label) => c != null ? (c.transform, label, Aimed(c)) : ((Transform, string, bool)?)null;
            var stand = floor.ElixirStand;
            switch (page)
            {
                case PRead: return Of(floor.InscriptionTablet, "Inscription tablet");
                case PObjectLesson: return guideStep == 0 ? Of(floor.InscriptionTablet, "Inscription tablet") : null;
                case PLookElixir: case PPickUp: return stand != null && stand.IsAvailable ? Of(stand, "Elixir") : null;
                case PReturn: return targeting.IsHolding ? Of(stand, "Elixir platform") : null;
                case PSigil: return GuideSigil != null && !GuideSigil.IsRevealed ? (GuideSigil.transform, "Floor 02 \u00B7 Wisdom Veil", targeting.CurrentTarget == GuideSigil) : ((Transform, string, bool)?)null;
                case PThrow:
                    if (!targeting.IsHolding) return stand != null && stand.IsAvailable ? Of(stand, "Elixir") : null;
                    return GuideSigil != null && !GuideSigil.IsRevealed ? (GuideSigil.transform, "Floor 02 \u00B7 Wisdom Veil", targeting.CurrentTarget == GuideSigil) : ((Transform, string, bool)?)null;
                case PChest:
                    if (floor.Chest != null && floor.Chest.IsOpen && floor.Chest.Contents != null && !floor.Chest.Contents.IsCollected)
                        return Of(floor.Chest.Contents, floor.Gemstone != null ? floor.Gemstone.DisplayName : "Gemstone");
                    return Of(floor.Chest, "Treasure chest");
                case PRestore:
                    if (floor.Chest != null && !floor.Chest.IsOpen) return Of(floor.Chest, "Treasure chest");
                    if (floor.Chest != null && floor.Chest.Contents != null && !floor.Chest.Contents.IsCollected) return Of(floor.Chest.Contents, floor.Gemstone != null ? floor.Gemstone.DisplayName : "Gemstone");
                    // The sanctuary's own interaction point (its gem socket), never the room-wide sanctuary hierarchy,
                    // whose combined bounds centre near the middle of the floor (by the inscription).
                    return floor.Sanctuary != null && floor.Sanctuary.Socket != null ? Of(floor.Sanctuary.Socket, "Sanctuary") : Of(floor.Sanctuary, "Sanctuary");
                case PElevator:
                    var panel = floor.GetComponentInChildren<ElevatorPanel>();
                    return panel != null ? (panel.transform, "Elevator", GuideInspectingElevator()) : ((Transform, string, bool)?)null;
                default: return null;
            }
        }

        /// <summary>HUD elements a lesson points out (tracker, Tutorial Log shortcut, Journal icon) and, inside the
        /// Journal, the real tab, entry or control each Journal lesson is about. Null when it is not on screen.</summary>
        private RectTransform GuideHighlightTarget(int page)
        {
            bool live = page == guideReached && !guideDone[page] && !guideFreeContinue[page];
            if (!live) return null;
            int s = guideStep;
            if (screen == "")
            {
                if (GuideRouteHideStep && routeOverlay != null && routeOverlay.gameObject.activeInHierarchy)
                    return routeOverlay.Find("Route overlay backing") as RectTransform;
                if (page == PTrackers && s == 0) return objectivesPanel;
                if (page == PLogInfo) return tutorialLogShortcut;
                if (GuideNeedsJournal()) return journalHudButton;
                return null;
            }
            if (screen != "journal") return null;
            string key = null;
            switch (page)
            {
                case PJournalCheck: key = s <= 1 ? "card:1" : s == 2 ? "tab:2" : "claim:1:0"; break;
                case PNightLight: key = s == 0 ? "tab:3" : s == 1 ? "group:0" : "close"; break;
                case PTrackers: key = s <= 2 ? "gempanel:1" : s == 3 ? "tab:1" : s == 4 ? "gem:" + (GuideFloor.Gemstone != null ? GuideFloor.Gemstone.DisplayName : "Amber") : "close"; break;
                case PRoutesJournal: key = "conn:1"; break;
                case PConnected: key = $"out:1:{GuideRouteFloor}"; break;
                case PPlannerOpen: key = "tab:4"; break;
                case PSelectCurrent: key = s == 0 ? "planner:left" : "startsel:" + session.CurrentFloor; break;
                case PSelectNext: case PSetDest: key = $"graphfloor:{GuideRouteFloor}"; break;
                case PSetStart: key = "graph:anchor"; break;
                case PShowRoute: key = s == 0 ? "plan:toggle" : "close"; break;
            }
            return key != null && journalAnchors.TryGetValue(key, out var r) && r != null ? r : null;
        }

        /// <summary>
        /// Every element the live lesson points at. a lesson about a set of floor circles highlights each
        /// circle (never their shared area). once a context menu is open, the highlight moves from the
        /// floor circle to the exact action required (never the whole menu).
        /// </summary>
        private List<RectTransform> GuideHighlightTargets(int page)
        {
            var list = new List<RectTransform>();
            var single = GuideHighlightTarget(page);
            if (single == null) return list;
            if (screen == "journal" && graphMenu != null && (page == PSetStart || page == PSetDest))
            {
                var action = graphMenu.Find("Graph menu " + (page == PSetStart ? "Set as Start" : "Set as Destination")) as RectTransform;
                if (action != null) { list.Add(action); return list; }
            }
            if (screen == "journal" && journalAnchors.TryGetValue("conn:1", out var area) && single == area)
            {
                // "Check Floor 01's routes": each known route circle of Floor 01, left to right.
                foreach (var pair in journalAnchors.Where(p => p.Key.StartsWith("out:1:") && p.Value != null && p.Value.gameObject.activeInHierarchy).OrderBy(p => p.Value.anchoredPosition.x))
                    list.Add(pair.Value);
                if (list.Count > 0) return list;
            }
            list.Add(single);
            return list;
        }

        private RectTransform guideHighlightTarget, guideHighlightArrow;
        private string guideScrollKey; private float guideScrollGoal = -1, guideScrollTime;
        private bool guideLocksDirty;
        /// <summary>Journal elements the lessons can point at, registered by the Journal builders on every rebuild.</summary>
        private readonly Dictionary<string, RectTransform> journalAnchors = new Dictionary<string, RectTransform>();
        private bool tutorialLogFromJournal;
        public string GuideHighlightName => guideHighlightTarget != null && guideHighlight != null && guideHighlight.gameObject.activeSelf ? guideHighlightTarget.name : null;

        private static bool IsFloorCircle(RectTransform target)
        {
            var image = target != null ? target.GetComponent<Image>() : null;
            return image != null && (image.sprite == KnowledgeVisuals.GradientDisc() || image.sprite == Circle);
        }

        private void UpdateGuideHighlight(List<RectTransform> targets)
        {
            RectTransform target = targets != null && targets.Count > 0 ? targets[0] : null;
            guideHighlightTarget = target;
            Transform parent = target == null ? null : screen == "" ? (Transform)hud : guideLayer;
            // Focused HUD panels share the Journal's inner glow and spotlight. Their targets also
            // drive the existing proximity placement; keyboard actions retain only their key arrow.
            bool hudFocus = target != null && screen == "" && ((target == objectivesPanel && GuideObserving) || GuideRouteHideStep);
            bool journal = target != null && ((parent == guideLayer && screen == "journal") || hudFocus);
            // page 2 (the gemstones and sanctuaries) spotlights the Objectives panel on the HUD.
            if (journal) UpdateGuideSpotlight(targets, hudFocus ? GuideObjectivesDim : GuideSpotlightDim);
            else if (GuideObjectivesIntro) { guideIntroTargets.Clear(); guideIntroTargets.Add(objectivesPanel); UpdateGuideSpotlight(guideIntroTargets, GuideObjectivesDim); }
            else UpdateGuideSpotlight(null, 0);
            UpdateFadingHighlights();
            // every UI target (HUD buttons and panels as well as Journal elements) gets the one refined
            // inner white glow, masked to the element's exact shape and corner radius, on the guide layer. Only 3D world
            // objects keep the golden silhouette.
            bool hudTarget = target != null && parent == hud && guideLayer != null;
            if (!journal && !hudTarget) ClearJournalHighlights(true);
            if (target == null) { if (guideHighlight != null) guideHighlight.gameObject.SetActive(false); return; }
            if (parent == null) return;
            if (journal || hudTarget) { UpdateJournalTargets(targets); if (journal && !hudFocus) ScrollGuideTargetIntoView(target); return; }
            if (parent != hud) { if (guideHighlight != null) guideHighlight.gameObject.SetActive(false); return; }
            if (guideHighlight == null || guideHighlight.name != "Guide highlight " + target.name || guideHighlight.parent != parent)
            {
                if (guideHighlight != null) Destroy(guideHighlight.gameObject);
                var glow = Panel("Guide highlight " + target.name, parent, 0, 0, 10, 10, new Color(.93f, .89f, 1f, 1));
                // floor circles get a circular highlight, never a rectangle.
                bool round = IsFloorCircle(target);
                glow.sprite = round ? EdgeGlowCircle : EdgeGlowRect; glow.type = round ? Image.Type.Simple : Image.Type.Sliced; glow.raycastTarget = false;
                guideHighlight = glow.rectTransform;
                guideHighlight.pivot = new Vector2(.5f, .5f);
                guideHighlight.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                guideHighlight.SetSiblingIndex(target.GetSiblingIndex());
            }
            guideHighlight.gameObject.SetActive(true);
            const float margin = 10;
            var corners = new Vector3[4]; target.GetWorldCorners(corners);
            guideHighlight.position = (corners[0] + corners[2]) / 2;
            Vector3 size = guideHighlight.parent.InverseTransformVector(corners[2] - corners[0]);
            guideHighlight.sizeDelta = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y)) + Vector2.one * 2 * margin;
            if (IsFloorCircle(target)) guideHighlight.sizeDelta = Vector2.one * Mathf.Max(guideHighlight.sizeDelta.x, guideHighlight.sizeDelta.y);
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 2.6f);
            guideHighlight.GetComponent<CanvasGroup>().alpha = .45f + .45f * pulse;
        }

        /// <summary>Clear space between the (de-emphasised) progress counter and the footer groups either side.</summary>
        private const float GuideCounterGap = 18, GuideFooterGrow = 160, GuideCounterSize = 16;
        /// <summary>the gap between [Q] Back and Skip, and the least gap between Skip and the action.</summary>
        public const float GuideSkipInlineGap = 22, GuideFooterMinGap = 24;
        private bool GuideHasBack => guideFooterLeft != null && guideFooterLeft.childCount > 0;
        /// <summary>Skip's x inside the footer row (relative to the left padding).</summary>
        private float GuideSkipLocalX => GuideHasBack ? GuideBackWidth + GuideSkipInlineGap : 0;
        /// <summary>Width of the footer's left group: Back (if any), the gap and Skip.</summary>
        private float GuideFooterLeftWidth => GuideSkipLocalX + GuideSkipWidth;
        private float guideCounterShift;
        /// <summary>Width of the [Q] Back group in the footer (for layout checks).</summary>
        public const float GuideBackWidth = FooterKey + 8 + 60;
        public float GuideCounterShift => guideCounterShift;
        private static Sprite guidePanelSprite;

        /// <summary>The prompt's rounded card, darker and nearly opaque.</summary>
        private static Sprite GuidePanelSprite()
        {
            if (guidePanelSprite != null) return guidePanelSprite;
            const int w = 64, h = 96, r = 14;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Guide panel" };
            Color top = new Color(.10f, .07f, .21f, 1f), bottom = new Color(.02f, .01f, .05f, 1f); // opaque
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
            guidePanelSprite = Sprite.Create(texture, new UnityEngine.Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(r + 2, r + 2, r + 2, r + 2));
            FrameBorder.RegisterCornerRadius(guidePanelSprite, r); // the edge follows this corner exactly
            return guidePanelSprite;
        }

        // ----- Journal target indicator, inner glow and spotlight -----

        private SpotlightDim guideSpotlight;
        private float guideSpotlightAlpha;
        /// <summary>Strong focus outside the current Journal lesson; the card and target remain undimmed.</summary>
        public const float GuideSpotlightDim = .82f;
        public float GuideSpotlightAlpha => guideSpotlightAlpha;
        /// <summary>darkening of the whole screen (scene and HUD) around the Objectives panel on page 2.</summary>
        public const float GuideObjectivesDim = .55f;
        public const int GuideObjectivesPage = 1;
        private readonly List<RectTransform> guideIntroTargets = new List<RectTransform>(1);
        private float guideSpotlightPeak = GuideSpotlightDim;
        /// <summary>Page 2 is on screen in the HUD (first visit or returned to with Q) and the Objectives panel is shown.</summary>
        private bool GuideObjectivesIntro => guideActive && !guideFinishing && guidePage == GuideObjectivesPage && screen == ""
            && guidePanel != null && guidePanel.gameObject.activeInHierarchy && objectivesPanel != null && objectivesPanel.gameObject.activeInHierarchy;
        public bool GuideObjectivesSpotlit => GuideObjectivesIntro && guideSpotlight != null && guideSpotlight.gameObject.activeSelf;
        public SpotlightDim GuideSpotlightGraphic => guideSpotlight;

        /// <summary>The target's exact on-screen shape in <paramref name="space"/>: its rect and corner radius.</summary>
        private (UnityEngine.Rect rect, float radius, float scale) TargetShape(RectTransform target, RectTransform space)
        {
            var corners = new Vector3[4]; target.GetWorldCorners(corners);
            Vector2 a = space.InverseTransformPoint(corners[0]), b = space.InverseTransformPoint(corners[2]);
            var rect = UnityEngine.Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            float scale = target.rect.width > 0 ? rect.width / target.rect.width : 1;
            float half = Mathf.Min(rect.width, rect.height) / 2, radius = 0;
            var image = target.GetComponent<Image>();
            if (IsFloorCircle(target)) radius = half;
            else if (image != null && image.sprite != null && image.type == Image.Type.Sliced && image.sprite.border.x > 0)
            {
                // A 9-sliced rounded sprite: its corner (border less the anti-aliasing pixel) at the image's pixel density,
                // reduced as Unity does when the rect is smaller than both borders.
                float ppu = image.sprite.pixelsPerUnit * image.pixelsPerUnitMultiplier / 100f;
                float border = image.sprite.border.x / ppu;
                float fit = Mathf.Min(1, target.rect.width / (2 * border), target.rect.height / (2 * border));
                radius = Mathf.Max(0, image.sprite.border.x - 1) / ppu * fit * scale;
            }
            return (rect, Mathf.Min(radius, half), scale);
        }

        /// <summary>
        /// every relevant element gets its own highlight (circles stay circles; never one box around a
        /// group). a target inside a context menu (its own top-sorted canvas) is highlighted inside
        /// that menu, which is dimmed around it.
        /// </summary>
        private readonly List<RectTransform> journalHighlights = new List<RectTransform>(), journalHighlightTargets = new List<RectTransform>();

        /// <summary>
        /// Removes the Journal highlights. while the Journal stays open they fade out (the action was
        /// done or the lesson moved on); when it closed, or the guide stops, they go with it at once.
        /// </summary>
        private void ClearJournalHighlights(bool fade)
        {
            fade &= guideActive && screen == journalHighlightScreen;
            foreach (var h in journalHighlights)
                if (h != null) { if (fade) RetireJournalHighlight(h); else Destroy(h.gameObject); }
            if (journalHighlights.Contains(guideHighlight)) guideHighlight = null;
            journalHighlights.Clear(); journalHighlightTargets.Clear();
            if (guideMenuDim != null) Destroy(guideMenuDim.gameObject);
            if (!fade) { foreach (var h in fadingHighlights) if (h != null) Destroy(h.gameObject); fadingHighlights.Clear(); }
        }

        /// <summary>highlights fading out where they were (about .3 s), then destroyed.</summary>
        private readonly List<RectTransform> fadingHighlights = new List<RectTransform>();
        private string journalHighlightScreen;
        public const float GuideHighlightFadeOut = .3f, GuideHighlightFadeIn = .2f;
        public int GuideFadingHighlights => fadingHighlights.Count(h => h != null);

        private void RetireJournalHighlight(RectTransform h)
        {
            if (h == null || fadingHighlights.Contains(h)) return;
            h.name = "Guide highlight (fading)";
            fadingHighlights.Add(h);
        }

        private void UpdateFadingHighlights()
        {
            for (int i = fadingHighlights.Count - 1; i >= 0; i--)
            {
                var h = fadingHighlights[i];
                var group = h != null ? h.GetComponent<CanvasGroup>() : null;
                if (group == null) { if (h != null) Destroy(h.gameObject); fadingHighlights.RemoveAt(i); continue; }
                group.alpha = Mathf.MoveTowards(group.alpha, 0, Time.unscaledDeltaTime / GuideHighlightFadeOut);
                if (group.alpha <= 0) { Destroy(h.gameObject); fadingHighlights.RemoveAt(i); }
            }
        }

        private void UpdateJournalTargets(List<RectTransform> targets)
        {
            bool same = targets.Count == journalHighlightTargets.Count;
            for (int i = 0; same && i < targets.Count; i++)
                same = targets[i] == journalHighlightTargets[i] && journalHighlights[i] != null && journalHighlights[i].parent == HighlightHost(targets[i]);
            if (!same)
            {
                foreach (var h in journalHighlights) if (h != null) RetireJournalHighlight(h);
                if (guideHighlight != null && !journalHighlights.Contains(guideHighlight)) Destroy(guideHighlight.gameObject);
                journalHighlights.Clear(); journalHighlightTargets.Clear();
                foreach (var t in targets) { journalHighlights.Add(CreateJournalHighlight(t)); journalHighlightTargets.Add(t); }
                journalHighlightScreen = screen;
            }
            guideHighlight = journalHighlights[0];
            for (int i = 0; i < targets.Count; i++) UpdateJournalHighlight(journalHighlights[i], targets[i]);
            UpdateMenuDim(targets);
        }

        /// <summary>Where a target's highlight is drawn: the guide layer, or the context menu canvas the target lives on.</summary>
        private Transform HighlightHost(RectTransform target)
        {
            var canvas = target.GetComponentInParent<Canvas>();
            return canvas != null && canvas.overrideSorting && !canvas.isRootCanvas && guideLayer != null && !guideLayer.IsChildOf(canvas.transform)
                ? canvas.transform : guideLayer;
        }

        private RectTransform CreateJournalHighlight(RectTransform target)
        {
            bool round = IsFloorCircle(target);
            var host = HighlightHost(target);
            var root = Panel("Guide highlight " + target.name, host, 0, 0, 10, 10, Color.clear);
            root.raycastTarget = false;
            var r = root.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            var fadeIn = r.gameObject.AddComponent<CanvasGroup>(); fadeIn.blocksRaycasts = false; fadeIn.alpha = 0;
            if (host == guideLayer) r.SetSiblingIndex(guideSpotlight != null ? guideSpotlight.transform.GetSiblingIndex() + 1 : 0);
            else r.SetAsLastSibling();
            // The inner glow lives inside a mask of the target's own shape, so it never leaves its edges.
            var src = target.GetComponent<Image>();
            var mask = Panel("Guide highlight shape", r, 0, 0, 10, 10, Color.white);
            mask.raycastTarget = false;
            Stretch(mask.rectTransform, 0, 0);
            if (round) { mask.sprite = Circle; mask.type = Image.Type.Simple; }
            else if (src != null && src.sprite != null) { mask.sprite = src.sprite; mask.type = src.type; }
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var glow = Panel("Guide inner glow", mask.transform, 0, 0, 10, 10, new Color(1, 1, 1, .6f));
            glow.raycastTarget = false; Stretch(glow.rectTransform, 0, 0);
            if (round) { glow.sprite = InnerGlowCircle(0); glow.type = Image.Type.Simple; }
            else { glow.sprite = InnerGlowSquare(); glow.type = Image.Type.Sliced; }
            // The solid white triangle immediately above the target (outside the mask; never covers the target).
            var arrow = Panel("Guide highlight arrow", r, 0, 0, JournalArrowW, JournalArrowH, Color.white);
            arrow.sprite = GuideTriangleSprite(); arrow.raycastTarget = false;
            arrow.gameObject.SetActive(false);
            var a = arrow.rectTransform;
            a.anchorMin = a.anchorMax = new Vector2(.5f, .5f);
            a.pivot = new Vector2(.5f, 0);
            return r;
        }

        private void UpdateJournalHighlight(RectTransform highlight, RectTransform target)
        {
            if (highlight == null || target == null) return;
            bool round = IsFloorCircle(target);
            var mask = highlight.Find("Guide highlight shape")?.GetComponent<Image>();
            var glow = mask != null ? mask.transform.Find("Guide inner glow")?.GetComponent<Image>() : null;
            var arrow = (RectTransform)highlight.Find("Guide highlight arrow");
            highlight.gameObject.SetActive(true);
            var space = (RectTransform)highlight.parent;
            var shape = TargetShape(target, space);
            highlight.anchoredPosition = shape.rect.center - space.rect.center;
            highlight.sizeDelta = shape.rect.size;
            var src = target.GetComponent<Image>();
            if (!round && mask != null && mask.type == Image.Type.Sliced && src != null)
                mask.pixelsPerUnitMultiplier = src.pixelsPerUnitMultiplier / Mathf.Max(.0001f, shape.scale);
            // A soft white glow along the inside edges, breathing gently (size and position never animate).
            // twice the pace, a smaller swing, a thinner band in proportion to the element but never beyond a fixed
            // maximum (large panels keep a slim edge), and a little softer.
            float breathe = .5f - .5f * Mathf.Cos(Time.unscaledTime * GuideGlowPace);
            float half = Mathf.Min(shape.rect.width, shape.rect.height) / 2;
            float band = GuideInnerGlowBand(half) * Mathf.Lerp(1 - GuideGlowSwing, 1 + GuideGlowSwing, breathe);
            if (glow != null)
            {
                if (round) glow.sprite = InnerGlowCircle(band / Mathf.Max(1f, half));
                else glow.pixelsPerUnitMultiplier = InnerGlowBorder / Mathf.Max(1f, band);
                glow.color = new Color(1, 1, 1, Mathf.Lerp(.6f, .45f, breathe));
            }
            var group = highlight.GetComponent<CanvasGroup>();
            group.alpha = Mathf.MoveTowards(group.alpha, 1, Time.unscaledDeltaTime / GuideHighlightFadeIn);
            GuideInnerGlowLast = band;
            if (arrow == null) return;
            arrow.gameObject.SetActive(false); // Only the shared action selector enables arrows.
            // The triangle points down at the target from just above it (from below, pointing up, near the top edge).
            bool below = DesignRect(target).y < 150;
            float bob = 4f * Mathf.Sin(Time.unscaledTime * 2.6f);
            // Clear of anything attached to the target that sticks out (a NEW badge above a floor circle).
            var full = RectTransformUtility.CalculateRelativeRectTransformBounds(space, target);
            float reach = below ? shape.rect.yMin - full.min.y : full.max.y - shape.rect.yMax;
            float edge = shape.rect.height / 2 + Mathf.Clamp(reach, 0, 40) + 6 + Mathf.Abs(bob);
            arrow.anchoredPosition = new Vector2(0, below ? -edge : edge);
            arrow.localEulerAngles = new Vector3(0, 0, below ? 180 : 0);
            arrow.SetAsLastSibling();
        }

        /// <summary>Inside a context menu, the other actions are dimmed like the Journal around it.</summary>
        private SpotlightDim guideMenuDim;
        private void UpdateMenuDim(List<RectTransform> targets)
        {
            Transform menu = null;
            foreach (var t in targets) { var host = HighlightHost(t); if (host != guideLayer) { menu = host; break; } }
            if (menu == null) { if (guideMenuDim != null) Destroy(guideMenuDim.gameObject); return; }
            if (guideMenuDim == null || guideMenuDim.transform.parent != menu)
            {
                if (guideMenuDim != null) Destroy(guideMenuDim.gameObject);
                var go = new GameObject("Guide menu spotlight", typeof(RectTransform), typeof(CanvasRenderer));
                go.transform.SetParent(menu, false);
                guideMenuDim = go.AddComponent<SpotlightDim>(); guideMenuDim.raycastTarget = false;
                Stretch((RectTransform)go.transform, 0, 0);
            }
            // Above the menu's own items, below its highlights.
            int first = int.MaxValue;
            foreach (var h in journalHighlights) if (h != null && h.parent == menu) first = Mathf.Min(first, h.GetSiblingIndex());
            guideMenuDim.transform.SetSiblingIndex(first == int.MaxValue ? menu.childCount - 1 : Mathf.Max(0, first - 1));
            foreach (var h in journalHighlights) if (h != null && h.parent == menu) h.SetAsLastSibling();
            guideMenuDim.color = new Color(0, 0, 0, guideSpotlightAlpha);
            var holes = new List<(UnityEngine.Rect, float)>();
            foreach (var t in targets)
                if (HighlightHost(t) == menu) { var shape = TargetShape(t, guideMenuDim.rectTransform); holes.Add((shape.rect, shape.radius)); }
            guideMenuDim.SetHoles(holes);
        }

        /// <summary>The highlights currently drawn (one per relevant element).</summary>
        public int GuideHighlightCount { get { int n = 0; foreach (var h in journalHighlights) if (h != null && h.gameObject.activeSelf) n++; return n; } }
        public string[] GuideHighlightTargetNames => journalHighlightTargets.Where(t => t != null).Select(t => t.name).ToArray();
        public int GuideSpotlightHoles => guideSpotlight != null && guideSpotlight.gameObject.activeSelf ? guideSpotlight.HoleCount : 0;

        private void UpdateGuideSpotlight(List<RectTransform> targets, float strength)
        {
            bool on = targets != null && targets.Count > 0;
            float goal = on ? strength : 0;
            // Fades in and out over about .35 s whatever its strength (the last strength paces the fade-out).
            if (on) guideSpotlightPeak = strength;
            guideSpotlightAlpha = Mathf.MoveTowards(guideSpotlightAlpha, goal, Time.unscaledDeltaTime / .35f * Mathf.Max(.01f, guideSpotlightPeak));
            if (guideSpotlightAlpha <= 0.001f && !on)
            {
                if (guideSpotlight != null) guideSpotlight.gameObject.SetActive(false);
                return;
            }
            if (guideLayer == null) return;
            if (guideSpotlight == null)
            {
                // A UI graphic draws only through its CanvasRenderer.
                var go = new GameObject("Guide spotlight", typeof(RectTransform), typeof(CanvasRenderer));
                go.transform.SetParent(guideLayer, false);
                guideSpotlight = go.AddComponent<SpotlightDim>(); guideSpotlight.raycastTarget = false;
                go.AddComponent<ViewportCover>();
            }
            guideSpotlight.gameObject.SetActive(true);
            guideSpotlight.transform.SetAsFirstSibling();
            guideSpotlight.color = new Color(0, 0, 0, guideSpotlightAlpha);
            if (on)
            {
                // Targets drawn on a context menu need no hole here: the menu sits above this dim.
                var holes = new List<(UnityEngine.Rect, float)>();
                foreach (var t in targets)
                    if (HighlightHost(t) == guideLayer) { var shape = TargetShape(t, guideSpotlight.rectTransform); holes.Add((shape.rect, shape.radius)); }
                guideSpotlight.SetHoles(holes);
            }
        }

        private const float JournalArrowW = 46, JournalArrowH = 28, InnerGlowBorder = 31;
        /// <summary>breathing pace (rad/s, twice the original 2.2) and swing (± fraction of the band).</summary>
        public const float GuideGlowPace = 4.4f, GuideGlowSwing = .18f;
        /// <summary>the inner glow's reach, a fraction of the element's half-size, between fixed limits.</summary>
        public const float GuideGlowMinBand = 3f, GuideGlowMaxBand = 12f, GuideGlowBandFraction = .22f;
        public static float GuideInnerGlowBand(float halfSize) => Mathf.Clamp(halfSize * GuideGlowBandFraction, GuideGlowMinBand, GuideGlowMaxBand);
        /// <summary>Checks: the band last drawn (design units).</summary>
        public float GuideInnerGlowLast { get; private set; }
        private static Sprite innerGlowSquare;
        private static readonly Sprite[] innerGlowCircles = new Sprite[32];

        /// <summary>Square-cornered edge glow (brightest at the edge, clear by the border's end), 9-sliced; the mask supplies the shape.</summary>
        private static Sprite InnerGlowSquare()
        {
            if (innerGlowSquare != null) return innerGlowSquare;
            const int n = 64; const float band = InnerGlowBorder;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Guide inner glow" };
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float d = Mathf.Min(Mathf.Min(x + .5f, n - x - .5f), Mathf.Min(y + .5f, n - y - .5f));
                float k = Mathf.Clamp01(1 - d / band);
                tex.SetPixel(x, y, new Color(1, 1, 1, k * k));
            }
            tex.Apply();
            return innerGlowSquare = Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(InnerGlowBorder, InnerGlowBorder, InnerGlowBorder, InnerGlowBorder));
        }

        /// <summary>Circular inner glow whose bright band covers <paramref name="fraction"/> of the radius (32 cached steps).</summary>
        private static Sprite InnerGlowCircle(float fraction)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(.05f, .45f, fraction) * 31), 0, 31);
            if (innerGlowCircles[i] != null) return innerGlowCircles[i];
            const int n = 128;
            float band = Mathf.Lerp(.05f, .45f, i / 31f);
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Guide inner glow circle" };
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float r = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                float k = Mathf.Clamp01(1 - (1 - r) / band);
                tex.SetPixel(x, y, new Color(1, 1, 1, r > 1 ? 0 : k * k));
            }
            tex.Apply();
            return innerGlowCircles[i] = Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(.5f, .5f), 100);
        }

        /// <summary>Once per lesson, eases the Journal's scroll view so the highlighted entry is in view.</summary>
        private void ScrollGuideTargetIntoView(RectTransform target)
        {
            if (journalScroll == null || !target.IsChildOf(journalScroll.content)) return;
            string key = guidePage + ":" + target.name + ":" + journalTab;
            if (key != guideScrollKey)
            {
                guideScrollKey = key; guideScrollTime = 0;
                var content = journalScroll.content; var view = journalScroll.viewport.rect;
                Bounds b = RectTransformUtility.CalculateRelativeRectTransformBounds(content, target);
                float fromTop = content.rect.yMax - b.center.y, overflow = content.rect.height - view.height;
                guideScrollGoal = overflow <= 0 ? -1 : 1 - Mathf.Clamp01((fromTop - view.height / 2) / overflow);
            }
            if (guideScrollGoal < 0 || guideScrollTime > .5f) return;
            guideScrollTime += Time.unscaledDeltaTime;
            journalScroll.verticalNormalizedPosition = Mathf.Lerp(journalScroll.verticalNormalizedPosition, guideScrollGoal, Mathf.Clamp01(guideScrollTime / .5f));
        }

        /// <summary>An element's rectangle in design units (1920x1080, y down).</summary>
        private UnityEngine.Rect DesignRect(RectTransform r)
        {
            var c = new Vector3[4]; r.GetWorldCorners(c);
            Vector2 a = design.InverseTransformPoint(c[0]), b = design.InverseTransformPoint(c[2]);
            var d = design.rect;
            return UnityEngine.Rect.MinMaxRect(a.x - d.xMin, d.yMax - b.y, b.x - d.xMin, d.yMax - a.y);
        }

        private static float OverlapArea(UnityEngine.Rect a, UnityEngine.Rect b)
        {
            float w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return w > 0 && h > 0 ? w * h : 0;
        }

        // ----------------------------------------------------------------- Journal lesson controls

        /// <summary>While a Journal step is live the Journal stays open until the lesson says to close it.</summary>
        private bool GuideLocksJournal => guideActive && !guideFinishing && screen == "journal" && GuideNeedsJournal();

        /// <summary>The tab (and floor to jump to) J opens during a Journal lesson; otherwise the Floors tab.</summary>
        private (int tab, int jump) GuideJournalOpen()
        {
            if (!guideActive || guideFinishing) return (journalTab, 0);
            switch (guideReached)
            {
                case PJournalCheck: return guideStep >= 2 ? (2, 0) : (0, 1);
                case PNightLight: return (3, 0);
                case PTrackers: return guideStep >= 3 ? (1, 0) : (0, 1);
                case PRoutesJournal: case PConnected: case PPlannerOpen: return (0, 1);
                case PSelectCurrent: case PSelectNext: case PSetStart: case PSetDest: case PShowRoute: return (4, 0);
            }
            // otherwise the Journal reopens on the tab it was left on (the Route Planner included).
            return (journalTab, 0);
        }

        private static string JournalTabTopic(int tab) => tab == 0 ? "floors" : tab == 1 ? "gems" : tab == 2 ? "inscriptions" : tab == 3 ? "identity" : "planner";

        /// <summary>
        /// During a Journal lesson only the controls it asks for respond (the required tab, the planner graph and its
        /// buttons, Close when told). Others are switched off without the disabled tint, so nothing dims.
        /// </summary>
        private void ApplyGuideJournalLocks()
        {
            guideLocksDirty = false;
            if (screen != "journal" || overlay == null) return;
            bool on = guideActive && !guideFinishing && GuideNeedsJournal();
            int r = guideReached, s = guideStep;
            string route = GuideRouteFloor.ToString("00"), current = session.CurrentFloor.ToString("00");
            journalAnchors.TryGetValue($"out:1:{GuideRouteFloor}", out var routeCircle);
            foreach (var b in overlay.GetComponentsInChildren<Button>(true))
            {
                if (!on) { b.enabled = true; continue; }
                string n = b.name;
                bool allow = n.StartsWith("New ")
                    || (r == PJournalCheck && s == 2 && n == "Tab Inscriptions")
                    || (r == PNightLight && s == 0 && n == "Tab Night vs. Light")
                    || (r == PTrackers && s == 3 && n == "Tab Gemstones")
                    || (r == PConnected && routeCircle != null && b.transform == routeCircle)
                    || (r == PPlannerOpen && n == "Tab Route Planner")
                    || (r == PSelectCurrent && s > 0 && n == "Start floor " + current)
                    || (r == PSelectNext && n.StartsWith("Graph node " + route))
                    || (r == PSetStart && (n.StartsWith("Graph node 01") || n == "Graph menu Set as Start" || n == "Graph menu Cancel"))
                    || (r == PSetDest && (n.StartsWith("Graph node " + route) || n == "Graph menu Set as Destination" || n == "Graph menu Cancel"))
                    || (r == PShowRoute && s == 0 && n == "Toggle route overlay");
                b.enabled = allow;
            }
        }

        // ----------------------------------------------------------------- objective guidance

        // one guidance family for both states. A cream rounded card with an amber rim, soft warm glow and
        // heavy dark lettering names the target; a tail-less chevron (two strokes meeting at a point) shows the way.
        // On screen the chevron points down at the object; off screen a large cream badge at the edge carries the same
        // chevron pointing towards the target, with the same card beside it. The object itself is softly lit (a warm
        // pulsing light plus a blurred screen-space halo) instead of a hard outline.
        private RectTransform guidePinChevron;
        /// <summary>Direction (screen, y up) the visible-target chevron points; down unless the marker had to move aside.</summary>
        public Vector2 PinDirection { get; private set; } = Vector2.down;
        private RectTransform guidePin, guideEdge, guidePinCard, guideEdgeCard, guideEdgeBadge, guideHalo;
        private CanvasGroup guidePinGroup, guideEdgeGroup;
        private TMP_Text guidePinLabel, guideEdgeLabel;
        private RectTransform guideEdgeArrow;
        private Transform guideGlowTarget;
        private float guidePinAlpha, guideEdgeAlpha, guideGlowAlpha;
        private bool guideTargetOnScreen;
        private static Sprite guideChevronSprite, guideChevronGlowSprite;
        // dark translucent purple card, thin pale-gold border, cream lettering and chevron, feathered cream glow.
        // near-opaque very dark purple card, thin bright gold border, bright gold text and a crisp gold chevron.
        private static readonly Color GuideMarkColor = new Color32(255, 218, 112, 255);     // #FFDA70 chevron
        // a solid gold label with dark purple lettering, unlike any HUD panel.
        private static readonly Color GuideCardFill = new Color32(255, 223, 133, 255);      // #FFDF85, fully opaque
        private static readonly Color GuideCardRim = new Color32(196, 150, 62, 150);        // very subtle darker gold edge
        private static readonly Color GuideShadow = new Color(0f, 0f, 0f, .45f);            // dark rim keeping card/arrow legible on bright scenes
        private const float GuideArrowSize = 120f, GuideArrowGap = 20f; // twice the original marker
        private static readonly Color GuideCardInk = new Color32(46, 24, 74, 255);          // solid rich dark purple lettering
        private static readonly Color GuideCardTop = new Color32(255, 234, 166, 255), GuideCardBottom = new Color32(240, 196, 92, 255); // subtle gold gradient
        private static Material guideLabelMaterial;

        /// <summary>Guidance state for tests: "none", "edge" (off screen), "marker" (visible) or "ready" (aimed, prompt takes over).</summary>
        public string GuideMarkerState { get; private set; } = "none";
        public string GuideMarkerLabel { get; private set; }
        /// <summary>The target's soft tutorial glow is showing.</summary>
        public bool GuideOutlineShown => guideGlowTarget != null && guideGlowAlpha > .02f;
        /// <summary>Checks: the on-screen direction (design units, y up) the edge chevron points.</summary>
        public Vector2 GuideEdgeDirection { get; private set; }

        /// <summary>
        /// Objective guidance for the live lesson:
        ///  - target off screen (or behind): a large pulsing badge at the matching screen edge, its chevron pointing the
        ///    way to turn, with the target's name on a card beside it;
        ///  - target visible: the name card floats above it with a bobbing chevron pointing down, and the object glows;
        ///  - aimed at and within reach (or targeted, for the throw): the card fades and the interaction prompt takes over.
        /// It never moves the camera, stays clear of the tutorial panel and HUD, and disappears as soon as the action is done.
        /// </summary>
        private void UpdateGuideMarker((Transform target, string label, bool ready)? objective)
        {
            var player = session.Player;
            Camera cam = player.ViewCamera;
            if (objective == null || cam == null || objective.Value.target == null)
            {
                // Completed or no objective: guidance is removed at once.
                guidePinAlpha = guideEdgeAlpha = 0; ApplyGuideMarkerAlpha();
                SetGuideGlow(null, default, null, 0);
                GuideMarkerState = "none"; GuideMarkerLabel = null; guideTargetOnScreen = false;
                return;
            }
            var (target, label, ready) = objective.Value;
            EnsureGuideMarker();
            if (GuideMarkerLabel != label)
            {
                GuideMarkerLabel = label;
                SizeGuideCard(guidePinCard, guidePinLabel, label);
                SizeGuideCard(guideEdgeCard, guideEdgeLabel, label);
            }

            Bounds bounds = new Bounds(target.position, Vector3.zero); bool any = false;
            foreach (var r in target.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer || r.name == "Guide outline") continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            // A point target (e.g. an empty sanctuary socket): a small volume around the point itself.
            if (!any) bounds = new Bounds(target.position, Vector3.one * .6f);
            Vector3 anchor = bounds.center + Vector3.up * (bounds.extents.y + .18f);
            Vector3 view = cam.WorldToViewportPoint(anchor);
            Vector3 centreView = cam.WorldToViewportPoint(bounds.center);
            Vector3 local = cam.transform.InverseTransformPoint(bounds.center);
            // Hysteresis: once visible it stays "visible" until clearly leaving the view, so the two states never flicker.
            bool inside = guideTargetOnScreen
                ? centreView.z > 0 && centreView.x > -.01f && centreView.x < 1.01f && centreView.y > -.01f && centreView.y < 1.01f
                : centreView.z > 0 && centreView.x > .05f && centreView.x < .95f && centreView.y > .07f && centreView.y < .93f;
            guideTargetOnScreen = inside;

            // Safe area in design units (y down): below the panel and top HUD, above the bottom HUD and prompts.
            var section = guidePanel != null && guidePanel.gameObject.activeInHierarchy ? GuideSectionRect() : default;
            float top = (section.height > 0 && section.yMin < 300 ? section.yMax : HudTopMargin + 48) + 24;
            // never into the upper-right Objectives panel (or the HP panel's row).
            if (ObjectivesRect.height > 0) top = Mathf.Max(top, ObjectivesRect.yMax + 24 - 70);
            // The bottom edge stays above the enlarged Floor / Journal corner widgets.
            // The left edge keeps clear of the Objectives / Planned Route column.
            float leftClear = Mathf.Max(110, LeftHudRight + 70);
            var safe = UnityEngine.Rect.MinMaxRect(leftClear, top + 70, 1810, Mathf.Min(1080 - 200, CornerHudTop - 70));
            float t = Time.unscaledTime, pulse = .5f + .5f * Mathf.Sin(t * 2.4f);

            string state;
            Vector2 targetPoint = new Vector2(centreView.x * 1920f, (1 - centreView.y) * 1080f); // design, y down
            if (inside)
            {
                state = ready ? "ready" : "marker";
                // The card sits just above the object (never over it); in a side lane when there is no room above.
                float cw = guidePinCard.sizeDelta.x, ch = guidePinCard.sizeDelta.y, gap = 112;
                float tipY = view.z > 0 ? (1 - view.y) * 1080f : targetPoint.y;
                Vector2 c = new Vector2((view.z > 0 ? view.x : centreView.x) * 1920f, tipY - gap - ch / 2);
                if (c.y - ch / 2 < top)
                {
                    c.x = targetPoint.x < 960 ? targetPoint.x + gap + cw / 2 : targetPoint.x - gap - cw / 2;
                    c.y = Mathf.Max(top + ch / 2, targetPoint.y);
                }
                c.x = Mathf.Clamp(c.x, Mathf.Max(leftClear, 40) + cw / 2, 1880 - cw / 2);
                c.y = Mathf.Clamp(c.y, top + ch / 2, CornerHudTop - 20 - ch / 2);
                guidePin.anchoredPosition = new Vector2(c.x, -c.y);
                // Direction recomputed from the card's final position (after clamping) to the object's centre.
                Vector2 to = new Vector2(targetPoint.x - c.x, -(targetPoint.y - c.y)); // y up
                Vector2 d = to.sqrMagnitude > 1f ? to.normalized : Vector2.down;
                PinDirection = d;
                // Card plus arrow stay on screen; if the arrow would leave it, shift both and aim again.
                Vector2 overflow = GuideArrowOverflow(c, d, cw, ch, top);
                if (overflow != Vector2.zero)
                {
                    c -= overflow; guidePin.anchoredPosition = new Vector2(c.x, -c.y);
                    to = new Vector2(targetPoint.x - c.x, -(targetPoint.y - c.y));
                    if (to.sqrMagnitude > 1f) d = to.normalized;
                    PinDirection = d;
                }
                PlaceGuideArrow(guidePinChevron, d, cw, ch, t);
            }
            else
            {
                state = "edge";
                // Which way to turn: in front, towards the projected target; behind, sideways towards the nearer turn.
                Vector2 dir;
                if (centreView.z > .01f) dir = new Vector2((centreView.x - .5f) * 1920f, (centreView.y - .5f) * 1080f);
                else
                {
                    float side = Mathf.Abs(local.x) < .05f ? (GuideEdgeDirection.x >= 0 ? 1 : -1) : Mathf.Sign(local.x);
                    float horizontal = Mathf.Sqrt(local.x * local.x + local.z * local.z);
                    dir = new Vector2(side, Mathf.Clamp(local.y / Mathf.Max(.01f, horizontal), -.25f, .25f)); // mostly sideways: "turn this way"
                }
                if (dir.sqrMagnitude < 1e-6f) dir = Vector2.right;
                dir.Normalize();
                Vector2 smooth = GuideEdgeDirection == Vector2.zero ? dir : ((Vector2)Vector3.Slerp(GuideEdgeDirection, dir, Mathf.Clamp01(Time.unscaledDeltaTime * 14f))).normalized;
                // The card goes to the safe area's border along that direction, kept fully on screen.
                float cw = guideEdgeCard.sizeDelta.x, ch = guideEdgeCard.sizeDelta.y;
                // The true screen edge (not the HUD-lane safe rect), so the card really reads as "off to this side".
                var inner = UnityEngine.Rect.MinMaxRect(40 + cw / 2, safe.yMin + ch / 2, 1880 - cw / 2, safe.yMax - ch / 2);
                Vector2 centre = new Vector2(960, inner.center.y);
                float sx = Mathf.Abs(smooth.x) > 1e-3f ? (smooth.x < 0 ? centre.x - inner.xMin : inner.xMax - centre.x) / Mathf.Abs(smooth.x) : float.MaxValue;
                float sy = Mathf.Abs(smooth.y) > 1e-3f ? (inner.height / 2) / Mathf.Abs(smooth.y) : float.MaxValue;
                Vector2 p = centre + new Vector2(smooth.x, -smooth.y) * Mathf.Min(sx, sy);
                // Never over the Objectives / Planned Route column: slide along the left edge below (or above) it,
                // and only when there is no room either side, step inward past it.
                if (LeftHudRight > 0 && InteractionPromptUI.LeftHudArea.HasValue && p.x - cw / 2 < LeftHudRight + 24)
                {
                    var area = InteractionPromptUI.LeftHudArea.Value;
                    float hudTop = 540f - area.yMax, hudBottom = 540f - area.yMin;
                    if (p.y + ch / 2 > hudTop - 16 && p.y - ch / 2 < hudBottom + 16)
                    {
                        float below = hudBottom + 16 + ch / 2, above = hudTop - 16 - ch / 2;
                        if (below <= inner.yMax && (p.y >= (hudTop + hudBottom) / 2 || above < inner.yMin)) p.y = below;
                        else if (above >= inner.yMin) p.y = above;
                        else p.x = LeftHudRight + 24 + cw / 2;
                    }
                }
                guideEdge.anchoredPosition = new Vector2(p.x, -p.y);
                // Recalculated after placement: from the card's actual position to the target when it is in front.
                Vector2 d = smooth;
                if (centreView.z > .01f)
                {
                    Vector2 to = new Vector2(targetPoint.x - p.x, -(targetPoint.y - p.y));
                    if (to.sqrMagnitude > 1f) d = to.normalized;
                }
                GuideEdgeDirection = d;
                // Same card and arrow as for a visible target: the arrow outside the card, on the side facing the turn.
                Vector2 overflow = GuideArrowOverflow(p, d, cw, ch, safe.yMin);
                if (overflow != Vector2.zero)
                {
                    p -= overflow; guideEdge.anchoredPosition = new Vector2(p.x, -p.y);
                    if (centreView.z > .01f) { Vector2 to = new Vector2(targetPoint.x - p.x, -(targetPoint.y - p.y)); if (to.sqrMagnitude > 1f) d = to.normalized; }
                    GuideEdgeDirection = d;
                }
                PlaceGuideArrow(guideEdgeArrow, d, cw, ch, t);
            }
            GuideMarkerState = state;
            float speed = Time.unscaledDeltaTime * 5f;
            guidePinAlpha = Mathf.MoveTowards(guidePinAlpha, state == "marker" ? 1 : 0, speed);
            guideEdgeAlpha = Mathf.MoveTowards(guideEdgeAlpha, state == "edge" ? 1 : 0, speed * 1.4f);
            ApplyGuideMarkerAlpha(.8f + .2f * pulse);
            // Silhouette glow on the object, breathing gently; softer while aimed so the prompt stays readable.
            float breathe = .5f + .5f * Mathf.Sin(t * 2.2f);
            SetGuideGlow(target, bounds, cam, state == "ready" ? .5f : .78f + .22f * breathe);
        }

        private void ApplyGuideMarkerAlpha(float pulse = 1)
        {
            // no attention fading; only the arrow moves. Alpha is just the show / hide transition.
            if (guidePinGroup != null) guidePinGroup.alpha = guidePinAlpha;
            if (guideEdgeGroup != null) guideEdgeGroup.alpha = guideEdgeAlpha;
        }

        /// <summary>A guidance name card: soft warm glow, golden-orange rim, cream fill, heavy dark centred name.</summary>
        private (RectTransform card, TMP_Text label) GuideCard(Transform parent, string name, float fontSize)
        {
            var card = Rect(name, parent, 0, 0, 300, 64);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, .5f);
            var shade = Panel(name + " shadow", card, 0, 0, 10, 10, GuideShadow);
            shade.sprite = SoftGlow; shade.raycastTarget = false; Stretch(shade.rectTransform, -40, -32);
            var fill = Panel(name + " fill", card, 0, 0, 10, 10, Color.white);
            fill.sprite = RoundedSprite; fill.type = Image.Type.Sliced; fill.raycastTarget = false; Stretch(fill.rectTransform, 0, 0);
            // warm gold, a touch lighter at the top and deeper at the bottom (subtle, not glossy).
            var gradient = fill.gameObject.AddComponent<VerticalGradient>(); gradient.Top = GuideCardTop; gradient.Bottom = GuideCardBottom;
            // Very subtle darker-gold edge, drawn as a hollow ring.
            var rim = fill.gameObject.AddComponent<FrameBorder>();
            rim.effectColor = GuideCardRim; rim.effectDistance = new Vector2(1.5f, -1.5f); rim.useGraphicAlpha = false;
            var label = Text(name + " label", card, "", 0, 0, 10, 10, fontSize, true, TextAlignmentOptions.Center);
            Stretch(label.rectTransform, -28, -8);
            // a thick, readable serif (Libre Baskerville, bold, uppercase) instead of the thin display face;
            // weight comes from the glyphs themselves (SDF dilation), never an outline, glow or shadow.
            if (NarrativeFont != null) label.font = NarrativeFont;
            if (guideLabelMaterial == null)
            {
                guideLabelMaterial = new Material(label.font.material) { name = "Guide marker label" };
                var shader = Shader.Find("TextMeshPro/Mobile/Distance Field"); if (shader != null) guideLabelMaterial.shader = shader;
                guideLabelMaterial.SetFloat("_FaceDilate", .2f);
            }
            label.fontSharedMaterial = guideLabelMaterial;
            label.fontSize = fontSize * .82f; // Baskerville capitals are larger than Cinzel's at the same size
            label.color = GuideCardInk; label.fontStyle = FontStyles.Bold | FontStyles.UpperCase; label.characterSpacing = 3;
            label.textWrappingMode = TextWrappingModes.NoWrap; label.outlineWidth = 0;
            label.raycastTarget = false;
            return (card, label);
        }

        private static void Stretch(RectTransform r, float insetX, float insetY)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, .5f);
            r.offsetMin = new Vector2(insetX, insetY); r.offsetMax = new Vector2(-insetX, -insetY);
        }

        /// <summary>Distance from the card centre to its border along d (y up).</summary>
        private static float GuideCardReach(Vector2 d, float cw, float ch) =>
            Mathf.Min(Mathf.Abs(d.x) > 1e-3f ? (cw / 2) / Mathf.Abs(d.x) : float.MaxValue, Mathf.Abs(d.y) > 1e-3f ? (ch / 2) / Mathf.Abs(d.y) : float.MaxValue);

        /// <summary>Arrow centre offset from the card centre: just outside the border, a constant gap away (diagonals included).</summary>
        private static float GuideArrowOffset(Vector2 d, float cw, float ch)
        {
            float diagonal = 2f * Mathf.Min(Mathf.Abs(d.x), Mathf.Abs(d.y)); // 0 axis-aligned, ~1.4 at 45 degrees
            return GuideCardReach(d, cw, ch) + GuideArrowGap + GuideArrowSize * (.27f + .12f * diagonal);
        }

        /// <summary>Places a guide arrow outside the card, pointing along d, with a gentle push towards the target.</summary>
        private static void PlaceGuideArrow(RectTransform arrow, Vector2 d, float cw, float ch, float time)
        {
            if (arrow == null) return;
            float nudge = 12f * (.5f + .5f * Mathf.Sin(time * 3f));
            arrow.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            arrow.anchoredPosition = d * (GuideArrowOffset(d, cw, ch) + nudge);
        }

        /// <summary>How far (design units, y down) the arrow would leave the screen when the card is centred at c.</summary>
        private static Vector2 GuideArrowOverflow(Vector2 c, Vector2 d, float cw, float ch, float top)
        {
            float r = GuideArrowOffset(d, cw, ch) + 6f, half = GuideArrowSize / 2f;
            Vector2 a = c + new Vector2(d.x, -d.y) * r;
            float ox = a.x - half < 24 ? a.x - half - 24 : a.x + half > 1896 ? a.x + half - 1896 : 0;
            float oy = a.y - half < top ? a.y - half - top : a.y + half > 1056 ? a.y + half - 1056 : 0;
            return new Vector2(ox, oy);
        }

        private static void SizeGuideCard(RectTransform card, TMP_Text label, string text)
        {
            label.text = text;
            float w = Mathf.Max(440, label.GetPreferredValues(text).x + 128);
            card.sizeDelta = new Vector2(w, card.sizeDelta.y);
        }

        private void EnsureGuideMarker()
        {
            if (guideMarker != null) return;
            guideMarker = Rect("Guide marker", hud, 0, 0, 1920, 1080);
            guideMarker.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;

            // B: visible target. Pivot at the chevron tip; card above it.
            guidePin = Rect("Guide marker pin", guideMarker, 0, 0, 1, 1);
            guidePin.pivot = new Vector2(.5f, .5f);
            guidePinGroup = guidePin.gameObject.AddComponent<CanvasGroup>(); guidePinGroup.alpha = 0;
            // The pin is the card's centre; the chevron sits just outside the card, on the side facing the target.
            var pinCard = GuideCard(guidePin, "Guide target panel", 64);
            guidePinCard = pinCard.card; guidePinLabel = pinCard.label;
            guidePinCard.sizeDelta = new Vector2(600, 136);
            guidePinCard.anchoredPosition = Vector2.zero;
            var down = GuideChevron(guidePin, "Guide marker chevron", GuideArrowSize);
            down.anchoredPosition = new Vector2(0, -70); down.localEulerAngles = new Vector3(0, 0, -90);
            guidePinChevron = down;

            // A: off-screen badge at the edge (same cream, rim, glow and chevron) plus the same name card.
            guideEdge = Rect("Guide edge", guideMarker, 0, 0, 1, 1);
            guideEdge.pivot = new Vector2(.5f, .5f);
            guideEdgeGroup = guideEdge.gameObject.AddComponent<CanvasGroup>(); guideEdgeGroup.alpha = 0;
            // Off screen: the same card at the screen edge, with the chevron built into it (no separate badge).
            var edgeCard = GuideCard(guideEdge, "Guide edge card", 64);
            guideEdgeCard = edgeCard.card; guideEdgeLabel = edgeCard.label;
            guideEdgeCard.sizeDelta = new Vector2(560, 136);
            guideEdgeCard.anchoredPosition = Vector2.zero;
            guideEdgeBadge = guideEdgeCard;
            guideEdgeArrow = GuideChevron(guideEdge, "Guide edge arrow", GuideArrowSize);
            guidePinAlpha = guideEdgeAlpha = 0;
            GuideEdgeDirection = Vector2.zero;
        }

        /// <summary>A tail-less chevron pointing right (rotate as needed) over its own soft glow.</summary>
        private static Sprite guideTriangleSprite;
        /// <summary>A crisp, anti-aliased solid triangle pointing down (5:3), for the guide's attention pointer.</summary>
        private static Sprite GuideTriangleSprite()
        {
            if (guideTriangleSprite != null) return guideTriangleSprite;
            const int w = 160, h = 96;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Guide pointer triangle" };
            Vector2 a = new Vector2(4, h - 4), b = new Vector2(w - 4, h - 4), c = new Vector2(w / 2f, 4);
            float Edge(Vector2 p, Vector2 s, Vector2 e) { Vector2 d = (e - s).normalized; return (p.x - s.x) * d.y - (p.y - s.y) * d.x; }
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                Vector2 p = new Vector2(x + .5f, y + .5f);
                float inside = Mathf.Min(Edge(p, a, b), Mathf.Min(Edge(p, b, c), Edge(p, c, a)));
                tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(inside + .5f)));
            }
            tex.Apply();
            return guideTriangleSprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, w, h), new Vector2(.5f, .5f), 100);
        }

        private RectTransform GuideChevron(Transform parent, string name, float size)
        {
            var holder = Rect(name, parent, 0, 0, size, size);
            holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(.5f, .5f);
            var backing = Panel(name + " backing", holder, 0, 0, 10, 10, new Color(GuideCardInk.r, GuideCardInk.g, GuideCardInk.b, .9f));
            backing.sprite = ChevronSprite(true); backing.raycastTarget = false; Stretch(backing.rectTransform, 0, 0);
            var mark = Panel(name + " mark", holder, 0, 0, 10, 10, GuideMarkColor);
            mark.sprite = ChevronSprite(false); mark.raycastTarget = false; Stretch(mark.rectTransform, 0, 0);
            return holder;
        }

        /// <summary>Two thick round-capped strokes meeting at a point on the right; the backing variant is the same shape, a little wider, still crisp.</summary>
        private static Sprite ChevronSprite(bool glow)
        {
            if (!glow && guideChevronSprite != null) return guideChevronSprite;
            if (glow && guideChevronGlowSprite != null) return guideChevronGlowSprite;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = glow ? "Guide chevron glow" : "Guide chevron" };
            Vector2 a = new Vector2(40, 22), b = new Vector2(92, 64), c = new Vector2(40, 106);
            float half = glow ? 14f : 10f, soft = 1.2f;
            float Seg(Vector2 p, Vector2 s, Vector2 e) { Vector2 d = e - s; float k = Mathf.Clamp01(Vector2.Dot(p - s, d) / d.sqrMagnitude); return (p - (s + d * k)).magnitude; }
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                Vector2 p = new Vector2(x + .5f, y + .5f);
                float dist = Mathf.Min(Seg(p, a, b), Seg(p, b, c)) - half;
                float alpha = Mathf.Clamp01(.5f - dist / soft);
                tex.SetPixel(x, y, new Color(1, 1, 1, alpha));
            }
            tex.Apply();
            var sprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(.5f, .5f), 100);
            if (glow) guideChevronGlowSprite = sprite; else guideChevronSprite = sprite;
            return sprite;
        }

        /// <summary>
        /// the objective's outer glow. A thin bright golden line traces the object's visible silhouette and
        /// fades outward into a soft feathered glow (GuideSilhouetteFeature, drawn on screen from the object's own pixels),
        /// so it follows its exact shape from any angle and never covers its surface, textures or inscriptions. It breathes
        /// gently, fades in and out, and only the live objective has it. Null or alpha 0 removes it.
        /// </summary>
        private void SetGuideGlow(Transform target, Bounds bounds, Camera cam, float alpha)
        {
            // a Wisdom Veil gets the elixir-aim surface glow (one shared highlight with aiming) and the
            // golden silhouette traced from its own surface only, never its pillars, so the line runs along the pillars'
            // inner edges and the veil's top and bottom boundaries, following its curve.
            var veil = target != null ? target.GetComponent<WisdomArea>() : null;
            SetGuideVeil(veil);
            if (target != null && target != guideGlowTarget)
            {
                // A new objective: its own renderers, faded in from nothing.
                guideGlowTarget = target;
                guideGlowStrength = 0;
                Presentation.GuideSilhouetteFeature.Targets.Clear();
                Presentation.GuideSilhouetteFeature.Targets.AddRange(GuideGlowRenderers(target));
            }
            float goal = target == null ? 0 : Mathf.Clamp01(alpha);
            guideGlowStrength = Mathf.MoveTowards(guideGlowStrength, goal, Time.unscaledDeltaTime / .3f);
            guideGlowAlpha = guideGlowTarget == null ? 0 : guideGlowStrength;
            if (cam != null) Presentation.GuideSilhouetteFeature.TargetCamera = cam;
            Presentation.GuideSilhouetteFeature.Strength = guideGlowAlpha;
            if (target == null && guideGlowStrength <= 0)
            {
                // Faded out: nothing left drawing.
                guideGlowTarget = null;
                Presentation.GuideSilhouetteFeature.Targets.Clear();
                Presentation.GuideSilhouetteFeature.Strength = 0;
            }
        }

        private float guideGlowStrength;
        private WisdomArea guideVeil;
        /// <summary>Checks: the Wisdom Veil the tutorial is highlighting (null when none).</summary>
        public WisdomArea GuideHighlightedVeil => guideVeil;

        private void SetGuideVeil(WisdomArea veil)
        {
            if (veil == guideVeil) return;
            if (guideVeil != null) guideVeil.SetGuideHighlighted(false);
            guideVeil = veil;
            if (guideVeil != null) guideVeil.SetGuideHighlighted(true);
        }

        /// <summary>Checks: the renderers the objective's silhouette glow traces.</summary>
        public IReadOnlyList<Renderer> GuideGlowTargets => Presentation.GuideSilhouetteFeature.Targets;

        /// <summary>
        /// The solid parts of an objective: its meshes, never particles, text, lines, or flat glow cards and beams (whose
        /// rectangles would show as boxes). A bare point (e.g. a sanctuary socket) uses the small object holding it.
        /// </summary>
        public static List<Renderer> GuideGlowRenderersFor(Transform target) => GuideGlowRenderers(target);
        private static List<Renderer> GuideGlowRenderers(Transform target)
        {
            var list = new List<Renderer>();
            var veilArea = target != null ? target.GetComponent<WisdomArea>() : null;
            if (veilArea != null) { if (veilArea.VeilRenderer != null) list.Add(veilArea.VeilRenderer); return list; }
            Transform root = target;
            for (int up = 0; up < 3 && root != null; up++, root = root.parent)
            {
                list.Clear();
                Bounds b = default; bool any = false;
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (!GuideGlowSolid(r)) continue;
                    list.Add(r);
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                if (list.Count > 0) { if (up > 0 && b.extents.magnitude > 2.5f) list.Clear(); break; }
            }
            return list;
        }

        private static bool GuideGlowSolid(Renderer r)
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer) || r.GetComponent<TMP_Text>() != null || r.name == "Guide outline") return false;
            var materials = r.sharedMaterials;
            bool transparent = false;
            foreach (var m in materials) if (m != null && m.renderQueue >= 2450) transparent = true;
            if (!transparent) return true;
            // See-through parts count only when they are real volumes (glass), not flat cards, halos or beams.
            var filter = r.GetComponent<MeshFilter>();
            var mesh = filter != null ? filter.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
            string n = r.name.ToLowerInvariant();
            if (mesh == null || mesh.vertexCount <= 8 || n.Contains("glow") || n.Contains("halo") || n.Contains("beam") || n.Contains("light") || n.Contains("veil") || n.Contains("aura") || n.Contains("ray")) return false;
            var e = mesh.bounds.extents;
            return Mathf.Min(e.x, Mathf.Min(e.y, e.z)) > .01f;
        }

        /// <summary>Kept for older call sites: the hard hull outline is retired in favour of <see cref="SetGuideGlow"/>.</summary>
        private void SetGuideOutline(Transform target, float alpha) { if (target == null) SetGuideGlow(null, default, null, 0); }

        private void ClearGuideGuidance()
        {
            // The guide is gone, so nothing would finish a fade: the glow is removed at once.
            guideGlowStrength = 0; SetGuideGlow(null, default, null, 0);
            guidePin = guideEdge = guidePinCard = guideEdgeCard = guideEdgeBadge = guideHalo = guidePinChevron = null; guideTargetOnScreen = false;
            guidePinGroup = guideEdgeGroup = null; guidePinLabel = guideEdgeLabel = null; guideEdgeArrow = null;
            guidePinAlpha = guideEdgeAlpha = 0; GuideMarkerState = "none"; GuideMarkerLabel = null;
        }
    }
}
