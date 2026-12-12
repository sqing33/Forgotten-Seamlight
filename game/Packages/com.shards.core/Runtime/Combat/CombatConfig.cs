using Newtonsoft.Json;
using Shards.Core.Data;

namespace Shards.Core.Combat
{
    /// <summary>
    /// 战斗规则的调优参数,来自数据目录下的 combat.json。
    /// 规格里写明"起始默认值"的数字都在这个文件里,代码里不写这些数字。
    /// 所有字段必填:数值只有数据文件这一个出处。
    /// </summary>
    public sealed class CombatConfig : IContentConfig
    {
        /// <summary>相对数据根目录的文件名。</summary>
        public const string FileName = "combat.json";

        /// <summary>伤害结算的通用参数。</summary>
        [JsonProperty(Required = Required.Always)]
        public DamageConfig Damage { get; set; }

        /// <summary>玩家角色的战斗参数。</summary>
        [JsonProperty(Required = Required.Always)]
        public PlayerCombatConfig Player { get; set; }

        /// <summary>格挡与弹反。</summary>
        [JsonProperty(Required = Required.Always)]
        public GuardConfig Guard { get; set; }

        /// <summary>闪避。</summary>
        [JsonProperty(Required = Required.Always)]
        public DodgeConfig Dodge { get; set; }

        public void CollectReferences(ContentReferenceCollector references)
        {
            Guard.CollectReferences(references);
        }

        public void CollectLocalizationKeys(LocalizationKeyCollector keys)
        {
        }

        public void Validate(ContentIssueReporter issues)
        {
            Damage.Validate(issues);
            Player.Validate(issues);
            Guard.Validate(issues);
            Dodge.Validate(issues);
        }
    }

    /// <summary>伤害结算的通用参数。</summary>
    public sealed class DamageConfig
    {
        /// <summary>暴击伤害倍率的基础值。</summary>
        [JsonProperty(Required = Required.Always)]
        public float CritMultiplier { get; set; }

        /// <summary>有弱点的单位被命中弱点时受到的伤害倍率的基础值(具体敌人可以在自己的数据里另设)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float WeakPointMultiplier { get; set; }

        public void Validate(ContentIssueReporter issues)
        {
            if (CritMultiplier < 1f)
            {
                issues.Invalid("damage.critMultiplier", "暴击倍率不能小于 1");
            }

            if (WeakPointMultiplier < 1f)
            {
                issues.Invalid("damage.weakPointMultiplier", "弱点倍率不能小于 1");
            }
        }
    }

    /// <summary>玩家角色的战斗参数。</summary>
    public sealed class PlayerCombatConfig
    {
        /// <summary>暴击率的基础值,0 到 1。</summary>
        [JsonProperty(Required = Required.Always)]
        public float CritChance { get; set; }

        /// <summary>连续失去控制(硬直、冻结)的时间上限(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float MaxControlLoss { get; set; }

        /// <summary>受击保护:受到一次伤害后的无敌时间(秒)。</summary>
        [JsonProperty(Required = Required.Always)]
        public float HurtProtection { get; set; }

        /// <summary>玩家的韧性与硬直参数。</summary>
        [JsonProperty(Required = Required.Always)]
        public PoiseDef Poise { get; set; }

        public void Validate(ContentIssueReporter issues)
        {
            issues.RequireRange("player.critChance", CritChance, 0f, 1f);
            issues.RequirePositive("player.maxControlLoss", MaxControlLoss);
            issues.RequirePositive("player.hurtProtection", HurtProtection);
            Poise.Validate(issues, "player.poise");
            if (Poise.StaggerDuration > MaxControlLoss)
            {
                issues.Invalid("player.poise.staggerDuration", "玩家的硬直时长不能超过连续失控上限 player.maxControlLoss");
            }
        }
    }
}
