using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Data;
using Shards.Core.Difficulty;

namespace Shards.Core.Run
{
    /// <summary>
    /// 一个碎片世界(shard-worlds"碎片世界的构成"),来自 worlds.json。
    /// 规则核心关心的是它的名称、专属规则的名称与一句话说明、可用视角档位清单;
    /// 画风和专属规则的实现在游戏层按 id 约定查找,原生敌人由 enemies 表里的 worlds 字段指回这里。
    /// </summary>
    public sealed class WorldDef : ContentDef
    {
        /// <summary>专属规则名称的本地化键(例如"风场")。</summary>
        [JsonProperty(Required = Required.Always)]
        public string RuleNameKey { get; set; }

        /// <summary>专属规则一句话说明的本地化键:进房提示和暂停界面都显示它。</summary>
        [JsonProperty(Required = Required.Always)]
        public string RuleDescKey { get; set; }

        /// <summary>可用视角档位清单:只有清单里的档位才能和这个世界组成房间类别。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<ViewMode> ViewModes { get; set; }

        /// <summary>这个世界能否以给定的视角档位出现。</summary>
        public bool Allows(ViewMode viewMode)
        {
            return ViewModes != null && ViewModes.Contains(viewMode);
        }

        public override void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            base.CollectLocalizationKeys(keys);
            keys.Add(RuleNameKey, "ruleNameKey");
            keys.Add(RuleDescKey, "ruleDescKey");
        }

        public override void Validate(ContentIssueReporter issues)
        {
            if (ViewModes == null || ViewModes.Count == 0)
            {
                issues.Invalid("viewModes", "至少要有一个可用的视角档位");
                return;
            }

            var seen = new HashSet<ViewMode>();
            for (int i = 0; i < ViewModes.Count; i++)
            {
                if (!seen.Add(ViewModes[i]))
                {
                    issues.Invalid("viewModes[" + i + "]", "视角档位重复:" + ViewModes[i]);
                }
            }
        }
    }

    /// <summary>
    /// 房间模板的登记项(room-system"房间模板"),来自 room_templates.json。
    /// 这里只有局编排器选模板需要的东西:id、所属的房间类别、能用于哪些功能类型。
    /// 布局(场地、掩体、出生点、敌人出现点、门位)由游戏层按同一个 id 提供(D12)。
    /// </summary>
    public sealed class RoomTemplateDef : ContentDef
    {
        /// <summary>所属的碎片世界,引用 worlds 表。</summary>
        [JsonProperty(Required = Required.Always)]
        public string World { get; set; }

        /// <summary>视角档位。和世界一起构成这个模板的房间类别。</summary>
        [JsonProperty(Required = Required.Always)]
        public ViewMode ViewMode { get; set; }

        /// <summary>这个模板可以用于哪些功能类型的房间。战斗模板通常同时用于战斗、精英、高难。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<RoomFunction> Functions { get; set; }

        /// <summary>这个模板的房间类别。</summary>
        [JsonIgnore]
        public RoomCategory Category
        {
            get { return new RoomCategory(World, ViewMode); }
        }

        /// <summary>这个模板能否用于给定功能类型的房间。</summary>
        public bool Supports(RoomFunction function)
        {
            return Functions != null && Functions.Contains(function);
        }

        public override void CollectReferences(ContentReferenceCollector references)
        {
            base.CollectReferences(references);
            references.Add(ContentTables.Worlds, World, "world");
        }

        public override void Validate(ContentIssueReporter issues)
        {
            if (Functions == null || Functions.Count == 0)
            {
                issues.Invalid("functions", "至少要有一种功能类型");
                return;
            }

            var seen = new HashSet<RoomFunction>();
            for (int i = 0; i < Functions.Count; i++)
            {
                if (!seen.Add(Functions[i]))
                {
                    issues.Invalid("functions[" + i + "]", "功能类型重复:" + Functions[i]);
                }
            }
        }
    }

    /// <summary>房间类别(room-system"房间类别"):一个碎片世界加一个视角档位。</summary>
    public readonly struct RoomCategory : IEquatable<RoomCategory>
    {
        [JsonConstructor]
        public RoomCategory(string worldId, ViewMode viewMode)
        {
            WorldId = worldId;
            ViewMode = viewMode;
        }

        /// <summary>碎片世界,worlds 表里的 id。</summary>
        public string WorldId { get; }

        /// <summary>视角档位。</summary>
        public ViewMode ViewMode { get; }

        public bool Equals(RoomCategory other)
        {
            return string.Equals(WorldId, other.WorldId, StringComparison.Ordinal) && ViewMode == other.ViewMode;
        }

        public override bool Equals(object obj)
        {
            return obj is RoomCategory && Equals((RoomCategory)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (WorldId == null ? 0 : WorldId.GetHashCode()) * 397 + (int)ViewMode;
            }
        }

        public override string ToString()
        {
            return WorldId + " × " + ViewMode;
        }
    }

    /// <summary>按房间类别和功能类型查模板。</summary>
    public static class RoomTemplates
    {
        /// <summary>给定房间类别里能用于给定功能类型的模板,按表里的顺序。</summary>
        public static List<RoomTemplateDef> For(ContentDatabase content, RoomCategory category, RoomFunction function)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            var list = new List<RoomTemplateDef>();
            IReadOnlyList<RoomTemplateDef> all = content.RoomTemplates.Items;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Supports(function) && all[i].Category.Equals(category))
                {
                    list.Add(all[i]);
                }
            }

            return list;
        }

        /// <summary>给定房间类别里有没有能用于给定功能类型的模板。</summary>
        public static bool Any(ContentDatabase content, RoomCategory category, RoomFunction function)
        {
            IReadOnlyList<RoomTemplateDef> all = content.RoomTemplates.Items;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Supports(function) && all[i].Category.Equals(category))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>带兜底的世界表:未登记 id 回退田园世界定义,而不是抛 KeyNotFoundException。</summary>
    public sealed class WorldTableWithFallback : ContentTable<WorldDef>
    {
        public const string FallbackId = "world.pastoral";

        public WorldTableWithFallback(string name, string fileName) : base(name, fileName)
        {
        }

        public override WorldDef Get(string id)
        {
            return Contains(id) ? base.Get(id) : base.Get(FallbackId);
        }
    }
}
