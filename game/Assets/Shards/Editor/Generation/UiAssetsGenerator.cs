using System.IO;
using Shards.Game.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Editor.Generation
{
    /// <summary>
    /// 生成界面用的设置资产(design.md D2、D17):UI Toolkit 的面板设置。
    /// </summary>
    /// <remarks>
    /// 面板设置必须是磁盘上的资产而不能在运行时凭空创建:它序列化着 UI Toolkit 自己的着色器引用
    /// (编辑器在创建资产时填好),独立构建靠这些引用把着色器带进包里。运行时由 <see cref="UiRoot"/>
    /// 从 Resources 读出后复制一份使用。主题是文本文件 <c>ShardsTheme.tss</c>,这里只是把它挂上去。
    /// 资产已存在时原地更新,GUID 不变。
    /// </remarks>
    public static class UiAssetsGenerator
    {
        public const string PanelSettingsPath = "Assets/Generated/Resources/" + UiTheme.PanelSettingsResourcePath + ".asset";
        public const string ThemePath = "Assets/Shards/Game/UI/Theme/ShardsTheme.tss";

        public static void Generate()
        {
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            if (theme == null)
            {
                throw new FileNotFoundException($"找不到界面主题 {ThemePath}。");
            }

            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (settings == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PanelSettingsPath));
                AssetDatabase.Refresh();
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            }

            settings.themeStyleSheet = theme;

            // 以 1920×1080 为基准、按屏幕高度缩放:USS 里的像素就是 1080p 下的像素(正文不小于 18 像素)。
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(UiTheme.ReferenceWidth, UiTheme.ReferenceHeight);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 1f;
            settings.sortingOrder = 0f;
            settings.targetTexture = null;
            settings.clearColor = false;
            settings.clearDepthStencil = true;

            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Shards][Generate] 已生成 {PanelSettingsPath}");
        }
    }
}
