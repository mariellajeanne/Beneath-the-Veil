using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// the Objectives panel sits in the upper-right corner (where the sanctuary tracker was),
    /// top-aligned with the HP panel and styled like it, hugging its content.
    /// ① Restore the six sanctuaries (diamonds and count) · ② Find your way to Floor 21 · ③ Activate Floor 21's platform.
    /// The Planned Route tracker is independent: middle left, vertically centred, its own content width.
    /// </summary>
    public partial class GameInterface
    {
        public static readonly string[] ObjectiveTexts = { "Restore the six sanctuaries.", "Find your way to Floor 21.", "Awaken the Tower's Heart." };
        public const int ObjectiveUpcoming = 0, ObjectiveActive = 1, ObjectiveDone = 2;
        public const float LeftHudX = 38f, LeftHudGap = 16f, ObjectiveGlowTime = 2.6f;
        private const float ObjCircle = 32, ObjPad = 22, ObjTextGap = 14, ObjFont = 23;

        private RectTransform objectivesPanel;
        private readonly Image[] objectiveCircles = new Image[3], objectiveGlows = new Image[3];
        private readonly TMP_Text[] objectiveNumbers = new TMP_Text[3], objectiveLabels = new TMP_Text[3];
        private readonly int[] objectiveStates = { -1, -1, -1 };
        private readonly float[] objectiveGlowLeft = new float[3];
        private float objectivesContentWidth, objectivesHeight, leftHudWidth;
        private bool ascentSeen;

        public int ObjectiveState(int index) => objectiveStates[index];
        public RectTransform ObjectivesPanel => objectivesPanel;
        /// <summary>Right edge (design units) of the left HUD column, so guidance markers keep clear of it.</summary>
        public float LeftHudRight => routeHudShown && routeOverlay != null && routeOverlay.gameObject.activeInHierarchy ? LeftHudX + leftHudWidth : 0;
        private bool routeHudShown;
        private UnityEngine.Rect routeHudRect;
        /// <summary>Objectives panel (design units, y down) in the upper-right corner.</summary>
        public UnityEngine.Rect ObjectivesRect => objectivesPanel != null && objectivesPanel.gameObject.activeInHierarchy
            ? new UnityEngine.Rect(objectivesPanel.anchoredPosition.x, -objectivesPanel.anchoredPosition.y, objectivesPanel.sizeDelta.x, objectivesPanel.sizeDelta.y) : default;
        /// <summary>The Route Tracker (design units, y down) while it is shown; empty otherwise.</summary>
        public UnityEngine.Rect RouteHudRect => LeftHudRight > 0 ? routeHudRect : default;

        private static readonly Color ObjUpcomingCircle = new Color32(78, 62, 120, 255), ObjUpcomingText = new Color32(160, 148, 200, 255),
            ObjDoneGold = new Color32(255, 206, 96, 255);

        private void BuildObjectivesHud()
        {
            // Width fits the longest objective, its circle and the padding (measured, never a fixed stretch).
            var probe = Text("Objective probe", hud, "", 0, 0, 800, 40, ObjFont, true);
            float longest = 0;
            foreach (string s in ObjectiveTexts) longest = Mathf.Max(longest, probe.GetPreferredValues(s).x);
            Destroy(probe.gameObject);
            objectivesContentWidth = Mathf.Ceil(ObjPad + ObjCircle + ObjTextGap + longest + ObjPad + 4);
            float[] rowY = { 58, 142, 190 };
            objectivesHeight = 236;
            // Same treatment as the HP panel: surface colour, framed border, rounded corners, outer margins.
            var panel = FramedPanel("Objectives panel", hud, 1920 - HudSideMargin - objectivesContentWidth, HudTopMargin, objectivesContentWidth, objectivesHeight, Surface);
            panel.raycastTarget = false;
            objectivesPanel = panel.rectTransform;
            leftHudWidth = objectivesContentWidth;
            var title = Text("Objectives title", objectivesPanel, "OBJECTIVES", ObjPad, 16, objectivesContentWidth - 2 * ObjPad, 32, 22, true);
            title.color = Secondary; title.characterSpacing = 4;
            for (int i = 0; i < 3; i++)
            {
                float y = rowY[i];
                var glow = Panel("Objective glow " + (i + 1), objectivesPanel, ObjPad - 26, y - 26, ObjCircle + 52, ObjCircle + 52, new Color(1, 1, 1, 0));
                glow.sprite = SoftGlow; glow.raycastTarget = false;
                objectiveGlows[i] = glow;
                var circle = Panel("Objective circle " + (i + 1), objectivesPanel, ObjPad, y, ObjCircle, ObjCircle, Color.white);
                circle.sprite = Circle; circle.raycastTarget = false;
                objectiveCircles[i] = circle;
                var number = Text("Objective number", circle.transform, (i + 1).ToString(), 0, 0, ObjCircle, ObjCircle, 19, true, TextAlignmentOptions.Center);
                number.fontStyle=FontStyles.Bold;number.fontWeight=FontWeight.Bold;
                number.fontMaterial.SetFloat("_FaceDilate",.16f);number.UpdateMeshPadding();
                number.raycastTarget = false; objectiveNumbers[i] = number;
                var label = Text("Objective " + (i + 1), objectivesPanel, ObjectiveTexts[i], ObjPad + ObjCircle + ObjTextGap, y - 2, longest + 8, 36, ObjFont, true);
                label.textWrappingMode = TextWrappingModes.NoWrap; label.raycastTarget = false; objectiveLabels[i] = label;
            }
            // Sanctuary progress beneath objective 1: six rounded four-point diamonds and the count.
            float dx = ObjPad + ObjCircle + ObjTextGap;
            sanctuaryGems.Clear();
            for (int i = 0; i < 6; i++)
            {
                var gem = Panel("Sanctuary " + i, objectivesPanel, dx + i * 30, 98, 24, 24, DormantSanctuary);
                gem.sprite = KnowledgeVisuals.RestoredDiamond(); gem.preserveAspect = true; gem.raycastTarget = false;
                sanctuaryGems.Add(gem);
            }
            progress = Text("Restored count", objectivesPanel, "0 / 6", dx + 6 * 30 + 8, 92, 80, 36, 22, true);
            progress.textWrappingMode = TextWrappingModes.NoWrap;
            PlaceLeftHud(false, 0, 0, true);
        }

        /// <summary>Objective states from real progress; an objective that becomes active glows briefly.</summary>
        private void RefreshObjectives()
        {
            if (objectivesPanel == null || session == null) return;
            if (session.Cinematic) ascentSeen = true;
            bool all = session.RestoredCount >= 6, on21 = session.CurrentFloor == 21, ascended = ascentSeen || screen == "ending";
            int[] next =
            {
                all ? ObjectiveDone : ObjectiveActive,
                // An early visit to Floor 21 does not count: the way there matters once all six are restored.
                !all ? ObjectiveUpcoming : (on21 || ascended) ? ObjectiveDone : ObjectiveActive,
                ascended ? ObjectiveDone : all && on21 ? ObjectiveActive : ObjectiveUpcoming,
            };
            for (int i = 0; i < 3; i++)
            {
                if (next[i] == objectiveStates[i]) continue;
                if (objectiveStates[i] == ObjectiveUpcoming && next[i] == ObjectiveActive) objectiveGlowLeft[i] = ObjectiveGlowTime;
                objectiveStates[i] = next[i];
                Color circle = next[i] == ObjectiveDone ? ObjDoneGold : next[i] == ObjectiveActive ? Color.white : ObjUpcomingCircle;
                Color text = next[i] == ObjectiveDone ? ObjDoneGold : next[i] == ObjectiveActive ? Color.white : ObjUpcomingText;
                objectiveCircles[i].color = circle;
                objectiveNumbers[i].color = next[i] == ObjectiveUpcoming ? Color.white : Ink;
                objectiveLabels[i].color = text;
            }
        }

        /// <summary>Activation glow of a newly active objective.</summary>
        private void UpdateObjectives()
        {
            if (objectivesPanel == null) return;
            RefreshObjectives();
            for (int i = 0; i < 3; i++)
            {
                if (objectiveGlowLeft[i] <= 0) { if (objectiveGlows[i].color.a != 0) objectiveGlows[i].color = new Color(1, 1, 1, 0); continue; }
                objectiveGlowLeft[i] -= Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(objectiveGlowLeft[i] / ObjectiveGlowTime);
                float pulse = .5f + .5f * Mathf.Sin((ObjectiveGlowTime - objectiveGlowLeft[i]) * 5f);
                objectiveGlows[i].color = new Color(1f, .93f, .72f, .75f * k * (.55f + .45f * pulse));
            }
        }

        /// <summary>Top of the free left column: below the HP panel (and its LOW HP warning when shown).</summary>
        private float LeftHudMinTop => lowVitality != null && lowVitality.gameObject.activeSelf ? 262f : 142f;
        private float LeftHudMaxBottom => CornerHudTop - 18f;
        /// <summary>Height available to the Planned Route panel beneath the objectives.</summary>
        private float RouteHudMaxHeight => LeftHudMaxBottom - LeftHudMinTop;

        /// <summary>
        /// Objectives stay in the upper-right corner; the Route Tracker, when shown, is vertically centred
        /// at the middle left at its own width (no shared width, no stacking). Returns the route panel's top.
        /// </summary>
        private float PlaceLeftHud(bool routeShown, float routeHeight, float routeWidth, bool snap = false)
        {
            if (objectivesPanel != null)
            {
                objectivesPanel.sizeDelta = new Vector2(objectivesContentWidth, objectivesHeight);
                objectivesPanel.anchoredPosition = new Vector2(1920 - HudSideMargin - objectivesContentWidth, -HudTopMargin);
                // Interaction prompts (the elevator destination card) never cover the Objectives panel.
                InteractionPromptUI.RightHudArea = UnityEngine.Rect.MinMaxRect(1920 - HudSideMargin - objectivesContentWidth - 960f - 8, 540f - (HudTopMargin + objectivesHeight) - 8, 960f - HudSideMargin + 8, 540f - HudTopMargin + 8);
            }
            routeHudShown = routeShown;
            if (!routeShown) { InteractionPromptUI.LeftHudArea = null; routeHudRect = default; return OverlayTop(routeHeight); }
            leftHudWidth = routeWidth;
            float top = Mathf.Clamp((1080f - routeHeight) / 2f, LeftHudMinTop, Mathf.Max(LeftHudMinTop, LeftHudMaxBottom - routeHeight));
            routeHudRect = new UnityEngine.Rect(LeftHudX, top, routeWidth, routeHeight);
            InteractionPromptUI.LeftHudArea = UnityEngine.Rect.MinMaxRect(LeftHudX - 960f - 8, 540f - (top + routeHeight) - 8, LeftHudX + routeWidth - 960f + 8, 540f - top + 8);
            return top;
        }
    }
}
