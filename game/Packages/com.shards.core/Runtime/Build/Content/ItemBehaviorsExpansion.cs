using System;
using System.Collections.Generic;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Build
{
    /// <summary>
    /// WP-09a 模组扩池(6 → 40):34 个新模组的行为类。
    /// 每一个行为类都实现近战 / 远程 / 施法三类载体:同一主题,三种武器上形式不同。
    /// 行为只通过 <see cref="ModContext.Effects"/> 修改和订阅,模组卸下时自动撤销。
    /// </summary>
    internal static class ExpansionModValues
    {
        public static bool LowHealth(CombatUnit unit, float threshold)
        {
            return unit.MaxHealth > 0f && unit.Health <= unit.MaxHealth * threshold;
        }

        public static void ScaleDamage(DamageStageEvent evt, float factor)
        {
            evt.Context.Amount *= factor;
        }
    }

    /// <summary>处决:对生命不高于阈值的敌人增伤。</summary>
    public sealed class ExecutionerModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.executioner";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "healthThreshold");
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float threshold = context.Value("healthThreshold");
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker || !ReferenceEquals(evt.Context.Hit.Weapon, weapon)) return;
                if (!ExpansionModValues.LowHealth(evt.Context.Target, threshold)) return;
                ExpansionModValues.ScaleDamage(evt, 1f + bonus);
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>终势:近战终结段增伤;远程最后一发增伤;施法常驻增伤。</summary>
    public sealed class FinisherForceModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.finisher_force";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "finisherBonus", "lastShotBonus", "castingBonus");
        }

        protected override void InstallMelee(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("finisherBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Melee && hit.IsFinisher) evt.Context.Amount *= 1f + bonus;
            });
        }

        protected override void InstallRanged(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("lastShotBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Ranged && hit.Action == AttackAction.Normal && hit.MagazineSpentFraction >= 0.999f)
                    evt.Context.Amount *= 1f + bonus;
            });
        }

        protected override void InstallCasting(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1f + context.Value("castingBonus"));
        }
    }

    /// <summary>破势:近战终结段 / 远程弱点 / 施法普攻命中时追加硬直。</summary>
    public sealed class BreakerModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.breaker";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "staggerBonus");
        }

        protected override void InstallMelee(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("staggerBonus");
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Melee && hit.IsFinisher) hit.Stagger += bonus;
            });
        }

        protected override void InstallRanged(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("staggerBonus");
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Ranged && hit.HitWeakPoint) hit.Stagger += bonus;
            });
        }

        protected override void InstallCasting(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("staggerBonus");
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Ranged && hit.Action == AttackAction.Normal) hit.Stagger += bonus;
            });
        }
    }

    /// <summary>猎印:连续命中同一目标时逐次叠伤,换目标清零。</summary>
    public sealed class HunterMarkModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.hunter_mark";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damagePerStack");
            ItemValues.RequireCount(def, issues, "maxStacks");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float perStack = context.Value("damagePerStack");
            int maxStacks = Math.Max(1, ItemValues.Count(context.Value("maxStacks")));
            CombatUnit tracked = null;
            int stacks = 0;

            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker || !ReferenceEquals(evt.Context.Hit.Weapon, weapon)) return;
                if (tracked == null || !ReferenceEquals(evt.Context.Target, tracked) || stacks <= 0) return;
                evt.Context.Amount *= 1f + perStack * Math.Min(stacks, maxStacks);
            });
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged || !ReferenceEquals(evt.Result.Hit.Weapon, weapon)) return;
                if (ReferenceEquals(evt.Result.Hit.Target, tracked)) stacks = Math.Min(maxStacks, stacks + 1);
                else { tracked = evt.Result.Hit.Target; stacks = 1; }
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>杀意:击杀敌人后一段时间内增伤。</summary>
    public sealed class KillSpreeModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.kill_spree";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus", "duration");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("damageBonus");
            float duration = context.Value("duration");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Killer, context.Player) || !ReferenceEquals(evt.Result.Hit.Weapon, weapon)) return;
                TimedModifier timed = context.Effects.AddTimedModifier(weapon.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1f + bonus);
                timed.Start(duration);
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>电弧:三类载体分别以终结段 / 普攻 / 普攻命中施加感电。</summary>
    public sealed class ShockArcModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.shock_arc";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "stacks");
        }

        protected override void InstallMelee(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Melee && hit.IsFinisher) ItemValues.AddOnHitStatus(hit, StatusIds.Shock, stacks);
            });
        }

        protected override void InstallRanged(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Ranged && hit.Action == AttackAction.Normal) ItemValues.AddOnHitStatus(hit, StatusIds.Shock, stacks);
            });
        }

        protected override void InstallCasting(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Ranged && hit.Action == AttackAction.Normal) ItemValues.AddOnHitStatus(hit, StatusIds.Shock, stacks);
            });
        }
    }

    /// <summary>毒衣:近战终结段 / 远程弱点 / 施法普攻命中施加中毒。</summary>
    public sealed class PoisonCoatModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.poison_coat";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "stacks");
        }

        protected override void InstallMelee(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Melee && hit.IsFinisher) ItemValues.AddOnHitStatus(hit, StatusIds.Poison, stacks);
            });
        }

        protected override void InstallRanged(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Ranged && hit.HitWeakPoint) ItemValues.AddOnHitStatus(hit, StatusIds.Poison, stacks);
            });
        }

        protected override void InstallCasting(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Kind == AttackKind.Ranged && hit.Action == AttackAction.Normal) ItemValues.AddOnHitStatus(hit, StatusIds.Poison, stacks);
            });
        }
    }

    /// <summary>霜噬:对处于冰冻状态的敌人增伤。</summary>
    public sealed class FrostbiteModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.frostbite";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker || !ReferenceEquals(evt.Context.Hit.Weapon, weapon)) return;
                if (evt.Context.Target.Statuses.Has(StatusIds.Freeze)) evt.Context.Amount *= 1f + bonus;
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>引燃:对处于燃烧状态的敌人增伤。</summary>
    public sealed class IgniteModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.ignite";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker || !ReferenceEquals(evt.Context.Hit.Weapon, weapon)) return;
                if (evt.Context.Target.Statuses.Has(StatusIds.Burn)) evt.Context.Amount *= 1f + bonus;
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>破绽:对处于失衡状态的敌人增伤。</summary>
    public sealed class VulnerableModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.vulnerable";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker || !ReferenceEquals(evt.Context.Hit.Weapon, weapon)) return;
                if (evt.Context.Target.Statuses.Has(StatusIds.OffBalance)) evt.Context.Amount *= 1f + bonus;
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>蚀爆:中毒的敌人被击败时,在它周围造成范围伤害并施加中毒。</summary>
    public sealed class SepticBurstModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.septic_burst";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage");
            ItemValues.RequireCount(def, issues, "poisonStacks");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float radius = context.Value("radius");
            float damage = context.Value("damage");
            int stacks = ItemValues.Count(context.Value("poisonStacks"));
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Result.Hit.Weapon, weapon) || !evt.Unit.Statuses.Has(StatusIds.Poison)) return;
                context.Bus.Publish(new AreaEffectRequest(context.Player, radius)
                {
                    Anchor = EffectAnchor.Unit,
                    AnchorUnit = evt.Unit,
                    Visual = EffectVisuals.FrostBurst,
                    BaseDamage = damage,
                    Kind = AttackKind.Skill,
                    Action = AttackAction.None,
                    AttackerStats = weapon.Stats,
                    Weapon = weapon,
                    Statuses = new List<StatusApplication> { new StatusApplication(StatusIds.Poison, stacks) },
                });
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>连锁:感电的敌人被击败时,在它周围造成范围伤害并施加感电。</summary>
    public sealed class StaticChainModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.static_chain";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damage");
            ItemValues.RequireCount(def, issues, "shockStacks");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float radius = context.Value("radius");
            float damage = context.Value("damage");
            int stacks = ItemValues.Count(context.Value("shockStacks"));
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Result.Hit.Weapon, weapon) || !evt.Unit.Statuses.Has(StatusIds.Shock)) return;
                context.Bus.Publish(new AreaEffectRequest(context.Player, radius)
                {
                    Anchor = EffectAnchor.Unit,
                    AnchorUnit = evt.Unit,
                    Visual = EffectVisuals.Shockwave,
                    BaseDamage = damage,
                    Kind = AttackKind.Skill,
                    Action = AttackAction.None,
                    AttackerStats = weapon.Stats,
                    Weapon = weapon,
                    Statuses = new List<StatusApplication> { new StatusApplication(StatusIds.Shock, stacks) },
                });
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>腐蚀:命中中毒的敌人时额外施加中毒层数。</summary>
    public sealed class CorrosiveModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.corrosive";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "extraStacks");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("extraStacks"));
            context.Effects.Subscribe<BeforeHitEvent>(evt =>
            {
                HitRequest hit = evt.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Target != null && hit.Target.Statuses.Has(StatusIds.Poison))
                    ItemValues.AddOnHitStatus(hit, StatusIds.Poison, stacks);
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>锐眼:暴击率提高。</summary>
    public sealed class CritEdgeModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.crit_edge";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "critChanceBonus");
        }

        private static void InstallAll(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, StatIds.CritChance, ModifierKind.Add, context.Value("critChanceBonus"));
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>暴伤:暴击伤害提高。</summary>
    public sealed class CritAmpModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.crit_amp";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "critDamageBonus");
        }

        private static void InstallAll(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, StatIds.CritMultiplier, ModifierKind.Multiply, 1f + context.Value("critDamageBonus"));
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>穿心:弱点伤害提高。</summary>
    public sealed class WeakpointMasteryModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.weakpoint_mastery";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "weakPointBonus");
        }

        private static void InstallAll(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, StatIds.WeakPointDamageDealt, ModifierKind.Multiply, 1f + context.Value("weakPointBonus"));
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>霜爆:暴击命中时施加冰冻。</summary>
    public sealed class CritFrostbiteModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.crit_frostbite";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "stacks");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged || !evt.Result.IsCrit) return;
                if (!ReferenceEquals(evt.Result.Hit.Weapon, weapon)) return;
                evt.Result.Hit.Target.Statuses.Apply(StatusIds.Freeze, stacks, context.Player);
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>雷殛:暴击命中时施加感电。</summary>
    public sealed class CritShockModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.crit_shock";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireCount(def, issues, "stacks");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            int stacks = ItemValues.Count(context.Value("stacks"));
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged || !evt.Result.IsCrit) return;
                if (!ReferenceEquals(evt.Result.Hit.Weapon, weapon)) return;
                evt.Result.Hit.Target.Statuses.Apply(StatusIds.Shock, stacks, context.Player);
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>护甲板:普通格挡的正面伤害减免提高。</summary>
    public sealed class AegisPlateModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.aegis_plate";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "blockReductionBonus");
        }

        private static void InstallAll(ModContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.BlockDamageReduction, ModifierKind.Add, context.Value("blockReductionBonus"));
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>铁壁:受到的伤害降低。</summary>
    public sealed class BulwarkModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.bulwark";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "damageReduction");
        }

        private static void InstallAll(ModContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.DamageTaken, ModifierKind.Multiply, 1f - context.Value("damageReduction"));
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>荆棘:受到攻击时对攻击者造成伤害。</summary>
    public sealed class ThornsModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.thorns";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "thornsDamage");
        }

        private static void InstallAll(ModContext context)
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

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>弹反蓄能:弹反成功后一段时间内增伤。</summary>
    public sealed class ParryChargeModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.parry_charge";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus", "duration");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("damageBonus");
            float duration = context.Value("duration");
            context.Effects.Subscribe<ParrySucceededEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Defender, context.Player) || !weapon.IsHeld) return;
                TimedModifier timed = context.Effects.AddTimedModifier(weapon.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1f + bonus);
                timed.Start(duration);
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>临危:自身生命不高于阈值时增伤。</summary>
    public sealed class LastBreathModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.last_breath";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "healthThreshold");
            ItemValues.RequirePositive(def, issues, "damageBonus");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float threshold = context.Value("healthThreshold");
            float bonus = context.Value("damageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker || !ReferenceEquals(evt.Context.Hit.Weapon, weapon)) return;
                if (context.Player.Health <= context.Player.MaxHealth * threshold) evt.Context.Amount *= 1f + bonus;
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>忍痛:自身生命不高于阈值时受到的伤害降低。</summary>
    public sealed class PainToleranceModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.pain_tolerance";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "healthThreshold");
            ItemValues.RequireFraction(def, issues, "damageReduction");
        }

        private static void InstallAll(ModContext context)
        {
            float threshold = context.Value("healthThreshold");
            float reduction = context.Value("damageReduction");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                if (!ReferenceEquals(evt.Context.Target, context.Player)) return;
                if (context.Player.Health <= context.Player.MaxHealth * threshold) evt.Context.Amount *= 1f - reduction;
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>稳固:造成的硬直值提高。</summary>
    public sealed class StoutModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.stout";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "staggerBonus");
        }

        private static void InstallAll(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, StatIds.StaggerDealt, ModifierKind.Multiply, 1f + context.Value("staggerBonus"));
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>血噬:击杀敌人时回复生命。</summary>
    public sealed class BloodFeastModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.blood_feast";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "healAmount");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float amount = context.Value("healAmount");
            context.Effects.Subscribe<UnitKilledEvent>(evt =>
            {
                if (ReferenceEquals(evt.Killer, context.Player) && ReferenceEquals(evt.Result.Hit.Weapon, weapon)) context.Player.Heal(amount);
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>闪步:闪避后摇缩短。</summary>
    public sealed class DodgeRecoveryModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.dodge_recovery";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "dodgeRecoveryReduction");
        }

        private static void InstallAll(ModContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.DodgeRecovery, ModifierKind.Multiply, 1f - context.Value("dodgeRecoveryReduction"));
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>闪击:闪避成功后一段时间内增伤。</summary>
    public sealed class EvadeChargeModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.evade_charge";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageBonus", "duration");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("damageBonus");
            float duration = context.Value("duration");
            context.Effects.Subscribe<DodgeEndedEvent>(evt =>
            {
                if (!ReferenceEquals(evt.Unit, context.Player) || !evt.Completed) return;
                TimedModifier timed = context.Effects.AddTimedModifier(weapon.Stats, StatIds.DamageDealt, ModifierKind.Multiply, 1f + bonus);
                timed.Start(duration);
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>装填手:近战收招缩短 / 远程换弹加快 / 施法收招缩短。</summary>
    public sealed class ReloadMasterModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.reload_master";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "reloadRateBonus");
            ItemValues.RequireFraction(def, issues, "recoveryReduction");
        }

        protected override void InstallMelee(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.RecoveryTime, ModifierKind.Multiply, 1f - context.Value("recoveryReduction"));
        }

        protected override void InstallRanged(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.ReloadRate, ModifierKind.Multiply, 1f + context.Value("reloadRateBonus"));
        }

        protected override void InstallCasting(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, BuildStatIds.RecoveryTime, ModifierKind.Multiply, 1f - context.Value("recoveryReduction"));
        }
    }

    /// <summary>战技精研:武器技能冷却缩短。</summary>
    public sealed class SkillHasteModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.skill_haste";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "cooldownReduction");
        }

        private static void InstallAll(ModContext context)
        {
            context.Effects.AddModifier(context.Weapon.Stats, StatIds.WeaponSkillCooldown, ModifierKind.Multiply, 1f - context.Value("cooldownReduction"));
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>凝神:主动技能冷却缩短。</summary>
    public sealed class MindFocusModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.mind_focus";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequireFraction(def, issues, "cooldownReduction");
        }

        private static void InstallAll(ModContext context)
        {
            context.Effects.AddModifier(context.Player.Stats, StatIds.ActiveSkillCooldown, ModifierKind.Multiply, 1f - context.Value("cooldownReduction"));
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>专精:武器技能伤害提高。</summary>
    public sealed class SpecialistModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.specialist";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "skillDamageBonus");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float bonus = context.Value("skillDamageBonus");
            context.Effects.Subscribe<DamageStageEvent>(evt =>
            {
                if (evt.Stage != DamageStage.Attacker) return;
                HitRequest hit = evt.Context.Hit;
                if (ReferenceEquals(hit.Weapon, weapon) && hit.Action == AttackAction.WeaponSkill) evt.Context.Amount *= 1f + bonus;
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>弧光:近战终结段沿瞄准方向发出挥砍;远程与施法普攻命中后从命中处发出弹射。</summary>
    public sealed class ArcWaveModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.arc_wave";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "damageScale", "range", "speed", "radius");
        }

        protected override void InstallMelee(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float damageScale = context.Value("damageScale");
            float range = context.Value("range");
            float speed = context.Value("speed");
            float radius = context.Value("radius");
            context.Effects.Subscribe<AttackPhaseChangedEvent>(evt =>
            {
                if (evt.Current != AttackPhase.Active) return;
                if (weapon.Combo == null || !ReferenceEquals(evt.Attack, weapon.Combo.Runner) || !weapon.Combo.IsFinisher) return;
                ProjectileState wave = weapon.CreateProjectile(context.Combat.NextAttackId(), damageScale, AttackAction.Normal);
                wave.Kind = AttackKind.Melee;
                wave.IsDerived = true;
                var spec = new ProjectileSpec { Visual = EffectVisuals.SwordWave, Speed = speed, Range = range, Radius = radius, Pierce = ProjectileSpec.PierceAll };
                context.Bus.Publish(new SpawnProjectileRequest(context.Player, spec, new[] { wave }) { Anchor = EffectAnchor.Owner });
            });
        }

        private static void InstallOnHit(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float damageScale = context.Value("damageScale");
            float range = context.Value("range");
            float speed = context.Value("speed");
            float radius = context.Value("radius");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged) return;
                HitRequest hit = evt.Result.Hit;
                if (!ReferenceEquals(hit.Weapon, weapon) || hit.Kind != AttackKind.Ranged || hit.Action != AttackAction.Normal) return;
                if (hit.Projectile == null || hit.Projectile.IsDerived) return;
                ProjectileState wave = weapon.CreateProjectile(context.Combat.NextAttackId(), damageScale, AttackAction.Normal);
                wave.Kind = AttackKind.Ranged;
                wave.IsDerived = true;
                var spec = new ProjectileSpec { Visual = EffectVisuals.FlyingBlade, Speed = speed, Range = range, Radius = radius };
                context.Bus.Publish(new SpawnProjectileRequest(context.Player, spec, new[] { wave })
                {
                    Anchor = EffectAnchor.Unit,
                    AnchorUnit = hit.Target,
                    IgnoreUnit = hit.Target,
                    AlongProjectile = hit.Projectile,
                });
            });
        }

        protected override void InstallRanged(ModContext context) { InstallOnHit(context); }
        protected override void InstallCasting(ModContext context) { InstallOnHit(context); }
    }

    /// <summary>震地:命中时对目标周围造成范围伤害与硬直。</summary>
    public sealed class ShockwaveEdgeModBehavior : ModBehavior
    {
        public const string BehaviorId = "mod.shockwave_edge";

        public override void ValidateDef(ContentDef def, ContentIssueReporter issues)
        {
            ItemValues.RequirePositive(def, issues, "radius", "damageScale", "stagger");
        }

        private static void InstallAll(ModContext context)
        {
            WeaponInstance weapon = context.Weapon;
            float radius = context.Value("radius");
            float damageScale = context.Value("damageScale");
            float stagger = context.Value("stagger");
            context.Effects.Subscribe<AfterHitEvent>(evt =>
            {
                if (evt.Result.Outcome != HitOutcome.Damaged) return;
                HitRequest hit = evt.Result.Hit;
                if (!ReferenceEquals(hit.Weapon, weapon) || hit.Kind == AttackKind.Skill) return;
                context.Bus.Publish(new AreaEffectRequest(context.Player, radius)
                {
                    Anchor = EffectAnchor.Unit,
                    AnchorUnit = hit.Target,
                    Visual = EffectVisuals.Shockwave,
                    BaseDamage = evt.Result.Damage * damageScale,
                    Kind = AttackKind.Skill,
                    Action = AttackAction.None,
                    Stagger = stagger,
                    AttackerStats = weapon.Stats,
                    Weapon = weapon,
                });
            });
        }

        protected override void InstallMelee(ModContext context) { InstallAll(context); }
        protected override void InstallRanged(ModContext context) { InstallAll(context); }
        protected override void InstallCasting(ModContext context) { InstallAll(context); }
    }

    /// <summary>WP-09a 模组扩池新增行为类的注册入口:只登记本包的 34 条,不改其它类别。</summary>
    public static class ModExpansionBehaviors
    {
        public static void Register(BehaviorRegistry registry)
        {
            registry.Register<IModBehavior>(ExecutionerModBehavior.BehaviorId, () => new ExecutionerModBehavior());
            registry.Register<IModBehavior>(FinisherForceModBehavior.BehaviorId, () => new FinisherForceModBehavior());
            registry.Register<IModBehavior>(BreakerModBehavior.BehaviorId, () => new BreakerModBehavior());
            registry.Register<IModBehavior>(HunterMarkModBehavior.BehaviorId, () => new HunterMarkModBehavior());
            registry.Register<IModBehavior>(KillSpreeModBehavior.BehaviorId, () => new KillSpreeModBehavior());
            registry.Register<IModBehavior>(ShockArcModBehavior.BehaviorId, () => new ShockArcModBehavior());
            registry.Register<IModBehavior>(PoisonCoatModBehavior.BehaviorId, () => new PoisonCoatModBehavior());
            registry.Register<IModBehavior>(FrostbiteModBehavior.BehaviorId, () => new FrostbiteModBehavior());
            registry.Register<IModBehavior>(IgniteModBehavior.BehaviorId, () => new IgniteModBehavior());
            registry.Register<IModBehavior>(VulnerableModBehavior.BehaviorId, () => new VulnerableModBehavior());
            registry.Register<IModBehavior>(SepticBurstModBehavior.BehaviorId, () => new SepticBurstModBehavior());
            registry.Register<IModBehavior>(StaticChainModBehavior.BehaviorId, () => new StaticChainModBehavior());
            registry.Register<IModBehavior>(CorrosiveModBehavior.BehaviorId, () => new CorrosiveModBehavior());
            registry.Register<IModBehavior>(CritEdgeModBehavior.BehaviorId, () => new CritEdgeModBehavior());
            registry.Register<IModBehavior>(CritAmpModBehavior.BehaviorId, () => new CritAmpModBehavior());
            registry.Register<IModBehavior>(WeakpointMasteryModBehavior.BehaviorId, () => new WeakpointMasteryModBehavior());
            registry.Register<IModBehavior>(CritFrostbiteModBehavior.BehaviorId, () => new CritFrostbiteModBehavior());
            registry.Register<IModBehavior>(CritShockModBehavior.BehaviorId, () => new CritShockModBehavior());
            registry.Register<IModBehavior>(AegisPlateModBehavior.BehaviorId, () => new AegisPlateModBehavior());
            registry.Register<IModBehavior>(BulwarkModBehavior.BehaviorId, () => new BulwarkModBehavior());
            registry.Register<IModBehavior>(ThornsModBehavior.BehaviorId, () => new ThornsModBehavior());
            registry.Register<IModBehavior>(ParryChargeModBehavior.BehaviorId, () => new ParryChargeModBehavior());
            registry.Register<IModBehavior>(LastBreathModBehavior.BehaviorId, () => new LastBreathModBehavior());
            registry.Register<IModBehavior>(PainToleranceModBehavior.BehaviorId, () => new PainToleranceModBehavior());
            registry.Register<IModBehavior>(StoutModBehavior.BehaviorId, () => new StoutModBehavior());
            registry.Register<IModBehavior>(BloodFeastModBehavior.BehaviorId, () => new BloodFeastModBehavior());
            registry.Register<IModBehavior>(DodgeRecoveryModBehavior.BehaviorId, () => new DodgeRecoveryModBehavior());
            registry.Register<IModBehavior>(EvadeChargeModBehavior.BehaviorId, () => new EvadeChargeModBehavior());
            registry.Register<IModBehavior>(ReloadMasterModBehavior.BehaviorId, () => new ReloadMasterModBehavior());
            registry.Register<IModBehavior>(SkillHasteModBehavior.BehaviorId, () => new SkillHasteModBehavior());
            registry.Register<IModBehavior>(MindFocusModBehavior.BehaviorId, () => new MindFocusModBehavior());
            registry.Register<IModBehavior>(SpecialistModBehavior.BehaviorId, () => new SpecialistModBehavior());
            registry.Register<IModBehavior>(ArcWaveModBehavior.BehaviorId, () => new ArcWaveModBehavior());
            registry.Register<IModBehavior>(ShockwaveEdgeModBehavior.BehaviorId, () => new ShockwaveEdgeModBehavior());
        }
    }
}
