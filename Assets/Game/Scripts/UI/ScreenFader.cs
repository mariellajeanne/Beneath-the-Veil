using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Full-screen colour overlay for short transitions: travel fades, the drinking flash and
    /// the warm "recovery" glow. The final white-out of the ascent is a separate overlay
    /// animated directly by the Timeline.
    /// </summary>
    public class ScreenFader : MonoBehaviour
    {
        [SerializeField] private Image overlay;
        [SerializeField] private CanvasGroup group;

        private Coroutine routine;
        private Coroutine edgeRoutine;
        private CanvasGroup edgeGroup;
        private Image edgeImage;
        public float EdgeOpacity => edgeGroup != null ? edgeGroup.alpha : 0f;
        public Color EdgeColor => edgeImage != null ? edgeImage.color : Color.clear;

        private void Awake()
        {
            group.alpha = 0f;
        }

        /// <summary>A separate, transparent-centred channel so resource feedback never obscures the view or cancels a collapse fade.</summary>
        public void PulseEdges(Color color, float peak, float duration)
        {
            if (edgeImage == null)
            {
                var root = new GameObject("Vitality edge glow", typeof(RectTransform));
                root.transform.SetParent(transform.parent, false);
                root.transform.SetSiblingIndex(transform.GetSiblingIndex());
                var rect = (RectTransform)root.transform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                edgeImage = root.AddComponent<Image>(); edgeImage.raycastTarget = false;
                var texture = new Texture2D(128,128,TextureFormat.RGBA32,false);
                for (int y=0;y<128;y++) for (int x=0;x<128;x++)
                {
                    float radius = new Vector2((x-63.5f)/63.5f,(y-63.5f)/63.5f).magnitude;
                    float alpha = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.62f,1.35f,radius));
                    texture.SetPixel(x,y,new Color(1,1,1,alpha));
                }
                texture.Apply();
                edgeImage.sprite = Sprite.Create(texture,new Rect(0,0,128,128),new Vector2(.5f,.5f));
                edgeGroup = root.AddComponent<CanvasGroup>(); edgeGroup.blocksRaycasts = false;
            }
            if (edgeRoutine != null) StopCoroutine(edgeRoutine);
            edgeImage.color = color;
            edgeRoutine = StartCoroutine(EdgePulse(Mathf.Clamp01(peak),duration));
        }

        private IEnumerator EdgePulse(float peak,float duration)
        {
            edgeGroup.alpha = 0;
            for (float time=0;time<duration;time+=Time.deltaTime)
            {
                float t=time/duration;
                edgeGroup.alpha = peak * (t<.18f ? Mathf.SmoothStep(0,1,t/.18f) : Mathf.SmoothStep(1,0,(t-.18f)/.82f));
                yield return null;
            }
            edgeGroup.alpha=0;
            edgeRoutine=null;
        }

        /// <summary>Fades the overlay to the given colour and opacity.</summary>
        public Coroutine FadeTo(Color color, float alpha, float duration)
        {
            Stop();
            overlay.color = color;
            routine = StartCoroutine(FadeRoutine(alpha, duration));
            return routine;
        }

        /// <summary>Sets the overlay immediately (no animation).</summary>
        public void SetInstant(Color color, float alpha)
        {
            Stop(); routine = null;
            overlay.color = color; group.alpha = alpha;
        }

        /// <summary>Quick pulse: fade in to <paramref name="peak"/> and back out.</summary>
        public void Flash(Color color, float peak, float duration)
        {
            Stop();
            overlay.color = color;
            routine = StartCoroutine(FlashRoutine(peak, duration));
        }

        private void Stop()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
            }
        }

        private IEnumerator FadeRoutine(float target, float duration)
        {
            float start = group.alpha;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Lerp(start, target, t / duration);
                yield return null;
            }

            group.alpha = target;
        }

        private IEnumerator FlashRoutine(float peak, float duration)
        {
            float half = duration * 0.3f;
            yield return FadeRoutine(peak, half);
            yield return FadeRoutine(0f, duration - half);
        }
    }
}
