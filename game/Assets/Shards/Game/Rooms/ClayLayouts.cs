using System;
using System.Collections.Generic;
using System.IO;
using Shards.Core.Data;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>
    /// 黏土世界的布局入口:可进正式池的战斗/休整模板从共享 Data/rooms 读取;
    /// 仅独立入口使用的起始与首领布局仍以包内根 StreamingAssets/Clay/rooms 为数据来源。
    /// 两边文件互不重复,避免副本漂移。
    /// </summary>
    public static class ClayLayouts
    {
        private static IRoomTemplateSource _templates;

        /// <summary>黏土世界全部模板(共享池 5 张 + 包内专属 2 张);第一次访问时读取并校验。</summary>
        public static IRoomTemplateSource Source => _templates ??= Load();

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

        private static IRoomTemplateSource Load()
        {
            var config = new RoomBuildConfig();
            var shared = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Data")), config);
            var filtered = RoomTemplateSources.FilterWorld(shared, "world.clay");

            var issues = new List<ContentIssue>();
            var exclusive = LoadExclusive(config, issues);
            if (issues.Count > 0)
            {
                throw new ContentValidationException(issues);
            }

            return RoomTemplateSources.Combine(filtered, exclusive);
        }

        private static IRoomTemplateSource LoadExclusive(RoomBuildConfig config, List<ContentIssue> issues)
        {
            var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Clay"));
            var templates = new List<IRoomTemplate>();
            foreach (var id in LayoutRoomTemplateSource.ReadIndex(source, issues))
            {
                var file = RoomLayoutFiles.FileOf(id);
                if (!source.Exists(file))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.MissingFile, file, id, null,
                        $"模板清单里有 \"{id}\",但找不到它的文件 {source.Describe(file)}。"));
                    continue;
                }

                var before = issues.Count;
                var layout = RoomLayoutReader.Read(id, source.ReadText(file), issues);
                if (layout == null)
                {
                    continue;
                }

                RoomLayoutScale.Apply(layout, config);
                RoomLayoutValidator.Validate(layout, config, issues);
                if (issues.Count == before)
                {
                    templates.Add(new LayoutRoomTemplate(layout));
                }
            }

            return RoomTemplateSources.Create(templates);
        }

        /// <summary>磁盘上的未放大布局:共享 Data/rooms 与包内 Clay/rooms 两边按 id 查找,不应用比例缩放。测试与放大前实拍对照用。</summary>
        public static RoomLayout RawLayout(string id)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentNullException(nameof(id));
            var issues = new List<ContentIssue>();
            var shared = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Data"));
            var file = RoomLayoutFiles.FileOf(id);
            RoomLayout layout = null;
            if (shared.Exists(file))
            {
                layout = RoomLayoutReader.Read(id, shared.ReadText(file), issues);
            }
            else
            {
                var exclusive = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Clay"));
                if (exclusive.Exists(file))
                {
                    layout = RoomLayoutReader.Read(id, exclusive.ReadText(file), issues);
                }
            }

            if (layout == null)
            {
                issues.Add(new ContentIssue(ContentIssueCode.MissingFile, file, id, null,
                    $"找不到黏土房间模板 {id} 的磁盘布局。"));
            }

            if (issues.Count > 0)
            {
                throw new ContentValidationException(issues);
            }

            return layout;
        }

        /// <summary>清掉缓存(测试换目录时用)。</summary>
        public static void ResetCache()
        {
            _templates = null;
        }
    }
}
