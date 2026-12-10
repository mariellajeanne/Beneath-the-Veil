using UnityEngine;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>Settings for one native particle system created by the builder (all stay editable in the Inspector).</summary>
    public sealed class FxSpec
    {
        public Material Material;
        public bool Loop = true;
        public bool PlayOnAwake = true;
        public float Duration = 2f;
        public float LifetimeMin = 1f, LifetimeMax = 1.5f;
        public float SpeedMin = 0.05f, SpeedMax = 0.2f;
        public float SizeMin = 0.05f, SizeMax = 0.1f;
        public Color ColorA = Color.white, ColorB = Color.white;
        public float Rate = 10f;
        public int Burst;
        public int MaxParticles = 200;
        public float Gravity;
        public ParticleSystemShapeType Shape = ParticleSystemShapeType.Sphere;
        public float Radius = 0.2f;
        public float ConeAngle = 20f;
        public Vector3 BoxSize = Vector3.one;
        public Vector3 ShapeRotation;
        public float RadiusThickness = 1f;
        public bool World = true;
        public float FadeIn = 0.15f, FadeOut = 0.6f;
        public bool ShrinkOut = true;
        public float Noise;
        public float NoiseFrequency = 0.6f;
        public Vector3 Velocity;
        public float Orbital;
        public float Drag;
        public bool Stretch;
        public float StretchLength = 2.5f;
        public bool DestroyWhenDone;
        public float StartDelay;
        public bool RandomRotation = true;
        /// <summary>Emitter surface when Shape is Mesh (e.g. the curved veil).</summary>
        public Mesh Mesh;
    }

    /// <summary>Creates native Unity particle systems from an <see cref="FxSpec"/>.</summary>
    public static class Fx
    {
        public static ParticleSystem Create(Transform parent, string name, Vector3 localPosition, FxSpec spec)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Configure(ps, spec);
            return ps;
        }

        public static void Configure(ParticleSystem ps, FxSpec spec)
        {
            ParticleSystem.MainModule main = ps.main;
            main.duration = spec.Duration;
            main.loop = spec.Loop;
            main.playOnAwake = spec.PlayOnAwake;
            main.startDelay = spec.StartDelay;
            main.startLifetime = new ParticleSystem.MinMaxCurve(spec.LifetimeMin, spec.LifetimeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(spec.SpeedMin, spec.SpeedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(spec.SizeMin, spec.SizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(spec.ColorA, spec.ColorB);
            main.startRotation = spec.RandomRotation ? new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f) : new ParticleSystem.MinMaxCurve(0f);
            main.gravityModifier = spec.Gravity;
            main.maxParticles = spec.MaxParticles;
            main.simulationSpace = spec.World ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.stopAction = spec.DestroyWhenDone ? ParticleSystemStopAction.Destroy : ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = spec.Rate;
            emission.burstCount = 0;
            if (spec.Burst > 0)
            {
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)spec.Burst) });
            }

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = spec.Shape;
            shape.radius = spec.Radius;
            shape.angle = spec.ConeAngle;
            shape.scale = spec.Shape == ParticleSystemShapeType.Box ? spec.BoxSize : Vector3.one;
            shape.rotation = spec.ShapeRotation;
            shape.radiusThickness = spec.RadiusThickness;
            if (spec.Shape == ParticleSystemShapeType.Mesh && spec.Mesh != null)
            {
                shape.meshShapeType = ParticleSystemMeshShapeType.Triangle;
                shape.mesh = spec.Mesh;
            }

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, Mathf.Clamp(spec.FadeIn, 0.01f, 0.5f)),
                    new GradientAlphaKey(1f, Mathf.Clamp(1f - spec.FadeOut, 0.5f, 0.99f)), new GradientAlphaKey(0f, 1f)
                });
            col.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = spec.ShrinkOut;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.1f)));

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = spec.Noise > 0f;
            noise.strength = spec.Noise;
            noise.frequency = spec.NoiseFrequency;
            noise.scrollSpeed = 0.3f;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
            velocity.enabled = spec.Velocity != Vector3.zero || spec.Orbital != 0f;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = spec.Velocity.x;
            velocity.y = spec.Velocity.y;
            velocity.z = spec.Velocity.z;
            velocity.orbitalY = spec.Orbital;
            velocity.radial = 0f;

            ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
            limit.enabled = spec.Drag > 0f;
            limit.drag = spec.Drag;
            limit.multiplyDragByParticleSize = false;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = spec.Material;
            renderer.renderMode = spec.Stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            renderer.lengthScale = spec.StretchLength;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = 0.6f;
        }

        public static Light PointLight(Transform parent, string name, Vector3 localPosition, Color color, float intensity, float range, bool enabled = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            light.enabled = enabled;
            return light;
        }

        public static AudioSource Audio(GameObject host, AudioClip loop = null, float volume = 1f, float maxDistance = 14f)
        {
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = loop != null;
            source.loop = loop != null;
            source.clip = loop;
            source.volume = volume;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            return source;
        }
    }
}
