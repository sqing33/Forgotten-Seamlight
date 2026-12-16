using System;
using System.IO;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 像素世界专属的布局模板源:从像素数据目录(PixelData/rooms)读取,不注册进田园模板池。
    /// 整合时把像素布局并入共享 Data/rooms 与清单后,这里指过去的目录换成共享目录即可。
    /// </summary>
    public static class PixelLayouts
    {
        /// <summary>像素世界的注册 id(与 worlds.json 一致)。</summary>
        public const string WorldId = "world.pixel";

        /// <summary>像素数据目录名(StreamingAssets 下,与 Data、Crossing 并列)。</summary>
        public const string DataFolderName = "PixelData";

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
