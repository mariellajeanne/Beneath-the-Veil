Shader "Hidden/BeneathTheVeil/HeartEnergy"
{
    Properties { _Trail ("Tapered trail", Float)=0 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "TowersHeartCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Trail;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float4 colour:COLOR; float4 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float4 colour:COLOR; float3 uv:TEXCOORD0; float3 world:TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings o;o.world=TransformObjectToWorld(input.positionOS.xyz);o.positionCS=TransformWorldToHClip(o.world);
                o.colour=input.colour;o.uv=input.uv.xyz;return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float2 p=i.uv.xy*2-1;float radius=length(p),seed=frac(i.uv.z*13.71);
                float glow=exp(-radius*radius*4)*.16;
                float core=exp(-radius*radius*24);
                float diamond=1-smoothstep(.36,.72,abs(p.x)+abs(p.y));
                float star=pow(saturate(1-abs(p.x)*2),16)*pow(saturate(1-abs(p.y)),2)
                          +pow(saturate(1-abs(p.y)*2),16)*pow(saturate(1-abs(p.x)),2);
                float shape=seed<.32?core:seed<.64?max(core,diamond):max(core,star*1.3);
                float twinkle=.72+.28*sin(_Time.y*(4+seed*9)+seed*43);
                float alpha=(shape+glow)*i.colour.a*twinkle;
                if(_Trail>.5)alpha=exp(-p.x*p.x*12)*i.colour.a*.8;
                float nearby=smoothstep(.16,.65,distance(GetCameraPositionWS(),i.world));
                float visibility=nearby*(1-HeartMist(i.world));
                // Pearlescent hot head, pastel shoulders and a narrow luminous wake rather than a flat soft blob.
                float3 colour=lerp(i.colour.rgb,float3(1, .97, 1),core*.8);
                return half4(colour*3.6,alpha*visibility);
            }
            ENDHLSL
        }
    }
}
