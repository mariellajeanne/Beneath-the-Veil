using BeneathTheVeil.Environment;
using BeneathTheVeil.Player;
using UnityEngine;

namespace BeneathTheVeil.Interactions
{
    /// <summary>
    /// The mechanism at the centre of the ascension platform on Floor 21. The player activates
    /// it manually; only then does the FinalAscent Timeline release the monuments' energy and
    /// lift the platform. While not every monument is lit it stays dormant (preview gate that
    /// mirrors the monuments' visible state; the real progression rule belongs to later phases).
    /// </summary>
    public class AscensionActivator : Interactable
    {
        [SerializeField] private FinalChamber chamber;
        [Tooltip("Uncheck to allow activation regardless of the monuments (testing).")]
        [SerializeField] private bool requireAllMonuments = true;

        private bool activated;
        /// <summary>player-facing name and prompts of the final activation object.</summary>
        public const string HeartName = "The Tower's Heart", AwakenPrompt = "Awaken the Heart", LockedPrompt = "The Heart lies dormant.";

        public override bool CanInteract(PlayerInteractor interactor) => base.CanInteract(interactor) && !activated;

        public override string GetPrimaryPrompt(PlayerInteractor interactor)
        {
            if (!requireAllMonuments || chamber.AllMonumentsIlluminated)
            {
                return primaryPrompt;
            }

            return LockedPrompt; // the Tower's Heart
        }

        /// <summary>Hold to Awaken takes half as long as the serialized duration (1.5 s → 0.75 s).</summary>
        public const float AwakenHoldScale = .5f;

        /// <summary>Only the real activation needs the hold; reading the dormant state is immediate.</summary>
        public override float GetPrimaryHoldDuration(PlayerInteractor interactor)
        {
            return !requireAllMonuments || chamber.AllMonumentsIlluminated ? primaryHoldDuration * AwakenHoldScale : 0f;
        }

        public override void Interact(PlayerInteractor interactor)
        {
            if (requireAllMonuments && !chamber.AllMonumentsIlluminated)
            {
                interactor.PromptUI.ShowToast("Restore all six sanctuaries to awaken the Tower's Heart.");
                return;
            }

            Activate(interactor);
        }

        /// <summary>Starts the ascent cinematic (also used by the debug tools).</summary>
        public void Activate(PlayerInteractor interactor)
        {
            if (GameSession.Active != null && !GameSession.Active.BeginAscent()) return;
            activated = true;
            interactor.Controller.ControlsEnabled = false;
            // fade to black and back, then the original activation and ascent cutscene in full.
            if (GameSession.Active != null && isActiveAndEnabled) StartCoroutine(FadeIntoAscent());
            else { chamber.AscentDirector.time = 0; chamber.AscentDirector.Play(); }
        }

        // fade to black (0.5 s), hold black (0.8 s), fade back (0.5 s), then the original activation
        // and ascent cutscene from its first frame.
        public const float FadeIn = .5f, HoldBlack = .8f, FadeOut = .5f;
        public static float FadeTransitionDuration => FadeIn + HoldBlack + FadeOut;
        /// <summary>True while the pre-cutscene fade runs (the Timeline has not started yet).</summary>
        public bool FadeTransitionActive { get; private set; }
        /// <summary>The fade's current black opacity (0 when none), for checks.</summary>
        public float FadeOpacity { get; private set; }
        /// <summary>True once the cutscene camera and opening frame were set up under the black screen.</summary>
        public bool CutscenePrepared { get; private set; }

        /// <summary>Just past the Timeline's switch to the cinematic camera (its activation clip's start).</summary>
        private double PreparedTime
        {
            get
            {
                if (chamber.AscentDirector.playableAsset is UnityEngine.Timeline.TimelineAsset timeline)
                    foreach (var track in timeline.GetOutputTracks())
                        if (track is UnityEngine.Timeline.ActivationTrack && track.name == "Cinematic Camera")
                            foreach (var clip in track.GetClips()) return clip.start + .01;
                return .03;
            }
        }

        private System.Collections.IEnumerator FadeIntoAscent()
        {
            FadeTransitionActive = true;
            // Its own top-most overlay canvas: independent of the HUD and prompt canvases the cinematic hides.
            var holder = new GameObject("Ascent fade transition");
            var canvas = holder.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000;
            var black = new GameObject("Ascent fade", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            black.transform.SetParent(holder.transform, false);
            var rect = (RectTransform)black.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = black.GetComponent<UnityEngine.UI.Image>(); image.raycastTarget = false;
            void Set(float a) { FadeOpacity = a; image.color = new Color(0, 0, 0, a); }
            Set(0);
            for (float t = 0; t < FadeIn; t += Time.unscaledDeltaTime) { Set(Mathf.SmoothStep(0, 1, t / FadeIn)); yield return null; }
            Set(1);
            // while fully black, cut to the cutscene: evaluate the Timeline just past its camera switch
            // (cinematic camera on, player hidden, opening framing and poses) and hold that frame, so the switch is
            // never seen and nothing important plays unseen.
            var director = chamber.AscentDirector;
            director.time = PreparedTime;
            director.Evaluate();
            CutscenePrepared = true;
            yield return new WaitForSecondsRealtime(HoldBlack);
            for (float t = 0; t < FadeOut; t += Time.unscaledDeltaTime) { Set(1 - Mathf.SmoothStep(0, 1, t / FadeOut)); yield return null; }
            Set(0);
            Destroy(holder);
            FadeTransitionActive = false;
            // The original activation and ascent play from the prepared frame, in full view.
            director.time = PreparedTime;
            director.Play();
            GameSession.Active?.CinematicPlaybackStarted();
        }

        public void ResetPreview()
        {
            activated = false;
        }
    }
}
