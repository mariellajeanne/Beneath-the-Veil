using System.Collections.Generic;
using BeneathTheVeil.Environment;
using UnityEngine;
using UnityEngine.Playables;

namespace BeneathTheVeil.Presentation
{
    /// <summary>
    /// The final activation artifact. Initial particle contact schedules the original rock recordings;
    /// their analyzed transients open discrete, distributed fractures before the shell bursts.
    /// Timeline alone moves the shared lift. Additive camera inertia/turbulence, crystal hover/spin,
    /// and a sparse native energy field reinforce the ascent without moving the stand independently.
    /// Geometry and particles are obscured spatially by the mist; the original mystical hum continues
    /// through full white-out, then fades before normal/skip cleanup restores the dormant presentation.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class TowersHeart : MonoBehaviour
    {
        // ---------- look ----------
        public const float HeartHeight = .56f, ShellInner = .9f, CoreRest = .88f, HaloScale = 1.42f;
        private const int SeedCount = 18, Detail = 2; // low-poly: a level-2 icosphere (320 facets) shaped into a heart
        public const float SpinBase = 32f;
        public static float SpinPerMetre => RecordedFractureScore.Current!=null ? RecordedFractureScore.Current.SpinDistanceGain : 58.73f;
        private static float SpinTop => RecordedFractureScore.Current!=null ? SpinBase+SpinPerMetre*RecordedFractureScore.Current.originalLiftTopSpeed : 920;
        /// <summary>Pedestal stone texture tiles per metre on the Heart (matches the pedestal's texel size).</summary>
        public const float StoneTilesPerMetre = 1.25f;

        private FinalChamber chamber;
        private PlayableDirector director;
        private Transform platform, lift, cameraTransform, root, core, halo, flash, fragmentRoot, rayRoot;
        private GameObject cameraObject;
        private Light heartLight, platformLight;
        private float platformLightBase;
        private Material stone, coreMaterial, haloMaterial, flashMaterial, rayMaterial, dustMaterial, energyMaterial, energyTrailMaterial;
        private ParticleSystem sparks, motes, aura, foundationRocks, foundationDust, shaftRocks, shaftDust, edgeDust;
        private ParticleSystem[] streams = new ParticleSystem[0], platformParticles = new ParticleSystem[0];
        private Matrix4x4 restInPlatform;
        private Vector3 restLocal, liftBase, lastLiftApplied, cameraPosBase, lastCameraPosApplied;
        private Quaternion restRotation, cameraBase, lastCameraApplied;
        private Vector3 platformRestLocal;
        private float ascentInertia, previousLiftVelocity;
        public Vector3 AscentCameraOffset { get; private set; }
        public float AscentCameraAngle { get; private set; }
        public int IncomingParticles { get {int count=0;foreach(var stream in streams)count+=stream.particleCount;return count;} }
        public int AuraParticles => aura!=null ? aura.particleCount : 0;
        public float HumEnvelope { get; private set; }
        public float BrightCoverageTime { get; private set; }=-1;
        public double FullWhiteDsp {get;private set;}=-1;
        public float HumFadeEnd => BrightCoverageTime<0 ? float.PositiveInfinity : BrightCoverageTime+AscentTiming.HumHold+AscentTiming.HumFade;
        public int CirclingParticles {get{int count=0;foreach(var stream in arrivalStreams)count+=stream.OrbitCount;return count;}}
        public int ReleasedOrbitParticles {get{int count=0;foreach(var stream in arrivalStreams)count+=stream.ReleasedParticles;return count;}}
        public float CirclingSpeed {get;private set;}
        private ParticleAttractor ascentOrbit;
        private bool liftTouched, cameraTouched, wasActive;
        private float lastTime = -1, lastLiftY, liftVelocity, startLiftY, discRadius = 1.6f, ceilingY = float.NaN;

        private struct Fragment
        {
            public Transform transform; public Renderer renderer; public MaterialPropertyBlock block;
            public Vector3 pivot, direction, axis; public float speed, spin, dissolveAt;
        }
        private readonly List<Fragment> fragments = new List<Fragment>();

        /// <summary>A fracture: a crack that starts at a moment and grows along its own path.</summary>
        public struct Fracture { public float start, end, weight; public bool branch, climax; public int startVertex; }
        private readonly List<Fracture> fractures = new List<Fracture>();
        private struct Ray { public Transform transform; public MaterialPropertyBlock block; public Renderer renderer; public float appear, length, width, brightness; public Color colour; }
        private readonly List<Ray> rays = new List<Ray>();
        private struct Jolt { public float time, strength; }
        private readonly List<Jolt> jolts = new List<Jolt>();

        /// <summary>Materials the light consumes (pedestal and platform), with their originals for restoring.</summary>
        private readonly List<(Renderer renderer, Material[] original, Material[] consume)> consumed = new List<(Renderer, Material[], Material[])>();
        private bool consumeApplied;
        private float consumeLight = -1;

        private static readonly int CrackTimeId = Shader.PropertyToID("_CrackTime"), PressureId = Shader.PropertyToID("_Pressure"), GlowId = Shader.PropertyToID("_Glow"),
            DissolveId = Shader.PropertyToID("_Dissolve"), ConsumeId = Shader.PropertyToID("_Consume"), IntensityId = Shader.PropertyToID("_Intensity"),
            MaxBrightId = Shader.PropertyToID("_MaxBright"), StrengthId = Shader.PropertyToID("_Strength"), SwirlId = Shader.PropertyToID("_Swirl"),
            FadeId = Shader.PropertyToID("_Fade"), SaturationId = Shader.PropertyToID("_Saturation"), ColorId = Shader.PropertyToID("_Color");

        // ---------- state, for checks ----------
        /// <summary>True while the ascent cinematic drives the Heart.</summary>
        public bool Active { get; private set; }
        public float Charge { get; private set; }
        /// <summary>Share of the fracture network grown so far (0–1).</summary>
        public float CrackGrowth { get; private set; }
        /// <summary>Inner pressure (0–1): widens and brightens the cracks.</summary>
        public float Pressure { get; private set; }
        /// <summary>Earthquake / trembling envelope (0–1).</summary>
        public float Tremble { get; private set; }
        public float StoneShakeAmplitude { get; private set; }
        public Vector3 StoneShakeOffset { get; private set; }
        public bool ShellBurst { get; private set; }
        public int FragmentCount => fragments.Count;
        public int VisibleFragments { get; private set; }
        public IReadOnlyList<Fracture> Fractures => fractures;
        /// <summary>Fractures that have begun by now.</summary>
        public int ActiveFractures { get; private set; }
        public int RayCount => rays.Count;
        public int VisibleRays { get; private set; }
        /// <summary>Crack sound effects played so far (when played through).</summary>
        public int CrackSounds { get; private set; }
        public float SpinSpeed { get; private set; }
        public float SpinAngle { get; private set; }
        public float SpinNormalised => Mathf.Clamp01((SpinSpeed - SpinBase) / (SpinTop - SpinBase));
        /// <summary>0 untouched … 1 fully consumed by the light (Heart, pedestal and platform).</summary>
        public float Consumed { get; private set; }
        /// <summary>The ceiling above Floor 01 (world height) that triggers the disappearance.</summary>
        public float CeilingHeight => ceilingY;
        public const float FogFeather = .8f;
        public static float FogAtHeight(float worldY, float fogHeight) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(fogHeight, fogHeight + FogFeather, worldY));
        /// <summary>The cinematic camera's view shake (degrees) and offset (metres) this frame.</summary>
        public float ShakeAngle { get; private set; }
        public float ShakeOffset { get; private set; }
        public float RumbleLevel => rumble != null ? rumble.Level : 0;
        public float GrindLevel => 0;
        public float HumLevel => hum != null ? hum.Level : 0;
        public float HumPitch => humSource != null ? humSource.pitch : 0;
        public float HumSwirlRate => hum != null ? hum.SwirlRate : 0;
        public int Bursts { get; private set; }
        public int BreakFrees { get; private set; }
        public Transform Root => root;
        public Material StoneMaterial => stone;
        public Material CoreMaterial => coreMaterial;
        public Renderer PedestalRenderer { get; private set; }
        public Renderer DiscRenderer { get; private set; }
        public int DebrisParticles => (foundationRocks != null ? foundationRocks.particleCount : 0) + (shaftRocks != null ? shaftRocks.particleCount : 0);
        public int DustParticles => (foundationDust != null ? foundationDust.particleCount : 0) + (shaftDust != null ? shaftDust.particleCount : 0) + (edgeDust != null ? edgeDust.particleCount : 0);
        public Vector3 FragmentOffset(int i) => fragments[i].transform.position - FragmentRest(fragments[i]);
        public float FragmentDissolve(int i) { fragments[i].renderer.GetPropertyBlock(fragments[i].block); return fragments[i].block.GetFloat(DissolveId); }

        private void Start()
        {
            chamber = GetComponent<FinalChamber>();
            director = chamber != null ? chamber.AscentDirector : null;
            platform = transform.Find("AscensionPlatform");
            lift = platform != null ? platform.Find("Lift") : null;
            var activator = lift != null ? lift.Find("Activator") : null;
            var orb = activator != null ? activator.Find("Orb") : null;
            cameraTransform = lift != null ? lift.Find("CameraRig/CinematicCamera") : null;
            cameraObject = cameraTransform != null ? cameraTransform.gameObject : null;
            if (activator == null || lift == null) { enabled = false; return; }
            if (cameraTransform != null) { cameraPosBase = cameraTransform.localPosition; cameraBase = cameraTransform.localRotation; }
            if (orb != null) orb.gameObject.SetActive(false); // the Tower's Heart replaces the crystal orb

            // Seat the Heart's tip in the top of its pedestal, as if carved from it.
            var pedestal = activator.Find("Pedestal");
            PedestalRenderer = pedestal != null ? pedestal.GetComponent<MeshRenderer>() : null;
            var disc = lift.Find("Disc");
            DiscRenderer = disc != null ? disc.GetComponent<MeshRenderer>() : null;
            if (DiscRenderer != null) discRadius = Mathf.Max(DiscRenderer.bounds.extents.x, DiscRenderer.bounds.extents.z);
            float pedestalTop = PedestalRenderer != null ? PedestalRenderer.bounds.max.y : activator.TransformPoint(new Vector3(0, .98f, 0)).y;
            root = new GameObject("Tower's Heart").transform;
            root.SetParent(activator, false);
            root.position = new Vector3(activator.position.x, pedestalTop + HeartHeight * .5f - .035f, activator.position.z);
            restLocal = root.localPosition; restRotation = root.localRotation;
            root.localScale = Vector3.one * HeartHeight;
            restInPlatform = platform.worldToLocalMatrix * root.localToWorldMatrix;
            var glow = lift.Find("PlatformGlow");
            if (glow != null)
            {
                platformLight = glow.GetComponentInChildren<Light>(true); if (platformLight != null) platformLightBase = platformLight.intensity;
                platformParticles = glow.GetComponentsInChildren<ParticleSystem>(true);
            }

            recorded=RecordedFractureScore.Current;
            if(recorded==null || recorded.cracking==null || recorded.breaking==null){Debug.LogError("Missing analyzed restoration recordings/score.");enabled=false;return;}
            platformRestLocal=platform.localPosition;
            var streamRoot=transform.Find("EnergyStreams");
            arrivalStreams=streamRoot.GetComponentsInChildren<ParticleAttractor>(true);
            foreach(var stream in arrivalStreams){stream.Target=root;stream.OrbitAtTarget=true;}
            PrepareHeart();
            BuildMaterials(PedestalRenderer != null ? PedestalRenderer.sharedMaterial : null);
            BuildFractures();
            BuildMeshes();
            BuildRays();
            BuildEffects();
            BuildDebris();
            BuildConsumption();
            BuildAudio();
            FindCeiling();
            ApplyDormant();
        }

        // =====================================================================================================
        // Geometry: a low-poly heart (flat facets) and its stone shell, cut into pieces along the fracture seams
        // =====================================================================================================

        private static Mesh heartMesh, haloMesh, sphereMesh, rayMesh, rockMesh;
        private static List<Vector3> dirs; private static List<int> tris; private static float[] radii; private static Vector3 heartCentre; private static float heartScale;
        private static Vector3[] seeds; private static int[] owner;
        private static Dictionary<long, List<int>> edgeFaces;

        /// <summary>Classic implicit heart (y up, lobes on top, tip below); negative inside.</summary>
        private static float HeartField(Vector3 p)
        {
            float x2 = p.x * p.x, y3 = p.y * p.y * p.y, z2 = p.z * p.z;
            float a = x2 + 2.25f * z2 + p.y * p.y - 1f;
            return a * a * a - x2 * y3 - .1125f * z2 * y3;
        }

        private static float HeartRadius(Vector3 d)
        {
            float step = .02f, t = step;
            while (t < 2f && HeartField(d * t) < 0) t += step;
            float lo = t - step, hi = t;
            for (int i = 0; i < 14; i++) { float m = (lo + hi) * .5f; if (HeartField(d * m) < 0) lo = m; else hi = m; }
            return (lo + hi) * .5f;
        }

        private static void Icosphere(int level, out List<Vector3> v, out List<int> f)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            v = new List<Vector3> { new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0), new Vector3(0, -1, t), new Vector3(0, 1, t),
                new Vector3(0, -1, -t), new Vector3(0, 1, -t), new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1) };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            f = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            for (int l = 0; l < level; l++)
            {
                var cache = new Dictionary<long, int>(); var next = new List<int>(f.Count * 4);
                var vv = v;
                int Mid(int a, int b)
                {
                    long key = Key(a, b);
                    if (cache.TryGetValue(key, out int m)) return m;
                    vv.Add(((vv[a] + vv[b]) * .5f).normalized); cache[key] = vv.Count - 1; return vv.Count - 1;
                }
                for (int i = 0; i < f.Count; i += 3)
                {
                    int a = f[i], b = f[i + 1], c = f[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                f = next;
            }
            for (int i = 0; i < f.Count; i += 3)
            {
                Vector3 a = v[f[i]], b = v[f[i + 1]], c = v[f[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0) { int s = f[i + 1]; f[i + 1] = f[i + 2]; f[i + 2] = s; }
            }
        }

        private static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        /// <summary>A flat-shaded mesh (every facet its own vertices and normal) with barycentrics in uv3.</summary>
        private static Mesh Faceted(string name, List<Vector3> positions, List<int> triangles)
        {
            var p = new List<Vector3>(); var bary = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < triangles.Count; i += 3)
            {
                for (int k = 0; k < 3; k++) { p.Add(positions[triangles[i + k]]); bary.Add(k == 0 ? Vector3.right : k == 1 ? Vector3.up : Vector3.forward); t.Add(p.Count - 1); }
            }
            var mesh = new Mesh { name = name }; mesh.SetVertices(p); mesh.SetUVs(3, bary); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static void PrepareHeart()
        {
            if (heartMesh != null) return;
            Icosphere(Detail, out dirs, out tris);
            radii = new float[dirs.Count];
            Vector3 min = Vector3.one * 9, max = -Vector3.one * 9;
            for (int i = 0; i < dirs.Count; i++) { radii[i] = HeartRadius(dirs[i]); Vector3 p = dirs[i] * radii[i]; min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            heartCentre = (min + max) * .5f; heartScale = 1f / (max.y - min.y); // one unit high, centred
            var positions = new List<Vector3>();
            for (int i = 0; i < dirs.Count; i++) positions.Add((dirs[i] * radii[i] - heartCentre) * heartScale);
            heartMesh = Faceted("Tower's Heart (faceted)", positions, tris);
            // The glow around it is a smooth, finer copy (a soft volume, not a facet pattern).
            Icosphere(3, out var hv, out var ht);
            var hp = new List<Vector3>(); foreach (var d in hv) hp.Add((d * HeartRadius(d) - heartCentre) * heartScale);
            haloMesh = new Mesh { name = "Tower's Heart glow" }; haloMesh.SetVertices(hp); haloMesh.SetTriangles(ht, 0); haloMesh.RecalculateNormals();
            Icosphere(2, out var sv, out var st);
            sphereMesh = new Mesh { name = "Heart flash" }; sphereMesh.SetVertices(sv); sphereMesh.SetTriangles(st, 0); sphereMesh.RecalculateNormals();
            // A low-poly pebble for the debris (a jittered icosahedron, flat-shaded).
            Icosphere(0, out var rv, out var rt); var rr = new System.Random(193);
            for (int i = 0; i < rv.Count; i++) rv[i] = Vector3.Scale(rv[i], new Vector3(1f, .7f, .85f)) * (.8f + .4f * (float)rr.NextDouble()) * .5f;
            rockMesh = Faceted("Heart debris pebble", rv, rt);
            // A ray: two crossed quads, base at the origin, pointing up +Y (u across, v along).
            var ray = new Mesh { name = "Heart light ray" };
            ray.SetVertices(new List<Vector3> { new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0), new Vector3(.5f, 1, 0), new Vector3(-.5f, 1, 0), new Vector3(0, 0, -.5f), new Vector3(0, 0, .5f), new Vector3(0, 1, .5f), new Vector3(0, 1, -.5f) });
            ray.SetNormals(new List<Vector3> { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward, Vector3.right, Vector3.right, Vector3.right, Vector3.right });
            ray.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            ray.SetTriangles(new[] { 0, 2, 1, 0, 3, 2, 4, 6, 5, 4, 7, 6 }, 0); ray.bounds = new Bounds(new Vector3(0, .5f, 0), Vector3.one * 1.2f);
            rayMesh = ray;
            // Shell pieces: well-spread, slightly irregular seed directions; every facet belongs to its nearest seed.
            var random = new System.Random(186); seeds = new Vector3[SeedCount];
            for (int i = 0; i < SeedCount; i++)
            {
                float y = 1 - 2 * (i + .5f) / SeedCount, r = Mathf.Sqrt(1 - y * y), a = i * 2.39996f;
                Vector3 d = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                d += new Vector3((float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f) * .35f;
                seeds[i] = d.normalized;
            }
            owner = new int[tris.Count / 3];
            edgeFaces = new Dictionary<long, List<int>>();
            for (int t = 0; t < owner.Length; t++)
            {
                Vector3 c = (dirs[tris[t * 3]] + dirs[tris[t * 3 + 1]] + dirs[tris[t * 3 + 2]]).normalized;
                int best = 0; float bestDot = -2;
                for (int s = 0; s < SeedCount; s++) { float d = Vector3.Dot(c, seeds[s]); if (d > bestDot) { bestDot = d; best = s; } }
                owner[t] = best;
                for (int k = 0; k < 3; k++)
                {
                    long key = Key(tris[t * 3 + k], tris[t * 3 + (k + 1) % 3]);
                    if (!edgeFaces.TryGetValue(key, out var list)) edgeFaces[key] = list = new List<int>();
                    list.Add(t);
                }
            }
        }

        private static Vector3 ShellPoint(int index, float k) => (dirs[index] * radii[index] * k - heartCentre) * heartScale;
        private static bool IsSeam(long key) => edgeFaces.TryGetValue(key, out var f) && f.Count == 2 && owner[f[0]] != owner[f[1]];

        // =====================================================================================================
        // Fracture network: organic, staggered, accelerating, branching cracks
        // =====================================================================================================

        private struct EdgeCrack { public float start, end, weight; public int from; }
        private readonly Dictionary<long, EdgeCrack> edgeCracks = new Dictionary<long, EdgeCrack>();
        private Dictionary<int, List<int>> neighbours;

        private void BuildFractures()
        {
            fractures.Clear(); edgeCracks.Clear(); jolts.Clear();
            neighbours = new Dictionary<int, List<int>>();
            foreach (var key in edgeFaces.Keys)
            {
                int a = (int)(key >> 32), b = (int)(key & 0xffffffff);
                if (!neighbours.TryGetValue(a, out var la)) neighbours[a] = la = new List<int>(); la.Add(b);
                if (!neighbours.TryGetValue(b, out var lb)) neighbours[b] = lb = new List<int>(); lb.Add(a);
            }
            var rng = new System.Random(208);

            // The first crack opens on the side the camera sees (the Heart faces the cinematic camera along -Z).
            Vector3 front = new Vector3(.25f, .35f, -1f).normalized;
            int first = 0; float bestFront = -9;
            for (int v = 0; v < dirs.Count; v++) { float d = Vector3.Dot(dirs[v], front); bool seamVertex = false; foreach (int n in neighbours[v]) if (IsSeam(Key(v, n))) seamVertex = true; if (seamVertex && d > bestFront) { bestFront = d; first = v; } }

            int previous=first;
            foreach(var cue in recorded.events)
            {
                float intensity=Mathf.Clamp01(cue.intensity*recorded.intensityMultiplier);
                int vertex=cue.time==recorded.events[0].time ? first : PickStart(rng,previous,intensity<.4f);
                Grow(vertex,AscentTiming.FractureStart+cue.time+recorded.visualEventOffset,1,
                    Mathf.Lerp(.14f,1.35f,intensity),Mathf.Lerp(.45f,1.4f,intensity),intensity<.45f,false,rng);
                if(intensity>.55f) Grow(PickStart(rng,vertex,false),AscentTiming.FractureStart+cue.time+recorded.visualEventOffset,1,
                    Mathf.Lerp(.3f,.7f,intensity),Mathf.Lerp(.65f,1.1f,intensity),false,false,rng);
                previous=vertex;
            }
            // The supplied blast's smaller preparatory impact at B+0.480 precedes its dominant attack.
            Grow(PickStart(rng,previous,true),AscentTiming.FractureStart+recorded.breakingPlaybackOffset+.48f,1,.45f,1.1f,false,true,rng);
            fractures.Sort((a, b) => a.start.CompareTo(b.start));
            // Deep fractures shake the stone (felt as jolts in the earthquake), then the burst and the break-free.
            // Early fracture hits never inject isolated camera jolts. Continuous rumble owns the buildup.
            jolts.Add(new Jolt { time = AscentTiming.Burst, strength = 1.1f });
            jolts.Add(new Jolt { time = AscentTiming.LiftStart, strength = 1.5f });
        }

        private int PickStart(System.Random rng, int near, bool close)
        {
            int best=near;float bestScore=float.NegativeInfinity;
            foreach(var pair in neighbours)
            {
                int v=pair.Key;bool fresh=false;
                foreach(int n in pair.Value)if(!edgeCracks.ContainsKey(Key(v,n)))fresh=true;
                if(!fresh)continue;
                Vector3 point=ShellPoint(v,1);
                float nearest=2;
                foreach(var edge in edgeCracks)
                    nearest=Mathf.Min(nearest,Vector3.Distance(point,ShellPoint((int)(edge.Key>>32),1)),Vector3.Distance(point,ShellPoint((int)(edge.Key&0xffffffff),1)));
                float visible=dirs[v].z<-.08f ? .55f : 0;
                float score=nearest*(close?.35f:3.5f)+visible+(float)rng.NextDouble()*.12f;
                if(close)score+=Vector3.Dot(dirs[v],dirs[near])*1.1f;
                // Strong impacts fill the largest projected gaps; weaker ones connect nearby existing paths.
                if(score>bestScore){bestScore=score;best=v;}
            }
            return best;
        }

        public float[] VisibleFractureCoverage(float time)
        {
            var total=new int[7];var cracked=new int[7];
            for(int face=0;face<tris.Count/3;face++)
            {
                int a=tris[face*3],b=tris[face*3+1],c=tris[face*3+2];
                if(dirs[a].z+dirs[b].z+dirs[c].z>=-.2f)continue;
                Vector3 centre=(ShellPoint(a,1)+ShellPoint(b,1)+ShellPoint(c,1))/3;
                int region=centre.y<-.25f?6:centre.y>.12f?(centre.x<-.12f?0:centre.x>.12f?2:1):(centre.x<-.12f?3:centre.x>.12f?5:4);
                total[region]++;
                bool Open(int x,int y)=>edgeCracks.TryGetValue(Key(x,y),out var edge)&&edge.start<=time;
                if(Open(a,b)||Open(b,c)||Open(c,a))cracked[region]++;
            }
            var result=new float[7];for(int i=0;i<7;i++)result[i]=total[i]>0?(float)cracked[i]/total[i]:1;
            return result;
        }

        private static void Shuffle<T>(List<T> list, System.Random rng) { for (int i = list.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var s = list[i]; list[i] = list[j]; list[j] = s; } }

        /// <summary>Grows one fracture as a jagged walk over the surface edges (preferring seams and keeping a general
        /// heading, but wandering), then spawns smaller branches from it.</summary>
        private void Grow(int startVertex, float start, float speed, float maxLength, float weight, bool branch, bool climax, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            int at = startVertex; float time = start, length = 0;
            int burstLeft = int.MaxValue;
            Vector3 heading = Vector3.zero;
            var path = new List<(int v, float t)> { (at, time) };
            var visited = new HashSet<int> { at };
            while (length < maxLength) // Late recording-tail events may extend cracks on flying shell pieces.
            {
                int best = -1; float bestScore = -99;
                foreach (int n in neighbours[at])
                {
                    if (visited.Contains(n)) continue;
                    long key = Key(at, n);
                    Vector3 step = (ShellPoint(n, 1) - ShellPoint(at, 1)).normalized;
                    float score = (IsSeam(key) ? (branch ? .2f : .55f) : 0) + (heading == Vector3.zero ? 0 : Vector3.Dot(step, heading) * .9f) + R() * 1.1f;
                    if (edgeCracks.ContainsKey(key)) score -= 1.2f; // prefers fresh stone, sometimes joins another crack
                    if (score > bestScore) { bestScore = score; best = n; }
                }
                if (best < 0) break;
                long k = Key(at, best);
                float len = Vector3.Distance(ShellPoint(at, 1), ShellPoint(best, 1));
                // Several edges fracture at once, then hold still. Pauses become shorter under pressure.
                float pressure = Mathf.InverseLerp(AscentTiming.FirstCrack, AscentTiming.Tension, time);
                float dt = 0; // All edges belonging to this measured impact appear in one discrete burst.
                if (!edgeCracks.TryGetValue(k, out var existing) || existing.start > time)
                    edgeCracks[k] = new EdgeCrack { start = time, end = time + .001f, weight = weight, from = at };
                else if (existing.start == time && existing.weight < weight) { existing.weight = weight; edgeCracks[k] = existing; }
                heading = heading == Vector3.zero ? (ShellPoint(best, 1) - ShellPoint(at, 1)).normalized : Vector3.Slerp(heading, (ShellPoint(best, 1) - ShellPoint(at, 1)).normalized, .5f);
                length += len; at = best; visited.Add(at); path.Add((at, time));
                if (--burstLeft <= 0)
                {
                    time += dt; burstLeft = rng.Next(1, climax ? 6 : 5);
                    if (length < maxLength && time < AscentTiming.Tension)
                        fractures.Add(new Fracture { start = time, end = time + .001f, weight = weight, branch = true, climax = climax, startVertex = at });
                }
                if (existing.start > 0 && existing.start < time && R() < .35f) break; // ran into an older crack
            }
            fractures.Add(new Fracture { start = start, end = time, weight = weight, branch = branch, climax = climax, startVertex = startVertex });
            if (branch || path.Count < 3 || weight<1.05f) return;
            // Smaller branches join the larger crack on the same measured transient.
            int count = climax ? (R() < .4f ? 1 : 0) : 1 + (int)(R() * (maxLength > .5f ? 3 : 2));
            for (int b = 0; b < count; b++)
            {
                var (v, t) = path[1 + rng.Next(path.Count - 1)];
                float delay = 0; // Branches share the recording transient; never invent events in quiet intervals.
                if (t + delay > AscentTiming.Burst + 1f) continue; // the tension holds: no new cracks
                Grow(v, t + delay, speed * Mathf.Lerp(.6f, 1.1f, R()), Mathf.Lerp(.08f, .3f, R()), weight * Mathf.Lerp(.35f, .6f, R()), true, climax, rng);
            }
        }

        // =====================================================================================================
        // Materials and meshes
        // =====================================================================================================

        private Material StoneLike(Material source, bool pedestal)
        {
            var m = new Material(Shader.Find("Hidden/BeneathTheVeil/TowersHeartStone")) { name = pedestal ? "Consumed by light" : "Tower's Heart stone" };
            if (source != null)
            {
                if (source.HasProperty("_BaseMap") && source.GetTexture("_BaseMap") != null) m.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
                if (source.HasProperty("_BaseColor")) m.SetColor("_BaseColor", source.GetColor("_BaseColor"));
                if (source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap") != null) m.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
                if (source.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", source.GetFloat("_BumpScale"));
                if (source.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", source.GetFloat("_Smoothness"));
            }
            if (pedestal)
            {
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            m.SetFloat("_Pedestal", pedestal ? 1 : 0);
            m.SetFloat("_TexScale", pedestal ? StoneTilesPerMetre : StoneTilesPerMetre * heartScale * HeartHeight);
            return m;
        }

        private void BuildMaterials(Material pedestalMaterial)
        {
            var veil = FindFirstObjectByType<WisdomArea>(FindObjectsInactive.Include)?.VeilRenderer?.sharedMaterial;
            if (veil != null)
            {
                Shader.SetGlobalColor("_HeartVeilBase", veil.GetColor("_BaseTint"));
                Shader.SetGlobalFloat("_HeartVeilStrength", veil.GetFloat("_IridescenceStrength"));
                Shader.SetGlobalFloat("_HeartVeilScale", veil.GetFloat("_IridescenceScale"));
                Shader.SetGlobalFloat("_HeartVeilSpeed", veil.GetFloat("_SwirlSpeed"));
                Shader.SetGlobalFloat("_HeartVeilBrightness", veil.GetFloat("_Brightness"));
            }
            for (int i = 0; i < Gems.Length; i++) Gems[i] = Palette(i / (float)Gems.Length);
            stone = StoneLike(pedestalMaterial, false);stone.SetFloat("_RecordedFractures",1); // the pedestal's own stone
            coreMaterial = new Material(Shader.Find("Hidden/BeneathTheVeil/TowersHeartCore")) { name = "Tower's Heart crystal" };
            haloMaterial = new Material(Shader.Find("Hidden/BeneathTheVeil/TowersHeartGlow")) { name = "Tower's Heart glow" };
            haloMaterial.SetFloat("_Hollow",0);haloMaterial.SetFloat("_Falloff",2.5f);haloMaterial.SetColor("_Tint",new Color(.48f,.25f,.75f,0));
            flashMaterial = new Material(Shader.Find("Hidden/BeneathTheVeil/TowersHeartGlow")) { name = "Tower's Heart flash" };
            flashMaterial.SetFloat("_Falloff", 1.2f); flashMaterial.SetColor("_Tint", new Color(1, .97f, .9f, .55f));
            rayMaterial = new Material(Shader.Find("Hidden/BeneathTheVeil/TowersHeartRay")) { name = "Tower's Heart light ray" };
            dustMaterial = new Material(Shader.Find("Hidden/BeneathTheVeil/TowersHeartDust")) { name = "Tower's Heart dust" };
            if (pedestalMaterial != null && pedestalMaterial.HasProperty("_BaseColor"))
            {
                Color c = pedestalMaterial.GetColor("_BaseColor"); dustMaterial.SetColor("_Tint", new Color(c.r * .75f, c.g * .75f, c.b * .75f, 1));
            }
        }

        private void BuildMeshes()
        {
            core = Part("Heart core", heartMesh, coreMaterial, Vector3.one * CoreRest);
            halo = Part("Heart glow", sphereMesh, haloMaterial, Vector3.one * HaloScale * .7f);
            flash = Part("Heart burst flash", sphereMesh, flashMaterial, Vector3.one * .3f); flash.gameObject.SetActive(false);

            // The shell is the fragments themselves, assembled: each a thick piece of faceted stone (outer facets,
            // inner facets and broken edges), cut along the seams the fracture network opens.
            fragmentRoot = new GameObject("Tower's Heart shell").transform; fragmentRoot.SetParent(platform, false);
            var random = new System.Random(1860);
            float R() => (float)random.NextDouble();
            for (int s = 0; s < SeedCount; s++)
            {
                var mesh = FragmentMesh(s, out Vector3 pivot);
                if (mesh == null) continue;
                var go = new GameObject("Heart shell piece " + fragments.Count, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(fragmentRoot, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = stone;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Vector3 axis = new Vector3(R() - .5f, R() - .5f, R() - .5f).normalized;
                fragments.Add(new Fragment
                {
                    transform = go.transform, renderer = renderer, block = new MaterialPropertyBlock(), pivot = pivot,
                    direction = (seeds[s] + new Vector3(R() - .5f, R() * .6f, R() - .5f) * .35f).normalized,
                    axis = axis.sqrMagnitude > 0 ? axis : Vector3.up, speed = Mathf.Lerp(2.2f, 4.6f, R()), spin = Mathf.Lerp(140f, 460f, R()), dissolveAt = Mathf.Lerp(.75f, 1.3f, R()),
                });
            }
        }

        private Transform Part(string name, Mesh mesh, Material material, Vector3 scale)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false); go.transform.localScale = scale;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return go.transform;
        }

        private Mesh FragmentMesh(int seed, out Vector3 pivot)
        {
            var mine = new List<int>();
            for (int t = 0; t < owner.Length; t++) if (owner[t] == seed) mine.Add(t);
            pivot = Vector3.zero;
            if (mine.Count == 0) return null;
            var positions = new List<Vector3>(); var heart = new List<Vector3>(); var triangles = new List<int>();
            var edgeDist = new List<Vector3>(); var bary = new List<Vector3>(); var starts = new List<Vector3>(); var ends = new List<Vector3>(); var weights = new List<Vector3>();
            var outerVertices = new HashSet<int>();
            void Add(Vector3 p, Vector3 h, Vector3 e, Vector3 b, Vector3 s, Vector3 f, Vector3 w) { positions.Add(p); heart.Add(h); edgeDist.Add(e); bary.Add(b); starts.Add(s); ends.Add(f); weights.Add(w); triangles.Add(positions.Count - 1); }
            var none = Vector3.zero; var far = Vector3.one; var third = Vector3.one / 3f;
            foreach (int t in mine)
            {
                int[] v = { tris[t * 3], tris[t * 3 + 1], tris[t * 3 + 2] };
                Vector3[] p = { ShellPoint(v[0], 1), ShellPoint(v[1], 1), ShellPoint(v[2], 1) };
                float area2 = Vector3.Cross(p[1] - p[0], p[2] - p[0]).magnitude;
                Vector3 s = Vector3.zero, f = Vector3.zero, w = Vector3.zero, h = Vector3.zero;
                for (int e = 0; e < 3; e++)
                {
                    int a = v[(e + 1) % 3], b = v[(e + 2) % 3];
                    h[e] = area2 / Mathf.Max(1e-5f, Vector3.Distance(p[(e + 1) % 3], p[(e + 2) % 3])); // altitude to edge e
                    if (edgeCracks.TryGetValue(Key(a, b), out var c))
                    {
                        s[e] = c.start; f[e] = c.end; w[e] = c.weight * (c.from == a ? 1 : -1);
                    }
                }
                for (int k = 0; k < 3; k++)
                {
                    outerVertices.Add(v[k]);
                    Vector3 e = Vector3.zero; e[k] = h[k];
                    Vector3 b = Vector3.zero; b[k] = 1;
                    Add(p[k], dirs[v[k]] * radii[v[k]], e, b, s, f, w);
                }
                // Inner facet (reversed), no cracks.
                for (int k = 2; k >= 0; k--) Add(ShellPoint(v[k], ShellInner), dirs[v[k]] * radii[v[k]] * ShellInner, far, third, none, none, none);
            }
            // Broken edges: a wall along every seam of the piece, facing away from it.
            foreach (int t in mine)
            {
                for (int k = 0; k < 3; k++)
                {
                    int a = tris[t * 3 + k], b = tris[t * 3 + (k + 1) % 3];
                    if (!IsSeam(Key(a, b)) && edgeFaces[Key(a, b)].Count == 2) continue;
                    Vector3 pa = ShellPoint(a, 1), pb = ShellPoint(b, 1), qb = ShellPoint(b, ShellInner), qa = ShellPoint(a, ShellInner);
                    Vector3 mid = (dirs[a] + dirs[b]).normalized, outward = mid - seeds[seed] * Vector3.Dot(mid, seeds[seed]);
                    bool forward = Vector3.Dot(Vector3.Cross(pb - pa, qb - pa), outward) >= 0;
                    Vector3[] quad = forward ? new[] { pa, pb, qb, pa, qb, qa } : new[] { pa, qb, pb, pa, qa, qb };
                    foreach (var q in quad) Add(q, (q / heartScale) + heartCentre, far, third, none, none, none);
                }
            }
            foreach (int v in outerVertices) pivot += ShellPoint(v, 1);
            pivot /= outerVertices.Count;
            for (int i = 0; i < positions.Count; i++) positions[i] -= pivot;
            var mesh = new Mesh { name = "Heart shell piece" };
            mesh.SetVertices(positions); mesh.SetUVs(1, heart); mesh.SetUVs(2, edgeDist); mesh.SetUVs(3, bary); mesh.SetUVs(4, starts); mesh.SetUVs(5, ends); mesh.SetUVs(6, weights);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        // =====================================================================================================
        // Rays of light escaping through the cracks
        // =====================================================================================================

        private static readonly Color[] Gems =
        {
            new Color(.62f, .52f, 1f), new Color(.1f, .32f, 1f), new Color(0f, .78f, .78f), new Color(.1f, .92f, .22f), new Color(1f, .55f, .04f), new Color(1f, .06f, .34f),
        };

        private static Color Palette(float t)
        {
            float phase = t * Shader.GetGlobalFloat("_HeartVeilScale");
            float C(float offset) => .5f + .5f * Mathf.Cos(2 * Mathf.PI * (phase + offset));
            var shimmer = new Color(C(0), C(.33f), C(.67f), 1);
            return Color.Lerp(Shader.GetGlobalColor("_HeartVeilBase"), shimmer, Shader.GetGlobalFloat("_HeartVeilStrength")) * Shader.GetGlobalFloat("_HeartVeilBrightness");
        }

        private void BuildRays()
        {
            rayRoot = new GameObject("Heart light rays").transform; rayRoot.SetParent(root, false);
            var rng = new System.Random(197);
            float R() => (float)rng.NextDouble();
            int colour = 0;
            foreach (var f in fractures)
            {
                // Each crack releases its light as it widens: main cracks almost always, branches and climax cracks often.
                if (f.branch && R() > .35f) continue;
                if (f.climax && R() > .5f) continue;
                Vector3 n = dirs[f.startVertex];
                Vector3 tilt = new Vector3(R() - .5f, R() - .5f, R() - .5f) * .35f;
                var go = new GameObject("Heart ray " + rays.Count, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(rayRoot, false);
                go.transform.localPosition = ShellPoint(f.startVertex, 1) * .985f;
                go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (n + tilt).normalized) * Quaternion.Euler(0, R() * 180, 0);
                go.GetComponent<MeshFilter>().sharedMesh = rayMesh;
                var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = rayMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
                float widen = f.branch ? .5f : f.climax ? .15f : Mathf.Lerp(.35f, 1f, R());
                rays.Add(new Ray
                {
                    transform = go.transform, renderer = renderer, block = new MaterialPropertyBlock(), appear = f.start + widen,
                    length = Mathf.Lerp(.55f, 1.45f, R()) * (f.branch ? .6f : 1), width = Mathf.Lerp(.65f, 1.4f, R()) * (f.branch ? .6f : 1),
                    brightness = Mathf.Lerp(.55f, 1.3f, R()) * Mathf.Lerp(.8f, 1.1f, f.weight), colour = Gems[(colour++ + rng.Next(2)) % 6],
                });
                go.SetActive(false);
            }
        }

        // =====================================================================================================
        // Particles: burst, aura, and the earthquake's debris and dust
        // =====================================================================================================

        private void BuildEffects()
        {
            var lightObject = new GameObject("Heart light"); lightObject.transform.SetParent(root, false);
            heartLight = lightObject.AddComponent<Light>(); heartLight.type = LightType.Point; heartLight.range = 5.5f; heartLight.intensity = 0; heartLight.shadows = LightShadows.None;

            Material spark = null, soft = null;
            var burstObject = transform.Find("ConvergenceBurst");
            if (burstObject != null)
            {
                spark = burstObject.GetComponent<ParticleSystemRenderer>()?.sharedMaterial;
                burstObject.position = root.position; // the convergence blooms at the Heart itself
            }
            var streamRoot = transform.Find("EnergyStreams");
            if (streamRoot != null)
            {
                streams = streamRoot.GetComponentsInChildren<ParticleSystem>(true);
                foreach (var attractor in streamRoot.GetComponentsInChildren<ParticleAttractor>(true)) attractor.Target = root; // energy flows into the Heart
                if (streams.Length > 0) soft = streams[0].GetComponent<ParticleSystemRenderer>().sharedMaterial;
            }
            if (spark == null) spark = soft; if (soft == null) soft = spark;
            energyMaterial=new Material(Shader.Find("Hidden/BeneathTheVeil/HeartEnergy")){name="Heart luminous energy"};
            energyTrailMaterial=new Material(energyMaterial){name="Heart tapered energy trails"};energyTrailMaterial.SetFloat("_Trail",1);
            foreach(var stream in streams) RefineIncoming(stream);

            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Gems[0], 0), new GradientColorKey(Gems[1], .2f), new GradientColorKey(Gems[2], .4f), new GradientColorKey(Gems[3], .6f), new GradientColorKey(Gems[4], .8f), new GradientColorKey(Gems[5], 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            var palette = new ParticleSystem.MinMaxGradient(gradient) { mode = ParticleSystemGradientMode.RandomColor };

            sparks = Particles("Heart burst sparks", fragmentRoot, spark, true, palette, s =>
            {
                var main = s.main; main.startLifetime = new ParticleSystem.MinMaxCurve(.9f, 1.9f); main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 7f);
                main.startSize = new ParticleSystem.MinMaxCurve(.025f, .07f); main.gravityModifier = .12f; main.maxParticles = 600;
                var limit = s.limitVelocityOverLifetime; limit.enabled = true; limit.drag = 1.3f; limit.multiplyDragByParticleSize = false; limit.multiplyDragByParticleVelocity = false;
            });
            motes = Particles("Heart burst motes", fragmentRoot, soft, false, palette, s =>
            {
                var main = s.main; main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.8f); main.startSpeed = new ParticleSystem.MinMaxCurve(.8f, 2.4f);
                main.startSize = new ParticleSystem.MinMaxCurve(.05f, .14f); main.gravityModifier = -.04f; main.maxParticles = 300;
                var limit = s.limitVelocityOverLifetime; limit.enabled = true; limit.drag = .9f; limit.multiplyDragByParticleSize = false; limit.multiplyDragByParticleVelocity = false;
            });
            var pastel=new Gradient();
            pastel.SetKeys(new[]{new GradientColorKey(new Color(1,.63f,.83f),0),new GradientColorKey(new Color(.58f,.8f,1),.25f),new GradientColorKey(new Color(.78f,.65f,1),.5f),new GradientColorKey(new Color(1,.9f,.62f),.75f),new GradientColorKey(new Color(.94f,.9f,1),1)},new[]{new GradientAlphaKey(.65f,0),new GradientAlphaKey(.95f,1)});
            var pastelColours=new ParticleSystem.MinMaxGradient(pastel){mode=ParticleSystemGradientMode.RandomColor};
            aura = Particles("Heart aura", lift, energyMaterial, false, pastelColours, s =>
            {
                var main=s.main;main.simulationSpace=ParticleSystemSimulationSpace.Custom;main.customSimulationSpace=s.transform;
                main.startLifetime=new ParticleSystem.MinMaxCurve(2.6f,4.2f);main.startSpeed=0;
                main.startSize=new ParticleSystem.MinMaxCurve(.018f,.052f);main.maxParticles=75;
                var shape=s.shape;shape.enabled=false;
                // The same ring mapping as captured monument energy; custom space follows bobbing without Heart spin.

            });
            ConfigureEnergyRenderer(aura.GetComponent<ParticleSystemRenderer>());
            SmoothHeartParticles(aura);
            aura.GetComponent<ParticleSystemRenderer>().trailMaterial=energyTrailMaterial;
            ConfigureOrbitTrails(aura,.26f,.24f);
            var ascentTrails=aura.trails;ascentTrails.worldSpace=false;
            var ascentEmission=aura.emission;ascentEmission.enabled=false; // Circular spawning owns birth positions as well as subsequent motion.
            ascentOrbit=aura.gameObject.AddComponent<ParticleAttractor>();ascentOrbit.Target=root;ascentOrbit.OrbitAtTarget=true;ascentOrbit.RingOnly=true;ascentOrbit.OrbitSpeed=.9f;
        }

        private void RefineIncoming(ParticleSystem particles)
        {
            SmoothHeartParticles(particles);
            var main=particles.main;main.startSize=new ParticleSystem.MinMaxCurve(.022f,.065f);main.maxParticles=160;
            main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
            var original=main.startColor;main.startColor=new ParticleSystem.MinMaxGradient(original.colorMin,Color.Lerp(original.colorMin,Color.white,.22f));
            var emission=particles.emission;emission.rateOverTime=24;
            var renderer=particles.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=energyMaterial;renderer.trailMaterial=energyTrailMaterial;
            ConfigureEnergyRenderer(renderer);
            ConfigureOrbitTrails(particles,.32f,.22f);
        }

        private static void ConfigureOrbitTrails(ParticleSystem particles,float ratio,float lifetime)
        {
            var trails=particles.trails;trails.enabled=true;trails.ratio=ratio;trails.lifetime=lifetime;trails.minVertexDistance=.004f;
            trails.dieWithParticles=false;trails.inheritParticleColor=true;trails.sizeAffectsWidth=true;
            trails.widthOverTrail=new ParticleSystem.MinMaxCurve(.65f,AnimationCurve.Linear(0,1,1,0));
            var trailFade=new Gradient();trailFade.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(.65f,0),new GradientAlphaKey(0,1)});trails.colorOverTrail=trailFade;
        }

        private static void SmoothHeartParticles(ParticleSystem particles)
        {
            var noise=particles.noise;noise.enabled=false;
            var velocity=particles.velocityOverLifetime;velocity.enabled=false;
            var fade=new Gradient();
            fade.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.1f),new GradientAlphaKey(1,.72f),new GradientAlphaKey(0,1)});
            var colour=particles.colorOverLifetime;colour.enabled=true;colour.color=fade;
            var size=particles.sizeOverLifetime;size.enabled=true;
            size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.85f),new Keyframe(.15f,1),new Keyframe(.72f,1),new Keyframe(1,.65f)));
        }

        private static void ConfigureEnergyRenderer(ParticleSystemRenderer renderer)
        {
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV,ParticleSystemVertexStream.StableRandomX});
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>A particle system that never pops: emission only, and every particle and trail fades out over its life.</summary>
        private static ParticleSystem Particles(string name, Transform parent, Material material, bool trails, ParticleSystem.MinMaxGradient colours, System.Action<ParticleSystem> configure)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.playOnAwake = false; main.loop = true; main.duration = 5; main.startColor = colours;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var emission = ps.emission; emission.enabled = true; emission.rateOverTime = 0;
            var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .12f;
            var fade = new Gradient(); fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .08f), new GradientAlphaKey(.8f, .6f), new GradientAlphaKey(0, 1) });
            var colour = ps.colorOverLifetime; colour.enabled = true; colour.color = fade;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, .25f));
            configure(ps);
            var renderer = go.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = material; renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (trails)
            {
                var trail = ps.trails; trail.enabled = true; trail.ratio = .6f; trail.lifetime = .22f; trail.minVertexDistance = .02f;
                trail.inheritParticleColor = true; trail.dieWithParticles = false; // trails fade out on their own, never vanish
                trail.widthOverTrail = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0));
                var trailFade = new Gradient(); trailFade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(.8f, 0), new GradientAlphaKey(0, 1) });
                trail.colorOverTrail = trailFade;
                renderer.trailMaterial = material;
            }
            ps.Play();
            return ps;
        }

        /// <summary>
        /// debris and dust for the earthquake and liftoff. Stone pebbles (low-poly, in the pedestal's
        /// stone) fall under gravity and settle on the floor; dust billows from the foundation's edge and trickles
        /// from the shaft above. Everything stops emitting in time and lives out its own lifetime (no popping).
        /// </summary>
        private void BuildDebris()
        {
            var stoneMaterial = PedestalRenderer != null ? PedestalRenderer.sharedMaterial : stone;
            var grey = new ParticleSystem.MinMaxGradient(new Color(.85f, .82f, .9f, 1), new Color(1, 1, 1, 1));
            ParticleSystem Rocks(string name, Transform parent, float sizeMin, float sizeMax)
            {
                var ps = Particles(name, parent, stoneMaterial, false, grey, s =>
                {
                    var main = s.main; main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.6f); main.startSpeed = new ParticleSystem.MinMaxCurve(.3f, 1.6f);
                    main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax); main.gravityModifier = 1f; main.maxParticles = 400;
                    main.startRotation3D = true; main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                    var spin = s.rotationOverLifetime; spin.enabled = true; spin.separateAxes = true; spin.x = spin.y = spin.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
                    var size = s.sizeOverLifetime; size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 1), new Keyframe(.8f, 1), new Keyframe(1, 0)));
                    var colour = s.colorOverLifetime; colour.enabled = false;
                });
                var r = ps.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = rockMesh; r.alignment = ParticleSystemRenderSpace.World;
                return ps;
            }
            ParticleSystem Dust(string name, Transform parent, float sizeMin, float sizeMax, float lifeMin, float lifeMax)
            {
                var ps = Particles(name, parent, dustMaterial, false, new ParticleSystem.MinMaxGradient(new Color(1, 1, 1, .55f), new Color(.85f, .82f, .9f, .4f)), s =>
                {
                    var main = s.main; main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax); main.startSpeed = new ParticleSystem.MinMaxCurve(.15f, .7f);
                    main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax); main.gravityModifier = -.01f; main.maxParticles = 300;
                    main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                    var size = s.sizeOverLifetime; size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .45f), new Keyframe(1, 1.6f)));
                    var limit = s.limitVelocityOverLifetime; limit.enabled = true; limit.drag = .8f; limit.multiplyDragByParticleSize = false; limit.multiplyDragByParticleVelocity = false;
                    var colour = s.colorOverLifetime; var fade = new Gradient();
                    fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(.6f, .6f), new GradientAlphaKey(0, 1) });
                    colour.color = fade;
                    var custom = s.customData; // a per-puff noise seed (uv.z in the dust shader)
                    var streams = new List<ParticleSystemVertexStream> { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV, ParticleSystemVertexStream.StableRandomX };
                    s.GetComponent<ParticleSystemRenderer>().SetActiveVertexStreams(streams);
                });
                return ps;
            }
            // The foundation: a ring at floor level where the platform separates (stays behind as the lift rises).
            var foundation = new GameObject("Liftoff debris").transform; foundation.SetParent(platform, false);
            foundationRocks = Rocks("Foundation pebbles", foundation, .025f, .09f);
            var fs = foundationRocks.shape; fs.shapeType = ParticleSystemShapeType.Circle; fs.radius = discRadius; fs.radiusThickness = .08f; fs.rotation = new Vector3(-90, 0, 0);
            var collision = foundationRocks.collision; collision.enabled = true; collision.type = ParticleSystemCollisionType.Planes; collision.SetPlane(0, platform);
            collision.dampen = .55f; collision.bounce = .2f; collision.lifetimeLoss = 0; collision.radiusScale = .5f;
            foundationDust = Dust("Foundation dust", foundation, .5f, 1.6f, 2.8f, 4.8f);
            var ds = foundationDust.shape; ds.shapeType = ParticleSystemShapeType.Circle; ds.radius = discRadius + .1f; ds.radiusThickness = .1f; ds.rotation = new Vector3(-90, 0, 0);
            // The platform's edge: dust and grit shaken from the seam as it strains and lifts (falls behind it).
            edgeDust = Dust("Platform edge dust", lift, .25f, .8f, 1.6f, 3f);
            var es = edgeDust.shape; es.shapeType = ParticleSystemShapeType.Circle; es.radius = discRadius; es.radiusThickness = .05f; es.rotation = new Vector3(-90, 0, 0);
            // The shaft: pebbles and dust trickling from the stonework just above the rising platform.
            var shaft = new GameObject("Shaft debris").transform; shaft.SetParent(lift, false); shaft.localPosition = new Vector3(0, 5.5f, 0);
            shaftRocks = Rocks("Shaft pebbles", shaft, .02f, .06f);
            var ss = shaftRocks.shape; ss.shapeType = ParticleSystemShapeType.Circle; ss.radius = discRadius + 1.1f; ss.radiusThickness = .25f; ss.rotation = new Vector3(-90, 0, 0);
            var sm = shaftRocks.main; sm.startSpeed = new ParticleSystem.MinMaxCurve(0f, .4f); sm.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.8f);
            shaftDust = Dust("Shaft dust", shaft, .3f, .9f, 1.6f, 2.6f);
            var sds = shaftDust.shape; sds.shapeType = ParticleSystemShapeType.Circle; sds.radius = discRadius + 1.1f; sds.radiusThickness = .25f; sds.rotation = new Vector3(-90, 0, 0);
            var sdm = shaftDust.main; sdm.gravityModifier = .25f;
        }

        // =====================================================================================================
        // Consumed by the light
        // =====================================================================================================

        private void BuildConsumption()
        {
            foreach (var r in new[] { PedestalRenderer, DiscRenderer })
            {
                if (r == null) continue;
                var original = r.sharedMaterials; var consume = new Material[original.Length];
                for (int i = 0; i < original.Length; i++) consume[i] = StoneLike(original[i], true);
                consumed.Add((r, original, consume));
            }
        }

        private void FindCeiling()
        {
            // The ceiling above Floor 01: the underside of the crown that caps the tower (where the light lies).
            var crown = GameObject.Find("TowerCrown");
            if (crown != null) { ceilingY = crown.transform.position.y; return; }
            var tower = GameSession.Active != null ? GameSession.Active.Tower : null;
            var top = tower != null ? tower.GetFloor(1) : null;
            ceilingY = top != null ? top.transform.position.y + 4f : float.NaN;
        }

        private void ApplyConsume(float k)
        {
            Consumed = k;
            bool want = Active && ((PedestalRenderer != null && PedestalRenderer.bounds.max.y >= ceilingY)
                || (DiscRenderer != null && DiscRenderer.bounds.max.y >= ceilingY));
            if (want != consumeApplied)
            {
                foreach (var (r, original, consume) in consumed) if (r != null) r.sharedMaterials = want ? consume : original;
                consumeApplied = want;
            }
            // Geometry is occluded per fragment by the world-space mist, never by a shared opacity.
            if (want) foreach (var (_, _, consume) in consumed) foreach (var m in consume) m.SetFloat(ConsumeId, 0);
            coreMaterial.SetFloat(FadeId, 0);
            Shader.SetGlobalFloat("_HeartFogEnabled", Active ? 1 : 0);
            Shader.SetGlobalFloat("_HeartFogHeight", ceilingY);
            Shader.SetGlobalFloat("_HeartFogFeather", FogFeather);
            foreach (var ps in platformParticles) { if (ps == null) continue; var e = ps.emission; e.enabled = !Active; if(Active && ps.particleCount>0)ps.Clear(); }
            if (platformLight != null)
            {
                if (k > 0 && consumeLight < 0) consumeLight = platformLight.intensity; // the light it had on reaching the ceiling
                if (k > 0) platformLight.intensity = consumeLight * (1 - k); else consumeLight = -1;
            }
        }

        // =====================================================================================================
        // Audio: synthesized rumble, grinding, cracks, energy surges, tension,
        // burst, break-free and falling debris, plus the Heart's rotational hum. All are Sound Effects.
        // =====================================================================================================

        private AudioSource rumbleSource, humSource, humLowSource, recordingA, recordingB;
        private HeartVoice rumble, hum, humLow;
        private AudioClip rumbleClip, humClip;
        private System.Threading.Tasks.Task<float[][]> synthesis;
        private const int Rate=32000;
        private RecordedFractureScore recorded;
        private ParticleAttractor[] arrivalStreams=new ParticleAttractor[0];
        private bool recordedClock, humStarted, humFinished;
        private DirectorUpdateMode previousClockMode;
        private double cinematicDspOrigin;
        public bool ControlsDspTimeline => recordedClock;
        public double AudioAStartDsp { get; private set; }=-1;
        public double AudioBStartDsp { get; private set; }=-1;
        public double ParticleArrivalDsp { get; private set; }=-1;
        public double ExplosionVisualDsp { get; private set; }=-1;
        public double FirstMovementDsp { get; private set; }=-1;
        public double HumStartDsp { get; private set; }=-1;
        public float MaxFractureSyncError { get; private set; }
        public int ArrivedParticles { get { int sum=0;foreach(var stream in arrivalStreams) sum+=stream.AbsorbedCount;return sum; } }
        public RecordedFractureScore RecordedScore => recorded;

        private void BuildAudio()
        {
            rumbleSource=Voice("Heart structural rumble SFX",.2f,true,out rumble);
            humSource=Voice("Heart rotation hum SFX",.5f,true,out hum);
            humLowSource=Voice("Heart rotation resonance SFX",.42f,true,out humLow);
            recordingA=Voice("Recorded rock cracking",recorded.crackingGain,false,out _);
            recordingB=Voice("Recorded rock breaking",recorded.breakingGain,false,out _);
            recordingA.clip=recorded.cracking;recordingB.clip=recorded.breaking;
            recordingA.pitch=recordingB.pitch=1;
            // No reverb, saturation, normalization or generated crack/explosion layers on either recording.
            synthesis=System.Threading.Tasks.Task.Run(()=>new[]{SynthRumble(),SynthHum()});
        }

        private bool ClipsReady()
        {
            if(humClip!=null) return true;
            if(synthesis==null || !synthesis.IsCompleted || synthesis.IsFaulted) return false;
            var data=synthesis.Result;
            AudioClip Make(string name,float[] samples){var clip=AudioClip.Create(name,samples.Length,1,Rate,false);clip.SetData(samples,0);return clip;}
            rumbleClip=Make("Heart structural rumble",data[0]);humClip=Make("Heart rotation hum",data[1]);
            rumbleSource.clip=rumbleClip;humSource.clip=humLowSource.clip=humClip;
            return true;
        }

        private void DriveRecordedClock()
        {
            // Manual evaluation may report Paused; once acquired, this DSP clock owns advancement until cleanup.
            if(!recordedClock && director.state!=PlayState.Playing) return;
            double now=AudioSettings.dspTime;
            if(!recordedClock)
            {
                previousClockMode=director.timeUpdateMode;director.timeUpdateMode=DirectorUpdateMode.Manual;
                recordedClock=true;cinematicDspOrigin=now-director.time;
                AudioAStartDsp=AudioBStartDsp=ParticleArrivalDsp=ExplosionVisualDsp=FirstMovementDsp=HumStartDsp=-1;
                humStarted=false;humFinished=false;humSource.mute=humLowSource.mute=false;
                BrightCoverageTime=-1;FullWhiteDsp=-1;MaxFractureSyncError=0;ascentInertia=previousLiftVelocity=0;
                foreach(var stream in arrivalStreams) stream.ResetAbsorption();
                foreach(var particles in streams){particles.Clear(true);var emission=particles.emission;emission.enabled=true;if(particles.gameObject.activeInHierarchy)particles.Play();}
            }
            double time=System.Math.Min(AscentTiming.FractureStart,now-cinematicDspOrigin);
            if(AudioAStartDsp<0)
            {
                int contactingStreams=0, contacts=0;
                foreach(var stream in arrivalStreams){contacts+=stream.AbsorbedCount;if(stream.AbsorbedCount>0)contactingStreams++;}
                bool arrived=contacts>=recorded.initialWaveParticles && contactingStreams>=recorded.initialWaveStreams;
                if(arrived)
                {
                    ParticleArrivalDsp=now;AudioAStartDsp=now+recorded.schedulingLead;
                    AudioBStartDsp=AudioAStartDsp+recorded.breakingPlaybackOffset;
                    recordingA.PlayScheduled(AudioAStartDsp);recordingB.PlayScheduled(AudioBStartDsp);
                    Debug.Log($"[Recorded fracture clock] particles arrived {now:F6}; A {AudioAStartDsp:F6}; B {AudioBStartDsp:F6}; offset {AudioBStartDsp-AudioAStartDsp:F6}s; planned blast {AudioBStartDsp+recorded.breakingImpactTime:F6}");
                }
            }
            if(AudioAStartDsp>=0) time=AscentTiming.FractureStart+System.Math.Max(0,now-AudioAStartDsp);
            // Keep the camera/white track alive if a frame stall delayed observed full coverage.
            if(FullWhiteDsp>=0 && now<FullWhiteDsp+AscentTiming.EndingWhiteHold)time=System.Math.Min(time,director.duration-.02);
            director.time=System.Math.Min(time,director.duration);director.Evaluate();
        }

        private void StopRecordedClock()
        {
            if(recordingA!=null)recordingA.Stop();if(recordingB!=null)recordingB.Stop();
            if(recordedClock && director!=null)director.timeUpdateMode=previousClockMode;
            recordedClock=false;humStarted=false;
        }

        private AudioSource Voice(string name, float volume, bool loop, out HeartVoice voice)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>(); source.playOnAwake = false; source.loop = loop; source.spatialBlend = 0; source.priority = 40;
            voice = loop ? go.AddComponent<HeartVoice>() : null; // one-shots play at their own level (no envelope)
            BeneathTheVeil.UI.AudioRouting.Configure(source, BeneathTheVeil.UI.AudioBus.Effects, volume);
            return source;
        }

        private static float[] Loop(float[] s, int length)
        {
            int fade = s.Length - length; var o = new float[length];
            for (int i = 0; i < length; i++) o[i] = s[i];
            for (int i = 0; i < fade; i++) { float k = (float)i / fade; o[i] = s[i] * k + s[length + i] * (1 - k); }
            return o;
        }

        private static float[] Normalise(float[] s, float peak)
        {
            float m = 1e-5f; foreach (float v in s) m = Mathf.Max(m, Mathf.Abs(v));
            for (int i = 0; i < s.Length; i++) s[i] *= peak / m;
            return s;
        }

        private static float[] FadeTail(float[] s, float seconds) { int n = Mathf.Min(s.Length, (int)(Rate * seconds)); for (int i = 0; i < n; i++) s[s.Length - 1 - i] *= (float)i / n; return s; }

        private static float[] SynthRumble()
        {
            int n = Rate * 8, x = Rate; var s = new float[n + x]; var r = new System.Random(71);
            float brown = 0, lp1 = 0, lp2 = 0;
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / Rate;
                brown = brown * .998f + ((float)r.NextDouble() * 2 - 1) * .06f;
                lp1 += (brown - lp1) * .02f; lp2 += (lp1 - lp2) * .02f;
                float swell = .75f + .25f * Mathf.Sin(t * 1.3f) * Mathf.Sin(t * .53f + 1);
                s[i] = (lp2 * 2.2f + Mathf.Sin(2 * Mathf.PI * 31f * t) * .35f + Mathf.Sin(2 * Mathf.PI * 46.5f * t + 1.3f) * .2f) * swell;
            }
            return Normalise(Loop(s, n), .9f);
        }

        private static float[] SynthHum()
        {
            int n = Rate * 4, x = Rate / 2; var s = new float[n + x]; var r = new System.Random(73);
            (float f, float a)[] partials = { (110f, .5f), (109.75f, .32f), (110.5f, .3f), (165f, .18f), (220.25f, .2f), (219.75f, .12f), (330f, .08f), (440.5f, .05f), (55f, .28f) };
            float air = 0, airLp = 0;
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / Rate, v = 0;
                foreach (var (f, a) in partials) v += Mathf.Sin(2 * Mathf.PI * f * t) * a;
                float w = (float)r.NextDouble() * 2 - 1; air += (w - air) * .6f; airLp += (air - airLp) * .5f;
                s[i] = v + (air - airLp) * .05f;
            }
            return Normalise(Loop(s, n), .85f);
        }

        // =====================================================================================================
        // Drive
        // =====================================================================================================

        private static float S(float x) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(x));

        /// <summary>
        /// the earthquake envelope. It builds irregularly through the rumble to the burst, peaks at the
        /// moment the platform breaks free, then fades with altitude (and time) into the steady ascent.
        /// </summary>
        public static float TrembleAt(float t, float rise = 0)
        {
            if (t < AscentTiming.RumbleIn) return 0;
            if (t < AscentTiming.Burst) return .72f * Mathf.Pow(S((t - AscentTiming.RumbleIn) / (AscentTiming.Burst - AscentTiming.RumbleIn)), 1.3f) + .06f * S(t - AscentTiming.RumbleIn);
            if (t < AscentTiming.LiftStart) return Mathf.Lerp(.78f, 1f, S((t - AscentTiming.Burst) / (AscentTiming.LiftStart - AscentTiming.Burst)));
            return Mathf.Exp(-rise / 9f) * (1 - S((t - AscentTiming.LiftStart) / AscentTiming.QuakeFade));
        }

        private float JoltAt(float t)
        {
            float sum = 0;
            foreach (var j in jolts) { float u = t - j.time; if (u >= 0 && u < .9f) sum += j.strength * Mathf.Exp(-u / .16f) * Mathf.Sin(u * 2 * Mathf.PI * 7.5f); }
            return sum;
        }

        private Vector3 FragmentRest(Fragment f) => root.TransformPoint(f.pivot);

        private void LateUpdate()
        {
            if (root == null) return;
            bool active = cameraObject != null && cameraObject.activeInHierarchy && director != null;
            if (!active) { if (wasActive) ApplyDormant(); wasActive = false; Active = false; return; }
            if (!wasActive) { lastTime = -1; liftTouched = cameraTouched = false; startLiftY = lift.localPosition.y; lastLiftY = startLiftY; cameraPosBase = cameraTransform.localPosition; if (float.IsNaN(ceilingY)) FindCeiling(); }
            wasActive = Active = true;
            DriveRecordedClock();
            // Evaluate can synchronously stop the cinematic. Never restart voices from that stale frame.
            if(!Active || cameraObject==null || !cameraObject.activeInHierarchy)return;
            float t = (float)director.time;
            if(FullWhiteDsp<0 && t>=AscentTiming.WhiteEnd)FullWhiteDsp=AudioSettings.dspTime;
            bool playing = lastTime >= 0 && t >= lastTime && (recordedClock || t-lastTime<.5f);
            ClipsReady();

            // Separate the Timeline's own pose from what was added last frame (a paused Timeline does not rewrite it).
            liftBase = lift.localPosition; // Timeline is the only writer of lift displacement.
            if (!cameraTouched || Quaternion.Angle(cameraTransform.localRotation, lastCameraApplied) > 1e-4f) cameraBase = cameraTransform.localRotation;
            if (cameraTouched && (cameraTransform.localPosition - lastCameraPosApplied).sqrMagnitude > 1e-10f) cameraPosBase = cameraTransform.localPosition;
            float dt = t-lastTime; // The lift is evaluated on the DSP score clock, not the game frame clock.
            if (dt > 0) { float v = (liftBase.y - lastLiftY) / dt; liftVelocity = dt < .5f ? Mathf.Lerp(liftVelocity, Mathf.Clamp(v,0,recorded.originalLiftTopSpeed), 1 - Mathf.Exp(-dt * 8)) : 0; }
            lastLiftY = liftBase.y;
            float liftRise = Mathf.Max(0, liftBase.y - startLiftY);

            Charge = S((t - AscentTiming.ChargeStart) / (AscentTiming.Absorbed - AscentTiming.ChargeStart));
            Pressure = Mathf.Pow(S((t - AscentTiming.ChargeStart) / (AscentTiming.Tension - AscentTiming.ChargeStart)), 1.6f);
            Tremble = TrembleAt(t, liftRise);
            float tau = t - AscentTiming.Burst;
            ShellBurst = tau >= 0;
            int started = 0; foreach (var f in fractures) if (f.start <= t) started++;
            ActiveFractures = started;
            int grownEdges = 0, seamEdges = 0;
            foreach (var kv in edgeCracks) if (IsSeam(kv.Key)) { seamEdges++; if (kv.Value.start <= t) grownEdges++; }
            CrackGrowth = seamEdges > 0 ? (float)grownEdges / seamEdges : 0; // the seams the shell bursts along
            bool tension = t >= AscentTiming.Tension && !ShellBurst;

            // Streams: stop emitting in time for the last motes to arrive; nothing is ever switched off mid-flight.
            foreach (var ps in streams) { if (ps == null) continue; var em = ps.emission; em.enabled = t < AscentTiming.StreamsStopEmitting; }

            // Heartbeat that quickens as it fills; at the tension peak it holds its breath (no beat, just strain).
            float beatPhase = .7f * t + .12f * Mathf.Max(0, t - AscentTiming.ChargeStart) * Mathf.Max(0, t - AscentTiming.ChargeStart) * .5f;
            float beat = tension ? 0 : Mathf.Pow(Mathf.Max(0, Mathf.Sin(beatPhase * 2 * Mathf.PI)), 8) + .5f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(beatPhase * 2 * Mathf.PI - .9f)), 8);
            float hue = t * .05f;

            // Shell: the fracture network (the shader grows each crack from its own clock), pressure and glow.
            stone.SetFloat(CrackTimeId, t);
            float fracturePressure=0; foreach(var cue in recorded.events) if(AscentTiming.FractureStart+cue.time+recorded.visualEventOffset<=t) fracturePressure+=cue.intensity*.065f;
            stone.SetFloat(PressureId, Mathf.Clamp01(fracturePressure));
            CirclingSpeed=Mathf.Lerp(.9f,5.5f,Mathf.Clamp01(fracturePressure));
            foreach(var stream in arrivalStreams){stream.OrbitSpeed=CirclingSpeed;stream.OrbitIntensity=Mathf.Clamp01(fracturePressure);}
            stone.SetFloat(GlowId, ShellBurst ? 3.2f : (1.4f + 2.4f * Pressure) * (1 + .35f * beat * Charge) * (tension ? 1.35f : 1));
            // Stone-only vibration starts on the same fracture clock as the first visible seam.
            float firstCrack=float.PositiveInfinity;foreach(var fracture in fractures)firstCrack=Mathf.Min(firstCrack,fracture.start);
            StoneShakeAmplitude=0;StoneShakeOffset=Vector3.zero;
            if(t>=firstCrack && !ShellBurst)
            {
                float progress=Mathf.Clamp01((t-firstCrack)/(AscentTiming.Burst-firstCrack));
                float impact=0;foreach(var cue in recorded.events)
                {
                    float since=t-(AscentTiming.FractureStart+cue.time+recorded.visualEventOffset);
                    if(since>=0)impact=Mathf.Max(impact,cue.intensity*Mathf.Exp(-since/.12f));
                }
                StoneShakeAmplitude=Mathf.Lerp(.0015f,.018f,Mathf.Pow(progress,1.35f))+.002f*impact*(1-progress);
                float stonePhase=t-firstCrack;
                StoneShakeOffset=new Vector3(Mathf.Sin(stonePhase*2*Mathf.PI*31),Mathf.Sin(stonePhase*2*Mathf.PI*37+.9f),Mathf.Sin(stonePhase*2*Mathf.PI*29+1.7f))*(StoneShakeAmplitude/1.732051f);
            }
            Vector3 jitter=StoneShakeOffset/HeartHeight;
            if (ShellBurst) jitter = Vector3.zero; // The rotating Heart has a stable local centre; the platform quake stays independent.
            float pulse = 1 + (.01f + .03f * Tremble) * Charge * beat + (tension ? .02f * S((t - AscentTiming.Tension) / .4f) : 0);

            if (ShellBurst) pulse = 1;

            // Spin: a gentle turn once revealed, then driven by the lift's climb (so it powers the ascent).
            if (ShellBurst)
            {
                float ramp = 1 - Mathf.Exp(-tau / .5f);
                SpinSpeed = SpinBase * ramp + SpinPerMetre * liftVelocity;
                SpinAngle = SpinBase * (tau - .5f * ramp) + SpinPerMetre * liftRise;
            }
            else { SpinSpeed = 0; SpinAngle = 0; }
            float spinN = SpinNormalised;
            float reveal = ShellBurst ? S(tau / .6f) : 0;
            float hover = ShellBurst ? recorded.levitationRise*S(tau/.75f) +
                recorded.bobAmplitude*Mathf.Sin(2*Mathf.PI*recorded.bobFrequency*tau)*S(tau/.45f) : 0;
            root.localPosition = restLocal + Vector3.up * hover + root.parent.InverseTransformVector(root.TransformVector(jitter));
            root.localRotation = restRotation * Quaternion.Euler(0, SpinAngle, 0);
            root.localScale = Vector3.one * HeartHeight * pulse;

            // Consumed by the light (213): measured against the actual ceiling above Floor 01. The fade leads the camera
            // by a fraction of a second at the current climb speed, so everything is gone as the camera passes through.
            float consume = !float.IsNaN(ceilingY) && tau > 0 ? FogAtHeight(root.position.y, ceilingY) : 0;
            float visible = 1 - consume;

            // The crystal (196): vivid facets whose colour intensity is held below white; the corona carries the power.
            core.localScale = Vector3.one * Mathf.Lerp(CoreRest, 1f, reveal);
            coreMaterial.SetFloat(IntensityId,ShellBurst ? 1.02f+.08f*spinN : .9f);
            coreMaterial.SetFloat(MaxBrightId, 1.15f + .3f * spinN);
            coreMaterial.SetFloat(SaturationId, 1f);
            coreMaterial.SetFloat(SwirlId, .08f + .04f * spinN);
            float haloStrength = ShellBurst ? (.045f+.035f*spinN)*visible : (.015f+.025f*Pressure);
            haloMaterial.SetFloat(StrengthId, haloStrength);
            halo.localScale=Vector3.one*.7f*(ShellBurst ? HaloScale+.12f*spinN : 1.12f+.06f*Charge);

            // Flash and light (the Heart's own light keeps its gem colour).
            bool flashOn = ShellBurst && tau < .75f;
            flash.gameObject.SetActive(flashOn);
            if (flashOn) { float k = tau / .75f; flash.localScale = Vector3.one * Mathf.Lerp(.4f, 5.5f, 1 - (1 - k) * (1 - k)); flashMaterial.SetFloat(StrengthId, 1.8f * (1 - k) * (1 - k)); }
            Color lightColour = Palette(hue + t * .03f);
            heartLight.color = Color.Lerp(lightColour, Color.white, ShellBurst ? .1f : .3f);
            heartLight.intensity = (ShellBurst ? 2.6f + 1.6f * spinN + 9f * Mathf.Exp(-tau / .35f) : (.2f + 1.6f * Pressure + 1.2f * Tremble) * (1 + .4f * beat * Charge)) * visible;

            // Rays of light escaping through the cracks: each appears as its crack widens, then grows longer, wider
            // and brighter with the pressure; they vanish into the burst flash.
            VisibleRays = 0;
            float rayOut = ShellBurst ? 1 - S(tau / .18f) : 1;
            for (int i = 0; i < rays.Count; i++)
            {
                var ray = rays[i];
                float age = t - ray.appear;
                bool on = age > 0 && rayOut > 0;
                if (ray.transform.gameObject.activeSelf != on) ray.transform.gameObject.SetActive(on);
                if (!on) continue;
                VisibleRays++;
                float grow = S(age / 1.4f), flicker = .82f + .18f * Mathf.PerlinNoise(t * 9f, i * 3.7f);
                float length = ray.length * (.1f + .35f * grow + .3f * Pressure) * (tension ? 1.2f : 1);
                float width = ray.width * (.05f + .09f * grow + .09f * Pressure);
                ray.transform.localScale = new Vector3(width, length, width);
                ray.block.SetColor(ColorId, ray.colour);
                ray.block.SetFloat(StrengthId, ray.brightness * (.35f + .65f * grow) * (.6f + .9f * Pressure) * flicker * rayOut);
                ray.renderer.SetPropertyBlock(ray.block);
            }

            // Fragments: assembled shell, then the burst (analytic, so scrubbing matches playback).
            Matrix4x4 rest = platform.localToWorldMatrix * restInPlatform;
            Quaternion restRot = rest.rotation; Vector3 restScale = rest.lossyScale;
            Vector3 camera = cameraTransform.position;
            VisibleFragments = 0;
            for (int i = 0; i < fragments.Count; i++)
            {
                var f = fragments[i];
                float dissolve = 0; bool show = true;
                if (!ShellBurst)
                {
                    f.transform.SetPositionAndRotation(root.TransformPoint(f.pivot), root.rotation);
                    f.transform.localScale = root.lossyScale;
                }
                else
                {
                    Vector3 from = rest.MultiplyPoint3x4(f.pivot);
                    Vector3 dir = rest.MultiplyVector(f.direction).normalized;
                    Vector3 toCamera = (camera - from).normalized; float facing = Vector3.Dot(dir, toCamera);
                    if (facing > .25f) dir = (dir - toCamera * facing * .95f + Vector3.up * .25f).normalized; // never into the lens
                    const float drag = 1.4f, gravity = .9f;
                    float travel = (1 - Mathf.Exp(-drag * tau)) / drag;
                    f.transform.SetPositionAndRotation(from + dir * f.speed * travel + Vector3.down * (.5f * gravity * tau * tau),
                        Quaternion.AngleAxis(f.spin * travel, rest.MultiplyVector(f.axis).normalized) * restRot);
                    f.transform.localScale = restScale;
                    dissolve = S((tau - f.dissolveAt) / 1.5f);
                    show = tau < f.dissolveAt + 1.55f;
                }
                if (f.transform.gameObject.activeSelf != show) f.transform.gameObject.SetActive(show);
                if (show) VisibleFragments++;
                f.block.SetFloat(DissolveId, dissolve); f.renderer.SetPropertyBlock(f.block);
            }
            ApplyConsume(consume);

            // Events, only when actually played through (never while scrubbing): fractures and their sounds, the
            // tension, the burst, the break-free and the debris.
            if (playing && t > lastTime) Events(lastTime, t);
            aura.transform.position=root.position; // A bobbing, non-rotating custom frame carries every mote with the Heart.
            var auraEmission=aura.emission;auraEmission.rateOverTime=t>=AscentTiming.LiftStart ? 12+5*spinN : 0;
            // Continuous dust and grit: from the platform's edge as it strains (and as it tears free), from the shaft above.
            float strain = t < AscentTiming.LiftStart ? Tremble : Tremble * Mathf.Exp(-(t - AscentTiming.LiftStart) / 1.2f);
            SetRate(edgeDust, consume > 0 ? 0 : 18f * strain * strain);
            SetRate(shaftDust, consume > 0 ? 0 : 7f * Tremble * Tremble);
            SetRate(shaftRocks, consume > 0 ? 0 : 14f * Tremble * Tremble * (.5f + .5f * Mathf.PerlinNoise(t * 1.7f, 4.2f)));

            // The earthquake: the platform and the view both shake, in layers (slow sway, mid judder, fine grit) plus the
            // jolts of deep fractures, the burst and the break-free; it fades with altitude into the steady view.
            float jolt = JoltAt(t), q = Tremble;
            Vector3 layered = Noise3(t * 2.3f + 40f) * .55f + Noise3(t * 7.1f + 70f) * .3f + Noise3(t * 17f + 90f) * .15f;
            Vector3 vibration = new Vector3(layered.x * .028f, layered.y * .022f, layered.z * .028f) * q + Vector3.up * (.02f * jolt * q*q);
            platform.localPosition=platformRestLocal+vibration; lastLiftApplied=liftBase; liftTouched=false;
            Vector3 view = Noise3(t * 3.1f + 11f) * .5f + Noise3(t * 9.3f + 23f) * .32f + Noise3(t * 21f + 37f) * .18f;
            Vector3 angles = new Vector3(view.x * 1.5f * q + jolt * .7f*q*q, view.y * 1.1f * q, view.z * .8f * q);
            float climb=Mathf.Max(0,t-AscentTiming.LiftStart), speedFraction=Mathf.Clamp01(liftVelocity/recorded.originalLiftTopSpeed);
            float movementEnvelope=S(climb/.9f)*(1-S((t-AscentTiming.WhiteEnd)/AscentTiming.EndingWhiteHold));
            float acceleration=dt>0 ? Mathf.Max(0,(liftVelocity-previousLiftVelocity)/dt) : 0;previousLiftVelocity=liftVelocity;
            if(dt>0)ascentInertia=Mathf.Lerp(ascentInertia,-Mathf.Clamp(acceleration,0,6)*.004f,1-Mathf.Exp(-dt*4));
            float phase=climb*1.8f+12*liftRise/recorded.originalLiftTopSpeed;
            Vector3 turbulence=Noise3(phase+141)*.7f+Noise3(phase*2.3f+198)*.3f;
            AscentCameraOffset=(turbulence*(.0015f+.008f*speedFraction*speedFraction)+Vector3.up*ascentInertia)*movementEnvelope;
            Vector3 ascentAngles=Noise3(phase*.75f+241)*(.025f+.14f*speedFraction*speedFraction)*movementEnvelope;
            AscentCameraAngle=ascentAngles.magnitude;angles+=ascentAngles;
            ShakeAngle = angles.magnitude; ShakeOffset = vibration.magnitude+AscentCameraOffset.magnitude;
            cameraTransform.localRotation = cameraBase * Quaternion.Euler(angles);
            cameraTransform.localPosition = cameraPosBase+AscentCameraOffset; // Small additive inertia; shared lift remains the only ascent displacement.
            lastCameraApplied = cameraTransform.localRotation; lastCameraPosApplied = cameraTransform.localPosition; cameraTouched = true;

            // Sound, every layer following its visual.
            if (rumbleClip != null)
            {
                Ensure(rumbleSource);
                if(liftRise>.0001f && t>=AscentTiming.LiftStart && !humStarted && !humFinished)
                {
                    FirstMovementDsp=HumStartDsp=AudioSettings.dspTime;
                    humSource.PlayScheduled(HumStartDsp);humLowSource.PlayScheduled(HumStartDsp);humStarted=true;
                }
                float recentFractures=0; foreach(var fracture in fractures) if(fracture.start<=t && fracture.start>t-.7f) recentFractures++;
                float structural = !ShellBurst && t>=AscentTiming.FirstCrack ? .07f+.23f*Pressure+.18f*Mathf.Clamp01(recentFractures/12f) : 0;
                rumble.Target = Mathf.Max(Tremble, structural, ShellBurst ? .4f * Mathf.Exp(-tau / 1.2f) : 0) * .95f * visible;
                float humIn = humStarted ? S((t-AscentTiming.LiftStart)/.8f) : 0;
                if(BrightCoverageTime<0 && ShellBurst && cameraTransform.position.y>=ceilingY+FogFeather && consume>=.999f)
                {BrightCoverageTime=t;Debug.Log($"[Heart bright coverage] sky/fog full at score {t:F6}; hum fade {t+AscentTiming.HumHold:F6}..{t+AscentTiming.HumHold+AscentTiming.HumFade:F6}");}
                HumEnvelope=humIn*(BrightCoverageTime<0?1:1-S((t-BrightCoverageTime-AscentTiming.HumHold)/AscentTiming.HumFade));
                if(BrightCoverageTime>=0 && t>=HumFadeEnd && !humFinished)
                {
                    humFinished=true;humSource.mute=humLowSource.mute=true;
                    humSource.Stop();humLowSource.Stop();hum.Silence();humLow.Silence();
                }
                if(humFinished)HumEnvelope=0;
                hum.Target = HumEnvelope * (.32f + .68f * spinN);
                humLow.Target = HumEnvelope * spinN * spinN * .85f;
                humSource.pitch = Mathf.Lerp(.82f, 1.55f, spinN) * (1 + .02f * Mathf.Sin(t * .7f));
                humLowSource.pitch = humSource.pitch * .5f;
                hum.SwirlRate = Mathf.Max(.5f, SpinSpeed / 180f);
                hum.SwirlDepth = Mathf.Lerp(.32f, .08f, spinN) * humIn;
                rumbleSource.pitch = .9f + .15f * Tremble;
            }
            lastTime = t;
        }

        private static void SetRate(ParticleSystem ps, float rate) { if (ps == null) return; var e = ps.emission; e.rateOverTime = rate; }

        private void Events(float from,float to)
        {
            bool Crossed(float at)=>from<at && to>=at;
            foreach(var cue in recorded.events)
            {
                float eventTime=AscentTiming.FractureStart+cue.time+recorded.visualEventOffset;
                if(!Crossed(eventTime))continue;
                CrackSounds++;
                MaxFractureSyncError=Mathf.Max(MaxFractureSyncError,to-eventTime);
                if(ShellBurst){shaftRocks.Emit(2+(int)(cue.intensity*7));edgeDust.Emit(1+(int)(cue.intensity*4));}
            }
            if(Crossed(AscentTiming.Burst))
            {
                Bursts++;ExplosionVisualDsp=AudioSettings.dspTime;
                foreach(var stream in arrivalStreams)stream.ReleaseOrbit();
                sparks.transform.position=root.position;motes.transform.position=root.position;
                sparks.Emit(280);motes.Emit(120);
            }
            if(Crossed(AscentTiming.LiftStart))
            {
                BreakFrees++;foundationRocks.Emit(90);foundationDust.Emit(30);edgeDust.Emit(25);shaftRocks.Emit(20);shaftDust.Emit(8);
            }
            for(float at=AscentTiming.LiftStart+.25f;at<AscentTiming.LiftStart+2.2f;at+=.25f)
                if(Crossed(at)){int count=(int)(30*Mathf.Exp(-(at-AscentTiming.LiftStart)/.8f));foundationRocks.Emit(count);if(count>6)foundationDust.Emit(count/6);}
        }

        private static void Ensure(AudioSource s) { if (!s.isPlaying) s.Play(); }

        private static Vector3 Noise3(float t) =>
            new Vector3(Mathf.PerlinNoise(t, 3.1f) * 2 - 1, Mathf.PerlinNoise(7.7f, t) * 2 - 1, Mathf.PerlinNoise(t + 11.3f, t * .7f) * 2 - 1);

        /// <summary>The Heart before the cinematic (and after it is reset or skipped): carved stone, still and whole;
        /// as the monuments are lit, a faint inner light gathers behind its first hairline crack.</summary>
        private void ApplyDormant()
        {
            if (root == null) return;
            Active = false;StopRecordedClock();platform.localPosition=platformRestLocal;
            int lit = chamber != null ? chamber.IlluminatedCount : 0;
            float ready = lit / 6f;
            stone.SetFloat(CrackTimeId, -100); stone.SetFloat(PressureId, 0); stone.SetFloat(GlowId, .9f * ready);
            root.localPosition = restLocal; root.localRotation = restRotation; root.localScale = Vector3.one * HeartHeight;
            core.localScale = Vector3.one * CoreRest; coreMaterial.SetFloat(IntensityId, .9f); coreMaterial.SetFloat(FadeId, 0);
            haloMaterial.SetFloat(StrengthId, .03f * ready); halo.localScale = Vector3.one * 1.12f;
            flash.gameObject.SetActive(false);
            foreach (var r in rays) if (r.transform != null) r.transform.gameObject.SetActive(false);
            VisibleRays = 0;
            heartLight.intensity = .25f * ready; heartLight.color = Palette(.1f);
            foreach (var f in fragments)
            {
                f.transform.gameObject.SetActive(true);
                f.transform.SetPositionAndRotation(root.TransformPoint(f.pivot), root.rotation); f.transform.localScale = root.lossyScale;
                f.block.SetFloat(DissolveId, 0); f.renderer.SetPropertyBlock(f.block);
            }
            VisibleFragments = fragments.Count;
            StoneShakeAmplitude=0;StoneShakeOffset=Vector3.zero;
            ShellBurst = false; SpinSpeed = SpinAngle = Charge = Tremble = CrackGrowth = Pressure = HumEnvelope = 0; ActiveFractures = 0;
            AscentCameraOffset=Vector3.zero;AscentCameraAngle=ascentInertia=previousLiftVelocity=0;
            ApplyConsume(0);
            if (platformLight != null) platformLight.intensity = platformLightBase;
            if (liftTouched) lift.localPosition = liftBase;
            if (cameraTouched && cameraTransform != null) { cameraTransform.localRotation = cameraBase; cameraTransform.localPosition = cameraPosBase; }
            liftTouched = cameraTouched = false;
            if (aura != null) SetRate(aura, 0);
            SetRate(edgeDust, 0); SetRate(shaftDust, 0); SetRate(shaftRocks, 0);
            foreach (var v in new[] { rumble, hum, humLow }) if (v != null) v.Target = 0;
            foreach (var s in new[] { rumbleSource, humSource, humLowSource }) if (s != null && s.isPlaying) s.Stop();
        }

        /// <summary>the cinematic was skipped. Every effect, particle, camera offset and sound stops at once
        /// (the fade to black covers it) and the Heart returns to rest.</summary>
        public void StopCinematic()
        {
            foreach (var ps in new[] { sparks, motes, aura, foundationRocks, foundationDust, shaftRocks, shaftDust, edgeDust })
                if (ps != null) ps.Clear(true);
            StopRecordedClock();
            ApplyDormant();
            wasActive = false; Active = false;
        }

        private float dormantLit = -1;
        private void Update()
        {
            // The dormant ember follows the monuments as they are lit during play.
            if (root == null || Active || chamber == null) return;
            float lit = chamber.IlluminatedCount;
            if (lit != dormantLit) { dormantLit = lit; ApplyDormant(); }
        }

        private void OnDestroy()
        {
            Shader.SetGlobalFloat("_HeartFogEnabled", 0);StopRecordedClock();
            foreach (var m in new Object[] { stone, coreMaterial, haloMaterial, flashMaterial, rayMaterial, dustMaterial, energyMaterial, energyTrailMaterial, rumbleClip, humClip }) if (m != null) Destroy(m);
            foreach (var (_, _, consume) in consumed) foreach (var m in consume) if (m != null) Destroy(m);
            foreach (var f in fragments) if (f.transform != null) Destroy(f.transform.GetComponent<MeshFilter>().sharedMesh);
        }
    }

    /// <summary>
    /// Audio-thread envelope for one Heart voice: glides smoothly to its target level (no zipper noise, no abrupt
    /// starts or stops) and can add a soft "swirl" (an amplitude wave following the Heart's rotation).
    /// </summary>
    public sealed class HeartVoice : MonoBehaviour
    {
        private volatile float target, swirlRate, swirlDepth;
        private float level, phase, sampleRate = 48000f;
        public float Target { get => target; set => target = Mathf.Clamp01(value); }
        public float SwirlRate { get => swirlRate; set => swirlRate = Mathf.Max(0, value); }
        public float SwirlDepth { get => swirlDepth; set => swirlDepth = Mathf.Clamp01(value); }
        /// <summary>Current smoothed level (for checks).</summary>
        public float Level => level;
        public void Silence(){target=0;level=0;}
        private void Awake() => sampleRate = AudioSettings.outputSampleRate;
        private void OnAudioFilterRead(float[] data, int channels)
        {
            float goal = target, rate = swirlRate, depth = swirlDepth, glide = 1f - Mathf.Exp(-1f / (sampleRate * .06f));
            float step = 2 * Mathf.PI * rate / sampleRate;
            for (int i = 0; i < data.Length; i += channels)
            {
                level += (goal - level) * glide;
                phase += step; if (phase > 2 * Mathf.PI) phase -= 2 * Mathf.PI;
                float g = level * (1 - depth * (.5f + .5f * Mathf.Sin(phase)));
                for (int c = 0; c < channels; c++) data[i + c] *= g;
            }
        }
    }
}
