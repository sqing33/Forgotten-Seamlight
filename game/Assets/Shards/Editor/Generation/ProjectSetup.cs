using UnityEditor;
using UnityEngine;

namespace Shards.Editor.Generation
{
    /// <summary>
    /// 用代码落实的工程设置(design.md D2:设置资产不手改)。可以重复执行。
    /// </summary>
    public static class ProjectSetup
    {
        public const string ProductName = "Shards";
        public const string CompanyName = "Shards";

        /// <summary>URP 模板登记的"工程级输入动作"配置项;模板自带的示例动作资产已删除,输入动作由任务 6.1 另建。</summary>
        private const string TemplateInputActionsConfig = "com.unity.input.settings.actions";

        public static void Apply()
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.companyName = CompanyName;

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainSceneGenerator.ScenePath, true),
            };

            var hasInputActions = EditorBuildSettings.TryGetConfigObject<Object>(TemplateInputActionsConfig, out var inputActions)
                                  && inputActions != null;
            if (!hasInputActions)
            {
                EditorBuildSettings.RemoveConfigObject(TemplateInputActionsConfig);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[Shards][Generate] 已应用工程设置(产品名、构建场景列表)。");
        }
    }
}
