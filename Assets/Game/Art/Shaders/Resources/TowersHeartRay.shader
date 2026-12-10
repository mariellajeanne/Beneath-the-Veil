// a shaft of magical light escaping through a crack in the Tower's Heart. Drawn on two crossed quads
// (u across, v along the ray from the crack outward): bright and narrow at the crack, softening and fading toward
// its tip, with a faint flowing shimmer. Additive, in its own gemstone colour.
Shader "Hidden/BeneathTheVeil/TowersHeartRay"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _Strength ("Strength", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "TowersHeartRay"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "TowersHeartCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Strength;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float side : TEXCOORD1; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.uv = input.uv;
                // Quads seen edge-on fade out, so the cross never shows as a hard line.
                float3 n = normalize(TransformObjectToWorldNormal(input.normalOS));
                o.side = abs(dot(n, normalize(GetWorldSpaceViewDir(world))));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float across = abs(i.uv.x * 2 - 1);
                float v = i.uv.y;
                float narrow = lerp(.35, 1, v);                       // narrow at the crack, spreading outward
                float body = saturate(1 - across / narrow);
                body = body * body * (3 - 2 * body);
                float core = pow(body, 6) * .8;                        // a brighter thread down the middle
                float along = pow(1 - v, 1.6) * smoothstep(0, .06, v); // fades toward the tip
                float shimmer = .8 + .2 * sin(v * 18 - _Time.y * 9);
                float a = (body * .6 + core) * along * shimmer * _Strength * smoothstep(.05, .45, i.side);
                return half4(KeepHue(_Color.rgb, 1.2) * a, 0);
            }
            ENDHLSL
        }
    }
}
