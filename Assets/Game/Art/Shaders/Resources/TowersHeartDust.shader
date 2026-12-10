// soft stone dust for the liftoff (alpha-blended particle puffs, lit only by their own tint so they
// read as grey-violet dust in the chamber's light, never as glowing magic). Colour and fade come from the particle.
Shader "Hidden/BeneathTheVeil/TowersHeartDust"
{
    Properties
    {
        _Tint ("Tint", Color) = (.45, .41, .5, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "TowersHeartDust"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "TowersHeartCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float seed : TEXCOORD1; float fog : TEXCOORD2; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.color = input.color; o.uv = input.uv.xy; o.seed = input.uv.z;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 c = i.uv * 2 - 1;
                float r = length(c);
                float billow = Noise3(float3(c * 2.2, i.seed * 13.0)) * .55 + Noise3(float3(c * 5.0, i.seed * 7.0 + 3)) * .25;
                float a = saturate(1 - r * (1.1 - billow * .5));
                a = a * a * i.color.a * .8;
                float3 colour = _Tint.rgb * i.color.rgb * (.75 + .35 * billow);
                colour = MixFog(colour, i.fog);
                return half4(colour, a);
            }
            ENDHLSL
        }
    }
}
