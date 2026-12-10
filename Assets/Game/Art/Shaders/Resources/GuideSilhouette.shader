// the guided tutorial's outer glow around a physical objective, following its on-screen silhouette.
// Pass 0 draws the objective's visible pixels into a mask (depth-tested against the scene, so only what the player
// can see counts). Pass 1 blurs the mask (separable, at half resolution). Pass 2 composites a thin bright anti-aliased
// line hugging the silhouette and a soft feathered glow fading outward, only OUTSIDE the silhouette: the object's
// own surface, textures and inscriptions are never covered.
Shader "Hidden/BeneathTheVeil/GuideSilhouette"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "GuideSilhouetteMask"
            Cull Off
            ZWrite Off
            ZTest LEqual
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target { return half4(1, 1, 1, 1); }
            ENDHLSL
        }

        Pass
        {
            Name "GuideSilhouetteBlur"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlur
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _GuideBlurStep; // xy: one tap, in UV

            half4 FragBlur(Varyings input) : SV_Target
            {
                // Gaussian, sigma = 2 taps, 13 taps.
                const half weights[7] = { 0.1997h, 0.1762h, 0.1211h, 0.0648h, 0.0270h, 0.0088h, 0.0022h };
                float2 uv = input.texcoord;
                half sum = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).r * weights[0];
                [unroll] for (int k = 1; k < 7; k++)
                {
                    float2 offset = _GuideBlurStep.xy * k;
                    sum += (SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + offset).r
                          + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - offset).r) * weights[k];
                }
                return half4(sum, sum, sum, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "GuideSilhouetteComposite"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_GuideMask);
            TEXTURE2D(_GuideGlow);
            float4 _GuideTexel;   // xy: one full-resolution pixel in UV; z: outline radius in pixels
            half4 _GuideColor;    // rgb: warm gold; a: strength (fades and breathes)

            half4 FragComposite(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);
                half inside = SAMPLE_TEXTURE2D(_GuideMask, sampler_PointClamp, uv).r;
                half outside = 1 - inside;
                // The thin solid line: how much of the silhouette lies within a couple of pixels (anti-aliased).
                half cover = 0;
                [unroll] for (int k = 0; k < 12; k++)
                {
                    float angle = k * (6.2831853 / 12);
                    cover += SAMPLE_TEXTURE2D(_GuideMask, sampler_LinearClamp, uv + float2(cos(angle), sin(angle)) * _GuideTexel.xy * _GuideTexel.z).r;
                }
                half rim = saturate(cover / 12 * 3) * outside;
                // The feathered glow: the blurred silhouette is about one half at its edge and falls away outward.
                half blurred = SAMPLE_TEXTURE2D(_GuideGlow, sampler_LinearClamp, uv).r;
                half glow = saturate(blurred * 2.2);
                glow = glow * sqrt(glow) * outside;
                half strength = _GuideColor.a;
                color.rgb = lerp(color.rgb, _GuideColor.rgb, saturate(rim * .95 * strength));
                color.rgb = lerp(color.rgb, _GuideColor.rgb, saturate(glow * .45 * strength));
                color.rgb += _GuideColor.rgb * glow * .35 * strength;
                return color;
            }
            ENDHLSL
        }
    }
}
