using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using Shards.Core.Localization;
using UnityEngine;

namespace Shards.Game.Combat
{
    /// <summary>
    /// 浮世绘世界的内容数据:<c>Data/ukiyo/</c> 下的 worlds.json、enemies.json 与本地化增量
    /// 并进主数据表后整体校验(与样局的 <c>CrossingSource</c> 同一套路),
    /// 这样浮世绘的世界、原生敌人和文案走同一套启动校验,又不改动任何共享数据文件。
    /// </summary>
    public static class UkiyoContent
    {
        /// <summary>浮世绘世界的 id。</summary>
        public const string WorldId = "world.ukiyo";

        /// <summary>原生敌人:礁背兽。</summary>
        public const string ReefbackId = "enemy.ukiyo.reefback";

        /// <summary>原生敌人:浪灵。</summary>
        public const string CrestletId = "enemy.ukiyo.crestlet";

        /// <summary>本世界数据在数据根目录下的子目录名。</summary>
        public const string Folder = "ukiyo";

        /// <summary>读取并校验"主数据 + 浮世绘增量";有任何问题就抛异常。</summary>
        public static ContentLoadResult Load(string dataDirectory) =>
            ContentLoader.Load(new UkiyoSource(dataDirectory)).ThrowIfInvalid();

        /// <summary>把浮世绘的世界与敌人并进一份已加载的内容库(幂等:已存在的不重复加)。</summary>
        public static void ApplyTo(ContentDatabase database, ContentLoadResult loaded)
        {
            if (database == null) throw new ArgumentNullException(nameof(database));
            if (loaded == null) throw new ArgumentNullException(nameof(loaded));
            if (!database.Worlds.TryGet(WorldId, out _))
            {
                database.Worlds.Add(loaded.Database.Worlds.Get(WorldId));
            }

            foreach (var id in new[] { ReefbackId, CrestletId })
            {
                if (!database.Enemies.TryGet(id, out _))
                {
                    database.Enemies.Add(loaded.Database.Enemies.Get(id));
                }
            }
        }

        /// <summary>把本地化增量写回运行期文本表(幂等:已有键不覆盖)。
        /// HUD 接 ukiyo.warning / ukiyo.room.rule 之前,先经这里进表,避免显示 ⟦键名⟧。</summary>
        public static void ApplyLocalization(LocalizationTable runtime, ContentLoadResult loaded)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (loaded == null) throw new ArgumentNullException(nameof(loaded));

            foreach (var key in loaded.Localization.Keys)
            {
                if (!key.Contains("ukiyo", StringComparison.Ordinal))
                {
                    continue;
                }
                if (loaded.Localization.TryGet(key, out var text))
                {
                    runtime.Add(key, text);
                }
            }
        }

        private sealed class UkiyoSource : IContentSource
        {
            private readonly DirectoryContentSource _files;

            public UkiyoSource(string directory) => _files = new DirectoryContentSource(directory);

            public bool Exists(string path) => _files.Exists(path);

            public string Describe(string path) => _files.Describe(path);

            public string ReadText(string path)
            {
                var text = _files.ReadText(path);
                if (path == "worlds.json" || path == "enemies.json")
                {
                    var extraPath = Folder + "/" + path;
                    if (!_files.Exists(extraPath)) return text;
                    var list = (JArray)ContentJson.Parse(text);
                    var extra = (JArray)ContentJson.Parse(_files.ReadText(extraPath));
                    foreach (var item in extra) list.Add(item);
                    return list.ToString(Newtonsoft.Json.Formatting.None);
                }

                if (path == LocalizationTable.FilePath(LocalizationTable.SimplifiedChinese))
                {
                    var extraPath = Folder + "/localization.zh-Hans.json";
                    if (!_files.Exists(extraPath)) return text;
                    var table = (JObject)ContentJson.Parse(text);
                    var extra = (JObject)ContentJson.Parse(_files.ReadText(extraPath));
                    foreach (var entry in extra.Properties()) table[entry.Name] = entry.Value;
                    return table.ToString(Newtonsoft.Json.Formatting.None);
                }

                return text;
            }
        }
    }
}
