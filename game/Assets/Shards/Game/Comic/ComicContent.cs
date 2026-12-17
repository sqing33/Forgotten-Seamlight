using System;
using System.IO;
using Shards.Core.Data;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Game.Comic
{
    /// <summary>
    /// 美漫世界的内容入口:世界、敌人与房间模板均已并入共享 Data 表;
    /// 布局从共享 Data/rooms 读取并筛出 world.comic,不再保留独立的房间目录副本。
    /// </summary>
    public static class ComicContent
    {
        /// <summary>世界 id。</summary>
        public const string WorldId = "world.comic";

        /// <summary>招牌敌人:重拳怪。</summary>
        public const string HeavyPuncherId = "enemy.comic_heavypunch";

        /// <summary>正式共享数据目录名。</summary>
        public const string DataFolderName = "Data";

        private static string _cachedDirectory;
        private static IRoomTemplateSource _catalog;

        /// <summary>默认共享数据目录。</summary>
        public static string DefaultDirectory => Path.Combine(Application.streamingAssetsPath, DataFolderName);

        /// <summary>美漫房间目录:共享目录里的模板全部过同一套布局校验后筛出 world.comic。</summary>
        public static IRoomTemplateSource Catalog => LoadCatalog();

        /// <summary>从共享目录读取并筛出美漫模板;同一目录只加载一次。</summary>
        public static IRoomTemplateSource LoadCatalog(string directory = null)
        {
            directory ??= DefaultDirectory;
            if (_catalog != null && string.Equals(_cachedDirectory, directory, StringComparison.Ordinal))
            {
                return _catalog;
            }

            var shared = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(directory), new RoomBuildConfig());
            _catalog = RoomTemplateSources.FilterWorld(shared, WorldId);
            _cachedDirectory = directory;
            return _catalog;
        }

        /// <summary>按 id 取一份布局数据(每次都是新对象);没有时返回 null。</summary>
        public static RoomLayout GetLayout(string templateId) =>
            Catalog.Find(templateId) is LayoutRoomTemplate template ? template.Layout : null;

        /// <summary>
        /// 把美漫的世界定义与专属敌人注入内容库;二者已随共享 Data 在启动时载入,
        /// 保留该幂等入口供独立试玩与测试调用。
        /// </summary>
        public static void EnsureContent(ContentDatabase db)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }
        }

        /// <summary>清掉缓存(测试换目录时用)。</summary>
        public static void ResetCache()
        {
            _catalog = null;
            _cachedDirectory = null;
        }
    }
}
