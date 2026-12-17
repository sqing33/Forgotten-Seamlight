// 蓝图制图世界的地面着色器:蓝底白线,按世界坐标画 1 m 细网格、5 m 粗网格与 45° 剖面线。
// 线宽写在米里、位置取自世界坐标,所以房间放大 ×5 后网格密度按比例增加、线不会变粗也不会糊。
Shader "Shards/BlueprintGrid"
{
    Properties
    {
        _BaseColor ("Base", Color) = (0.065, 0.2, 0.44, 1)
        _LineColor ("Minor Line", Color) = (0.72, 0.85, 1, 1)
        _MajorColor ("Major Line", Color) = (0.96, 0.98, 1, 1)
        _HatchColor ("Hatch", Color) = (0.42, 0.62, 0.9, 1)
        _MinorStep ("Minor Step (m)", Float) = 1
        _MajorEvery ("Major Every", Float) = 5
        _LineWidth ("Minor Line Width (m)", Float) = 0.045
        _MajorWidth ("Major Line Width (m)", Float) = 0.11
        _HatchStep ("Hatch Step (m)", Float) = 2.6
        _HatchWidth ("Hatch Width (m)", Float) = 0.04
        _HatchStrength ("Hatch Strength", Range(0, 1)) = 0.14
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }
        Pass
        {
            Name "BlueprintGrid"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _LineColor;
                float4 _MajorColor;
                float4 _HatchColor;
                float _MinorStep;
                float _MajorEvery;
                float _LineWidth;
                float _MajorWidth;
                float _HatchStep;
                float _HatchWidth;
                float _HatchStrength;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.worldPos = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(output.worldPos);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.worldPos.xz;
                float aa = max(max(fwidth(p.x), fwidth(p.y)) * 0.75, 1e-4);

                float minorSpan = max(_MinorStep, 0.001);
                float2 minorRel = abs(frac(p / minorSpan + 0.5) - 0.5) * minorSpan;
                float minorDist = min(minorRel.x, minorRel.y);
                float minor = 1.0 - smoothstep(_LineWidth * 0.5, _LineWidth * 0.5 + aa, minorDist);

                float majorSpan = max(minorSpan * max(_MajorEvery, 1.0), 0.001);
                float2 majorRel = abs(frac(p / majorSpan + 0.5) - 0.5) * majorSpan;
                float majorDist = min(majorRel.x, majorRel.y);
                float major = 1.0 - smoothstep(_MajorWidth * 0.5, _MajorWidth * 0.5 + aa, majorDist);

                float hatchSpan = max(_HatchStep, 0.001);
                float hatchRel = abs(frac((p.x + p.y) / hatchSpan) - 0.5) * hatchSpan;
                float hatch = (1.0 - smoothstep(_HatchWidth * 0.5, _HatchWidth * 0.5 + aa, hatchRel)) * _HatchStrength;

                half3 color = _BaseColor.rgb;
                color = lerp(color, _HatchColor.rgb, saturate(hatch));
                color = lerp(color, _LineColor.rgb, minor * 0.6);
                color = lerp(color, _MajorColor.rgb, major);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
