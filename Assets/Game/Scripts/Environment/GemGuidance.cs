using System.Collections.Generic;
using UnityEngine;

namespace BeneathTheVeil.Environment
{
    /// <summary>
    /// A glowing wisp that leads the player carrying a gemstone to this floor's sanctuary socket.
    /// Each run fades in beside the carried gem, glides along a smooth (centripetal Catmull-Rom) curve
    /// through the authored waypoints, which keep it over the walkway and through the gate opening at
    /// walking height, slows as it arrives over the placement point and disperses there into small motes
    /// that fade away. A soft local glow marks the placement point for as long as the gem is carried.
    /// Runs never jump visibly: a new run only begins after the previous wisp has dispersed.
    /// </summary>
    public class GemGuidance : MonoBehaviour
    {
        [Tooltip("Path from the chest area around the outer walkway, through the gate, to the sanctuary.")]
        [SerializeField] private Transform[] waypoints;
        [Tooltip("Moving object carrying the trail particles and light.")]
        [SerializeField] private Transform wisp;
        [Tooltip("Cruising speed in metres per second (capped so the player can follow at a walk).")]
        [SerializeField, Min(0.1f)] private float speed = 3.2f;
        [Tooltip("Pause after a run disperses before the next one emerges beside the gem.")]
        [SerializeField, Min(0f)] private float pauseAtEnd = 0.8f;

        private const float MaxCruise = 2.5f, EmergeTime = 0.4f, ArrivalSlowdown = 1.4f, StartLift = 0.15f;
        private enum Phase { Idle, Emerging, Travelling, Resting }

        private Transform origin, destination;
        private readonly List<Vector3> samples = new List<Vector3>();
        private readonly List<float> lengths = new List<float>();
        private float travelled, pathLength, phaseTime, wispLightIntensity = 1.5f, glowWeight;
        private Phase phase = Phase.Idle;
        private Vector3 coreScale = Vector3.one * 0.12f;
        private Transform core;
        private Light wispLight, glowLight;
        private ParticleSystem trail, disperse, glowMotes;

        public bool IsGuiding { get; private set; }
        /// <summary>World position the wisp travels to (the sanctuary socket).</summary>
        public Vector3 Destination => destination != null ? destination.position : waypoints[waypoints.Length - 1].position;
        public Vector3 WispPosition => wisp.position;
        public bool WispVisible => wisp.gameObject.activeSelf && phase != Phase.Resting && phase != Phase.Idle;
        public float PlacementGlow => glowLight != null && glowLight.enabled ? glowLight.intensity : 0f;

        private void Awake()
        {
            core = wisp.Find("Core");
            if (core != null) coreScale = core.localScale;
            wispLight = wisp.GetComponentInChildren<Light>(true);
            if (wispLight != null) wispLight.color = new Color(1f, 0.88f, 0.6f);
            if (wispLight != null) wispLightIntensity = wispLight.intensity;
            trail = wisp.GetComponentInChildren<ParticleSystem>(true);
            if (trail != null)
            {
                // World space, so the trail stays behind along the route instead of travelling with the orb.
                var main = trail.main; main.simulationSpace = ParticleSystemSimulationSpace.World;
                disperse = MakeDispersal(trail);
                glowMotes = MakeGlowMotes(trail);
            }
            var floor = GetComponentInParent<TowerFloor>();
            destination = floor != null && floor.Sanctuary != null ? floor.Sanctuary.Socket : null;
            var glow = new GameObject("Placement glow");
            glow.transform.SetParent(transform, false);
            glowLight = glow.AddComponent<Light>();
            glowLight.type = LightType.Point; glowLight.range = 1.6f; glowLight.intensity = 0f; glowLight.shadows = LightShadows.None;
            glowLight.color = new Color(1f, 0.86f, 0.62f); glowLight.enabled = false;
            wisp.gameObject.SetActive(false);
        }

        /// <summary>Starts guiding; each run begins beside <paramref name="from"/> (the carried gem).</summary>
        public void Begin(Transform from)
        {
            origin = from;
            IsGuiding = true;
            StartRun();
        }

        /// <summary>Ends guidance (the gem was placed or the floor reset). A visible wisp disperses rather than vanishing.</summary>
        public void Stop()
        {
            bool visible = IsGuiding && WispVisible;
            if (visible) Disperse(wisp.position);
            IsGuiding = false;
            phase = Phase.Idle;
            // Keep the object alive while its world-space trail fades; only the orb and light go out.
            Appearance(0f);
            if (!visible) wisp.gameObject.SetActive(false);
        }

        private void Update()
        {
            UpdatePlacementGlow();
            if (!IsGuiding) return;
            phaseTime += Time.deltaTime;
            switch (phase)
            {
                case Phase.Emerging:
                    Appearance(Mathf.SmoothStep(0f, 1f, phaseTime / EmergeTime));
                    Advance(0.35f);
                    if (phaseTime >= EmergeTime) { phase = Phase.Travelling; phaseTime = 0f; }
                    break;
                case Phase.Travelling:
                    float remaining = pathLength - travelled;
                    Advance(Mathf.Clamp(remaining / ArrivalSlowdown, 0.25f, 1f));
                    if (travelled >= pathLength - 0.001f)
                    {
                        Disperse(wisp.position);
                        Appearance(0f); // the trail left behind fades out on its own
                        phase = Phase.Resting; phaseTime = 0f;
                    }
                    break;
                case Phase.Resting:
                    // Wait until the old trail has faded, so the next run never appears to jump back.
                    if (phaseTime >= pauseAtEnd + 1.0f) StartRun();
                    break;
            }
        }

        private void Advance(float factor)
        {
            travelled = Mathf.Min(pathLength, travelled + Mathf.Min(speed, MaxCruise) * factor * Time.deltaTime);
            wisp.position = Sample(travelled);
        }

        private void Appearance(float k)
        {
            if (core != null) core.localScale = coreScale * k;
            if (wispLight != null) wispLight.intensity = wispLightIntensity * k;
        }

        private void StartRun()
        {
            BuildPath();
            travelled = 0f; phaseTime = 0f;
            phase = Phase.Emerging;
            wisp.position = samples[0];
            Appearance(0f);
            if (trail != null) trail.Clear(); // nothing is left alive after the rest, so this is never visible
            wisp.gameObject.SetActive(true);
            if (trail != null) trail.Play();
        }

        /// <summary>
        /// Start beside the gem (slightly ahead of the player), then the authored waypoints from the nearest
        /// onward (they hug the walkway centre and pass through the gate), ending over the socket.
        /// </summary>
        private void BuildPath()
        {
            var points = new List<Vector3>();
            Vector3 start = origin != null ? origin.position + Vector3.up * StartLift : waypoints[0].position;
            points.Add(start);
            int nearest = 0; float best = float.MaxValue;
            Vector3 flatStart = new Vector3(start.x, 0f, start.z);
            for (int i = 0; i < waypoints.Length; i++)
            {
                Vector3 p = waypoints[i].position;
                float d = (new Vector3(p.x, 0f, p.z) - flatStart).sqrMagnitude;
                if (d < best) { best = d; nearest = i; }
            }
            Vector3 end = Destination;
            for (int i = Mathf.Min(nearest + 1, waypoints.Length - 1); i < waypoints.Length; i++)
            {
                Vector3 p = waypoints[i].position;
                // The socket replaces the final approach point when they nearly coincide.
                if (i == waypoints.Length - 1 && (p - end).magnitude < 0.6f) continue;
                if ((p - points[points.Count - 1]).magnitude > 0.25f) points.Add(p);
            }
            points.Add(end);

            samples.Clear(); lengths.Clear();
            samples.Add(points[0]); lengths.Add(0f);
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector3 p0 = i > 0 ? points[i - 1] : points[i] * 2f - points[i + 1];
                Vector3 p3 = i + 2 < points.Count ? points[i + 2] : points[i + 1] * 2f - points[i];
                int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(points[i], points[i + 1]) / 0.12f), 4, 60);
                for (int s = 1; s <= steps; s++)
                {
                    Vector3 p = Centripetal(p0, points[i], points[i + 1], p3, s / (float)steps);
                    lengths.Add(lengths[lengths.Count - 1] + Vector3.Distance(samples[samples.Count - 1], p));
                    samples.Add(p);
                }
            }
            pathLength = lengths[lengths.Count - 1];
        }

        /// <summary>Centripetal Catmull-Rom (alpha 0.5): passes through every point without loops or overshoot cusps.</summary>
        private static Vector3 Centripetal(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t0 = 0f;
            float t1 = t0 + Mathf.Max(1e-4f, Mathf.Sqrt(Vector3.Distance(p0, p1)));
            float t2 = t1 + Mathf.Max(1e-4f, Mathf.Sqrt(Vector3.Distance(p1, p2)));
            float t3 = t2 + Mathf.Max(1e-4f, Mathf.Sqrt(Vector3.Distance(p2, p3)));
            float u = Mathf.Lerp(t1, t2, t);
            Vector3 a1 = (t1 - u) / (t1 - t0) * p0 + (u - t0) / (t1 - t0) * p1;
            Vector3 a2 = (t2 - u) / (t2 - t1) * p1 + (u - t1) / (t2 - t1) * p2;
            Vector3 a3 = (t3 - u) / (t3 - t2) * p2 + (u - t2) / (t3 - t2) * p3;
            Vector3 b1 = (t2 - u) / (t2 - t0) * a1 + (u - t0) / (t2 - t0) * a2;
            Vector3 b2 = (t3 - u) / (t3 - t1) * a2 + (u - t1) / (t3 - t1) * a3;
            return (t2 - u) / (t2 - t1) * b1 + (u - t1) / (t2 - t1) * b2;
        }

        private Vector3 Sample(float distance)
        {
            for (int i = 1; i < samples.Count; i++)
            {
                if (distance > lengths[i]) continue;
                float segment = lengths[i] - lengths[i - 1];
                return Vector3.Lerp(samples[i - 1], samples[i], segment > 0f ? (distance - lengths[i - 1]) / segment : 1f);
            }
            return samples[samples.Count - 1];
        }

        private void Disperse(Vector3 at)
        {
            if (trail != null) trail.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            if (disperse == null) return;
            disperse.transform.position = at;
            disperse.Play();
        }

        private void UpdatePlacementGlow()
        {
            glowWeight = Mathf.MoveTowards(glowWeight, IsGuiding ? 1f : 0f, Time.deltaTime / 0.8f);
            glowLight.enabled = glowWeight > 0.001f;
            glowLight.transform.position = Destination + Vector3.up * 0.05f;
            glowLight.intensity = glowWeight * (0.55f + 0.15f * Mathf.Sin(Time.time * 2.2f));
            if (glowMotes == null) return;
            glowMotes.transform.position = Destination;
            if (IsGuiding && !glowMotes.isEmitting) glowMotes.Play();
            else if (!IsGuiding && glowMotes.isEmitting) glowMotes.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        private ParticleSystem MakeDispersal(ParticleSystem template)
        {
            var system = Instantiate(template, transform);
            system.name = "Wisp dispersal";
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = false; main.playOnAwake = false; main.duration = 0.2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.75f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
            main.gravityModifier = 0f;
            var emission = system.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 38) });
            var shape = system.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.06f;
            var limit = system.limitVelocityOverLifetime; limit.enabled = true; limit.drag = 1.6f;
            Fade(system);
            return system;
        }

        private ParticleSystem MakeGlowMotes(ParticleSystem template)
        {
            var system = Instantiate(template, transform);
            system.name = "Placement motes";
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
            var emission = system.emission; emission.rateOverTime = 7f;
            var shape = system.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.28f;
            Fade(system);
            return system;
        }

        /// <summary>Particles grow faint and small before they die, so nothing pops out.</summary>
        private static void Fade(ParticleSystem system)
        {
            var colour = system.colorOverLifetime; colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.92f, 0.7f), 0f), new GradientColorKey(new Color(0.95f, 0.66f, 0.5f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.12f), new GradientAlphaKey(0f, 1f) });
            colour.color = gradient;
            var size = system.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
        }

        private void OnDrawGizmosSelected()
        {
            if (waypoints == null) return;
            Gizmos.color = new Color(1f, 0.7f, 0.4f);
            for (int i = 1; i < waypoints.Length; i++)
                if (waypoints[i - 1] != null && waypoints[i] != null) Gizmos.DrawLine(waypoints[i - 1].position, waypoints[i].position);
        }
    }
}
