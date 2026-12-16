// 光路表现:空中光带与地面光池。加法混合,颜色 × 顶点色 × 强度;
// 顶点色 alpha 承担宽度方向的淡出,网格自带顶点色。
Shader "Shards/StainedGlassGlow"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Range(0, 4)) = 1
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderPipeline" = "UniversalPipeline"
        }
        Pass
        {
            Name "StainedGlassGlow"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            Cull Off
            Blend One One
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GlowVertex
            #pragma fragment GlowFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
            };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float4 color : COLOR;
            };
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
            CBUFFER_END

            Varyings GlowVertex(Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                return o;
            }
            half4 GlowFragment(Varyings i) : SV_Target
            {
                half3 rgb = i.color.rgb * _Color.rgb * (_Intensity * i.color.a);
                return half4(rgb, 0);
            }
            ENDHLSL
        }
    }
}
