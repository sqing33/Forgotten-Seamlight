// 可读性着色器:贴地标记(敌方预警、己方范围指示、拾取物光圈)。design.md D16。
//
// 用法:一张位于物体空间 XZ 平面、边长为 1 的方片(ReadabilityKit.GroundQuad),用物体的缩放决定尺寸,
// 形状由片元里的有符号距离场算出,所以边缘始终是抗锯齿的,描边宽度以米计、不随缩放变形。
//   圆形   :缩放 = (直径, 1, 直径)
//   扇形   :缩放 = (直径, 1, 直径),圆心在方片中心,朝物体的 +Z 张开 _SectorHalfAngle
//   矩形   :缩放 = (宽, 1, 长)
//   胶囊线 :缩放 = (宽, 1, 长),两端是半圆
// 由外到内:对比描边 → 主色色带 → 内部(主色斜纹;_Progress 推进到的区域涂满主色,前沿是一条高亮线)。
// 颜色来自全局色表,材质上没有颜色属性。
Shader "Shards/Readability/Ground"
{
    Properties
    {
        _Role ("Role (index into the global colour table)", Float) = 0
        _Shape ("Shape (0 circle, 1 sector, 2 box, 3 capsule)", Float) = 0
        _SectorHalfAngle ("Sector Half Angle (degrees)", Range(1, 179)) = 45
        _Progress ("Progress (0..1)", Range(0, 1)) = 0
        _BandWidth ("Colour Band Width (m)", Float) = 0.09
        _ContrastWidth ("Contrast Edge Width (m)", Float) = 0.045
        _HatchPeriod ("Hatch Period (m)", Float) = 0.42
        _HatchDuty ("Hatch Duty (0 = no hatch)", Range(0, 1)) = 0.36
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-20"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ReadabilityGround"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            // 标记比地面高一点点摆放,再加深度偏移,斜视角下也不会和地面闪烁。
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroundVertex
            #pragma fragment GroundFragment
            #pragma multi_compile_instancing

            #include "Assets/Shards/Game/Rendering/Shaders/ShardsReadability.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Role;
                float _Shape;
                float _SectorHalfAngle;
                float _Progress;
                float _BandWidth;
                float _ContrastWidth;
                float _HatchPeriod;
                float _HatchDuty;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;      // 方片内的位置,米,原点在中心
                float2 halfSize : TEXCOORD1;   // 方片的半边长,米
                float2 worldXZ : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GroundVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);

                float4x4 objectToWorld = GetObjectToWorldMatrix();
                float2 scale = float2(
                    length(float3(objectToWorld[0][0], objectToWorld[1][0], objectToWorld[2][0])),
                    length(float3(objectToWorld[0][2], objectToWorld[1][2], objectToWorld[2][2])));
                output.local = input.positionOS.xz * scale;
                output.halfSize = 0.5 * scale;
                output.worldXZ = positionWS.xz;
                return output;
            }

            half4 GroundFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 p = input.local;
                float2 h = input.halfSize;
                float radius = min(h.x, h.y);

                float dist; // 到形状边界的有符号距离,米,内部为负
                float travel;   // 推进坐标 0..1:圆与扇形从圆心向外,矩形与胶囊从 -Z 端向 +Z 端

                if (_Shape < 0.5)
                {
                    float r = length(p);
                    dist = r - radius;
                    travel = r / radius;
                }
                else if (_Shape < 1.5)
                {
                    float halfAngle = radians(_SectorHalfAngle);
                    float2 edge = float2(sin(halfAngle), cos(halfAngle));
                    float2 q = float2(abs(p.x), p.y);
                    float r = length(q);
                    float arc = r - radius;
                    float side = length(q - edge * clamp(dot(q, edge), 0.0, radius));
                    dist = max(arc, side * sign(edge.y * q.x - edge.x * q.y));
                    travel = r / radius;
                }
                else if (_Shape < 2.5)
                {
                    float2 q = abs(p) - h;
                    dist = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);
                    travel = (p.y + h.y) / (2.0 * h.y);
                }
                else
                {
                    float capRadius = h.x;
                    float halfLength = max(h.y - capRadius, 0.0);
                    float along = p.y - clamp(p.y, -halfLength, halfLength);
                    dist = length(float2(p.x, along)) - capRadius;
                    travel = (p.y + h.y) / (2.0 * h.y);
                }

                float px = max(fwidth(dist), 1e-5);
                // 形状顶到方片边上时,最外一圈抗锯齿会被方片裁掉,所以整体往里收一个像素。
                dist += px;

                // 描边宽度以米计,但不小于两个像素:镜头拉远时轮廓也还在。
                float contrastWidth = max(_ContrastWidth, 2.0 * px);
                float bandWidth = max(_BandWidth, 2.5 * px);

                half shape = ReadabilityCoverage(dist, 0.0, px);
                half band = ReadabilityCoverage(dist, contrastWidth, px);
                half interior = ReadabilityCoverage(dist, contrastWidth + bandWidth, px);

                // 内部:世界空间的斜纹,镜头移动时纹路不动。
                float stripeCoordinate = (input.worldXZ.x + input.worldXZ.y) / max(_HatchPeriod, 1e-3);
                float stripePixel = max(fwidth(stripeCoordinate) * 2.0, 1e-5);
                float stripeWave = abs(frac(stripeCoordinate) - 0.5) * 2.0;
                half stripe = saturate((_HatchDuty - stripeWave) / stripePixel + 0.5) * step(0.001, _HatchDuty);

                // 推进:已推进到的区域涂满,前沿是一条高亮线。
                float travelPixel = max(fwidth(travel), 1e-5);
                half running = step(0.001, _Progress);
                half filled = saturate((_Progress - travel) / travelPixel + 0.5) * running;
                half front = saturate(1.75 - abs(travel - _Progress) / travelPixel) * running * step(_Progress, 0.999);

                ReadabilityColors colors = GetReadabilityColors(_Role);

                half interiorAlpha = max(max(stripe, filled), front);
                half3 interiorColor = lerp(colors.fill, colors.core, front);

                half3 color = lerp(colors.edge, colors.fill, band);
                color = lerp(color, interiorColor, interior);
                half alpha = shape * lerp(1.0, interiorAlpha, interior);

                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
