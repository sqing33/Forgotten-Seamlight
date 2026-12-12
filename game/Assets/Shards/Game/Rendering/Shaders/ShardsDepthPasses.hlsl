#ifndef SHARDS_DEPTH_PASSES_INCLUDED
#define SHARDS_DEPTH_PASSES_INCLUDED

// 赛璐璐与水彩着色器共用的投影遍与深度遍。先包含 Core.hlsl 与 Shadows.hlsl(或 Lighting.hlsl)。

// 由 URP 的 ShadowUtils.SetupShadowCasterConstantBuffer 写入。
float3 _LightDirection;
float3 _LightPosition;

struct ShardsDepthAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct ShardsDepthVaryings
{
    float4 positionCS : SV_POSITION;
    UNITY_VERTEX_OUTPUT_STEREO
};

ShardsDepthVaryings ShardsShadowCasterVertex(ShardsDepthAttributes input)
{
    ShardsDepthVaryings output = (ShardsDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

#if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif

    float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
    output.positionCS = ApplyShadowClamping(positionCS);
    return output;
}

half4 ShardsShadowCasterFragment(ShardsDepthVaryings input) : SV_Target
{
    return 0;
}

ShardsDepthVaryings ShardsDepthOnlyVertex(ShardsDepthAttributes input)
{
    ShardsDepthVaryings output = (ShardsDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    return output;
}

half ShardsDepthOnlyFragment(ShardsDepthVaryings input) : SV_Target
{
    return input.positionCS.z;
}

#endif
