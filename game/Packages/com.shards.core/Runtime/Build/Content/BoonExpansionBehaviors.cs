using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>
    /// WP-09c 加成扩池(9 → 50):41 个新增加成的行为类。
    /// 加成作用于角色层(所有武器共享),通过 ItemEffects 修改与订阅,升级/移除时自动撤销。
    /// </summary>
    internal static class BoonExpansionValues
    {
        public static bool LowHealth(CombatUnit unit, float threshold)
        {
            return unit.MaxHealth > 0f && unit.Health <= unit.MaxHealth * threshold;
        }

        public static bool FromPlayer(HitRequest hit, CombatUnit player)
        {
            return ReferenceEquals(hit.Attacker, player);
        }

        public static bool IsNormalAction(HitRequest hit)
        {
            return hit.Action == AttackAction.Normal;
        }
    }

    /// <summary>重击:普攻造成的硬直提高。</summary>
    public sealed class HeavyStrikeBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.heavy_strike";

        protected override string[] RequiredValues
        {
            get { return new[] { "staggerBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("staggerBonus");
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && BoonExpansionValues.IsNormalAction(hit))
                {
                    hit.Stagger *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>长驱:近战普攻的判定范围扩大。</summary>
    public sealed class LongReachBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.long_reach";

        protected override string[] RequiredValues
        {
            get { return new[] { "rangeBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, BuildStatIds.MeleeRange, ModifierKind.Multiply, 1f + context.Value("rangeBonus"));
        }
    }

    /// <summary>回气:普攻的收招时间缩短。</summary>
    public sealed class QuickRecoverBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.quick_recover";

        protected override string[] RequiredValues
        {
            get { return new[] { "recoveryReduction" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, BuildStatIds.RecoveryTime, ModifierKind.Multiply, 1f - context.Value("recoveryReduction"));
        }
    }

    /// <summary>推力:普攻的击退距离提高。</summary>
    public sealed class KnockbackForceBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.knockback_force";

        protected override string[] RequiredValues
        {
            get { return new[] { "knockbackBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("knockbackBonus");
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && BoonExpansionValues.IsNormalAction(hit))
                {
                    hit.Knockback *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>断章:普攻的终结段伤害提高。</summary>
    public sealed class FinisherPowerBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.finisher_power";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && hit.Action == AttackAction.Normal && hit.IsFinisher)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>起手:连击第一段命中的伤害提高。</summary>
    public sealed class ComboStartBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.combo_start";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && hit.Action == AttackAction.Normal && hit.ComboStage == 0)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>叠浪:连击每往后一段,伤害提高。</summary>
    public sealed class ComboEscalateBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.combo_escalate";

        protected override string[] RequiredValues
        {
            get { return new[] { "perStageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("perStageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && hit.Action == AttackAction.Normal && hit.ComboStage > 0)
                {
                    evt.Context.Amount *= 1f + bonus * hit.ComboStage;
                }
            });
        }
    }

    /// <summary>精准:普攻命中弱点时伤害提高。</summary>
    public sealed class WeakpointStrikeBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.weakpoint_strike";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && hit.Action == AttackAction.Normal && hit.HitWeakPoint)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>锐目:暴击率提高。</summary>
    public sealed class CritChanceBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.crit_chance";

        protected override string[] RequiredValues
        {
            get { return new[] { "critChanceBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.CritChance, ModifierKind.Add, context.Value("critChanceBonus"));
        }
    }

    /// <summary>重创:暴击伤害提高。</summary>
    public sealed class CritDamageBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.crit_damage";

        protected override string[] RequiredValues
        {
            get { return new[] { "critDamageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.CritMultiplier, ModifierKind.Multiply, 1f + context.Value("critDamageBonus"));
        }
    }

    /// <summary>嗜血:暴击命中时回复生命。</summary>
    public sealed class CritHealBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.crit_heal";

        protected override string[] RequiredValues
        {
            get { return new[] { "heal" }; }
        }

        public override void Apply(BoonContext context)
        {
            float heal = context.Value("heal");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged || !evt.Result.IsCrit) return;
                if (!ReferenceEquals(evt.Result.Hit.Attacker, context.Player)) return;
                context.Player.Heal(heal);
            });
        }
    }

    /// <summary>雷殛:暴击命中时施加感电。</summary>
    public sealed class CritShockBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.crit_shock";

        protected override string[] RequiredValues
        {
            get { return new[] { "stacks" }; }
        }

        public override void Apply(BoonContext context)
        {
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged || !evt.Result.IsCrit) return;
                if (!ReferenceEquals(evt.Result.Hit.Attacker, context.Player)) return;
                evt.Result.Hit.Target.Statuses.Apply(StatusIds.Shock, stacks, context.Player);
            });
        }
    }

    /// <summary>要害:暴击命中弱点时,伤害再提高。</summary>
    public sealed class CritWeakpointBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.crit_weakpoint";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Crit) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && evt.Context.IsCrit && hit.HitWeakPoint)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>铁衣:受到的伤害降低。</summary>
    public sealed class DamageReductionBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.damage_reduction";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageReduction" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.DamageTaken, ModifierKind.Multiply, 1f - context.Value("damageReduction"));
        }
    }

    /// <summary>轻身:移动速度提高。</summary>
    public sealed class MoveSpeedBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.move_speed";

        protected override string[] RequiredValues
        {
            get { return new[] { "moveSpeedBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.MoveSpeed, ModifierKind.Multiply, 1f + context.Value("moveSpeedBonus"));
        }
    }

    /// <summary>硬骨:韧性提高。</summary>
    public sealed class ToughnessBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.toughness";

        protected override string[] RequiredValues
        {
            get { return new[] { "toughnessBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.Toughness, ModifierKind.Add, context.Value("toughnessBonus"));
        }
    }

    /// <summary>荆棘:受到攻击时对攻击者造成伤害。</summary>
    public sealed class ThornsBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.thorns";

        protected override string[] RequiredValues
        {
            get { return new[] { "thornsDamage" }; }
        }

        public override void Apply(BoonContext context)
        {
            float damage = context.Value("thornsDamage");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged) return;
                HitRequest incoming = evt.Result.Hit;
                if (!ReferenceEquals(incoming.Target, context.Player) || incoming.Attacker == null || incoming.Attacker.IsDead) return;
                context.Combat.Hits.Resolve(new HitRequest
                {
                    Attacker = context.Player,
                    Target = incoming.Attacker,
                    BaseDamage = damage,
                    Kind = AttackKind.Skill,
                    Action = AttackAction.None,
                    AttackerStats = context.Player.Stats,
                    AttackId = context.Combat.NextAttackId(),
                });
            });
        }
    }

    /// <summary>困兽:自身生命不高于阈值时增伤。</summary>
    public sealed class DesperationBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.desperation";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus", "healthThreshold" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            float threshold = context.Value("healthThreshold");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && BoonExpansionValues.LowHealth(context.Player, threshold))
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>顽强:自身生命不高于阈值时受到的伤害降低。</summary>
    public sealed class ResolveBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.resolve";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageReduction", "healthThreshold" }; }
        }

        public override void Apply(BoonContext context)
        {
            float reduction = context.Value("damageReduction");
            float threshold = context.Value("healthThreshold");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Target) return;
                HitRequest hit = evt.Context.Hit;
                if (ReferenceEquals(hit.Target, context.Player) && BoonExpansionValues.LowHealth(context.Player, threshold))
                {
                    evt.Context.Amount *= 1f - reduction;
                }
            });
        }
    }

    /// <summary>蓄势:闪避结束后一段时间内伤害提高。</summary>
    public sealed class EvadeChargeBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.evade_charge";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus", "duration" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            float duration = context.Value("duration");
            context.Effects.Subscribe<DodgeEndedEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Unit, context.Player) || !evt.Completed) return;
                TimedModifier timed = context.Effects.AddTimedModifier(context.Player.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1f + bonus);
                timed.Start(duration);
            });
        }
    }

    /// <summary>闪息:闪避成功时回复生命。</summary>
    public sealed class EvadeHealBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.evade_heal";

        protected override string[] RequiredValues
        {
            get { return new[] { "heal" }; }
        }

        public override void Apply(BoonContext context)
        {
            float heal = context.Value("heal");
            context.Effects.Subscribe<DodgeEndedEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Unit, context.Player) || !evt.Completed) return;
                context.Player.Heal(heal);
            });
        }
    }

    /// <summary>避影:闪避结束后一段时间内受到的伤害降低。</summary>
    public sealed class EvadeWardBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.evade_ward";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageReduction", "duration" }; }
        }

        public override void Apply(BoonContext context)
        {
            float reduction = context.Value("damageReduction");
            float duration = context.Value("duration");
            context.Effects.Subscribe<DodgeEndedEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Unit, context.Player) || !evt.Completed) return;
                TimedModifier timed = context.Effects.AddTimedModifier(context.Player.Stats, StatIds.DamageTaken, ModifierKind.Multiply, 1f - reduction);
                timed.Start(duration);
            });
        }
    }

    /// <summary>闪击:闪避结束后一段时间内暴击率提高。</summary>
    public sealed class EvadeCritBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.evade_crit";

        protected override string[] RequiredValues
        {
            get { return new[] { "critChanceBonus", "duration" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("critChanceBonus");
            float duration = context.Value("duration");
            context.Effects.Subscribe<DodgeEndedEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Unit, context.Player) || !evt.Completed) return;
                TimedModifier timed = context.Effects.AddTimedModifier(context.Player.Stats, StatIds.CritChance, ModifierKind.Add, bonus);
                timed.Start(duration);
            });
        }
    }

    /// <summary>战技精通:武器技能的伤害提高。</summary>
    public sealed class WeaponSkillPowerBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.weapon_skill_power";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && hit.Action == AttackAction.WeaponSkill)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>战技回响:击杀敌人时,武器技能的剩余冷却缩短。</summary>
    public sealed class WeaponSkillResetBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.weapon_skill_reset";

        protected override string[] RequiredValues
        {
            get { return new[] { "cooldownRefund" }; }
        }

        public override void Apply(BoonContext context)
        {
            float refund = context.Value("cooldownRefund");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Killer, context.Player)) return;
                List<WeaponInstance> carried = context.Build.Weapons.GetCarried();
                for (int i = 0; i < carried.Count; i++)
                {
                    Cooldown cooldown = carried[i].SkillCooldown;
                    if (cooldown != null && cooldown.Remaining > 0f)
                    {
                        cooldown.Restore(cooldown.CurrentDuration, Math.Max(0f, cooldown.Remaining - refund));
                    }
                }
            });
        }
    }

    /// <summary>战技汲取:武器技能命中时回复生命。</summary>
    public sealed class WeaponSkillHealBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.weapon_skill_heal";

        protected override string[] RequiredValues
        {
            get { return new[] { "heal" }; }
        }

        public override void Apply(BoonContext context)
        {
            float heal = context.Value("heal");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged) return;
                if (evt.Result.Hit.Action != AttackAction.WeaponSkill) return;
                if (!ReferenceEquals(evt.Result.Hit.Attacker, context.Player)) return;
                context.Player.Heal(heal);
            });
        }
    }

    /// <summary>战技压制:武器技能造成的硬直提高。</summary>
    public sealed class WeaponSkillStaggerBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.weapon_skill_stagger";

        protected override string[] RequiredValues
        {
            get { return new[] { "staggerBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("staggerBonus");
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && hit.Action == AttackAction.WeaponSkill)
                {
                    hit.Stagger += bonus;
                }
            });
        }
    }

    /// <summary>术法共鸣:主动技能的伤害提高。</summary>
    public sealed class ActiveSkillPowerBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.active_skill_power";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && hit.Action == AttackAction.ActiveSkill)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>术法滋养:主动技能命中时回复生命。</summary>
    public sealed class ActiveSkillHealBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.active_skill_heal";

        protected override string[] RequiredValues
        {
            get { return new[] { "heal" }; }
        }

        public override void Apply(BoonContext context)
        {
            float heal = context.Value("heal");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged) return;
                if (evt.Result.Hit.Action != AttackAction.ActiveSkill) return;
                if (!ReferenceEquals(evt.Result.Hit.Attacker, context.Player)) return;
                context.Player.Heal(heal);
            });
        }
    }

    /// <summary>术法回响:击杀敌人时,主动技能的剩余冷却缩短。</summary>
    public sealed class ActiveSkillResetBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.active_skill_reset";

        protected override string[] RequiredValues
        {
            get { return new[] { "cooldownRefund" }; }
        }

        public override void Apply(BoonContext context)
        {
            float refund = context.Value("cooldownRefund");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Killer, context.Player)) return;
                for (int i = 0; i < context.Build.Skills.SlotCount; i++)
                {
                    Cooldown cooldown = context.Build.Skills.CooldownOf(i);
                    if (cooldown != null && cooldown.Remaining > 0f)
                    {
                        cooldown.Restore(cooldown.CurrentDuration, Math.Max(0f, cooldown.Remaining - refund));
                    }
                }
            });
        }
    }

    /// <summary>蚀骨:状态造成的伤害提高。</summary>
    public sealed class StatusDamageBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.status_damage";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.StatusDamageDealt, ModifierKind.Multiply, 1f + context.Value("damageBonus"));
        }
    }

    /// <summary>凝霜:施加的冰冻持续时间延长。</summary>
    public sealed class FreezeDurationBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.freeze_duration";

        protected override string[] RequiredValues
        {
            get { return new[] { "durationBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.FreezeDurationDealt, ModifierKind.Multiply, 1f + context.Value("durationBonus"));
        }
    }

    /// <summary>雷附:武器攻击命中时有几率施加感电。</summary>
    public sealed class ShockEnchantBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.shock_enchant";

        protected override string[] RequiredValues
        {
            get { return new[] { "chance" }; }
        }

        public override void Apply(BoonContext context)
        {
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.AddEnchant(context.Player.Enchants, "shock", StatusIds.Shock, stacks, context.Value("chance"));
        }
    }

    /// <summary>毒附:武器攻击命中时有几率施加中毒。</summary>
    public sealed class PoisonEnchantBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.poison_enchant";

        protected override string[] RequiredValues
        {
            get { return new[] { "chance" }; }
        }

        public override void Apply(BoonContext context)
        {
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.AddEnchant(context.Player.Enchants, "poison", StatusIds.Poison, stacks, context.Value("chance"));
        }
    }

    /// <summary>蔓延:施加状态时,额外施加层数。</summary>
    public sealed class StatusPotencyBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.status_potency";

        protected override string[] RequiredValues
        {
            get { return new[] { "extraStacks" }; }
        }

        public override void Apply(BoonContext context)
        {
            int extra = ItemValues.Count(context.Value("extraStacks"));
            context.Effects.Subscribe<StatusApplyingEvent>(evt =>
            {
                if (ReferenceEquals(evt.Source, context.Player)) evt.Stacks += extra;
            });
        }
    }

    /// <summary>导电:对处于感电状态的敌人伤害提高。</summary>
    public sealed class ShockAmplifyBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.shock_amplify";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && evt.Context.Target.Statuses.Has(StatusIds.Shock))
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>溃烂:对处于中毒状态的敌人伤害提高。</summary>
    public sealed class PoisonAmplifyBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.poison_amplify";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && evt.Context.Target.Statuses.Has(StatusIds.Poison))
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>速装:换弹速度提高。</summary>
    public sealed class ReloadSpeedBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.reload_speed";

        protected override string[] RequiredValues
        {
            get { return new[] { "reloadBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, BuildStatIds.ReloadRate, ModifierKind.Multiply, 1f + context.Value("reloadBonus"));
        }
    }

    /// <summary>贯穿:投射物额外穿透敌人。</summary>
    public sealed class ProjectilePierceBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.projectile_pierce";

        protected override string[] RequiredValues
        {
            get { return new[] { "pierceBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, BuildStatIds.ProjectilePierce, ModifierKind.Add, context.Value("pierceBonus"));
        }
    }

    /// <summary>收匣:弹匣最后一发命中时伤害提高。</summary>
    public sealed class LastShotBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.last_shot";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && hit.Action == AttackAction.Normal && hit.MagazineSpentFraction >= 0.999f)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>先手:对生命值全满的敌人伤害提高。</summary>
    public sealed class OpeningShotBoonBehavior : BoonBehavior
    {
        public const string BehaviorId = "boon.opening_shot";

        protected override string[] RequiredValues
        {
            get { return new[] { "damageBonus" }; }
        }

        public override void Apply(BoonContext context)
        {
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (BoonExpansionValues.FromPlayer(hit, context.Player) && evt.Context.Target.Health >= evt.Context.Target.MaxHealth)
                {
                    evt.Context.Amount *= 1f + bonus;
                }
            });
        }
    }

    /// <summary>WP-09c 加成扩池行为注册(只登记本包 41 条)。</summary>
    public static class BoonExpansionBehaviors
    {
        public static void Register(BehaviorRegistry registry)
        {
            registry.Register<IBoonBehavior>(HeavyStrikeBoonBehavior.BehaviorId, () => new HeavyStrikeBoonBehavior());
            registry.Register<IBoonBehavior>(LongReachBoonBehavior.BehaviorId, () => new LongReachBoonBehavior());
            registry.Register<IBoonBehavior>(QuickRecoverBoonBehavior.BehaviorId, () => new QuickRecoverBoonBehavior());
            registry.Register<IBoonBehavior>(KnockbackForceBoonBehavior.BehaviorId, () => new KnockbackForceBoonBehavior());
            registry.Register<IBoonBehavior>(FinisherPowerBoonBehavior.BehaviorId, () => new FinisherPowerBoonBehavior());
            registry.Register<IBoonBehavior>(ComboStartBoonBehavior.BehaviorId, () => new ComboStartBoonBehavior());
            registry.Register<IBoonBehavior>(ComboEscalateBoonBehavior.BehaviorId, () => new ComboEscalateBoonBehavior());
            registry.Register<IBoonBehavior>(WeakpointStrikeBoonBehavior.BehaviorId, () => new WeakpointStrikeBoonBehavior());
            registry.Register<IBoonBehavior>(CritChanceBoonBehavior.BehaviorId, () => new CritChanceBoonBehavior());
            registry.Register<IBoonBehavior>(CritDamageBoonBehavior.BehaviorId, () => new CritDamageBoonBehavior());
            registry.Register<IBoonBehavior>(CritHealBoonBehavior.BehaviorId, () => new CritHealBoonBehavior());
            registry.Register<IBoonBehavior>(CritShockBoonBehavior.BehaviorId, () => new CritShockBoonBehavior());
            registry.Register<IBoonBehavior>(CritWeakpointBoonBehavior.BehaviorId, () => new CritWeakpointBoonBehavior());
            registry.Register<IBoonBehavior>(DamageReductionBoonBehavior.BehaviorId, () => new DamageReductionBoonBehavior());
            registry.Register<IBoonBehavior>(MoveSpeedBoonBehavior.BehaviorId, () => new MoveSpeedBoonBehavior());
            registry.Register<IBoonBehavior>(ToughnessBoonBehavior.BehaviorId, () => new ToughnessBoonBehavior());
            registry.Register<IBoonBehavior>(ThornsBoonBehavior.BehaviorId, () => new ThornsBoonBehavior());
            registry.Register<IBoonBehavior>(DesperationBoonBehavior.BehaviorId, () => new DesperationBoonBehavior());
            registry.Register<IBoonBehavior>(ResolveBoonBehavior.BehaviorId, () => new ResolveBoonBehavior());
            registry.Register<IBoonBehavior>(EvadeChargeBoonBehavior.BehaviorId, () => new EvadeChargeBoonBehavior());
            registry.Register<IBoonBehavior>(EvadeHealBoonBehavior.BehaviorId, () => new EvadeHealBoonBehavior());
            registry.Register<IBoonBehavior>(EvadeWardBoonBehavior.BehaviorId, () => new EvadeWardBoonBehavior());
            registry.Register<IBoonBehavior>(EvadeCritBoonBehavior.BehaviorId, () => new EvadeCritBoonBehavior());
            registry.Register<IBoonBehavior>(WeaponSkillPowerBoonBehavior.BehaviorId, () => new WeaponSkillPowerBoonBehavior());
            registry.Register<IBoonBehavior>(WeaponSkillResetBoonBehavior.BehaviorId, () => new WeaponSkillResetBoonBehavior());
            registry.Register<IBoonBehavior>(WeaponSkillHealBoonBehavior.BehaviorId, () => new WeaponSkillHealBoonBehavior());
            registry.Register<IBoonBehavior>(WeaponSkillStaggerBoonBehavior.BehaviorId, () => new WeaponSkillStaggerBoonBehavior());
            registry.Register<IBoonBehavior>(ActiveSkillPowerBoonBehavior.BehaviorId, () => new ActiveSkillPowerBoonBehavior());
            registry.Register<IBoonBehavior>(ActiveSkillHealBoonBehavior.BehaviorId, () => new ActiveSkillHealBoonBehavior());
            registry.Register<IBoonBehavior>(ActiveSkillResetBoonBehavior.BehaviorId, () => new ActiveSkillResetBoonBehavior());
            registry.Register<IBoonBehavior>(StatusDamageBoonBehavior.BehaviorId, () => new StatusDamageBoonBehavior());
            registry.Register<IBoonBehavior>(FreezeDurationBoonBehavior.BehaviorId, () => new FreezeDurationBoonBehavior());
            registry.Register<IBoonBehavior>(ShockEnchantBoonBehavior.BehaviorId, () => new ShockEnchantBoonBehavior());
            registry.Register<IBoonBehavior>(PoisonEnchantBoonBehavior.BehaviorId, () => new PoisonEnchantBoonBehavior());
            registry.Register<IBoonBehavior>(StatusPotencyBoonBehavior.BehaviorId, () => new StatusPotencyBoonBehavior());
            registry.Register<IBoonBehavior>(ShockAmplifyBoonBehavior.BehaviorId, () => new ShockAmplifyBoonBehavior());
            registry.Register<IBoonBehavior>(PoisonAmplifyBoonBehavior.BehaviorId, () => new PoisonAmplifyBoonBehavior());
            registry.Register<IBoonBehavior>(ReloadSpeedBoonBehavior.BehaviorId, () => new ReloadSpeedBoonBehavior());
            registry.Register<IBoonBehavior>(ProjectilePierceBoonBehavior.BehaviorId, () => new ProjectilePierceBoonBehavior());
            registry.Register<IBoonBehavior>(LastShotBoonBehavior.BehaviorId, () => new LastShotBoonBehavior());
            registry.Register<IBoonBehavior>(OpeningShotBoonBehavior.BehaviorId, () => new OpeningShotBoonBehavior());
        }
    }
}
