#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine;

namespace BeneathTheVeil.Tests
{
    /// <summary>Records actual realtime camera frames and mixed listener output for audiovisual review.</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class CinematicPlaybackRecorder : MonoBehaviour
    {
        private const int Width=768, Fps=30;
        private int height=432;
        private readonly object gate=new object();
        private readonly Queue<float[]> buffers=new Queue<float[]>();
        private MediaEncoder encoder;
        private Camera cameraToRecord,uiCamera;
        private bool captureInterface;
        private RenderTexture target,interfaceTarget,compositeTarget;
        private Material interfaceComposite;
        private Texture2D readback;
        private volatile bool recording;
        private volatile float peak;
        private int channels=2, rate, frameCount;
        private long sampleCount, clipped;
        private double startDsp;
        public float Peak => peak;
        public long ClippedSamples => clipped;
        public double AudioSeconds => sampleCount/(double)(rate*channels);
        public double VideoSeconds => frameCount/(double)Fps;

        public void Begin(Camera camera, string path,bool includeInterface=false)
        {
            cameraToRecord=camera;captureInterface=includeInterface;height=includeInterface?Mathf.RoundToInt(Width*Screen.height/(float)Mathf.Max(1,Screen.width)):432; rate=AudioSettings.outputSampleRate;
            if(captureInterface)
            {
                var holder=new GameObject("AV interface capture camera");uiCamera=holder.AddComponent<Camera>();
                uiCamera.clearFlags=CameraClearFlags.SolidColor;uiCamera.backgroundColor=Color.clear;uiCamera.cullingMask=1<<31;uiCamera.allowHDR=false;uiCamera.allowMSAA=false;
            }
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            encoder=new MediaEncoder(path,
                new VideoTrackAttributes {width=Width,height=(uint)height,frameRate=new MediaRational(Fps),includeAlpha=false},
                new AudioTrackAttributes {sampleRate=new MediaRational(rate),channelCount=2,language=""});
            target=new RenderTexture(Width,height,24);
            if(captureInterface)
            {
                interfaceTarget=new RenderTexture(Width,height,24);compositeTarget=new RenderTexture(Width,height,0);
                interfaceComposite=new Material(Shader.Find("Hidden/BeneathTheVeil/TitleUiBlur"));
            }
            readback=new Texture2D(Width,height,TextureFormat.RGBA32,false);
            startDsp=AudioSettings.dspTime; recording=true;
        }

        private void OnAudioFilterRead(float[] data,int channelCount)
        {
            if(!recording) return;
            var copy=new float[data.Length]; Array.Copy(data,copy,data.Length);
            lock(gate)
            {
                channels=channelCount;
                foreach(float value in copy)
                {
                    float magnitude=Math.Abs(value); if(magnitude>peak) peak=magnitude;
                    if(magnitude>=.999f || float.IsNaN(value) || float.IsInfinity(value)) clipped++;
                }
                sampleCount+=copy.Length; buffers.Enqueue(copy);
            }
        }

        private void FlushAudio()
        {
            while(true)
            {
                float[] next;
                lock(gate){if(buffers.Count==0) break; next=buffers.Dequeue();}
                using(var native=new NativeArray<float>(next,Allocator.Temp)) encoder.AddSamples(native);
            }
        }

        private void LateUpdate()
        {
            if(!recording || encoder==null) return;
            FlushAudio();
            int due=(int)((AudioSettings.dspTime-startDsp)*Fps);
            if(frameCount>due) return;
            var previous=cameraToRecord.targetTexture; var active=RenderTexture.active;
            cameraToRecord.targetTexture=target; cameraToRecord.Render();
            if(captureInterface)RenderInterface();
            RenderTexture.active=target;
            readback.ReadPixels(new Rect(0,0,Width,height),0,0); readback.Apply();
            cameraToRecord.targetTexture=previous; RenderTexture.active=active;
            // Duplicate a frame if capture briefly stalls, preserving actual audio/video time rather than speeding up the film.
            while(frameCount<=due){encoder.AddFrame(readback);frameCount++;}
        }

        private void RenderInterface()
        {
            var canvases=UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            var roots=new List<Canvas>();var layers=new Dictionary<GameObject,int>();
            foreach(var canvas in canvases)
            {
                if(!canvas.isRootCanvas || canvas.renderMode!=RenderMode.ScreenSpaceOverlay || !canvas.isActiveAndEnabled)continue;
                roots.Add(canvas);
                foreach(var child in canvas.GetComponentsInChildren<Transform>())
                {if(!layers.ContainsKey(child.gameObject))layers.Add(child.gameObject,child.gameObject.layer);child.gameObject.layer=31;}
                canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=uiCamera;canvas.planeDistance=1;
            }
            uiCamera.targetTexture=interfaceTarget;Canvas.ForceUpdateCanvases();uiCamera.Render();uiCamera.targetTexture=null;
            interfaceComposite.SetTexture("_WorldTex",target);Graphics.Blit(interfaceTarget,compositeTarget,interfaceComposite,2);Graphics.Blit(compositeTarget,target);
            foreach(var canvas in roots){canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.worldCamera=null;}
            foreach(var pair in layers)if(pair.Key!=null)pair.Key.layer=pair.Value;
            Canvas.ForceUpdateCanvases(); // Restore screen sizing after the offscreen UI pass.
        }

        public void Finish()
        {
            if(encoder==null) return;
            recording=false; FlushAudio(); encoder.Dispose(); encoder=null;
            if(target!=null){target.Release();Destroy(target);}
            if(interfaceTarget!=null){interfaceTarget.Release();Destroy(interfaceTarget);}
            if(compositeTarget!=null){compositeTarget.Release();Destroy(compositeTarget);}
            if(interfaceComposite!=null)Destroy(interfaceComposite);
            if(readback!=null) Destroy(readback);
            if(uiCamera!=null)Destroy(uiCamera.gameObject);
        }
        private void OnDestroy() => Finish();
    }
}
#endif
