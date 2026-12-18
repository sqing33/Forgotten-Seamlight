#ifndef SHARDS_READABILITY_INCLUDED
#define SHARDS_READABILITY_INCLUDED

// 可读性着色器族(design.md D16)共用的部分:全局色表。
//
// 颜色只有一个来源:C# 侧的 ReadabilityPalette 把色表写进下面三个全局数组(线性空间)。
// 这一族着色器的材质上没有任何颜色或贴图属性,只有一个"角色"下标,所以世界风格档案
// 和任何材质参数都改不了这些颜色。它们不受光照、雾和风格化影响:片元里只做查表与形状计算。
//
// 这一族的每个像素要么是色表里的不透明颜色,要么不画;形状的变化靠几何(收窄、推进)表现,
// 不靠半透明。透明度只用于边缘的抗锯齿,所以同一个元素在亮背景和暗背景上颜色完全相同。

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

#define SHARDS_READABILITY_ROLE_CAPACITY 16

float4 _ShardsReadabilityFill[SHARDS_READABILITY_ROLE_CAPACITY];
float4 _ShardsReadabilityEdge[SHARDS_READABILITY_ROLE_CAPACITY];
float4 _ShardsReadabilityCore[SHARDS_READABILITY_ROLE_CAPACITY];

struct ReadabilityColors
{
    half3 fill; // 主色:敌方是警示色,己方是己方色
    half3 edge; // 对比描边:与主色明度相反,保证在亮、暗背景上都有一条分界
    half3 core; // 高亮芯:投射物的中心、预警的推进前沿、刀光的中线
};

ReadabilityColors GetReadabilityColors(float role)
{
    int index = clamp((int)round(role), 0, SHARDS_READABILITY_ROLE_CAPACITY - 1);
    ReadabilityColors colors;
    colors.fill = _ShardsReadabilityFill[index].rgb;
    colors.edge = _ShardsReadabilityEdge[index].rgb;
    colors.core = _ShardsReadabilityCore[index].rgb;
    return colors;
}

// 把"到边界的有符号距离"换成抗锯齿的覆盖率:depth 是"比边界再往里多少"(与 dist 同单位),
// px 是 dist 在一个像素上的变化量。
half ReadabilityCoverage(float dist, float depth, float px)
{
    return saturate((-dist - depth) / px + 0.5);
}

#endif
