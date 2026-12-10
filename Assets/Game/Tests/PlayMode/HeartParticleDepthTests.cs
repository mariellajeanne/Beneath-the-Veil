using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BeneathTheVeil.Tests
{
    public partial class ProductionGameplayTests
    {
        [UnityTest] public IEnumerator HeartParticles_HeadsAndTrailsRespectCrystalDepth()
        {
            var heart=game.Tower.FinalChamber.Heart;
            var original=heart.Root.Find("Heart core");
            var crystal=Object.Instantiate(original.gameObject);crystal.name="Depth check crystal";
            crystal.SetActive(true);crystal.layer=30;crystal.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);crystal.transform.localScale=Vector3.one;
            var coreMaterial=new Material(crystal.GetComponent<Renderer>().sharedMaterial);
            coreMaterial.SetFloat("_Fade",0);coreMaterial.SetFloat("_Intensity",.2f);coreMaterial.SetFloat("_MaxBright",.4f);
            crystal.GetComponent<Renderer>().sharedMaterial=coreMaterial;
            var aura=heart.GetComponentsInChildren<ParticleSystemRenderer>(true).First(p=>p.name=="Heart aura");
            var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);quad.layer=30;quad.transform.localScale=Vector3.one*.15f;
            var cameraHost=new GameObject("Heart depth check camera");var camera=cameraHost.AddComponent<Camera>();
            camera.enabled=false;camera.cullingMask=1<<30;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
            camera.transform.position=new Vector3(0,0,-3);camera.orthographic=true;camera.orthographicSize=.7f;camera.allowHDR=false;
            var target=new RenderTexture(512,512,24);camera.targetTexture=target;
            var pixels=new Texture2D(512,512,TextureFormat.RGB24,false);
            float fog=Shader.GetGlobalFloat("_HeartFogEnabled");Shader.SetGlobalFloat("_HeartFogEnabled",0);
            Color Render(string name)
            {
                camera.Render();var previous=RenderTexture.active;RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,512,512),0,0);pixels.Apply();RenderTexture.active=previous;
                System.IO.File.WriteAllBytes("Logs/MenuUiPolish/"+name+".png",pixels.EncodeToPNG());
                return pixels.GetPixel(256,256);
            }
            float Difference(Color a,Color b)=>Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b);
            try
            {
                foreach(var material in new[]{aura.sharedMaterial,aura.trailMaterial})
                {
                    quad.GetComponent<Renderer>().sharedMaterial=material;
                    string kind=material==aura.sharedMaterial?"Head":"Trail";
                    quad.SetActive(false);var baseline=Render("DepthBaseline"+kind);
                    Assert.That(baseline.maxColorComponent,Is.GreaterThan(.01f),"The crystal actually rendered.");
                    quad.SetActive(true);quad.transform.position=new Vector3(0,0,.8f);var behind=Render("DepthBehind"+kind);
                    Assert.That(Difference(baseline,behind),Is.LessThan(.01f),kind+": rear energy is occluded by the crystal.");
                    quad.transform.position=new Vector3(0,0,-.8f);var front=Render("DepthFront"+kind);
                    Assert.That(Difference(baseline,front),Is.GreaterThan(.2f),kind+": front energy remains visible.");
                }
            }
            finally
            {
                Shader.SetGlobalFloat("_HeartFogEnabled",fog);camera.targetTexture=null;target.Release();
                Object.Destroy(target);Object.Destroy(pixels);Object.Destroy(cameraHost);Object.Destroy(quad);Object.Destroy(crystal);Object.Destroy(coreMaterial);
            }
            yield return null;
        }
    }
}
