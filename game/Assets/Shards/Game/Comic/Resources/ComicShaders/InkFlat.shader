// 美漫平涂墨色:字、描边与画格板专用——不打光、不铺网点、双面渲染。
// TextMesh 的网格没有法线通道,走半调那套要吃法线的路径容易整片不可见;平涂不需要。
// 只输出基色(乘顶点色),保留远景洗色接口与半调一致,便于风格档案统一调度。
Shader "Shards/Comic/InkFlat"
{
    Properties
    {
        [MainColor] _BaseColor ("Ink", Color) = (0.93, 0.88, 0.74, 1)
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

        Pass
        {
            Name "ComicInkFlat"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #pragma target 3.5
            #pragma vertex InkFlatVertex
            #pragma fragment InkFlatFragment
            #pragma multi_compile_instancing

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _DistanceWash;
            CBUFFER_END

            half4 _ShardsDistanceWashColor;
            float4 _ShardsDistanceWashRange;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings InkFlatVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 InkFlatFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 col = _BaseColor.rgb;
                float3 viewPos = TransformWorldToView(float4(input.positionWS, 1.0)).xyz;
                float viewDistance = length(viewPos);
                half wash = _DistanceWash * saturate((viewDistance - _ShardsDistanceWashRange.x) * _ShardsDistanceWashRange.y);
                col = lerp(col, _ShardsDistanceWashColor.rgb, wash * _ShardsDistanceWashColor.a);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
