using System.Collections;
using Shards.Game.Boot;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shards.Tests
{
    /// <summary>PlayMode 测试共用的场景装载。</summary>
    public static class TestScenes
    {
        public const string MainSceneName = "Main";

        /// <summary>重新加载 <c>Main.unity</c> 并等到启动对象完成初始化。</summary>
        public static IEnumerator LoadMain()
        {
            // 上一个测试改了设置是会存盘的;这里清掉,每个测试都从默认设置开始。
            TestUserDataFixture.StartFromDefaultSettings();
            yield return SceneManager.LoadSceneAsync(MainSceneName, LoadSceneMode.Single);
            yield return null;
        }

        public static GameBootstrap FindBootstrap() => Object.FindAnyObjectByType<GameBootstrap>();
    }
}
