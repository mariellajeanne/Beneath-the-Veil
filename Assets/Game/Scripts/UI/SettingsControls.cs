using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Settings-screen controls in the shared cool palette: full-length sliders with a muted track, violet fill
    /// and a compact circular handle; pill toggle switches; and TMP dropdown selectors. All are standard uGUI
    /// selectables, so mouse and keyboard/controller navigation work unchanged.
    /// </summary>
    public static class SettingsControls
    {
        public static readonly Color Track = new Color32(66, 58, 122, 255);
        public static readonly Color Fill = new Color32(168, 136, 255, 255);
        public const float ControlWidth = 380, TrackHeight = 8, HandleSize = 24;

        private static Sprite pill;

        /// <summary>Capsule sprite (fully rounded ends) for tracks and switches; 9-sliced.</summary>
        public static Sprite Pill
        {
            get
            {
                if (pill != null) return pill;
                const int w = 64, h = 32, r = 16;
                var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Pill" };
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    float cx = Mathf.Clamp(x + .5f, r, w - r);
                    float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(cx, r)) - r;
                    texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(.5f - d)));
                }
                texture.Apply(false, true);
                pill = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
                return pill;
            }
        }

        private static Image PillImage(string name, Transform parent, float x, float y, float w, float h, Color color)
        {
            var image = Panel(name, parent, x, y, w, h, color);
            image.sprite = Pill; image.type = Image.Type.Sliced; image.pixelsPerUnitMultiplier = 32f / h;
            return image;
        }

        /// <summary>Slider whose whole track is visible; the handle is a circle centred on the track.</summary>
        public static Slider SliderControl(string name, Transform parent, float x, float y, float min, float max, float value, UnityAction<float> changed)
        {
            const float height = 36;
            var root = Rect(name, parent, x, y, ControlWidth, height);
            float trackY = (height - TrackHeight) / 2;
            var track = PillImage("Track", root, 0, trackY, ControlWidth, TrackHeight, Track);
            track.raycastTarget = true;
            var fillArea = Rect("Fill area", root, 0, trackY, ControlWidth, TrackHeight);
            var fill = PillImage("Fill", fillArea, 0, 0, ControlWidth, TrackHeight, Fill);
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            fill.raycastTarget = false;
            // Slider stretches the handle across the handle area's height, so the area is exactly one handle tall
            // and vertically centred on the track; the handle pivots on its centre so it sits on the value.
            var handleArea = Rect("Handle area", root, 0, (height - HandleSize) / 2, ControlWidth, HandleSize);
            var handle = Panel("Handle", handleArea, 0, 0, HandleSize, HandleSize, TextColor);
            handle.sprite = Circle;
            var rect = handle.rectTransform;
            rect.anchorMin = new Vector2(0, 0); rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(.5f, .5f); rect.sizeDelta = new Vector2(HandleSize, 0); rect.anchoredPosition = Vector2.zero;
            var rim = handle.gameObject.AddComponent<FrameBorder>(); rim.effectColor = Fill; rim.effectDistance = new Vector2(2, -2);
            var slider = root.gameObject.AddComponent<Slider>();
            slider.minValue = min; slider.maxValue = max;
            slider.fillRect = fill.rectTransform; slider.handleRect = rect;
            slider.targetGraphic = handle;
            var colors = slider.colors;
            colors.highlightedColor = colors.selectedColor = new Color(1f, .9f, .72f);
            colors.pressedColor = new Color(.86f, .8f, 1f);
            colors.fadeDuration = .1f;
            slider.colors = colors;
            slider.value = value;
            slider.onValueChanged.AddListener(changed);
            return slider;
        }

        /// <summary>Pill toggle switch (56 × 30) with a sliding knob and a short On/Off state label.</summary>
        public static Toggle SwitchControl(string name, Transform parent, float x, float y, bool value, UnityAction<bool> changed)
        {
            const float w = 56, h = 30;
            var track = PillImage(name, parent, x, y, w, h, Track);
            var rim = track.gameObject.AddComponent<FrameBorder>(); rim.effectColor = new Color(Border.r, Border.g, Border.b, .8f); rim.effectDistance = new Vector2(1.5f, -1.5f);
            var knob = Panel("Knob", track.transform, 0, 0, 22, 22, TextColor);
            knob.sprite = Circle; knob.raycastTarget = false;
            knob.rectTransform.anchorMin = knob.rectTransform.anchorMax = new Vector2(0, .5f);
            knob.rectTransform.pivot = new Vector2(.5f, .5f);
            var state = Text("State", track.transform, "", w + 14, 0, 60, h, 22, false);
            state.color = Secondary;
            var toggle = track.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = track;
            var colors = toggle.colors;
            colors.highlightedColor = colors.selectedColor = new Color(1.25f, 1.2f, 1.3f);
            colors.fadeDuration = .1f;
            toggle.colors = colors;
            var fx = track.gameObject.AddComponent<SwitchFx>();
            fx.Bind(toggle, track, knob.rectTransform, state, w);
            toggle.SetIsOnWithoutNotify(value);
            fx.Snap();
            toggle.onValueChanged.AddListener(changed);
            return toggle;
        }

        /// <summary>Dropdown selector built from TMP's default controls and restyled to the interface palette.</summary>
        public static TMP_Dropdown DropdownControl(string name, Transform parent, float x, float y, float w, IList<string> options, int index, UnityAction<int> changed)
        {
            const float h = 52, itemHeight = 44;
            var go = TMP_DefaultControls.CreateDropdown(new TMP_DefaultControls.Resources());
            go.name = name;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(w, h);
            var dropdown = go.GetComponent<TMP_Dropdown>();

            var surface = go.GetComponent<Image>();
            surface.sprite = RoundedSprite; surface.type = Image.Type.Sliced; surface.color = Surface;
            var frame = go.AddComponent<FrameBorder>(); frame.effectColor = Border; frame.effectDistance = new Vector2(1.5f, -1.5f);
            var colors = dropdown.colors;
            colors.highlightedColor = colors.selectedColor = new Color(1.3f, 1.22f, 1.32f);
            colors.pressedColor = new Color(.8f, .76f, .92f);
            colors.fadeDuration = .1f;
            dropdown.colors = colors;

            Restyle(dropdown.captionText, 24, TextColor);
            dropdown.captionText.rectTransform.offsetMin = new Vector2(20, 0);
            dropdown.captionText.rectTransform.offsetMax = new Vector2(-48, 0);

            // Replace the default arrow image with a thin chevron drawn from two rotated strokes.
            var arrow = go.transform.Find("Arrow");
            if (arrow != null) Object.Destroy(arrow.gameObject);
            var chevron = Rect("Chevron", go.transform, w - 38, h / 2 - 6, 16, 12);
            for (int side = -1; side <= 1; side += 2)
            {
                var stroke = Panel("Stroke", chevron, 0, 0, 11, 2, Accent);
                stroke.raycastTarget = false;
                stroke.rectTransform.pivot = new Vector2(.5f, .5f);
                stroke.rectTransform.anchoredPosition = new Vector2(8 + side * 3.6f, -6);
                stroke.rectTransform.localEulerAngles = new Vector3(0, 0, side * 42);
            }

            var template = dropdown.template;
            var templateImage = template.GetComponent<Image>();
            templateImage.sprite = RoundedSprite; templateImage.type = Image.Type.Sliced; templateImage.color = Ink;
            var templateRim = template.gameObject.AddComponent<FrameBorder>(); templateRim.effectColor = Border; templateRim.effectDistance = new Vector2(1.5f, -1.5f);
            template.sizeDelta = new Vector2(template.sizeDelta.x, Mathf.Min(options.Count, 6) * itemHeight + 12);
            var viewport = template.Find("Viewport");
            if (viewport != null)
            {
                var viewportRect = (RectTransform)viewport;
                viewportRect.offsetMin = new Vector2(6, 6); viewportRect.offsetMax = new Vector2(-6, -6);
            }
            var scrollbar = template.GetComponentInChildren<Scrollbar>(true);
            if (scrollbar != null)
            {
                scrollbar.GetComponent<Image>().color = new Color(Track.r, Track.g, Track.b, .6f);
                if (scrollbar.handleRect != null) scrollbar.handleRect.GetComponent<Image>().color = Fill;
            }
            var item = template.GetComponentInChildren<Toggle>(true);
            var itemRect = (RectTransform)item.transform;
            itemRect.sizeDelta = new Vector2(itemRect.sizeDelta.x, itemHeight);
            var itemContent = itemRect.parent as RectTransform;
            if (itemContent != null) itemContent.sizeDelta = new Vector2(itemContent.sizeDelta.x, itemHeight);
            var itemBackground = item.targetGraphic as Image;
            if (itemBackground != null)
            {
                itemBackground.sprite = RoundedSprite; itemBackground.type = Image.Type.Sliced; itemBackground.color = Ink;
                var itemColors = item.colors;
                itemColors.highlightedColor = itemColors.selectedColor = new Color(2.4f, 2.1f, 3.6f);
                itemColors.fadeDuration = .08f;
                item.colors = itemColors;
            }
            var check = item.graphic as Image;
            if (check != null)
            {
                check.sprite = Circle; check.color = Fill;
                check.rectTransform.sizeDelta = new Vector2(10, 10);
                check.rectTransform.anchoredPosition = new Vector2(18, 0);
            }
            Restyle(dropdown.itemText, 22, TextColor);
            dropdown.itemText.rectTransform.offsetMin = new Vector2(36, 0);

            dropdown.ClearOptions();
            dropdown.AddOptions(new List<string>(options));
            dropdown.SetValueWithoutNotify(Mathf.Clamp(index, 0, options.Count - 1));
            dropdown.RefreshShownValue();
            dropdown.onValueChanged.AddListener(changed);
            return dropdown;
        }

        private static void Restyle(TMP_Text text, float size, Color color)
        {
            if (text == null) return;
            var reference = Text("Style probe", text.transform.parent, "", 0, 0, 1, 1, size, false);
            text.font = reference.font; text.fontSharedMaterial = reference.fontSharedMaterial;
            Object.Destroy(reference.gameObject);
            text.fontSize = size; text.color = color; text.fontStyle = FontStyles.Normal;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.NoWrap; text.overflowMode = TextOverflowModes.Ellipsis;
        }
    }

    /// <summary>Eases a switch knob between its off and on positions and tints the track.</summary>
    public sealed class SwitchFx : MonoBehaviour
    {
        private Toggle toggle;
        private Image track;
        private RectTransform knob;
        private TMP_Text state;
        private float width, position;

        public void Bind(Toggle toggle, Image track, RectTransform knob, TMP_Text state, float width)
        { this.toggle = toggle; this.track = track; this.knob = knob; this.state = state; this.width = width; }

        public void Snap() { position = toggle.isOn ? 1 : 0; Apply(); }

        private void Update()
        {
            position = Mathf.MoveTowards(position, toggle.isOn ? 1 : 0, Time.unscaledDeltaTime / .14f);
            Apply();
        }

        private void Apply()
        {
            float t = Mathf.SmoothStep(0, 1, position);
            knob.anchoredPosition = new Vector2(Mathf.Lerp(15, width - 15, t), 0);
            track.color = Color.Lerp(SettingsControls.Track, SettingsControls.Fill, t);
            state.text = toggle.isOn ? "On" : "Off";
            state.color = toggle.isOn ? InterfaceElements.TextColor : InterfaceElements.Secondary;
        }
    }
}
