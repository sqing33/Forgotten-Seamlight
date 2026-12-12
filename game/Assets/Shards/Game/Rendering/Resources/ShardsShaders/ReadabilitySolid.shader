// 可读性着色器:小型立体网格(敌我投射物、拾取物的发光体)。design.md D16。
//
// 两遍:反向外壳画对比描边;本体按"朝向镜头的程度"从高亮芯过渡到主色。不受光照、雾、风格化影响。
// 颜色来自全局色表,材质上没有颜色属性。排在透明队列里(但写深度、不混合),
// 这样它们总是画在场景和任何"透明物体之前"的全屏效果之后。
Shader "Shards/Readability/Solid"
{
    Properties
    {
        _Role ("Role (index into the global colour table)", Float) = 2
        _CoreSize ("Core Size (0..1)", Range(0, 1)) = 0.2
        _CoreSoftness ("Core Softness", Range(0.005, 0.5)) = 0.06
        _OutlineWidth ("Outline Width (pixels at 1080p)", Range(0, 8)) = 2.5
        _OutlineMaxWorld ("Outline Max World Width (m)", Float) = 0.06
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-10"
            "RenderType" = "Opaque"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Assets/Shards/Game/Rendering/Shaders/ShardsReadability.hlsl"
        #include "Assets/Shards/Game/Rendering/Shaders/ShardsOutline.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Role;
            float _CoreSize;
            float _CoreSoftness;
            float _OutlineWidth;
            float _OutlineMaxWorld;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ReadabilityHull"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ZWrite On
            ZTest LEqual
            Cull Front

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex HullVertex
            #pragma fragment HullFragment
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings HullVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 outlineNormal = ShardsOutlineNormalOS(input.normalOS, input.tangentOS);
                output.positionCS = ShardsOutlinePositionCS(input.positionOS.xyz, outlineNormal, _OutlineWidth, _OutlineMaxWorld);
                return output;
            }

            half4 HullFragment(Varyings input) : SV_Target
            {
                return half4(GetReadabilityColors(_Role).edge, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ReadabilityBody"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex BodyVertex
            #pragma fragment BodyFragment
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings BodyVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 BodyFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normalWS = normalize(input.normalWS);
                half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                // 0 = 正对镜头的中心,1 = 轮廓。
                half rim = 1.0 - saturate(dot(normalWS, viewWS));
                ReadabilityColors colors = GetReadabilityColors(_Role);
                half coreEdge = _CoreSize;
                half fill = smoothstep(coreEdge - _CoreSoftness, coreEdge + _CoreSoftness, rim);
                return half4(lerp(colors.core, colors.fill, fill), 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
