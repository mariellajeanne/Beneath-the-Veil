using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// "[HOLD X] Skip Cutscene" at the bottom right of the final activation and ascent cinematic. It fades
    /// in once the cinematic itself has faded in, is styled like Skip Tutorial (same keycap, fill and label) and needs a
    /// continuous one-second hold. Completing it fades to black, ends the cinematic cleanly (GameSession.SkipCinematic) and
    /// goes on to the ending narrative, which, like BEYOND THE VEIL, is never skipped.
    /// </summary>
    public partial class GameInterface
    {
        public const float CutsceneSkipHold = 1f, CutsceneSkipAppear = .5f, CutsceneSkipFade = .5f, CutsceneSkipMargin = 38f;
        private RectTransform cutsceneSkip;
        private CanvasGroup cutsceneSkipGroup;
        private Image cutsceneSkipFill;
        private float cutsceneSkipProgress, cutsceneSkipShown;
        private bool cutsceneSkipping;
        private bool cutsceneSkipRetired;
        public float CutsceneSkipAlpha => cutsceneSkipGroup!=null?cutsceneSkipGroup.alpha:0;

        /// <summary>Checks: the control (null when not shown), its hold progress, and whether a skip is running.</summary>
        public RectTransform CutsceneSkipRect => cutsceneSkip;
        public float CutsceneSkipProgress => cutsceneSkipProgress;
        public bool CutsceneSkipping => cutsceneSkipping;

        private void UpdateCutsceneSkip()
        {
            bool show = session.Cinematic && session.CinematicPlaying && !cutsceneSkipping && screen == "";
            if (!show || cutsceneSkipRetired)
            {
                if(!cutsceneSkipping && cutsceneSkipGroup!=null)
                {
                    cutsceneSkipRetired=true;
                    cutsceneSkipGroup.interactable=false;cutsceneSkipGroup.blocksRaycasts=false;
                    cutsceneSkipGroup.alpha=Mathf.MoveTowards(cutsceneSkipGroup.alpha,0,Time.unscaledDeltaTime/.4f);
                    if(cutsceneSkipGroup.alpha<=0)HideCutsceneSkip();
                }
                return;
            }
            if (cutsceneSkip == null) BuildCutsceneSkip();
            cutsceneSkipShown += Time.unscaledDeltaTime;
            cutsceneSkipGroup.alpha = Mathf.SmoothStep(0, 1, cutsceneSkipShown / CutsceneSkipAppear);
            var keyboard = Keyboard.current;
            bool held = keyboard != null && keyboard.xKey.isPressed && cutsceneSkipGroup.alpha > .5f;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            cutsceneSkipProgress = held ? Mathf.Min(1, cutsceneSkipProgress + dt / CutsceneSkipHold) : Mathf.MoveTowards(cutsceneSkipProgress, 0, dt / GuideSkipReset);
            cutsceneSkipFill.fillAmount = cutsceneSkipProgress; cutsceneSkipFill.SetVerticesDirty();
            if (held && cutsceneSkipProgress >= 1) StartCoroutine(SkipCutscene());
        }

        private void BuildCutsceneSkip()
        {
            const float height = 44, pad = 8;
            var card = Panel("Cutscene skip", design, 0, 0, 100, height, Color.white);
            card.sprite = GuidePanelSprite(); card.type = Image.Type.Sliced; card.raycastTarget = false;
            var frame = card.gameObject.AddComponent<FrameBorder>(); frame.effectColor = new Color(.93f, .89f, 1f, .42f); frame.effectDistance = new Vector2(1f, -1f);
            cutsceneSkip = card.rectTransform;
            cutsceneSkipGroup = card.gameObject.AddComponent<CanvasGroup>(); cutsceneSkipGroup.blocksRaycasts = false; cutsceneSkipGroup.alpha = 0;
            var keyRow = Rect("Cutscene skip key", cutsceneSkip, pad, (height - FooterKey) / 2, 200, FooterKey);
            float key = GuideKey(keyRow, "X", 0, -1, true);
            keyRow.sizeDelta = new Vector2(key, FooterKey);
            cutsceneSkipFill = keyRow.GetComponentsInChildren<Image>(true).First(i => i.name == "Guide key fill");
            var label = Text("Cutscene skip label", cutsceneSkip, "Skip Cutscene", pad + key + 8, 0, 200, height, 21, false);
            label.color = Secondary; label.textWrappingMode = TextWrappingModes.NoWrap;
            float labelW = Mathf.Ceil(label.GetPreferredValues(label.text).x) + 2;
            label.rectTransform.sizeDelta = new Vector2(labelW, height);
            float width = pad + key + 8 + labelW + 14;
            cutsceneSkip.sizeDelta = new Vector2(width, height);
            cutsceneSkip.anchoredPosition = new Vector2(1920 - CutsceneSkipMargin - width, -(1080 - CutsceneSkipMargin - height));
            cutsceneSkip.SetAsLastSibling();
            cutsceneSkipShown = 0; cutsceneSkipProgress = 0;
        }

        private void HideCutsceneSkip()
        {
            if (cutsceneSkip != null) Destroy(cutsceneSkip.gameObject);
            cutsceneSkip = null; cutsceneSkipGroup = null; cutsceneSkipFill = null; cutsceneSkipProgress = 0; cutsceneSkipShown = 0;
        }

        /// <summary>Fade to black, end the cinematic cleanly, then reveal the ending narrative from black.</summary>
        private IEnumerator SkipCutscene()
        {
            cutsceneSkipping = true;
            var holder = new GameObject("Cutscene skip fade");
            var canvas = holder.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000;
            var black = new GameObject("Cutscene skip black", typeof(RectTransform), typeof(Image));
            black.transform.SetParent(holder.transform, false);
            var rect = (RectTransform)black.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = black.GetComponent<Image>(); image.raycastTarget = false; image.color = new Color(0, 0, 0, 0);
            for (float t = 0; t < CutsceneSkipFade; t += Time.unscaledDeltaTime)
            {
                float a = Mathf.SmoothStep(0, 1, t / CutsceneSkipFade);
                image.color = new Color(0, 0, 0, a);
                if (cutsceneSkipGroup != null) cutsceneSkipGroup.alpha = 1 - a;
                yield return null;
            }
            image.color = Color.black;
            HideCutsceneSkip();
            session.SkipCinematic();
            yield return null;
            for (float t = 0; t < CutsceneSkipFade; t += Time.unscaledDeltaTime)
            { image.color = new Color(0, 0, 0, 1 - Mathf.SmoothStep(0, 1, t / CutsceneSkipFade)); yield return null; }
            Destroy(holder);
            cutsceneSkipping = false;
        }
    }
}
