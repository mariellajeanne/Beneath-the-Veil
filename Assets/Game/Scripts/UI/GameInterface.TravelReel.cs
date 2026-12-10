using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// Elevator travel display. Departure: the doors close and the world fades smoothly to black behind a
    /// circular serif floor counter. The starting number holds for a moment, the reel rolls like a mechanical
    /// counter (lower floors above, higher floors below) for a time that grows gently with the distance,
    /// and the destination holds before the black lifts. Intermediate numbers are never visits, stops or costs.
    /// Arrival: the single HP deduction is applied as the world becomes visible again, together with a
    /// dizziness effect: the world swims as if seen through gently rippling water (NauseaRippleFeature,
    /// strongest on arrival, then easing away; reducible or off in Settings), with dimmed, desaturated colour,
    /// muffled hearing and only a faint crimson edge hinting at the HP lost. The distortion and post-processing
    /// only touch the world camera, so the HUD, prompts and the white narrative message stay crisp.
    /// </summary>
    public partial class GameInterface
    {
        public const string TravelDrainMessage = "The motion unsettles your senses and saps your strength.";
        /// <summary>Pauses on the starting and destination numbers while the screen is black.</summary>
        public const float TravelHoldStart = .3f, TravelHoldEnd = .3f;
        public const float TravelFadeOut = .5f, TravelLift = .65f;
        /// <summary>Arrival effect length; the message stays fully readable for <see cref="SicknessMessageHold"/>.</summary>
        public const float SicknessDuration = 4.9f, SicknessMessageHold = 3.6f;
        private const float ReelPitch = 150f, ReelCentreY = 548f, ReelFontSize = 112f;
        private static readonly Color DrainRose = new Color(.86f, .42f, .78f);
        /// <summary>Final spec: muted rose-pink (#A83B70) instead of red, for the arrival vignette.</summary>
        private static readonly Color SicknessCrimson = new Color32(0xA8, 0x3B, 0x70, 255);
        [SerializeField] private AudioClip travelDrainSound;
        private Coroutine travelReel, travelSenses, travelSickness;
        private RectTransform reelRoot, sicknessRoot;
        private bool travelArrived;
        private static Sprite edgeSprite;
        private Volume sensesVolume;
        private LensDistortion sensesDistortion;
        private Vignette sensesVignette;
        private ColorAdjustments sensesColour;
        private ChromaticAberration sensesAberration;
        private AudioLowPassFilter sensesLowPass;
        private AudioSource drainSource;
        private DrainGain drainGain;

        /// <summary>Current strength of the departure/arrival sensory effect (0 = normal vision and audio).</summary>
        public float TravelSensesWeight => sensesVolume != null ? sensesVolume.weight : 0f;
        public float TravelLowPassCutoff => sensesLowPass != null && sensesLowPass.enabled ? sensesLowPass.cutoffFrequency : 22000f;
        public bool TravelDistortionActive => BeneathTheVeil.Presentation.NauseaRippleFeature.Strength > .001f;
        /// <summary>Current strength of the world ripple (0 when off, scaled by the Nausea distortion setting).</summary>
        public float TravelRippleStrength => BeneathTheVeil.Presentation.NauseaRippleFeature.Strength;
        /// <summary>Peak opacity of the crimson edge: a faint hint of HP loss, not the dominant effect.</summary>
        public const float SicknessEdgeAlpha = .26f;
        public bool VitalityAboveTransition => vitalityCanvas != null && vitalityCanvas.overrideSorting;
        public bool TravelSicknessActive => travelSickness != null;
        public bool TravelReelVisible => reelRoot != null;
        /// <summary>The floor number the reel currently centres on (fractional while rolling).</summary>
        public float TravelReelValue { get; private set; }

        /// <summary>
        /// Reel duration for a journey: adjacent floors roll almost at once; longer journeys take a little
        /// longer, so the peak scrolling speed grows with the distance instead of the time.
        /// </summary>
        /// <summary>Roll time between the two holds. Longer journeys get slightly more time for their gentler ramps.</summary>
        public static float TravelRollDuration(int distance) => distance <= 1 ? .3f : RollStretch * (.3f + .42f * Mathf.Log(distance));

        // Multi-floor rolls cruise between two long, smooth ramps (each 42% of the roll, velocity following a
        // smoothstep), with the roll 1.4× longer: peak acceleration is about half the former smootherstep's.
        private const float RollRamp = .42f, RollStretch = 1.4f;

        /// <summary>
        /// Eased reel progress: a quick smoothstep flick for adjacent floors; otherwise speed builds gradually,
        /// holds a faster middle and eases off just as gradually, with no sudden change in velocity.
        /// </summary>
        public static float TravelRollEase(float k, int distance)
        {
            k = Mathf.Clamp01(k);
            if (distance <= 1) return Mathf.SmoothStep(0, 1, k);
            const float r = RollRamp, v = 1f / (1f - r);
            // Distance covered while velocity rises along a smoothstep over a ramp of length r.
            float Ramp(float t) { float u = Mathf.Clamp01(t / r); return v * r * (u * u * u - .5f * u * u * u * u); }
            if (k <= r) return Ramp(k);
            if (k >= 1 - r) return 1 - Ramp(1 - k);
            return v * (r * .5f + (k - r));
        }

        /// <summary>
        /// Starts the display. <paramref name="closing"/> is the door-closing phase (black is complete at its
        /// end), <paramref name="rolling"/> the reel's turn between the two number holds. The black lifts when
        /// the session reports the arrival through the Travel Vitality change.
        /// </summary>
        public void BeginTravelReel(int source, int destination, float closing, float rolling)
        {
            EndTravelReel();
            // a nausea effect still playing from the previous ride is NOT cleared here. It keeps its
            // progress, strength and remaining time through the door closing, the black fade and the floor reel (its
            // edges are lifted above the black while the reel shows), and a new arrival blends into a renewed one.
            travelArrived = false;
            if (travelSenses != null) StopCoroutine(travelSenses);
            travelSenses = StartCoroutine(TravelDeparture(closing));
            travelReel = StartCoroutine(TravelReel(source, destination, closing, rolling));
        }

        public void EndTravelReel()
        {
            if (travelReel != null) StopCoroutine(travelReel);
            travelReel = null;
            if (reelRoot != null) { reelRoot.gameObject.SetActive(false); Destroy(reelRoot.gameObject); }
            reelRoot = null;
            if (vitalityCanvas != null) vitalityCanvas.overrideSorting = false;
            if (travelDrainHeld) { travelDrainHeld = false; vitalityElapsed = 0; } // never leave the bar frozen
        }

        private IEnumerator TravelReel(int source, int destination, float closing, float rolling)
        {
            bool ascending = destination < source; // Floor 01 is the top of the tower
            int distance = Mathf.Abs(destination - source);
            reelRoot = Rect("Travel reel", design, 0, 0, 1920, 1080);
            reelRoot.SetAsLastSibling();
            var group = reelRoot.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0; group.blocksRaycasts = group.interactable = false;
            var black = Panel("Travel black", reelRoot, 0, 0, 1920, 1080, Color.black);
            black.raycastTarget = false; black.gameObject.AddComponent<ViewportCover>();
            var glow = Panel("Travel glow", reelRoot, 960 - 420, ReelCentreY - 420, 840, 840, new Color(Accent.r, Accent.g, Accent.b, .07f));
            glow.sprite = SoftGlow; glow.raycastTarget = false;

            var caption = Text("Travel caption", reelRoot, "ELEVATOR", 660, 196, 600, 50, 30, true, TextAlignmentOptions.Center);
            caption.font = TitleFont != null ? TitleFont : caption.font; caption.characterSpacing = 28; caption.color = Secondary;
            var direction = Text("Travel direction", reelRoot, ascending ? "ASCENDING" : "DESCENDING", 660, 812, 600, 50, 24, false, TextAlignmentOptions.Center);
            direction.characterSpacing = 22; direction.color = new Color(Secondary.r, Secondary.g, Secondary.b, .8f);

            // Ornament: thin rails with diamond ends either side of the dial.
            foreach (float side in new[] { -1f, 1f })
            {
                float inner = 960 + side * 190, outer = 960 + side * 340;
                var rail = Panel("Travel rail", reelRoot, Mathf.Min(inner, outer), ReelCentreY - 1, Mathf.Abs(outer - inner), 2, new Color(Accent.r, Accent.g, Accent.b, .55f));
                rail.raycastTarget = false;
                var diamond = Panel("Travel diamond", reelRoot, outer - 7, ReelCentreY - 7, 14, 14, Accent);
                diamond.rectTransform.pivot = new Vector2(.5f, .5f);
                diamond.rectTransform.anchoredPosition = new Vector2(outer, -ReelCentreY);
                diamond.rectTransform.localEulerAngles = new Vector3(0, 0, 45); diamond.raycastTarget = false;
            }
            var halo = Panel("Travel outer ring", reelRoot, 960 - 136, ReelCentreY - 136, 272, 272, new Color(0, 0, 0, 0));
            halo.sprite = Circle; halo.raycastTarget = false;
            var haloRim = halo.gameObject.AddComponent<FrameBorder>(); haloRim.useGraphicAlpha = false;
            haloRim.effectColor = new Color(Accent.r, Accent.g, Accent.b, .45f); haloRim.effectDistance = new Vector2(1.5f, -1.5f);
            var dial = Panel("Travel dial", reelRoot, 960 - 120, ReelCentreY - 120, 240, 240, new Color32(28, 20, 52, 255));
            dial.sprite = Circle; dial.raycastTarget = false;
            var dialRim = dial.gameObject.AddComponent<FrameBorder>();
            dialRim.effectColor = new Color32(214, 196, 255, 255); dialRim.effectDistance = new Vector2(3.5f, -3.5f);

            // Five pooled labels cover the current position and two neighbours on each side.
            var labels = new TextMeshProUGUI[5];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = Text("Travel number", reelRoot, "", 960 - 150, ReelCentreY - 80, 300, 160, ReelFontSize, true, TextAlignmentOptions.CenterGeoAligned);
                labels[i].font = TitleFont != null ? TitleFont : labels[i].font;
                labels[i].textWrappingMode = TextWrappingModes.NoWrap;
                labels[i].rectTransform.pivot = new Vector2(.5f, .5f);
            }

            void Show(float value, float highlight)
            {
                TravelReelValue = value;
                int first = Mathf.FloorToInt(value) - 2;
                for (int i = 0; i < labels.Length; i++)
                {
                    int number = first + i;
                    var label = labels[i];
                    float offset = number - value; // negative = above (lower floor numbers)
                    float distanceFromCentre = Mathf.Abs(offset);
                    bool valid = number >= 1 && number <= 21 && distanceFromCentre < 1.5f;
                    label.gameObject.SetActive(valid);
                    if (!valid) continue;
                    label.text = number.ToString("00");
                    label.rectTransform.anchoredPosition = new Vector2(960, -(ReelCentreY + offset * ReelPitch));
                    float near = Mathf.Clamp01(distanceFromCentre);
                    label.rectTransform.localScale = Vector3.one * (Mathf.Lerp(1f, .4f, near) * (1f + .07f * highlight * (1 - near)));
                    float alpha = distanceFromCentre < 1 ? Mathf.Lerp(1f, .5f, distanceFromCentre) : Mathf.Lerp(.5f, 0f, (distanceFromCentre - 1f) / .5f);
                    Color tint = Color.Lerp(Heading, new Color32(150, 128, 196, 255), near);
                    tint = Color.Lerp(tint, Color.white, highlight * (1 - near));
                    tint.a = alpha;
                    label.color = tint;
                }
            }

            // The Vitality HUD stays above the black for the whole journey; it changes only on arrival.
            if (vitalityCanvas != null) { vitalityCanvas.overrideSorting = true; vitalityCanvas.sortingOrder = 101; }

            Show(source, 0);
            // A smooth fade to black over the end of the door closing, so the world is hidden before repositioning.
            float fade = Mathf.Min(TravelFadeOut, closing);
            if (closing > fade) yield return new WaitForSeconds(closing - fade);
            for (float t = 0; t < fade; t += Time.deltaTime) { group.alpha = Mathf.SmoothStep(0, 1, t / fade); yield return null; }
            group.alpha = 1;

            // Hold the starting number, then roll.
            yield return new WaitForSeconds(TravelHoldStart);
            for (float t = 0; t < rolling; t += Time.deltaTime)
            {
                Show(Mathf.Lerp(source, destination, TravelRollEase(t / rolling, distance)), 0);
                yield return null;
            }
            Show(destination, 0);

            // Hold the destination with one soft glow, then wait for the session's arrival before lifting.
            const float glowTime = .3f;
            for (float t = 0; t < TravelHoldEnd; t += Time.deltaTime)
            {
                float h = t < glowTime ? Mathf.Sin(t / glowTime * Mathf.PI) : 0f;
                Show(destination, h);
                dialRim.effectColor = Color.Lerp(new Color32(214, 196, 255, 255), Color.white, h);
                yield return null;
            }
            Show(destination, 0);
            for (float wait = 0; !travelArrived && wait < 1.5f; wait += Time.deltaTime) yield return null;
            for (float t = 0; t < TravelLift; t += Time.deltaTime)
            {
                group.alpha = 1 - Mathf.SmoothStep(0, 1, t / TravelLift);
                yield return null;
            }
            travelReel = null;
            EndTravelReel();
        }

        /// <summary>Departure: hearing muffles and colour drains as the doors close; held behind the black.</summary>
        private IEnumerator TravelDeparture(float departure)
        {
            EnsureSenses();
            if (travelSickness == null) SetSickness(0f, 0f); // an ongoing nausea keeps driving its own look
            sensesDistortion.intensity.overrideState = false;
            for (float t = 0; t < departure; t += Time.deltaTime) { departureWeight = Mathf.SmoothStep(0, 1, t / departure); ApplySenses(); yield return null; }
            departureWeight = 1; ApplySenses();
            travelSenses = null;
        }

        /// <summary>The departure dulling and the arrival nausea each own a weight; the stronger one is shown, so neither
        /// can reset or cut the other.</summary>
        private float departureWeight, sicknessWeight;
        private void ApplySenses() => ApplySenses(Mathf.Max(departureWeight, sicknessWeight));

        private void ApplySenses(float w)
        {
            sensesVolume.weight = w;
            sensesLowPass.enabled = w > .001f;
            sensesLowPass.cutoffFrequency = Mathf.Lerp(22000f, 1400f, Mathf.Pow(w, .6f));
            if (drainGain != null) drainGain.Gain = w;
        }

        /// <summary>
        /// Arrival effect, started by the Travel Vitality change itself so the deduction, the returning view and
        /// the effect begin together. Strongest as the world reappears, then eases away over several seconds.
        /// </summary>
        private void BeginArrivalSickness(VitalityChange change)
        {
            travelArrived = true;
            if (travelSenses != null) { StopCoroutine(travelSenses); travelSenses = null; }
            departureWeight = 0;
            // an effect still running is renewed in place (one overlay, one coroutine), blending from
            // its current state instead of being torn down and rebuilt.
            if (travelSickness != null && sicknessRoot != null) { sicknessRenew = true; if (drainSource != null) { drainSource.Stop(); drainSource.time = 0; drainSource.Play(); } return; }
            StopSickness();
            travelSickness = StartCoroutine(ArrivalSickness(change));
        }

        private bool sicknessRenew;
        private RectTransform sicknessEdgeLayer;
        /// <summary>Renewals of a still-running nausea effect (for checks).</summary>
        public int TravelSicknessRenewals { get; private set; }
        /// <summary>The nausea edge layer is currently drawn above the travel reel's black (for checks).</summary>
        public bool TravelSicknessAboveReel => sicknessEdgeLayer != null && reelRoot != null && sicknessEdgeLayer.parent == reelRoot.parent
            && sicknessEdgeLayer.GetSiblingIndex() > reelRoot.GetSiblingIndex();

        /// <summary>Edges sit under the HUD normally, and just above the travel black while the floor reel shows.</summary>
        private void PlaceSicknessEdges()
        {
            if (sicknessEdgeLayer == null) return;
            int current = sicknessEdgeLayer.GetSiblingIndex();
            if (reelRoot != null) { if (current < reelRoot.GetSiblingIndex()) sicknessEdgeLayer.SetSiblingIndex(reelRoot.GetSiblingIndex()); } // just after the reel
            else if (hud != null && current > hud.GetSiblingIndex()) sicknessEdgeLayer.SetSiblingIndex(hud.GetSiblingIndex()); // back beneath the HUD
        }

        private IEnumerator ArrivalSickness(VitalityChange change)
        {
            EnsureSenses();
            sicknessRenew = false;
            // The lens swim is replaced by the screen-space ripple, scaled by the Nausea distortion setting.
            sensesDistortion.intensity.overrideState = false;
            float ripple = settings != null ? settings.NauseaScale : 1f;
            if (drainSource != null) { drainSource.Stop(); drainSource.time = 0; drainSource.Play(); }

            // Crimson edges on the HUD layer's underside: drawn over the world, beneath every HUD element.
            sicknessRoot = Rect("Travel sickness", design, 0, 0, 1920, 1080);
            sicknessRoot.SetSiblingIndex(hud != null ? hud.GetSiblingIndex() : 0);
            sicknessEdgeLayer = Rect("Travel sickness edge layer", design, 0, 0, 1920, 1080);
            sicknessEdgeLayer.SetSiblingIndex(sicknessRoot.GetSiblingIndex());
            var edges = Panel("Travel sickness edges", sicknessEdgeLayer, 0, 0, 1920, 1080, new Color(SicknessCrimson.r, SicknessCrimson.g, SicknessCrimson.b, 0));
            edges.sprite = EdgeSprite(); edges.raycastTarget = false; edges.gameObject.AddComponent<ViewportCover>();
            var messageRoot = Rect("Travel sickness message", sicknessRoot, 0, 0, 1920, 1080);
            var messageGroup = messageRoot.gameObject.AddComponent<CanvasGroup>();
            messageGroup.alpha = 0; messageGroup.interactable = messageGroup.blocksRaycasts = false;
            // Final spec: a compact, solid notice in heavy type, placed by the transient layout so it never covers an
            // open inscription, the guide panel or the identity reveal.
            var message = Text("Travel drain message", messageRoot, TravelDrainMessage, 0, 0, 1300, 44, 29, false, TextAlignmentOptions.Center);
            message.fontStyle = FontStyles.Bold; message.textWrappingMode = TextWrappingModes.NoWrap; message.color = Color.white;
            float messageW = Mathf.Min(1400, message.GetPreferredValues(TravelDrainMessage).x + 72), messageH = 70;
            var backing = Panel("Travel message backing", messageRoot, 0, 0, messageW, messageH, new Color(.05f, .03f, .07f, .86f));
            backing.sprite = RoundedSprite; backing.type = Image.Type.Sliced; backing.raycastTarget = false;
            backing.rectTransform.SetAsFirstSibling();
            var messageRim = backing.gameObject.AddComponent<FrameBorder>(); messageRim.effectColor = new Color(SicknessCrimson.r, SicknessCrimson.g, SicknessCrimson.b, .8f); messageRim.effectDistance = new Vector2(1.5f, -1.5f);
            message.rectTransform.sizeDelta = new Vector2(messageW, messageH);
            float messageTop = TransientTop("nausea", messageW, messageH, 760);
            void PlaceMessage(float top)
            {
                backing.rectTransform.anchoredPosition = new Vector2((1920 - messageW) / 2, -top);
                message.rectTransform.anchoredPosition = new Vector2((1920 - messageW) / 2, -top);
            }
            PlaceMessage(messageTop);

            const float fadeIn = .4f, peak = .7f, messageOut = .9f, renewBlend = .45f;
            float total = Mathf.Max(SicknessDuration, fadeIn + SicknessMessageHold + messageOut);
            // Values carried into a renewal: the new effect blends up from where the running one stands.
            float carryW = 0, carryRipple = 0, carryEdge = 0, carryMessage = 0, clock = 0;
            bool renewed = false;
            for (float t = 0; t < total; t += Time.deltaTime, clock += Time.deltaTime)
            {
                if (sicknessRenew)
                {
                    sicknessRenew = false; renewed = true; TravelSicknessRenewals++;
                    carryW = sicknessWeight; carryRipple = BeneathTheVeil.Presentation.NauseaRippleFeature.Strength;
                    carryEdge = edges.color.a; carryMessage = messageGroup.alpha; t = 0;
                    ripple = settings != null ? settings.NauseaScale : 1f;
                }
                float b = renewed ? Mathf.SmoothStep(0, 1, t / renewBlend) : 1f;
                // Full strength while the black lifts, then a long smooth recovery.
                float w = t < peak ? 1f : 1f - Mathf.SmoothStep(0, 1, (t - peak) / (total - peak));
                w = Mathf.Lerp(carryW, w, b);
                sicknessWeight = w; ApplySenses();
                SetSickness(w, clock); // the swim keeps its own continuous clock across renewals
                // The ripple fades in as the black lifts, holds briefly, then eases out a little ahead of the colour.
                BeneathTheVeil.Presentation.NauseaRippleFeature.Strength = Mathf.Lerp(carryRipple, ripple * Mathf.Clamp01(t / .3f) * Mathf.Pow(w, 1.3f), b);
                // Accessibility: the rose edge softens with the Nausea distortion setting (never stronger than before).
                Color e = edges.color; e.a = Mathf.Lerp(carryEdge, SicknessEdgeAlpha * Mathf.Lerp(.6f, 1f, ripple) * w * Mathf.Clamp01(t / .25f), b); edges.color = e;
                PlaceSicknessEdges();
                messageTop = Mathf.Lerp(messageTop, TransientTop("nausea", messageW, messageH, 760), 1 - Mathf.Exp(-12 * Time.deltaTime));
                PlaceMessage(messageTop);
                float fresh = t < fadeIn ? Mathf.SmoothStep(0, 1, t / fadeIn)
                    : t < fadeIn + SicknessMessageHold ? 1f
                    : 1f - Mathf.SmoothStep(0, 1, (t - fadeIn - SicknessMessageHold) / messageOut);
                messageGroup.alpha = renewed && t < fadeIn ? Mathf.Max(carryMessage, fresh) : fresh;
                if (healthFill != null && session != null)
                {
                    Color rest = session.Vitality <= session.Rules.travelCost ? new Color(1, 0.38f, 0.5f) : InterfaceElements.Vitality;
                    healthFill.color = Color.Lerp(rest, DrainRose, .55f * w);
                }
                yield return null;
            }
            sicknessWeight = 0; ApplySenses();
            if (travelSenses == null) SetSickness(0, 0);
            BeneathTheVeil.Presentation.NauseaRippleFeature.Strength = 0;
            if (drainSource != null && travelSenses == null) drainSource.Stop();
            ReleaseTransient("nausea");
            Destroy(sicknessRoot.gameObject); sicknessRoot = null;
            if (sicknessEdgeLayer != null) Destroy(sicknessEdgeLayer.gameObject); sicknessEdgeLayer = null;
            travelSickness = null;
        }

        /// <summary>Drives the arrival look: dark crimson vignette, dimming, desaturation and a slow, small waver.</summary>
        private void SetSickness(float w, float t)
        {
            if (sensesVolume == null) return;
            sensesVignette.color.value = SicknessCrimson;
            sensesVignette.intensity.value = Mathf.Lerp(.16f, .24f, w); // faint: a hint of HP loss, not the main effect
            sensesColour.saturation.value = Mathf.Lerp(-55f, -42f, w);
            sensesColour.postExposure.value = -.55f * Mathf.Max(w, .4f);
            // Two slow, incommensurate sines: an unsteady swim rather than a regular pulse.
            sensesDistortion.intensity.value = -.1f + .07f * Mathf.Sin(t * 1.9f);
            sensesDistortion.xMultiplier.value = .82f + .18f * Mathf.Sin(t * 1.27f);
            sensesDistortion.yMultiplier.value = .82f + .18f * Mathf.Cos(t * 1.61f);
            sensesDistortion.center.value = new Vector2(.5f + .03f * Mathf.Sin(t * .93f), .5f + .025f * Mathf.Cos(t * 1.13f));
            sensesAberration.intensity.value = .18f + .12f * w;
        }

        private void StopSickness()
        {
            if (travelSickness != null) StopCoroutine(travelSickness);
            travelSickness = null;
            if (sicknessRoot != null) Destroy(sicknessRoot.gameObject);
            sicknessRoot = null;
            if (sicknessEdgeLayer != null) Destroy(sicknessEdgeLayer.gameObject);
            sicknessEdgeLayer = null; sicknessRenew = false; sicknessWeight = departureWeight = 0;
            ReleaseTransient("nausea");
            BeneathTheVeil.Presentation.NauseaRippleFeature.Strength = 0;
            if (sensesVolume != null) ApplySenses(0);
            if (drainSource != null) drainSource.Stop();
        }

        private void EnsureSenses()
        {
            if (sensesVolume != null) return;
            var holder = new GameObject("Travel senses");
            holder.transform.SetParent(transform, false);
            holder.layer = gameObject.layer;
            sensesVolume = holder.AddComponent<Volume>();
            sensesVolume.isGlobal = true; sensesVolume.priority = 110; sensesVolume.weight = 0;
            sensesVolume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            sensesColour = sensesVolume.profile.Add<ColorAdjustments>(false);
            sensesColour.saturation.Override(-55f);
            sensesColour.postExposure.Override(-.3f);
            sensesVignette = sensesVolume.profile.Add<Vignette>(false);
            sensesVignette.color.Override(SicknessCrimson);
            sensesVignette.intensity.Override(.42f);
            sensesVignette.smoothness.Override(.85f); // soft, feathered rose edge
            sensesDistortion = sensesVolume.profile.Add<LensDistortion>(false);
            sensesDistortion.intensity.Override(-.1f);
            sensesDistortion.xMultiplier.Override(1f);
            sensesDistortion.yMultiplier.Override(1f);
            sensesDistortion.center.Override(new Vector2(.5f, .5f));
            sensesDistortion.scale.Override(1.02f); // hides the stretched border while the image swims
            sensesAberration = sensesVolume.profile.Add<ChromaticAberration>(false);
            sensesAberration.intensity.Override(.25f);

            var listener = FindFirstObjectByType<AudioListener>();
            sensesLowPass = (listener != null ? listener.gameObject : holder).AddComponent<AudioLowPassFilter>();
            sensesLowPass.cutoffFrequency = 22000f; sensesLowPass.lowpassResonanceQ = 1f; sensesLowPass.enabled = false;

            if (travelDrainSound != null)
            {
                drainSource = holder.AddComponent<AudioSource>();
                drainSource.playOnAwake = false; drainSource.loop = false; drainSource.spatialBlend = 0;
                drainSource.clip = travelDrainSound;
                drainSource.pitch = .8f; // a slowed, lower "absorb" reads as pressure and weakness
                drainGain = holder.AddComponent<DrainGain>();
                if (settings != null) settings.RegisterAudio(drainSource, .34f); else drainSource.volume = .34f;
            }
        }

        private static Sprite EdgeSprite()
        {
            if (edgeSprite != null) return edgeSprite;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = new Vector2((x - 63.5f) / 63.5f, (y - 63.5f) / 63.5f).magnitude;
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.5f, 1.45f, r))));
            }
            texture.Apply();
            edgeSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
            return edgeSprite;
        }

        private void DestroyTravelSenses()
        {
            if (sensesVolume != null && sensesVolume.profile != null) Destroy(sensesVolume.profile);
            if (sensesLowPass != null) Destroy(sensesLowPass);
            BeneathTheVeil.Presentation.NauseaRippleFeature.Strength = 0;
        }
    }

    /// <summary>Audio-thread gain envelope, so the travel tone can swell and fade without fighting GameSettings' volume routing.</summary>
    public sealed class DrainGain : MonoBehaviour
    {
        private volatile float gain;
        public float Gain { get => gain; set => gain = Mathf.Clamp01(value); }
        private void OnAudioFilterRead(float[] data, int channels)
        {
            float g = gain;
            for (int i = 0; i < data.Length; i++) data[i] *= g;
        }
    }
}
