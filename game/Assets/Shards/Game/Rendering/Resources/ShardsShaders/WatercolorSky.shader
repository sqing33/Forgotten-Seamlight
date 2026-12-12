// 水彩天空:田园风格档案的"天空参数"。design.md D16。
// 天顶到天际的渐变、噪声堆出的积云(顶部白、底部偏蓝紫)、跟着屏幕走的纸纹。
// 作为天空盒材质使用(RenderSettings.skybox);正交俯视镜头看不到天空,不受影响。
Shader "Shards/WatercolorSky"
{
    Properties
    {
        _ZenithColor ("Zenith Colour", Color) = (0.22, 0.47, 0.86, 1)
        _HorizonColor ("Horizon Colour", Color) = (0.74, 0.86, 0.95, 1)
        _GroundColor ("Below-horizon Colour", Color) = (0.62, 0.74, 0.66, 1)
        _HorizonPower ("Horizon Falloff", Range(0.1, 3)) = 0.55
        _CloudColor ("Cloud Colour", Color) = (1, 0.99, 0.96, 1)
        _CloudShadeColor ("Cloud Shade Colour", Color) = (0.7, 0.76, 0.9, 1)
        _CloudCoverage ("Cloud Coverage", Range(0, 1)) = 0.48
        _CloudScale ("Cloud Scale", Float) = 1
        _CloudSoftness ("Cloud Edge Softness", Range(0.005, 0.3)) = 0.045
        _PaperGrain ("Paper Grain", Range(0, 0.5)) = 0.08
        [NoScaleOffset] _PaperNoise ("Paper Noise (generated)", 2D) = "gray" {}
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
        }

        Pass
        {
            Name "WatercolorSky"

            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkyVertex
            #pragma fragment SkyFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _CloudColor;
                half4 _CloudShadeColor;
                half _HorizonPower;
                half _CloudCoverage;
                half _CloudScale;
                half _CloudSoftness;
                half _PaperGrain;
            CBUFFER_END

            #include "Assets/Shards/Game/Rendering/Shaders/ShardsPaper.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings SkyVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;
                return output;
            }

            half CloudField(float2 uv)
            {
                half low = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, uv).r;
                half mid = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, uv * 2.3 + 0.37).a;
                half high = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, uv * 5.9 + 0.11).b;
                return low * 0.52 + mid * 0.3 + high * 0.18;
            }

            half4 SkyFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 direction = normalize(input.direction);
                half up = saturate(direction.y);

                half3 color = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(up, _HorizonPower));
                color = lerp(color, _GroundColor.rgb, saturate(-direction.y * 6.0));

                // 把视线投到一层云面上:越靠近天际云越密越扁,像远处成排的积云。
                float2 cloudUV = direction.xz / (max(direction.y, 0.0) + 0.24) * (0.11 * _CloudScale);
                half field = CloudField(cloudUV);
                half threshold = 1.0 - _CloudCoverage;
                half cloud = smoothstep(threshold - _CloudSoftness, threshold + _CloudSoftness, field);

                // 往"上方"多取一次:上面还有云的地方是云底,偏蓝紫;否则是受光的云顶。
                half above = CloudField(cloudUV * 0.93);
                half shade = saturate((above - field) * 9.0 + (field - threshold) * 1.5);
                half3 cloudColor = lerp(_CloudColor.rgb, _CloudShadeColor.rgb, saturate(shade));

                cloud *= smoothstep(-0.01, 0.035, direction.y);
                color = lerp(color, cloudColor, cloud);

                half grain = ShardsPaperGrain(input.positionCS);
                color *= 1.0 - grain * 2.0 * _PaperGrain;

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
