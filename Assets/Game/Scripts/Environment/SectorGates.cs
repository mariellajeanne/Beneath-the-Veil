using UnityEngine;
using UnityEngine.Events;

namespace BeneathTheVeil.Environment
{
    /// <summary>
    /// The two gates that close the Wisdom sector's side entrances (one on each walkway). Every ordinary
    /// floor has the same closed gates, so their look never reveals where a sanctuary is; a gemstone
    /// floor calls <see cref="Open"/> when its gem is collected. All gate geometry dissolves during
    /// opening; restoration records the resolved state without bringing the gates back.
    ///
    /// The motion lives in the Animation Clip "Gates_Opening" (Animator states Closed → Opening → Open):
    /// the side membranes dissolve in place while the iron leaves swing and dissolve. The clip ends with an
    /// Animation Event that calls <see cref="OnGatesOpened"/>.
    ///
    /// Collision follows the visible geometry: every iron leaf carries a collider fitted to its own mesh,
    /// so it moves with the animation until the gate dissolves. Each gate's full-width invisible barrier
    /// (which stands in for the closed membrane) is released mid-animation as soon as that gate's membrane
    /// has dissolved and the measured gap between its leaves admits the player's controller. Closed gates
    /// keep both the barrier and the leaves, so nothing can be passed before the gemstone opens them.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class SectorGates : MonoBehaviour
    {
        private static readonly int OpenTrigger = Animator.StringToHash("Open");
        private static readonly int ClosedState = Animator.StringToHash("Closed");
        private static readonly int OpenState = Animator.StringToHash("Open");

        [Tooltip("Colliders that stop the player at the closed gates (PlayerBarrier layer).")]
        [SerializeField] private Collider[] barriers;
        [SerializeField] private AudioSource effectAudio;
        [SerializeField] private AudioClip openSound;
        [SerializeField] private ParticleSystem[] openBursts;
        [SerializeField] private UnityEvent onOpened;

        private const float PassageMargin = 0.2f;
        private Animator animator;
        private bool opening;
        private float passageWidth = 0.8f;
        private MaterialPropertyBlock block; // created on first use: not allowed in a field initializer
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private MeshRenderer[] surfaces;
        private readonly System.Collections.Generic.List<Material> dissolveMaterials = new();
        private float openingTime;
        private float openingDuration = 2.6f;
        private bool notifyOpened;

        /// <summary>Gap between the two leaves of each gate along the gate line (metres), for checks.</summary>
        public float ClearWidth(int gate) => gate < barriers.Length && barriers[gate] != null ? LeafGap(barriers[gate].transform.parent) : 0f;
        public bool BarrierActive(int gate) => gate < barriers.Length && barriers[gate] != null && barriers[gate].enabled;

        public bool IsOpen { get; private set; }
        public bool IsOpening => opening;
        public UnityEvent OnOpened => onOpened;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name == "Gates_Opening") openingDuration = clip.length;
            surfaces = GetComponentsInChildren<MeshRenderer>(true);
            Shader dissolveShader = Shader.Find("BeneathTheVeil/GateDissolve");
            // Keep the original lit textures, normal maps, emission and surface settings.
            // Veil membranes already implement this effect and retain their own material.
            foreach (MeshRenderer surface in surfaces)
            {
                Material[] materials = surface.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material source = materials[i];
                    if (source == null || source.HasProperty(DissolveId)) continue;
                    var material = new Material(dissolveShader);
                    material.CopyPropertiesFromMaterial(source);
                    material.renderQueue = 2450;
                    material.SetFloat(DissolveId, 0f);
                    if (source.HasProperty("_EmissionStrength")) material.SetFloat("_GateMagic", 1f);
                    dissolveMaterials.Add(material);
                    materials[i] = material;
                }
                surface.sharedMaterials = materials;
            }
            foreach (Collider barrier in barriers)
            {
                if (barrier == null) continue;
                foreach (Transform leaf in Leaves(barrier.transform.parent)) FitLeafCollider(leaf, barrier.gameObject.layer);
            }
        }

        private void Update()
        {
            if (!opening) return;
            foreach (Collider barrier in barriers)
            {
                if (barrier == null || !barrier.enabled) continue;
                Transform gate = barrier.transform.parent;
                if (MembraneGone(gate) && LeafGap(gate) >= passageWidth) barrier.enabled = false;
            }
        }

        private void LateUpdate()
        {
            if (opening)
            {
                openingTime += Time.deltaTime;
                ApplyDissolve(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(openingTime / openingDuration)));
            }
            // Animator clips can write membrane visibility after OpenInstant/checkpoint restoration.
            if (IsOpen) foreach (MeshRenderer surface in surfaces) surface.enabled = false;
        }

        private void ApplyDissolve(float amount)
        {
            block ??= new MaterialPropertyBlock();
            foreach (MeshRenderer surface in surfaces)
            {
                surface.GetPropertyBlock(block);
                // Preserve the membrane's existing, earlier dissolve timing during opening.
                float value = opening ? Mathf.Max(amount, block.GetFloat(DissolveId)) : amount;
                block.SetFloat(DissolveId, value);
                surface.SetPropertyBlock(block);
            }
        }

        private void OnDestroy()
        {
            foreach (Material material in dissolveMaterials) Destroy(material);
        }

        private static System.Collections.Generic.IEnumerable<Transform> Leaves(Transform gate)
        {
            if (gate == null) yield break;
            foreach (Transform child in gate) if (child.name.StartsWith("Leaf_")) yield return child;
        }

        /// <summary>A box matching the leaf mesh, moved by the Animator with the leaf (kinematic, so contacts stay exact).</summary>
        private static void FitLeafCollider(Transform leaf, int layer)
        {
            if (leaf.Find("Leaf collider") != null) return;
            var filter = leaf.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return;
            Bounds bounds = filter.sharedMesh.bounds;
            // A child on the barrier layer: blocks the player only, and leaves the leaf's own rendering layer alone.
            var holder = new GameObject("Leaf collider") { layer = layer };
            holder.transform.SetParent(leaf, false);
            var box = holder.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = new Vector3(bounds.size.x, bounds.size.y, Mathf.Max(bounds.size.z, 0.08f));
            var body = holder.AddComponent<Rigidbody>();
            body.isKinematic = true; body.useGravity = false;
        }

        /// <summary>Smallest distance along the gate line between the two leaves' inner edges (gate-local X).</summary>
        private static float LeafGap(Transform gate)
        {
            float left = float.MinValue, right = float.MaxValue;
            foreach (Transform leaf in Leaves(gate))
            {
                var filter = leaf.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                Bounds b = filter.sharedMesh.bounds;
                float hinge = gate.InverseTransformPoint(leaf.position).x;
                float reachMin = float.MaxValue, reachMax = float.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    float x = gate.InverseTransformPoint(leaf.TransformPoint(corner)).x;
                    reachMin = Mathf.Min(reachMin, x); reachMax = Mathf.Max(reachMax, x);
                }
                if (hinge < 0f) left = Mathf.Max(left, reachMax); else right = Mathf.Min(right, reachMin);
            }
            return left == float.MinValue || right == float.MaxValue ? 0f : Mathf.Max(0f, right - left);
        }

        private bool MembraneGone(Transform gate)
        {
            var membrane = gate != null ? gate.Find("Membrane") : null;
            var renderer = membrane != null ? membrane.GetComponent<Renderer>() : null;
            if (renderer == null || !renderer.enabled) return true;
            if (!renderer.HasPropertyBlock()) return false;
            if (block == null) block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            return block.GetFloat(DissolveId) >= 0.9f;
        }

        /// <summary>Starts opening both gates (gemstone collected). Does nothing if already open or opening.</summary>
        public void Open()
        {
            if (IsOpen || opening)
            {
                return;
            }

            opening = true;
            openingTime = 0f;
            notifyOpened = true;
            var player = FindFirstObjectByType<CharacterController>();
            if (player != null) passageWidth = 2f * player.radius * Mathf.Max(player.transform.lossyScale.x, player.transform.lossyScale.z) + PassageMargin;
            animator.SetTrigger(OpenTrigger);
            if (effectAudio != null && openSound != null)
            {
                effectAudio.PlayOneShot(openSound);
            }

            foreach (ParticleSystem burst in openBursts)
            {
                if (burst != null) burst.Play();
            }
        }

        /// <summary>Called by the Animation Event at the end of the opening clip.</summary>
        public void OnGatesOpened()
        {
            opening = false;
            IsOpen = true;
            ApplyDissolve(1f);
            foreach (MeshRenderer surface in surfaces) surface.enabled = false;
            SetBarriers(false);
            if (IsWithdrawn) SetWithdrawn(true);
            if (notifyOpened) onOpened.Invoke();
        }

        /// <summary>Restores the open, fully dissolved state immediately for checkpoints and previews.</summary>
        public void OpenInstant()
        {
            animator.ResetTrigger(OpenTrigger);
            notifyOpened = true;
            animator.Play(OpenState, 0, 1f);
            OnGatesOpened();
        }

        /// <summary>Closes the gates again (preview tools only).</summary>
        public void ResetPreview()
        {
            SetWithdrawn(false);
            opening = false;
            IsOpen = false;
            ApplyDissolve(0f);
            foreach (MeshRenderer surface in surfaces) surface.enabled = true;
            foreach (ParticleSystem burst in openBursts) if (burst != null) burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            animator.ResetTrigger(OpenTrigger);
            animator.Play(ClosedState, 0, 0f);
            SetBarriers(true);
        }

        // ----- Withdrawal (empty sectors revealed or sanctuaries restored) -----

        /// <summary>True while the resolved sector's gates dissolve or are already hidden.</summary>
        public bool IsWithdrawn { get; private set; }

        /// <summary>
        /// The gates are no longer needed: reuse their opening motion and veil dissolve, without translating
        /// the gate groups or their side membranes. Counts as open for checkpoints.
        /// </summary>
        public void Withdraw(float duration = 1.6f)
        {
            if (IsWithdrawn) return;
            IsWithdrawn = true;
            SetBarriers(false);
            if (IsOpen || !isActiveAndEnabled) { SetWithdrawn(true); return; }
            if (!opening)
            {
                Open();
                notifyOpened = false; // Withdrawal alone has never raised the gemstone-open event.
            }
        }

        /// <summary>Immediate withdrawn/standing state (checkpoint restore). Standing gates keep their own open/closed state.</summary>
        public void SetWithdrawn(bool withdrawn)
        {
            IsWithdrawn = withdrawn;
            foreach (Transform gate in GateGroups())
            {
                gate.gameObject.SetActive(!withdrawn);
            }

            if (withdrawn)
            {
                opening = false;
                IsOpen = true;
                ApplyDissolve(1f);
                SetBarriers(false);
            }
        }

        private System.Collections.Generic.List<Transform> GateGroups()
        {
            var groups = new System.Collections.Generic.List<Transform>();
            foreach (Transform child in transform) if (child.name.StartsWith("Gate_")) groups.Add(child);
            return groups;
        }

        private void SetBarriers(bool active)
        {
            foreach (Collider barrier in barriers)
            {
                if (barrier != null) barrier.enabled = active;
            }
            // Includes leaf colliders added in Awake, not only the full-width membrane barriers.
            if (!active || !IsOpen)
                foreach (Transform gate in GateGroups())
                    foreach (Collider collider in gate.GetComponentsInChildren<Collider>(true)) collider.enabled = active;
        }
    }
}
