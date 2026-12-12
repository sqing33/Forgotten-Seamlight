using UnityEngine;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 结束进程的统一出口:批处理模式的编辑器带退出码退出,打开着的编辑器只退出播放,独立构建正常退出。
    /// </summary>
    public static class AppExit
    {
        public static void Quit(int exitCode)
        {
#if UNITY_EDITOR
            if (Application.isBatchMode)
            {
                UnityEditor.EditorApplication.Exit(exitCode);
            }
            else
            {
                UnityEditor.EditorApplication.ExitPlaymode();
            }
#else
            Application.Quit(exitCode);
#endif
        }
    }
}
