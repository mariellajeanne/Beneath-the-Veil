// Full-screen water-ripple distortion for the post-elevator dizziness (NauseaRippleFeature).
// Two slow, incommensurate travelling waves per axis give a smooth, organic swim without any
// regular pulse; the image is zoomed in by the wave amplitude so displaced edges never show.
Shader "Hidden/BeneathTheVeil/NauseaRipple"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Blend Off Cull Off

        Pass
        {
            Name "NauseaRipple"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _RippleStrength;
            float _RippleTime;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float t = _RippleTime;
                float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);

                float2 wave;
                wave.x = 0.6 * sin(uv.y * 8.0 + t * 1.55) + 0.4 * sin(uv.y * 13.7 + uv.x * 3.1 - t * 1.07);
                wave.y = 0.6 * sin(uv.x * 6.5 * aspect - t * 1.29) + 0.4 * sin(uv.x * 11.3 * aspect + uv.y * 2.7 + t * 0.83);

                float amplitude = 0.0085 * saturate(_RippleStrength);
                float2 centred = (uv - 0.5) * (1.0 - 2.0 * amplitude) + 0.5;
                float2 sampleUv = centred + wave * float2(amplitude / aspect * 1.4, amplitude);
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, sampleUv);
            }
            ENDHLSL
        }
    }
}
