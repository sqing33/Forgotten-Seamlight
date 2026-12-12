// 水彩感场景着色器:地面、墙、掩体、道具、植被。design.md D16,规格 shard-worlds"田园世界"。
//
// 一切纹理都按世界空间三向投影取样,任何尺寸的基础几何体不用展 UV;纸纹跟着屏幕走。
// - 柔和渐变:明暗是宽过渡的半兰伯特,阴影乘偏蓝紫的阴影色;另有沿物体高度的顶部色渐变;
// - 颜料浓淡不匀:低频噪声在两种颜料色(_BaseColor / _WashColor)之间摆动,并改变浓度;
// - 洗色边缘:明暗交界与投影边缘被噪声推得参差不齐,交界处颜料堆积而略深(_EdgeDarken);
// - 回渗(水渍花):中频噪声的等值线处一圈略深、圈内略浅(_BloomStrength);
// - 轮廓处颜料堆积(_RimDarken);纸纹与颗粒沉积(_PaperGrain),薄涂处透出纸色(_PaperShow);
// - 斑块(泥地、苔)与地面上的小色点(野花),都由噪声生成,不需要额外的几何体;
// - 远景被洗向天际色(全局的 _ShardsDistanceWash*,由世界风格档案的环境设置写入)。
// 只算主光。开销:七次世界空间取样加一次屏幕空间取样,都是同一张 256 的小贴图。
Shader "Shards/Watercolor"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Pigment", Color) = (0.6, 0.72, 0.42, 1)
        _WashColor ("Second Pigment", Color) = (0.5, 0.66, 0.4, 1)
        _ColorVariation ("Pigment Variation", Range(0, 1)) = 0.7
        _WashScale ("Wash Scale (m per tile)", Float) = 9
        _WashStrength ("Wash Density Variation", Range(0, 1)) = 0.18

        _TopColor ("Top Colour", Color) = (1, 1, 1, 1)
        _TopBlend ("Top Colour Amount", Range(0, 1)) = 0
        _TopScale ("Top Gradient Scale (per object-space unit)", Float) = 1

        _ShadowTint ("Shadow Tint (multiplied in shadow)", Color) = (0.6, 0.64, 0.86, 1)
        _ShadeThreshold ("Shade Threshold", Range(0, 1)) = 0.5
        _ShadeSoftness ("Shade Softness", Range(0.01, 0.5)) = 0.22
        _EdgeWobble ("Wash Edge Wobble", Range(0, 0.5)) = 0.12
        _ShadowWobble ("Cast Shadow Edge Wobble (m)", Range(0, 0.5)) = 0.07
        _EdgeDarken ("Wet Edge Darkening", Range(0, 1)) = 0.2

        _BloomStrength ("Bloom / Back-run Strength", Range(0, 1)) = 0.16
        _RimDarken ("Silhouette Pooling", Range(0, 1)) = 0.18

        _PatchColor ("Patch Pigment (dirt, moss)", Color) = (0.62, 0.5, 0.34, 1)
        _PatchCoverage ("Patch Coverage (0 = none)", Range(0, 1)) = 0
        _FleckColorA ("Fleck Colour A (flowers)", Color) = (1, 1, 1, 1)
        _FleckColorB ("Fleck Colour B", Color) = (0.98, 0.82, 0.25, 1)
        _FleckColorC ("Fleck Colour C", Color) = (0.9, 0.3, 0.25, 1)
        _FleckDensity ("Fleck Density (0 = none)", Range(0, 1)) = 0
        _FleckSize ("Fleck Size (m)", Range(0.01, 0.5)) = 0.07

        _PaperColor ("Paper Colour", Color) = (0.98, 0.96, 0.9, 1)
        _PaperShow ("Paper Show-through", Range(0, 1)) = 0.14
        _PaperGrain ("Paper Grain", Range(0, 0.5)) = 0.1
        _DistanceWash ("Distance Wash Amount", Range(0, 1)) = 1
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
            half4 _BaseColor;
            half4 _WashColor;
            half4 _TopColor;
            half4 _ShadowTint;
            half4 _PaperColor;
            half4 _PatchColor;
            half4 _FleckColorA;
            half4 _FleckColorB;
            half4 _FleckColorC;
            half _PatchCoverage;
            half _FleckDensity;
            half _FleckSize;
            half _ColorVariation;
            float _WashScale;
            half _WashStrength;
            half _TopBlend;
            half _TopScale;
            half _ShadeThreshold;
            half _ShadeSoftness;
            half _EdgeWobble;
            half _ShadowWobble;
            half _EdgeDarken;
            half _BloomStrength;
            half _RimDarken;
            half _PaperShow;
            half _PaperGrain;
            half _DistanceWash;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "WatercolorForward"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WatercolorVertex
            #pragma fragment WatercolorFragment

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
                half top : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WatercolorVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.top = saturate(input.positionOS.y * _TopScale + 0.5);
                return output;
            }

            half4 WatercolorFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 positionWS = input.positionWS;
                half3 normalWS = normalize(input.normalWS);
                half3 viewWS = GetWorldSpaceNormalizeViewDir(positionWS);

                // 透视镜头下,细碎的纹理随距离淡出:远处只剩大块的色彩起伏,不会出现贴图重复的条纹。
                float viewDistance = length(GetCurrentViewPosition() - positionWS);
                bool perspective = IsPerspectiveProjection();
                half nearness = perspective ? 1.0 - saturate((viewDistance - 16.0) / 55.0) : 1.0;

                // 三个尺度的世界空间噪声。第二份绕竖轴转了 33 度,第三份(大尺度,单次平面取样)转了 -17 度,
                // 三份的重复周期互不对齐。
                half4 neutral = half4(0.5, 0.5, 0.5, 0.5);
                half4 wash = lerp(neutral, ShardsTriplanarNoise(positionWS, normalWS, _WashScale), nearness);
                float3 detailPosition = float3(
                    dot(positionWS.xz, float2(0.8387, -0.5446)), positionWS.y, dot(positionWS.xz, float2(0.5446, 0.8387))) + 3.7;
                half3 detailNormal = half3(
                    dot(normalWS.xz, half2(0.8387, -0.5446)), normalWS.y, dot(normalWS.xz, half2(0.5446, 0.8387)));
                half4 detail = lerp(neutral, ShardsTriplanarNoise(detailPosition, detailNormal, _WashScale * 0.37), nearness);
                float2 macroUV = float2(dot(positionWS.xz, float2(0.9563, 0.2924)), dot(positionWS.xz, float2(-0.2924, 0.9563)))
                    + positionWS.y * float2(0.37, 0.61);
                half4 macro = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, macroUV / (_WashScale * 4.7));
                half grain = ShardsPaperGrain(input.positionCS);

                half low = 0.5 + ((wash.r - 0.5) + (macro.r - 0.5)) * 0.75;
                half low2 = 0.5 + ((wash.a - 0.5) + (macro.a - 0.5)) * 0.75;

                // 明暗:宽过渡的半兰伯特,交界被中频噪声推得参差不齐。
                Light mainLight = GetMainLight();
                half3 lightColor = min(mainLight.color, half3(1.25, 1.25, 1.25));
                half wobble = detail.b - 0.5;
                half halfLambert = dot(normalWS, mainLight.direction) * 0.5 + 0.5 + wobble * _EdgeWobble;
                half diffuse = smoothstep(_ShadeThreshold - _ShadeSoftness, _ShadeThreshold + _ShadeSoftness, halfLambert);

                // 投影:取样位置被噪声挪动一点,影子的边缘像手画的。
                float3 shadowPosition = positionWS + float3(detail.r - 0.5, 0.0, detail.a - 0.5) * (2.0 * _ShadowWobble);
                half shadow = ShardsMainLightShadow(shadowPosition);
                half lit = diffuse * shadow * ShardsMainLightPresence(mainLight.color);

                // 颜料:两种颜料色之间的低频摆动(湿画法的软过渡),再叠顶部色渐变。
                half variation = smoothstep(0.2, 0.8, low + (detail.a - 0.5) * 0.2);
                half3 pigment = lerp(_BaseColor.rgb, _WashColor.rgb, variation * _ColorVariation);
                pigment = lerp(pigment, _TopColor.rgb, input.top * _TopBlend);

                // 斑块(泥地、苔):低频噪声高处换成另一种颜料,边缘被中频噪声推得不齐。
                half patchField = 0.5 + ((low2 - 0.5) * 0.7 + (detail.r - 0.5) * 0.2 + (detail.b - 0.5) * 0.1) * 1.6;
                half patchEdge = 1.0 - _PatchCoverage;
                half patchMask = smoothstep(patchEdge - 0.035, patchEdge + 0.035, patchField) * step(0.001, _PatchCoverage);
                pigment = lerp(pigment, _PatchColor.rgb, patchMask);

                // 小色点(野花):只画在朝上的面上,泥地上没有,远处淡出。
                if (_FleckDensity > 0.001)
                {
                    float cell = _FleckSize * 4.0;
                    float2 grid = positionWS.xz / cell;
                    float2 id = floor(grid);
                    float2 random = frac(sin(float2(dot(id, float2(127.1, 311.7)), dot(id, float2(269.5, 183.3)))) * 43758.5453);
                    float2 center = 0.25 + 0.5 * random;
                    half pick = frac(random.x * 7.31 + random.y * 3.17);
                    half exists = step(frac(random.x * 13.7 + random.y * 5.9), _FleckDensity);
                    float fleckDistance = length(frac(grid) - center) * cell;
                    half fleck = smoothstep(_FleckSize * 0.5, _FleckSize * 0.32, fleckDistance);
                    fleck *= exists * (1.0 - patchMask) * saturate(normalWS.y * 4.0 - 2.5) * nearness;
                    half3 fleckColor = pick < 0.5 ? _FleckColorA.rgb : (pick < 0.8 ? _FleckColorB.rgb : _FleckColorC.rgb);
                    pigment = lerp(pigment, fleckColor, fleck);
                }

                half3 color = lerp(pigment * _ShadowTint.rgb, pigment * lightColor, lit);

                // 洗色边缘:交界处颜料堆积。
                half edge = 1.0 - abs(lit * 2.0 - 1.0);
                color *= 1.0 - edge * edge * _EdgeDarken;

                // 浓淡不匀:浓处压深,淡处透出纸色。
                half density = (low2 - 0.5) * 2.0;
                color *= 1.0 - max(density, 0.0) * _WashStrength;
                half thin = saturate(-density + grain * 1.5);
                color = lerp(color, _PaperColor.rgb, thin * _PaperShow);

                // 回渗(水渍花):等值线上一圈略深,圈内略浅。
                half bloomField = detail.b + (low - 0.5) * 0.4;
                half bloomRing = saturate(1.0 - abs(bloomField - 0.66) * 10.0);
                half bloomInside = smoothstep(0.66, 0.78, bloomField);
                color *= 1.0 - bloomRing * bloomRing * _BloomStrength * 0.8;
                color = lerp(color, _PaperColor.rgb, bloomInside * _BloomStrength * 0.5);

                // 轮廓处颜料堆积。
                half rim = 1.0 - saturate(dot(normalWS, viewWS));
                rim *= rim;
                color *= 1.0 - rim * rim * _RimDarken;

                // 纸纹与颗粒沉积:颜料在纸的凹处更深。
                color *= 1.0 - grain * 2.0 * _PaperGrain;

                // 远景洗向天际色(只在透视镜头下有意义)。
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
