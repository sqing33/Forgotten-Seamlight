// 仅用于命中碎芒与受击边框。颜色沿用 CombatVisualKit,顶点 alpha 只控制羽化。
Shader "Shards/Weapons/CombatPulse"
{
    Properties { [MainColor] _Color ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half opacity : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION, half4 color : COLOR)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.opacity = color.a;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(_Color.rgb, _Color.a * input.opacity);
            }
            ENDHLSL
        }
    }
}
