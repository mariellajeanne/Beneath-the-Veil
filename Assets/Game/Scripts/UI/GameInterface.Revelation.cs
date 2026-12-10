using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;
using Random = UnityEngine.Random;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// The three ending passages, one design system:
    /// Cinzel for headings and the symbolic letters, Libre Baskerville (with its true italic) for narrative
    /// lines, and a small subordinate sans prompt. Each page plays a single timeline of fades that any
    /// Enter/Space/click completes instantly; on the final page a completed reveal leaves input to the buttons.
    /// Backdrops cover the whole viewport, so no letterbox strip ever shows the white of the ascent.
    /// </summary>
    public partial class GameInterface
    {
        [SerializeField] private AudioClip endingAmbience;
        [SerializeField] private AudioClip awakeningSwell;
        private readonly List<TextMeshProUGUI> revelationLetters=new List<TextMeshProUGUI>();
        private readonly List<TextMeshProUGUI> revelationTails=new List<TextMeshProUGUI>();
        private readonly List<TextMeshProUGUI> dreamWordInitials=new List<TextMeshProUGUI>();
        private readonly List<Graphic> nightmareFloors=new List<Graphic>();
        private readonly List<Color> dreamColors=new List<Color>();
        private readonly List<Vector2> dreamLetterStart=new List<Vector2>();
        private readonly List<RectTransform> endingMotes=new List<RectTransform>();
        private readonly Dictionary<int,Sprite> endingSkies=new Dictionary<int,Sprite>();
        /// <summary>The page's reveal timeline: each group fades in over [start, start + duration] seconds.</summary>
        private readonly List<(CanvasGroup group,float start,float duration)> revealSteps=new List<(CanvasGroup,float,float)>();
        private float lettersStart,lettersDuration,titleStart=-1,revealEnd,swellAt=-1;
        private bool swellPlayed;
        private RectTransform awakeningTitle;
        private TextMeshProUGUI awakeningTitleText;
        private Image awakeningTitleGlow;
        private readonly List<Button> awakeningButtons=new List<Button>();
        private CanvasGroup revelationGroup,endingQuote;
        private Image endingSky;
        private Coroutine revelationRoutine,skyFade;
        private int revelationPage;
        private bool revelationReady;
        private AudioSource revelationAudio,swellAudio;
        public int EndingPassage => revelationPage;
        public bool EndingRevealComplete => revelationReady;
        private static readonly int[] NightmareNumbers={14,9,7,8,20,13,1,18,5,19};
        private static readonly string[] DreamNames={"Diamond","Ruby","Emerald","Amber","Malachite","Sapphire"};
        public const string NightmaresLine="Even their numbers concealed a truth.";
        // the gemstones are instruments of revelation; the tower itself was the dream, and awakening the resolution.
        public const string DreamsLine="Their names had always spelled the truth.";
        public const string DreamsPassage="The tower was never real\u2014only a dream. Restored, their light let you see beyond it.";
        // Ink for the luminous awakening passage and the purple-to-gold title.
        private static readonly Color DawnInk=new Color32(70,46,104,255);
        private static readonly Color TitlePurple=new Color32(96,64,150,255),TitleGold=new Color32(156,112,52,255);
        /// <summary>Face dilation of the ending title: medium/semibold rather than the thin default (about .04).</summary>
        public const float EndingTitleWeight = .2f;
        private static readonly Color AntiqueGold=new Color32(176,138,76,255);
        private static readonly Color EndingGold=new Color32(222,170,70,255);
        /// <summary>the ending buttons' soft purple drop shadow, letter shadow, hover tint and focus ring.</summary>
        public static readonly Color EndingButtonShadow=new Color(TitlePurple.r,TitlePurple.g,TitlePurple.b,.5f);
        public static readonly Color EndingButtonLetterShadow=new Color32(40,20,72,150);
        public static readonly Color EndingButtonHover=new Color(1.16f,1.12f,1.06f,1f);
        public static readonly Color EndingButtonFocus=new Color32(255,244,214,255);
        public const float EndingButtonShadowSpread=16f,EndingButtonShadowDrop=8f;
        public static Color EndingTitleTop=>TitlePurple;
        public static Color EndingTitleBottom=>TitleGold;
        private bool ascentEndingPrepared;
        private CanvasGroup ascentEndingCover;
        private RectTransform preparedMotes;
        public bool EndingTransitionActive => ascentEndingPrepared;
        public float EndingTransitionOpacity => ascentEndingCover!=null?ascentEndingCover.alpha:0;
        public double EndingPreparedDsp {get;private set;}=-1;
        public double EndingFadeStartedDsp {get;private set;}=-1;
        public double EndingFadeFinishedDsp {get;private set;}=-1;
        public double EndingAnimationStartedDsp {get;private set;}=-1;
        public void PrepareAscentEndingCover()
        {
            ascentEndingPrepared=true;revelationChanging=true;
            EndingPreparedDsp=EndingFadeStartedDsp=EndingFadeFinishedDsp=EndingAnimationStartedDsp=-1;
            var holder=new GameObject("Ascent to narrative white cover",typeof(Canvas),typeof(CanvasGroup),typeof(UnityEngine.UI.GraphicRaycaster));
            holder.transform.SetParent(transform,false);var canvas=holder.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.overrideSorting=true;canvas.sortingOrder=32500;
            var holderRect=(RectTransform)holder.transform;holderRect.anchorMin=Vector2.zero;holderRect.anchorMax=Vector2.one;holderRect.offsetMin=holderRect.offsetMax=Vector2.zero;
            ascentEndingCover=holder.GetComponent<CanvasGroup>();ascentEndingCover.alpha=1;
            var white=new GameObject("White transition",typeof(RectTransform),typeof(Image));white.transform.SetParent(holder.transform,false);
            var rect=(RectTransform)white.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            white.GetComponent<Image>().color=new Color(1,.99f,.95f);white.AddComponent<ViewportCover>();
        }
        public void PrepareAscentNarrative()
        {
            revelationPage=0;BuildRevelation();
        }
        public void CancelAscentEndingPreparation()
        {
            if(ascentEndingCover!=null)Destroy(ascentEndingCover.gameObject);
            ascentEndingCover=null;ascentEndingPrepared=false;revelationChanging=false;
        }
        public void RevealPreparedAscentEnding()=>StartCoroutine(FadePreparedAscentEnding());
        private IEnumerator FadePreparedAscentEnding()
        {
            // The narrative and its final sky are already built underneath; no animation runs behind the cover.
            yield return null;
            EndingFadeStartedDsp=AudioSettings.dspTime;
            float duration=BeneathTheVeil.Presentation.AscentTiming.EndingWhiteFade;
            while(AudioSettings.dspTime-EndingFadeStartedDsp<duration)
            {
                ascentEndingCover.alpha=1-Mathf.SmoothStep(0,1,(float)(AudioSettings.dspTime-EndingFadeStartedDsp)/duration);
                yield return null;
            }
            ascentEndingCover.alpha=0;EndingFadeFinishedDsp=AudioSettings.dspTime;
            Destroy(ascentEndingCover.gameObject);ascentEndingCover=null;
            ascentEndingPrepared=false;revelationChanging=false;
            EndingAnimationStartedDsp=AudioSettings.dspTime;
            if(preparedMotes!=null)StartCoroutine(DriftMotes(preparedMotes));
            revelationRoutine=StartCoroutine(AnimateRevelation());
            Debug.Log($"[Ascent narrative transition] prepared {EndingPreparedDsp:F6}; fade {EndingFadeStartedDsp:F6}..{EndingFadeFinishedDsp:F6}; animation {EndingAnimationStartedDsp:F6}");
        }

        private void StartRevelation()
        {
            revelationPage=0;
            if(endingAmbience!=null)
            {
                revelationAudio=gameObject.AddComponent<AudioSource>();revelationAudio.playOnAwake=false;
                revelationAudio.clip=endingAmbience;revelationAudio.loop=true;
                AudioRouting.Configure(revelationAudio, AudioBus.Ambience, .13f);revelationAudio.Play();
            }
            if(!ascentEndingPrepared || EndingPreparedDsp<0)BuildRevelation();
        }

        private void HandleRevelationInput(Keyboard keyboard)
        {
            // E: completes the current reveal, then (on a separate press) moves on. Q: the previous passage.
            // Enter, Space and a click still work as Next.
            if(keyboard.qKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame) {RetreatRevelation();return;}
            if(keyboard.eKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame || Mouse.current!=null && Mouse.current.leftButton.wasPressedThisFrame)
                AdvanceRevelation();
        }

        /// <summary>Returns to the previous passage (shown complete straight away: it has been read).</summary>
        public void RetreatRevelation()
        {
            if(screen!="ending" || revelationPage==0 || revelationChanging) return;
            if(revelationRoutine!=null) StopCoroutine(revelationRoutine);
            revelationRoutine=StartCoroutine(ChangeRevelation(-1));
        }

        /// <summary>Completes the current reveal, or moves to the next passage once it is complete.</summary>
        public void AdvanceRevelation()
        {
            if(screen!="ending") return;
            // during the short fade between passages the page-change coroutine owns the screen. A press
            // here used to take the "complete the reveal" branch, which stopped that coroutine mid-fade: the next page
            // was never built and revelationChanging stayed true, so every later E was ignored (outro stuck).
            if(revelationChanging) return;
            if(!revelationReady)
            {
                if(revelationRoutine!=null) StopCoroutine(revelationRoutine);
                revelationRoutine=null;
                ApplyTimeline(float.MaxValue);revelationGroup.alpha=1;
                if(skyFade!=null) StopCoroutine(skyFade);
                skyFade=null;if(endingSky!=null) endingSky.color=Color.white;
                FinishReveal(true);return;
            }
            if(revelationPage==2) return; // the completed awakening belongs to its buttons
            revelationRoutine=StartCoroutine(ChangeRevelation(1));
        }

        private bool revelationChanging;
        /// <summary>vertical shifts that centre each passage's central block between its top and bottom text.</summary>
        private const float NightmaresShift = 84f, DreamsShift = 90f;

        private IEnumerator ChangeRevelation(int step)
        {
            revelationChanging=true;revelationReady=false;
            float from=revelationGroup!=null?revelationGroup.alpha:1;
            for(float t=0;t<.3f;t+=Time.unscaledDeltaTime)
            {if(revelationGroup!=null) revelationGroup.alpha=from*(1-Mathf.SmoothStep(0,1,t/.3f));yield return null;}
            revelationPage=Mathf.Clamp(revelationPage+step,0,2);
            revelationChanging=false;
            BuildRevelation();
            // A passage seen before appears complete; a new one plays its reveal.
            if(step<0) AdvanceRevelation();
        }

        private void BuildRevelation()
        {
            Clear(overlay);endingMotes.Clear();nightmareFloors.Clear();revealSteps.Clear();awakeningButtons.Clear();
            revelationLetters.Clear();revelationTails.Clear();dreamWordInitials.Clear();dreamColors.Clear();dreamLetterStart.Clear();
            wordRevealText=null;
            revelationReady=false;titleStart=-1;swellAt=-1;swellPlayed=false;awakeningTitle=null;awakeningTitleText=null;awakeningTitleGlow=null;
            // The previous passage's sky stays underneath while the next one fades in; the first
            // passage emerges from the ascent's white light. Both cover the entire viewport.
            var previous=Panel("Ending atmosphere previous",overlay,0,0,1920,1080,revelationPage==0?new Color(1f,.99f,.95f):Color.white);
            if(revelationPage>0) previous.sprite=Sky(revelationPage-1);
            previous.gameObject.AddComponent<ViewportCover>();
            endingSky=Panel("Ending atmosphere",overlay,0,0,1920,1080,new Color(1,1,1,0));
            endingSky.sprite=Sky(revelationPage);endingSky.gameObject.AddComponent<ViewportCover>();
            // Depth: a soft edge vignette and, on the dark pages, a darker local pool behind the composition.
            var vignette=Panel("Ending vignette",endingSky.transform,0,0,1920,1080,revelationPage==2?new Color(.86f,.7f,.42f,.32f):new Color(.02f,.01f,.06f,.62f));
            vignette.sprite=EdgeSprite();vignette.raycastTarget=false;vignette.gameObject.AddComponent<ViewportCover>();
            if(revelationPage<2)
            {
                var pool=Panel("Ending backdrop",endingSky.transform,960-880,540-430,1760,860,new Color(.03f,.02f,.09f,revelationPage==0?.5f:.62f));
                pool.sprite=SoftGlow;pool.raycastTarget=false;
            }
            var motes=Rect("Ending motes",overlay,0,0,1920,1080);motes.gameObject.AddComponent<ViewportCover>();
            int count=revelationPage==2?30:18;
            for(int i=0;i<count;i++)
            {
                float size=revelationPage==2?Random.Range(6f,16f):Random.Range(10f,26f);
                var mote=Panel("Mote",motes,Random.Range(0f,1920f),Random.Range(0f,1080f),size,size,MoteColor());
                mote.sprite=SoftGlow;mote.raycastTarget=false;endingMotes.Add(mote.rectTransform);
            }
            var content=Rect("Ending revelation",overlay,0,0,1920,1080);
            revelationGroup=content.gameObject.AddComponent<CanvasGroup>();revelationGroup.alpha=1;
            if(revelationPage==0) BuildNightmares(content);
            else if(revelationPage==1) BuildDreams(content);
            else BuildAwakening(content);
            if(revelationPage<2) ContinuePrompt(content,revealEnd);
            revealEnd=revealSteps.Count==0?0:revealSteps.Max(s=>s.start+s.duration);
            if(lettersDuration>0) revealEnd=Mathf.Max(revealEnd,lettersStart+lettersDuration);
            ApplyTimeline(0);
            if(skyFade!=null) StopCoroutine(skyFade);
            if(ascentEndingPrepared)
            {
                endingSky.color=Color.white;preparedMotes=motes;EndingPreparedDsp=AudioSettings.dspTime;
                // The initial numbers and all reveal groups remain at ApplyTimeline(0) until white has faded.
            }
            else
            {
                skyFade=StartCoroutine(FadeSky(endingSky,revelationPage==0?1.8f:1.2f));
                StartCoroutine(DriftMotes(motes));
                revelationRoutine=StartCoroutine(AnimateRevelation());
            }
        }

        // ---------- Shared vocabulary ----------

        private CanvasGroup Step(GameObject element,float start,float duration)
        {
            var group=element.GetComponent<CanvasGroup>();
            if(group==null) group=element.AddComponent<CanvasGroup>();
            group.alpha=0;group.interactable=false;group.blocksRaycasts=false;
            revealSteps.Add((group,start,duration));
            return group;
        }

        private TextMeshProUGUI EndingHeading(RectTransform content,string text,float y,Color color)
        {
            var heading=Text("Ending heading",content,text,160,y,1600,84,52,true,TextAlignmentOptions.Center);
            heading.characterSpacing=4;heading.color=color;
            return heading;
        }

        /// <summary>Thin rule, diamond, thin rule: the ornament that separates the reveal from its sentence.</summary>
        private RectTransform Divider(Transform parent,float y,float width,Color color)
        {
            var root=Rect("Ending divider",parent,960-width/2,y-8,width,16);
            float half=width/2-22;
            Panel("Divider rule",root,0,7,half,1.5f,color).raycastTarget=false;
            Panel("Divider rule",root,width-half,7,half,1.5f,color).raycastTarget=false;
            var diamond=Panel("Divider diamond",root,width/2-6,2,12,12,color);
            diamond.rectTransform.pivot=new Vector2(.5f,.5f);diamond.rectTransform.anchoredPosition=new Vector2(width/2,-8);
            diamond.rectTransform.localEulerAngles=new Vector3(0,0,45);diamond.raycastTarget=false;
            return root;
        }

        /// <summary>The passage's closing sentence in the book serif, introduced by the divider.</summary>
        private CanvasGroup Passage(RectTransform content,string text,float y,Color color,Color rule,float start,float fade=.7f)
        {
            var root=Rect("Ending passage group",content,0,0,1920,1080);
            Divider(root,y-26,520,rule);
            var label=Narrative("Ending passage",root,text,410,y,1100,110,34,false,TextAlignmentOptions.Top);
            label.color=color;
            return Step(root.gameObject,start,fade);
        }

        /// <summary>Quiet, letter-spaced instruction with small diamonds; deliberately subordinate to the scene.</summary>
        private void ContinuePrompt(RectTransform content,float start)
        {
            var root=Rect("Ending continue",content,560,946,800,40);
            var label=Text("Ending continue label",root,revelationPage>0?"PRESS Q FOR PREVIOUS  ·  E FOR NEXT":"PRESS E FOR NEXT",0,0,800,40,18,false,TextAlignmentOptions.Center);
            label.characterSpacing=6;label.color=new Color(Secondary.r,Secondary.g,Secondary.b,.78f);
            float half=label.GetPreferredValues(label.text).x/2+26;
            foreach(float side in new[]{-1f,1f})
            {
                var diamond=Panel("Continue diamond",root,400+side*half-4,16,8,8,new Color(Accent.r,Accent.g,Accent.b,.7f));
                diamond.rectTransform.pivot=new Vector2(.5f,.5f);diamond.rectTransform.anchoredPosition=new Vector2(400+side*half,-20);
                diamond.rectTransform.localEulerAngles=new Vector3(0,0,45);diamond.raycastTarget=false;
            }
            float begin=revealSteps.Count==0?start:revealSteps.Max(s=>s.start+s.duration);
            if(lettersDuration>0) begin=Mathf.Max(begin,lettersStart+lettersDuration);
            Step(root.gameObject,begin+.2f,.6f);
        }

        // ---------- NIGHTMARES ----------

        public const float NumbersDominoStart=.85f,NumbersDominoGap=.08f,NumbersDominoFade=.45f;
        /// <summary>the number-to-letter flip runs at the numbers' own pace: the same stagger
        /// (<see cref="NumbersDominoGap"/>) and each flip (number out, letter in) lasting one <see cref="NumbersDominoFade"/>.
        /// The flip ends at 70% of a letter's window, so the window is the fade divided by 0.7.</summary>
        public const float LettersFlipWindow=NumbersDominoFade/.7f;
        public static float LettersFlipDuration=>(NightmareNumbers.Length-1)*NumbersDominoGap+LettersFlipWindow;

        private void BuildNightmares(RectTransform content)
        {
            const float delay=1.2f; // the first passage waits until the ascent's light has given way to violet
            Step(EndingHeading(content,"The floors that deceived you...",140,Heading).gameObject,delay,.7f);
            var line=Narrative("Ending subtitle",content,NightmaresLine,360,232,1200,50,30,true);
            line.color=new Color32(206,194,244,255);Step(line.gameObject,delay+.45f,.7f);
            // the central block (numbers, letters, passage) is centred between the subtitle and the prompt.
            const float dy=NightmaresShift;
            // Each original floor number sits above the letter it becomes; both stay visible.
            for(int i=0;i<NightmareNumbers.Length;i++)
            {
                float x=290+i*134,centre=x+64;
                var floor=Panel("Nightmare floor "+i,content,centre-29,330+dy,58,58,new Color32(30,22,64,255));floor.sprite=Circle;floor.raycastTarget=false;
                var rim=floor.gameObject.AddComponent<FrameBorder>();rim.effectColor=new Color(Accent.r,Accent.g,Accent.b,.9f);rim.effectDistance=new Vector2(1.5f,-1.5f);
                Text("Nightmare floor label",floor.transform,NightmareNumbers[i].ToString("00"),0,0,58,58,26,true,TextAlignmentOptions.Center);
                var group=floor.gameObject.AddComponent<CanvasGroup>();group.alpha=0;
                nightmareFloors.Add(floor);
                var letter=Text("Nightmare number "+i,content,NightmareNumbers[i].ToString("00"),x,402+dy,128,120,96,true,TextAlignmentOptions.Center);
                Glow(letter,new Color(.5f,.36f,1f,.65f));
                revelationLetters.Add(letter);
            }
            // the NIGHTMARES letters emerge one after another, each with its own fade.
            lettersStart=delay+1.1f;lettersDuration=LettersFlipDuration;
            // the closing sentence appears whole, in one smooth fade (only NIGHTMARES is staggered).
            endingQuote=Passage(content,"What you had mistaken for reality was a world woven from nightmares.",640+dy,TextColor,new Color(Accent.r,Accent.g,Accent.b,.55f),lettersStart+lettersDuration+.2f,1.2f);
        }

        // ---------- DREAMS ----------
        public const float DreamsSecondLine=1.6f,DreamsGemRow=3.0f;

        private void BuildDreams(RectTransform content)
        {
            // the upper line first, then the next, each given time to be read before what follows.
            Step(EndingHeading(content,"The gemstones that guided you...",118,Heading).gameObject,0,.8f);
            var line=Narrative("Ending subtitle",content,DreamsLine,310,206,1300,50,30,true);
            line.color=new Color32(214,202,246,255);Step(line.gameObject,DreamsSecondLine,.8f);
            // gems, letters, names and passage sit centred between the subtitle and the prompt, so the
            // gemstones are no longer crowded against the heading.
            const float dy=DreamsShift;
            for(int i=0;i<DreamNames.Length;i++)
            {
                string name=DreamNames[i];var floor=session.Tower.Floors.First(f=>f.Gemstone!=null && f.Gemstone.DisplayName==name);
                float x=180+i*260,center=x+130;
                Color gem=Vivid(floor.Gemstone.BaseColor);dreamColors.Add(gem);
                var warmth=Panel("Gem illumination "+name,content,center-150,200+dy,300,300,new Color(gem.r,gem.g,gem.b,.3f));
                warmth.sprite=SoftGlow;warmth.raycastTarget=false;
                var image=Rect("Ending gem "+name,content,x+70,282+dy,120,120).gameObject.AddComponent<EndingGemIcon>();
                image.SourceMesh=floor.Chest.Contents.GetComponentInChildren<MeshFilter>(true).sharedMesh;
                image.color=floor.Gemstone.BaseColor;image.raycastTarget=false;image.SetVerticesDirty();
                // The full name in the same serif as the large initial; its initial takes the gemstone colour.
                var lead=Text("Dream word initial "+i,content,name.Substring(0,1),x,566+dy,60,50,36,true,TextAlignmentOptions.MidlineRight);
                var tail=Text("Dream name "+i,content,name.Substring(1),x,566+dy,200,50,36,true,TextAlignmentOptions.MidlineLeft);
                lead.fontSize=tail.fontSize=30;lead.characterSpacing=tail.characterSpacing=3;tail.color=TextColor;lead.color=TextColor;
                float leadWidth=lead.GetPreferredValues(lead.text).x,tailWidth=tail.GetPreferredValues(tail.text).x;
                float start=center-(leadWidth+tailWidth)/2;
                lead.rectTransform.anchoredPosition=new Vector2(start,-(566+dy));lead.rectTransform.sizeDelta=new Vector2(leadWidth,50);
                lead.alignment=TextAlignmentOptions.Midline;
                tail.rectTransform.anchoredPosition=new Vector2(start+leadWidth,-(566+dy));
                dreamWordInitials.Add(lead);revelationTails.Add(tail);
                foreach(var part in new GameObject[]{warmth.gameObject,image.gameObject,lead.gameObject,tail.gameObject}) Step(part,DreamsGemRow,.8f);
                // The large revealed letter rises out of the name's initial. A dark underlay keeps it crisp.
                var initial=Text("Dream initial "+i,content,name.Substring(0,1),center-60,420+dy,120,120,96,true,TextAlignmentOptions.Center);
                initial.color=new Color(gem.r,gem.g,gem.b,0);Glow(initial,new Color(.03f,.02f,.08f,.85f));
                initial.rectTransform.pivot=new Vector2(.5f,.5f);
                dreamLetterStart.Add(new Vector2(start+leadWidth/2,-(591+dy)));
                initial.rectTransform.anchoredPosition=dreamLetterStart[i];
                revelationLetters.Add(initial);
            }
            lettersStart=DreamsGemRow+1.2f;lettersDuration=2.2f;
            endingQuote=Passage(content,DreamsPassage,690+dy,TextColor,new Color(1f,.84f,.6f,.6f),lettersStart+lettersDuration);
        }

        // ---------- AWAKENING ----------

        private void BuildAwakening(RectTransform content)
        {
            lettersDuration=0;
            var first=Narrative("Ending reclaimed",content,"You have seen through the lies.",360,178,1200,52,36);
            first.color=DawnInk;Step(first.gameObject,0f,2f);
            var second=Narrative("Ending reclaimed second",content,"You have reclaimed what lay buried beneath them.",310,236,1300,52,36);
            second.color=DawnInk;Step(second.gameObject,2f,2f);
            Step(Divider(content,330,620,AntiqueGold).gameObject,3.6f,.9f);
            // Soft illumination behind the title, then the title itself, stacked, purple into gold.
            awakeningTitleGlow=Panel("Ending title glow",content,960-640,330,1280,420,new Color(1f,.97f,.88f,0));
            awakeningTitleGlow.sprite=SoftGlow;awakeningTitleGlow.raycastTarget=false;
            awakeningTitleText=Text("Ending title",content,"BEYOND\nTHE VEIL",260,352,1400,300,128,true,TextAlignmentOptions.Center);
            awakeningTitleText.lineSpacing=-14;awakeningTitleText.characterSpacing=10;awakeningTitleText.color=Color.white;
            // the same Cinzel Black as the main menu title (a real weight-900 face, not dilation).
            bool heavy=UseDisplayTitleFont(awakeningTitleText);
            if(heavy){awakeningTitleText.characterSpacing=4;awakeningTitleText.lineSpacing=-18;}
            awakeningTitleText.enableVertexGradient=true;
            awakeningTitleText.colorGradient=new VertexGradient(TitlePurple,TitlePurple,TitleGold,TitleGold);
            Glow(awakeningTitleText,new Color(1f,.95f,.82f,.9f));
            // A medium/semibold weight (the serif's thin strokes thickened on this title's own material only).
            awakeningTitleText.fontMaterial.SetFloat("_FaceDilate",heavy?0:EndingTitleWeight);
            // The heavy face's SDF padding is wider (26 px at 96 pt vs 8 at 64), so the same glow needs smaller factors.
            if(heavy){awakeningTitleText.fontMaterial.SetFloat("_UnderlaySoftness",.37f);awakeningTitleText.fontMaterial.SetFloat("_UnderlayDilate",.05f);}
            awakeningTitle=awakeningTitleText.rectTransform;awakeningTitle.pivot=new Vector2(.5f,.5f);awakeningTitle.anchoredPosition=new Vector2(960,-502);
            Step(awakeningTitleText.gameObject,4f,1.5f);titleStart=4f;swellAt=4f;
            var awaken=Narrative("Ending awakening",content,"And now, at last, you awaken.",410,684,1100,60,40,true);
            awaken.color=new Color32(92,62,128,255);Step(awaken.gameObject,5.5f,1.5f);
            // six golden, softly rounded four-point diamonds (the game's restored-sanctuary diamond),
            // evenly sized and spaced, each with a faint golden light: ceremonial and understated.
            var gems=Rect("Ending gem diamonds",content,0,0,1920,1080);
            for(int i=0;i<DreamNames.Length;i++)
            {
                Vector2 at=new Vector2(960+(i-2.5f)*46,-776);
                var light=Panel("Ending gem light "+DreamNames[i],gems,0,0,54,54,new Color(1f,.82f,.42f,.32f));
                light.sprite=SoftGlow;light.raycastTarget=false;light.rectTransform.pivot=new Vector2(.5f,.5f);light.rectTransform.anchoredPosition=at;
                var diamond=Panel("Ending gem diamond "+DreamNames[i],gems,0,0,24,24,EndingGold);
                diamond.sprite=KnowledgeVisuals.RestoredDiamond();diamond.preserveAspect=true;
                diamond.rectTransform.pivot=new Vector2(.5f,.5f);diamond.rectTransform.anchoredPosition=at;diamond.raycastTarget=false;
            }
            Step(gems.gameObject,6f,1f);
            var actions=Rect("Ending actions",content,0,0,1920,1080);
            // one shared label material for both buttons: a very subtle, tight dark-purple drop shadow.
            Material labelMaterial=null;
            foreach(var button in new[]{Button("Replay",actions,"New Game",540,836,380,72,StartNew),Button("Main menu",actions,"Main Menu",1000,836,380,72,MainMenu)})
            {
                // the BEYOND THE VEIL title's own vertical gradient (TitlePurple into TitleGold), a clean
                // white outline on the exact rounded shape, a soft purple drop shadow, and white lettering.
                var rect=(RectTransform)button.transform;
                var shadow=Panel(button.name+" shadow",actions,rect.anchoredPosition.x-EndingButtonShadowSpread,-rect.anchoredPosition.y-EndingButtonShadowSpread+EndingButtonShadowDrop,rect.sizeDelta.x+2*EndingButtonShadowSpread,rect.sizeDelta.y+2*EndingButtonShadowSpread,EndingButtonShadow);
                shadow.sprite=SoftGlow;shadow.raycastTarget=false;shadow.transform.SetSiblingIndex(rect.GetSiblingIndex());
                button.image.sprite=RoundedSprite;button.image.type=Image.Type.Sliced;button.image.color=Color.white;
                var shade=button.gameObject.AddComponent<VerticalGradient>();shade.Top=TitlePurple;shade.Bottom=TitleGold;
                var outline=button.GetComponent<Outline>();outline.effectColor=Color.white;outline.effectDistance=new Vector2(1.5f,-1.5f);
                // both buttons identical at rest (the keyboard focus on New Game does not brighten it);
                // hover lifts the gradient gently towards dawn light, press settles it.
                var colors=button.colors;colors.normalColor=colors.selectedColor=Color.white;colors.highlightedColor=EndingButtonHover;colors.pressedColor=new Color(.88f,.85f,.92f,1f);colors.fadeDuration=.12f;button.colors=colors;
                // The same readable bold sans lettering, now fully white.
                var label=button.GetComponentInChildren<TextMeshProUGUI>();
                label.fontSize=27;label.color=Color.white;label.fontStyle=FontStyles.Bold;label.characterSpacing=3;label.outlineWidth=0;
                if(labelMaterial==null)
                {
                    labelMaterial=new Material(label.fontSharedMaterial){name="Ending button label"};
                    labelMaterial.EnableKeyword("UNDERLAY_ON");
                    labelMaterial.SetColor("_UnderlayColor",EndingButtonLetterShadow);
                    labelMaterial.SetFloat("_UnderlayOffsetX",.35f);labelMaterial.SetFloat("_UnderlayOffsetY",-.5f);
                    labelMaterial.SetFloat("_UnderlayDilate",0f);labelMaterial.SetFloat("_UnderlaySoftness",.3f);
                }
                label.fontSharedMaterial=labelMaterial;
                // keyboard focus shows a brighter, thicker warm-white ring (never at rest).
                var ring=button.gameObject.AddComponent<KeyboardFocusRing>();ring.FocusColor=EndingButtonFocus;ring.FocusDistance=new Vector2(3f,-3f);
                awakeningButtons.Add(button);
            }
            Step(actions.gameObject,7f,1f);
            endingQuote=null;
        }

        // ---------- Timeline ----------

        private IEnumerator AnimateRevelation()
        {
            for(float t=0;t<revealEnd;t+=Time.unscaledDeltaTime) {ApplyTimeline(t);yield return null;}
            ApplyTimeline(float.MaxValue);
            revelationRoutine=null;
            FinishReveal(false);
        }

        private void FinishReveal(bool skipped)
        {
            revelationReady=true;
            if(revelationPage==2)
            {
                foreach(var (group,_,_) in revealSteps){group.interactable=true;group.blocksRaycasts=true;}
                // A skip keypress must not also submit the newly focused button in the same frame.
                if(skipped) StartCoroutine(FocusNextFrame()); else FocusFirst();
            }
        }

        private IEnumerator FocusNextFrame(){yield return null;yield return null;if(screen=="ending") FocusFirst();}

        // a sentence whose words fade in individually, one after another.
        private TextMeshProUGUI wordRevealText;
        private float wordRevealStart,wordRevealGap,wordRevealFade;
        private void WordReveal(TextMeshProUGUI text,float start,float gap,float fade)
        {
            wordRevealText=text;wordRevealStart=start;wordRevealGap=gap;wordRevealFade=fade;
            text.ForceMeshUpdate();
            int words=Mathf.Max(1,text.textInfo.wordCount);
            revealSteps.Add((text.gameObject.AddComponent<CanvasGroup>(),start,(words-1)*gap+fade)); // keeps revealEnd honest
        }

        private void ApplyWordReveal(float t)
        {
            var text=wordRevealText;if(text==null) return;
            var group=text.GetComponent<CanvasGroup>();if(group!=null) group.alpha=1;
            text.ForceMeshUpdate();
            var info=text.textInfo;
            for(int w=0;w<info.wordCount;w++)
            {
                byte a=(byte)Mathf.RoundToInt(255*Mathf.SmoothStep(0,1,Mathf.Clamp01((t-wordRevealStart-w*wordRevealGap)/wordRevealFade)));
                var word=info.wordInfo[w];
                for(int c=word.firstCharacterIndex;c<=word.lastCharacterIndex;c++)
                {
                    var ch=info.characterInfo[c];if(!ch.isVisible) continue;
                    var colors=info.meshInfo[ch.materialReferenceIndex].colors32;
                    for(int v=0;v<4;v++) colors[ch.vertexIndex+v].a=a;
                }
            }
            // Punctuation (the closing full stop) follows the last word.
            for(int c=0;c<info.characterCount;c++)
            {
                var ch=info.characterInfo[c];if(!ch.isVisible || char.IsLetterOrDigit(ch.character)) continue;
                byte a=(byte)Mathf.RoundToInt(255*Mathf.SmoothStep(0,1,Mathf.Clamp01((t-wordRevealStart-(info.wordCount-1)*wordRevealGap)/wordRevealFade)));
                var colors=info.meshInfo[ch.materialReferenceIndex].colors32;
                for(int v=0;v<4;v++) colors[ch.vertexIndex+v].a=a;
            }
            text.UpdateVertexData(TMPro.TMP_VertexDataUpdateFlags.Colors32);
        }

        private void ApplyTimeline(float t)
        {
            foreach(var (group,start,duration) in revealSteps)
                if(group!=null) group.alpha=Mathf.SmoothStep(0,1,Mathf.Clamp01((t-start)/duration));
            if(revelationPage==0 && lettersDuration>0 && t<lettersStart)
            {
                // the floor numbers arrive as a soft domino, one after another, just before the heading
                // (never popping in all at once); their transformation into letters follows as before.
                for(int i=0;i<revelationLetters.Count;i++)
                {
                    var text=revelationLetters[i];text.text=NightmareNumbers[i].ToString("00");
                    Color c=Heading;c.a=Mathf.SmoothStep(0,1,Mathf.Clamp01((t-NumbersDominoStart-i*NumbersDominoGap)/NumbersDominoFade));text.color=c;
                    nightmareFloors[i].GetComponent<CanvasGroup>().alpha=0;
                }
            }
            else if(lettersDuration>0) ApplyRevelation(Mathf.Clamp01((t-lettersStart)/lettersDuration));
            if(awakeningTitle!=null && titleStart>=0)
            {
                // A slow, majestic arrival: the letters settle in scale and spacing as the light behind them blooms.
                float k=Mathf.Clamp01((t-titleStart)/1.5f),eased=1-Mathf.Pow(1-k,3);
                awakeningTitle.localScale=Vector3.one*Mathf.Lerp(1.07f,1f,eased);
                awakeningTitleText.characterSpacing=Mathf.Lerp(24f,10f,eased);
                float glow=Mathf.Clamp01((t-titleStart+.3f)/1.4f);
                awakeningTitleGlow.color=new Color(1f,.97f,.88f,.9f*Mathf.SmoothStep(0,1,glow));
            }
            if(swellAt>=0 && !swellPlayed && t>=swellAt && t<float.MaxValue) PlaySwell();
            if(wordRevealText!=null) ApplyWordReveal(t);
        }

        private void PlaySwell()
        {
            swellPlayed=true;
            if(awakeningSwell==null) return;
            if(swellAudio==null)
            {
                swellAudio=gameObject.AddComponent<AudioSource>();swellAudio.playOnAwake=false;swellAudio.spatialBlend=0;
                settings.RegisterAudio(swellAudio,.42f);
            }
            swellAudio.PlayOneShot(awakeningSwell);
        }

        private void ApplyRevelation(float progress)
        {
            for(int i=0;i<revelationLetters.Count;i++)
            {
                var text=revelationLetters[i];
                float t=Mathf.Clamp01((progress*1.6f-i*.065f)/.75f);
                if(revelationPage==0)
                {
                    // one letter after another (each its own short window), never all at once.
                    // in seconds, with the opening numbers' stagger and speed.
                    t=Mathf.Clamp01((progress*lettersDuration-i*NumbersDominoGap)/LettersFlipWindow);
                    // The number above appears as the large number below turns into its letter.
                    bool letter=t>=.4f;text.text=letter?((char)('A'+NightmareNumbers[i]-1)).ToString():NightmareNumbers[i].ToString("00");
                    Color c=Heading;c.a=letter?Mathf.Clamp01((t-.4f)/.3f):1-t/.4f;text.color=c;
                    nightmareFloors[i].GetComponent<CanvasGroup>().alpha=Mathf.Clamp01((t-.2f)/.4f);
                }
                else if(revelationPage==1)
                {
                    float eased=Mathf.SmoothStep(0,1,t);
                    var target=new Vector2(180+i*260+130,-(480+DreamsShift));
                    text.rectTransform.anchoredPosition=Vector2.Lerp(dreamLetterStart[i],target,eased);
                    text.rectTransform.localScale=Vector3.one*Mathf.Lerp(.42f,1f,eased);
                    Color gem=dreamColors[i];text.color=new Color(gem.r,gem.g,gem.b,Mathf.Clamp01(t*2.5f));
                    dreamWordInitials[i].color=Color.Lerp(TextColor,gem,eased);
                }
            }
        }

        private IEnumerator FadeSky(Image sky,float duration)
        {
            for(float t=0;t<duration && sky!=null;t+=Time.unscaledDeltaTime)
            {sky.color=new Color(1,1,1,Mathf.SmoothStep(0,1,t/duration));yield return null;}
            if(sky!=null) sky.color=Color.white;
            skyFade=null;
        }

        private IEnumerator DriftMotes(RectTransform root)
        {
            var speed=endingMotes.Select(_=>Random.Range(9f,22f)).ToArray();
            var phase=endingMotes.Select(_=>Random.Range(0f,6.28f)).ToArray();
            var motes=endingMotes.ToArray();
            while(root!=null && screen=="ending")
            {
                float dt=Time.unscaledDeltaTime;
                for(int i=0;i<motes.Length;i++)
                {
                    if(motes[i]==null) yield break;
                    Vector2 p=motes[i].anchoredPosition;
                    p.y+=speed[i]*dt;p.x+=Mathf.Sin(Time.unscaledTime*.35f+phase[i])*6f*dt;
                    if(p.y>20) p.y=-1100;
                    motes[i].anchoredPosition=p;
                }
                yield return null;
            }
        }

        private Color MoteColor() => revelationPage==0?new Color(.72f,.6f,1f,.22f):revelationPage==1?new Color(1f,.86f,.62f,.3f):new Color(1f,.84f,.5f,.55f);

        /// <summary>
        /// Soft vertical gradient with a central glow: deep violet; a darker indigo for the dreams so the
        /// gemstone letters keep their contrast; then a luminous dawn of lavender, cream and gold.
        /// </summary>
        private Sprite Sky(int page)
        {
            if(endingSkies.TryGetValue(page,out var sprite) && sprite!=null) return sprite;
            Color top,bottom,glow;Vector2 centre;float radius,strength;
            if(page==0) {top=new Color32(9,7,28,255);bottom=new Color32(30,20,66,255);glow=new Color32(78,52,150,255);centre=new Vector2(.5f,.55f);radius=.62f;strength=.55f;}
            else if(page==1) {top=new Color32(14,10,36,255);bottom=new Color32(42,28,84,255);glow=new Color32(118,80,146,255);centre=new Vector2(.5f,.6f);radius=.66f;strength=.42f;}
            else {top=new Color32(204,188,238,255);bottom=new Color32(240,210,156,255);glow=new Color32(255,249,236,255);centre=new Vector2(.5f,.5f);radius=.72f;strength=.88f;}
            const int w=96,h=64;
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                float v=y/(float)(h-1);
                Color c=Color.Lerp(bottom,top,Mathf.SmoothStep(0,1,v));
                float d=new Vector2((x/(float)(w-1)-centre.x)*1.6f,v-centre.y).magnitude/radius;
                c=Color.Lerp(c,glow,strength*Mathf.SmoothStep(1,0,Mathf.Clamp01(d)));
                c.a=1;texture.SetPixel(x,y,c);
            }
            texture.Apply();
            sprite=Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f));
            endingSkies[page]=sprite;
            return sprite;
        }

        /// <summary>Gemstone colour made luminous but still saturated, so letters read on the dark dream sky.</summary>
        private static Color Vivid(Color baseColor)
        {
            Color.RGBToHSV(baseColor,out float h,out float s,out float v);
            if(s<.15f) return new Color(.94f,.95f,1f); // diamond: clear, cool white
            return Color.HSVToRGB(h,Mathf.Clamp(s,.55f,.8f),1f);
        }

        private static void Glow(TMP_Text text,Color color)
        {
            var material=text.fontMaterial;
            material.SetColor("_UnderlayColor",color);
            material.SetFloat("_UnderlayOffsetX",0);material.SetFloat("_UnderlayOffsetY",0);
            material.SetFloat("_UnderlayDilate",.1f);material.SetFloat("_UnderlaySoftness",.8f);
            material.EnableKeyword("UNDERLAY_ON");
        }
    }
}
