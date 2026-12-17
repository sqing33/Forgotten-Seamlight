// 木刻版画世界专属场景着色器:地面、墙、掩体、平台与装饰。design.md D16。
// 木刻的刀刻语言是"黑白两级 + 硬边":亮面留白纸色上只余稀疏刀痕,暗面是墨块与排线。
// 一切纹理按世界空间三向投影取样,单位是米(每块平铺 _CarveScale 米),所以房间按比例放大后
// 纹理密度不变,也不会出现拉伸变粗;不含任何按物体 UV 的贴图。
Shader "Shards/Woodcut"
{
    Properties
    {
        [MainColor] _PaperColor ("Paper (lit) Colour", Color) = (0.95, 0.93, 0.88, 1)
        _InkColor ("Ink Colour", Color) = (0.07, 0.065, 0.06, 1)
        _AccentColor ("Accent Colour (vermilion)", Color) = (0.77, 0.19, 0.14, 1)
        _AccentAmount ("Accent Amount", Range(0, 1)) = 0
        _CarveScale ("Carve Scale (m per tile)", Float) = 2.4
        _LineStrength ("Lit Knife Line Strength", Range(0, 1)) = 0.85
        _HatchStrength ("Shadow Hatch Strength", Range(0, 1)) = 0.9
        _ShadeThreshold ("Shade Threshold", Range(0, 1)) = 0.52
        _ShadeSoftness ("Shade Edge Softness", Range(0.005, 0.4)) = 0.03
        _PaperGrain ("Paper Grain", Range(0, 0.5)) = 0.1
        _DistanceWash ("Distance Wash Amount", Range(0, 1)) = 0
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
            half4 _PaperColor;
            half4 _InkColor;
            half4 _AccentColor;
            half _AccentAmount;
            float _CarveScale;
            half _LineStrength;
            half _HatchStrength;
            half _ShadeThreshold;
            half _ShadeSoftness;
            half _PaperGrain;
            half _DistanceWash;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "WoodcutForward"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WoodcutVertex
            #pragma fragment WoodcutFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Shards/Game/Rendering/Shaders/ShardsStyle.hlsl"

            // 远景洗色:由 WorldStyleService 按风格档案的环境设置写入。没写时全为 0,等于关闭。
            half4 _ShardsDistanceWashColor; // rgb 天际色,a 最大洗色量
            float4 _ShardsDistanceWashRange; // x 起始距离,y 1 / (结束距离 - 起始距离)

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
                half3 normalWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WoodcutVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 WoodcutFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 positionWS = input.positionWS;
                half3 normalWS = normalize(input.normalWS);
                float viewDistance = length(GetCurrentViewPosition() - positionWS);
                bool perspective = IsPerspectiveProjection();
                half grain = ShardsPaperGrain(input.positionCS);

                // 世界空间三向投影:按米平铺,基础盒体不用展 UV,放大房间后刀痕密度不变。
                half4 wash = ShardsTriplanarNoise(positionWS, normalWS, _CarveScale);
                half3 an = abs(normalWS);
                float2 plane = (an.y >= an.x && an.y >= an.z)
                    ? positionWS.xz
                    : ((an.x >= an.z) ? positionWS.zy : positionWS.xy);
                float2 meters = plane / max(_CarveScale, 0.05);

                // 刀口刻线:沿一个方向拉长的硬边细线,被低频噪声推得断续、粗细不匀。
                half lineField = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise,
                    float2(meters.x * 0.31 + wash.r * 0.55, meters.y * 2.3 + wash.b * 0.35)).b;
                half lineMask = smoothstep(0.60, 0.635, lineField);

                // 暗面排线:与刻线交叉的斜排线。
                float2 hatchMeters = float2(
                    dot(meters, float2(0.8387, -0.5446)),
                    dot(meters, float2(0.5446, 0.8387)));
                half hatchField = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise,
                    float2(hatchMeters.x * 2.1 + wash.a * 0.4, hatchMeters.y * 0.27 + wash.b * 0.5)).b;
                half hatchMask = smoothstep(0.55, 0.60, hatchField);

                // 两级明暗:亮面留白,暗面墨块;交界被中频噪声推得参差不齐。
                Light mainLight = GetMainLight();
                half lambert = dot(normalWS, mainLight.direction) * 0.5 + 0.5;
                half wobble = (wash.b - 0.5) * 0.22;
                half shadow = ShardsMainLightShadow(positionWS);
                half litField = lambert * lerp(1.0, shadow, 0.88) * lerp(1.0, ShardsMainLightPresence(mainLight.color), 0.4);
                half shadowMask = 1.0 - smoothstep(_ShadeThreshold - _ShadeSoftness, _ShadeThreshold + _ShadeSoftness, litField + wobble);

                // 墨:留白上只有稀疏刀痕;暗面由排线与实墨叠加,越暗越实。
                half shadeInk = saturate(shadowMask * (0.62 + 0.55 * hatchMask * _HatchStrength) + shadowMask * shadowMask * 0.5);
                half inkMask = saturate(max(lineMask * _LineStrength, shadeInk));
                inkMask = smoothstep(0.42, 0.52, inkMask);

                half3 color = lerp(_PaperColor.rgb, _InkColor.rgb, inkMask);
                color = lerp(color, _AccentColor.rgb * (1.0 - inkMask * 0.35), _AccentAmount);
                color *= 1.0 - grain * 2.0 * _PaperGrain;

                // 远景洗向纸色(只在透视镜头下有意义)。
                if (perspective)
                {
                    half washAmount = saturate((viewDistance - _ShardsDistanceWashRange.x) * _ShardsDistanceWashRange.y);
                    color = lerp(color, _ShardsDistanceWashColor.rgb, washAmount * _ShardsDistanceWashColor.a * _DistanceWash);
                }

                return half4(color, 1.0);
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
