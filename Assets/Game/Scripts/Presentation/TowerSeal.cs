using BeneathTheVeil.Environment;
using UnityEngine;
using UnityEngine.Playables;

namespace BeneathTheVeil.Presentation
{
    /// <summary>
    /// a magical rainbow seal across the tower's uppermost opening (the oculus in the crown above
    /// Floor 01). It reuses the Wisdom Veils' own iridescent material, sparkles and hum, so it reads as the same magic,
    /// but it is not a Wisdom Veil: no collider, no interaction, and elixirs pass it by. When the Tower's Heart awakens
    /// it dissolves (the Veil's own dissolve, driven by the ascent Timeline's clock, with the Veil's dissolve sound),
    /// revealing the light beyond before the rising structure reaches the top. It is whole again whenever the
    /// cinematic is not playing.
    /// </summary>
    [DefaultExecutionOrder(510)]
    public sealed class TowerSeal : MonoBehaviour
    {
        public const float Radius = 2.8f;      // into the crown's slab, so no gap shows at the rim
        public const float Depth = .22f;       // recessed into the raised oculus rim, clear of the number fascia below
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");

        private PlayableDirector director;
        private GameObject cameraObject;
        private Renderer seal;
        private MaterialPropertyBlock block;
        private ParticleSystem sparkles;
        private AudioSource hum, voice;
        private AudioClip dissolveSound;
        private float lastTime = -1, humVolume;

        /// <summary>0 whole … 1 fully dissolved.</summary>
        public float Dissolve { get; private set; }
        public Renderer SealRenderer => seal;
        public bool Built => seal != null;

        private void Start()
        {
            var chamber = GetComponent<FinalChamber>();
            director = chamber != null ? chamber.AscentDirector : null;
            var camera = transform.Find("AscensionPlatform/Lift/CameraRig/CinematicCamera");
            cameraObject = camera != null ? camera.gameObject : null;
            var crown = GameObject.Find("TowerCrown");
            var veil = FindFirstObjectByType<WisdomArea>(FindObjectsInactive.Include);
            if (crown == null || veil == null || veil.VeilRenderer == null) { enabled = false; return; }

            var go = new GameObject("Tower seal", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(crown.transform, false);
            go.transform.localPosition = new Vector3(0, Depth, 0);
            go.GetComponent<MeshFilter>().sharedMesh = Disc();
            seal = go.GetComponent<MeshRenderer>();
            seal.sharedMaterial = veil.VeilRenderer.sharedMaterial; // the Wisdom Veils' iridescent material (two-sided)
            seal.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            block = new MaterialPropertyBlock();

            if (veil.VeilSparkles != null)
            {
                sparkles = Instantiate(veil.VeilSparkles, go.transform);
                sparkles.name = "Tower seal sparkles";
                sparkles.transform.localPosition = Vector3.zero; sparkles.transform.localRotation = Quaternion.identity; sparkles.transform.localScale = Vector3.one;
                var shape = sparkles.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = Radius - .25f; shape.radiusThickness = 1; shape.rotation = new Vector3(-90, 0, 0);
                shape.position = Vector3.zero; shape.scale = Vector3.one;
                var main = sparkles.main; main.maxParticles = Mathf.Max(main.maxParticles, 120);
                var emission = sparkles.emission; emission.rateOverTimeMultiplier *= 2.5f;
                sparkles.Play();
            }
            if (veil.VeilHum != null && veil.VeilHum.clip != null)
            {
                // The Veils' hum, heard only near the top of the tower.
                var h = new GameObject("Tower seal hum"); h.transform.SetParent(go.transform, false);
                hum = h.AddComponent<AudioSource>(); hum.clip = veil.VeilHum.clip; hum.loop = true; hum.spatialBlend = 1; hum.rolloffMode = AudioRolloffMode.Linear;
                hum.minDistance = 2; hum.maxDistance = 9; hum.playOnAwake = false; humVolume = veil.VeilHum.volume;
                BeneathTheVeil.UI.AudioRouting.Configure(hum, BeneathTheVeil.UI.AudioBus.Ambience, humVolume);
                hum.Play();
            }
            dissolveSound = veil.DissolveSound;
            var v = new GameObject("Tower seal dissolve SFX"); v.transform.SetParent(transform, false);
            voice = v.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0;
            BeneathTheVeil.UI.AudioRouting.Configure(voice, BeneathTheVeil.UI.AudioBus.Effects, .7f);
            Apply(0);
        }

        /// <summary>A flat disc (rings of quads, planar UVs) the size of the oculus.</summary>
        private static Mesh Disc()
        {
            const int rings = 10, segments = 72;
            var vertices = new System.Collections.Generic.List<Vector3> { Vector3.zero };
            var uvs = new System.Collections.Generic.List<Vector2> { new Vector2(.5f, .5f) };
            var triangles = new System.Collections.Generic.List<int>();
            for (int r = 1; r <= rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    float a = s * Mathf.PI * 2 / segments, k = (float)r / rings;
                    vertices.Add(new Vector3(Mathf.Cos(a) * Radius * k, 0, Mathf.Sin(a) * Radius * k));
                    uvs.Add(new Vector2(.5f + .5f * Mathf.Cos(a) * k, .5f + .5f * Mathf.Sin(a) * k));
                }
            int Index(int r, int s) => r == 0 ? 0 : 1 + (r - 1) * segments + (s % segments);
            for (int s = 0; s < segments; s++) triangles.AddRange(new[] { 0, Index(1, s + 1), Index(1, s) });
            for (int r = 1; r < rings; r++)
                for (int s = 0; s < segments; s++)
                    triangles.AddRange(new[] { Index(r, s), Index(r, s + 1), Index(r + 1, s + 1), Index(r, s), Index(r + 1, s + 1), Index(r + 1, s) });
            var mesh = new Mesh { name = "Tower seal" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        private void Apply(float k)
        {
            Dissolve = k;
            if (seal == null) return;
            seal.enabled = k < .999f;
            seal.GetPropertyBlock(block); block.SetFloat(DissolveId, k); seal.SetPropertyBlock(block);
            if (sparkles != null) { var e = sparkles.emission; e.enabled = k < .3f; }
        }

        private void LateUpdate()
        {
            if (seal == null) return;
            bool active = cameraObject != null && cameraObject.activeInHierarchy && director != null;
            if (!active) { if (Dissolve != 0) Apply(0); lastTime = -1; if (hum != null && !hum.isPlaying && hum.isActiveAndEnabled) hum.Play(); return; }
            float t = (float)director.time;
            float k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(AscentTiming.SealDissolveStart, AscentTiming.SealDissolveEnd, t));
            Apply(k);
            if (k >= 1 && hum != null && hum.isPlaying) hum.Stop();
            // The Veil's dissolve sound, as the seal begins to give way (only when played through).
            if (lastTime >= 0 && lastTime < AscentTiming.SealDissolveStart && t >= AscentTiming.SealDissolveStart && t - lastTime < .5f && dissolveSound != null)
                voice.PlayOneShot(dissolveSound, 1f);
            lastTime = t;
        }
    }
}
