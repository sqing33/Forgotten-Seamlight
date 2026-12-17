// 浮世绘专属平透材质:浪帘、浪沫与预警帘共用。
// 共享的 CombatVisualKit 靠 Shader.Find 取 URP Unlit,独立包里取不到;这里随 Resources 进包。
Shader "Shards/UkiyoFlat"
{
    Properties
    {
        _BaseColor ("Base Colour (alpha blended)", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _PaperNoise ("Paper Noise", 2D) = "gray" {}
        _PaperGrain ("Paper Grain", Range(0, 0.5)) = 0.12
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
        }
        Pass
        {
            Name "UkiyoFlat"
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _PaperGrain;
            CBUFFER_END
            TEXTURE2D(_PaperNoise); SAMPLER(sampler_PaperNoise);
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half grain = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, i.uv).r - 0.5;
                half3 rgb = _BaseColor.rgb * (1.0 + grain * _PaperGrain * 2.0);
                return half4(rgb, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
