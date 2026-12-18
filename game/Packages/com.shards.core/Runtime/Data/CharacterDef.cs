using System.Collections.Generic;
using Newtonsoft.Json;

namespace Shards.Core.Data
{
    /// <summary>
    /// 一名可选角色的数据表定义(WP-13):基础生命、移速、专属被动与起始主动技能。
    /// 角色名字与说明走本地化键;所有角色都能使用全部武器类型,表里不设武器限制。
    /// </summary>
    public sealed class CharacterDef : ContentDef
    {
        /// <summary>基础生命上限。</summary>
        [JsonProperty(Required = Required.Always)]
        public float BaseHealth { get; set; }

        /// <summary>基础移动速度(米/秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MoveSpeed { get; set; }

        /// <summary>专属被动的标识;行为由游戏层 <c>CharacterPassive</c> 按它分派。</summary>
        [JsonProperty(Required = Required.Always)]
        public string PassiveId { get; set; }

        /// <summary>专属被动的名称本地化键。</summary>
        [JsonProperty(Required = Required.Always)]
        public string PassiveNameKey { get; set; }

        /// <summary>专属被动的说明本地化键。</summary>
        [JsonProperty(Required = Required.Always)]
        public string PassiveDescKey { get; set; }

        /// <summary>起始主动技能的技能定义 id(引用 skills 表)。</summary>
        [JsonProperty(Required = Required.Always)]
        public string StartingSkill { get; set; }

        public override void CollectReferences(ContentReferenceCollector references)
        {
            base.CollectReferences(references);
            references.Add(ContentTables.Skills, StartingSkill, "startingSkill");
        }

        public override void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
            base.CollectLocalizationKeys(keys);
            keys.Add(PassiveNameKey, "passiveNameKey");
            keys.Add(PassiveDescKey, "passiveDescKey");
        }

        public override void Validate(ContentIssueReporter issues)
        {
            issues.RequirePositive("baseHealth", BaseHealth);
            issues.RequirePositive("moveSpeed", MoveSpeed);
            if (string.IsNullOrEmpty(PassiveId)) issues.Invalid("passiveId", "不能为空");
            if (string.IsNullOrEmpty(PassiveNameKey)) issues.Invalid("passiveNameKey", "不能为空");
            if (string.IsNullOrEmpty(PassiveDescKey)) issues.Invalid("passiveDescKey", "不能为空");
            if (string.IsNullOrEmpty(StartingSkill)) issues.Invalid("startingSkill", "不能为空");
        }
    }
}
