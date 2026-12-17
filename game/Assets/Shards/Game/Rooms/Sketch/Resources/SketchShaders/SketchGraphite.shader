// 铅笔素描世界的不透明材质:素描纸底 + 世界空间排线阴影,几乎没有饱和色,靠明暗区分。
// 排线按世界坐标(米)平铺,_HatchMeters 是笔触周期,所以房间放大后笔触粗细与密度不变,不会变粗变糊。
Shader "Shards/SketchGraphite"
{
    Properties
    {
        _PaperColor ("Paper Colour", Color) = (0.945, 0.925, 0.875, 1)
        _GraphiteColor ("Graphite Colour", Color) = (0.13, 0.13, 0.145, 1)
        _Shade ("Base Tone (0 paper .. 1 graphite)", Range(0, 1)) = 0.16
        _HatchMeters ("Hatch Period (meters)", Float) = 0.42
        _HatchStrength ("Hatch Strength", Range(0, 1)) = 0.55
        _WallDarken ("Bottom Darken (vertical faces)", Range(0, 1)) = 0
        [NoScaleOffset] _PaperNoise ("Paper Noise", 2D) = "gray" {}
        _PaperGrain ("Paper Grain", Range(0, 0.5)) = 0.12
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
            "RenderType" = "Opaque"
        }
        Pass
        {
            Name "SketchGraphite"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _PaperColor;
                float4 _GraphiteColor;
                float _Shade;
                float _HatchMeters;
                float _HatchStrength;
                float _WallDarken;
                float _PaperGrain;
            CBUFFER_END
            TEXTURE2D(_PaperNoise); SAMPLER(sampler_PaperNoise);
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 worldPos : TEXCOORD0; float3 worldNormal : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.worldPos = TransformObjectToWorld(v.positionOS.xyz);
                o.worldNormal = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            // 一道笔触:沿 dir 方向按 period 重复的细线。
            float Stroke(float2 p, float2 dir, float period, float offset)
            {
                float f = frac(dot(p, dir) / period + offset);
                return smoothstep(0.42, 0.5, f) * (1.0 - smoothstep(0.5, 0.58, f));
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 wp = i.worldPos;
                float3 n = normalize(i.worldNormal);
                // 按主法线选投影面:顶面用 XZ,竖直面用 ZY 或 XY。世界坐标 + 米制周期 = 按比例平铺。
                float2 c = abs(n.y) > 0.6 ? wp.xz : (abs(n.x) > abs(n.z) ? wp.zy : wp.xy);
                float noise = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, c * 0.11).r;
                float noise2 = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, c * 0.31 + 0.37).r;
                float tone = _Shade;
                // 竖直面:越靠地面排线越密,顶部留白。
                if (_WallDarken > 0.001)
                {
                    float height = saturate(wp.y / 5.0);
                    tone += _WallDarken * (1.0 - height) * 0.30;
                }
                // 纸纹:噪声让明暗带一点纸的颗粒。
                tone += (noise - 0.5) * _PaperGrain * 2.0;
                // 排线:两组斜线,密度由 tone 调制;抖动让笔触断续。
                float wobble = (noise2 - 0.5) * 0.14;
                float line1 = Stroke(c + wobble, normalize(float2(1.0, 0.72)), _HatchMeters, 0.0);
                float line2 = Stroke(c - wobble, normalize(float2(-0.66, 1.0)), _HatchMeters * 1.27, 0.31);
                float strength = saturate(_HatchStrength * (0.55 + tone * 1.4));
                float hatch = (line1 * (0.34 + 0.66 * smoothstep(0.12, 0.45, tone)) + line2 * smoothstep(0.34, 0.85, tone)) * strength;
                hatch *= saturate(0.55 + noise2 * 0.9);
                float ink = saturate(tone + hatch);
                half3 rgb = lerp(_PaperColor.rgb, _GraphiteColor.rgb, ink);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
