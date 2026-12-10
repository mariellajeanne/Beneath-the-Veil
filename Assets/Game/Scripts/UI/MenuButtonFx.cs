using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Title-menu button presentation: clean dark surfaces, a brighter rim and restrained halo that ease in
    /// while the button is hovered or keyboard-selected. Hovering selects the button, so mouse and keyboard
    /// never highlight two entries at once. Disabled buttons stay opaque with a dimmed label.
    /// </summary>
    public sealed class MenuButtonFx : MonoBehaviour, IPointerEnterHandler
    {
        private static readonly Color RestRim = new Color32(140, 117, 181, 145);
        private static readonly Color FocusRim = new Color32(212, 201, 237, 225);
        private static readonly Color FocusText = Color.white;
        private static readonly Color DisabledText = new Color32(150, 142, 190, 255);

        private Button button;
        private FrameBorder rim;
        private TMP_Text label;
        private Image halo;
        private float labelX, focus;

        public static void Attach(Button button, float width, float height)
        {
            var fx = button.gameObject.AddComponent<MenuButtonFx>();
            fx.button = button;
            fx.rim = button.GetComponent<FrameBorder>();
            fx.label = button.GetComponentInChildren<TMP_Text>();
            fx.labelX = fx.label.rectTransform.anchoredPosition.x;
            fx.halo=InterfaceElements.Panel("Button focus glow",button.transform,-24,-20,width+48,height+40,Color.clear);
            fx.halo.sprite=InterfaceElements.SoftGlow;fx.halo.raycastTarget=false;fx.halo.transform.SetAsFirstSibling();
            fx.Apply();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (button != null && button.interactable && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject);
        }

        private void Update()
        {
            bool active = button.interactable && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
            focus = Mathf.MoveTowards(focus, active ? 1 : 0, Time.unscaledDeltaTime / .14f);
            Apply();
        }

        private void Apply()
        {
            float t = Mathf.SmoothStep(0, 1, focus);
            if (!button.interactable)
            {
                label.color = DisabledText;
                if (rim != null) rim.effectColor = new Color(RestRim.r, RestRim.g, RestRim.b, .45f);
                halo.color=Color.clear;
                return;
            }
            label.color = Color.Lerp(InterfaceElements.TextColor, FocusText, t);
            label.rectTransform.anchoredPosition = new Vector2(labelX, label.rectTransform.anchoredPosition.y);
            if (rim != null) rim.effectColor = Color.Lerp(RestRim, FocusRim, t);
            halo.color=new Color(.84f,.8f,1,t*.012f);
        }

    }
}
