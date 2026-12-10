using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Playables;

namespace BeneathTheVeil.UI
{
    public enum AudioBus { Music, Ambience, Effects }

    /// <summary>Routes sound sources to independent mixer buses; source volume remains the authored local gain.</summary>
    public static class AudioRouting
    {
        public const string MixerResource = "Audio/TowerMix";
        private static readonly string[] BusNames = { "Music", "Ambience", "Effects" };
        private static readonly AudioMixerGroup[] Groups = new AudioMixerGroup[3];
        private static AudioMixer mixer;
        private static bool reportedMissing;

        public static AudioMixer Mixer
        {
            get
            {
                if (mixer == null)
                {
                    mixer = Resources.Load<AudioMixer>(MixerResource);
                    if (mixer == null && !reportedMissing)
                    {
                        Debug.LogError("TowerMix is missing. Create the mixer and expose its category gains before building.");
                        reportedMissing = true;
                    }
                    if (mixer != null)
                    {
                        for (int i = 0; i < BusNames.Length; i++)
                        {
                            var matches = mixer.FindMatchingGroups("Master/" + BusNames[i]);
                            Groups[i] = matches.Length == 1 ? matches[0] : null;
                            if (Groups[i] == null) Debug.LogError("Missing or ambiguous mixer bus: " + BusNames[i]);
                        }
                    }
                }
                return mixer;
            }
        }

        public static float ToDecibels(float linearGain)
        {
            return Mathf.Clamp(20f * Mathf.Log10(Mathf.Max(.0001f, Mathf.Clamp01(linearGain))), -80f, 0f);
        }

        public static void ApplyGains(float music, float ambience, float effects)
        {
            var target = Mixer;
            if (target == null) return;
            SetGain(target, "MusicVolume", music);
            SetGain(target, "AmbienceVolume", ambience);
            SetGain(target, "EffectsVolume", effects);
        }

        private static void SetGain(AudioMixer target, string parameter, float gain)
        {
            if (!target.SetFloat(parameter, ToDecibels(gain)))
                Debug.LogError("Missing exposed mixer parameter: " + parameter);
        }

        public static void Configure(AudioSource source, AudioBus bus, float baseVolume)
        {
            if (source == null) return;
            source.volume = baseVolume;
            Route(source, bus);
        }

        public static void Route(AudioSource source, AudioBus bus)
        {
            if (source == null || Mixer == null) return;
            var group = Groups[(int)bus];
            if (group != null) source.outputAudioMixerGroup = group;
        }

        public static bool IsRoutedTo(AudioSource source, AudioBus bus)
        {
            return source != null && Mixer != null && Groups[(int)bus] != null &&
                source.outputAudioMixerGroup == Groups[(int)bus];
        }

        /// <summary>
        /// One-time migration of authored scene sources, including inactive prefab instances.
        /// Explicit runtime registrations and inherited mixer groups are left intact.
        /// </summary>
        public static void RouteExistingSources()
        {
            var target = Mixer;
            if (target == null) return;
            foreach (var source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (source.outputAudioMixerGroup != null && source.outputAudioMixerGroup.audioMixer == target) continue;
                Route(source, AuthoredBus(source));
            }
        }

        private static AudioBus AuthoredBus(AudioSource source)
        {
            // The existing cinematic Timeline is controlled by the Music setting.
            if (source.GetComponent<PlayableDirector>() != null) return AudioBus.Music;
            // These are the authored environmental loops, not a heuristic based on looping or arbitrary names.
            switch (source.clip != null ? source.clip.name : string.Empty)
            {
                case "amb_tower_drone":
                case "amb_floor21_deep":
                case "amb_floor_whispers":
                case "amb_sanctuary_peace":
                case "amb_veil_hum":
                    return AudioBus.Ambience;
                default:
                    return AudioBus.Effects;
            }
        }
    }
}
