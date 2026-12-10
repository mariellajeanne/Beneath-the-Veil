using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// a thin golden outline on the focused button, shown only while the player navigates with the
    /// keyboard (arrows, Tab, WASD); any mouse movement or click hides it. Uses the existing UI navigation; the
    /// button's resting look is otherwise untouched.
    /// </summary>
    [RequireComponent(typeof(Outline))]
    public sealed class KeyboardFocusRing : MonoBehaviour
    {
        public static readonly Color Gold = new Color32(255, 214, 102, 240);
        private static bool keyboardMode;
        private static int checkedFrame = -1;
        /// <summary>Ring colour and thickness while focused (the ending buttons use a warm white).</summary>
        public Color FocusColor = Gold;
        public Vector2 FocusDistance = new Vector2(1.5f, -1.5f);
        private Outline outline;
        private Color restColor;
        private Vector2 restDistance;

        /// <summary>True while the focus ring is drawn (for checks).</summary>
        public bool Showing { get; private set; }
        /// <summary>Whether the last input was keyboard navigation (for checks).</summary>
        public static bool KeyboardMode => keyboardMode;

        private void Awake()
        {
            outline = GetComponent<Outline>();
            restColor = outline.effectColor; restDistance = outline.effectDistance;
        }

        private static void UpdateMode()
        {
            if (checkedFrame == Time.frameCount) return;
            checkedFrame = Time.frameCount;
            var keyboard = Keyboard.current; var mouse = Mouse.current;
            if (keyboard != null && (keyboard.upArrowKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame
                || keyboard.leftArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame || keyboard.tabKey.wasPressedThisFrame
                || keyboard.wKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame))
                keyboardMode = true;
            if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > .01f || mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
                keyboardMode = false;
        }

        /// <summary>Clears keyboard mode (a fresh screen starts without the ring).</summary>
        public static void ResetMode() { keyboardMode = false; }

        private void LateUpdate()
        {
            UpdateMode();
            bool show = keyboardMode && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
            if (show == Showing) return;
            Showing = show;
            outline.effectColor = show ? FocusColor : restColor;
            outline.effectDistance = show ? FocusDistance : restDistance;
        }
    }
}
