using BeneathTheVeil.Environment;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeneathTheVeil.UI
{
    /// <summary>
    /// A brief neutral result marker; never uses a hidden gemstone name, color or identity. It plays a gentle
    /// sequence: motes gather, the symbol fades in while growing from 85 % to full size, the result text and its
    /// plaque follow, everything holds fully opaque, then it fades out as the motes disperse. The knowledge it
    /// reports is recorded before it appears; the animation never delays it.
    /// </summary>
    public class RevealResultMarker : MonoBehaviour
    {
        public const float GatherTime = .3f, SymbolFade = .5f, LabelDelay = .3f, LabelFade = .45f, Hold = 2.6f, FadeOut = .7f;
        /// <summary>The hold starts once the label (the last element to appear) is fully visible.</summary>
        public static float HoldStart => GatherTime + Mathf.Max(SymbolFade, LabelDelay + LabelFade);
        public static float Duration => HoldStart + Hold + FadeOut;
        private const int MoteCount = 14;
        private static readonly Vector2 SymbolCentre = new Vector2(110, 40);

        private Camera observer;
        private float age;
        private CanvasGroup symbolGroup, labelGroup;
        private RectTransform symbolRoot;
        private Image halo;
        private readonly System.Collections.Generic.List<(RectTransform rect, Image image, float angle, float size)> motes = new System.Collections.Generic.List<(RectTransform, Image, float, float)>();
        private Color accent;

        /// <summary>Overall opacity of the result (symbol and label), for checks.</summary>
        public float SymbolAlpha => symbolGroup != null ? symbolGroup.alpha : 0f;
        public float LabelAlpha => labelGroup != null ? labelGroup.alpha : 0f;
        public float SymbolScale => symbolRoot != null ? symbolRoot.localScale.x : 0f;

        public static RevealResultMarker Show(WisdomArea area, bool present, Camera camera)
        {
            var root = new GameObject("Wisdom reveal result",typeof(RectTransform),typeof(Canvas));
            root.transform.position = area.CenterPoint + Vector3.up * 0.2f - Vector3.forward * 0.5f;
            root.transform.localScale=Vector3.one*.01f;
            ((RectTransform)root.transform).sizeDelta=new Vector2(220,140);
            var canvas=root.GetComponent<Canvas>(); canvas.renderMode=RenderMode.WorldSpace; canvas.worldCamera=camera;
            // Drawn after the reveal particles and never hidden by them, so the result reads first.
            canvas.overrideSorting=true; canvas.sortingOrder=200;
            var marker = root.AddComponent<RevealResultMarker>();
            marker.observer = camera;
            Color accent=present?new Color(.48f,.78f,.6f):new Color(.9f,.48f,.6f);
            marker.accent = accent;

            // Motes first in the hierarchy: always drawn behind the symbol, plaque and text.
            var moteRoot=InterfaceElements.Rect("Reveal motes",root.transform,0,0,220,140);
            for(int i=0;i<MoteCount;i++)
            {
                float size=Random.Range(7f,13f);
                var mote=InterfaceElements.Panel("Mote",moteRoot,0,0,size,size,new Color(accent.r,accent.g,accent.b,0));
                mote.sprite=InterfaceElements.SoftGlow;mote.raycastTarget=false;
                mote.rectTransform.pivot=new Vector2(.5f,.5f);
                marker.motes.Add((mote.rectTransform,mote,i*Mathf.PI*2/MoteCount+Random.Range(-.2f,.2f),size));
            }
            // A soft dark halo separates the whole marker from the haze and particles behind it.
            marker.halo=InterfaceElements.Panel("Reveal halo",root.transform,-80,-60,380,280,new Color(.02f,.012f,.035f,0));
            marker.halo.sprite=InterfaceElements.SoftGlow;marker.halo.raycastTarget=false;

            // Symbol group, scaled about the symbol's centre.
            marker.symbolRoot=InterfaceElements.Rect("Reveal symbol",root.transform,0,0,220,140);
            marker.symbolRoot.pivot=new Vector2(SymbolCentre.x/220,1-SymbolCentre.y/140);
            marker.symbolRoot.anchoredPosition=new Vector2(SymbolCentre.x,-SymbolCentre.y);
            marker.symbolGroup=marker.symbolRoot.gameObject.AddComponent<CanvasGroup>();marker.symbolGroup.alpha=0;
            var backing=InterfaceElements.Panel("Discovery backing",marker.symbolRoot,58,-12,104,104,new Color(.035f,.025f,.055f,.92f));
            backing.sprite=InterfaceElements.Circle;backing.raycastTarget=false;
            var border=backing.gameObject.AddComponent<Outline>();border.effectColor=new Color(accent.r,accent.g,accent.b,.7f);border.effectDistance=new Vector2(1.5f,-1.5f);
            var symbol=InterfaceElements.Rect("Generic gemstone",marker.symbolRoot,76,4,68,68).gameObject.AddComponent<DiscoveryGemGraphic>();
            symbol.color=present?accent:new Color(.32f,.27f,.38f);symbol.Facets=present;symbol.raycastTarget=false;
            if(!present)
            {
                InterfaceElements.Icon(marker.symbolRoot,"crossOutline",74,2,72,new Color(.035f,.025f,.055f));
                InterfaceElements.Icon(marker.symbolRoot,"crossBold",74,2,72,accent);
            }
            // Where the result plaque sits in the world (beneath the symbol); the readable label itself is drawn
            // on a screen overlay that follows this anchor, so lighting, tonemapping, exposure, bloom and
            // particles can never dim or cover the lettering.
            marker.labelAnchor=InterfaceElements.Rect("Reveal label anchor",root.transform,-46,104,PlaqueWidth,PlaqueHeight);
            foreach(var graphic in root.GetComponentsInChildren<Graphic>()) marker.OnTop(graphic);
            marker.BuildLabel(present,accent);
            marker.Animate(0);
            return marker;
        }
        /// <summary>Per-marker material copy that ignores depth, so particles and haze never cut through it.</summary>
        private readonly System.Collections.Generic.List<Material> materials=new System.Collections.Generic.List<Material>();
        private void OnTop(Graphic graphic)
        {
            var material=new Material(graphic.materialForRendering);
            material.SetInt("unity_GUIZTestMode",(int)UnityEngine.Rendering.CompareFunction.Always);
            graphic.material=material;materials.Add(material);
        }

        /// <summary>Markers still playing (the guided tutorial waits for them before explaining the result).</summary>
        public static int Active { get; private set; }
        /// <summary>while a floor identity reveal plays, result markers are hidden and their clocks paused.</summary>
        public static bool Suppressed;
        private void Awake() => Active++;

        private void OnDestroy()
        {
            Active = Mathf.Max(0, Active - 1);
            foreach(var material in materials) if(material!=null) Destroy(material);
            if(labelOverlay!=null) Destroy(labelOverlay);
        }

        private const float PlaqueWidth=312,PlaqueHeight=52;
        private RectTransform labelAnchor,labelRoot;
        private GameObject labelOverlay;
        /// <summary>The result lettering (on the screen overlay), for checks.</summary>
        public TMP_Text ResultText {get;private set;}

        /// <summary>
        /// The result label: bright, nearly white semibold lettering tinted mint or rose, a soft outer glow and a
        /// dark translucent gradient plaque, on an overlay canvas beneath the HUD and Journal.
        /// </summary>
        private void BuildLabel(bool present,Color accent)
        {
            labelOverlay=new GameObject("Reveal label overlay",typeof(RectTransform),typeof(Canvas));
            var canvas=labelOverlay.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=50;
            var scaler=labelOverlay.AddComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            labelRoot=InterfaceElements.Rect("Reveal label",labelOverlay.transform,0,0,PlaqueWidth,PlaqueHeight);
            labelRoot.anchorMin=labelRoot.anchorMax=Vector2.zero;labelRoot.pivot=new Vector2(.5f,.5f);
            labelGroup=labelRoot.gameObject.AddComponent<CanvasGroup>();labelGroup.alpha=0;labelGroup.blocksRaycasts=labelGroup.interactable=false;
            var glow=InterfaceElements.Panel("Result glow",labelRoot,-50,-34,PlaqueWidth+100,PlaqueHeight+68,new Color(.01f,.006f,.02f,.7f));
            glow.sprite=InterfaceElements.SoftGlow;glow.raycastTarget=false;
            var plaque=InterfaceElements.Panel("Result plaque",labelRoot,0,0,PlaqueWidth,PlaqueHeight,Color.white);
            plaque.sprite=PlaqueGradient();plaque.type=Image.Type.Sliced;plaque.raycastTarget=false;
            var rim=plaque.gameObject.AddComponent<FrameBorder>();rim.effectColor=new Color(accent.r,accent.g,accent.b,.8f);rim.effectDistance=new Vector2(1.5f,-1.5f);
            var textGlow=InterfaceElements.Panel("Result text glow",labelRoot,30,4,PlaqueWidth-60,PlaqueHeight-8,new Color(accent.r,accent.g,accent.b,.22f));
            textGlow.sprite=InterfaceElements.SoftGlow;textGlow.raycastTarget=false;
            var text=InterfaceElements.Text("Reveal result",labelRoot,present?"HAS SANCTUARY":"NO SANCTUARY",0,0,PlaqueWidth,PlaqueHeight,28,false,TextAlignmentOptions.Center);
            text.fontStyle=FontStyles.Bold;text.textWrappingMode=TextWrappingModes.NoWrap;text.characterSpacing=6;
            InterfaceElements.Subtitle(text); // thin dark outline keeps edges crisp
            text.fontMaterial.SetFloat("_OutlineWidth",.14f);
            text.fontMaterial.EnableKeyword("UNDERLAY_ON");
            text.fontMaterial.SetColor("_UnderlayColor",new Color(0,0,0,.85f));
            text.fontMaterial.SetFloat("_UnderlaySoftness",.6f);text.fontMaterial.SetFloat("_UnderlayDilate",.3f);
            text.color=present?new Color(.93f,1f,.96f):new Color(1f,.93f,.95f);
            ResultText=text;
            PlaceLabel();
        }

        private static Sprite plaqueGradient;
        /// <summary>Rounded plaque, translucent dark violet at the top deepening to near-black at the bottom.</summary>
        private static Sprite PlaqueGradient()
        {
            if(plaqueGradient!=null) return plaqueGradient;
            const int w=64,h=64,r=14;
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            Color top=new Color(.1f,.07f,.17f,.86f),bottom=new Color(.02f,.012f,.035f,.92f);
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                float cx=Mathf.Clamp(x+.5f,r,w-r),cy=Mathf.Clamp(y+.5f,r,h-r);
                float d=Vector2.Distance(new Vector2(x+.5f,y+.5f),new Vector2(cx,cy));
                Color c=Color.Lerp(bottom,top,y/(h-1f));c.a*=Mathf.Clamp01(r-d+.5f);
                texture.SetPixel(x,y,c);
            }
            texture.Apply();
            plaqueGradient=Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,new Vector4(r+2,r+2,r+2,r+2));
            return plaqueGradient;
        }

        /// <summary>Follows the world anchor: projected centre and on-screen width, hidden behind the camera.</summary>
        private void PlaceLabel()
        {
            if(labelRoot==null || labelAnchor==null || observer==null) return;
            var corners=new Vector3[4];labelAnchor.GetWorldCorners(corners);
            // Viewport-relative, so placement holds at any resolution or render size.
            Vector3 left=observer.WorldToViewportPoint((corners[0]+corners[1])/2),right=observer.WorldToViewportPoint((corners[2]+corners[3])/2);
            bool visible=left.z>0 && right.z>0;
            labelRoot.gameObject.SetActive(visible);
            if(!visible) return;
            // Anchored at the projected point itself, so any canvas size keeps it in place; sized in 1080-high units.
            Vector2 centre=(left+right)/2;
            labelRoot.anchorMin=labelRoot.anchorMax=centre;labelRoot.anchoredPosition=Vector2.zero;
            float aspect=observer.pixelHeight>0?(float)observer.pixelWidth/observer.pixelHeight:16f/9f;
            float width=Vector2.Distance(new Vector2(left.x*aspect,left.y),new Vector2(right.x*aspect,right.y))*1080f;
            labelRoot.localScale=Vector3.one*Mathf.Clamp(width/PlaqueWidth,.7f,2.2f);
        }

        private static float Ease(float t) { t=Mathf.Clamp01(t); return t*t*t*(t*(t*6-15)+10); }

        /// <summary>All motion is eased and monotonic: no bounce, flash or overshoot.</summary>
        private void Animate(float t)
        {
            float symbolIn=Ease((t-GatherTime)/SymbolFade);
            float labelIn=Ease((t-GatherTime-LabelDelay)/LabelFade);
            float outStart=HoldStart+Hold;
            float fade=1-Ease((t-outStart)/FadeOut);
            symbolGroup.alpha=symbolIn*fade;
            labelGroup.alpha=labelIn*fade;
            symbolRoot.localScale=Vector3.one*Mathf.Lerp(.85f,1f,symbolIn);
            Color h=halo.color;h.a=.72f*Mathf.Max(symbolIn,labelIn)*fade;halo.color=h;

            // Motes drift in towards the symbol, glow softly while it forms, then drift outward as it fades.
            float gather=Ease(t/(GatherTime+SymbolFade)), disperse=Ease((t-outStart)/FadeOut);
            float radius=Mathf.Lerp(150,52,gather)+120*disperse;
            float moteAlpha=.75f*Mathf.Clamp01(t/.25f)*(1-.6f*symbolIn*(1-disperse))*(1-disperse);
            foreach(var mote in motes)
            {
                float angle=mote.angle+.35f*t;
                // Flattened orbit around the symbol, clear of the label plaque beneath it.
                Vector2 p=SymbolCentre+new Vector2(Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius*.55f);
                p.y=Mathf.Min(p.y,SymbolCentre.y+48);
                mote.rect.anchoredPosition=new Vector2(p.x,-p.y);
                mote.image.color=new Color(accent.r,accent.g,accent.b,moteAlpha);
            }
        }

        private void LateUpdate()
        {
            foreach (var canvas in GetComponentsInChildren<Canvas>(true)) canvas.enabled = !Suppressed;
            if (labelOverlay != null) foreach (var canvas in labelOverlay.GetComponentsInChildren<Canvas>(true)) canvas.enabled = !Suppressed;
            if (Suppressed) return;
            age+=Time.deltaTime;
            if (observer != null) transform.rotation = Quaternion.LookRotation(transform.position - observer.transform.position);
            Animate(age);
            PlaceLabel();
            if (age >= Duration) Destroy(gameObject);
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DiscoveryGemGraphic : MaskableGraphic
    {
        public bool Facets;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();Rect r=rectTransform.rect;
            Vector2[] points={new Vector2(.23f,.84f),new Vector2(.77f,.84f),new Vector2(.95f,.6f),new Vector2(.5f,.06f),new Vector2(.05f,.6f)};
            foreach(var p in points) vh.AddVert(new Vector3(r.x+p.x*r.width,r.y+p.y*r.height),color,Vector2.zero);
            vh.AddTriangle(0,1,4);vh.AddTriangle(1,2,4);vh.AddTriangle(2,3,4);
            if(!Facets) return;
            void Line(Vector2 a,Vector2 b)
            {
                a=new Vector2(r.x+a.x*r.width,r.y+a.y*r.height);b=new Vector2(r.x+b.x*r.width,r.y+b.y*r.height);
                Vector2 n=new Vector2(-(b-a).y,(b-a).x).normalized*1.4f;
                int i=vh.currentVertCount;Color c=new Color(.12f,.25f,.21f,.75f);
                vh.AddVert(a+n,c,Vector2.zero);vh.AddVert(b+n,c,Vector2.zero);vh.AddVert(b-n,c,Vector2.zero);vh.AddVert(a-n,c,Vector2.zero);
                vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
            }
            Line(points[4],points[2]);Line(points[0],points[3]);Line(points[1],points[3]);
        }
    }
}
