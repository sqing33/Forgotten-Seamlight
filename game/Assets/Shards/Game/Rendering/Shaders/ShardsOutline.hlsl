#ifndef SHARDS_OUTLINE_INCLUDED
#define SHARDS_OUTLINE_INCLUDED

// 反向外壳描边(design.md D16)共用的顶点处理。先包含 URP 的 Core.hlsl 再包含本文件。
//
// 外壳沿法线外推。硬边网格(立方体、低面数模型)的法线在棱上是断开的,直接外推会让描边在棱角处裂开,
// 所以 OutlineMeshes(运行时)和 CharacterModelPostprocessor(导入时)会把"按位置平均过的平滑法线"
// 写进切线通道,并把 w 写成 2 作为标记。真正的切线 w 只会是 ±1,缺少切线通道时是 0 或 1,不会误判。
// 切线随蒙皮一起变换,所以蒙皮网格也适用。

float3 ShardsOutlineNormalOS(float3 normalOS, float4 tangentOS)
{
    return abs(tangentOS.w) > 1.5 ? tangentOS.xyz : normalOS;
}

// widthPixels:描边宽度,以 1080p 下的像素计(随分辨率等比缩放)。
// maxWorldWidth:描边在世界空间里的宽度上限(米),避免远处的小物体被描边吞掉。
float4 ShardsOutlinePositionCS(float3 positionOS, float3 outlineNormalOS, float widthPixels, float maxWorldWidth)
{
    float3 positionWS = TransformObjectToWorld(positionOS);
    float4 positionCS = TransformWorldToHClip(positionWS);
    float3 normalWS = TransformObjectToWorldNormal(outlineNormalOS);

    float4 screen = GetScaledScreenParams();

    // 裁剪空间里的法线方向换算成各向同性的像素方向。
    float3 normalCS = mul((float3x3)UNITY_MATRIX_VP, normalWS);
    float2 direction = normalCS.xy * screen.xy;
    float directionLength = length(direction);
    direction = directionLength > 1e-6 ? direction / directionLength : float2(0.0, 0.0);

    // 朝向镜头的法线不需要外推,只有轮廓处的法线才推满。
    float3 normalVS = mul((float3x3)UNITY_MATRIX_V, normalWS);
    float facing = saturate(length(normalVS.xy));

    float pixels = widthPixels * screen.y / 1080.0;
    // 这个深度上一个像素对应的世界长度;透视与正交投影同一个式子(正交时 w 恒为 1)。
    float worldPerPixel = abs(positionCS.w) * 2.0 / (screen.y * abs(UNITY_MATRIX_P[1][1]));
    pixels = min(pixels, maxWorldWidth / max(worldPerPixel, 1e-6));

    positionCS.xy += direction * (facing * pixels) * 2.0 / screen.xy * positionCS.w;
    return positionCS;
}

#endif
