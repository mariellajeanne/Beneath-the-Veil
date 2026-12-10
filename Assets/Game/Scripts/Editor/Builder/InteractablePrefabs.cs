using BeneathTheVeil.Data;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Presentation;
using UnityEditor;
using UnityEngine;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>Loads the synthesized audio clips by file name.</summary>
    public static class Clips
    {
        public static AudioClip Sfx(string name) => Load($"{BuildPaths.Audio}/SFX/{name}.wav");

        public static AudioClip Ambience(string name) => Load($"{BuildPaths.Audio}/Ambience/{name}.wav");

        private static AudioClip Load(string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null)
            {
                Debug.LogWarning("[Build] Missing audio clip " + path);
            }

            return clip;
        }
    }

    /// <summary>
    /// Builds the reusable interactable prefabs (tablet, chest, elixir stand, artifact pedestal, gemstones)
    /// and the effect prefabs they spawn. Each prefab is self-contained; floors only place instances.
    /// </summary>
    public sealed class InteractablePrefabs
    {
        private readonly BuildContext ctx;
        private readonly MaterialLibrary mats;
        private readonly PropMeshes props;
        private readonly AnimationAssetBuilder anim;

        public InteractablePrefabs(BuildContext ctx, MaterialLibrary mats, PropMeshes props, AnimationAssetBuilder anim)
        {
            this.ctx = ctx;
            this.mats = mats;
            this.props = props;
            this.anim = anim;
        }

        private static string Path(string folder, string name) => $"{folder}/{name}.prefab";

        // ----- Effects -----

        public GameObject ElixirShatter()
        {
            string path = Path(BuildPaths.PrefabsEffects, "FX_ElixirShatter");
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var root = new GameObject("FX_ElixirShatter");
            ParticleSystem main = root.AddComponent<ParticleSystem>();
            Fx.Configure(main, new FxSpec
            {
                Material = mats.ParticleSpark, Loop = false, Duration = 1.2f, Rate = 0f, Burst = 40, LifetimeMin = 0.4f, LifetimeMax = 0.9f,
                SpeedMin = 1.5f, SpeedMax = 4f, SizeMin = 0.03f, SizeMax = 0.07f, Gravity = 0.6f, Radius = 0.1f,
                ColorA = new Color(1f, 0.75f, 0.9f), ColorB = new Color(0.8f, 0.6f, 1f), Stretch = true, StretchLength = 1.5f, DestroyWhenDone = true
            });
            Fx.Create(root.transform, "Mist", Vector3.zero, new FxSpec
            {
                Material = mats.ParticleSoft, Loop = false, Duration = 1.5f, Rate = 0f, Burst = 18, LifetimeMin = 0.8f, LifetimeMax = 1.5f,
                SpeedMin = 0.3f, SpeedMax = 1.2f, SizeMin = 0.3f, SizeMax = 0.7f, Radius = 0.2f, Noise = 0.3f,
                ColorA = new Color(0.82f, 0.5f, 0.67f, 0.7f), ColorB = new Color(0.5f, 0.32f, 0.67f, 0.6f)
            }).GetComponent<ParticleSystem>();
            Fx.PointLight(root.transform, "Flash", Vector3.zero, MaterialLibrary.DiscoveryPink, 3f, 4f).gameObject.AddComponent<LightFade>();
            AudioSource audio = Fx.Audio(root, null, 1f, 30f);
            audio.playOnAwake = true;
            audio.clip = Clips.Sfx("sfx_elixir_shatter");
            return ctx.SavePrefab(root, path);
        }

        private GameObject Absorption(string name, Color a, Color b, int count, float radius)
        {
            string path = Path(BuildPaths.PrefabsEffects, name);
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var root = new GameObject(name);
            ParticleSystem ps = root.AddComponent<ParticleSystem>();
            Fx.Configure(ps, new FxSpec
            {
                Material = mats.ParticleSoft, Loop = false, Duration = 1f, Rate = 0f, Burst = count, LifetimeMin = 2.6f, LifetimeMax = 3.6f,
                SpeedMin = 0.2f, SpeedMax = 0.8f, SizeMin = 0.05f, SizeMax = 0.12f, Radius = radius, Noise = 0.4f, ColorA = a, ColorB = b,
                FadeIn = 0.1f, FadeOut = 0.15f, ShrinkOut = false, MaxParticles = count + 10
            });
            var attractor = root.AddComponent<ParticleAttractor>();
            var pull = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.25f, 0.05f), new Keyframe(0.7f, 0.8f), new Keyframe(1f, 1f));
            var so = new SerializedObject(attractor);
            so.FindProperty("pullOverLifetime").animationCurveValue = pull;
            so.ApplyModifiedPropertiesWithoutUndo();
            return ctx.SavePrefab(root, path);
        }

        public GameObject WisdomAbsorption() => Absorption("FX_WisdomAbsorption", new Color(1f, 0.9f, 0.63f), new Color(0.82f, 0.5f, 0.67f), 90, 1.1f);

        public GameObject ArtifactAcquire() => Absorption("FX_ArtifactAcquire", new Color(0.82f, 0.5f, 0.67f), new Color(0.5f, 0.32f, 0.67f), 50, 0.25f);

        public GameObject ElixirProjectile(GameObject shatter)
        {
            string path = Path(BuildPaths.PrefabsEffects, "ElixirProjectile");
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var root = new GameObject("ElixirProjectile");
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var sphere = root.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 0.14f;
            var projectile = root.AddComponent<ElixirProjectile>();
            GameObject spin = Make.Group("Spin", root.transform, new Vector3(0f, -0.12f, 0f));
            AddBottleVisual(spin.transform, false);
            Fx.Create(root.transform, "Trail", Vector3.zero, new FxSpec
            {
                Material = mats.ParticleSoft, Rate = 70f, LifetimeMin = 0.3f, LifetimeMax = 0.6f, SpeedMin = 0f, SpeedMax = 0.1f,
                SizeMin = 0.05f, SizeMax = 0.12f, Radius = 0.05f, ColorA = new Color(0.82f, 0.5f, 0.67f, 0.8f), ColorB = new Color(0.62f, 0.45f, 1f, 0.6f)
            });
            Fx.PointLight(root.transform, "Glow", Vector3.zero, MaterialLibrary.DiscoveryPink, 1.2f, 2.5f);
            Wire.Ref(projectile, "spinningVisual", spin.transform);
            Wire.Ref(projectile, "impactEffectPrefab", shatter);
            return ctx.SavePrefab(root, path);
        }

        /// <summary>Bottle meshes (glass, liquid, stopper) under a parent, bottom at the parent's origin.</summary>
        public void AddBottleVisual(Transform parent, bool castShadows)
        {
            Make.Mesh("Liquid", parent, props.BottleLiquid, mats.ElixirLiquid, Vector3.zero, default, false);
            Make.Mesh("Glass", parent, props.BottleGlass, mats.Glass, Vector3.zero, default, false);
            Make.Mesh("Stopper", parent, props.BottleStopper, mats.Metal, Vector3.zero, default, castShadows);
        }

        // ----- Gemstones -----

        public GameObject GemstoneBase()
        {
            string path = Path(BuildPaths.PrefabsInteractables, "Gemstone");
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            GemstoneDefinition amber = ProjectSetup.LoadGem("Amber");
            var root = new GameObject("Gemstone") { layer = ProjectSetup.InteractableLayer };
            var collider = root.AddComponent<SphereCollider>();
            collider.radius = 0.18f;
            var floater = root.AddComponent<Floater>();
            AudioSource audio = Fx.Audio(root);
            var gem = root.AddComponent<Gemstone>();
            Make.Mesh("Visual", root.transform, props.Gem, mats.Gem("Amber"), Vector3.zero, new Vector3(0f, 0f, 0f), false).transform.localScale = Vector3.one * 1.4f;
            // Disabled until the gem is revealed (nothing inside a closed chest may give its presence away).
            Light light = Fx.PointLight(root.transform, "GlowLight", Vector3.zero, amber.GlowColor.ToLight(), 2.5f, 3f, false);
            ParticleSystem sparkles = Fx.Create(root.transform, "Sparkles", Vector3.zero, new FxSpec
            {
                Material = mats.ParticleSpark, Rate = 14f, LifetimeMin = 0.6f, LifetimeMax = 1.2f, SpeedMin = 0.05f, SpeedMax = 0.25f,
                SizeMin = 0.03f, SizeMax = 0.07f, Radius = 0.18f, ColorA = amber.BaseColor, ColorB = Color.white, PlayOnAwake = false
            });
            Wire.Ref(gem, "definition", amber);
            Wire.Ref(gem, "pickupCollider", collider);
            Wire.Ref(gem, "glowLight", light);
            Wire.Ref(gem, "sparkles", sparkles);
            Wire.Ref(gem, "floater", floater);
            Wire.Ref(gem, "effectAudio", audio);
            Wire.Ref(gem, "revealSound", Clips.Sfx("sfx_gem_reveal"));
            Wire.Ref(gem, "collectSound", Clips.Sfx("sfx_artifact_acquire"));
            Wire.String(gem, "primaryPrompt", "Take the gem");
            Wire.String(gem, "displayName", "Gemstone");
            Wire.Float(gem, "primaryHoldDuration", 0.5f);
            return ctx.SavePrefab(root, path);
        }

        /// <summary>Variant per gem: definition, material, light and sparkle colours.</summary>
        public GameObject GemstoneVariant(GameObject basePrefab, GemstoneDefinition def)
        {
            string path = Path(BuildPaths.PrefabsInteractables + "/Gemstones", "Gemstone_" + def.DisplayName);
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            instance.name = "Gemstone_" + def.DisplayName;
            Wire.Ref(instance.GetComponent<Gemstone>(), "definition", def);
            var visual = instance.transform.Find("Visual").GetComponent<MeshRenderer>();
            visual.sharedMaterial = def.GemMaterial;
            Make.Record(visual);
            var glow = instance.transform.Find("GlowLight").GetComponent<Light>();
            glow.color = def.GlowColor.ToLight();
            Make.Record(glow);
            var sparkles = instance.transform.Find("Sparkles").GetComponent<ParticleSystem>();
            ParticleSystem.MainModule main = sparkles.main;
            main.startColor = new ParticleSystem.MinMaxGradient(def.BaseColor, Color.white);
            Make.Record(sparkles);
            return ctx.SavePrefab(instance, path);
        }

        // ----- Treasure chest -----

        public GameObject Chest()
        {
            string path = Path(BuildPaths.PrefabsInteractables, "TreasureChest");
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var root = new GameObject("TreasureChest") { layer = ProjectSetup.InteractableLayer };
            Make.Box(root, new Vector3(0f, 0.36f, 0f), new Vector3(0.95f, 0.72f, 0.6f));
            var animator = root.AddComponent<Animator>();
            animator.runtimeAnimatorController = anim.Chest();
            AudioSource audio = Fx.Audio(root);
            var chest = root.AddComponent<TreasureChest>();
            Make.Mesh("Body", root.transform, props.ChestBase, new[] { mats.Wood, mats.Metal, mats.ChestInterior });
            Make.Mesh("Lid", root.transform, props.ChestLid, new[] { mats.Wood, mats.Metal },
                new Vector3(0f, PropMeshes.ChestHeight, PropMeshes.ChestDepth * 0.5f));
            Make.Group("ContentsSlot", root.transform, new Vector3(0f, 0.32f, 0f));
            ParticleSystem glow = Fx.Create(root.transform, "OpenGlow", new Vector3(0f, 0.42f, 0f), new FxSpec
            {
                Material = mats.ParticleSoft, Loop = false, Duration = 2.5f, Rate = 25f, Burst = 20, LifetimeMin = 1f, LifetimeMax = 2f,
                SpeedMin = 0.2f, SpeedMax = 0.6f, SizeMin = 0.05f, SizeMax = 0.14f, Shape = ParticleSystemShapeType.Box,
                BoxSize = new Vector3(0.7f, 0.05f, 0.4f), ColorA = new Color(1f, 0.85f, 0.6f, 0.8f), ColorB = new Color(0.95f, 0.6f, 0.45f, 0.6f),
                Velocity = new Vector3(0f, 0.3f, 0f), PlayOnAwake = false
            });
            Wire.Ref(chest, "effectAudio", audio);
            Wire.Ref(chest, "openSound", Clips.Sfx("sfx_chest_open"));
            Wire.Ref(chest, "openGlow", glow);
            Wire.String(chest, "primaryPrompt", "Open");
            Wire.String(chest, "displayName", "Treasure chest");
            Wire.Float(chest, "primaryHoldDuration", 0.5f);
            return ctx.SavePrefab(root, path);
        }

        // ----- Inscription tablet + knowledge view -----

        public GameObject Tablet()
        {
            string path = Path(BuildPaths.PrefabsInteractables, "InscriptionTablet");
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            KnowledgeVisualProfile unknown = ProjectSetup.LoadProfile("Knowledge_Unknown");
            var root = new GameObject("InscriptionTablet") { layer = ProjectSetup.InteractableLayer };
            Make.Box(root, new Vector3(0f, 0.6f, 0f), new Vector3(1.0f, 1.2f, 0.62f));
            AudioSource audio = Fx.Audio(root);
            var tablet = root.AddComponent<InscriptionTablet>();
            var view = root.AddComponent<FloorKnowledgeView>();

            Make.Mesh("Stand", root.transform, props.TabletStand, mats.TabletStone);
            GameObject slab = Make.Mesh("Slab", root.transform, props.TabletSlab, new[] { mats.TabletStone, mats.KnowledgeAccent },
                new Vector3(0f, 0.93f, 0.02f), new Vector3(-35f, 0f, 0f));
            var inscription = Make.Text("Inscription", slab.transform,
                "<b>Inscription</b>\nPlaceholder clue text. The final inscription for this floor will be written here.",
                0.42f, unknown.InscriptionColor, new Vector3(0f, 0.042f, 0.03f), new Vector3(90f, 0f, 0f), new Vector2(0.84f, 0.5f));
            var distortion = inscription.gameObject.AddComponent<InscriptionDistortion>();
            var stateLabel = Make.Text("StateLabel", slab.transform, unknown.StateLabel, 0.3f, unknown.InscriptionColor,
                new Vector3(0f, 0.042f, -0.27f), new Vector3(90f, 0f, 0f), new Vector2(0.84f, 0.08f));

            GameObject symbol = Make.Mesh("Symbol", root.transform, props.SymbolUnknown, mats.KnowledgeAccent, new Vector3(0f, 1.5f, 0.12f), default, false);
            symbol.transform.localScale = Vector3.one * 0.65f;
            var floater = symbol.AddComponent<Floater>();
            Wire.Float(floater, "spinSpeed", 18f);
            Light accent = Fx.PointLight(root.transform, "AccentLight", new Vector3(0f, 1.85f, 0.35f), unknown.LightColor, unknown.LightIntensity, 4.5f);
            ParticleSystem ambient = Fx.Create(root.transform, "AmbientParticles", new Vector3(0f, 1.2f, 0f), new FxSpec
            {
                Material = mats.ParticleSoft, Rate = unknown.ParticleRate, LifetimeMin = 2f, LifetimeMax = 3.5f, SpeedMin = 0.02f, SpeedMax = 0.08f,
                SizeMin = 0.03f, SizeMax = 0.07f, Radius = 0.55f, Noise = unknown.ParticleTurbulence, ColorA = unknown.ParticleColor,
                ColorB = unknown.ParticleColor, Velocity = new Vector3(0f, 0.06f, 0f)
            });
            ParticleSystem burst = Fx.Create(root.transform, "RevealBurst", new Vector3(0f, 1.1f, 0f), new FxSpec
            {
                Material = mats.ParticleSpark, Loop = false, Duration = 1f, Rate = 0f, Burst = 60, LifetimeMin = 0.6f, LifetimeMax = 1.4f,
                SpeedMin = 0.6f, SpeedMax = 1.8f, SizeMin = 0.03f, SizeMax = 0.08f, Radius = 0.3f, Drag = 1.5f, PlayOnAwake = false
            });

            Wire.Ref(tablet, "inscription", inscription);
            Wire.String(tablet, "primaryPrompt", "Read");
            Wire.String(tablet, "displayName", "Inscription");
            Wire.Ref(view, "unknownProfile", unknown);
            Wire.Ref(view, "lightProfile", ProjectSetup.LoadProfile("Knowledge_ConfirmedLight"));
            Wire.Ref(view, "nightProfile", ProjectSetup.LoadProfile("Knowledge_ConfirmedNight"));
            Wire.Ref(view, "inscriptionText", inscription);
            Wire.Ref(view, "stateLabelText", stateLabel);
            Wire.Ref(view, "distortion", distortion);
            Wire.Refs(view, "accentRenderers", new Renderer[] { slab.GetComponent<MeshRenderer>(), symbol.GetComponent<MeshRenderer>() });
            Wire.Ref(view, "symbolFilter", symbol.GetComponent<MeshFilter>());
            Wire.Ref(view, "accentLight", accent);
            Wire.Ref(view, "ambientParticles", ambient);
            Wire.Ref(view, "revealBurst", burst);
            Wire.Ref(view, "revealAudio", audio);
            return ctx.SavePrefab(root, path);
        }

        // ----- Elixir stand -----

        public GameObject ElixirStand()
        {
            string path = Path(BuildPaths.PrefabsInteractables, "ElixirStand");
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var root = new GameObject("ElixirStand") { layer = ProjectSetup.InteractableLayer };
            Make.Box(root, new Vector3(0f, 0.62f, 0f), new Vector3(0.5f, 1.24f, 0.5f));
            AudioSource audio = Fx.Audio(root);
            var stand = root.AddComponent<ElixirStand>();
            Make.Mesh("Pedestal", root.transform, props.ElixirPedestal, mats.PedestalStone);
            GameObject bottle = Make.Group("Bottle", root.transform, new Vector3(0f, 0.95f, 0f));
            AddBottleVisual(bottle.transform, true);
            Fx.PointLight(bottle.transform, "LiquidGlow", new Vector3(0f, 0.12f, 0f), MaterialLibrary.DiscoveryPink, 0.6f, 1.5f);
            Fx.Create(bottle.transform, "Glimmer", new Vector3(0f, 0.12f, 0f), new FxSpec
            {
                Material = mats.ParticleSpark, Rate = 3f, LifetimeMin = 0.8f, LifetimeMax = 1.4f, SpeedMin = 0.02f, SpeedMax = 0.06f,
                SizeMin = 0.02f, SizeMax = 0.04f, Radius = 0.1f, ColorA = new Color(1f, 0.75f, 0.9f), ColorB = new Color(0.8f, 0.6f, 1f),
                Velocity = new Vector3(0f, 0.08f, 0f)
            });
            Wire.Ref(stand, "bottle", bottle.transform);
            Wire.Ref(stand, "effectAudio", audio);
            Wire.Ref(stand, "drinkSound", Clips.Sfx("sfx_drink"));
            // Neutral wording: nothing here may hint whether this elixir restores or harms.
            Wire.String(stand, "primaryPrompt", "Drink");
            Wire.String(stand, "displayName", "Elixir");
            Wire.Float(stand, "primaryHoldDuration", 0.8f);
            return ctx.SavePrefab(root, path);
        }

        // ----- Artifact pedestal -----

        public GameObject ArtifactPedestal(GameObject acquireEffect)
        {
            string path = Path(BuildPaths.PrefabsInteractables, "ArtifactPedestal");
            if (!ctx.ShouldBuild(path)) return AssetDatabase.LoadAssetAtPath<GameObject>(path);

            var root = new GameObject("ArtifactPedestal") { layer = ProjectSetup.InteractableLayer };
            Make.Box(root, new Vector3(0f, 0.65f, 0f), new Vector3(0.6f, 1.3f, 0.6f));
            AudioSource audio = Fx.Audio(root);
            var pedestal = root.AddComponent<ArtifactPedestal>();
            Make.Mesh("Pedestal", root.transform, props.ArtifactPedestal, mats.PedestalStone);
            GameObject artifact = Make.Group("Artifact", root.transform, new Vector3(0f, 1.0f, 0f));
            Make.Mesh("Reliquary", artifact.transform, props.Artifact, new[] { mats.Metal, mats.ArtifactCore });
            Fx.PointLight(artifact.transform, "CoreGlow", new Vector3(0f, 0.18f, 0f), MaterialLibrary.DiscoveryPink, 0.8f, 1.8f);
            var floater = artifact.AddComponent<Floater>();
            ParticleSystem fusion = Fx.Create(root.transform, "FusionBurst", new Vector3(0f, 1.18f, 0f), new FxSpec
            {
                Material = mats.ParticleSpark, Loop = false, Duration = 1f, Rate = 0f, Burst = 70, LifetimeMin = 0.5f, LifetimeMax = 1.2f,
                SpeedMin = 0.8f, SpeedMax = 2.2f, SizeMin = 0.03f, SizeMax = 0.08f, Radius = 0.12f, Drag = 2f, PlayOnAwake = false,
                ColorA = new Color(1f, 0.8f, 0.9f), ColorB = new Color(0.75f, 0.55f, 1f)
            });
            Wire.Ref(pedestal, "artifact", artifact.transform);
            Wire.Ref(pedestal, "artifactFloater", floater);
            Wire.Ref(pedestal, "acquireEffectPrefab", acquireEffect.GetComponent<ParticleAttractor>());
            Wire.Ref(pedestal, "fusionBurst", fusion);
            Wire.Ref(pedestal, "effectAudio", audio);
            Wire.Ref(pedestal, "acquireSound", Clips.Sfx("sfx_artifact_acquire"));
            Wire.Ref(pedestal, "fuseSound", Clips.Sfx("sfx_artifact_fuse"));
            Wire.String(pedestal, "primaryPrompt", "Take the artifact (preview)");
            return ctx.SavePrefab(root, path);
        }
    }

    public static class ColorExtensions
    {
        /// <summary>HDR colour to a displayable light colour (max channel 1).</summary>
        public static Color ToLight(this Color c)
        {
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            return max > 1f ? new Color(c.r / max, c.g / max, c.b / max, 1f) : new Color(c.r, c.g, c.b, 1f);
        }
    }
}
