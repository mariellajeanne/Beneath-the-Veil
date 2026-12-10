using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Pixel-stable replacement for the uGUI Outline effect on interface surfaces.
    /// Outline draws four copies of the mesh offset diagonally by a sub-pixel distance, so at
    /// 720p/1080p scaling the right and lower edges of rounded buttons could round away entirely.
    /// This draws an anti-aliased ring inside the host's own bounds instead (so masks and layout
    /// bounds never clip it), while keeping the Outline API (effectColor/effectDistance) that the
    /// interface code already drives for selection and restoration states.
    /// </summary>
    [AddComponentMenu("Beneath the Veil/UI/Frame Border")]
    public class FrameBorder : Outline
    {
        private const int RoundedSize = 64, RoundedRadius = 20, RoundedBorder = 22;
        private const float RoundedTexelsPerUnit = 2f;
        private static readonly Dictionary<int, Sprite> roundedRings = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> squareRings = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> circleRings = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> windowRings = new Dictionary<int, Sprite>();
        /// <summary>corner radii (texels at multiplier 1) of rounded sprites whose radius differs from the shared one.</summary>
        private static readonly Dictionary<Sprite, float> spriteRadii = new Dictionary<Sprite, float>();
        private static readonly Dictionary<int, Dictionary<int, Sprite>> radiusRings = new Dictionary<int, Dictionary<int, Sprite>>();

        /// <summary>Registers a rounded sprite's own corner radius so its border ring follows exactly the same curve.</summary>
        public static void RegisterCornerRadius(Sprite sprite, float radiusTexels) { if (sprite != null) spriteRadii[sprite] = radiusTexels; }

        /// <summary>Checks: the ring's corner radius in interface units (equals the host sprite's when registered).</summary>
        public float RingRadius { get; private set; }

        private Image frame;
        private Image host;
        private Sprite builtFor;
        private int builtKey = -1;

        /// <summary>Smallest ring thickness in reference units; thinner rings fall below one pixel at 720p.</summary>
        public const float MinimumThickness = 1.5f;

        public float Thickness => Mathf.Max(MinimumThickness, Mathf.Max(Mathf.Abs(effectDistance.x), Mathf.Abs(effectDistance.y)));

        public override void ModifyMesh(VertexHelper vh) { }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (frame != null) frame.enabled = true;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (frame != null) frame.enabled = false;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (frame != null) Destroy(frame.gameObject);
        }

        private void LateUpdate()
        {
            if (host == null) host = GetComponent<Image>();
            if (host == null) return;
            if (frame == null)
            {
                var go = new GameObject("Border frame", typeof(RectTransform));
                go.layer = gameObject.layer;
                var rect = (RectTransform)go.transform;
                rect.SetParent(transform, false);
                rect.SetSiblingIndex(0); // above the surface fill, beneath labels and icons
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                rect.pivot = new Vector2(.5f, .5f);
                frame = go.AddComponent<Image>();
                frame.raycastTarget = false;
                frame.maskable = host.maskable;
            }
            Rebuild();
            Color color = effectColor;
            if (useGraphicAlpha) color.a *= host.color.a;
            frame.color = color;
            frame.enabled = enabled && host.enabled;
        }

        private void Rebuild()
        {
            Vector2 size = host.rectTransform.rect.size;
            float thickness = Thickness;
            bool circular = host.sprite != null && host.sprite == InterfaceElements.Circle;
            int key;
            if (circular)
            {
                float diameter = Mathf.Max(1, Mathf.Min(size.x, size.y));
                key = Mathf.Clamp(Mathf.RoundToInt(thickness / diameter * 1000f), 1, 500);
            }
            else key = Mathf.Clamp(Mathf.RoundToInt(thickness * RoundedTexelsPerUnit * 4f), 1, 64);
            if (key == builtKey && host.sprite == builtFor) return;
            builtKey = key; builtFor = host.sprite;
            if (circular)
            {
                frame.sprite = CircleRing(key);
                frame.type = Image.Type.Simple;
                frame.pixelsPerUnitMultiplier = 1;
            }
            else if (host.sprite != null && spriteRadii.TryGetValue(host.sprite, out float radius))
            {
                // The host's own radius in units (texels over its multiplier), drawn at the ring's texel density.
                int texels = Mathf.Clamp(Mathf.RoundToInt(radius / Mathf.Max(.01f, host.pixelsPerUnitMultiplier) * RoundedTexelsPerUnit), 1, RoundedSize / 2 - 1);
                if (!radiusRings.TryGetValue(texels, out var cache)) radiusRings[texels] = cache = new Dictionary<int, Sprite>();
                frame.sprite = SlicedRing(cache, key, texels);
                frame.type = Image.Type.Sliced;
                frame.fillCenter = false;
                frame.pixelsPerUnitMultiplier = RoundedTexelsPerUnit;
                RingRadius = texels / RoundedTexelsPerUnit;
            }
            else
            {
                frame.sprite = host.sprite == null ? SquareRing(key)
                    : host.sprite == InterfaceElements.WindowGradient ? SlicedRing(windowRings, key, 32) : RoundedRing(key);
                RingRadius = host.sprite == null ? 0 : (host.sprite == InterfaceElements.WindowGradient ? 32 : RoundedRadius) / RoundedTexelsPerUnit;
                frame.type = Image.Type.Sliced;
                frame.fillCenter = false;
                frame.pixelsPerUnitMultiplier = RoundedTexelsPerUnit;
            }
        }

        /// <summary>Ring matching the 10-unit corner radius of the shared rounded surface sprite.</summary>
        private static Sprite RoundedRing(int key) => SlicedRing(roundedRings, key, RoundedRadius);

        private static Sprite SquareRing(int key) => SlicedRing(squareRings, key, 0);

        private static Sprite SlicedRing(Dictionary<int, Sprite> cache, int key, int radius)
        {
            if (cache.TryGetValue(key, out var cached) && cached != null) return cached;
            float thickness = key / 4f; // texels
            var texture = new Texture2D(RoundedSize, RoundedSize, TextureFormat.RGBA32, false)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Frame ring" };
            float half = RoundedSize / 2f, inner = half - radius;
            for (int y = 0; y < RoundedSize; y++) for (int x = 0; x < RoundedSize; x++)
            {
                Vector2 q = new Vector2(Mathf.Abs(x + .5f - half) - inner, Mathf.Abs(y + .5f - half) - inner);
                float distance = new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - radius;
                float outer = Mathf.Clamp01(.5f - distance), hole = Mathf.Clamp01(.5f - distance - thickness);
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(outer - hole)));
            }
            texture.Apply(false, true);
            float border = Mathf.Min(RoundedSize / 2 - 1, Mathf.Max(RoundedBorder, Mathf.Ceil(radius + thickness + 2)));
            var sprite = Sprite.Create(texture, new Rect(0, 0, RoundedSize, RoundedSize), new Vector2(.5f, .5f), 100, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            sprite.name = "Frame ring";
            cache[key] = sprite;
            return sprite;
        }

        /// <summary>Ring whose thickness is a fraction (key/1000) of the host diameter.</summary>
        private static Sprite CircleRing(int key)
        {
            if (circleRings.TryGetValue(key, out var cached) && cached != null) return cached;
            const int size = 256;
            float radius = size / 2f, thickness = key / 1000f * size;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Frame circle ring" };
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(radius, radius));
                float outer = Mathf.Clamp01(radius - distance), hole = Mathf.Clamp01(radius - thickness - distance);
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(outer - hole)));
            }
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
            sprite.name = "Frame circle ring";
            circleRings[key] = sprite;
            return sprite;
        }
    }
}
