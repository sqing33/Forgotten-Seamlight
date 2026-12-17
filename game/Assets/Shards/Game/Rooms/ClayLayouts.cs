using System;
using System.IO;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>黏土世界按需读取自己的 rooms/index.json(StreamingAssets/Clay),不注册到田园、水墨或样局模板池。</summary>
    public static class ClayLayouts
    {
        private static LayoutRoomTemplateSource _templates;

        /// <summary>黏土世界全部模板;首次访问时读取并校验。</summary>
        public static LayoutRoomTemplateSource Source => _templates ??= Load();

        public static IRoomTemplate Resolve(string id)
        {
            return Source.Find(id) ?? throw new InvalidOperationException($"未找到黏土房间模板 {id}。");
        }

        /// <summary>直接拿布局数据(测试与布景用)。</summary>
        public static RoomLayout Layout(string id)
        {
            return Source.Find(id) is LayoutRoomTemplate template
                ? template.Layout
                : throw new InvalidOperationException($"未找到黏土房间模板 {id}。");
        }

        private static LayoutRoomTemplateSource Load() =>
            LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Clay")),
                new RoomBuildConfig());
    }
}
