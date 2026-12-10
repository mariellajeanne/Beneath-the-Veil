using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>A short, unscaled flash behind a press keycap. Hold fills remain independent.</summary>
    public sealed class KeyPressFeedback : MonoBehaviour
    {
        public const float Duration = .15f;
        private Image flash;
        private string binding;
        private float age = Duration;
        public float Illumination { get; private set; }

        public static void Bind(Image cap, string key, bool hold = false)
        {
            var feedback = cap.GetComponent<KeyPressFeedback>();
            if (hold) { if (feedback != null) feedback.enabled = false; return; }
            if (feedback == null) feedback = cap.gameObject.AddComponent<KeyPressFeedback>();
            if (feedback.binding != key) { feedback.age = Duration; if (feedback.flash != null) feedback.flash.enabled = false; }
            feedback.binding = key;
            feedback.enabled = true;
            if (feedback.flash != null) return;
            feedback.flash = InterfaceElements.Panel("Press feedback", cap.transform, 0, 0, 1, 1, KeyHintView.HoldFillColor(0));
            var rect = feedback.flash.rectTransform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            feedback.flash.sprite = cap.sprite; feedback.flash.type = cap.type;
            feedback.flash.pixelsPerUnitMultiplier = cap.pixelsPerUnitMultiplier;
            feedback.flash.raycastTarget = false;
            feedback.flash.transform.SetAsFirstSibling();
            feedback.flash.enabled = false;
        }

        public static bool Pressed(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            var mouse = Mouse.current;
            if (key == "Left-click") return mouse != null && mouse.leftButton.wasPressedThisFrame;
            if (key == "Right-click") return mouse != null && mouse.rightButton.wasPressedThisFrame;
            var keyboard = Keyboard.current;
            if (keyboard == null) return false;
            if (key == "WASD") return keyboard.wKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame;
            if (key == "Shift") return keyboard.leftShiftKey.wasPressedThisFrame || keyboard.rightShiftKey.wasPressedThisFrame;
            if (key == "Esc") key = "Escape";
            return Enum.TryParse<Key>(key, true, out var code) && code != Key.None && keyboard[code].wasPressedThisFrame;
        }

        private void LateUpdate()
        {
            if (flash == null) return;
            if (Pressed(binding)) age = 0;
            else age += Time.unscaledDeltaTime;
            Illumination = age < .025f ? age / .025f : Mathf.Clamp01((Duration - age) / (Duration - .025f));
            var color = KeyHintView.HoldFillColor(0); color.a *= Illumination;
            flash.color = color; flash.enabled = age < Duration;
        }

        private void OnDisable() { age = Duration; Illumination = 0; if (flash != null) flash.enabled = false; }
    }
}
