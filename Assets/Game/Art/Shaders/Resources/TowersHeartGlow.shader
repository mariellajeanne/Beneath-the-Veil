// soft additive glow around the Tower's Heart (and the burst flash). Drawn on a larger copy of a
// closed mesh: brightest where it faces the viewer, falling smoothly to nothing at its silhouette, so it reads as
// a luminous volume rather than a hard shell. Colour drifts through the six gemstones' palette.
Shader "Hidden/BeneathTheVeil/TowersHeartGlow"
{
    Properties
    {
        _Strength ("Strength", Float) = .5
        _Falloff ("Falloff", Float) = 2
        _Tint ("Tint (rgb) and palette mix (a)", Color) = (1, 1, 1, 1)
        _Hue ("Hue offset", Float) = 0
        _Hollow ("Hollow corona (0 = solid glow)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "TowersHeartGlow"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend One One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "TowersHeartCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Strength, _Falloff, _Hue, _Hollow;
                half4 _Tint;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; float3 p : TEXCOORD2; float3 world : TEXCOORD3; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world); o.world = world;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.viewWS = GetWorldSpaceViewDir(world);
                o.p = input.positionOS.xyz;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float facing = saturate(dot(normalize(i.normalWS), normalize(i.viewWS)));
                float a = pow(facing, _Falloff) * _Strength;
                // a hollow corona leaves the crystal's own colours untouched in front of it and glows
                // around its silhouette instead, in the vivid six-gem colours (never adding up to white over the core).
                a *= lerp(1, smoothstep(.98, .55, facing), _Hollow);
                float band = dot(i.p, float3(.4, .7, .3)) + _Time.y * .1 + _Hue;
                float3 c = lerp(_Tint.rgb, lerp(HeartPalette(band), HeartVivid(band), _Hollow), _Tint.a);
                return half4(c * a * (1 - HeartMist(i.world)), 0);
            }
            ENDHLSL
        }
    }
}
