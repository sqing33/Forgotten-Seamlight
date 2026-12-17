using System.IO;
using Shards.Game.Boot;
using UnityEditor;
using UnityEngine;

namespace Shards.Editor.Dunhuang
{
    /// <summary>编辑器里的敦煌试玩入口:写一个标记文件并进入播放模式;运行时的 DunhuangPlaytest 消费标记后接管。</summary>
    public static class DunhuangPlaytestMenu
    {
        [MenuItem("Shards/敦煌壁画 · 独立试玩入口")]
        public static void EnterPlaytest()
        {
            var marker = Path.GetFullPath(Path.Combine(Application.dataPath, "..", DunhuangPlaytest.MarkerRelativePath));
            Directory.CreateDirectory(Path.GetDirectoryName(marker));
            File.WriteAllText(marker, "dunhuang");
            EditorApplication.isPlaying = true;
        }
    }
}
