using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 彩色玻璃世界的专属内容条目:世界定义与棱镜哨兵放在 StreamingAssets/StainedGlass/data,
    /// 不写共享 Data 根,避免与剪纸、黏土等分支在 enemies/worlds 上硬冲突;
    /// 运行时注入已加载的内容库(幂等),世界规则与试玩入口都在用之前调用。
    /// </summary>
    public static class StainedGlassContent
    {
        private const string WorldFile = "worlds.json";
        private const string EnemyFile = "enemies.json";
        private static readonly HashSet<ContentDatabase> _injected = new HashSet<ContentDatabase>();

        /// <summary>把专属条目注入主库与样局库( whichever 可用);重复调用安全。</summary>
        public static void EnsureInstalled(GameBootstrap boot)
        {
            if (boot == null)
            {
                return;
            }

            var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, StainedGlassLayouts.Folder, "data"));
            foreach (var database in new[] { boot.ContentDatabase, boot.CrossingContent })
            {
                if (database == null || !_injected.Add(database))
                {
                    continue;
                }

                if (source.Exists(WorldFile))
                {
                    Inject(database.Worlds, source, WorldFile);
                }

                if (source.Exists(EnemyFile))
                {
                    Inject(database.Enemies, source, EnemyFile);
                }
            }
        }

        private static void Inject<T>(ContentTable<T> table, IContentSource source, string file) where T : ContentDef
        {
            var issues = new List<ContentIssue>();
            JToken root;
            try
            {
                root = ContentJson.Parse(source.ReadText(file));
            }
            catch (System.Exception problem)
            {
                Debug.LogWarning($"[Shards][Glass] 专属内容 {file} 解析失败:{problem.Message}");
                return;
            }

            if (root is not JArray array)
            {
                Debug.LogWarning($"[Shards][Glass] 专属内容 {file} 要写成定义对象的数组。");
                return;
            }

            table.Load(array, ContentJson.CreateSerializer(), issues);
            if (issues.Count > 0)
            {
                Debug.LogWarning($"[Shards][Glass] 专属内容 {file} 有 {issues.Count} 个问题:{string.Join("; ", issues)}");
            }
        }
    }
}
