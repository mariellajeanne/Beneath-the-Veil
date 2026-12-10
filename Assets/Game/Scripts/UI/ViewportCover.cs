using UnityEngine;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Keeps a full-screen backdrop covering the entire game viewport. The interface is laid out in a fixed
    /// 1920×1080 design rect, so at other aspect ratios (16:10, 4:3, ultrawide) the canvas extends beyond it
    /// and a design-sized backdrop would leave uncovered strips. This stretches the rect to the root
    /// canvas's bounds, expressed in its parent's space, whenever the screen changes.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class ViewportCover : MonoBehaviour
    {
        private RectTransform rect, root;
        private Vector2 lastRootSize = new Vector2(-1, -1);
        private Vector3 lastRootPosition;

        private void OnEnable()
        {
            rect = (RectTransform)transform;
            var canvas = GetComponentInParent<Canvas>();
            root = canvas != null ? (RectTransform)canvas.rootCanvas.transform : null;
            lastRootSize = new Vector2(-1, -1);
            Fit();
            // Also refit right before canvases render, so any resolution change (or off-screen capture) is covered that frame.
            Canvas.willRenderCanvases += Refit;
        }

        private void OnDisable() => Canvas.willRenderCanvases -= Refit;

        private void Refit()
        {
            if (root != null && (root.rect.size != lastRootSize || root.position != lastRootPosition)) Fit();
        }

        private void LateUpdate()
        {
            if (root == null) return;
            if (root.rect.size != lastRootSize || root.position != lastRootPosition) Fit();
        }

        public void Fit()
        {
            if (root == null || rect == null || rect.parent == null) return;
            lastRootSize = root.rect.size; lastRootPosition = root.position;
            var parent = (RectTransform)rect.parent;
            var corners = new Vector3[4];
            root.GetWorldCorners(corners);
            Vector2 min = parent.InverseTransformPoint(corners[0]), max = parent.InverseTransformPoint(corners[2]);
            // Anchor to the parent's centre and size the rect to the root bounds (one unit of bleed avoids hairlines).
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = new Vector2(.5f, .5f);
            Vector2 parentCentre = parent.rect.center;
            rect.anchoredPosition = (min + max) * .5f - parentCentre;
            rect.sizeDelta = (max - min) + new Vector2(2, 2);
        }
    }
}
