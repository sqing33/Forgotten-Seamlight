// 赛璐璐着色器:角色与敌人。design.md D16,规格 shard-worlds"田园世界"。
//
// - 两到三阶色阶(_ToneSteps),色阶之间是窄的抗锯齿过渡,不是渐变;
// - 阴影不是变暗而是乘一个偏蓝紫的阴影色(_ShadowTint);
// - 反向外壳法的深棕色细描边(第二遍),宽度以屏幕像素计,三个视角档位下粗细一致;
// - 接收主光的实时阴影,自己也投影;
// - 底色 = _BaseColor × 顶点色 × 底图。没有贴图和 UV 的平涂模型只靠顶点色与 _BaseColor 上色;
// - 蒙皮网格直接可用(描边用的平滑法线存在切线通道里,随蒙皮变换)。
// 只算主光:田园世界只有一盏方向光。
Shader "Shards/Cel"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap ("Base Map (optional)", 2D) = "white" {}
        _VertexColorAmount ("Vertex Colour Amount", Range(0, 1)) = 1

        _ShadowTint ("Shadow Tint (multiplied in shadow)", Color) = (0.58, 0.55, 0.82, 1)
        _ToneSteps ("Tone Steps (2 or 3)", Range(2, 3)) = 3
        _ShadowThreshold ("Shadow Threshold", Range(0, 1)) = 0.42
        _MidThreshold ("Mid Tone Threshold", Range(0, 1)) = 0.6
        _MidBlend ("Mid Tone Position (0 = shadow, 1 = lit)", Range(0, 1)) = 0.55
        _StepSoftness ("Step Softness", Range(0.001, 0.2)) = 0.012
        [ToggleUI] _ReceiveShadows ("Receive Shadows", Float) = 1

        _EmissionColor ("Emission", Color) = (0, 0, 0, 1)

        _OutlineColor ("Outline Color", Color) = (0.24, 0.14, 0.08, 1)
        _OutlineWidth ("Outline Width (pixels at 1080p)", Range(0, 8)) = 2.2
        _OutlineMaxWorld ("Outline Max World Width (m)", Float) = 0.04

        _PaperGrain ("Paper Grain", Range(0, 0.5)) = 0.05
        [NoScaleOffset] _PaperNoise ("Paper Noise (generated)", 2D) = "gray" {}
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
            "RenderType" = "Opaque"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadowTint;
            half4 _EmissionColor;
            half4 _OutlineColor;
            half _VertexColorAmount;
            half _ToneSteps;
            half _ShadowThreshold;
            half _MidThreshold;
            half _MidBlend;
            half _StepSoftness;
            half _ReceiveShadows;
            half _OutlineWidth;
            half _OutlineMaxWorld;
            half _PaperGrain;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "CelForward"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CelVertex
            #pragma fragment CelFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Shards/Game/Rendering/Shaders/ShardsStyle.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half3 tint : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings CelVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                half3 vertexColor = ShardsVertexColorToLinear(input.color.rgb);
                output.tint = _BaseColor.rgb * lerp(half3(1.0, 1.0, 1.0), vertexColor, _VertexColorAmount);
                return output;
            }

            half4 CelFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 base = input.tint * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                half3 normalWS = normalize(input.normalWS);

                Light mainLight = GetMainLight();
                half3 lightColor = min(mainLight.color, half3(1.25, 1.25, 1.25));

                // 色阶的输入:半兰伯特,再被投下来的阴影压低。
                half ramp = dot(normalWS, mainLight.direction) * 0.5 + 0.5;
                if (_ReceiveShadows > 0.5)
                {
                    ramp = min(ramp, ShardsMainLightShadow(input.positionWS));
                }
                ramp *= ShardsMainLightPresence(mainLight.color);

                // 抗锯齿的硬台阶:过渡宽度取"设定的柔度"与"一个像素"里较大的那个。
                half softness = max(_StepSoftness, fwidth(ramp));
                half shadowStep = smoothstep(_ShadowThreshold - softness, _ShadowThreshold + softness, ramp);
                half midStep = smoothstep(_MidThreshold - softness, _MidThreshold + softness, ramp);
                half tone = _ToneSteps > 2.5
                    ? lerp(shadowStep * _MidBlend, 1.0, midStep)
                    : shadowStep;

                half3 lit = base * lightColor;
                half3 shadow = base * _ShadowTint.rgb;
                half3 color = lerp(shadow, lit, tone) + _EmissionColor.rgb;

                // 很轻的纸纹,让角色和背景落在同一张纸上。
                color *= 1.0 - ShardsPaperGrain(input.positionCS) * _PaperGrain;

                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "CelOutline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ZWrite On
            ZTest LEqual
            Cull Front

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #pragma multi_compile_instancing

            #include "Assets/Shards/Game/Rendering/Shaders/ShardsOutline.hlsl"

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

            Varyings OutlineVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 outlineNormal = ShardsOutlineNormalOS(input.normalOS, input.tangentOS);
                output.positionCS = ShardsOutlinePositionCS(input.positionOS.xyz, outlineNormal, _OutlineWidth, _OutlineMaxWorld);
                return output;
            }

            half4 OutlineFragment(Varyings input) : SV_Target
            {
                return half4(_OutlineColor.rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShardsShadowCasterVertex
            #pragma fragment ShardsShadowCasterFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Assets/Shards/Game/Rendering/Shaders/ShardsDepthPasses.hlsl"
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
            #pragma target 3.5
            #pragma vertex ShardsDepthOnlyVertex
            #pragma fragment ShardsDepthOnlyFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Assets/Shards/Game/Rendering/Shaders/ShardsDepthPasses.hlsl"
            ENDHLSL
        }
    }

    Fallback Off
}
