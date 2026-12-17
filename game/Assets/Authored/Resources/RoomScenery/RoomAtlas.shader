Shader "Shards/Rooms/Atlas"
{
    Properties
    {
        [MainTexture] _BaseMap ("Room atlas", 2D) = "white" {}
        _BaseColor ("Sunlight", Color) = (1, 0.99, 0.94, 1)
        _WashColor ("Shade", Color) = (0.76, 0.8, 0.9, 1)
        _TopColor ("Sky", Color) = (1, 1, 1, 1)
        _PatchColor ("Earth", Color) = (0.8, 0.74, 0.68, 1)
        [PerRendererData] _Shore ("Taper ford", Float) = 0
        _PaperColor ("Haze", Color) = (0.94, 0.91, 0.82, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            // 花瓣和布旗含单面网格。只画本色，不投阴影、不覆盖战斗提示。
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _WashColor, _TopColor, _PatchColor, _PaperColor;
                half _Shore;
            CBUFFER_END
            struct Varyings
            {
                float4 clipPos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 tint : TEXCOORD1;
                half haze : TEXCOORD2;
                float2 bank : TEXCOORD3;
            };
            Varyings Vert(float4 pos : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(pos.xyz);
                half3 n = TransformObjectToWorldNormal(normal);
                half sun = smoothstep(-0.3h, 0.65h, dot(n, GetMainLight().direction));
                half3 sky = lerp(_PatchColor.rgb, _TopColor.rgb, n.y * 0.5h + 0.5h);
                o.tint = lerp(lerp(_WashColor.rgb, _BaseColor.rgb, sun), sky, 0.28h);
                o.haze = 0.12h * smoothstep(18, 50, distance(world, _WorldSpaceCameraPos));
                o.clipPos = TransformWorldToHClip(world);
                o.uv = uv;
                o.bank = pos.xz + float2(0, 2);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                // 把四米方砖收成沿岸的墨迹，基质与墨面共用同一条边。
                if (_Shore > 0.5h)
                {
                    float2 p = i.bank;
                    p.y += 0.14 * sin(3.8 * p.x) + 0.04 * sin(19 * p.x);
                    clip(3.1 - dot(p, p) + 0.12 * sin(25 * p.y + 7 * p.x));
                }
                half3 dye = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                // 水面和步石压低明度，避开不可格挡预警的浅色边线。
                dye *= lerp(1.0h, 0.52h, _Shore);
                return half4(lerp(dye * i.tint, _PaperColor.rgb, i.haze), 1);
            }
            ENDHLSL
        }
    }
}
