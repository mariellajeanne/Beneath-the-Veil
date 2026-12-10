using BeneathTheVeil.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BeneathTheVeil.UI
{
    /// <summary>Persistent player settings; audio category gains are applied independently of individual sound envelopes.</summary>
    public class GameSettings : MonoBehaviour
    {
        public float Master { get; private set; }
        public float Music { get; private set; }
        public float Ambience { get; private set; }
        public float Effects { get; private set; }
        public float Sensitivity { get; private set; }
        public float Brightness { get; private set; }
        public bool Invert { get; private set; }
        public bool HeadBob { get; private set; }
        public int DisplayMode { get; private set; }
        /// <summary>Post-elevator nausea distortion: 0 Full, 1 Reduced, 2 Off (motion-sensitivity option).</summary>
        public int NauseaDistortion { get; private set; }
        public static readonly string[] NauseaOptions = { "Full", "Reduced", "Off" };
        /// <summary>Multiplier applied to the arrival ripple.</summary>
        public float NauseaScale => NauseaDistortion == 0 ? 1f : NauseaDistortion == 1 ? .4f : 0f;

        // graphics options, each with a real effect on the URP pipeline or the player loop.
        // None of them touches gameplay information (identity indicators, veils, markers, HUD, Journal).
        public static readonly string[] QualityOptions = { "Low", "Medium", "High" };
        public static readonly string[] RenderScaleOptions = { "70%", "85%", "100%" };
        public static readonly string[] BlurOptions = { "Full", "Reduced", "Off" };
        public static readonly string[] FrameLimitOptions = { "30 FPS", "60 FPS", "120 FPS", "Unlimited" };
        private static readonly float[] ShadowDistances = { 20f, 35f, 50f };
        private static readonly int[] ShadowResolutions = { 1024, 2048, 2048 };
        private static readonly float[] RenderScales = { .7f, .85f, 1f };
        private static readonly int[] FrameLimits = { 30, 60, 120, -1 };
        /// <summary>0 Low, 1 Medium, 2 High: shadow distance and shadow-map resolution.</summary>
        public int Quality { get; private set; }
        /// <summary>0 70%, 1 85%, 2 100%: the 3D view's render scale (the interface stays sharp).</summary>
        public int RenderScaleLevel { get; private set; }
        public bool Bloom { get; private set; }
        /// <summary>0 Full, 1 Reduced, 2 Off: the blur behind pause and other popups.</summary>
        public int BackgroundBlur { get; private set; }
        public bool VSync { get; private set; }
        /// <summary>0 30, 1 60, 2 120, 3 Unlimited (ignored while VSync is on).</summary>
        public int FrameLimit { get; private set; }
        public float RenderScaleValue => RenderScales[RenderScaleLevel];
        public float ShadowDistanceValue => ShadowDistances[Quality];
        private UniversalRenderPipelineAsset originalPipeline, runtimePipeline;
        private bool pipelineSwapped;
        private int originalVSync, originalFrameRate;
        private Volume bloomVolume;
        private UnityEngine.Rendering.Universal.Bloom bloomOverride;

        /// <summary>
        /// Default post-exposure. Raised from 0.2 after laptop playtests read too dark; a new key makes
        /// existing installs adopt it once while later player choices still persist.
        /// </summary>
        public const float DefaultBrightness = 0f, MinBrightness = -0.4f, MaxBrightness = 1.6f;
        private const string BrightnessKey = "btv.brightness.v2";
        private FirstPersonController controller;
        private ColorAdjustments adjustment;

        public void Initialize(FirstPersonController player)
        {
            controller = player;
            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100;
            volume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            adjustment = volume.profile.Add<ColorAdjustments>(false);
            adjustment.postExposure.overrideState = true;
            // A separate high-priority volume switches bloom off when asked (otherwise it overrides nothing).
            var holder = new GameObject("Graphics overrides");
            holder.transform.SetParent(transform, false);
            bloomVolume = holder.AddComponent<Volume>();
            bloomVolume.isGlobal = true; bloomVolume.priority = 400;
            bloomVolume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            bloomOverride = bloomVolume.profile.Add<UnityEngine.Rendering.Universal.Bloom>(false);
            // Quality and render scale act on a runtime copy of the pipeline asset, never the project asset itself.
            originalPipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (originalPipeline == null) originalPipeline = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            // In the Editor the project settings are left untouched (they could be saved with a runtime-only asset);
            // the values are still computed and exposed, and the player build applies them.
            if (originalPipeline != null && !Application.isEditor)
            {
                runtimePipeline = Instantiate(originalPipeline);
                runtimePipeline.name = originalPipeline.name + " (runtime)";
                pipelineSwapped = QualitySettings.renderPipeline != null;
                if (pipelineSwapped) QualitySettings.renderPipeline = runtimePipeline;
                else GraphicsSettings.defaultRenderPipeline = runtimePipeline;
            }
            originalVSync = QualitySettings.vSyncCount; originalFrameRate = Application.targetFrameRate;
            AudioRouting.RouteExistingSources();
            Load();
        }

        public void Load()
        {
            Master = PlayerPrefs.GetFloat("btv.master", 0.8f);
            Music = PlayerPrefs.GetFloat("btv.music", 0.8f);
            Ambience = PlayerPrefs.GetFloat("btv.ambience", 0.75f);
            Effects = PlayerPrefs.GetFloat("btv.effects", 0.85f);
            Sensitivity = PlayerPrefs.GetFloat("btv.sensitivity", 0.08f);
            Brightness = Mathf.Clamp(PlayerPrefs.GetFloat(BrightnessKey, DefaultBrightness), MinBrightness, MaxBrightness);
            Invert = PlayerPrefs.GetInt("btv.invert", 0) == 1;
            HeadBob = PlayerPrefs.GetInt("btv.headbob", 1) == 1;
            NauseaDistortion = Mathf.Clamp(PlayerPrefs.GetInt("btv.nausea", 0), 0, 2);
            DisplayMode = Mathf.Clamp(PlayerPrefs.GetInt("btv.display", 1), 0, 2);
            Quality = Mathf.Clamp(PlayerPrefs.GetInt("btv.quality", 2), 0, 2);
            RenderScaleLevel = Mathf.Clamp(PlayerPrefs.GetInt("btv.renderscale", 2), 0, 2);
            Bloom = PlayerPrefs.GetInt("btv.bloom", 1) == 1;
            BackgroundBlur = Mathf.Clamp(PlayerPrefs.GetInt("btv.blur", 0), 0, 2);
            VSync = PlayerPrefs.GetInt("btv.vsync", 0) == 1;
            FrameLimit = Mathf.Clamp(PlayerPrefs.GetInt("btv.framelimit", 3), 0, 3);
            Apply();
            ApplyGraphics();
            if (!Application.isEditor)
            {
                int width = PlayerPrefs.GetInt("btv.width", Screen.width), height = PlayerPrefs.GetInt("btv.height", Screen.height);
                SetDisplay(width, height, DisplayMode);
            }
        }

        public void Set(string setting, float value)
        {
            switch (setting)
            {
                case "master": Master = Mathf.Clamp01(value); break;
                case "music": Music = Mathf.Clamp01(value); break;
                case "ambience": Ambience = Mathf.Clamp01(value); break;
                case "effects": Effects = Mathf.Clamp01(value); break;
                case "sensitivity": Sensitivity = Mathf.Clamp(value, 0.01f, 0.5f); break;
                case "brightness": Brightness = Mathf.Clamp(value, MinBrightness, MaxBrightness); break;
            }
            PlayerPrefs.SetFloat(setting == "brightness" ? BrightnessKey : "btv." + setting, value);
            Apply();
        }

        public void SetInvert(bool invert)
        {
            Invert = invert;
            PlayerPrefs.SetInt("btv.invert", invert ? 1 : 0);
            Apply();
        }

        public void SetHeadBob(bool enabled)
        {
            HeadBob = enabled;
            PlayerPrefs.SetInt("btv.headbob", enabled ? 1 : 0);
            PlayerPrefs.Save();
            Apply();
        }

        public void SetNauseaDistortion(int level)
        {
            NauseaDistortion = Mathf.Clamp(level, 0, 2);
            PlayerPrefs.SetInt("btv.nausea", NauseaDistortion);
            PlayerPrefs.Save();
        }

        public void SetQuality(int level) { Quality = Mathf.Clamp(level, 0, 2); SaveGraphics(); }
        public void SetRenderScale(int level) { RenderScaleLevel = Mathf.Clamp(level, 0, 2); SaveGraphics(); }
        public void SetBloom(bool on) { Bloom = on; SaveGraphics(); }
        public void SetBackgroundBlur(int level) { BackgroundBlur = Mathf.Clamp(level, 0, 2); SaveGraphics(); }
        public void SetVSync(bool on) { VSync = on; SaveGraphics(); }
        public void SetFrameLimit(int level) { FrameLimit = Mathf.Clamp(level, 0, 3); SaveGraphics(); }

        private void SaveGraphics()
        {
            PlayerPrefs.SetInt("btv.quality", Quality); PlayerPrefs.SetInt("btv.renderscale", RenderScaleLevel);
            PlayerPrefs.SetInt("btv.bloom", Bloom ? 1 : 0); PlayerPrefs.SetInt("btv.blur", BackgroundBlur);
            PlayerPrefs.SetInt("btv.vsync", VSync ? 1 : 0); PlayerPrefs.SetInt("btv.framelimit", FrameLimit);
            PlayerPrefs.Save();
            ApplyGraphics();
        }

        private void ApplyGraphics()
        {
            if (runtimePipeline != null)
            {
                runtimePipeline.shadowDistance = ShadowDistances[Quality];
                runtimePipeline.mainLightShadowmapResolution = ShadowResolutions[Quality];
                runtimePipeline.renderScale = RenderScales[RenderScaleLevel];
            }
            if (bloomOverride != null) { bloomOverride.intensity.overrideState = !Bloom; bloomOverride.intensity.value = 0f; }
            if (!Application.isEditor) QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync ? -1 : FrameLimits[FrameLimit];
        }

        /// <summary>The panel's own resolution (what the desktop runs at), used for full-screen modes.</summary>
        public static Vector2Int NativeResolution
        {
            get
            {
                int w = Display.main != null ? Display.main.systemWidth : 0, h = Display.main != null ? Display.main.systemHeight : 0;
                if (w < 640 || h < 480) { w = Screen.currentResolution.width; h = Screen.currentResolution.height; }
                return new Vector2Int(Mathf.Max(w, 640), Mathf.Max(h, 480));
            }
        }

        public static bool MatchesNativeAspect(Vector2Int size)
        {
            Vector2Int native = NativeResolution;
            return Mathf.Abs((float)size.x / size.y - (float)native.x / native.y) < .01f;
        }

        /// <summary>
        /// A size that never distorts the image. Fullscreen and Borderless only accept sizes with the panel's own
        /// aspect ratio that fit on it (anything else, such as 1920×1080 on a 16:10 laptop, would be stretched by
        /// the display or GPU scaler); otherwise the native resolution is used. Windowed sizes keep their own
        /// aspect and are shrunk to fit the desktop.
        /// </summary>
        public static Vector2Int ResolveDisplay(int width, int height, int mode)
        {
            Vector2Int native = NativeResolution, size = new Vector2Int(width, height);
            if (width < 640 || height < 480) return native;
            if (mode != 2) return size.x <= native.x && size.y <= native.y && MatchesNativeAspect(size) ? size : native;
            float fit = Mathf.Min(1f, native.x / (float)width, (native.y - 80f) / height);
            return fit < 1f ? new Vector2Int(Mathf.RoundToInt(width * fit), Mathf.RoundToInt(height * fit)) : size;
        }

        public void SetDisplay(int width, int height, int mode)
        {
            mode = Mathf.Clamp(mode, 0, 2);
            Vector2Int size = ResolveDisplay(width, height, mode);
            width = size.x; height = size.y;
            DisplayMode = mode;
            PlayerPrefs.SetInt("btv.width", width);
            PlayerPrefs.SetInt("btv.height", height);
            PlayerPrefs.SetInt("btv.display", mode);
            Screen.SetResolution(width, height, mode == 0 ? FullScreenMode.ExclusiveFullScreen : mode == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
            PlayerPrefs.Save();
            // Brightness is a post-exposure override independent of the swapchain; re-apply it so a mode switch
            // can never leave a stale value behind.
            Apply();
        }

        public void Defaults()
        {
            Set("master", 0.8f); Set("music", 0.8f); Set("ambience", 0.75f); Set("effects", 0.85f);
            Set("sensitivity", 0.08f); Set("brightness", DefaultBrightness); SetInvert(false); SetHeadBob(true); SetNauseaDistortion(0);
            Quality = 2; RenderScaleLevel = 2; Bloom = true; BackgroundBlur = 0; VSync = false; FrameLimit = 3; SaveGraphics();
            // Borderless at the panel's native size presents 1:1 (no letterboxing or scaling on 16:10 laptops).
            Vector2Int native = NativeResolution;
            SetDisplay(native.x, native.y, 1);
        }

        private void Apply()
        {
            AudioListener.volume = Master;
            if (controller != null)
            {
                controller.MouseSensitivity = Sensitivity; controller.InvertY = Invert;
                var bob = controller.GetComponent<BeneathTheVeil.Player.HeadBob>();
                if (bob != null) bob.Enabled = HeadBob;
            }
            if (adjustment != null) adjustment.postExposure.value = Brightness;
            ApplyAudio();
        }

        private void ApplyAudio() => AudioRouting.ApplyGains(Music, Ambience, Effects);

        // Runtime-created one-shot sources use the effects bus unless explicitly routed otherwise.
        public void RegisterAudio(AudioSource source, float baseVolume) => AudioRouting.Configure(source, AudioBus.Effects, baseVolume);
        public void RegisterEffect(AudioSource source, float baseVolume) => AudioRouting.Configure(source, AudioBus.Effects, baseVolume);
        public bool IsEffect(AudioSource source) => AudioRouting.IsRoutedTo(source, AudioBus.Effects);

        private void OnDestroy()
        {
            PlayerPrefs.Save();
            if (adjustment != null) Destroy(GetComponent<Volume>().profile);
            if (bloomVolume != null) Destroy(bloomVolume.profile);
            // Put the project's own pipeline asset and frame pacing back (matters in the Editor and in tests).
            if (runtimePipeline != null)
            {
                if (pipelineSwapped) QualitySettings.renderPipeline = originalPipeline; else GraphicsSettings.defaultRenderPipeline = originalPipeline;
                Destroy(runtimePipeline);
            }
            if (!Application.isEditor) QualitySettings.vSyncCount = originalVSync;
            Application.targetFrameRate = originalFrameRate;
        }
    }
}
