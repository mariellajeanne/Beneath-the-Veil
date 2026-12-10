using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Settings is a content-hugging card centred over the dimmed, blurred game (like Pause and
    /// the confirmations), with sections Audio / Controls / Accessibility (left) and Display / Graphics (right).
    /// Back sits on the lower left and Restore Defaults on the lower right; the card ends just below them.
    /// Every option applies immediately and persists. If the content were ever taller than the screen allows,
    /// the body scrolls inside the card.
    /// </summary>
    public partial class GameInterface
    {
        private const float SettingsRow = 58, SettingsHeader = 52, SettingsSectionGap = 18, SettingsColumn = 760, SettingsColumnGap = 72;
        private const float SettingsLabelW = 270, SettingsControlX = 280;

        public void Settings(string returnScreen)
        {
            settingsReturn = returnScreen;
            Open("settings", false);
            const float pad = ModalPadding, titleH = 56, subtitleH = 32, footerH = 62, footerGap = 30;
            float leftH = Column(null, 0, new[] { 4, 2, 2 }), rightH = Column(null, 0, new[] { 3, 6 });
            float bodyH = Mathf.Max(leftH, rightH);
            float headH = titleH + 6 + subtitleH + 22;
            float maxBody = 1080 - 2 * 24 - (pad + headH + footerGap + footerH + pad);
            bool scroll = bodyH > maxBody;
            float shownBody = Mathf.Min(bodyH, maxBody);
            float width = 2 * pad + 2 * SettingsColumn + SettingsColumnGap;
            float height = pad + headH + shownBody + footerGap + footerH + pad;
            float left = (1920 - width) / 2, top = (1080 - height) / 2;
            ModalCard("Settings panel", width, height);

            var title = Text("Title", overlay, "Settings", left, top + pad - 8, width, titleH, 44, true, TextAlignmentOptions.Center);
            title.textWrappingMode = TextWrappingModes.NoWrap;
            Text("Subtitle", overlay, "Changes apply immediately and are saved between sessions.", left, top + pad - 8 + titleH + 6, width, subtitleH, 22, false, TextAlignmentOptions.Center).color = Secondary;
            Panel("Gold rule", overlay, left + pad, top + pad + headH - 12, width - 2 * pad, 2, new Color(Accent.r, Accent.g, Accent.b, .45f)).raycastTarget = false;

            float bodyTop = top + pad + headH;
            RectTransform body;
            if (scroll) { Scroll(overlay, left + pad, bodyTop, width - 2 * pad, shownBody, out body); body.sizeDelta = new Vector2(body.sizeDelta.x, bodyH); }
            else body = Rect("Settings body", overlay, left + pad, bodyTop, width - 2 * pad, bodyH);

            float rx = SettingsColumn + SettingsColumnGap;
            // Left column.
            float y = 0;
            y = Section(body, 0, y, "AUDIO", "heart");
            y = SliderRow(body, 0, y, "Master volume", "master", settings.Master, 0, 1);
            y = SliderRow(body, 0, y, "Music", "music", settings.Music, 0, 1);
            y = SliderRow(body, 0, y, "Ambience", "ambience", settings.Ambience, 0, 1);
            y = SliderRow(body, 0, y, "Sound effects", "effects", settings.Effects, 0, 1) + SettingsSectionGap;
            y = Section(body, 0, y, "CONTROLS", "hand");
            y = SliderRow(body, 0, y, "Mouse sensitivity", "sensitivity", settings.Sensitivity, .01f, .5f);
            y = SwitchRow(body, 0, y, "Invert vertical look", "Invert mouse", settings.Invert, settings.SetInvert) + SettingsSectionGap;
            y = Section(body, 0, y, "ACCESSIBILITY", "identity");
            y = SwitchRow(body, 0, y, "Head bob", "Head bob", settings.HeadBob, settings.SetHeadBob);
            y = DropdownRow(body, 0, y, "Nausea distortion", "Nausea distortion", GameSettings.NauseaOptions, settings.NauseaDistortion, settings.SetNauseaDistortion);

            // Right column.
            y = 0;
            y = Section(body, rx, y, "DISPLAY", "expand");
            y = DropdownRow(body, rx, y, "Display mode", "Display mode", new[] { "Fullscreen", "Borderless", "Windowed" }, settings.DisplayMode, mode =>
            {
                Vector2Int size = SavedResolution();
                settings.SetDisplay(size.x, size.y, mode);
                Settings(returnScreen); // the resolution list depends on the mode
            });
            // Full-screen modes only offer sizes with the panel's own aspect ratio (never a stretched image);
            // windowed sizes just have to fit the desktop.
            Vector2Int native = GameSettings.NativeResolution;
            bool fullScreen = settings.DisplayMode != 2;
            var modes = Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)).Distinct()
                .Where(r => r.x >= 1280 && r.y >= 720 && r.x <= native.x && r.y <= native.y && (!fullScreen || GameSettings.MatchesNativeAspect(r))).ToList();
            if (!modes.Contains(native)) modes.Add(native);
            Vector2Int current = GameSettings.ResolveDisplay(SavedResolution().x, SavedResolution().y, settings.DisplayMode);
            if (!modes.Contains(current)) modes.Add(current);
            modes = modes.OrderBy(r => r.x * r.y).ThenBy(r => r.x).ToList();
            y = DropdownRow(body, rx, y, "Resolution", "Resolution", modes.Select(r => $"{r.x} × {r.y}").ToArray(), modes.IndexOf(current), i =>
                settings.SetDisplay(modes[i].x, modes[i].y, settings.DisplayMode));
            y = SliderRow(body, rx, y, "Brightness", "brightness", settings.Brightness, GameSettings.MinBrightness, GameSettings.MaxBrightness) + SettingsSectionGap;
            y = Section(body, rx, y, "GRAPHICS", "gem");
            y = DropdownRow(body, rx, y, "Quality", "Quality", GameSettings.QualityOptions, settings.Quality, settings.SetQuality);
            y = DropdownRow(body, rx, y, "Render scale", "Render scale", GameSettings.RenderScaleOptions, settings.RenderScaleLevel, settings.SetRenderScale);
            y = SwitchRow(body, rx, y, "Bloom", "Bloom", settings.Bloom, settings.SetBloom);
            y = DropdownRow(body, rx, y, "Background blur", "Background blur", GameSettings.BlurOptions, settings.BackgroundBlur, level => { settings.SetBackgroundBlur(level); SetMenuBlur(true); });
            y = SwitchRow(body, rx, y, "VSync", "VSync", settings.VSync, settings.SetVSync);
            y = DropdownRow(body, rx, y, "Frame limit", "Frame limit", GameSettings.FrameLimitOptions, settings.FrameLimit, settings.SetFrameLimit);

            // Footer: Back lower left, Restore Defaults lower right; the card ends right after them.
            float footerY = top + height - pad - footerH;
            Button("Back", overlay, "Back", left + pad, footerY, 300, footerH, () => ReturnTo(returnScreen));
            Button("Restore defaults", overlay, "Restore Defaults", left + width - pad - 360, footerY, 360, footerH, () => { settings.Defaults(); Settings(returnScreen); });
            FocusFirst();
        }

        /// <summary>Height of a column with the given rows per section (no drawing when parent is null).</summary>
        private static float Column(Transform parent, float x, int[] rowsPerSection)
        {
            float h = 0;
            for (int i = 0; i < rowsPerSection.Length; i++) h += SettingsHeader + rowsPerSection[i] * SettingsRow + (i < rowsPerSection.Length - 1 ? SettingsSectionGap : 0);
            return h;
        }

        private float Section(Transform parent, float x, float y, string name, string icon)
        {
            Icon(parent, icon, x, y + 8, 26, Heading);
            var label = Text("Section " + name, parent, name, x + 38, y, 400, 40, 22, false);
            label.fontStyle = FontStyles.Bold; label.color = Heading; label.characterSpacing = 3;
            Panel("Section rule", parent, x, y + 42, SettingsColumn, 1.5f, new Color(Accent.r, Accent.g, Accent.b, .35f)).raycastTarget = false;
            return y + SettingsHeader;
        }

        private void RowLabel(Transform parent, float x, float y, string label) =>
            Text(label, parent, label, x, y + 4, SettingsLabelW, SettingsRow - 8, 25, false);

        private float SliderRow(Transform parent, float x, float y, string label, string key, float value, float min, float max)
        {
            RowLabel(parent, x, y, label);
            string Format(float v) => key == "sensitivity" ? v.ToString("0.00") : key == "brightness" ? v.ToString("+0.00;-0.00;0.00") : v.ToString("0%");
            var number = Text("Value", parent, Format(value), x + SettingsControlX + SettingsControls.ControlWidth + 12, y + 4, SettingsColumn - SettingsControlX - SettingsControls.ControlWidth - 12, SettingsRow - 8, 23, false, TextAlignmentOptions.MidlineRight);
            number.color = Secondary;
            SettingsControls.SliderControl(label + " slider", parent, x + SettingsControlX, y + SettingsRow / 2 - 18, min, max, value, v =>
            { settings.Set(key, v); number.text = Format(v); });
            return y + SettingsRow;
        }

        private float SwitchRow(Transform parent, float x, float y, string label, string name, bool value, UnityEngine.Events.UnityAction<bool> changed)
        {
            RowLabel(parent, x, y, label);
            SettingsControls.SwitchControl(name, parent, x + SettingsControlX, y + SettingsRow / 2 - 15, value, changed);
            return y + SettingsRow;
        }

        private float DropdownRow(Transform parent, float x, float y, string label, string name, System.Collections.Generic.IList<string> options, int index, UnityEngine.Events.UnityAction<int> changed)
        {
            RowLabel(parent, x, y, label);
            SettingsControls.DropdownControl(name, parent, x + SettingsControlX, y + SettingsRow / 2 - 26, SettingsControls.ControlWidth, options, index, changed);
            return y + SettingsRow;
        }

        private Vector2Int SavedResolution() =>
            new Vector2Int(PlayerPrefs.GetInt("btv.width", Screen.width), PlayerPrefs.GetInt("btv.height", Screen.height));
    }
}
