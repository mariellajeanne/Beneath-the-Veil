using BeneathTheVeil.Player;
using BeneathTheVeil.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Builds the first-person player prefab with its HUD (prompt, target label, toasts, reading panel,
    /// screen fader). Everything the player scripts reference lives inside this one prefab.
    /// </summary>
    public sealed class PlayerPrefabBuilder
    {
        private readonly BuildContext ctx;
        private readonly InteractablePrefabs interactables;

        public PlayerPrefabBuilder(BuildContext ctx, InteractablePrefabs interactables)
        {
            this.ctx = ctx;
            this.interactables = interactables;
        }

        public GameObject Player(GameObject projectile)
        {
            string path = BuildPaths.PrefabsCore + "/Player.prefab";
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var root = new GameObject("Player") { layer = ProjectSetup.PlayerLayer, tag = "Player" };
            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.3f;
            cc.slopeLimit = 45f;
            cc.skinWidth = 0.04f;
            var controller = root.AddComponent<FirstPersonController>();
            var interactor = root.AddComponent<PlayerInteractor>();
            var carrier = root.AddComponent<PlayerGemCarrier>();
            var targeting = root.AddComponent<ElixirTargeting>();

            GameObject pivot = Make.Group("CameraPivot", root.transform, new Vector3(0f, 1.62f, 0f));
            GameObject cameraGo = Make.Group("MainCamera", pivot.transform);
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 140f;
            camera.fieldOfView = 70f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = MaterialLibrary.Void;
            var cameraData = cameraGo.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraGo.AddComponent<AudioListener>();

            GameObject carry = Make.Group("CarryAnchor", cameraGo.transform, new Vector3(0.26f, -0.22f, 0.55f));
            GameObject held = Make.Group("HeldBottle", cameraGo.transform, new Vector3(0.24f, -0.3f, 0.45f), new Vector3(-12f, -10f, 8f));
            interactables.AddBottleVisual(held.transform, false);
            held.SetActive(false);
            GameObject throwOrigin = Make.Group("ThrowOrigin", cameraGo.transform, new Vector3(0.2f, -0.12f, 0.5f));

            (InteractionPromptUI prompt, ScreenFader fader) = BuildHud(root.transform, UiSprites.Ring(ctx), UiSprites.Disc(ctx));

            Wire.Ref(controller, "cameraPivot", pivot.transform);
            Wire.Ref(controller, "moveAction", ProjectSetup.GetAction("Move"));
            Wire.Ref(controller, "lookAction", ProjectSetup.GetAction("Look"));
            Wire.Ref(controller, "sprintAction", ProjectSetup.GetAction("Sprint"));

            Wire.Ref(interactor, "viewCamera", camera);
            Wire.Ref(interactor, "promptUI", prompt);
            Wire.Ref(interactor, "fader", fader);
            Wire.Ref(interactor, "gemCarrier", carrier);
            Wire.Ref(interactor, "elixirTargeting", targeting);
            Wire.Ref(interactor, "controller", controller);
            Wire.Ref(interactor, "interactAction", ProjectSetup.GetAction("Interact"));
            Wire.Ref(interactor, "secondaryAction", ProjectSetup.GetAction("Secondary"));
            Wire.Mask(interactor, "detectionMask", (1 << ProjectSetup.InteractableLayer) | 1);

            Wire.Ref(carrier, "carryAnchor", carry.transform);

            Wire.Ref(targeting, "interactor", interactor);
            Wire.Ref(targeting, "viewCamera", camera);
            Wire.Ref(targeting, "heldBottle", held);
            Wire.Ref(targeting, "throwOrigin", throwOrigin.transform);
            Wire.Ref(targeting, "projectilePrefab", projectile.GetComponent<BeneathTheVeil.Interactions.ElixirProjectile>());
            Wire.Ref(targeting, "throwAction", ProjectSetup.GetAction("Throw"));
            Wire.Ref(targeting, "cancelAction", ProjectSetup.GetAction("Cancel"));
            Wire.Ref(targeting, "drinkAction", ProjectSetup.GetAction("Interact"));
            Wire.Mask(targeting, "occluderMask", 1 << 0);
            return ctx.SavePrefab(root, path);
        }

        private static TextMeshProUGUI Label(string name, Transform parent, string text, float size, Vector2 anchor, Vector2 position, Vector2 box,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = box;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = alignment;
            tmp.color = new Color(0.95f, 0.92f, 1f);
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            return tmp;
        }

        /// <summary>Key glyph in a ring (track + radial fill over a dark disc) followed by the action label.</summary>
        private static KeyHintView KeyHint(string name, Transform parent, Sprite ring, Sprite disc)
        {
            const float keySize = 60f;
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.spacing = 14f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;

            var key = new GameObject("Key", typeof(RectTransform));
            key.transform.SetParent(go.transform, false);
            var keyLayout = key.AddComponent<LayoutElement>();
            keyLayout.preferredWidth = keyLayout.preferredHeight = keySize;
            keyLayout.minWidth = keyLayout.minHeight = keySize;

            Image Layer(string layerName, Sprite sprite, Color color)
            {
                var layerGo = new GameObject(layerName, typeof(RectTransform));
                layerGo.transform.SetParent(key.transform, false);
                Stretch(layerGo);
                var image = layerGo.AddComponent<Image>();
                image.sprite = sprite;
                image.color = color;
                image.raycastTarget = false;
                return image;
            }

            Layer("Disc", disc, new Color(0.08f, 0.05f, 0.15f, 0.72f));
            Image track = Layer("Ring", ring, new Color(0.85f, 0.76f, 1f, 0.95f));
            Image fill = Layer("Fill", ring, new Color(1f, 0.9f, 0.63f));
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = (int)Image.Origin360.Top;
            fill.fillClockwise = true;
            fill.fillAmount = 0f;

            TextMeshProUGUI glyph = Label("KeyText", key.transform, "E", 28f, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(keySize, keySize));
            glyph.fontStyle = FontStyles.Bold;
            glyph.textWrappingMode = TextWrappingModes.NoWrap;

            TextMeshProUGUI label = Label("Label", go.transform, "Action", 30f, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, keySize),
                TextAlignmentOptions.MidlineLeft);
            label.textWrappingMode = TextWrappingModes.NoWrap;

            var view = go.AddComponent<KeyHintView>();
            Wire.Ref(view, "ring", track);
            Wire.Ref(view, "fill", fill);
            Wire.Ref(view, "keyText", glyph);
            Wire.Ref(view, "labelText", label);
            go.SetActive(false);
            return view;
        }

        private static RectTransform Stretch(GameObject go)
        {
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        public static Canvas Canvas(string name, Transform parent, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.layer = 5;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static CanvasGroup FullScreenOverlay(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch(go);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var group = go.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
            return group;
        }

        private static (InteractionPromptUI, ScreenFader) BuildHud(Transform parent, Sprite ring, Sprite disc)
        {
            Canvas canvas = Canvas("HUD", parent, 10);
            Transform root = canvas.transform;
            var ui = canvas.gameObject.AddComponent<InteractionPromptUI>();

            var crosshair = new GameObject("Crosshair", typeof(RectTransform));
            crosshair.transform.SetParent(root, false);
            var chRect = (RectTransform)crosshair.transform;
            chRect.sizeDelta = new Vector2(6f, 6f);
            var chImage = crosshair.AddComponent<Image>();
            chImage.color = new Color(1f, 0.95f, 1f, 0.55f);
            chImage.raycastTarget = false;

            // Interaction area (bottom centre): hint line, object name, then the key hints in one centred row.
            TextMeshProUGUI prompt = Label("Prompt", root, "", 28f, new Vector2(0.5f, 0f), new Vector2(0f, 250f), new Vector2(1100f, 50f));
            TextMeshProUGUI actionTitle = Label("ActionTitle", root, "", 30f, new Vector2(0.5f, 0f), new Vector2(0f, 200f), new Vector2(900f, 46f));
            actionTitle.color = new Color(1f, 0.88f, 0.68f);
            var row = new GameObject("ActionHints", typeof(RectTransform));
            row.transform.SetParent(root, false);
            var rowRect = (RectTransform)row.transform;
            rowRect.anchorMin = rowRect.anchorMax = new Vector2(0.5f, 0f);
            rowRect.anchoredPosition = new Vector2(0f, 140f);
            rowRect.sizeDelta = new Vector2(1400f, 72f);
            var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.childAlignment = TextAnchor.MiddleCenter;
            rowLayout.spacing = 56f;
            rowLayout.childControlWidth = rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = rowLayout.childForceExpandHeight = false;
            KeyHintView primaryHint = KeyHint("PrimaryHint", row.transform, ring, disc);
            KeyHintView secondaryHint = KeyHint("SecondaryHint", row.transform, ring, disc);
            TextMeshProUGUI target = Label("TargetLabel", root, "", 34f, new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(900f, 60f));
            target.color = new Color(1f, 0.88f, 0.68f);

            var toastGo = new GameObject("Toast", typeof(RectTransform));
            toastGo.transform.SetParent(root, false);
            var toastRect = (RectTransform)toastGo.transform;
            toastRect.anchorMin = toastRect.anchorMax = new Vector2(0.5f, 1f);
            toastRect.anchoredPosition = new Vector2(0f, -150f);
            toastRect.sizeDelta = new Vector2(1200f, 80f);
            var toastGroup = toastGo.AddComponent<CanvasGroup>();
            toastGroup.alpha = 0f;
            TextMeshProUGUI toast = Label("ToastText", toastGo.transform, "", 32f, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200f, 80f));
            toast.color = new Color(1f, 0.92f, 0.75f);

            var panelGo = new GameObject("ReadingPanel", typeof(RectTransform));
            panelGo.transform.SetParent(root, false);
            var panelRect = (RectTransform)panelGo.transform;
            panelRect.sizeDelta = new Vector2(980f, 560f);
            var panelImage = panelGo.AddComponent<Image>();
            panelImage.color = new Color(0.09f, 0.06f, 0.15f, 0.88f);
            panelImage.raycastTarget = false;
            var panel = panelGo.AddComponent<CanvasGroup>();
            panel.alpha = 0f;
            panel.blocksRaycasts = false;
            TextMeshProUGUI title = Label("Title", panelGo.transform, "Inscription", 40f, new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(880f, 60f));
            title.color = new Color(1f, 0.9f, 0.63f);
            TextMeshProUGUI body = Label("Body", panelGo.transform, "", 30f, new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(860f, 360f), TextAlignmentOptions.TopLeft);
            TextMeshProUGUI hint = Label("Hint", panelGo.transform, "<b>[E]</b> Close", 24f, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(600f, 40f));
            hint.color = new Color(0.8f, 0.75f, 0.95f);

            CanvasGroup faderGroup = FullScreenOverlay("ScreenFader", root, Color.black);
            var fader = faderGroup.gameObject.AddComponent<ScreenFader>();
            Wire.Ref(fader, "overlay", faderGroup.GetComponent<Image>());
            Wire.Ref(fader, "group", faderGroup);

            Wire.Ref(ui, "promptText", prompt);
            Wire.Ref(ui, "titleText", actionTitle);
            Wire.Ref(ui, "primaryHint", primaryHint);
            Wire.Ref(ui, "secondaryHint", secondaryHint);
            Wire.Ref(ui, "targetLabelText", target);
            Wire.Ref(ui, "toastText", toast);
            Wire.Ref(ui, "toastGroup", toastGroup);
            Wire.Ref(ui, "readingPanel", panel);
            Wire.Ref(ui, "readingTitle", title);
            Wire.Ref(ui, "readingBody", body);
            return (ui, fader);
        }
    }
}
