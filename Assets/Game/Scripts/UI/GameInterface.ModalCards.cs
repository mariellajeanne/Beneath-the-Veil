using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// the pause menu and confirmation popups are compact cards that hug their content, centred over
    /// the game, which stays visible behind a dim and a soft blur (a global Gaussian depth-of-field volume that only
    /// exists while such a card is open). Full-screen windows (Journal, Settings, How to Play) keep the framed backdrop.
    /// </summary>
    public partial class GameInterface
    {
        public const float ModalPadding = 44f;
        private Volume menuBlur;
        public bool MenuBlurActive => menuBlur != null && menuBlur.weight > 0 || TitleModalBackgroundActive && titleModalBlend>0 && (settings==null || settings.BackgroundBlur!=2);
        public float MenuBlurRadius => menuBlur != null && menuBlur.profile.TryGet(out DepthOfField dof) ? dof.gaussianMaxRadius.value : 0f;

        private void SetMenuBlur(bool on)
        {
            if (on && menuBlur == null)
            {
                var holder = new GameObject("Menu blur");
                holder.transform.SetParent(transform, false);
                holder.layer = gameObject.layer;
                menuBlur = holder.AddComponent<Volume>();
                menuBlur.isGlobal = true; menuBlur.priority = 220;
                menuBlur.profile = ScriptableObject.CreateInstance<VolumeProfile>();
                var blur = menuBlur.profile.Add<DepthOfField>(false);
                blur.mode.Override(DepthOfFieldMode.Gaussian);
                blur.gaussianStart.Override(0f);
                blur.gaussianEnd.Override(.6f);
                blur.gaussianMaxRadius.Override(1.5f);
                blur.highQualitySampling.Override(true);
            }
            // Background blur Full / Reduced / Off (Settings > Graphics).
            int level = settings != null ? settings.BackgroundBlur : 0;
            if (menuBlur != null && menuBlur.profile.TryGet(out DepthOfField dof)) dof.gaussianMaxRadius.Override(level == 1 ? .75f : 1.5f);
            if (menuBlur != null) menuBlur.weight = on && level != 2 ? 1 : 0;
        }

        /// <summary>Dim and blur behind a compact card; returns the card's backing panel, centred on screen.</summary>
        private Image ModalCard(string name, float width, float height)
        {
            var dim=Panel("Veil dim", overlay, 0, 0, 1920, 1080, new Color(.02f, .015f, .06f, .62f));dim.gameObject.AddComponent<ViewportCover>();
            if(TitleModalBackgroundActive){titleModalDim=dim;var c=dim.color;c.a=0;dim.color=c;}
            SetMenuBlur(true);
            float x = (1920 - width) / 2, y = (1080 - height) / 2;
            var shadow = Panel(name + " shadow", overlay, x - 60, y - 50, width + 120, height + 100, new Color(0, 0, 0, .55f));
            shadow.sprite = SoftGlow; shadow.raycastTarget = false;
            var card = FramedPanel(name, overlay, x, y, width, height, Surface);
            card.sprite = RoundedSprite; card.type = Image.Type.Sliced;
            return card;
        }

        /// <summary>Height a wrapped text block needs at <paramref name="width"/>.</summary>
        private static float Measure(TMP_Text text, float width) => Mathf.Ceil(text.GetPreferredValues(text.text, width, 0).y);
    }
}
