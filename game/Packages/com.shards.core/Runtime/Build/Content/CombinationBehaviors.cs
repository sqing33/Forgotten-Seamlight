using System;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Build
{
    /// <summary>指定组合行为类的基类。</summary>
    public abstract class CombinationBehavior : ICombinationBehavior
    {
        public virtual void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
        }

        public abstract void Apply(CombinationContext context);
    }

    /// <summary>
    /// 灼霜:对带有冰冻层数(含冻结中)的敌人造成的直接伤害提高。
    /// 数值:chilledDamageBonus。
    /// </summary>
    public sealed class FrostfireCombinationBehavior : CombinationBehavior
    {
        public const string BehaviorId = "combination.frostfire";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "chilledDamageBonus");
        }

        public override void Apply(CombinationContext context)
        {
            CombatUnit player = context.Player;
            float bonus = context.Value("chilledDamageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                HitRequest hit = evt.Context.Hit;
                if (evt.Stage != DamageStage.Attacker || !ReferenceEquals(hit.Attacker, player)
                    || hit.Kind == AttackKind.Status || hit.Kind == AttackKind.Environment)
                {
                    return;
                }

                if (hit.Target.Statuses.Has(StatusIds.Freeze))
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>
    /// 裂风护体:角色受到的伤害按比例降低。
    /// 数值:damageReduction。
    /// </summary>
    public sealed class GaleGuardCombinationBehavior : CombinationBehavior
    {
        public const string BehaviorId = "combination.gale_guard";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "damageReduction");
        }

        public override void Apply(CombinationContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.DamageTaken, ModifierKind.Multiply, 1f - context.Value("damageReduction"));
        }
    }

    /// <summary>
    /// 守夜缝补:生命上限提高。
    /// 数值:maxHealthBonus。
    /// </summary>
    public sealed class WatchfireCombinationBehavior : CombinationBehavior
    {
        public const string BehaviorId = "combination.watchfire";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "maxHealthBonus");
        }

        public override void Apply(CombinationContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.MaxHealth, ModifierKind.Add, context.Value("maxHealthBonus"));
        }
    }

    /// <summary>指定组合行为的注册。</summary>
    public static class CombinationBehaviors
    {
        public static void Register(BehaviorRegistry registry)
        {
            registry.Register<ICombinationBehavior>(FrostfireCombinationBehavior.BehaviorId, () => new FrostfireCombinationBehavior());
            registry.Register<ICombinationBehavior>(GaleGuardCombinationBehavior.BehaviorId, () => new GaleGuardCombinationBehavior());
            registry.Register<ICombinationBehavior>(WatchfireCombinationBehavior.BehaviorId, () => new WatchfireCombinationBehavior());
        }
    }
}
