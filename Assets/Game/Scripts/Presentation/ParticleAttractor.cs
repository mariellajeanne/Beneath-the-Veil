using UnityEngine;
using System.Collections.Generic;

namespace BeneathTheVeil.Presentation
{
    /// <summary>
    /// Pulls the particles of a Particle System toward a target as they age, so they visibly
    /// travel to it (absorbed wisdom flowing into the player, an artifact being taken).
    /// The Particle System itself (emission, colour, size, trails) stays fully editable;
    /// this component only bends the particle paths.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public class ParticleAttractor : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [Tooltip("Attraction over normalised particle age. Low at first so particles scatter, then strong.")]
        [SerializeField] private AnimationCurve pullOverLifetime = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField, Min(0f)] private float strength = 6f;
        [Tooltip("Particles closer than this to the target are removed (absorbed).")]
        [SerializeField, Min(0f)] private float absorbRadius = 0.15f;
        [Tooltip("Optional offset from the target in its local space (e.g. slightly below the camera).")]
        [SerializeField] private Vector3 targetOffset = new Vector3(0f, -0.25f, 0.3f);

        private ParticleSystem system;
        private ParticleSystem.Particle[] buffer;
        /// <summary>Actual particles that reached the target, reset when a new stream begins.</summary>
        public int AbsorbedCount { get; private set; }
        public bool OrbitAtTarget { get; set; }
        public bool RingOnly { get; set; }
        public float OrbitSpeed { get; set; }=1;
        public float OrbitIntensity { get; set; }
        public int OrbitCount => orbiting.Count;
        public int ReleasedParticles { get; private set; }
        private bool released;
        private float smoothedOrbitSpeed=1, ringEmission;
        private uint ringSeed=173;
        private static readonly Color[] OrbitPastels={new Color(1,.65f,.83f),new Color(.64f,.82f,1),new Color(1,.91f,.68f),new Color(.79f,.65f,1),new Color(.95f,.92f,1)};
        private sealed class OrbitParticle { public float phase,elapsed;public Vector3 entry;public Color tint;public int seen; }
        private readonly Dictionary<uint,OrbitParticle> orbiting=new Dictionary<uint,OrbitParticle>();
        private readonly List<uint> expired=new List<uint>();
        private readonly HashSet<uint> fadingArrivals=new HashSet<uint>();
        public void ResetAbsorption(){AbsorbedCount=0;released=false;ReleasedParticles=0;orbiting.Clear();fadingArrivals.Clear();smoothedOrbitSpeed=OrbitSpeed;ringEmission=0;}
        public static Vector3 RingPoint(uint seed,float angle)
        {
            float H(uint k)=>((seed*k+1013904223u)&65535)/65535f;
            float radius=.46f+(H(1664525)+H(22695477)+H(1103515245)-1.5f)*.065f;
            float tilt=Mathf.Lerp(-16,16,H(69069));
            Vector3 point=new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);
            return Quaternion.Euler(tilt,H(214013)*32-16,H(134775813)*18-9)*point;
        }
        public void ReleaseOrbit()
        {
            if(!OrbitAtTarget || released || system==null)return;
            released=true;int count=system.GetParticles(buffer);Vector3 goal=target.position;
            for(int i=0;i<count;i++)
            {
                if(orbiting.ContainsKey(buffer[i].randomSeed))
                {
                    Vector3 direction=(buffer[i].position-goal).normalized;
                    buffer[i].velocity=direction*Mathf.Lerp(1.2f,2.4f,OrbitIntensity)+Vector3.up*.25f;
                    buffer[i].startLifetime=1;buffer[i].remainingLifetime=.4f+(buffer[i].randomSeed%31)/100f;ReleasedParticles++;
                }
                else { buffer[i].startLifetime=1;buffer[i].remainingLifetime=.4f; }
            }
            system.SetParticles(buffer,count);orbiting.Clear();
        }
        private void OnEnable() => ResetAbsorption();

        public Transform Target
        {
            get => target;
            set => target = value;
        }

        private void Awake()
        {
            system = GetComponent<ParticleSystem>();
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            int maxParticles = system.main.maxParticles;
            if (buffer == null || buffer.Length < maxParticles)
            {
                buffer = new ParticleSystem.Particle[maxParticles];
            }

            if(OrbitAtTarget){DriveOrbit();return;}
            int count = system.GetParticles(buffer);
            Vector3 goal = target.TransformPoint(targetOffset);
            if (system.main.simulationSpace == ParticleSystemSimulationSpace.Local)
            {
                goal = transform.InverseTransformPoint(goal);
            }

            for (int i = 0; i < count; i++)
            {
                float age01 = 1f - buffer[i].remainingLifetime / buffer[i].startLifetime;
                float blend = 1f - Mathf.Exp(-strength * pullOverLifetime.Evaluate(age01) * Time.deltaTime);
                buffer[i].position = Vector3.Lerp(buffer[i].position, goal, blend);
                if ((buffer[i].position - goal).sqrMagnitude < absorbRadius * absorbRadius)
                {
                    if(buffer[i].remainingLifetime>0) AbsorbedCount++;
                    buffer[i].remainingLifetime = 0f;
                }
            }

            system.SetParticles(buffer, count);
        }
        // Stable size tiers avoid per-frame random changes: heroes, medium glints and supporting motes.
        private static float OrbitSize(uint seed)
        {
            float variation=(seed%97)/96f;
            return seed%10<2 ? Mathf.Lerp(.15f,.21f,variation)
                : seed%10<7 ? Mathf.Lerp(.075f,.12f,variation) : Mathf.Lerp(.03f,.055f,variation);
        }

        private void DriveOrbit()
        {
            if(released)return;
            if(RingOnly && system.isPlaying)
            {
                // Native emission starts at a random shape point before LateUpdate can put it on its ring.
                // Emit directly on the circular path so even the first native trail vertex is on that circle.
                var emission=system.emission;
                if(emission.enabled){emission.enabled=false;}
                ringEmission+=emission.rateOverTime.constant*Time.deltaTime;
                var mainSpace=system.main;
                var frameSpace=mainSpace.simulationSpace==ParticleSystemSimulationSpace.World?null:
                    mainSpace.simulationSpace==ParticleSystemSimulationSpace.Custom?mainSpace.customSimulationSpace:transform;
                while(ringEmission>=1)
                {
                    ringEmission-=1;ringSeed=ringSeed*1664525u+1013904223u;
                    Vector3 point=target.position+RingPoint(ringSeed,(ringSeed%6283)*.001f);
                    system.Emit(new ParticleSystem.EmitParams{position=frameSpace!=null?frameSpace.InverseTransformPoint(point):point,velocity=Vector3.zero,randomSeed=ringSeed,applyShapeToPosition=false},1);
                }
            }
            int count=system.GetParticles(buffer),frame=Time.frameCount;
            Vector3 goal=target.position;
            var main=system.main;
            smoothedOrbitSpeed=Mathf.Lerp(smoothedOrbitSpeed,OrbitSpeed,1-Mathf.Exp(-Time.deltaTime/ .22f));
            Transform space=main.simulationSpace==ParticleSystemSimulationSpace.World?null:
                main.simulationSpace==ParticleSystemSimulationSpace.Custom?main.customSimulationSpace:transform;
            for(int i=0;i<count;i++)
            {
                var particle=buffer[i];uint seed=particle.randomSeed;
                Vector3 world=space!=null?space.TransformPoint(particle.position):particle.position;
                if(RingOnly)
                {
                    float age=particle.startLifetime-particle.remainingLifetime;
                    float phase=(seed%6283)*.001f+age*OrbitSpeed*(.85f+(seed%31)*.01f);
                    Vector3 point=goal+RingPoint(seed,phase);
                    particle.position=space!=null?space.InverseTransformPoint(point):point;particle.velocity=Vector3.zero;
                    particle.startSize=OrbitSize(seed)*.82f;
                    buffer[i]=particle;continue;
                }
                if(!orbiting.TryGetValue(seed,out var orbit))
                {
                    float age=1-particle.remainingLifetime/particle.startLifetime;
                    world=Vector3.Lerp(world,goal,1-Mathf.Exp(-strength*pullOverLifetime.Evaluate(age)*Time.deltaTime));
                    if(!fadingArrivals.Contains(seed) && Vector3.Distance(world,goal)<.53f)
                    {
                        AbsorbedCount++;
                        if(orbiting.Count<12)
                        {
                            orbit=new OrbitParticle{phase=Mathf.Atan2(world.z-goal.z,world.x-goal.x),entry=world-goal,tint=Color.Lerp(particle.startColor,OrbitPastels[seed%5],.78f)};
                            orbiting.Add(seed,orbit);particle.remainingLifetime=5.2f+(seed%101)*.01f;
                            particle.startLifetime=particle.remainingLifetime/.85f;
                        }
                        else
                        {
                            // Excess arrivals finish softly; never delete a visible mote at the capture limit.
                            fadingArrivals.Add(seed);
                            particle.startLifetime=1;particle.remainingLifetime=.4f;
                        }
                    }
                    particle.position=space!=null?space.InverseTransformPoint(world):world;
                }
                if(orbit!=null)
                {
                    // Captured energy stays readable until the release event, which supplies its own soft ending.
                    particle.remainingLifetime=Mathf.Max(particle.remainingLifetime,particle.startLifetime*.35f);
                    orbit.seen=frame;orbit.elapsed+=Time.deltaTime;
                    orbit.phase+=smoothedOrbitSpeed*(.9f+(seed%23)*.01f)*Time.deltaTime;
                    Vector3 offset=Vector3.Lerp(orbit.entry,RingPoint(seed,orbit.phase),Mathf.SmoothStep(0,1,orbit.elapsed/.65f));
                    Vector3 point=goal+offset;particle.position=space!=null?space.InverseTransformPoint(point):point;
                    particle.startSize=OrbitSize(seed)*Mathf.Lerp(1,1.18f,OrbitIntensity);
                    particle.velocity=Vector3.zero;Color tint=orbit.tint*Mathf.Lerp(1.15f,1.65f,OrbitIntensity);tint.a=orbit.tint.a;particle.startColor=tint;
                }
                buffer[i]=particle;
            }
            system.SetParticles(buffer,count);
            expired.Clear();foreach(var pair in orbiting)if(pair.Value.seen!=frame)expired.Add(pair.Key);
            foreach(uint seed in expired)orbiting.Remove(seed);
        }

    }
}
