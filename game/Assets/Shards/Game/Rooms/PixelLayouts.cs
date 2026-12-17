using System;
using System.IO;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 像素世界专属的布局模板源:从共享 Data/rooms 读取,由 PlanLayouts 统一登记进正式旅程。
    /// PixelData 只保留为分支快照与重建依据,运行时不直接读取它。
    /// </summary>
    public static class PixelLayouts
    {
        /// <summary>像素世界的注册 id(与 worlds.json 一致)。</summary>
        public const string WorldId = "world.pixel";

        /// <summary>正式共享数据目录名。像素快照 PixelData 不参与运行时加载。</summary>
        public const string DataFolderName = "Data";

        private static string _cachedDirectory;
        private static LayoutRoomTemplateSource _templates;

        /// <summary>默认像素数据目录。</summary>
        public static string DefaultDirectory => Path.Combine(Application.streamingAssetsPath, DataFolderName);

        /// <summary>读取并校验目录里的全部布局模板;同一目录只加载一次。</summary>
        public static IRoomTemplateSource LoadSource(string directory = null)
        {
            directory ??= DefaultDirectory;
            if (_templates != null && string.Equals(_cachedDirectory, directory, StringComparison.Ordinal))
            {
                return _templates;
            }

            _templates = LayoutRoomTemplateSource.LoadOrThrow(new DirectoryContentSource(directory), new RoomBuildConfig());
            _cachedDirectory = directory;
            return _templates;
        }

        /// <summary>按 id 取像素布局模板;没有时抛异常并写明找过的目录。</summary>
        public static IRoomTemplate Resolve(string id, string directory = null)
        {
            var source = LoadSource(directory);
            return source.Find(id) ?? throw new InvalidOperationException(
                $"未找到像素世界布局模板 {id}(数据目录 {directory ?? DefaultDirectory})。");
        }

        /// <summary>清掉缓存(测试换目录时用)。</summary>
        public static void ResetCache()
        {
            _templates = null;
            _cachedDirectory = null;
        }
    }
}
