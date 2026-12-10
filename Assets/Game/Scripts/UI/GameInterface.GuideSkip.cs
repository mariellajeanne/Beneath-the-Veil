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
    /// The secondary [HOLD X] Skip Tutorial control is part of the guided
    /// tutorial panel's footer row ([Q] Back, a modest gap, then Skip; the action on the right), no longer a floating
    /// card. A continuous one-second hold fills its HOLD X keycap (only that keycap) and skips the
    /// tutorial without a popup.
    /// </summary>
    public partial class GameInterface
    {
        public const float GuideSkipHold = 1f, GuideSkipHeight = FooterKey;
        private const float GuideSkipReset = .3f;
        private RectTransform guideSkip;
        private Image guideSkipFill;
        private float guideSkipProgress;
        private bool guideSkipBelow = true, guideSkipping;

        /// <summary>Checks: the control, its hold progress (0-1) and whether it sits below the panel.</summary>
        public RectTransform GuideSkipRect => guideSkip;
        public float GuideSkipProgress => guideSkipProgress;
        public bool GuideSkipBelow => guideSkipBelow;

        private void EnsureGuideSkip()
        {
            if (guideSkip != null || guidePanel == null) return;
            // a footer group like [Q] Back (keycap plus secondary label), inside the panel.
            guideSkip = Rect("Guide skip", guidePanel, 0, 0, 100, FooterKey);
            var keyRow = Rect("Guide skip key", guideSkip, 0, 0, 200, FooterKey);
            float key = GuideKey(keyRow, "X", 0, -1, true);
            keyRow.sizeDelta = new Vector2(key, FooterKey);
            // The hold progress lives only inside the HOLD X keycap: its own rounded fill, as on the footer's held keys.
            guideSkipFill = keyRow.GetComponentsInChildren<Image>(true).First(i => i.name == "Guide key fill");
            var label = Text("Guide skip label", guideSkip, "Skip Tutorial", key + 8, 0, 200, FooterKey, 21, false);
            label.color = Secondary; label.textWrappingMode = TextWrappingModes.NoWrap;
            float labelW = Mathf.Ceil(label.GetPreferredValues(label.text).x) + 2;
            label.rectTransform.sizeDelta = new Vector2(labelW, FooterKey);
            guideSkip.sizeDelta = new Vector2(key + 8 + labelW, FooterKey);
        }

        private float GuideSkipWidth => guideSkip != null ? guideSkip.sizeDelta.x : 0;

        /// <summary>Shows the control with the panel (it is part of the panel's footer) and runs the hold.</summary>
        private void UpdateGuideSkip(bool visible)
        {
            if (!visible || guidePanel == null) { if (guideSkip != null) guideSkip.gameObject.SetActive(false); guideSkipProgress = 0; return; }
            EnsureGuideSkip();
            guideSkip.gameObject.SetActive(true);
            var keyboard = Keyboard.current;
            bool held = keyboard != null && keyboard.xKey.isPressed && !TypingInField();
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            // A continuous hold fills it; letting go early drains it smoothly.
            guideSkipProgress = held ? Mathf.Min(1, guideSkipProgress + dt / GuideSkipHold) : Mathf.MoveTowards(guideSkipProgress, 0, dt / GuideSkipReset);
            guideSkipFill.fillAmount = guideSkipProgress;
            guideSkipFill.SetVerticesDirty();
            if (held && guideSkipProgress >= 1) SkipGuideByHold();
        }

        /// <summary>Whether a text field (e.g. Journal notes) has the keyboard: X is then typed, never a skip.</summary>
        private static bool TypingInField()
        {
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            var field = selected != null ? selected.GetComponent<TMP_InputField>() : null;
            return field != null && field.isFocused;
        }

        /// <summary>
        /// Ends the tutorial at once for play (restrictions and locks lifted immediately) while its panels, highlights,
        /// markers and overlays fade out together. Progress, discoveries and items are untouched; the Tutorial Log and
        /// contextual lessons stay available.
        /// </summary>
        private void SkipGuideByHold()
        {
            guideSkipping = true;
            FinishGuide();
            Notify("Tutorial skipped", "Open Tutorials with T whenever you need guidance.", "reset");
        }

        /// <summary>The fade of a hold skip: the whole guide layer and the 3D guidance together.</summary>
        private void FadeSkippedGuide(float alpha)
        {
            if (!guideSkipping) return;
            if (guideLayer != null)
            {
                var group = guideLayer.GetComponent<CanvasGroup>();
                if (group == null) { group = guideLayer.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false; }
                group.alpha = alpha;
            }
        }

        private void EndSkipFade()
        {
            guideSkipping = false; guideSkipProgress = 0;
            if (guideSkip != null) Destroy(guideSkip.gameObject);
            guideSkip = null; guideSkipFill = null; guideSectionPlaced = false;
            if (guideLayer != null) { var group = guideLayer.GetComponent<CanvasGroup>(); if (group != null) group.alpha = 1; }
        }

        /// <summary>the gap between the tutorial section and the element it explains.</summary>
        public const float GuideTargetGap = 20f;
        /// <summary>Top of the Journal's content area (below its tabs); with Left/Right/Bottom, the section's bounds there.</summary>
        public const float JournalContentTop = 300f;
        private const float GuideStickSlack = 12f;
        private UnityEngine.Rect guidePanelAt;
        private bool guideSkipLeft, guideSectionPlaced, guideSectionHud;
        /// <summary>Checks: the Skip control is aligned with the panel's left edge (else its right edge).</summary>
        public bool GuideSkipOnLeft => guideSkipLeft;

        private struct GuideSection { public UnityEngine.Rect panel, skip; public bool skipAbove, skipLeft; }

        private GuideSection SectionAt(float px, float py, bool skipAbove)
        {
            // Skip is inside the panel's footer, so the section is the panel itself.
            float pw = guideWidth, ph = guidePanelHeight, sw = GuideSkipWidth, sh = GuideSkipHeight;
            bool left = true;
            var panel = new UnityEngine.Rect(px, py, pw, ph);
            var skip = new UnityEngine.Rect(px + GuidePadX + GuideSkipLocalX, py + ph - FooterPad - sh, sw, sh);
            return new GuideSection { panel = panel, skip = skip, skipAbove = skipAbove, skipLeft = left };
        }

        /// <summary>Moves a section inside the bounds (it keeps its arrangement).</summary>
        private GuideSection Clamped(GuideSection s, UnityEngine.Rect bounds)
        {
            float px = Mathf.Clamp(s.panel.x, bounds.xMin, bounds.xMax - s.panel.width);
            float top = Mathf.Min(s.panel.yMin, s.skip.yMin), bottom = Mathf.Max(s.panel.yMax, s.skip.yMax);
            float dy = top < bounds.yMin ? bounds.yMin - top : bottom > bounds.yMax ? bounds.yMax - bottom : 0;
            return SectionAt(px, s.panel.y + dy, s.skipAbove);
        }

        private static float RectGap(UnityEngine.Rect a, UnityEngine.Rect b)
        {
            float dx = Mathf.Max(0, Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax)), dy = Mathf.Max(0, Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax));
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// places the tutorial section. With UI elements to explain (Journal elements, HUD panels) it sits
        /// a fixed <see cref="GuideTargetGap"/> beside them (right, left, below or above, the nearest free spot), never over
        /// them, any other HUD widget or an open context menu, inside the Journal's content area or the screen's margins.
        /// The current place is kept while it stays clear and close. Physical objects never move it: on the HUD it rests at
        /// the top centre; in the Journal it stays where it is. The Skip control sits a fixed gap below the panel (above
        /// when the panel sits above its target or there is no room below), aligned with the panel's nearer edge.
        /// </summary>
        private void PlaceGuideSection(bool hud)
        {
            EnsureGuideSkip();
            var bounds = UnityEngine.Rect.MinMaxRect(HudSideMargin, HudTopMargin, 1920 - HudSideMargin, 1080 - HudTopMargin);
            var targets = new System.Collections.Generic.List<UnityEngine.Rect>();
            var list = GuideHighlightTargets(guidePage);
            if (hud && GuideObjectivesIntro && objectivesPanel != null) list.Add(objectivesPanel);
            foreach (var t in list) if (t != null && t.gameObject.activeInHierarchy) targets.Add(DesignRect(t));
            // World objects and their directional cards never move the instruction panel.
            // Only actual HUD/Journal targets participate in proximity placement.
            var avoid = new System.Collections.Generic.List<UnityEngine.Rect>();
            if (hud)
            {
                foreach (var r in new[] { topHeaderRect, ObjectivesRect, RouteHudRect, new UnityEngine.Rect(38, HudTopMargin, 402, 94),
                                          UnityEngine.Rect.MinMaxRect(0, CornerHudTop, 300, 1080), UnityEngine.Rect.MinMaxRect(1620, CornerHudTop, 1920, 1080) })
                    if (r.width > 0 && !targets.Exists(t => t.Overlaps(r))) avoid.Add(r);
            }
            else if (graphMenu != null && graphMenu.gameObject.activeInHierarchy) avoid.Add(DesignRect(graphMenu));

            bool Inside(UnityEngine.Rect r) => r.xMin >= bounds.xMin - .5f && r.xMax <= bounds.xMax + .5f && r.yMin >= bounds.yMin - .5f && r.yMax <= bounds.yMax + .5f;
            bool Clear(UnityEngine.Rect r) => !targets.Exists(t => t.Overlaps(r)) && !avoid.Exists(a => a.Overlaps(r));
            bool Fits(GuideSection s) => Inside(s.panel) && Inside(s.skip) && Clear(s.panel) && Clear(s.skip);

            GuideSection chosen;
            bool sameMode = guideSectionPlaced && guideSectionHud == hud;
            var current = sameMode ? SectionAt(guidePanelAt.x, guidePanelAt.y, !guideSkipBelow) : default;
            if (targets.Count == 0)
            {
                if (hud) chosen = SectionAt(TopRow.x, GuidePanelTop, false);
                else if (sameMode && Fits(current)) chosen = current;
                else
                {
                    float px = guideJournalLeft ? bounds.xMin : bounds.xMax - guideWidth;
                    chosen = SectionAt(px, bounds.yMax - guidePanelHeight, false);
                }
            }
            else
            {
                var u = targets[0]; foreach (var t in targets) u = UnityEngine.Rect.MinMaxRect(Mathf.Min(u.xMin, t.xMin), Mathf.Min(u.yMin, t.yMin), Mathf.Max(u.xMax, t.xMax), Mathf.Max(u.yMax, t.yMax));
                float g = GuideTargetGap, pw = guideWidth, ph = guidePanelHeight;
                var candidates = new System.Collections.Generic.List<GuideSection>
                {
                    SectionAt(u.xMax + g, u.yMin, false), SectionAt(u.xMin - g - pw, u.yMin, false),
                    SectionAt(u.xMin, u.yMax + g, false), SectionAt(u.xMax - pw, u.yMax + g, false), SectionAt(u.center.x - pw / 2, u.yMax + g, false),
                    SectionAt(u.xMin, u.yMin - g - ph, true), SectionAt(u.xMax - pw, u.yMin - g - ph, true), SectionAt(u.center.x - pw / 2, u.yMin - g - ph, true),
                };
                bool found = false; float bestGap = float.MaxValue; chosen = default;
                foreach (var c in candidates)
                {
                    var s = Clamped(c, bounds);
                    if (!Fits(s)) continue;
                    float gap = RectGap(s.panel, u);
                    if (gap < bestGap - .5f) { bestGap = gap; chosen = s; found = true; }
                }
                // Keep the current place while it stays clear and about as close (no needless moves or jitter).
                if (sameMode && Fits(current) && (!found || RectGap(current.panel, u) <= bestGap + GuideStickSlack)) { chosen = current; found = true; }
                if (!found)
                {
                    // Search the remaining space rather than retaining a distant or obstructing old position.
                    float bestScore = float.MaxValue;
                    for (float y=bounds.yMin; y<=Mathf.Max(bounds.yMin,bounds.yMax-ph); y+=28)
                    for (float x=bounds.xMin; x<=Mathf.Max(bounds.xMin,bounds.xMax-pw); x+=28)
                    {
                        var candidate=Clamped(SectionAt(x,y,false),bounds);
                        float overlap=0;
                        foreach(var t in targets) overlap+=OverlapArea(candidate.panel,t)*100;
                        foreach(var a in avoid) overlap+=OverlapArea(candidate.panel,a)*20;
                        float score=overlap+RectGap(candidate.panel,u);
                        if(score<bestScore){bestScore=score;chosen=candidate;}
                    }
                }
            }
            guidePanelAt = chosen.panel;
            guideSkipBelow = !chosen.skipAbove; guideSkipLeft = chosen.skipLeft;
            if (!hud) guideJournalLeft = chosen.panel.center.x < 960;
            guideSectionPlaced = true; guideSectionHud = hud;
        }

        /// <summary>The tutorial section (panel and Skip control together), design units, y down.</summary>
        public UnityEngine.Rect GuideSectionRect()
        {
            if (guidePanel == null) return default;
            // Skip lives inside the panel's footer.
            return new UnityEngine.Rect(guidePanel.anchoredPosition.x, -guidePanel.anchoredPosition.y, guideWidth, guidePanelHeight);
        }
    }
}
