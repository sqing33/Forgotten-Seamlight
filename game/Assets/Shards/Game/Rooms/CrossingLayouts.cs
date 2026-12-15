using System;
using System.IO;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>两层样局按需读取自己的 rooms/index.json，不注册到田园模板池。</summary>
    public static class CrossingLayouts
    {
        private static LayoutRoomTemplateSource _templates;

        public static IRoomTemplate Resolve(string id)
        {
            _templates ??= LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Crossing")),
                new RoomBuildConfig());
            return _templates.Find(id) ?? throw new InvalidOperationException($"未找到样局房间模板 {id}。");
        }
    }
}
