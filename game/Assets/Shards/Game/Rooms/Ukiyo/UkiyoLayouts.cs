using System;
using System.IO;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 浮世绘世界按需读取自己的 rooms/index.json(StreamingAssets/Ukiyo),不注册到田园或样局模板池。
    /// 与 <see cref="CrossingLayouts"/> 同一套路:模板 id 只写在清单里,文件名等于 id。
    /// </summary>
    public static class UkiyoLayouts
    {
        /// <summary>模板目录名(相对 StreamingAssets)。</summary>
        public const string FolderName = "Ukiyo";

        private static IRoomTemplateSource _templates;

        /// <summary>全部浮世绘模板的来源;第一次使用时读取并校验。</summary>
        public static IRoomTemplateSource Source
        {
            get
            {
                _templates ??= LayoutRoomTemplateSource.LoadOrThrow(
                    new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, FolderName)),
                    new RoomBuildConfig());
                return _templates;
            }
        }

        /// <summary>按 id 取一个模板;没有时抛异常(试玩入口与测试用)。</summary>
        public static IRoomTemplate Resolve(string id)
        {
            return Source.Find(id) ?? throw new InvalidOperationException($"未找到浮世绘房间模板 {id}。");
        }
    }
}
