#ifndef SHARDS_STYLE_INCLUDED
#define SHARDS_STYLE_INCLUDED

// 田园画风两套受光着色器(赛璐璐、水彩)共用的部分。design.md D16。
// 先包含 URP 的 Core.hlsl 与 Lighting.hlsl,并在材质属性里声明 _PaperNoise,再包含本文件。
// 纸纹与噪声取样在 ShardsPaper.hlsl 里。

#include "Assets/Shards/Game/Rendering/Shaders/ShardsPaper.hlsl"

// 主光的实时阴影(含级联选择与远处淡出)。逐像素算阴影坐标,不依赖顶点插值。
half ShardsMainLightShadow(float3 positionWS)
{
    float4 shadowCoord = TransformWorldToShadowCoord(positionWS, false);
    return MainLightShadow(shadowCoord, positionWS, half4(1.0, 1.0, 1.0, 1.0), _MainLightOcclusionProbes, true, false);
}

// 场景里没有主光时(颜色为黑)返回 0,让物体整体落在阴影色阶而不是变黑。
half ShardsMainLightPresence(half3 lightColor)
{
    return saturate(max(lightColor.r, max(lightColor.g, lightColor.b)) * 4.0);
}

// 顶点色按 sRGB 存(8 位精度在 sRGB 下才够用),这里转回线性。
half3 ShardsVertexColorToLinear(half3 color)
{
    return SRGBToLinear(color);
}

#endif
