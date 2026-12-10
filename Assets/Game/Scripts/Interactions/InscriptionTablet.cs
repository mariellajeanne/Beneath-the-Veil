using System.Collections;
using BeneathTheVeil.Data;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Player;
using BeneathTheVeil.UI;
using TMPro;
using UnityEngine;

namespace BeneathTheVeil.Interactions
{
    /// <summary>A short E press reads both statements; retained knowledge keeps them readable.</summary>
    public class InscriptionTablet : Interactable
    {
        [SerializeField] private TMP_Text inscription;
        [SerializeField] private string readingTitle = "Inscription";
        private Transform verificationIcons;
        private Coroutine reveal;
        public TMP_Text Inscription => inscription;
        private TowerFloor Floor => GetComponentInParent<TowerFloor>();
        public bool HasBeenRead => GameSession.Active!=null && Floor!=null && GameSession.Active.Knowledge.Inscriptions.ContainsKey(Floor.FloorNumber);
        public override string GetPrimaryPrompt(PlayerInteractor interactor) => HasBeenRead?"Read again":"Read inscriptions";
        public override float GetPrimaryHoldDuration(PlayerInteractor interactor) => 0f;

        private void Start() => RefreshPresentation();

        // Engraved field inside the border and above the status plaque (slab-local units).
        private const float FieldWidth=.80f, FieldHeight=.39f, FieldCentre=.035f, Gutter=.075f, RightPad=.015f, IconSize=.04f;
        private const char SoftBreak='\u000B'; // line break without paragraph spacing

        public void RefreshPresentation()
        {
            // faint white particles while the tablet still holds unread information.
            if (TryGetComponent(out BeneathTheVeil.Presentation.FloorKnowledgeView view)) view.SetUnread(!HasBeenRead);
            var field=inscription.rectTransform;
            field.sizeDelta=new Vector2(FieldWidth,FieldHeight);
            var position=field.localPosition;field.localPosition=new Vector3(0,position.y,FieldCentre);
            inscription.textWrappingMode=TextWrappingModes.Normal;
            inscription.lineSpacing=0;inscription.paragraphSpacing=26;
            inscription.margin=new Vector4(Gutter,0,RightPad,0);
            if(verificationIcons!=null) { verificationIcons.gameObject.SetActive(false);Destroy(verificationIcons.gameObject); }
            if(!HasBeenRead)
            {
                inscription.alignment=TextAlignmentOptions.Center;
                inscription.enableAutoSizing=true;inscription.fontSizeMin=.36f;inscription.fontSizeMax=.56f;
                inscription.text="<alpha=#55>?  /\\  :  |  :  /\\  ?\n:  |  /\\  ?  /\\  |  :<alpha=#FF>";
                return;
            }
            var game=GameSession.Active;
            var claims=game.Knowledge.Inscriptions[Floor.FloorNumber];
            // Size once with automatic fitting, then freeze that size and insert balanced breaks.
            inscription.alignment=TextAlignmentOptions.Left;
            inscription.enableAutoSizing=true;inscription.fontSizeMin=.34f;inscription.fontSizeMax=.54f;
            inscription.text=string.Join("\n",System.Array.ConvertAll(claims,c=>Protect(Quoted(c.text))));
            inscription.ForceMeshUpdate();
            float size=inscription.fontSize;
            inscription.enableAutoSizing=false;
            for(int attempt=0;attempt<4;attempt++)
            {
                inscription.fontSize=size;
                inscription.text=string.Join("\n",System.Array.ConvertAll(claims,c=>Balance(Quoted(c.text))));
                inscription.ForceMeshUpdate();
                if(!inscription.isTextOverflowing) break;
                size*=.94f;
            }
            verificationIcons=new GameObject("Inscription verification icons").transform;
            verificationIcons.SetParent(inscription.transform,false);
            var info=inscription.textInfo;
            int paragraph=0;bool placed=false;
            for(int i=0;i<info.characterCount && paragraph<claims.Length;i++)
            {
                var glyph=info.characterInfo[i];
                if(glyph.character=='\n'){paragraph++;placed=false;continue;}
                if(placed || !glyph.isVisible) continue;
                placed=true;
                // Centre each mark on the cap height of its statement's first line, in the left gutter.
                var root=new GameObject("Claim status",typeof(RectTransform),typeof(Canvas));root.transform.SetParent(verificationIcons,false);
                root.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
                var rect=root.GetComponent<RectTransform>();rect.sizeDelta=new Vector2(40,40);rect.pivot=new Vector2(.5f,.5f);rect.localScale=Vector3.one*(IconSize/40f);
                float capCentre=(glyph.topLeft.y+glyph.baseLine)*.5f;
                rect.localPosition=new Vector3(field.rect.xMin+Gutter*.42f,capCentre,-.004f);
                bool? truth=game.Knowledge.Verification(claims[paragraph]);
                if(truth.HasValue) InterfaceElements.Icon(rect,truth.Value?"check":"cross",0,0,40,truth.Value?new Color(.72f,.9f,.8f):new Color(1,.6f,.7f));
                else InterfaceElements.Text("Unverified",rect,"?",0,0,40,40,40,true,TextAlignmentOptions.Center);
            }
        }

        // Engraved statements are quoted: a tablet records claims, which may be true or false.
        private static string Quoted(string text) => "\u201C"+text+"\u201D";

        /// <summary>Words of a statement, keeping "Floor NN" together as one unit.</summary>
        private static System.Collections.Generic.List<string> Words(string text)
        {
            var words=new System.Collections.Generic.List<string>(text.Split(' '));
            for(int i=0;i<words.Count-1;i++)
                if(words[i].TrimStart('\u201C').Equals("Floor",System.StringComparison.OrdinalIgnoreCase)) {words[i]+=" "+words[i+1];words.RemoveAt(i+1);}
            return words;
        }

        private static string Protect(string text)
        {
            var words=Words(text);
            return string.Join(" ",words.ConvertAll(w=>w.Contains(" ")?$"<nobr>{w}</nobr>":w));
        }

        private float Measure(string text) => inscription.GetPreferredValues(text).x-inscription.GetPreferredValues("").x;

        /// <summary>Breaks a statement into lines of near-equal width (no short last line, never splitting "Floor NN").</summary>
        private string Balance(string text)
        {
            float width=FieldWidth-Gutter-RightPad-.01f;
            var words=Words(text);
            float total=Measure(text);
            int lines=Mathf.Max(1,Mathf.CeilToInt(total/width));
            if(lines==1) return Protect(text);
            float target=total/lines;
            var output=new System.Text.StringBuilder();
            string line="";int made=1;
            foreach(string word in words)
            {
                string candidate=line.Length==0?word:line+" "+word;
                float before=Measure(line),after=Measure(candidate);
                bool breakHere=line.Length>0 && made<lines && after>target && after-target>target-before;
                if(breakHere || line.Length>0 && after>width)
                {
                    if(Measure(line)>width) return Protect(text);
                    output.Append(Protect(line)).Append(SoftBreak);made++;line=word;
                }
                else line=candidate;
            }
            if(Measure(line)>width) return Protect(text);
            output.Append(Protect(line));
            return output.ToString();
        }

        public override void Interact(PlayerInteractor interactor)
        {
            var game=GameSession.Active;
            if(game==null || Floor==null) {interactor.PromptUI.ShowReading(readingTitle,inscription.text);return;}
            bool first=!HasBeenRead;
            if(first) game.Read(Floor.FloorNumber);
            RefreshPresentation();
            if(first)
            {
                // Knowledge feedback is the Journal icon pulse and chime; no motes travel to the player.
                if(reveal!=null) StopCoroutine(reveal);
                reveal=StartCoroutine(RevealLetters());
            }
            interactor.PromptUI.ShowInscription(Floor.FloorNumber);
        }

        private IEnumerator RevealLetters()
        {
            for(float time=0;time<.45f;time+=Time.deltaTime)
            {inscription.alpha=Mathf.SmoothStep(0,1,time/.45f);yield return null;}
            inscription.alpha=1;reveal=null;
        }
    }
}
