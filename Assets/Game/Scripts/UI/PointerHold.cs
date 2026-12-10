using UnityEngine;
using UnityEngine.EventSystems;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Reports whether the pointer is currently held down on this element. Only a new press sets it, so a
    /// button held from a previous page can never start a hold here.
    /// </summary>
    public sealed class PointerHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public bool Held { get; private set; }
        public bool PressedThisFrame { get; private set; }
        private int pressedFrame = -1;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            Held = true; pressedFrame = Time.frameCount;
        }

        public void OnPointerUp(PointerEventData eventData) => Held = false;
        public void OnPointerExit(PointerEventData eventData) => Held = false;

        private void LateUpdate() => PressedThisFrame = pressedFrame == Time.frameCount;
        private void OnDisable() => Held = false;
    }
}
