// 可读性着色器:带状轨迹(刀光、斩击弧、投射物拖尾)。design.md D16。
//
// 网格是一条带子:uv.x 沿长度(0 = 头,1 = 尾),uv.y 横向(0..1)。形状在片元里算:
// 中线最宽、向尾部收窄成月牙,由外到内是对比描边 → 主色 → 高亮芯。
// 轨迹消散用 _Life(1 → 0)表现为从尾部缩短变细,不用半透明,所以颜色不随背景变化。
// 颜色来自全局色表,材质上没有颜色属性。
Shader "Shards/Readability/Trail"
{
    Properties
    {
        _Role ("Role (index into the global colour table)", Float) = 3
        _Life ("Life (1 = full, 0 = gone)", Range(0, 1)) = 1
        _TaperPower ("Tail Taper Power", Range(0.2, 4)) = 0.9
        _HeadRound ("Head Rounding (fraction of length)", Range(0.001, 0.5)) = 0.16
        _EdgePixels ("Contrast Edge Width (pixels at 1080p)", Range(0.5, 8)) = 2.2
        _BandWidth ("Colour Band Width (fraction of width)", Range(0, 0.5)) = 0.13
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ReadabilityTrail"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TrailVertex
            #pragma fragment TrailFragment
            #pragma multi_compile_instancing

            #include "Assets/Shards/Game/Rendering/Shaders/ShardsReadability.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Role;
                float _Life;
                float _TaperPower;
                float _HeadRound;
                float _EdgePixels;
                float _BandWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings TrailVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 TrailFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // 沿长度的位置按剩余寿命重新归一:寿命减少时尾巴向头部收回。
                float along = input.uv.x / max(_Life, 1e-3);
                // 头部是一段圆弧形的收口,尾部按幂次收窄。
                float head = saturate(along / _HeadRound);
                float halfWidth = 0.5
                    * pow(saturate(1.0 - along), _TaperPower)
                    * sqrt(saturate(head * (2.0 - head)));

                // 横向的有符号距离,单位是"带宽的比例",内部为负。
                float dist = abs(input.uv.y - 0.5) - halfWidth;
                float px = max(fwidth(input.uv.y), 1e-5);
                dist += px;

                float edgeWidth = _EdgePixels * GetScaledScreenParams().y / 1080.0 * px;
                float bandWidth = max(_BandWidth, 1.5 * px);

                half shape = ReadabilityCoverage(dist, 0.0, px) * step(along, 1.0);
                half fill = ReadabilityCoverage(dist, edgeWidth, px);
                half core = ReadabilityCoverage(dist, edgeWidth + bandWidth, px);

                ReadabilityColors colors = GetReadabilityColors(_Role);
                half3 color = lerp(colors.edge, colors.fill, fill);
                color = lerp(color, colors.core, core);
                return half4(color, shape);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
