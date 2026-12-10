// Polished faceted crystal: Veil colours, soft specular lighting and selective lavender edge shine.
Shader "Hidden/BeneathTheVeil/TowersHeartCore"
{
    Properties
    {
        _Intensity ("Colour intensity", Float) = 1
        _MaxBright ("Brightest channel", Float) = 1.35
        _Swirl ("Swirl speed", Float) = .15
        _Hue ("Hue offset", Float) = 0
        _Fade ("Consumed by light (0-1)", Range(0, 1)) = 0
        _Saturation ("Saturation boost", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TowersHeartCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Intensity, _MaxBright, _Swirl, _Hue, _Fade, _Saturation;
        CBUFFER_END
        float FadeField(float3 p) { return Noise3(p * 5.0 + 3.3) * .75 + Noise3(p * 15.0) * .25; }
        float FadeAmount(float3 p) { return _Fade * 1.3 - (1 - saturate(p.y + .5)) * .3; }
        ENDHLSL

        Pass
        {
            Name "TowersHeartCore"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float3 bary : TEXCOORD3; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; float3 p : TEXCOORD2; float3 nOS : TEXCOORD3; float3 bary : TEXCOORD4; float3 world : TEXCOORD5; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world); o.world = world;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.viewWS = GetWorldSpaceViewDir(world);
                o.p = input.positionOS.xyz; o.nOS = input.normalOS; o.bary = input.bary;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                clip(.9999 - HeartMist(i.world)); // Fully consumed crystal must not leave an invisible depth occluder.
                float fadeField = FadeField(i.p), fade = FadeAmount(i.p);
                if (_Fade > 0) clip(fadeField - fade);
                float3 n = normalize(i.normalWS), v = normalize(i.viewWS);
                float facing = saturate(dot(n, v));
                float t = _Time.y * _Swirl;
                // Flowing bands across the crystal; each facet is offset in the palette by its own orientation.
                float3 q = i.p * 2.2;
                float facet = dot(normalize(i.nOS), float3(1.7, 2.3, 1.1)) * .18;
                float warp = Noise3(q + float3(0, t * 1.7, t)) * 1.2 + Noise3(q * 2.3 - t) * .4;
                float band = dot(i.p, float3(.6, 1.0, .35)) * 1.1 + warp + t + _Hue + facet;
                float3 colour = HeartVivid(band);
                // Facet shading: flat light from above-front plus the viewing angle, so neighbouring facets differ.
                float key = saturate(dot(n, normalize(float3(.3, .85, -.45)))) * .45 + .55;
                float shade = key * (.62 + .38 * facing);
                // Barycentrics locate edges; sparse facet lighting decides which ones catch a faint shine.
                float edgeDist = min(i.bary.x, min(i.bary.y, i.bary.z));
                float edge = 1 - smoothstep(.006, .028, edgeDist);
                float rim = pow(1 - facing, 2.5);
                // Facet lighting carries the shape; only a few glancing edges/corners catch extra shine.
                float3 lightDirection = normalize(float3(.3, .85, -.45));
                float3 halfDirection = normalize(lightDirection + v);
                float specular = pow(saturate(dot(n, halfDirection)), 24);
                float facetChoice = smoothstep(.48, .88, Hash3(normalize(i.nOS) * 17.3));
                float edgeLight = smoothstep(.25, .85, dot(n, lightDirection)) * facetChoice;
                float corner = smoothstep(.91, .995, max(i.bary.x, max(i.bary.y, i.bary.z)));
                float3 lavenderShine = float3(.78, .64, 1.0);
                float innerLight = .08 + .10 * Noise3(i.p * 4.5 + float3(t * .18, 0, 0));
                float3 result = colour * (shade + innerLight) + lavenderShine *
                    (specular * .55 + edge * edgeLight * .055 + corner * edgeLight * .16 + rim * .12);
                // Saturation held up against the bright awakened grade (it never drifts to pastel).
                float luma = dot(result, float3(.2126, .7152, .0722));
                result = max(0, lerp(luma.xxx, result, _Saturation));
                result = KeepHue(result * _Intensity, _MaxBright);
                if (_Fade > 0) result += float3(1.5, 1.38, 1.1) * (1 - smoothstep(0, .08, fadeField - fade)) * 2.5; // taken by the light
                return half4(lerp(result, float3(1, 1, 1), HeartMist(i.world)), 1 - HeartMist(i.world));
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
            struct Varyings { float4 positionCS : SV_POSITION; float3 p : TEXCOORD0; float3 world : TEXCOORD1; };
            Varyings Vert(float4 positionOS : POSITION) { Varyings o; o.positionCS = TransformObjectToHClip(positionOS.xyz); o.p = positionOS.xyz; o.world = TransformObjectToWorld(positionOS.xyz); return o; }
            half Frag(Varyings i) : SV_Target { if (_Fade > 0) clip(FadeField(i.p) - FadeAmount(i.p)); return 0; }
            ENDHLSL
        }
    }
}
