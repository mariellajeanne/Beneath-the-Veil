using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// One prompt action as a standard keycap followed by its label: "[E] Open" for immediate actions
    /// and "[HOLD E] Drink elixir" (HOLD inside the keycap) for hold actions. While a hold key is down the keycap
    /// itself fills from the bottom (violet → pink → orange → gold); there is no separate ring.
    /// </summary>
    public class KeyHintView : MonoBehaviour
    {
        [SerializeField] private Image ring;
        [SerializeField] private Image fill;
        [SerializeField] private TMP_Text keyText;
        [SerializeField] private TMP_Text labelText;
        [SerializeField] private Color immediateRingColor = new Color(0.85f, 0.76f, 1f, 0.95f);
        [SerializeField] private Color holdTrackColor = new Color(0.5f, 0.32f, 0.67f, 0.55f);
        [SerializeField] private Gradient fillGradient = DefaultFill();

        private const float CapHeight = 42f, Spacing = 14f;
        private RectTransform cap;
        private LayoutElement keyLayout;
        private TMP_Text holdTag;
        private bool styled;

        public float Progress => fill != null && fill.enabled ? fill.fillAmount : 0f;
        /// <summary>Exactly the width the hint's own layout needs (the same values its layout elements use).</summary>
        public float PreferredWidth
        {
            get
            {
                var tag = holdTag != null ? holdTag.GetComponent<LayoutElement>() : null;
                var label = labelText.GetComponent<LayoutElement>();
                float tagWidth = holdTag != null && holdTag.gameObject.activeSelf ? (tag != null ? tag.preferredWidth : holdTag.GetPreferredValues(holdTag.text).x) + Spacing : 0;
                float labelWidth = label != null && label.preferredWidth > 0 ? label.preferredWidth : labelText.GetPreferredValues(labelText.text).x;
                return tagWidth + (keyLayout != null ? keyLayout.preferredWidth : 60) + Spacing + labelWidth;
            }
        }

        private void Start() => Style();

        private void Style()
        {
            if (styled) return;
            styled = true;
            if(InterfaceElements.BodyFont!=null) {keyText.font=InterfaceElements.BodyFont;labelText.font=InterfaceElements.BodyFont;}
            InterfaceElements.Subtitle(labelText);
            labelText.fontSize=27;
            keyText.fontSize=22;keyText.fontStyle=FontStyles.Bold;keyText.color=InterfaceElements.TextColor;
            var key=(RectTransform)keyText.transform.parent;
            keyLayout=key.GetComponent<LayoutElement>();
            var disc=key.Find("Disc");if(disc!=null) disc.gameObject.SetActive(false);
            if(ring!=null) ring.enabled=false;
            // One keycap: a rounded rectangle with a single crisp frame, centred in the key slot.
            var surface=InterfaceElements.FramedPanel("Key outline",key,0,0,42,CapHeight,InterfaceElements.Surface);
            surface.raycastTarget=false;surface.transform.SetAsFirstSibling();
            cap=surface.rectTransform;
            cap.anchorMin=new Vector2(0,.5f);cap.anchorMax=new Vector2(1,.5f);cap.pivot=new Vector2(.5f,.5f);
            cap.offsetMin=new Vector2(0,-CapHeight/2);cap.offsetMax=new Vector2(0,CapHeight/2);
            var frame=surface.GetComponent<FrameBorder>();
            if(frame!=null){frame.effectColor=InterfaceElements.Accent;frame.effectDistance=new Vector2(1.5f,-1.5f);}
            // Hold progress fills the keycap itself from the bottom.
            var fillRect=fill.rectTransform;
            fillRect.anchorMin=cap.anchorMin;fillRect.anchorMax=cap.anchorMax;fillRect.pivot=cap.pivot;
            fillRect.offsetMin=cap.offsetMin;fillRect.offsetMax=cap.offsetMax;
            // a sliced fill cut at the progress height keeps the keycap's exact rounded silhouette.
            RoundedFill.Apply(fill,surface.sprite,surface.pixelsPerUnitMultiplier);
            fill.transform.SetSiblingIndex(cap.GetSiblingIndex()+1);
            keyText.rectTransform.anchorMin=Vector2.zero;keyText.rectTransform.anchorMax=Vector2.one;
            keyText.rectTransform.offsetMin=keyText.rectTransform.offsetMax=Vector2.zero;
            keyText.alignment=TextAlignmentOptions.Center;
            keyText.transform.SetAsLastSibling();
            // Left-aligned: should its box ever be narrower than the word, the overflow can never spill back over
            // whatever sits to the left of this hint (the tutorial group).
            holdTag=InterfaceElements.Text("Hold tag",transform,"HOLD",0,0,70,CapHeight,19,false,TextAlignmentOptions.MidlineLeft);
            holdTag.fontStyle=FontStyles.Bold;holdTag.characterSpacing=8;holdTag.color=InterfaceElements.Secondary;
            holdTag.textWrappingMode=TextWrappingModes.NoWrap;
            InterfaceElements.Subtitle(holdTag);holdTag.color=InterfaceElements.Secondary;
            holdTag.transform.SetAsFirstSibling();
            var tagLayout=holdTag.gameObject.AddComponent<LayoutElement>();
            tagLayout.preferredHeight=60;
            tagLayout.preferredWidth=holdTag.GetPreferredValues("HOLD").x+2;
            holdTag.gameObject.SetActive(false);
            var layout=labelText.gameObject.GetComponent<LayoutElement>()??labelText.gameObject.AddComponent<LayoutElement>();
            layout.preferredHeight=60;
        }

        public void Show(ActionHint hint)
        {
            gameObject.SetActive(true);
            Style();
            // HOLD lives inside the keycap with the key; no separate tag beside it.
            keyText.text = hint.Hold ? InterfaceElements.HoldKey(hint.Key) : hint.Key;
            KeyPressFeedback.Bind(cap.GetComponent<Image>(), hint.Key, hint.Hold);
            labelText.text = hint.Label;
            if(holdTag!=null)
            {
                holdTag.gameObject.SetActive(false);
                // Measured now, while visible: measuring at setup (inactive, before the font material was ready)
                // returned almost nothing, so the word overflowed its box onto the neighbouring tutorial label.
                var tagLayout=holdTag.GetComponent<LayoutElement>();
                if(tagLayout!=null && hint.Hold)
                {
                    holdTag.ForceMeshUpdate();
                    tagLayout.preferredWidth=tagLayout.minWidth=Mathf.Max(holdTag.GetPreferredValues("HOLD").x,holdTag.textBounds.size.x)+4;
                }
            }
            if(ring!=null) {ring.color = hint.Hold ? holdTrackColor : immediateRingColor; ring.enabled=false;}
            if(keyLayout!=null)
            {
                float width=Mathf.Max(CapHeight,keyText.GetPreferredValues(keyText.text).x+22);
                keyLayout.preferredWidth=keyLayout.minWidth=width;
                keyLayout.preferredHeight=keyLayout.minHeight=60;
            }
            var sizing=labelText.GetComponent<LayoutElement>()??labelText.gameObject.AddComponent<LayoutElement>();
            sizing.preferredWidth=Mathf.Clamp(labelText.GetPreferredValues(labelText.text).x,75,510);
            SetProgress(0f);
        }

        /// <summary>
        /// Re-measures the HOLD tag and label from their rendered text (called by the prompt each layout), so their
        /// boxes always match what is drawn even when the first measurement happened before the font was ready.
        /// </summary>
        public void Remeasure()
        {
            if(!styled) return;
            if(holdTag!=null && holdTag.gameObject.activeSelf)
            {
                var tagLayout=holdTag.GetComponent<LayoutElement>();
                if(tagLayout!=null) tagLayout.preferredWidth=tagLayout.minWidth=Mathf.Ceil(holdTag.GetPreferredValues(holdTag.text).x)+4;
            }
            var sizing=labelText.GetComponent<LayoutElement>();
            if(sizing!=null) sizing.preferredWidth=Mathf.Clamp(Mathf.Ceil(labelText.GetPreferredValues(labelText.text).x)+2,75,510);
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        public void SetProgress(float progress)
        {
            fill.fillAmount = Mathf.Clamp01(progress);
            Color color = fillGradient.Evaluate(fill.fillAmount);
            color.a = .62f;
            fill.color = color;
            fill.enabled = progress > 0f;
        }

        private static Gradient sharedFill;

        /// <summary>The keycap hold-fill colour at a progress value (violet → pink → orange → gold), at fill alpha.</summary>
        public static Color HoldFillColor(float progress)
        {
            if (sharedFill == null) sharedFill = DefaultFill();
            Color color = sharedFill.Evaluate(Mathf.Clamp01(progress));
            color.a = .62f;
            return color;
        }

        private static Gradient DefaultFill()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.50f, 0.32f, 0.67f), 0f),   // dream violet
                    new GradientColorKey(new Color(0.82f, 0.49f, 0.67f), 0.4f), // discovery pink
                    new GradientColorKey(new Color(0.95f, 0.63f, 0.43f), 0.75f), // hope orange
                    new GradientColorKey(new Color(1f, 0.90f, 0.63f), 1f),       // clarity yellow
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }
    }
}
