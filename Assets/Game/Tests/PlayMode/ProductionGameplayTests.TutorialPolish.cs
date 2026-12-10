using System.Collections;
using System.Linq;
using System.Reflection;
using BeneathTheVeil.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace BeneathTheVeil.Tests
{
    public partial class ProductionGameplayTests
    {
        // UI action arrows are restricted independently of the yellow world-direction chevrons.
        internal static int VisibleTutorialActionArrows(GameInterface ui) => ui.GetComponentsInChildren<RectTransform>(true)
            .Count(r => r.gameObject.activeInHierarchy && (r.name == "Guide attention chevron"
                || r.name == "Guide highlight arrow"));

        private static RectTransform WorldGuideArrow(GameInterface ui, string name) =>
            ui.GetComponentsInChildren<RectTransform>(true).Single(r => r.name == name);

        private static void AssertWorldGuideArrow(GameInterface ui, string name)
        {
            var arrow = WorldGuideArrow(ui, name);
            Assert.That(arrow.gameObject.activeInHierarchy, Is.True, name + " must not be suppressed by UI input selection");
            Assert.That(arrow.GetComponentInParent<CanvasGroup>().alpha, Is.GreaterThan(.9f));
            Assert.That(VisibleTutorialActionArrows(ui), Is.LessThanOrEqualTo(1));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Guide_WorldDirectionRemainsIndependentOnEveryObjective(
            [Values(GameInterface.PRead, GameInterface.PLookElixir, GameInterface.PPickUp, GameInterface.PReturn,
                GameInterface.PSigil, GameInterface.PThrow, GameInterface.PChest, GameInterface.PRestore,
                GameInterface.PElevator, GameInterface.PObjectLesson)] int page)
        {
            var ui = game.Interface;
            ui.StopGuide(); ui.ClearNotifications();
            Floor.WisdomArea.RevealInstant();
            if (page == GameInterface.PReturn || page == GameInterface.PThrow)
                game.Player.ElixirTargeting.PickUp(Floor.ElixirStand);
            if (page == GameInterface.PRestore) Floor.Chest.RestoreState(true, true);
            // Keep the throw's render fixture untargeted; the real-action walkthrough separately
            // verifies its prompt takeover once the veil is actually targeted.
            if (page == GameInterface.PThrow) game.Player.ElixirTargeting.enabled = false;
            ui.RestoreGuide(page + 1);
            var method = typeof(GameInterface).GetMethod("GuideObjective", BindingFlags.Instance | BindingFlags.NonPublic);
            var value = method.Invoke(ui, new object[] { page });
            Assert.That(value, Is.Not.Null, "This lesson must have a physical objective");
            var objective = ((Transform target, string label, bool ready))value;
            var renderers = objective.target.GetComponentsInChildren<Renderer>()
                .Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
            var bounds = new Bounds(objective.target.position, Vector3.one * .6f);
            if (renderers.Length > 0)
            {
                bounds = renderers[0].bounds;
                foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            }
            Stage(new Vector3(-4.4f, .05f, 0));
            Vector3 eye = game.Player.ViewCamera.transform.position;
            Aim(eye * 2 - bounds.center);
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(ui.GuidePage, Is.EqualTo(page));
            Assert.That(ui.GuideMarkerState, Is.EqualTo("edge"));
            Assert.That(ui.GuideMarkerLabel, Is.EqualTo(objective.label));
            AssertWorldGuideArrow(ui, "Guide edge arrow");
            if (page == GameInterface.PElevator) Capture("RestoredElevatorDirection", 1280, 720);

            Aim(bounds.center);
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(ui.GuideMarkerState, Is.EqualTo("marker"));
            AssertWorldGuideArrow(ui, "Guide marker chevron");
            if (ui.GuideTyping) yield return Press(Key.Enter, .04f);
            yield return null;
            AssertWorldGuideArrow(ui, "Guide marker chevron");
            if (page == GameInterface.PRead)
            {
                Assert.That(ui.GuideAttentionTarget, Is.EqualTo("Guide key E"));
                Assert.That(VisibleTutorialActionArrows(ui), Is.EqualTo(1), "The E arrow can coexist with yellow physical guidance");
                Capture("RestoredWorldAndKeyDirections", 1280, 720);
            }
            if (page == GameInterface.PElevator) Capture("RestoredElevatorTarget", 1280, 720);
            ui.StopGuide(); yield return null;
            Assert.That(ui.GuideMarkerState, Is.EqualTo("none"));
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Any(r => r.name == "Guide marker chevron" || r.name == "Guide edge arrow"), Is.False);
        }

        [UnityTest]
        public IEnumerator Guide_CollectibleGemstoneKeepsItsWorldDirection([Values(GameInterface.PChest, GameInterface.PRestore)] int page)
        {
            var ui = game.Interface;
            ui.StopGuide(); Floor.WisdomArea.RevealInstant(); Floor.Chest.RestoreState(true, false);
            ui.RestoreGuide(page + 1);
            Stage(new Vector3(-4.4f, .05f, 0));
            Aim(game.Player.ViewCamera.transform.position * 2 - Floor.Chest.Contents.transform.position);
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(ui.GuideMarkerLabel, Is.EqualTo(Floor.Gemstone.DisplayName));
            AssertWorldGuideArrow(ui, "Guide edge arrow");
            Aim(Floor.Chest.Contents.transform.position);
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(ui.GuideMarkerState, Is.EqualTo("marker"));
            AssertWorldGuideArrow(ui, "Guide marker chevron");
        }

        [UnityTest]
        public IEnumerator Guide_HealingAndCheckpointPagesAreConciseAndManual()
        {
            var ui = game.Interface;
            ui.ClearNotifications(); ui.RestoreGuide(GameInterface.PRecover + 1);
            yield return null; yield return null;
            Assert.That(GameInterface.GuidePageCount, Is.EqualTo(34));
            Assert.That(GuidePart("Guide text").text, Is.EqualTo("Interact with any restored sanctuary to fully replenish your HP."));
            yield return Press(Key.Enter, .1f);
            Assert.That(ui.GuidePage, Is.EqualTo(GameInterface.PRecover), "Revealing never continues");
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.That(ui.GuidePage, Is.EqualTo(GameInterface.PRecover), "Healing waits for a fresh Next press");
            Capture("TutorialHealing", 1280, 720);
            yield return GuideContinue(GameInterface.PCheckpoint);
            string text = GuidePart("Guide text").text;
            Assert.That(text, Is.EqualTo("Restored sanctuaries also serve as <b>checkpoints</b>, allowing you to recover from death twice. Your third death, or dying without a single restored sanctuary, ends your journey."));
            Assert.That(text, Does.Not.Contain("restart"));
            yield return Press(Key.Enter, .1f);
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.That(ui.GuidePage, Is.EqualTo(GameInterface.PCheckpoint));
            Capture("TutorialCheckpoints", 1280, 720);
            yield return GuideContinue(GameInterface.PElevator);
        }

        [UnityTest]
        public IEnumerator Guide_LegacySavesResumeTheSameLesson([Values(19, 20, 21, 22, 35)] int savedPage)
        {
            var ui = game.Interface;
            ui.RestoreGuide(savedPage, 0);
            yield return null; yield return null;
            int expected = savedPage >= 20 ? savedPage - 2 : savedPage - 1;
            Assert.That(ui.GuideReached, Is.EqualTo(expected));
            int currentSave = ui.GuideSaveValue;
            ui.RestoreGuide(currentSave, GameInterface.GuideLayoutVersion);
            yield return null; yield return null;
            Assert.That(ui.GuideReached, Is.EqualTo(expected), "Current saves must not shift twice");
        }

        [UnityTest]
        public IEnumerator Guide_ActionsAdvanceWhileNotificationsRemain([Values(GameInterface.PChest, GameInterface.PRestore)] int page)
        {
            var ui = game.Interface;
            ui.ClearNotifications(); ui.RestoreGuide(page + 1);
            yield return null; yield return null;
            ui.Notify("Accomplishment", "This notification finishes independently of the tutorial.", "milestone");
            yield return null; yield return null;
            var field = typeof(GameInterface).GetField("noticeGroup", BindingFlags.Instance | BindingFlags.NonPublic);
            var notice = (CanvasGroup)field.GetValue(ui);
            Assert.That(notice, Is.Not.Null);
            if (page == GameInterface.PChest) Floor.Chest.RestoreState(true, true);
            else Floor.Sanctuary.RestoreInstant();
            yield return null; yield return null;
            Assert.That(ui.GuidePage, Is.EqualTo(page == GameInterface.PChest ? GameInterface.PTrackers : GameInterface.PRecover));
            Assert.That(ui.GuidePanelVisible, Is.True, "The next instruction is already presented");
            Assert.That(field.GetValue(ui), Is.SameAs(notice), "The notification is not dismissed or replaced");
            Assert.That(notice.gameObject.activeInHierarchy, Is.True);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Guide_RouteHideSpotlightsActivePanelAndRestoresLayout([Values(2, 5)] int stops)
        {
            var ui = game.Interface;
            var monitor = ui.gameObject.AddComponent<TutorialActionArrowMonitor>(); monitor.Interface = ui;
            var route = ui.PlannedRoute;
            int previous = 1;
            foreach (int next in new[] { 16, 4, 17, 11 }.Take(stops - 1))
            {
                game.ObserveRoutes(previous);
                Assert.That(route.Add(next, game.Knowledge, 1), Is.True);
                previous = next;
            }
            route.Visible = false;
            ui.ClearNotifications(); ui.RestoreGuide(GameInterface.PShowRoute + 1);
            yield return null; yield return null;
            yield return Press(Key.J, .1f);
            Assert.That(ui.JournalTab, Is.EqualTo(4));
            Click("Toggle route overlay");
            yield return null; yield return null;
            Assert.That(route.Visible, Is.True);
            yield return Press(Key.J, .1f);
            yield return null; yield return null;
            Assert.That(ui.GuideStep, Is.EqualTo(2));
            for (float t = 0; t < 8 && ui.GuideTyping; t += Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(.5f);

            Assert.That(ui.GuideHighlightTargetNames, Is.EqualTo(new[] { "Route overlay backing" }));
            Assert.That(ui.GuideAttentionTarget, Is.EqualTo("Guide key R"));
            Assert.That(VisibleTutorialActionArrows(ui), Is.EqualTo(1));
            var panel = ui.GetComponentsInChildren<RectTransform>().Single(r => r.name == "Route overlay backing");
            var dim = ui.GuideSpotlightGraphic;
            Assert.That(dim.isActiveAndEnabled, Is.True);
            Assert.That(ui.GuideSpotlightAlpha, Is.EqualTo(GameInterface.GuideObjectivesDim).Within(.01f));
            Assert.That(dim.HoleCount, Is.EqualTo(1), "Only the active route is cut out of the background dim");
            var corners = new Vector3[4]; panel.GetWorldCorners(corners);
            Vector2 a = dim.rectTransform.InverseTransformPoint(corners[0]);
            Vector2 b = dim.rectTransform.InverseTransformPoint(corners[2]);
            var hole = dim.Holes[0].rect;
            Assert.That(hole.xMin, Is.EqualTo(Mathf.Min(a.x, b.x)).Within(.5f));
            Assert.That(hole.xMax, Is.EqualTo(Mathf.Max(a.x, b.x)).Within(.5f));
            Assert.That(hole.yMin, Is.EqualTo(Mathf.Min(a.y, b.y)).Within(.5f));
            Assert.That(hole.yMax, Is.EqualTo(Mathf.Max(a.y, b.y)).Within(.5f));
            Assert.That(dim.transform.GetSiblingIndex(), Is.LessThan(ui.GuidePanelRect.GetSiblingIndex()), "The instruction stays undimmed");
            var instruction = ui.GuideSectionRect(); var activeRoute = ui.RouteHudRect;
            Assert.That(instruction.Overlaps(activeRoute), Is.False);
            float dx = Mathf.Max(0, Mathf.Max(instruction.xMin - activeRoute.xMax, activeRoute.xMin - instruction.xMax));
            float dy = Mathf.Max(0, Mathf.Max(instruction.yMin - activeRoute.yMax, activeRoute.yMin - instruction.yMax));
            Assert.That(new Vector2(dx, dy).magnitude, Is.LessThanOrEqualTo(GameInterface.GuideTargetGap + 13), "Close to the route, with only the shared placement slack");
            Assert.That(instruction.Overlaps(ui.ObjectivesRect), Is.False);
            Assert.That(instruction.xMin >= 0 && instruction.yMin >= 0 && instruction.xMax <= 1920 && instruction.yMax <= 1080, Is.True);
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1200), new Vector2Int(2560, 1080) })
                Capture($"GuideActiveRoute_{stops}Stops_{size.x}x{size.y}", size.x, size.y);

            yield return Press(Key.R, .1f);
            yield return GuideWaitPage(GameInterface.PLogInfo, 2, "R immediately completes the route lesson");
            yield return new WaitForSecondsRealtime(.6f);
            Assert.That(route.Visible, Is.False);
            Assert.That(ui.GuideSpotlightAlpha, Is.EqualTo(0).Within(.001f));
            Assert.That(ui.GuideHighlightTargetNames, Does.Not.Contain("Route overlay backing"));
            Assert.That(ui.GuideHighlightTargetNames, Does.Contain("Tutorial log shortcut"));
            Assert.That(monitor.Maximum, Is.EqualTo(1), "No route arrow appears beside the R-key arrow");
        }

        [UnityTest]
        public IEnumerator Guide_ArrowSelectionSeparatesKeyboardMouseAndObservation()
        {
            var ui = game.Interface;
            var monitor = ui.gameObject.AddComponent<TutorialActionArrowMonitor>(); monitor.Interface = ui;
            game.Read(1);
            var step = typeof(GameInterface).GetField("guideStep", BindingFlags.Instance | BindingFlags.NonPublic);
            var locks = typeof(GameInterface).GetField("guideLocksDirty", BindingFlags.Instance | BindingFlags.NonPublic);
            ui.RestoreGuide(GameInterface.PNightLight + 1); ui.Journal(3); step.SetValue(ui, 2);
            locks.SetValue(ui, true);
            yield return null; yield return null;
            yield return Press(Key.Enter, .1f);
            Assert.That(ui.GuideAttentionTarget, Is.EqualTo("Guide key J"));
            Assert.That(VisibleTutorialActionArrows(ui), Is.EqualTo(1));
            Assert.That(ui.GuideHighlightCount, Is.GreaterThan(0), "Close keeps its contextual highlight");
            ui.RestoreGuide(GameInterface.PJournalCheck + 1); ui.Journal(0); step.SetValue(ui, 2);
            locks.SetValue(ui, true);
            yield return null; yield return null;
            yield return Press(Key.Enter, .1f);
            Assert.That(ui.GuideAttentionTarget, Is.Empty, "Mouse actions never point to keycaps");
            Assert.That(VisibleTutorialActionArrows(ui), Is.EqualTo(1));
            Assert.That(ui.GetComponentsInChildren<RectTransform>().Single(r => r.name == "Guide highlight arrow").gameObject.activeInHierarchy, Is.True);
            ui.RestoreGuide(GameInterface.PSelectCurrent + 1); ui.Journal(4);
            yield return null; yield return null;
            Assert.That(VisibleTutorialActionArrows(ui), Is.Zero, "Passive text reveal keeps only the highlight");
            yield return Press(Key.Enter, .1f);
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(ui.GuideAttentionTarget, Is.EqualTo("Guide key E"));
            Assert.That(VisibleTutorialActionArrows(ui), Is.EqualTo(1));
            ui.StopGuide(); yield return null;
            Assert.That(VisibleTutorialActionArrows(ui), Is.Zero);
            Assert.That(monitor.Maximum, Is.EqualTo(1), "Fading highlights and page transitions never overlap arrows");
        }
    }

    public sealed class TutorialActionArrowMonitor : MonoBehaviour
    {
        public GameInterface Interface;
        public int Maximum { get; private set; }
        private void LateUpdate()
        {
            if (Interface != null) Maximum = Mathf.Max(Maximum, ProductionGameplayTests.VisibleTutorialActionArrows(Interface));
        }
    }
}
