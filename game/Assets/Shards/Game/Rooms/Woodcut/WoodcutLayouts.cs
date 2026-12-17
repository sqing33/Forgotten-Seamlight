using System;
using System.Collections.Generic;
using System.IO;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 木刻版画世界的布局入口:模板来自共享 Data/rooms(世界 world.woodcut),运行时只读共享目录。
    /// 与 <see cref="UkiyoLayouts"/> 同一做法;比例因子由传入的 <see cref="RoomBuildConfig"/> 决定(核心层全模板统一放大,比例设为 1 时保持 1:1)。
    /// </summary>
    public static class WoodcutLayouts
    {
        /// <summary>木刻版画世界的注册 id(与 worlds.json 一致)。</summary>
        public const string WorldId = WoodcutContent.WorldId;

        /// <summary>正式共享数据目录名。</summary>
        public const string DataFolderName = "Data";

        /// <summary>默认共享数据目录。</summary>
        public static string DefaultDirectory => Path.Combine(Application.streamingAssetsPath, DataFolderName);

        /// <summary>读取共享目录并筛出木刻版画模板;每次按传入的配置(含缩放比例)重新校验。</summary>
        public static IRoomTemplateSource LoadSource(RoomBuildConfig config = null, string directory = null)
        {
            directory ??= DefaultDirectory;
            var shared = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(directory), config ?? new RoomBuildConfig());
            return RoomTemplateSources.FilterWorld(shared, WorldId);
        }

        /// <summary>按 id 取一个木刻版画模板;没有时抛异常(试玩入口与测试用)。</summary>
        public static IRoomTemplate Resolve(string id, RoomBuildConfig config = null)
        {
            return LoadSource(config).Find(id) ?? throw new InvalidOperationException($"未找到木刻版画房间模板 {id}。");
        }

        /// <summary>本世界全部战斗模板的 id,按清单顺序。</summary>
        public static IReadOnlyList<string> CombatTemplateIds(RoomBuildConfig config = null)
        {
            var ids = new List<string>();
            foreach (var template in LoadSource(config).Templates)
            {
                if (template.Function == RoomFunction.Combat) ids.Add(template.Id);
            }
            return ids;
        }
    }
}
