using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeneathTheVeil.EditorTools.Builder
{
    /// <summary>Stone material set of one depth band. Variants of the floor prefab swap these.</summary>
    public sealed class ThemeMaterials
    {
        public string Name;
        public Material Wall;
        public Material Floor;
        public Material Trim;
        public Material Accent;
        public Material Window;
    }

    /// <summary>
    /// Creates and loads every material of the project (saved under Art/Materials). All colours come
    /// from the purple-to-gold palette; the brightest gold is kept for discoveries and restoration.
    /// </summary>
    public sealed class MaterialLibrary
    {
        // Palette.
        public static readonly Color Void = ProjectSetup.Hex("161026");
        public static readonly Color NightmarePurple = ProjectSetup.Hex("39245E");
        public static readonly Color DreamViolet = ProjectSetup.Hex("8051AB");
        public static readonly Color DiscoveryPink = ProjectSetup.Hex("D17EAA");
        public static readonly Color HopeOrange = ProjectSetup.Hex("F2A16E");
        public static readonly Color ClarityYellow = ProjectSetup.Hex("FFE6A1");

        /// <summary>Depth bands: name, first floor, wall / floor / trim tint, accent emission.</summary>
        public static readonly (string name, int firstFloor, string wall, string floor, string trim, Color accent)[] ThemeDefinitions =
        {
            ("Cloister", 1, "9A90B4", "827898", "B8AECB", DreamViolet * 0.75f),
            ("Amethyst", 5, "8A76B0", "6E5E92", "A893CF", ProjectSetup.Hex("9B5FD0") * 0.8f),
            ("Reliquary", 9, "8E7FA0", "6F6680", "A898B5", DiscoveryPink * 0.6f),
            ("Drowned", 13, "6F6FA0", "545A82", "8C8CC0", ProjectSetup.Hex("5D6FD6") * 0.8f),
            ("Hollow", 17, "5C4A78", "45395C", "77649A", ProjectSetup.Hex("7A2FC4") * 0.95f),
        };

        private const string LitShader = "Universal Render Pipeline/Lit";
        private const string ParticleShader = "Universal Render Pipeline/Particles/Unlit";

        private readonly BuildContext ctx;
        private readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        public MaterialLibrary(BuildContext ctx)
        {
            this.ctx = ctx;
        }

        public static void ConfigureTextureImporters()
        {
            foreach (string name in new[] { "T_StoneBlocks_Normal", "T_Flagstone_Normal", "T_StonePlain_Normal" })
            {
                SetImporter($"{BuildPaths.Textures}/{name}.png", i => i.textureType = TextureImporterType.NormalMap);
            }

            foreach (string name in new[] { "T_Particle_Soft", "T_Particle_Spark", "T_Particle_Smoke", "T_LightBeam", "T_GlyphRing_Mask" })
            {
                SetImporter($"{BuildPaths.Textures}/{name}.png", i =>
                {
                    i.wrapMode = TextureWrapMode.Clamp;
                    i.alphaIsTransparency = true;
                    i.mipmapEnabled = true;
                });
            }
        }

        private static void SetImporter(string path, System.Action<TextureImporter> configure)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                configure(importer);
                importer.SaveAndReimport();
            }
        }

        private static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{BuildPaths.Textures}/{name}.png");

        private static Shader LoadShader(string pathOrName)
        {
            Shader shader = pathOrName.EndsWith(".shadergraph") ? AssetDatabase.LoadAssetAtPath<Shader>(pathOrName) : Shader.Find(pathOrName);
            if (shader == null)
            {
                throw new System.InvalidOperationException("Shader not found: " + pathOrName);
            }

            return shader;
        }

        private Material Get(string folder, string name, string shader, System.Action<Material> setup)
        {
            string path = $"{BuildPaths.Materials}/{folder}/{name}.mat";
            if (cache.TryGetValue(path, out Material cached))
            {
                return cached;
            }

            Material material = ctx.GetOrCreate(path, () =>
            {
                var m = new Material(LoadShader(shader)) { name = name };
                setup(m);
                return m;
            });
            cache[path] = material;
            return material;
        }

        // ----- Generic material types -----

        private Material Lit(string folder, string name, Color color, float smoothness, float metallic = 0f,
            string albedo = null, string normal = null, float normalStrength = 1f, Color? emission = null)
        {
            return Get(folder, name, LitShader, m =>
            {
                m.SetColor("_BaseColor", color);
                m.SetColor("_Color", color);
                m.SetFloat("_Smoothness", smoothness);
                m.SetFloat("_Metallic", metallic);
                if (albedo != null)
                {
                    m.SetTexture("_BaseMap", Tex(albedo));
                    m.SetTexture("_MainTex", Tex(albedo));
                }

                if (normal != null)
                {
                    m.SetTexture("_BumpMap", Tex(normal));
                    m.SetFloat("_BumpScale", normalStrength);
                    m.EnableKeyword("_NORMALMAP");
                }

                if (emission.HasValue)
                {
                    // URP strips the _EMISSION keyword from materials whose emission is exactly black,
                    // which would silently break animated/scripted glow (sanctuary inlay, monuments,
                    // ascension disc). An invisible near-black value keeps the keyword.
                    Color e = emission.Value;
                    m.SetColor("_EmissionColor", e.maxColorComponent > 0.002f ? e : new Color(0.003f, 0.003f, 0.003f));
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; // None would make URP treat the emission as black and strip _EMISSION on import
                }
            });
        }

        private static void MakeTransparent(Material m, bool additive)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_ZWriteControl", 2f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("SHADOWCASTER", false);
        }

        private Material Particle(string name, string texture, Color color, bool additive)
        {
            return Get("Effects", name, ParticleShader, m =>
            {
                m.SetTexture("_BaseMap", Tex(texture));
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Cull", 0f);
                MakeTransparent(m, additive);
            });
        }

        private Material Magic(string folder, string name, Color baseColor, Color emission, float strength, float pulseSpeed = 0.6f,
            float pulseAmount = 0.15f, float rim = 0.6f)
        {
            return Get(folder, name, BuildPaths.MagicShader, m =>
            {
                m.SetColor("_BaseColor", baseColor);
                m.SetColor("_EmissionColor", emission);
                m.SetFloat("_EmissionStrength", strength);
                m.SetFloat("_PulseSpeed", pulseSpeed);
                m.SetFloat("_PulseAmount", pulseAmount);
                m.SetFloat("_RimPower", 3f);
                m.SetFloat("_RimStrength", rim);
                m.SetFloat("_Smoothness", 0.55f);
            });
        }

        // ----- Architecture -----

        public ThemeMaterials Theme(int index)
        {
            var d = ThemeDefinitions[index];
            Color wall = ProjectSetup.Hex(d.wall), floor = ProjectSetup.Hex(d.floor), trim = ProjectSetup.Hex(d.trim);
            string folder = "Architecture/" + d.name;
            return new ThemeMaterials
            {
                Name = d.name,
                Wall = Lit(folder, $"M_{d.name}_Wall", wall, 0.18f, 0f, "T_StoneBlocks_Albedo", "T_StoneBlocks_Normal", 1f),
                Floor = Lit(folder, $"M_{d.name}_Floor", floor, 0.28f, 0f, "T_Flagstone_Albedo", "T_Flagstone_Normal", 0.9f),
                Trim = Lit(folder, $"M_{d.name}_Trim", trim, 0.32f, 0f, "T_StonePlain_Albedo", "T_StonePlain_Normal", 0.7f),
                Accent = Magic(folder, $"M_{d.name}_Accent", Color.Lerp(trim, Void, 0.5f), d.accent, 1f, 0.35f, 0.18f, 0.3f),
                Window = Magic(folder, $"M_{d.name}_Window", Void, Color.Lerp(d.accent, NightmarePurple, 0.5f) * 0.22f, 1f, 0.2f, 0.1f, 0f),
            };
        }

        public Material Metal => Lit("Props", "M_AgedBronze", ProjectSetup.Hex("8C6A4A"), 0.55f, 0.75f);
        public Material DarkMetal => Lit("Props", "M_DarkIron", ProjectSetup.Hex("3A3046"), 0.45f, 0.8f);
        public Material Wood => Lit("Props", "M_DarkWood", ProjectSetup.Hex("4A3340"), 0.25f, 0f, "T_StonePlain_Albedo", null);
        public Material TabletStone => Lit("Props", "M_TabletStone", ProjectSetup.Hex("5A4C78"), 0.22f, 0f, "T_StonePlain_Albedo", "T_StonePlain_Normal", 0.6f);
        public Material PedestalStone => Lit("Props", "M_PedestalStone", ProjectSetup.Hex("A497BE"), 0.35f, 0f, "T_StonePlain_Albedo", "T_StonePlain_Normal", 0.6f);
        public Material Rubble => Lit("Props", "M_Rubble", ProjectSetup.Hex("5E5276"), 0.15f, 0f, "T_StonePlain_Albedo", "T_StonePlain_Normal", 1f);
        public Material ElevatorCab => Lit("Props", "M_ElevatorCab", ProjectSetup.Hex("6A5890"), 0.45f, 0.45f);
        public Material ElevatorGlow => Magic("Props", "M_ElevatorGlow", NightmarePurple, DreamViolet * 1.8f, 1f, 0.4f, 0.1f, 0f);
        public Material ElevatorHeaderGold(Color textColor)
        {
            const string shader = "Universal Render Pipeline/Unlit";
            var material = Get("Props", "M_ElevatorHeaderGold", shader, m => { });
            material.shader = LoadShader(shader);
            material.SetColor("_BaseColor", textColor);
            UnityEditor.EditorUtility.SetDirty(material);
            return material;
        }
        public Material Flame => Particle("M_Flame", "T_Particle_Soft", new Color(0.75f, 0.5f, 1f, 1f), true);
        public Material Wax => Lit("Decor", "M_Wax", ProjectSetup.Hex("D8CCE6"), 0.35f, 0f);
        public Material Water => Lit("Decor", "M_DarkWater", ProjectSetup.Hex("1E1838"), 0.97f, 0.1f);
        public Material DecorCrystal => Magic("Decor", "M_DecorCrystal", ProjectSetup.Hex("5A3A8C"), ProjectSetup.Hex("9B5FD0") * 0.55f, 1f, 0.5f, 0.3f, 0.5f);
        public Material VoidCrystal => Magic("Decor", "M_VoidCrystal", Void, ProjectSetup.Hex("7A2FC4") * 0.8f, 1f, 1.1f, 0.45f, 0.6f);
        public Material ChestInterior => Magic("Props", "M_ChestInterior", Void, HopeOrange * 0.4f, 1f, 0.8f, 0.3f, 0f);

        /// <summary>The symbol and engraving glow driven by FloorKnowledgeView (emission set per renderer).</summary>
        public Material KnowledgeAccent => Lit("Props", "M_KnowledgeAccent", ProjectSetup.Hex("2A1F40"), 0.6f, 0.2f, null, null, 1f, DreamViolet);

        public Material Glass => Get("Props", "M_ElixirGlass", LitShader, m =>
        {
            m.SetColor("_BaseColor", new Color(0.85f, 0.8f, 1f, 0.28f));
            m.SetFloat("_Smoothness", 0.95f);
            MakeTransparent(m, false);
            m.SetShaderPassEnabled("SHADOWCASTER", false);
        });

        /// <summary>Elixir liquid. Every unused elixir shares this single material, so all look identical.</summary>
        public Material ElixirLiquid => Magic("Props", "M_ElixirLiquid", DreamViolet, DiscoveryPink, 0.55f, 1.4f, 0.2f, 0.6f);

        public Material ArtifactCore => Magic("Props", "M_ArtifactCore", NightmarePurple, DiscoveryPink * 1.2f, 1.4f, 0.9f, 0.25f, 1f);

        public Material Gem(string gemName)
        {
            foreach (var g in ProjectSetup.Gems)
            {
                if (g.name == gemName)
                {
                    return Get("Gems", "M_Gem_" + gemName, BuildPaths.MagicShader, m =>
                    {
                        m.SetColor("_BaseColor", g.baseColor);
                        m.SetColor("_EmissionColor", g.glow);
                        m.SetFloat("_EmissionStrength", 0.75f);
                        m.SetFloat("_PulseSpeed", 1.2f);
                        m.SetFloat("_PulseAmount", 0.25f);
                        m.SetFloat("_RimPower", 2f);
                        m.SetFloat("_RimStrength", 0.9f);
                        m.SetFloat("_Smoothness", 0.92f);
                    });
                }
            }

            throw new System.ArgumentException(gemName);
        }

        // ----- Sanctuary and Floor 21 -----

        public Material SanctuaryStoneDormant => Lit("Sanctuary", "M_SanctuaryStone", ProjectSetup.Hex("6E6188"), 0.3f, 0f, "T_StonePlain_Albedo", "T_StonePlain_Normal", 0.8f);

        /// <summary>Golden inlay of the sanctuary; its emission is animated from dark to warm by the restore clip.</summary>
        public Material SanctuaryInlay => Lit("Sanctuary", "M_SanctuaryInlay", ProjectSetup.Hex("6B5A3A"), 0.7f, 0.85f, null, null, 1f, Color.black);

        public Material SanctuaryHalo => Magic("Sanctuary", "M_SanctuaryHalo", ProjectSetup.Hex("E9C98C"), ClarityYellow * 2.2f, 1.5f, 0.5f, 0.15f, 1.2f);

        public Material MonumentStone => Lit("FinalChamber", "M_MonumentStone", ProjectSetup.Hex("7A6C98"), 0.3f, 0f, "T_StonePlain_Albedo", "T_StonePlain_Normal", 1f);

        /// <summary>Monument crystal; Monument.cs drives _EmissionColor per renderer.</summary>
        public Material MonumentCrystal => Lit("FinalChamber", "M_MonumentCrystal", ProjectSetup.Hex("3A3050"), 0.9f, 0.1f, null, null, 1f, Color.black);

        public Material PlatformDisc => Lit("FinalChamber", "M_AscensionDisc", ProjectSetup.Hex("4A3E62"), 0.6f, 0.4f, null, null, 1f, Color.black);

        public Material Floor21Stone => Lit("FinalChamber", "M_FoundationStone", ProjectSetup.Hex("5E527E"), 0.25f, 0f, "T_Flagstone_Albedo", "T_Flagstone_Normal", 1f);

        public Material Floor21Wall => Lit("FinalChamber", "M_FoundationWall", ProjectSetup.Hex("54467A"), 0.15f, 0f, "T_StoneBlocks_Albedo", "T_StoneBlocks_Normal", 1f);

        // ----- Shader Graph effects -----

        public Material Veil => Get("Effects", "M_WisdomVeil", BuildPaths.VeilShader, m =>
        {
            m.SetColor("_BaseTint", new Color(0.56f, 0.46f, 0.86f, 1f));
            m.SetFloat("_IridescenceStrength", 0.38f);
            m.SetFloat("_IridescenceScale", 0.55f);
            m.SetFloat("_SwirlSpeed", 0.08f);
            m.SetFloat("_FresnelPower", 1.6f);
            m.SetFloat("_Brightness", 1.1f);
            m.SetFloat("_Dissolve", 0f);
            m.SetColor("_EdgeColor", DiscoveryPink * 3f);
            m.SetFloat("_EdgeWidth", 0.08f);
            m.SetFloat("_Highlight", 0f);
            m.SetColor("_HighlightColor", HopeOrange * 1.6f);
            m.SetFloat("_WobbleAmount", 0.03f);
        });

        /// <summary>Magical barrier in the sector gates: the veil shader, deeper and calmer so it never reads as a throw target.</summary>
        public Material GateBarrier => Get("Effects", "M_SectorGateBarrier", BuildPaths.VeilShader, m =>
        {
            m.SetColor("_BaseTint", new Color(0.34f, 0.22f, 0.6f, 1f));
            m.SetFloat("_IridescenceStrength", 0.16f);
            m.SetFloat("_IridescenceScale", 0.8f);
            m.SetFloat("_SwirlSpeed", 0.05f);
            m.SetFloat("_FresnelPower", 2.2f);
            m.SetFloat("_Brightness", 0.8f);
            m.SetFloat("_Dissolve", 0f);
            m.SetColor("_EdgeColor", HopeOrange * 2.5f);
            m.SetFloat("_EdgeWidth", 0.06f);
            m.SetFloat("_Highlight", 0f);
            m.SetColor("_HighlightColor", HopeOrange);
            m.SetFloat("_WobbleAmount", 0.015f);
        });

        public Material Haze(string name, Color color, float density, float softness = 0.3f) => Get("Effects", name, BuildPaths.HazeShader, m =>
        {
            m.SetColor("_HazeColor", color);
            m.SetFloat("_Density", density);
            m.SetFloat("_ScrollSpeed", 0.04f);
            m.SetFloat("_NoiseScale", 3f);
            m.SetFloat("_EdgeSoftness", softness);
        });

        public Material ShaftHaze => Haze("M_ShaftHaze", new Color(0.36f, 0.24f, 0.56f, 1f), 1.7f, 0.3f);

        public Material GuidanceWisp => Magic("Effects", "M_GuidanceWisp", ClarityYellow, ClarityYellow * 3f, 1.5f, 3f, 0.3f, 1f);

        public Material HighlightRing => Particle("M_HighlightRing", "T_GlyphRing_Mask", new Color(1f, 0.75f, 0.5f, 0.9f), true);

        public Material GlyphRing => Particle("M_GlyphRing", "T_GlyphRing_Mask", new Color(0.65f, 0.5f, 1f, 0.55f), true);

        public Material LightBeam => Particle("M_LightBeam", "T_LightBeam", new Color(1f, 0.85f, 0.6f, 0.35f), true);

        // ----- Particles -----

        public Material ParticleSoft => Particle("M_Particle_Soft", "T_Particle_Soft", Color.white, true);
        public Material ParticleSpark => Particle("M_Particle_Spark", "T_Particle_Spark", Color.white, true);
        public Material ParticleSmoke => Particle("M_Particle_Smoke", "T_Particle_Smoke", Color.white, false);

        public Material PlayerHandsGlow => Magic("Props", "M_HeldBottleGlow", DreamViolet, DiscoveryPink, 1.2f, 1.4f, 0.2f, 1f);
    }
}
