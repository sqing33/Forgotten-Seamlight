// 美漫世界的半调着色器:粗线半调(规格 shard-worlds W06)。
//
// 平涂两阶色(亮部 _BaseColor / 暗部 _ShadowColor),暗部按世界空间点阵铺黑色网点,
// 网点密度随暗度增大——classic 印刷半调的观感。顶面略微提亮模拟印刷高光。
// 一切取样都按世界空间,基础几何体不用展 UV;纸纹颗粒是世界空间噪声,不用屏幕参数。
// 只算一个固定方向的主光(_LightDir),不接收实时阴影:美漫的"光照"本来就是画上去的。
// 远景洗色沿用全局 _ShardsDistanceWash*(风格档案写入;没写时全为 0,等于关闭)。
Shader "Shards/Comic/Halftone"
{
    Properties
    {
        [MainColor] _BaseColor ("Lit Ink", Color) = (0.93, 0.88, 0.74, 1)
        _ShadowColor ("Shadow Ink", Color) = (0.52, 0.5, 0.6, 1)
        _DotColor ("Halftone Dot", Color) = (0.09, 0.09, 0.11, 1)
        _DotScale ("Dot Cell (m)", Float) = 0.55
        _DotStrength ("Dot Strength", Range(0, 1)) = 0.55
        _LightDir ("Light Direction", Vector) = (0.35, 0.85, 0.25, 0)
        _Flat ("Flat Print (1 = no shading)", Range(0, 1)) = 0
        _TopLift ("Top Lift", Range(0, 1)) = 0.22
        _PaperGrain ("Paper Grain", Range(0, 0.4)) = 0.07
        [NoScaleOffset] _PaperNoise ("Paper Noise", 2D) = "gray" {}
        _DistanceWash ("Distance Wash", Range(0, 1)) = 1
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
            half4 _ShadowColor;
            half4 _DotColor;
            float _DotScale;
            half _DotStrength;
            float4 _LightDir;
            half _Flat;
            half _TopLift;
            half _PaperGrain;
            half _DistanceWash;
        CBUFFER_END

        // 世界空间三向点阵:按法线主轴选投影平面,返回到最近网点中心的距离(格单位)。
        half ShardsHalftoneDistance(float3 positionWS, float3 normalWS)
        {
            float3 w = abs(normalize(normalWS));
            float2 uv;
            if (w.y >= w.x && w.y >= w.z) uv = positionWS.xz;
            else if (w.x >= w.z) uv = positionWS.zy;
            else uv = positionWS.xy;
            uv /= max(_DotScale, 0.05);
            float2 cell = frac(uv + 0.5) - 0.5;
            return length(cell);
        }
        ENDHLSL

        Pass
        {
            Name "ComicForward"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ComicVertex
            #pragma fragment ComicFragment
            #pragma multi_compile_instancing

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
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings ComicVertex(Attributes input)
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

            half4 ComicFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 positionWS = input.positionWS;
                // TextMesh 等网格可能不带法线通道:零法线 normalize 出 NaN 会毒化整片颜色。
                float3 rawNormal = input.normalWS;
                float3 normalWS = length(rawNormal) > 1e-5 ? normalize(rawNormal) : float3(0.0, 1.0, 0.0);
                half3 lightDir = normalize(_LightDir.xyz + 1e-4);

                // 两阶色:亮部与暗部之间一步切换,就是印刷网版的硬边。
                // 平涂(_Flat=1)直接取基色:文字与画格板不参与打光,否则迎光角不足会被整片画成暗部灰紫。
                half lambert = saturate(dot(normalWS, lightDir));
                half lit = step(0.42, lambert);
                half3 col = _Flat > 0.5 ? _BaseColor.rgb : lerp(_ShadowColor.rgb, _BaseColor.rgb, lit);

                // 暗部铺网点:半径随暗度增大,硬边圆点就是印刷半调。
                half shade = 1.0 - lit;
                half dotDistance = ShardsHalftoneDistance(positionWS, normalWS);
                half dotRadius = _DotStrength * shade * 0.46;
                half dotCoverage = saturate((dotRadius - dotDistance) * 14.0);
                col = lerp(col, _DotColor.rgb, dotCoverage * (1.0 - _Flat));

                // 顶面提亮:模拟印刷时朝上一档的浅色。
                col += _TopLift * saturate(normalWS.y) * (1.0 - _Flat) * 0.14;

                // 纸纹颗粒:世界空间噪声,细碎但稳定。
                half grain = ShardsHalftoneDistance(positionWS * 0.5 + 13.7, float3(0, 1, 0));
                col *= 1.0 - _PaperGrain * saturate(0.6 - grain) * 0.5;

                // 远景洗色:和别的画风共用全局设置,美漫洗向纸白或天际色。
                float3 viewPos = TransformWorldToView(float4(positionWS, 1.0)).xyz;
                float viewDistance = length(viewPos);
                half wash = _DistanceWash * saturate((viewDistance - _ShardsDistanceWashRange.x) * _ShardsDistanceWashRange.y);
                col = lerp(col, _ShardsDistanceWashColor.rgb, wash * _ShardsDistanceWashColor.a);

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
