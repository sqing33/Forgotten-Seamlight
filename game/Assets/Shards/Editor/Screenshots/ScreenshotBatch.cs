using System;
using Shards.Editor.Generation;
using Shards.Game.Boot;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Shards.Editor.Screenshots
{
    /// <summary>
    /// 截图子命令在编辑器这一侧的入口(design.md D21):打开 <c>Main.unity</c> 并进入播放。
    /// 之后由游戏内的 <c>ScreenshotRunner</c> 读同一份命令行参数(<c>-shardsScreenshot</c>、<c>-shardsSeed</c>、
    /// <c>-shardsScreenshotDir</c>),截图并带退出码结束编辑器。
    /// </summary>
    public static class ScreenshotBatch
    {
        public static void Run()
        {
            var options = LaunchOptions.Parse(Environment.GetCommandLineArgs());
            if (!options.IsScreenshotRun)
            {
                Debug.LogError($"[Shards][Screenshot] 失败:缺少 {LaunchOptions.ScreenshotArgument} <场景点> 参数。");
                EditorApplication.Exit(2);
                return;
            }

            EditorSceneManager.OpenScene(MainSceneGenerator.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }
    }
}
