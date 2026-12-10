using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static BeneathTheVeil.UI.InterfaceElements;

namespace BeneathTheVeil.UI
{
    public partial class GameInterface
    {
        private GameObject titleModalCanvas;
        private Camera titleModalCamera;
        private RenderTexture titleModalTexture,titleModalTemporary,titleModalBlurred,titleModalWorld,titleModalComposite;
        private bool titleModalSceneWasEnabled;
        private readonly Dictionary<GameObject,int> titleModalLayers=new Dictionary<GameObject,int>();
        private Material titleModalMaterial;
        private RawImage titleModalImage;
        private Image titleModalDim;
        private readonly List<Transform> titleModalItems=new List<Transform>();
        private readonly Dictionary<Graphic,Color> titleModalTints=new Dictionary<Graphic,Color>();
        private readonly Dictionary<MenuButtonFx,bool> titleModalEffects=new Dictionary<MenuButtonFx,bool>();
        private GameObject titleModalSelection;
        private float titleModalBlend;
        private bool titleModalClosing;
        public bool TitleModalBackgroundActive=>titleModalCanvas!=null;
        public bool TitleModalBackgroundClosing=>titleModalClosing;

        // Keep the actual menu objects alive and animated. Only their UI render is redirected;
        // the scene camera continues rendering the real, animated sanctuary behind them.
        private void BeginTitleModalBackground()
        {
            titleModalSelection=EventSystem.current?.currentSelectedGameObject;
            titleModalCanvas=new GameObject("Live title modal background",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(CanvasGroup));
            var group=titleModalCanvas.GetComponent<CanvasGroup>();group.interactable=false;group.blocksRaycasts=false;
            var canvas=titleModalCanvas.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;
            var scaler=titleModalCanvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var host=new GameObject("Title modal UI camera"); // Independent of the scaled overlay canvas.
            titleModalCamera=host.AddComponent<Camera>();titleModalCamera.enabled=false;
            titleModalCamera.clearFlags=CameraClearFlags.SolidColor;titleModalCamera.backgroundColor=Color.clear;
            titleModalCamera.cullingMask=1<<31;titleModalCamera.allowHDR=false;titleModalCamera.allowMSAA=false;
            canvas.worldCamera=titleModalCamera;canvas.planeDistance=1;
            var frame=Rect("Title modal design",titleModalCanvas.transform,0,0,1920,1080);
            frame.anchorMin=frame.anchorMax=frame.pivot=new Vector2(.5f,.5f);frame.anchoredPosition=Vector2.zero;
            menuBackdrop.SetParent(frame,false);
            var content=Rect("Preserved title menu",frame,0,0,1920,1080);
            titleModalItems.Clear();
            for(int i=0;i<overlay.childCount;i++)titleModalItems.Add(overlay.GetChild(i));
            foreach(var item in titleModalItems)
            {
                foreach(var graphic in item.GetComponentsInChildren<Graphic>(true))titleModalTints[graphic]=graphic.canvasRenderer.GetColor();
                foreach(var effect in item.GetComponentsInChildren<MenuButtonFx>(true)){titleModalEffects[effect]=effect.enabled;effect.enabled=false;}
                item.SetParent(content,false);
            }
            foreach(var child in titleModalCanvas.GetComponentsInChildren<Transform>(true)){titleModalLayers[child.gameObject]=child.gameObject.layer;child.gameObject.layer=31;}
            titleModalImage=Rect("Blurred live title UI",design,0,0,1920,1080).gameObject.AddComponent<RawImage>();
            titleModalImage.raycastTarget=false;titleModalImage.transform.SetSiblingIndex(overlay.GetSiblingIndex());
            titleModalImage.gameObject.AddComponent<ViewportCover>();
            titleModalMaterial=new Material(Shader.Find("Hidden/BeneathTheVeil/TitleUiBlur"));titleModalImage.material=titleModalMaterial;
            titleModalSceneWasEnabled=titleSceneCamera.enabled;titleSceneCamera.enabled=false;
            titleModalBlend=0;titleModalClosing=false;
            RenderTitleModalBackground();
        }

        private void LateUpdate()
        {
            if(titleModalCanvas==null)return;
            titleModalBlend=Mathf.MoveTowards(titleModalBlend,titleModalClosing?0:1,Time.unscaledDeltaTime/.22f);
            float blend=Mathf.SmoothStep(0,1,titleModalBlend);
            int quality=settings!=null?settings.BackgroundBlur:0;
            titleModalMaterial.SetFloat("_BlurPixels",quality==2?0:blend*(quality==1?.75f:1.5f));
            if(titleModalDim!=null){var c=titleModalDim.color;c.a=.62f*blend;titleModalDim.color=c;}
            if(menuBlur!=null)menuBlur.weight=0; // One screen-space blur handles the entire composition, without a second world-only DOF.
            RenderTitleModalBackground();
            if(titleModalClosing && titleModalBlend<=0)FinishTitleModalBackground();
        }

        private void RenderTitleModalBackground()
        {
            var viewport=GetComponent<Canvas>().rootCanvas.pixelRect;
            int width=Mathf.Max(1,Mathf.Min(Mathf.RoundToInt(viewport.width),1280)),height=Mathf.Max(1,Mathf.RoundToInt(width*viewport.height/Mathf.Max(1,viewport.width)));
            if(titleModalTexture==null || titleModalTexture.width!=width || titleModalTexture.height!=height)
            {
                ReleaseTitleModalTargets();
                titleModalTexture=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32){name="Live title UI"};
                titleModalWorld=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32){name="Live title world"};
                titleModalComposite=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32){name="Live title complete composition"};
                titleModalTemporary=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32){name="Title UI horizontal blur"};
                titleModalBlurred=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32){name="Title UI softened"};
                titleModalCamera.targetTexture=titleModalTexture;titleModalImage.texture=titleModalTexture;
            }
            // CanvasGroup blocks input, but its disabled tint must never restyle the preserved menu.
            foreach(var tint in titleModalTints)if(tint.Key!=null)tint.Key.CrossFadeColor(tint.Value,0,true,true);
            var previousWorldTarget=titleSceneCamera.targetTexture;
            titleSceneCamera.targetTexture=titleModalWorld;titleSceneCamera.Render();titleSceneCamera.targetTexture=previousWorldTarget;
            Canvas.ForceUpdateCanvases();titleModalCamera.Render();
            var previousCompositeTarget=RenderTexture.active;
            titleModalMaterial.SetTexture("_WorldTex",titleModalWorld);Graphics.Blit(titleModalTexture,titleModalComposite,titleModalMaterial,2);
            RenderTexture.active=previousCompositeTarget;
            float radius=titleModalMaterial.GetFloat("_BlurPixels");
            if(radius>.001f)
            {
                var previous=RenderTexture.active;
                titleModalMaterial.SetVector("_BlurStep",new Vector4(radius,0,0,0));Graphics.Blit(titleModalComposite,titleModalTemporary,titleModalMaterial,1);
                titleModalMaterial.SetVector("_BlurStep",new Vector4(0,radius,0,0));Graphics.Blit(titleModalTemporary,titleModalBlurred,titleModalMaterial,1);
                RenderTexture.active=previous;titleModalImage.texture=titleModalBlurred;
            }
            else titleModalImage.texture=titleModalComposite;
        }

        private void ReleaseTitleModalTargets()
        {
            if(titleModalCamera!=null)titleModalCamera.targetTexture=null;
            foreach(var target in new[]{titleModalTexture,titleModalTemporary,titleModalBlurred,titleModalWorld,titleModalComposite})if(target!=null){target.Release();Destroy(target);}
            titleModalTexture=titleModalTemporary=titleModalBlurred=titleModalWorld=titleModalComposite=null;
        }

        private void CloseTitleModalBackground()
        {
            if(titleModalClosing)return;
            titleModalClosing=true;screen="main";EventSystem.current?.SetSelectedGameObject(null);
            // Retain the dim during its exit, while the sharp modal content goes away.
            if(titleModalDim!=null){titleModalDim.transform.SetParent(design,false);titleModalDim.transform.SetSiblingIndex(overlay.GetSiblingIndex());}
            Clear(overlay);
        }

        private void FinishTitleModalBackground()
        {
            if(titleModalCanvas==null)return;
            bool returning=titleModalClosing;
            if(menuBackdrop!=null && design!=null)
            {
                menuBackdrop.SetParent(design,false);
                menuBackdrop.SetSiblingIndex(titleModalImage!=null?titleModalImage.transform.GetSiblingIndex():overlay.GetSiblingIndex());
            }
            if(overlay!=null)
                for(int i=0;i<titleModalItems.Count;i++)if(titleModalItems[i]!=null){titleModalItems[i].SetParent(overlay,false);titleModalItems[i].SetSiblingIndex(i);}
            titleModalItems.Clear();
            foreach(var entry in titleModalLayers)if(entry.Key!=null)entry.Key.layer=entry.Value;titleModalLayers.Clear();
            if(titleModalCamera!=null){titleModalCamera.targetTexture=null;Destroy(titleModalCamera.gameObject);}
            titleModalCanvas.SetActive(false);Destroy(titleModalCanvas);titleModalCanvas=null;
            if(titleModalImage!=null){titleModalImage.gameObject.SetActive(false);Destroy(titleModalImage.gameObject);}
            if(titleModalDim!=null && titleModalDim.transform.parent!=overlay){titleModalDim.gameObject.SetActive(false);Destroy(titleModalDim.gameObject);}
            ReleaseTitleModalTargets();
            if(titleModalMaterial!=null)Destroy(titleModalMaterial);
            titleModalImage=null;titleModalDim=null;titleModalCamera=null;titleModalTexture=null;titleModalMaterial=null;
            titleModalClosing=false;if(titleSceneCamera!=null)titleSceneCamera.enabled=titleModalSceneWasEnabled;SetMenuBlur(false);
            if(returning && titleModalSelection!=null)EventSystem.current?.SetSelectedGameObject(titleModalSelection);
            foreach(var tint in titleModalTints)if(tint.Key!=null)tint.Key.CrossFadeColor(tint.Value,0,true,true);
            foreach(var effect in titleModalEffects)if(effect.Key!=null)effect.Key.enabled=effect.Value;
            titleModalTints.Clear();titleModalEffects.Clear();
            titleModalSelection=null;
        }
    }
}
