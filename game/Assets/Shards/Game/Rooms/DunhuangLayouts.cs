using System.Collections.Generic;
using System.IO;
using System;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>敦煌壁画世界按需读取自己的房间模板包(StreamingAssets/Dunhuang),不注册到田园模板池(同 <see cref="CrossingLayouts"/> 的做法)。</summary>
    public static class DunhuangLayouts
    {
        /// <summary>敦煌内容包在 StreamingAssets 下的目录名。</summary>
        public const string PackFolderName = "Dunhuang";

        /// <summary>内容包根目录。</summary>
        public static string PackDirectory => Path.Combine(Application.streamingAssetsPath, PackFolderName);

        private static LayoutRoomTemplateSource _templates;

        /// <summary>包里的全部房间模板。</summary>
        public static IRoomTemplateSource Source =>
            _templates ??= LayoutRoomTemplateSource.LoadOrThrow(new DirectoryContentSource(PackDirectory), new RoomBuildConfig());

        /// <summary>按 id 取模板;没有时抛异常。</summary>
        public static LayoutRoomTemplate Resolve(string id) =>
            (LayoutRoomTemplate)(Source.Find(id) ?? throw new InvalidOperationException($"未找到敦煌房间模板 {id}。"));

        /// <summary>按原始(未缩放)尺寸读取包内模板，供放大前后对照与证据工具使用。</summary>
        public static RoomLayout LoadUnscaled(string id)
        {
            var issues = new List<ContentIssue>();
            var file = RoomLayoutFiles.FileOf(id);
            var path = Path.Combine(PackDirectory, file);
            if (!File.Exists(path))
            {
                throw new InvalidOperationException($"未找到敦煌房间模板 {id} 的原始文件 {path}。");
            }

            var layout = RoomLayoutReader.Read(id, File.ReadAllText(path), issues);
            if (issues.Count > 0 || layout == null)
            {
                throw new ContentValidationException(issues);
            }

            return layout;
        }

        /// <summary>包里全部战斗模板的 id,按清单顺序。</summary>
        public static IReadOnlyList<string> CombatTemplateIds()
        {
            var ids = new List<string>();
            foreach (var template in Source.Templates)
            {
                if (template.Function == RoomFunction.Combat) ids.Add(template.Id);
            }
            return ids;
        }
    }
}
