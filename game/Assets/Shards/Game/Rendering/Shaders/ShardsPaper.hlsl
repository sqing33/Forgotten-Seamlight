#ifndef SHARDS_PAPER_INCLUDED
#define SHARDS_PAPER_INCLUDED

// 纸纹与噪声取样:赛璐璐、水彩、天空三个着色器共用。design.md D16。
// 先包含 URP 的 Core.hlsl,并在材质属性里声明 _PaperNoise,再包含本文件。

// 噪声贴图由 PaperTextures 在运行时生成(可平铺、线性空间),四个通道各是一种噪声:
//   R 低频洗色(颜料浓淡的大块起伏)  G 纸纹(高频)  B 中频(回渗、边缘抖动)  A 与 R 无关的另一份低频
// 没有赋贴图时默认是中灰,所有效果自然归零。
TEXTURE2D(_PaperNoise);
SAMPLER(sampler_PaperNoise);

// 纸纹一个纹素在 1080p 下占多少像素。
#define SHARDS_PAPER_TEXEL_PIXELS 1.6
#define SHARDS_PAPER_NOISE_SIZE 256.0

// 屏幕空间的纸纹坐标:纸是画面的纸,不是物体表面的贴图,所以跟着屏幕走;随分辨率等比缩放。
float2 ShardsPaperUV(float4 positionCS)
{
    float scale = 1080.0 / GetScaledScreenParams().y;
    return positionCS.xy * scale / (SHARDS_PAPER_NOISE_SIZE * SHARDS_PAPER_TEXEL_PIXELS);
}

half ShardsPaperGrain(float4 positionCS)
{
    return SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, ShardsPaperUV(positionCS)).g - 0.5;
}

// 世界空间三向投影:任意尺寸的基础几何体不用展 UV 也能得到连续的纹理。
half4 ShardsTriplanarNoise(float3 positionWS, half3 normalWS, float metersPerTile)
{
    half3 weights = abs(normalWS);
    weights *= weights;
    weights *= weights;
    weights /= (weights.x + weights.y + weights.z);

    float3 q = positionWS / max(metersPerTile, 1e-3);
    half4 x = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, q.zy);
    half4 y = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, q.xz);
    half4 z = SAMPLE_TEXTURE2D(_PaperNoise, sampler_PaperNoise, q.xy);
    return x * weights.x + y * weights.y + z * weights.z;
}

#endif
