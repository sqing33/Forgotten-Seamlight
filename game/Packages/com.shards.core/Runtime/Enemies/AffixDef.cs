using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Shards.Core.Data;
using Shards.Core.Localization;

namespace Shards.Core.Enemies
{
    /// <summary>
    /// 精英词缀的定义(affixes.json)。词缀与敌人种类正交:任何能成为精英的敌人都可以带任何词缀。
    /// 数值写在 values 里,由对应的行为类读取;运行时的表现与触发在游戏层。
    /// </summary>
    public sealed class AffixDef : ContentDef
    {
        /// <summary>编组成本:给一个精英加上这个词缀要花的预算。</summary>
        [JsonProperty(Required = Required.Always)]
        public float Cost { get; set; }

        /// <summary>编组器随机选词缀时的权重;0 表示不会被选中。</summary>
        public float Weight { get; set; } = 1f;

        /// <summary>
        /// 词缀自带的攻击(例如爆裂的爆炸);没有时不填。
        /// 它和敌人的攻击一样必须有预警,并遵守预警时长下限。
        /// </summary>
        public EnemyAttackDef Attack { get; set; }

        public override Type BehaviorContract
        {
            get { return typeof(IAffixBehavior); }
        }

        public override bool BehaviorRequired
        {
            get { return true; }
        }

        public override void Validate(ContentIssueReporter issues)
        {
            base.Validate(issues);
            issues.RequirePositive("cost", Cost);
            issues.RequireNonNegative("weight", Weight);
            if (string.IsNullOrEmpty(DescKey))
            {
                issues.Invalid("descKey", "词缀必须有效果说明");
            }

            if (Attack != null)
            {
                Attack.Validate(issues, "attack");
            }
        }

        /// <summary>说明文本除了 values 里的数值,还可以引用自带攻击的预警时长、伤害和半径。</summary>
        public override LocArgs CreateLocArgs()
        {
            LocArgs args = base.CreateLocArgs();
            if (Attack != null && Attack.Timeline != null)
            {
                args["attackWarning"] = Attack.Timeline.Windup;
                args["attackDamage"] = Attack.Damage * Attack.Timeline.DamageScale;
                if (Attack.Timeline.Shape != null)
                {
                    args["attackRadius"] = Attack.Timeline.Shape.Radius;
                }
            }

            return args;
        }
    }

    /// <summary>词缀行为类的接口。行为类检查自己要读的数值,并提供这条词缀里能够脱离场景计算的规则。</summary>
    public interface IAffixBehavior : IBehaviorValidation
    {
    }

    /// <summary>规则核心内置的词缀行为。</summary>
    public static class AffixBehaviors
    {
        public static void Register(BehaviorRegistry registry)
        {
            registry.Register<IAffixBehavior>(ShieldAffix.BehaviorId, () => new ShieldAffix());
            registry.Register<IAffixBehavior>(SplitAffix.BehaviorId, () => new SplitAffix());
            registry.Register<IAffixBehavior>(ExplosiveAffix.BehaviorId, () => new ExplosiveAffix());
            registry.Register<IAffixBehavior>(SwiftAffix.BehaviorId, () => new SwiftAffix());
            registry.Register<IAffixBehavior>(LeechAffix.BehaviorId, () => new LeechAffix());
            registry.Register<IAffixBehavior>(ElementalAffix.BehaviorId, () => new ElementalAffix());
            registry.Register<IAffixBehavior>(SummonAffix.BehaviorId, () => new SummonAffix());
        }

        internal static void RequirePositiveValue(ContentDef def, ContentIssueReporter issues, string key)
        {
            if (!def.HasValue(key))
            {
                issues.Invalid("values." + key, "缺少数值字段 " + key);
            }
            else if (!(def.GetValue(key) > 0f))
            {
                issues.Invalid("values." + key, "必须大于 0");
            }
        }

        internal static void RequireFraction(ContentDef def, ContentIssueReporter issues, string key, bool allowOne)
        {
            if (!def.HasValue(key))
            {
                issues.Invalid("values." + key, "缺少数值字段 " + key);
                return;
            }

            float value = def.GetValue(key);
            bool ok = value > 0f && (allowOne ? value <= 1f : value < 1f);
            if (!ok)
            {
                issues.Invalid("values." + key, allowOne ? "必须大于 0 且不超过 1" : "必须大于 0 且小于 1");
            }
        }
    }

    /// <summary>护盾:周期性获得一层必须先打破的护盾。</summary>
    public sealed class ShieldAffix : IAffixBehavior
    {
        public const string BehaviorId = "affix.shield";

        /// <summary>出现后多久获得第一层护盾(秒)。</summary>
        public const string FirstDelay = "firstDelay";

        /// <summary>护盾被打破后多久再次获得(秒)。</summary>
        public const string Interval = "interval";

        /// <summary>护盾量占生命上限的比例。</summary>
        public const string ShieldFraction = "shieldFraction";

        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            if (!def.HasValue(FirstDelay))
            {
                issues.Invalid("values." + FirstDelay, "缺少数值字段 " + FirstDelay);
            }
            else if (def.GetValue(FirstDelay) < 0f)
            {
                issues.Invalid("values." + FirstDelay, "不能为负");
            }

            AffixBehaviors.RequirePositiveValue(def, issues, Interval);
            AffixBehaviors.RequireFraction(def, issues, ShieldFraction, true);
        }

        /// <summary>一层护盾能吸收多少伤害。</summary>
        public static float ShieldAmount(AffixDef def, float maxHealth)
        {
            return maxHealth * def.GetValue(ShieldFraction);
        }
    }

    /// <summary>分裂:被击败后分裂为两个较小、生命更低的个体。</summary>
    public sealed class SplitAffix : IAffixBehavior
    {
        public const string BehaviorId = "affix.split";

        /// <summary>分裂成几个。</summary>
        public const string ChildCount = "childCount";

        /// <summary>每个个体的生命占被击败者生命上限的比例。</summary>
        public const string ChildHealthFraction = "childHealthFraction";

        /// <summary>每个个体的体型相对被击败者的比例。</summary>
        public const string ChildSizeScale = "childSizeScale";

        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            if (!def.HasValue(ChildCount))
            {
                issues.Invalid("values." + ChildCount, "缺少数值字段 " + ChildCount);
            }
            else
            {
                float count = def.GetValue(ChildCount);
                if (count < 2f || count != (float)Math.Floor(count))
                {
                    issues.Invalid("values." + ChildCount, "必须是不小于 2 的整数");
                }
            }

            AffixBehaviors.RequireFraction(def, issues, ChildHealthFraction, false);
            AffixBehaviors.RequireFraction(def, issues, ChildSizeScale, false);
        }

        /// <summary>
        /// 带分裂词缀的敌人被击败后产生的个体:种类相同、体型更小、生命更低,不是精英,
        /// 不带任何词缀(因此也不带分裂词缀,不会继续分裂)。伤害倍率沿用被击败者的。
        /// </summary>
        /// <param name="split">分裂词缀的定义。</param>
        /// <param name="parentDef">被击败的敌人的定义。</param>
        /// <param name="parent">被击败的敌人实际生效的数值,见 <see cref="EnemyRules.Resolve"/>。</param>
        public static IReadOnlyList<EnemyStats> CreateChildren(AffixDef split, EnemyDef parentDef, EnemyStats parent)
        {
            if (split == null)
            {
                throw new ArgumentNullException(nameof(split));
            }

            if (parentDef == null)
            {
                throw new ArgumentNullException(nameof(parentDef));
            }

            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            int count = (int)split.GetValue(ChildCount);
            float health = parent.MaxHealth * split.GetValue(ChildHealthFraction);
            float size = parent.SizeScale * split.GetValue(ChildSizeScale);
            var children = new List<EnemyStats>(count);
            for (int i = 0; i < count; i++)
            {
                children.Add(new EnemyStats(parentDef.Id, false, EnemyStats.NoAffixes, health, size, parent.DamageMultiplier, parentDef.Poise));
            }

            return children.AsReadOnly();
        }
    }

    /// <summary>爆裂:被击败后在原地出现范围预警,延迟后爆炸。爆炸是这条词缀自带的一次攻击。</summary>
    public sealed class ExplosiveAffix : IAffixBehavior
    {
        public const string BehaviorId = "affix.explosive";

        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            var affix = def as AffixDef;
            if (affix == null)
            {
                return;
            }

            if (affix.Attack == null)
            {
                issues.Invalid("attack", "爆裂词缀必须填写爆炸这次攻击(预警时长、范围、伤害)");
                return;
            }

            if (affix.Attack.Delivery != EnemyAttackDelivery.Area || affix.Attack.Aim != EnemyAttackAim.Self)
            {
                issues.Invalid("attack.delivery", "爆炸必须是以自身为中心的范围攻击(delivery 为 area,aim 为 self)");
            }

            if (affix.Attack.Timeline != null && affix.Attack.Timeline.Parryable)
            {
                issues.Invalid("attack.timeline.parryable", "爆炸不可弹反,只能躲开");
            }
        }

        /// <summary>被击败后到爆炸生效的延迟(秒),即爆炸的预警时长。</summary>
        public static float Delay(AffixDef def)
        {
            return def.Attack.Timeline.Windup;
        }
    }

    /// <summary>迅捷:移动和出招更快。预警会缩短,但实际起手仍被抬到系统预警下限。</summary>
    public sealed class SwiftAffix : IAffixBehavior
    {
        public const string BehaviorId = "affix.swift";
        public const string SpeedScale = "speedScale";
        public const string GapScale = "gapScale";
        public const string WindupScale = "windupScale";

        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            AffixBehaviors.RequirePositiveValue(def, issues, SpeedScale);
            AffixBehaviors.RequireFraction(def, issues, GapScale, true);
            AffixBehaviors.RequireFraction(def, issues, WindupScale, true);
        }
    }

    /// <summary>吸血:命中玩家并造成伤害后,按伤害的比例回复生命。</summary>
    public sealed class LeechAffix : IAffixBehavior
    {
        public const string BehaviorId = "affix.leech";
        public const string HealFraction = "healFraction";

        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            AffixBehaviors.RequireFraction(def, issues, HealFraction, true);
        }

        public static float HealAmount(AffixDef def, float damageDealt)
        {
            return damageDealt * def.GetValue(HealFraction);
        }
    }

    /// <summary>元素:攻击命中玩家时附带燃烧(数值沿用 statuses.json 的 status.burn 定义)。</summary>
    public sealed class ElementalAffix : IAffixBehavior
    {
        public const string BehaviorId = "affix.elemental";
        public const string StatusStacks = "statusStacks";
        public const string StatusId = "status.burn";

        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            if (!def.HasValue(StatusStacks))
            {
                issues.Invalid("values." + StatusStacks, "缺少数值字段 " + StatusStacks);
            }
            else if (def.GetValue(StatusStacks) < 1f || def.GetValue(StatusStacks) != (float)Math.Floor(def.GetValue(StatusStacks)))
            {
                issues.Invalid("values." + StatusStacks, "必须是大于等于 1 的整数");
            }
        }

        public static int Stacks(AffixDef def)
        {
            return (int)def.GetValue(StatusStacks);
        }
    }

    /// <summary>召援:生命降到阈值以下时呼叫若干个同类增援(走编组器的待生效队列,未落地前不能清房)。</summary>
    public sealed class SummonAffix : IAffixBehavior
    {
        public const string BehaviorId = "affix.summon";
        public const string HealthThreshold = "healthThreshold";
        public const string Count = "count";

        public void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            AffixBehaviors.RequireFraction(def, issues, HealthThreshold, true);
            if (!def.HasValue(Count))
            {
                issues.Invalid("values." + Count, "缺少数值字段 " + Count);
            }
            else if (def.GetValue(Count) < 1f || def.GetValue(Count) != (float)Math.Floor(def.GetValue(Count)))
            {
                issues.Invalid("values." + Count, "必须是大于等于 1 的整数");
            }
        }

        public static float Threshold(AffixDef def)
        {
            return def.GetValue(HealthThreshold);
        }

        public static int CountOf(AffixDef def)
        {
            return (int)def.GetValue(Count);
        }
    }
}
