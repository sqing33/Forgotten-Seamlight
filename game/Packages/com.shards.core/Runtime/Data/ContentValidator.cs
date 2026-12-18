using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Difficulty;
using Shards.Core.Localization;
using Shards.Core.Run;

namespace Shards.Core.Data
{
    /// <summary>
    /// 内容数据的启动校验:id 唯一、引用存在、本地化键存在、behavior 已注册,以及各类定义自己的取值规则。
    /// </summary>
    public static class ContentValidator
    {
        /// <summary>校验整个数据库,把发现的问题追加到 issues。</summary>
        public static void Validate(ContentDatabase database, LocalizationTable localization, BehaviorRegistry behaviors, List<ContentIssue> issues)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (localization == null)
            {
                throw new ArgumentNullException(nameof(localization));
            }

            if (behaviors == null)
            {
                throw new ArgumentNullException(nameof(behaviors));
            }

            if (issues == null)
            {
                throw new ArgumentNullException(nameof(issues));
            }

            CheckIds(database, issues);

            for (int t = 0; t < database.Tables.Count; t++)
            {
                IContentTable table = database.Tables[t];
                foreach (ContentDef def in table.Defs)
                {
                    CheckReferences(database, table.Name, def.Id, def.CollectReferences, issues);
                    CheckLocalizationKeys(localization, table.Name, def.Id, def.CollectLocalizationKeys, issues);
                    CheckBehavior(behaviors, table.Name, def, issues);
                    CheckDescriptionArgs(localization, table.Name, def, issues);
                    def.Validate(new ContentIssueReporter(issues, table.Name, def.Id));
                }
            }

            CheckConfig(database, localization, CombatConfig.FileName, database.Combat, issues);
            CheckConfig(database, localization, DifficultyConfig.FileName, database.Difficulty, issues);
            Shards.Core.Enemies.EnemyDataRules.Validate(database, issues);

            // 武器与构筑(任务组 3)
            CheckConfig(database, localization, BuildConfig.FileName, database.Build, issues);
            CheckIntrinsicBehaviors(database, behaviors, issues);

            // 指定组合引用的模组/遗物必须存在
            CombinationDataRules.Validate(database, issues);

            // 战力评分表与物品表、武器品质的对应(任务 4.1)
            PowerScore.ValidateData(database, issues);

            // 局编排(任务组 4)
            CheckConfig(database, localization, RunConfig.FileName, database.Run, issues);
            RunDataRules.Validate(database, issues);
        }

        private static void CheckIntrinsicBehaviors(ContentDatabase database, BehaviorRegistry behaviors, List<ContentIssue> issues)
        {
            if (database.Build == null || database.Build.Weapons == null || database.Build.Weapons.Qualities == null)
            {
                return;
            }

            Rarity[] order = { Rarity.Common, Rarity.Rare, Rarity.Epic, Rarity.Legendary };
            for (int i = 0; i < order.Length; i++)
            {
                WeaponQualityDef quality = database.Build.Weapons.Qualities.Get(order[i]);
                WeaponIntrinsicDef intrinsic = quality != null ? quality.Intrinsic : null;
                if (intrinsic == null || string.IsNullOrEmpty(intrinsic.Behavior))
                {
                    continue;
                }

                if (!behaviors.Contains(intrinsic.Behavior))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.UnknownBehavior, BuildConfig.FileName, null,
                        "weapons.qualities." + order[i].ToString().ToLowerInvariant() + ".intrinsic.behavior",
                        "固有效果 behavior " + intrinsic.Behavior + " 没有在规则核心里注册"));
                }
                else if (behaviors.GetContract(intrinsic.Behavior) != typeof(IWeaponIntrinsicBehavior))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.UnknownBehavior, BuildConfig.FileName, null,
                        "weapons.qualities." + order[i].ToString().ToLowerInvariant() + ".intrinsic.behavior",
                        "固有效果 behavior " + intrinsic.Behavior + " 的种类不是武器固有行为"));
                }
            }
        }

        private static void CheckConfig(ContentDatabase database, LocalizationTable localization, string fileName, IContentConfig config, List<ContentIssue> issues)
        {
            if (config == null)
            {
                // 文件缺失或解析失败,加载阶段已经报过。
                return;
            }

            CheckReferences(database, fileName, null, config.CollectReferences, issues);
            CheckLocalizationKeys(localization, fileName, null, config.CollectLocalizationKeys, issues);
            config.Validate(new ContentIssueReporter(issues, fileName, null));
        }

        private static void CheckIds(ContentDatabase database, List<ContentIssue> issues)
        {
            var firstSeenIn = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int t = 0; t < database.Tables.Count; t++)
            {
                IContentTable table = database.Tables[t];
                foreach (ContentDef def in table.Defs)
                {
                    if (string.IsNullOrEmpty(def.Id) || def.Id.Trim().Length != def.Id.Length)
                    {
                        issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, table.Name, def.Id, "id", "id 不能为空,首尾也不能有空白"));
                        continue;
                    }

                    string firstTable;
                    if (firstSeenIn.TryGetValue(def.Id, out firstTable))
                    {
                        string where = string.Equals(firstTable, table.Name, StringComparison.Ordinal) ? "同一张表" : "表 " + firstTable + " ";
                        issues.Add(new ContentIssue(ContentIssueCode.DuplicateId, table.Name, def.Id, "id", "id 重复:" + def.Id + " 已在" + where + "里出现过"));
                    }
                    else
                    {
                        firstSeenIn.Add(def.Id, table.Name);
                    }
                }
            }
        }

        internal static void CheckReferences(ContentDatabase database, string table, string id, Action<ContentReferenceCollector> collect, List<ContentIssue> issues)
        {
            var references = new ContentReferenceCollector();
            collect(references);
            for (int i = 0; i < references.Items.Count; i++)
            {
                ContentReference reference = references.Items[i];
                IContentTable target = database.FindTable(reference.TargetTable);
                if (target == null)
                {
                    issues.Add(new ContentIssue(ContentIssueCode.DanglingReference, table, id, reference.Field, "引用了不存在的表 " + reference.TargetTable));
                }
                else if (!target.Contains(reference.TargetId))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.DanglingReference, table, id, reference.Field, "引用的 " + reference.TargetId + " 在表 " + reference.TargetTable + " 里不存在"));
                }
            }
        }

        internal static void CheckLocalizationKeys(LocalizationTable localization, string table, string id, Action<LocalizationKeyCollector> collect, List<ContentIssue> issues)
        {
            var keys = new LocalizationKeyCollector();
            collect(keys);
            for (int i = 0; i < keys.Items.Count; i++)
            {
                KeyValuePair<string, string> item = keys.Items[i];
                if (!localization.Contains(item.Key))
                {
                    issues.Add(new ContentIssue(ContentIssueCode.MissingLocalizationKey, table, id, item.Value, "本地化键 " + item.Key + " 在 " + localization.Language + " 文本表里不存在"));
                }
            }
        }

        private static void CheckBehavior(BehaviorRegistry behaviors, string table, ContentDef def, List<ContentIssue> issues)
        {
            if (string.IsNullOrEmpty(def.Behavior))
            {
                if (def.BehaviorRequired)
                {
                    issues.Add(new ContentIssue(ContentIssueCode.UnknownBehavior, table, def.Id, "behavior", "必须填写 behavior"));
                }

                return;
            }

            Type contract = behaviors.GetContract(def.Behavior);
            if (contract == null)
            {
                issues.Add(new ContentIssue(ContentIssueCode.UnknownBehavior, table, def.Id, "behavior", "behavior " + def.Behavior + " 没有在规则核心里注册"));
                return;
            }

            Type expected = def.BehaviorContract;
            if (expected != null && !expected.IsAssignableFrom(contract))
            {
                issues.Add(new ContentIssue(ContentIssueCode.UnknownBehavior, table, def.Id, "behavior", "behavior " + def.Behavior + " 的种类是 " + contract.Name + ",这张表需要 " + expected.Name));
                return;
            }

            // 行为类自己检查这条定义(例如它要读的数值字段是否齐全)。
            IBehaviorValidation validation;
            if (behaviors.TryCreate(def.Behavior, out validation))
            {
                validation.ValidateDef(def, new ContentIssueReporter(issues, table, def.Id));
            }
        }

        /// <summary>说明文本里的每个参数占位符都必须能从定义的数值里取到。</summary>
        private static void CheckDescriptionArgs(LocalizationTable localization, string table, ContentDef def, List<ContentIssue> issues)
        {
            var descriptions = new DescriptionCollector();
            def.CollectDescriptions(descriptions);
            for (int d = 0; d < descriptions.Items.Count; d++)
            {
                DescriptionEntry entry = descriptions.Items[d];
                string template;
                if (!localization.TryGet(entry.Key, out template))
                {
                    continue;
                }

                List<string> names = Localizer.GetPlaceholderNames(template);
                for (int i = 0; i < names.Count; i++)
                {
                    if (!entry.Args.ContainsKey(names[i]))
                    {
                        issues.Add(new ContentIssue(ContentIssueCode.InvalidValue, table, def.Id, entry.Field, "说明文本 " + entry.Key + " 用到了参数 {" + names[i] + "},但定义里没有这个数值"));
                    }
                }
            }
        }
    }
}
