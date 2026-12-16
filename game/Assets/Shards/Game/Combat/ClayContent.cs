using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using Shards.Game.Boot;
using UnityEngine;

namespace Shards.Game.Combat
{
    /// <summary>
    /// 黏土世界的数据增量装载:条目只放在 StreamingAssets/Clay/data 下(worlds/enemies/zh-Hans 键三张表),
    /// 装载时与共享数据根的基础表合并成一份完整内容库——与 <see cref="GameContent"/> 的 CrossingSource
    /// 同一种合并方式,但共享根的文件本身一个字节都不改,并行分支之间零冲突。
    /// 合并结果经过同一套启动校验(引用、行为、本地化键),缺键照样会被校验抓出来。
    /// </summary>
    public static class ClayContent
    {
        /// <summary>黏土增量在 StreamingAssets 下的目录名。</summary>
        public const string DataFolderName = "Clay";

        /// <summary>增量表的缺省位置。编辑器里是 Assets/StreamingAssets/Clay/data,构建后同构。</summary>
        public static string ClayDataDirectory =>
            Path.Combine(Application.streamingAssetsPath, DataFolderName, "data");

        private sealed class ClaySource : IContentSource
        {
            private readonly DirectoryContentSource _base;
            private readonly DirectoryContentSource _clay;

            public ClaySource(string baseDirectory)
            {
                _base = new DirectoryContentSource(baseDirectory);
                _clay = new DirectoryContentSource(ClayDataDirectory);
            }

            public bool Exists(string path) => _base.Exists(path);

            public string Describe(string path) => _base.Describe(path);

            public string ReadText(string path)
            {
                if (path == "worlds.json" || path == "enemies.json")
                {
                    var list = (JArray)ContentJson.Parse(_base.ReadText(path));
                    foreach (var item in (JArray)ContentJson.Parse(_clay.ReadText(path)))
                    {
                        list.Add(item);
                    }
                    return list.ToString(Newtonsoft.Json.Formatting.None);
                }
                if (path != null && path.Replace('\\', '/').EndsWith("localization/zh-Hans.json"))
                {
                    var table = (JObject)ContentJson.Parse(_base.ReadText(path));
                    foreach (var key in ((JObject)ContentJson.Parse(_clay.ReadText("zh-Hans.keys.json"))).Properties())
                    {
                        table[key.Name] = key.Value;
                    }
                    return table.ToString(Newtonsoft.Json.Formatting.None);
                }
                return _base.ReadText(path);
            }
        }

        private static readonly Dictionary<string, ContentLoadResult> _augmented =
            new Dictionary<string, ContentLoadResult>();

        /// <summary>
        /// 基础表加黏土增量合并后的完整内容库(经过启动校验)。基础表目录与启动装配同序:
        /// DataDirectoryOverride ?? Options.DataDirectory ?? 默认目录,带覆盖目录启动时不会按错表校验。
        /// </summary>
        public static ContentLoadResult Augmented(string baseDirectory = null)
        {
            var directory = baseDirectory ?? GameContent.DefaultDataDirectory;
            if (!_augmented.TryGetValue(directory, out var result))
            {
                result = ContentLoader.Load(new ClaySource(directory)).ThrowIfInvalid();
                _augmented[directory] = result;
            }
            return result;
        }

        /// <summary>
        /// 把黏土条目注入当前生效的内容库与本地化表(幂等:按 id 查过才加)。
        /// 试玩入口、截图场景点与测试在生成泥团敌人之前调用。
        /// </summary>
        public static void Apply(GameBootstrap boot)
        {
            if (boot == null || boot.Combat == null) return;
            var baseDirectory = boot.DataDirectoryOverride ?? boot.Options.DataDirectory ?? GameContent.DefaultDataDirectory;
            var augmented = Augmented(baseDirectory);
            var database = augmented.Database;
            if (!boot.Combat.Content.Worlds.Contains("world.clay"))
            {
                boot.Combat.Content.Worlds.Add(database.Worlds.Get("world.clay"));
            }
            if (!boot.Combat.Content.Enemies.Contains("enemy.clay_lump"))
            {
                boot.Combat.Content.Enemies.Add(database.Enemies.Get("enemy.clay_lump"));
            }
            // 本地化整表换成合并表:基础键与黏土键都在,运行时不会再显示 ⟦键名⟧。
            boot.Localizer?.SetLanguage(augmented.Localization);
        }
    }
}
