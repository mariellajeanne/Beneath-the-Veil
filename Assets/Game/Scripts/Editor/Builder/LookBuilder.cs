using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>
    /// Post-processing Volume Profiles (base nightmare grade, awakening grade, one subtle grade per depth
    /// theme) and the scene Lighting Settings asset. Everything stays editable as assets under Settings.
    /// </summary>
    public sealed class LookBuilder
    {
        public const string BaseProfilePath = BuildPaths.Settings + "/Volumes/VP_Nightmare_Base.asset";
        public const string AwakeningProfilePath = BuildPaths.Settings + "/Volumes/VP_Awakening.asset";
        public const string LightingPath = BuildPaths.Settings + "/LS_Tower_Realtime.lighting";

        private readonly BuildContext ctx;

        public LookBuilder(BuildContext ctx)
        {
            this.ctx = ctx;
        }

        private VolumeProfile Profile(string name, System.Action<VolumeProfile> fill)
        {
            string path = $"{BuildPaths.Settings}/Volumes/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null && !ctx.Overwrite)
            {
                return existing;
            }

            VolumeProfile profile = existing;
            if (profile == null)
            {
                BuildContext.EnsureFolder($"{BuildPaths.Settings}/Volumes");
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = name;
                AssetDatabase.CreateAsset(profile, path);
            }
            else
            {
                // Rebuild in place (keeps the GUID used by scenes and prefabs).
                foreach (VolumeComponent component in profile.components.ToArray())
                {
                    profile.Remove(component.GetType());
                    Object.DestroyImmediate(component, true);
                }
            }

            fill(profile);
            foreach (VolumeComponent component in profile.components)
            {
                component.name = component.GetType().Name;
                AssetDatabase.AddObjectToAsset(component, profile);
            }

            EditorUtility.SetDirty(profile);
            return profile;
        }

        public VolumeProfile Base => Profile("VP_Nightmare_Base", p =>
        {
            Tonemapping tone = p.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            Bloom bloom = p.Add<Bloom>(true);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.85f);
            bloom.scatter.Override(0.72f);
            bloom.tint.Override(new Color(1f, 0.86f, 0.95f));
            ColorAdjustments color = p.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.7f);
            color.contrast.Override(8f);
            color.saturation.Override(-4f);
            color.colorFilter.Override(new Color(0.96f, 0.92f, 1f));
            SplitToning split = p.Add<SplitToning>(true);
            split.shadows.Override(new Color(0.38f, 0.28f, 0.55f));
            split.highlights.Override(new Color(0.62f, 0.52f, 0.5f));
            split.balance.Override(-15f);
            Vignette vignette = p.Add<Vignette>(true);
            vignette.intensity.Override(0.3f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(MaterialLibrary.Void);
        });

        public VolumeProfile Awakening => Profile("VP_Awakening", p =>
        {
            Bloom bloom = p.Add<Bloom>(true);
            bloom.threshold.Override(0.7f);
            bloom.intensity.Override(2.2f);
            bloom.scatter.Override(0.82f);
            bloom.tint.Override(new Color(1f, 0.85f, 0.62f));
            ColorAdjustments color = p.Add<ColorAdjustments>(true);
            color.postExposure.Override(1.1f);
            color.contrast.Override(-6f);
            color.saturation.Override(8f);
            color.colorFilter.Override(new Color(1f, 0.9f, 0.74f));
            SplitToning split = p.Add<SplitToning>(true);
            split.shadows.Override(new Color(0.82f, 0.5f, 0.67f));
            split.highlights.Override(new Color(1f, 0.9f, 0.63f));
            Vignette vignette = p.Add<Vignette>(true);
            vignette.intensity.Override(0.05f);
        });

        /// <summary>Very light local grade per depth band (no distortion effects: nothing dizzying).</summary>
        public VolumeProfile Theme(int index)
        {
            var d = MaterialLibrary.ThemeDefinitions[index];
            if (index == 0)
            {
                return null;
            }

            (Color filter, float saturation, float vignetteIntensity) = index switch
            {
                1 => (new Color(0.95f, 0.88f, 1f), 2f, 0.32f),
                2 => (new Color(1f, 0.9f, 0.96f), -2f, 0.33f),
                3 => (new Color(0.86f, 0.9f, 1f), -8f, 0.38f),
                _ => (new Color(0.88f, 0.8f, 1f), -14f, 0.44f),
            };
            return Profile($"VP_Theme_{d.name}", p =>
            {
                ColorAdjustments color = p.Add<ColorAdjustments>(true);
                color.colorFilter.Override(filter);
                color.saturation.Override(saturation);
                color.postExposure.Override(0.7f);
                color.contrast.Override(8f + index * 2f);
                Vignette vignette = p.Add<Vignette>(true);
                vignette.intensity.Override(vignetteIntensity);
                vignette.smoothness.Override(0.45f);
                vignette.color.Override(MaterialLibrary.Void);
            });
        }

        /// <summary>Realtime-only lighting (no baking needed to open, play or build the scene).</summary>
        public LightingSettings Lighting => ctx.GetOrCreate(LightingPath, () =>
        {
            var settings = new LightingSettings { name = "LS_Tower_Realtime", bakedGI = false, realtimeGI = false };
            return settings;
        });
    }
}
