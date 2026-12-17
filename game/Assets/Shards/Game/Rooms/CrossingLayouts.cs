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
            // 玻璃六图只在包内专属根,共享 Crossing/rooms 不携带副本;与 BindCrossing 同口径回退到专属源。
            return _templates.Find(id) ?? StainedGlassLayouts.Source.Find(id)
                ?? throw new InvalidOperationException($"未找到样局房间模板 {id}。");
        }
    }
}
