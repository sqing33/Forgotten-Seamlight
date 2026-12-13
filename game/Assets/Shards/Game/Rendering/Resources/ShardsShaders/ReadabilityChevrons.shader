// 箭纹专用着色器:在大范围预警带上画"深边 → 警示色 → 亮芯"的固定截面。
// 不像 ReadabilityTrail 那样按剩余寿命收窄,所以远视角/俯视下每枚只有几十像素时,
// 也能稳定解析出奶油色箭身与深色描边。颜色仍来自全局可读性色表(design.md D16)。
Shader "Shards/Readability/Chevrons"
{
    Properties
    {
        _Role ("Role (index into the global colour table)", Float) = 3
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
            Name "ReadabilityChevrons"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ChevronVertex
            #pragma fragment ChevronFragment
            #pragma multi_compile_instancing

            #include "Assets/Shards/Game/Rendering/Shaders/ShardsReadability.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Role;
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

            Varyings ChevronVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 ChevronFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // uv.y 横跨箭身:0.5 是中轴,越靠边越大。按距离分成亮芯/警示色/深边三层。
                half distance = abs(input.uv.y - 0.5);
                half aa = max(fwidth(input.uv.y), 1e-5) * 1.2;
                half rim = smoothstep(0.36 - aa, 0.36 + aa, distance);
                half fill = smoothstep(0.20 - aa, 0.20 + aa, distance);
                ReadabilityColors colors = GetReadabilityColors(_Role);
                half3 color = lerp(colors.core, colors.fill, fill);
                color = lerp(color, colors.edge, rim);
                half alpha = smoothstep(0.5, 0.5 - aa * 2.0, distance);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}