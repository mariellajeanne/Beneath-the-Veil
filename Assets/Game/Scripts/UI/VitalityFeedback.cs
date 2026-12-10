using System;
using BeneathTheVeil.Environment;
using UnityEngine;

namespace BeneathTheVeil.UI
{
    public enum VitalityChangeKind { Travel, Poison, Restorative, Sanctuary, Checkpoint, Depletion }

    public readonly struct VitalityChange
    {
        public readonly int Before, After;
        public readonly VitalityChangeKind Kind;
        public int Amount => After - Before;
        public VitalityChange(int before, int after, VitalityChangeKind kind) { Before = before; After = after; Kind = kind; }
    }

    /// <summary>One feedback event per committed resource change; reuses the fader, original chimes and sanctuary audio.</summary>
    public class VitalityFeedback : MonoBehaviour
    {
        [SerializeField] private AudioClip poisonSound;
        [SerializeField] private AudioClip restorativeSound;
        private AudioSource effectAudio;
        private GameSession session;
        private GameInterface view;
        public VitalityChange LastChange { get; private set; }
        public int EventCount { get; private set; }

        public void Initialize(GameSession game, GameInterface interfaceView)
        {
            session = game; view = interfaceView;
            effectAudio = gameObject.AddComponent<AudioSource>();
            effectAudio.playOnAwake = false; effectAudio.spatialBlend = 0;
            AudioRouting.Route(effectAudio, AudioBus.Effects);
            session.VitalityChanged += Present;
        }

        private void Present(VitalityChange change)
        {
            LastChange = change; EventCount++;
            view.AnimateVitality(change);
            switch (change.Kind)
            {
                case VitalityChangeKind.Poison:
                    session.Player.Fader.PulseEdges(new Color(.85f,.12f,.25f), .65f, .9f);
                    if (poisonSound != null) effectAudio.PlayOneShot(poisonSound, .42f);
                    break;
                case VitalityChangeKind.Restorative:
                    session.Player.Fader.PulseEdges(new Color(1f,.68f,.46f), .28f, 1.15f);
                    if (restorativeSound != null) effectAudio.PlayOneShot(restorativeSound,.24f);
                    break;
                case VitalityChangeKind.Sanctuary:
                    // Sanctuary.PlayRecoveryEffect already supplies its authored sound and illumination.
                    session.Player.Fader.PulseEdges(new Color(1f,.77f,.43f), .38f, 1.7f);
                    break;
                case VitalityChangeKind.Checkpoint:
                    session.Player.Fader.PulseEdges(new Color(.86f,.7f,1f), .18f, 1.1f);
                    break;
                // Travel: applied on arrival; GameInterface presents it with the motion-sickness effect
                // (crimson vignette, waver, dimmed senses, narrative message). Not the red damage pulse.
            }
        }

        private void OnDestroy()
        {
            if (session != null) session.VitalityChanged -= Present;
        }
    }
}
