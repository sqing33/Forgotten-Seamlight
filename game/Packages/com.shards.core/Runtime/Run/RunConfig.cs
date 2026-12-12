using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Data;

namespace Shards.Core.Run
{
    /// <summary>
    /// 局编排的全部参数,来自数据目录下的 run.json(单个对象)。
    /// 奖励的发放方式、层的编排、门的规则、开局携带都在这个文件里,代码里不写这些数字。
    /// 所有字段必填。
    /// </summary>
    public sealed class RunConfig : IContentConfig
    {
        /// <summary>相对数据根目录的文件名。</summary>
        public const string FileName = "run.json";

        /// <summary>清房奖励的发放方式。</summary>
        [JsonProperty(Required = Required.Always)]
        public RewardsConfig Rewards { get; set; }

        public void CollectReferences(ContentReferenceCollector references)
        {
        }

        public void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            // 门和奖励界面用到的固定文字:奖励类别名称、高难房间额外回报的名称与说明、治疗奖励的说明。
            for (int i = 0; i < RewardCategories.All.Length; i++)
            {
                keys.Add(RewardCategories.NameKey(RewardCategories.All[i]), "reward.category");
            }

            keys.Add(HardRewardBonuses.NameKey(HardRewardBonus.RarityUp), "reward.bonus");
            keys.Add(HardRewardBonuses.DescKey(HardRewardBonus.RarityUp), "reward.bonus");
            keys.Add(HardRewardBonuses.NameKey(HardRewardBonus.ExtraPick), "reward.bonus");
            keys.Add(HardRewardBonuses.DescKey(HardRewardBonus.ExtraPick), "reward.bonus");
            keys.Add(RewardCategories.HealDescKey, "reward.heal");
        }

        public void Validate(ContentIssueReporter issues)
        {
            Rewards.Validate(issues, "rewards");
        }
    }

    /// <summary>清房奖励的发放方式(run.json 的 rewards 一节)。</summary>
    public sealed class RewardsConfig
    {
        /// <summary>"三选一"展示几个候选。可获得的物品不足这个数时,有几个展示几个。</summary>
        [JsonProperty(Required = Required.Always)]
        public int Choices { get; set; }

        /// <summary>治疗奖励恢复的生命占生命上限的比例。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HealFraction { get; set; }

        /// <summary>高难房间的额外回报。</summary>
        [JsonProperty(Required = Required.Always)]
        public HardBonusConfig HardBonus { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            if (Choices < 1)
            {
                issues.Invalid(prefix + ".choices", "候选数量至少为 1,当前为 " + Choices);
            }

            if (!(HealFraction > 0f && HealFraction <= 1f))
            {
                issues.Invalid(prefix + ".healFraction", "治疗比例必须大于 0 且不超过 1");
            }

            HardBonus.Validate(issues, prefix + ".hardBonus");
        }
    }

    /// <summary>高难房间的额外回报(run.json 的 rewards.hardBonus 一节)。回报的形式在生成门时按权重定下来。</summary>
    public sealed class HardBonusConfig
    {
        /// <summary>"稀有度提升"这种形式的权重。</summary>
        [JsonProperty(Required = Required.Always)]
        public float RarityUpWeight { get; set; }

        /// <summary>"多选一件"这种形式的权重。</summary>
        [JsonProperty(Required = Required.Always)]
        public float ExtraPickWeight { get; set; }

        /// <summary>"多选一件"可以多选几件。</summary>
        [JsonProperty(Required = Required.Always)]
        public int ExtraPicks { get; set; }

        public void Validate(ContentIssueReporter issues, string prefix)
        {
            issues.RequireNonNegative(prefix + ".rarityUpWeight", RarityUpWeight);
            issues.RequireNonNegative(prefix + ".extraPickWeight", ExtraPickWeight);
            if (!(RarityUpWeight + ExtraPickWeight > 0f))
            {
                issues.Invalid(prefix, "两种回报形式的权重不能都是 0:高难房间必须有额外回报");
            }

            if (ExtraPicks < 1)
            {
                issues.Invalid(prefix + ".extraPicks", "多选的件数至少为 1,当前为 " + ExtraPicks);
            }
        }
    }
}
