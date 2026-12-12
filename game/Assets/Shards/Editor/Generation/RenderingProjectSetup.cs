using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Shards.Editor.Generation
{
    /// <summary>
    /// 用代码落实渲染管线的设置(design.md D2:设置资产不手改;D16:逐材质风格化)。可以重复执行。
    /// 对 <c>Assets/Settings/</c> 下的每一份 URP 管线资产与渲染器资产:
    /// <list type="bullet">
    /// <item>停用模板自带的屏幕空间环境光遮蔽:本工程的赛璐璐与水彩着色器不读它,开着只是白白多一遍法线预渲染和一次全屏计算;</item>
    /// <item>关掉不透明纹理的拷贝:没有着色器取用;</item>
    /// <item>PC 档开 4 倍多重采样:深棕细描边和可读性元素的边缘只有两三个像素宽,没有抗锯齿会闪。</item>
    /// </list>
    /// </summary>
    public static class RenderingProjectSetup
    {
        public const string SettingsFolder = "Assets/Settings";
        public const string DesktopPipelineAssetName = "PC_RPAsset";
        public const int DesktopMsaaSamples = 4;

        public static void Apply()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { SettingsFolder }))
            {
                var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                var changed = false;
                if (pipeline.supportsCameraOpaqueTexture)
                {
                    pipeline.supportsCameraOpaqueTexture = false;
                    changed = true;
                }

                if (pipeline.name == DesktopPipelineAssetName && pipeline.msaaSampleCount != DesktopMsaaSamples)
                {
                    pipeline.msaaSampleCount = DesktopMsaaSamples;
                    changed = true;
                }

                if (changed)
                {
                    EditorUtility.SetDirty(pipeline);
                }
            }

            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { SettingsFolder }))
            {
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (var feature in renderer.rendererFeatures)
                {
                    if (feature is ScreenSpaceAmbientOcclusion && feature.isActive)
                    {
                        feature.SetActive(false);
                        EditorUtility.SetDirty(feature);
                        EditorUtility.SetDirty(renderer);
                    }
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[Shards][Generate] 已应用渲染管线设置(停用 SSAO、关闭不透明纹理拷贝、PC 档 4 倍多重采样)。");
        }
    }
}
