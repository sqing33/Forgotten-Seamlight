using System;
using System.IO;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 浮世绘世界的布局入口:模板来自共享 Data/rooms(世界 wall.ukiyo),运行时只读共享目录。
    /// </summary>
    public static class UkiyoLayouts
    {
        /// <summary>浮世绘世界的注册 id(与 worlds.json 一致)。</summary>
        public const string WorldId = "world.ukiyo";

        /// <summary>正式共享数据目录名。</summary>
        public const string DataFolderName = "Data";

        private static string _cachedDirectory;
        private static IRoomTemplateSource _templates;

        /// <summary>默认共享数据目录。</summary>
        public static string DefaultDirectory => Path.Combine(Application.streamingAssetsPath, DataFolderName);

        /// <summary>读取共享目录并筛出浮世绘模板;同一目录只加载一次。</summary>
        public static IRoomTemplateSource LoadSource(string directory = null)
        {
            directory ??= DefaultDirectory;
            if (_templates != null && string.Equals(_cachedDirectory, directory, StringComparison.Ordinal))
            {
                return _templates;
            }

            var shared = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(directory), new RoomBuildConfig());
            _templates = RoomTemplateSources.FilterWorld(shared, WorldId);
            _cachedDirectory = directory;
            return _templates;
        }

        /// <summary>全部浮世绘模板的来源;第一次使用时读取并校验。</summary>
        public static IRoomTemplateSource Source => LoadSource();

        /// <summary>按 id 取一个模板;没有时抛异常(试玩入口与测试用)。</summary>
        public static IRoomTemplate Resolve(string id)
        {
            return Source.Find(id) ?? throw new InvalidOperationException($"未找到浮世绘房间模板 {id}。");
        }

        /// <summary>清掉缓存(测试换目录时用)。</summary>
        public static void ResetCache()
        {
            _templates = null;
            _cachedDirectory = null;
        }
    }
}
