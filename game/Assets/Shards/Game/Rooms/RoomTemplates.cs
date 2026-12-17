using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shards.Core.Data;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>搭一个房间时由调用方给出的东西。</summary>
    public sealed class RoomBuildContext
    {
        /// <summary>搭建与导航的调节数值;一般是 <c>GameTuning.Rooms</c>。</summary>
        public RoomBuildConfig Config { get; set; }

        /// <summary>
        /// 风格接缝:材质槽名(见 <see cref="RoomStyleSlots"/>)→ 材质,由世界的风格档案提供(design.md D16)。
        /// 留空时用平涂的占位材质。这里给出的材质归调用方所有,房间销毁时不会动它们。
        /// </summary>
        public Func<string, Material> Style { get; set; }

        /// <summary>房间原点(布局坐标的 (0, 0, 0))在世界里的位置。房间不转动。</summary>
        public Vector3 Origin { get; set; }

        /// <summary>房间的根物体挂在谁下面;留空时放在场景的根上。</summary>
        public Transform Parent { get; set; }
    }

    /// <summary>
    /// 一个房间模板(design.md D12):有稳定的 id,知道自己属于哪个房间类别,并且能把自己搭进场景。
    /// 布局数据是它现在唯一的实现;以后手工制作的美术房间用预制体实现同一个接口,以同样的 id 进入房间池。
    /// </summary>
    public interface IRoomTemplate
    {
        string Id { get; }

        /// <summary>所属碎片世界的 id。</summary>
        string World { get; }

        ViewModeId ViewMode { get; }

        RoomFunction Function { get; }

        /// <summary>
        /// 把房间搭进场景并烘焙导航网格。返回的 <see cref="Room"/> 归调用方所有,用完要 <see cref="Room.Dispose"/>。
        /// </summary>
        Room Build(RoomBuildContext context);
    }

    /// <summary>房间模板的来源:按 id 取模板。局流程只认这个接口,不关心模板是布局数据还是预制体。</summary>
    public interface IRoomTemplateSource
    {
        IReadOnlyList<IRoomTemplate> Templates { get; }

        /// <summary>没有这个 id 时返回空。</summary>
        IRoomTemplate Find(string id);
    }

    /// <summary>用布局数据搭出来的房间模板。</summary>
    public sealed class LayoutRoomTemplate : IRoomTemplate
    {
        public LayoutRoomTemplate(RoomLayout layout)
        {
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        }

        public RoomLayout Layout { get; }

        public string Id => Layout.Id;

        public string World => Layout.World;

        public ViewModeId ViewMode => Layout.ViewMode;

        public RoomFunction Function => Layout.Function;

        public Room Build(RoomBuildContext context) => RoomBuilder.Build(Layout, context);
    }

    /// <summary>
    /// 从数据目录读出的全部布局模板:<c>rooms/index.json</c> 列出 id,每个 id 对应 <c>rooms/&lt;id&gt;.json</c>。
    /// 模板 id 只写在清单这一个地方。
    /// </summary>
    public sealed class LayoutRoomTemplateSource : IRoomTemplateSource
    {
        private readonly List<IRoomTemplate> _templates = new List<IRoomTemplate>();
        private readonly Dictionary<string, LayoutRoomTemplate> _byId = new Dictionary<string, LayoutRoomTemplate>(StringComparer.Ordinal);

        private LayoutRoomTemplateSource()
        {
        }

        public IReadOnlyList<IRoomTemplate> Templates => _templates;

        public IRoomTemplate Find(string id) => FindLayoutTemplate(id);

        public LayoutRoomTemplate FindLayoutTemplate(string id)
        {
            return id != null && _byId.TryGetValue(id, out var template) ? template : null;
        }

        /// <summary>读取并校验全部模板;有任何问题就抛出 <see cref="ContentValidationException"/>,消息里逐条列出。</summary>
        public static LayoutRoomTemplateSource LoadOrThrow(IContentSource source, RoomBuildConfig config)
        {
            var issues = new List<ContentIssue>();
            var result = Load(source, config, issues);
            if (issues.Count > 0)
            {
                throw new ContentValidationException(issues);
            }

            return result;
        }

        /// <summary>
        /// 读取并校验全部模板,把问题加进 <paramref name="issues"/>。返回值里只有通过了校验的模板。
        /// </summary>
        public static LayoutRoomTemplateSource Load(IContentSource source, RoomBuildConfig config, List<ContentIssue> issues)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (issues == null)
            {
                throw new ArgumentNullException(nameof(issues));
            }

            var result = new LayoutRoomTemplateSource();
            foreach (var id in ReadIndex(source, issues))
            {
                var file = RoomLayoutFiles.FileOf(id);
                if (!source.Exists(file))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.MissingFile, file, id, null, $"模板清单里有 \"{id}\",但找不到它的文件 {source.Describe(file)}。"));
                    continue;
                }

                var before = issues.Count;
                var layout = RoomLayoutReader.Read(id, source.ReadText(file), issues);
                if (layout == null)
                {
                    continue;
                }

                // 比例因子落在读入之后、校验与搭建之前：几何、坐标和后续校验阈值/视角都读同一份结果。
                RoomLayoutScale.Apply(layout, config);
                RoomLayoutValidator.Validate(layout, config, issues);
                if (issues.Count == before)
                {
                    var template = new LayoutRoomTemplate(layout);
                    result._templates.Add(template);
                    result._byId.Add(id, template);
                }
            }

            if (issues.Count == 0)
            {
                RoomCatalogRules.Validate(result, config.Rules, issues);
            }

            return result;
        }

        /// <summary>读模板清单里的 id 列表(不读各模板的文件)。</summary>
        public static IReadOnlyList<string> ReadIndex(IContentSource source, List<ContentIssue> issues)
        {
            var ids = new List<string>();
            const string file = RoomLayoutFiles.IndexFile;
            if (!source.Exists(file))
            {
                issues.Add(new ContentIssue(ContentIssueCode.MissingFile, file, null, null, $"找不到房间模板清单 {source.Describe(file)}。"));
                return ids;
            }

            JToken root;
            try
            {
                root = ContentJson.Parse(source.ReadText(file));
            }
            catch (JsonException exception)
            {
                issues.Add(new ContentIssue(ContentIssueCode.ParseError, file, null, null, "不是合法的 JSON:" + exception.Message));
                return ids;
            }

            if (!(root is JObject document) || !(document["templates"] is JArray list))
            {
                issues.Add(new ContentIssue(ContentIssueCode.ParseError, file, null, "templates", "清单要写成 { \"templates\": [ \"<模板 id>\", … ] }。"));
                return ids;
            }

            foreach (var property in document.Properties())
            {
                if (property.Name != "templates")
                {
                    issues.Add(new ContentIssue(ContentIssueCode.ParseError, file, null, property.Name, "未知字段。清单里只有 templates 一个字段。"));
                }
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].Type != JTokenType.String || string.IsNullOrWhiteSpace((string)list[i]))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.ParseError, file, null, $"templates[{i}]", "模板 id 要写成非空的字符串。"));
                    continue;
                }

                var id = (string)list[i];
                if (!seen.Add(id))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.DuplicateId, file, id, $"templates[{i}]", "模板 id 在清单里重复了。"));
                    continue;
                }

                ids.Add(id);
            }

            if (ids.Count == 0 && issues.Count == 0)
            {
                issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, file, null, "templates", "清单里一个模板都没有。"));
            }

            return ids;
        }
    }

    /// <summary>
    /// 对整个模板集合的要求(room-system 规格"房间模板"):一个房间类别的战斗模板不能只有一个,
    /// 起始、休整、Boss 各至少有一个模板。
    /// </summary>
    public static class RoomCatalogRules
    {
        public static void Validate(IRoomTemplateSource source, RoomRuleConfig rules, List<ContentIssue> issues)
        {
            var combatPerCategory = new Dictionary<(string World, ViewModeId Mode), int>();
            var perFunction = new Dictionary<RoomFunction, int>();
            foreach (var template in source.Templates)
            {
                perFunction.TryGetValue(template.Function, out var count);
                perFunction[template.Function] = count + 1;
                if (template.Function == RoomFunction.Combat)
                {
                    var key = (template.World, template.ViewMode);
                    combatPerCategory.TryGetValue(key, out var combat);
                    combatPerCategory[key] = combat + 1;
                }
            }

            const string file = RoomLayoutFiles.IndexFile;
            foreach (var pair in combatPerCategory)
            {
                if (pair.Value < rules.MinCombatTemplatesPerCategory)
                {
                    issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, file, null, "templates",
                        $"房间类别 {pair.Key.World} × {RoomLayoutReader.EnumName(pair.Key.Mode)} 只有 {pair.Value} 个战斗模板,每个类别至少要有 {rules.MinCombatTemplatesPerCategory} 个。"));
                }
            }

            foreach (var function in new[] { RoomFunction.Start, RoomFunction.Combat, RoomFunction.Rest, RoomFunction.Boss })
            {
                if (!perFunction.ContainsKey(function))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, file, null, "templates",
                        $"没有功能类型为 {RoomLayoutReader.EnumName(function)} 的模板,至少要有一个。"));
                }
            }
        }
    }

    /// <summary>按世界筛选或合并模板来源:多个画风的布局统一从共享 Data 读取时用。</summary>
    public static class RoomTemplateSources
    {
        public static IRoomTemplateSource Create(IEnumerable<IRoomTemplate> templates)
        {
            var list = new List<IRoomTemplate>();
            var byId = new Dictionary<string, IRoomTemplate>(StringComparer.Ordinal);
            foreach (var template in templates)
            {
                if (template == null || byId.ContainsKey(template.Id)) continue;
                list.Add(template);
                byId[template.Id] = template;
            }
            return new View(list, byId);
        }

        public static IRoomTemplateSource FilterWorld(IRoomTemplateSource source, string worldId)
        {
            var list = new List<IRoomTemplate>();
            foreach (var template in source.Templates)
            {
                if (string.Equals(template.World, worldId, StringComparison.Ordinal)) list.Add(template);
            }
            return Create(list);
        }

        public static IRoomTemplateSource Combine(params IRoomTemplateSource[] sources)
        {
            var list = new List<IRoomTemplate>();
            foreach (var source in sources)
            {
                if (source != null) list.AddRange(source.Templates);
            }
            return Create(list);
        }

        private sealed class View : IRoomTemplateSource
        {
            private readonly IReadOnlyList<IRoomTemplate> _templates;
            private readonly Dictionary<string, IRoomTemplate> _byId;

            public View(List<IRoomTemplate> templates, Dictionary<string, IRoomTemplate> byId)
            {
                _templates = templates;
                _byId = byId;
            }

            public IReadOnlyList<IRoomTemplate> Templates => _templates;

            public IRoomTemplate Find(string id) => id != null && _byId.TryGetValue(id, out var template) ? template : null;
        }
    }
}
