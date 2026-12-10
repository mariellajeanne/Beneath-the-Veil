Shader "Hidden/BeneathTheVeil/TitleUiBlur"
{
    Properties { _MainTex("Live UI",2D)="white"{} _BlurPixels("Softness",Float)=0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;float _BlurPixels;
            struct Attributes {float4 positionOS:POSITION;float2 uv:TEXCOORD0;half4 colour:COLOR;};
            struct Varyings {float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;half4 colour:COLOR;};
            Varyings Vert(Attributes i){Varyings o;o.positionCS=TransformObjectToHClip(i.positionOS.xyz);o.uv=i.uv;o.colour=i.colour;return o;}
            half4 Frag(Varyings i):SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv)*i.colour.a;
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment Gaussian
            #include "UnityCG.cginc"
            sampler2D _MainTex;float4 _MainTex_TexelSize;float4 _BlurStep;
            half4 Gaussian(v2f_img i):SV_Target
            {
                const half weights[7]={.1997h,.1762h,.1211h,.0648h,.0270h,.0088h,.0022h};
                half4 c=tex2D(_MainTex,i.uv)*weights[0];
                [unroll]for(int k=1;k<7;k++)
                {
                    float2 offset=_MainTex_TexelSize.xy*_BlurStep.xy*k;
                    c+=(tex2D(_MainTex,i.uv+offset)+tex2D(_MainTex,i.uv-offset))*weights[k];
                }
                return c;
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment Composite
            #include "UnityCG.cginc"
            sampler2D _MainTex;sampler2D _WorldTex;
            half4 Composite(v2f_img i):SV_Target
            {
                half4 ui=tex2D(_MainTex,i.uv);half3 world=tex2D(_WorldTex,i.uv).rgb;
                return half4(ui.rgb+world*(1-ui.a),1);
            }
            ENDHLSL
        }
    }
}
