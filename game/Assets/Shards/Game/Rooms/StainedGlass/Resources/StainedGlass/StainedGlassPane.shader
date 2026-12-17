// 彩色玻璃世界的半透明玻璃:分格彩窗、门芯与棱镜座镶片。
// 非光照透明面片:颜色 × 自发光 + 边缘反光(rim),不写深度、双面渲染。
// 光路的光带与地面光池用 Shards/StainedGlassGlow(加法混合),两者都归本世界专属。
Shader "Shards/StainedGlassPane"
{
    Properties
    {
        _Color ("Tint", Color) = (0.76, 0.16, 0.22, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.62
        _Emission ("Emission", Range(0, 4)) = 1.15
        _Sheen ("Edge Sheen", Range(0, 1)) = 0.3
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
            Name "StainedGlassPane"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PaneVertex
            #pragma fragment PaneFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
            };
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Alpha;
                float _Emission;
                float _Sheen;
            CBUFFER_END

            Varyings PaneVertex(Attributes v)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionHCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                return o;
            }
            half4 PaneFragment(Varyings i) : SV_Target
            {
                float3 normal = normalize(i.normalWS);
                float3 view = normalize(i.viewWS);
                float rim = pow(1.0 - saturate(dot(normal, view)), 2.0);
                float3 rgb = _Color.rgb * _Emission + rim * _Sheen;
                return half4(half3(rgb), _Color.a * _Alpha);
            }
            ENDHLSL
        }
    }
}
