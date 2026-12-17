using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Build;
using Shards.Core.Localization;

namespace Shards.Core.Data
{
    /// <summary>
    /// 指定组合(combinations.json):同时持有列出的两到三件模组或遗物时触发额外的组合效果。
    /// requires 里的 id 必须指向模组表或遗物表里的定义(由 <see cref="CombinationDataRules"/> 做跨表校验)。
    /// </summary>
    public sealed class CombinationDef : ContentDef
    {
        /// <summary>构成组合的物品 id 列表,两到三件,不能重复。</summary>
        [JsonProperty(Required = Required.Always)]
        public List<string> Requires { get; set; }

        public override Type BehaviorContract
        {
            get { return typeof(ICombinationBehavior); }
        }

        public override bool BehaviorRequired
        {
            get { return true; }
        }

        public override LocArgs CreateLocArgs()
        {
            LocArgs args = base.CreateLocArgs();
            args["count"] = Requires == null ? 0 : Requires.Count;
            return args;
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            if (string.IsNullOrEmpty(DescKey))
            {
                issues.Invalid("descKey", "指定组合必须有说明");
            }

            if (Requires == null || Requires.Count < 2 || Requires.Count > 3)
            {
                issues.Invalid("requires", "指定组合必须由两到三件物品组成,当前为 " + (Requires == null ? 0 : Requires.Count) + " 件");
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Requires.Count; i++)
            {
                if (string.IsNullOrEmpty(Requires[i]))
                {
                    issues.Invalid("requires[" + i + "]", "物品 id 不能为空");
                    continue;
                }

                if (!seen.Add(Requires[i]))
                {
                    issues.Invalid("requires[" + i + "]", "同一个组合里不能重复列出 " + Requires[i]);
                }
            }
        }
    }

    /// <summary>指定组合的跨表规则:requires 只能引用模组表或遗物表里存在的定义。</summary>
    public static class CombinationDataRules
    {
        public static void Validate(ContentDatabase database, List<ContentIssue> issues)
        {
            if (database == null || database.Combinations == null)
            {
                return;
            }

            foreach (CombinationDef def in database.Combinations.Items)
            {
                if (def.Requires == null)
                {
                    continue;
                }

                for (int i = 0; i < def.Requires.Count; i++)
                {
                    string id = def.Requires[i];
                    if (string.IsNullOrEmpty(id))
                    {
                        continue;
                    }

                    if (!database.Mods.Contains(id) && !database.Relics.Contains(id))
                    {
                        issues.Add(new ContentIssue(ContentIssueCode.DanglingReference, ContentTables.Combinations, def.Id,
                            "requires[" + i + "]", "指定组合只能引用模组或遗物;" + id + " 不在这两张表里"));
                    }
                }
            }
        }
    }
}
