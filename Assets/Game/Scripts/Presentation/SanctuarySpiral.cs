using UnityEngine;

namespace BeneathTheVeil.Presentation
{
    /// <summary>Authoring helper: all idle motion is handled by native Particle System modules.</summary>
    public static class SanctuarySpiral
    {
        public static ParticleSystem Configure(Transform sanctuary,Material material,Color gemColor)
        {
            Transform glow=sanctuary.Find("Socket/SocketGem");
            Transform existing=glow.Find("Gemstone spiral");
            var root=existing!=null?existing.gameObject:new GameObject("Gemstone spiral");
            root.transform.SetParent(glow,false);root.transform.localPosition=new Vector3(0,.05f,0);
            var ps=root.GetComponent<ParticleSystem>();
            if(ps==null) ps=root.AddComponent<ParticleSystem>();
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.duration=5;main.prewarm=true;main.playOnAwake=true;
            main.startLifetime=new ParticleSystem.MinMaxCurve(2.8f,4.2f);main.startSpeed=0;
            main.startSize=new ParticleSystem.MinMaxCurve(.025f,.055f);main.maxParticles=32;
            main.simulationSpace=ParticleSystemSimulationSpace.Local;main.gravityModifier=0;
            main.scalingMode=ParticleSystemScalingMode.Local;
            Color warm=Color.Lerp(gemColor,new Color(1,.87f,.65f),.65f);
            main.startColor=new ParticleSystem.MinMaxGradient(Color.Lerp(warm,Color.white,.25f),warm);
            var emission=ps.emission;emission.enabled=true;emission.rateOverTime=5.5f;emission.SetBursts(new ParticleSystem.Burst[0]);
            var shape=ps.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Circle;
            shape.radius=.22f;shape.radiusThickness=.55f;shape.rotation=new Vector3(90,0,0);
            var velocity=ps.velocityOverLifetime;velocity.enabled=true;velocity.space=ParticleSystemSimulationSpace.Local;
            velocity.x=new ParticleSystem.MinMaxCurve(0,0);velocity.z=new ParticleSystem.MinMaxCurve(0,0);
            velocity.y=new ParticleSystem.MinMaxCurve(.23f,.34f);velocity.orbitalY=.7f;
            velocity.orbitalX=0;velocity.orbitalZ=0;
            velocity.radial=new ParticleSystem.MinMaxCurve(.008f,.02f);
            var fade=ps.colorOverLifetime;fade.enabled=true;
            var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.6f,.18f),new GradientAlphaKey(.4f,.65f),new GradientAlphaKey(0,1)});
            fade.color=gradient;
            var size=ps.sizeOverLifetime;size.enabled=true;
            size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.35f),new Keyframe(.2f,1),new Keyframe(.8f,.65f),new Keyframe(1,0)));
            var noise=ps.noise;noise.enabled=true;noise.strength=.025f;noise.frequency=.4f;noise.scrollSpeed=.15f;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;
            renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.maxParticleSize=.08f;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            return ps;
        }
    }
}
