// Refinements 186, 192, 194, 195, 197: the Tower's Heart stone shell, carved from the same stone as its pedestal.
// Surface: the pedestal's own material (M_MonumentStone: plain stone albedo + normal map, tint, smoothness), mapped
// triplanar in the piece's own space (so it stays on the stone as fragments tumble) and lit by URP like the pedestal.
// Low-poly: flat facets (the mesh has one normal per face).
// Cracks (197): a real fracture network along the facet edges of the shell. Each edge carries when its crack starts
// and finishes growing along it (from one end to the other), its weight (main seam or thinner branch) and direction;
// the crack draws only up to its growing tip, then widens and brightens with age and with the inner pressure.
// Dissolve: burst pieces vanish with a glowing magical edge. Consume (195): stone taken by the light at the top.
Shader "Hidden/BeneathTheVeil/TowersHeartStone"
{
    Properties
    {
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (0.478, 0.424, 0.596, 1)
        _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        _Smoothness ("Smoothness", Range(0, 1)) = 0.3
        _TexScale ("Texture tiles per unit", Float) = 1
        _Pedestal ("Pedestal mode (mesh position mapping, no cracks)", Float) = 0
        _CrackTime ("Crack clock (seconds)", Float) = -100
        _Pressure ("Inner pressure (0-1)", Range(0, 1)) = 0
        _Glow ("Crack glow (HDR)", Float) = 0
        _Dissolve ("Dissolve (0-1)", Range(0, 1)) = 0
        _Consume ("Consumed by light (0-1)", Range(0, 1)) = 0
        _Hue ("Hue offset", Float) = 0
        _RecordedFractures ("Fixed recorded events", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TowersHeartCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _BumpScale, _Smoothness, _TexScale, _Pedestal, _CrackTime, _Pressure, _Glow, _Dissolve, _Consume, _Hue, _RecordedFractures;
        CBUFFER_END

        // Dissolve: noise-driven; when consumed by the light, the top goes first, as if light pours in from above.
        float DissolveAmount(float3 p, float height, out float field)
        {
            field = Noise3(p * 6.0 + 7.7) * .8 + Noise3(p * 17.0) * .2;
            float consume = _Consume * 1.3 - (1 - height) * .3;
            return max(_Dissolve, consume);
        }
        ENDHLSL

        Pass
        {
            Name "TowersHeartStone"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            struct Attributes
            {
                float4 positionOS : POSITION; float3 normalOS : NORMAL;
                float3 heart : TEXCOORD1;   // position on the whole Heart (the same for every piece), for texture and noise
                float3 edge : TEXCOORD2;    // distance to each of the facet's three edges (edge i is opposite corner i)
                float3 bary : TEXCOORD3;    // barycentric coordinates
                float3 start : TEXCOORD4;   // when each edge's crack starts growing
                float3 finish : TEXCOORD5;  // ... and reaches its far end
                float3 weight : TEXCOORD6;  // crack weight per edge (0 none); negative grows from the other end
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalOS : TEXCOORD1; float3 heart : TEXCOORD2;
                float3 edge : TEXCOORD3; float3 bary : TEXCOORD4; float3 start : TEXCOORD5; float3 finish : TEXCOORD6; float3 weight : TEXCOORD7;
                float fog : TEXCOORD8; float height : TEXCOORD9;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalOS = input.normalOS;
                o.heart = _Pedestal > .5 ? input.positionOS.xyz : input.heart;
                o.edge = input.edge; o.bary = input.bary; o.start = input.start; o.finish = input.finish; o.weight = input.weight;
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.height = _Pedestal > .5 ? saturate(input.positionOS.y) : saturate(input.heart.y * .5 + .5);
                return o;
            }

            // Triplanar sampling in the piece's own space (flat facets pick one dominant projection).
            void Triplanar(float3 p, float3 n, out float3 albedo, out float3 normalOS)
            {
                float3 w = pow(abs(n), 4); w /= (w.x + w.y + w.z);
                float2 uvX = p.zy * _TexScale, uvY = p.xz * _TexScale, uvZ = p.xy * _TexScale;
                albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb * w.x + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb * w.y + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb * w.z;
                float3 tX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                float3 tY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                float3 tZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);
                // Whiteout blend (each projection's tangent-space normal, swizzled back to object space).
                tX = float3(tX.xy + n.zy, abs(tX.z) * n.x);
                tY = float3(tY.xy + n.xz, abs(tY.z) * n.y);
                tZ = float3(tZ.xy + n.xy, abs(tZ.z) * n.z);
                normalOS = normalize(tX.zyx * w.x + tY.xzy * w.y + tZ.xyz * w.z);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 p = i.heart;
                float field;
                float dissolve = DissolveAmount(p, i.height, field);
                if (dissolve > 0) clip(field - dissolve * 1.02);

                // Stone, as the pedestal: tinted albedo, normal map, smoothness, URP lighting.
                float3 nFlat = normalize(i.normalOS), albedo, nOS;
                Triplanar(p, nFlat, albedo, nOS);
                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.normalWS = normalize(TransformObjectToWorldNormal(nOS));
                input.viewDirectionWS = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.fogCoord = i.fog;
                input.bakedGI = SampleSH(input.normalWS);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo * _BaseColor.rgb; surface.alpha = 1; surface.metallic = 0; surface.specular = 0;
                surface.smoothness = _Smoothness; surface.occlusion = 1; surface.normalTS = float3(0, 0, 1);

                // The fracture network: each of this facet's edges may carry a growing crack.
                float crack = 0, bleed = 0, age = 0;
                float jag = Noise3(p * 38.0) - .5, rough = Noise3(p * 13.0);
                [unroll] for (int e = 0; e < 3; e++)
                {
                    float w = abs(i.weight[e]);
                    if (w <= 0) continue;
                    int a = (e + 1) % 3, b = (e + 2) % 3;
                    float along = i.bary[b] / max(1e-5, i.bary[a] + i.bary[b]);
                    if (i.weight[e] < 0) along = 1 - along;
                    float span = max(1e-3, i.finish[e] - i.start[e]);
                    float grown = step(i.start[e], _CrackTime);
                    if (grown <= 0 || along > grown) continue;
                    float since = _CrackTime - lerp(i.start[e], i.finish[e], along);   // how long ago the crack passed here
                    float tip = saturate((grown - along) * 6);                          // a fine point at the growing tip
                    float width = w * (.0022 + .0055 * (_RecordedFractures > .5 ? 1 : saturate(since / 2.5)) + .0045 * _Pressure) * (.35 + .65 * tip) * (.6 + .8 * rough);
                    float d = i.edge[e] + jag * width * 1.1;                            // jagged, irregular boundary
                    float c = 1 - smoothstep(width * .35, width, d);
                    crack = max(crack, c * saturate(.45 + .55 * w));
                    bleed = max(bleed, exp(-max(0, d) / max(.0015, width * 1.6)) * w * saturate(since * 2));
                    age = max(age, since);
                }

                half3 colour = UniversalFragmentPBR(input, surface).rgb;
                // A soft fill from above-front (the chamber's bounce light), so every carved facet reads in the dark.
                float3 nWS = normalize(TransformObjectToWorldNormal(nFlat));
                colour += surface.albedo * (.04 + .2 * saturate(dot(nWS, normalize(float3(-.3, .75, -.6)))));
                float3 energy = HeartVivid(dot(normalize(p + 1e-5), float3(.55, .8, .25)) * .6 + p.y * .4 + _Time.y * .05 + _Hue);
                float hot = _Glow * (1 + 1.2 * _Pressure);
                colour = colour * (1 - saturate(crack * 1.15)) + energy * hot * (crack * (1.2 + .3 * saturate(age)) + bleed * .07);

                // Dissolve and consume: a bright edge just before each part vanishes (magical colours, or the light's gold).
                if (dissolve > 0)
                {
                    float edgeGlow = 1 - smoothstep(0, .07, field - dissolve * 1.02);
                    float3 edgeColour = lerp(HeartVivid(field * 2 + _Time.y * .2 + _Hue), float3(1.6, 1.45, 1.15), saturate(_Consume * 2));
                    colour += edgeColour * edgeGlow * 3.0;
                }
                colour = lerp(colour, float3(1.35, 1.25, 1.05), saturate(_Consume * 1.4) * .55); // whitening in the light
                colour = MixFog(colour, i.fog);
                colour = lerp(colour, float3(1, 1, 1), HeartMist(i.positionWS));
                return half4(colour, 1 - HeartMist(i.positionWS));
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            struct Attributes { float4 positionOS : POSITION; float3 heart : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 heart : TEXCOORD0; float height : TEXCOORD1; float3 world : TEXCOORD2; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz); o.world = TransformObjectToWorld(input.positionOS.xyz);
                o.heart = _Pedestal > .5 ? input.positionOS.xyz : input.heart;
                o.height = _Pedestal > .5 ? saturate(input.positionOS.y) : saturate(input.heart.y * .5 + .5);
                return o;
            }

            half Frag(Varyings i) : SV_Target
            {
                float field;
                float dissolve = DissolveAmount(i.heart, i.height, field);
                if (dissolve > 0) clip(field - dissolve * 1.02);
                return 0;
            }
            ENDHLSL
        }
    }
}
