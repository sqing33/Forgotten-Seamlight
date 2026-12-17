using System;
using Shards.Core.Data;
using Shards.Core.Localization;

namespace Shards.Game.Combat
{
    /// <summary>
    /// 浮世绘世界的内容入口:世界定义、原生敌人与本地化已迁入共享 Data 表,
    /// 这里保留同一套读取/注入方法给试玩入口与测试(幂等)。
    /// 房间布局仍由 StreamingAssets/Ukiyo 的独立清单读取(<see cref="Shards.Game.Rooms.UkiyoLayouts"/>)。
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

        /// <summary>读取并校验共享数据目录(浮世绘条目已并入主表);有任何问题就抛异常。</summary>
        public static ContentLoadResult Load(string dataDirectory) =>
            ContentLoader.Load(new DirectoryContentSource(dataDirectory)).ThrowIfInvalid();

        /// <summary>把浮世绘的世界与敌人并进一份已加载的内容库(幂等:已存在的不重复加)。</summary>
        public static void ApplyTo(ContentDatabase database, ContentLoadResult loaded)
        {
            if (database == null) throw new ArgumentNullException(nameof(database));
            if (loaded == null) throw new ArgumentNullException(nameof(loaded));
            if (!database.Worlds.TryGet(WorldId, out _) && loaded.Database.Worlds.TryGet(WorldId, out var world))
            {
                database.Worlds.Add(world);
            }

            foreach (var id in new[] { ReefbackId, CrestletId })
            {
                if (!database.Enemies.TryGet(id, out _) && loaded.Database.Enemies.TryGet(id, out var enemy))
                {
                    database.Enemies.Add(enemy);
                }
            }
        }

        /// <summary>把本地化增量写回运行期文本表(幂等:已有键不覆盖)。</summary>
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
    }
}
